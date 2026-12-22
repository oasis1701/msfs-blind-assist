using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;
using C = MSFSBlindAssist.FirstOfficer.SynapticA220.A220FoControls;

namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

/// <summary>
/// Drives Synaptic A220-300 controls for the First Officer through the definition's OWN write
/// path, <see cref="SynapticA220Definition.HandleUIVariableSet"/> — the same call the panels make,
/// which writes every A220 L:var through the calculator path with the <c>{seq} 0 *</c> prefix
/// (A220 names contain spaces, so SetLVar would take the unreliable data-def write) and keeps the
/// aircraft's timing quirks (the APU hold-to-start) in one place. A suppressed announcer keeps the
/// FO's step callouts the single voice, as on the FlyByWire executors.
///
/// Refusals (each logged, each reported as a failed write, never a quiet success):
///  - a key the definition does not register: there is NO SetLVar fallback (a fallback would
///    create a dead L:var under the key's name and report success — FOA-4's lesson);
///  - a TOGGLE key (batteries, external power, <see cref="C.ToggleKeys"/>) whose state is unread:
///    the definition fires the toggle on an UNKNOWN cache, which on a switch already in the target
///    position reverses it;
///  - external power ON with no ground power unit attached (the press would be consumed and the
///    definition's own spoken reason is suppressed here).
///
/// Every write is dispatched on the UI thread: the definition's APU hold-to-start is a WinForms
/// timer, which never ticks on a thread-pool thread (the phase monitor calls in from the
/// SimConnect message thread).
/// </summary>
public sealed class A220ActionExecutor : IFoActionExecutor
{
    private const int WriteSpacingMs = 200;

    /// <summary>The definition holds START 11 x 300 ms then writes RUN (UiVariableSet.cs
    /// StartApuStartHold); the executor waits this long so the next step finds the switch at RUN.</summary>
    public const int ApuStartHoldMs = 3800;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SynchronizationContext? _ui;
    private SimConnectManager? _sc;
    private SynapticA220Definition? _def;
    private ScreenReaderAnnouncer? _announcer;
    private Func<string, double>? _read;
    private DateTime _lastWriteUtc = DateTime.MinValue;
    // When each toggle key was last pressed: the cache is up to a second old, so a second press of
    // the same toggle inside ToggleRepeatMs can read the pre-press state and undo the first.
    private readonly Dictionary<string, DateTime> _lastToggleUtc = new(StringComparer.Ordinal);
    // Run switches a flow switched ON in this run whose engine has not yet read running: spoken
    // about (never moved) if the flow stops part-way (OnFlowStoppedAsync).
    private readonly HashSet<string> _runSwitchesStarted = new(StringComparer.Ordinal);

    /// <summary>Within this window a second press of the same toggle key is refused.</summary>
    public const int ToggleRepeatMs = 2000;

    /// <summary>Built by the profile on the window's (UI) thread, whose context every write uses.</summary>
    public A220ActionExecutor() => _ui = SynchronizationContext.Current;

    public void SetSimConnect(SimConnectManager? sc) => _sc = sc;
    public void SetDefinition(SynapticA220Definition def) => _def = def;
    // The REAL app announcer — never construct a second one.
    public void SetAnnouncer(ScreenReaderAnnouncer a) => _announcer = a;
    /// <summary>The evaluator's read, for the toggle and GPU guards (NaN = unread).</summary>
    public void SetStateReader(Func<string, double> read) => _read = read;

    public bool IsAvailable => _sc is { IsConnected: true } && _def != null && _announcer != null;

    public async Task WaitForDispatchDrainAsync()
    {
        await _gate.WaitAsync();
        _gate.Release();
    }

    public async Task<bool> ExecuteStepAsync(IFlowStepDispatch step)
    {
        switch (step.ActionType)
        {
            case FlowStepActionType.SetSwitch:
                if (step.EventName == null) return false;
                return await DispatchAsync(step.EventName, step.TargetValue ?? 1);
            case FlowStepActionType.SetSwitchMultiple:
                await _gate.WaitAsync();
                try
                {
                    bool ok = true;
                    foreach (var (ev, tv) in step.MultiActions)
                        ok &= await DispatchCoreAsync(ev, tv ?? 1);
                    return ok;
                }
                finally { _gate.Release(); }
            default:
                return false;
        }
    }

    /// <summary>Write one control by its definition key (checklist CheckAction path).</summary>
    public Task<bool> Set(string varKey, int value) => DispatchAsync(varKey, value);

    private async Task<bool> DispatchAsync(string key, int value)
    {
        await _gate.WaitAsync();
        try { return await DispatchCoreAsync(key, value); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Why a write must be refused before it is sent, or null when it may go. Pure, so the guards
    /// are pinned without a simulator: an unknown key, a toggle over an unread state, external power
    /// ON with no GPU attached.
    /// </summary>
    internal static string? RefusalReason(string key, int value, ICollection<string> registeredKeys,
        Func<string, double> read, TimeSpan? sinceLastToggle = null)
    {
        if (!registeredKeys.Contains(key))
            return $"'{key}' is not a control the A220 definition registers";
        if (C.ToggleKeys.Contains(key) && double.IsNaN(read(key)))
            return $"'{key}' is a toggle and its state is not read yet; pressing it blind could reverse it";
        if (C.ToggleKeys.Contains(key) && sinceLastToggle is { } since && since.TotalMilliseconds < ToggleRepeatMs)
            return $"'{key}' is a toggle pressed {since.TotalMilliseconds:0} ms ago; its read-back may still be the old state";
        if (key == C.ExtPower && value == 1 && !(read(C.GpuAttached) > 0.5))
            return "no ground power unit is attached (or it is not read yet)";
        return null;
    }

    // Must be called inside _gate.
    private async Task<bool> DispatchCoreAsync(string key, int value)
    {
        if (_sc is not { IsConnected: true } || _def == null || _announcer == null) return false;
        await PaceAsync();
        var sc = _sc;
        if (sc is not { IsConnected: true }) return false;   // the window closed during the pacing wait

        var vars = _def.GetVariables();
        TimeSpan? sinceToggle = _lastToggleUtc.TryGetValue(key, out var t) ? DateTime.UtcNow - t : null;
        string? refusal = RefusalReason(key, value, vars.Keys.ToHashSet(StringComparer.Ordinal),
            _read ?? (_ => double.NaN), sinceToggle);
        if (refusal != null)
        {
            Log.Warn("fo_a220", $"refused write {key}={value}: {refusal}; nothing was sent.");
            return false;
        }

        bool ok = await OnUiAsync(() => ApplySilent(key, value, vars[key], sc));
        _lastWriteUtc = DateTime.UtcNow;
        if (ok && C.ToggleKeys.Contains(key)) _lastToggleUtc[key] = _lastWriteUtc;
        if (ok && (key == C.LEngRun || key == C.REngRun) && value == 1) _runSwitchesStarted.Add(key);
        if (ok && key == C.ApuSwitch && value == C.ApuStart)
        {
            // Hold the gate through the definition's hold-to-start, so nothing else writes the APU
            // switch mid-hold and the next step finds it released to RUN.
            await Task.Delay(ApuStartHoldMs);
            _lastWriteUtc = DateTime.UtcNow;
        }
        return ok;
    }

    private bool ApplySilent(string key, int value, SimVarDefinition def, SimConnectManager sc)
    {
        bool prior = _announcer!.Suppressed;
        _announcer.Suppressed = true;
        try
        {
            if (_def!.HandleUIVariableSet(key, value, def, sc, _announcer)) return true;
            Log.Warn("fo_a220", $"refused write {key}={value}: HandleUIVariableSet did not claim it; nothing was sent.");
            return false;
        }
        finally { _announcer.Suppressed = prior; }
    }

    private Task<bool> OnUiAsync(Func<bool> write)
    {
        if (_ui == null || SynchronizationContext.Current == _ui) return Task.FromResult(write());
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(_ =>
        {
            try { done.SetResult(write()); }
            catch (Exception ex) { Log.Warn("fo_a220", $"write failed: {ex.Message}"); done.SetResult(false); }
        }, null);
        return done.Task;
    }

    private async Task PaceAsync()
    {
        var since = DateTime.UtcNow - _lastWriteUtc;
        var gap = TimeSpan.FromMilliseconds(WriteSpacingMs);
        if (since < gap) await Task.Delay(gap - since);
    }

    /// <summary>The Captain line spoken when a flow stops with a run switch it turned ON and that
    /// engine not reading running. The FO never moves the switch back itself: the EEC in AUTO
    /// manages a failed start, and a run switch cycled during ENG START DELAY is the solo guide's
    /// explicit don't.</summary>
    internal static string StartNotConfirmedText(string side) =>
        $"Captain action required: the {side} engine start was not confirmed. If the start failed, set the {side} engine run switch OFF. The First Officer has left it as it is.";

    /// <summary>A flow stopped part-way: speak (never act) for each run switch this run turned ON
    /// whose engine does not read running. Queued after a short delay so FlowManager's interrupting
    /// "flow stopped" line, spoken right after this returns, does not cut it off.</summary>
    public Task OnFlowStoppedAsync()
    {
        var read = _read;
        var announcer = _announcer;
        var lines = new List<string>();
        foreach (var key in _runSwitchesStarted)
        {
            string running = key == C.LEngRun ? A220StateEvaluator.Eng1Running : A220StateEvaluator.Eng2Running;
            if (read != null && !(read(running) > 0.5) && read(key) > 0.5)
                lines.Add(StartNotConfirmedText(key == C.LEngRun ? "left" : "right"));
        }
        _runSwitchesStarted.Clear();
        if (announcer != null && lines.Count > 0)
            _ = Task.Delay(600).ContinueWith(_ => announcer.Announce(string.Join(" ", lines)), TaskScheduler.Default);
        return Task.CompletedTask;
    }

    // ---- Convenience methods (checklist actions, phase monitor) ----

    /// <summary>Seat-belt signs ON (position 2) or OFF (0). The switch position IS the sign's input
    /// (Overhead/Lights.xml A220_Switch, NUM_STATES 3); AUTO (1) is never chosen by the FO.</summary>
    public Task<bool> SetSeatbeltSign(bool on) => Set(C.SeatBelts, on ? C.On : C.Off);

    /// <summary>Left, right and nose landing lights together.</summary>
    public async Task<bool> SetLandingLights(bool on)
    {
        int v = on ? 1 : 0;
        bool ok = await Set(C.LLanding, v);
        ok &= await Set(C.RLanding, v);
        ok &= await Set(C.NoseLanding, v);
        return ok;
    }

    /// <summary>The flows' "APU already starting or running" test: running, or RUN selected with the
    /// APU already spooling (a second START during the spool-up is never pressed).</summary>
    public static bool ApuStartingOrRunning(A220StateEvaluator s) =>
        s.IsOn(A220StateEvaluator.ApuRunning) || (s.At(C.ApuSwitch, C.ApuRun) && s.GetValue(C.ApuRpm) > 5);

    /// <summary>APU start for a checklist tick: START (the definition holds it) unless already
    /// starting or running, then WAIT for the APU to run (FO-11), so the line's revert grace covers
    /// the spool-up.</summary>
    public async Task<bool> StartApuAsync(A220StateEvaluator s)
    {
        if (!ApuStartingOrRunning(s))
            if (!await Set(C.ApuSwitch, C.ApuStart)) return false;
        for (int waited = 0; waited < 120_000; waited += 1000)
        {
            if (s.GetValue(C.ApuRpm) >= C.ApuRunningRpm) return true;
            await Task.Delay(1000);
        }
        return s.GetValue(C.ApuRpm) >= C.ApuRunningRpm;
    }
}
