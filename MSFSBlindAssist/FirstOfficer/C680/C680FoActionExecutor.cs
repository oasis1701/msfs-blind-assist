using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// Drives the Citation Sovereign+ for the First Officer. Every control goes through
/// <see cref="SkywardC680Definition.HandleUIVariableSet"/>, the panels' own write path, which builds each write
/// in <c>C680Commands</c> for the running simulator ([C680-1]): the First Officer can never write a control a
/// different way from the panel. A key the definition does not claim is refused, never written blind.
///
/// The step's narration is the one voice: the definition's own confirmation of a write is muted for the write
/// (<see cref="ScreenReaderAnnouncer.OwnerMute"/>) and the row's change is marked as the app's own echo
/// (<see cref="SkywardC680Definition.UiEchoMark"/>), as a panel pick is. A refusal the label cannot carry (the
/// gear handle held down by the aircraft) and a held test's own result speak (<see cref="SpeakingKeys"/>).
///
/// No step is a hidden sequence: an engine start, the APU start and the standby power test are flow steps of
/// their own, each write one control and each wait a read-only check (<see cref="C680FoProcedures"/>). What the
/// executor keeps is the engine start's abort ([FOC-6]): a starter a flow pressed is kept with that run's Stop,
/// and only a stop of that same run (its Stop, a failed step, the window closed mid-run) puts the start back,
/// unless the engine runs. A finished run, a later flow and a checklist tick never do.
///
/// The First Officer's tests (<see cref="C680FoTests"/>) are dispatched here too: a test key is no control, so it never
/// reaches the definition; the test's own writes do, through <see cref="Apply"/> like every other ([FOC-9]).
///
/// A single gate and 200 ms pacing serialize every dispatch.
/// </summary>
public sealed class C680FoActionExecutor : IFoActionExecutor, IC680TestHost
{
    private const int WriteSpacingMs = 200;

    /// <summary>The keys whose write is let speak: a refusal the step label cannot carry. (The voice recorder test's
    /// "done" is no longer one: its test says passed or failed, [FOC-9].)</summary>
    public static readonly IReadOnlySet<string> SpeakingKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "C680_GEAR",
    };

    /// <summary>The starter buttons, by engine (1 left, 2 right): a press of one starts tracking that engine's start.</summary>
    public static readonly IReadOnlyDictionary<string, int> Starters = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["C680_STARTER_L"] = 1, ["C680_STARTER_R"] = 2,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private SimConnectManager? _sc;
    private SkywardC680Definition? _def;
    private ScreenReaderAnnouncer? _announcer;
    private C680FoStateEvaluator? _state;
    private DateTime _lastWriteUtc = DateTime.MinValue;
    // The engine whose starter a FLOW pressed (1 or 2), with that run's Stop: only a stop of that same run puts
    // it back. A run that finished never cancels its token, so a later flow's stop, the window's close or an
    // engine lost in flight never touches it; a checklist tick's press is never here. Null when none is.
    private sealed record FlowStart(int Engine, CancellationToken Run);
    private FlowStart? _flowStart;

    public void SetSimConnect(SimConnectManager? sc) => _sc = sc;
    public void SetDefinition(SkywardC680Definition def) => _def = def;
    // The REAL app announcer: ScreenReaderAnnouncer initialises the screen reader and must never be constructed twice.
    public void SetAnnouncer(ScreenReaderAnnouncer a) => _announcer = a;
    public void SetState(C680FoStateEvaluator state) => _state = state;

    public bool IsAvailable => _sc is { IsConnected: true } && _def != null && _announcer != null;

    public async Task WaitForDispatchDrainAsync()
    {
        await _gate.WaitAsync();
        _gate.Release();
    }

    public Task<bool> ExecuteStepAsync(IFlowStepDispatch step) => ExecuteStepAsync(step, CancellationToken.None);

    /// <summary>Every step is one write, or one write per control; none waits.</summary>
    public async Task<bool> ExecuteStepAsync(IFlowStepDispatch step, CancellationToken stop)
    {
        switch (step.ActionType)
        {
            case FlowStepActionType.SetSwitch:
                if (step.EventName == null) return false;
                return await DispatchAsync(step.EventName, step.TargetValue, stop);

            case FlowStepActionType.SetSwitchMultiple:
                await _gate.WaitAsync();
                try
                {
                    bool ok = true;
                    foreach (var (ev, tv) in step.MultiActions)
                        ok &= await DispatchCoreAsync(ev, tv, stop);
                    return ok;
                }
                finally { _gate.Release(); }

            default:
                return false;
        }
    }

    /// <summary>A flow stopped inside an engine start (a Stop, or a start step that failed): the start is put back
    /// (the starter disengaged, RUN/STOP at Stop), as the list's abort lines say.</summary>
    public async Task OnFlowStoppedAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (TakeAbortStart() is not { } abort) return;
            foreach (var (key, value) in abort.Writes)
            {
                await PaceAsync();
                if (!WriteAbort(key, value)) return;
            }
            _announcer?.Announce(abort.Said);
        }
        finally { _gate.Release(); }
    }

    /// <summary>How long the window's close waits for a dispatch in progress to let go of the gate.</summary>
    private const int CloseGateWaitMs = 1000;

    /// <summary>The window is closing: a start in progress is put back now, while the sim still listens. On the UI
    /// thread, with the executor detached right after, so it cannot await: it takes the gate if it comes within
    /// <see cref="CloseGateWaitMs"/> (the flow's Stop is already cancelled) and paces by sleeping, as a dispatch would.</summary>
    public void ReleaseHeldPresses()
    {
        bool held = _gate.Wait(CloseGateWaitMs);
        try
        {
            if (TakeAbortStart() is not { } abort) return;
            foreach (var (key, value) in abort.Writes)
            {
                if (PaceGap() is { } gap && gap > TimeSpan.Zero) Thread.Sleep(gap);
                if (!WriteAbort(key, value)) return;
            }
            _announcer?.Announce(abort.Said);
        }
        finally { if (held) _gate.Release(); }
    }

    private sealed record StartAbort((string Key, int Value)[] Writes, string Said);

    // An engine whose start the stopped flow began and that does not yet run is put back: the writes and the line
    // that says so. Any other start (an earlier, finished run's, or one that runs) is only forgotten: nothing of a
    // running engine is ever written here. Null for nothing to put back.
    private StartAbort? TakeAbortStart()
    {
        var start = _flowStart;
        if (start == null || !start.Run.IsCancellationRequested) return null;
        // Only this run's start: a later run that pressed a starter owns the slot now.
        if (Interlocked.CompareExchange(ref _flowStart, null, start) != start) return null;
        if (_sc is not { IsConnected: true } || _def == null || _announcer == null) return null;
        int engine = start.Engine;
        string running = engine == 1 ? C680FoStateEvaluator.LeftRunningField : C680FoStateEvaluator.RightRunningField;
        if (!ShouldAbortStart(start.Run.IsCancellationRequested, _state?.GetValue(running) ?? double.NaN)) return null;
        return new StartAbort(AbortStartWrites(engine), $"{(engine == 1 ? "Left" : "Right")} engine start abandoned.");
    }

    /// <summary>The list's abort lines for engine 1 or 2, in order: STARTER DISENG, then that engine's RUN/STOP to Stop. Pure.</summary>
    internal static (string Key, int Value)[] AbortStartWrites(int engine)
        => new[] { ("C680_STARTER_DISENG", 1), (engine == 1 ? "C680_RUN_L" : "C680_RUN_R", 0) };

    // One abort write, inside the gate; false once the sim or the definition is gone.
    private bool WriteAbort(string key, int value)
    {
        if (_sc is not { IsConnected: true } sc || _def == null || _announcer == null) return false;
        Apply(sc, key, value);
        _lastWriteUtc = DateTime.UtcNow;
        return true;
    }

    // ---- public writes used by the checklist ticks and the monitors ----

    /// <summary>
    /// Whether a start a flow began is put back when a flow stops: only when that flow's own run was stopped
    /// (its token cancelled) and the engine does not read running (unread counts as not running, as before). Pure.
    /// </summary>
    internal static bool ShouldAbortStart(bool startingRunStopped, double engineRunning)
        => startingRunStopped && !(engineRunning > 0.5);

    /// <summary>Write one control by its definition key (a checklist tick, an automation). Never tracked as a start.</summary>
    public Task<bool> Set(string varKey, int value) => DispatchAsync(varKey, value, null);

    /// <summary>
    /// All three altimeters (both PFDs and the standby) to standard, through the definition's own Ctrl+B Standard
    /// write, which also marks their rows said. Paced and gated like every other write.
    /// </summary>
    public Task<bool> AltimetersStandard() => AltimetersWrite(standard: true);

    /// <summary>All three altimeters off standard, each back to the pressure it held (the transition level), through the
    /// definition's own write. Paced and gated like every other write.</summary>
    public Task<bool> AltimetersOffStandard() => AltimetersWrite(standard: false);

    private async Task<bool> AltimetersWrite(bool standard)
    {
        await _gate.WaitAsync();
        try
        {
            if (!IsAvailable) return false;
            await PaceAsync();
            var sc = _sc;
            if (sc is not { IsConnected: true } || _def == null) return false;
            if (standard) _def.ApplyAltimetersStandard(sc);
            else _def.ApplyAltimetersOffStandard(sc);
            _lastWriteUtc = DateTime.UtcNow;
            return true;
        }
        finally { _gate.Release(); }
    }

    private async Task<bool> DispatchAsync(string name, int? target, CancellationToken? run)
    {
        await _gate.WaitAsync();
        try { return await DispatchCoreAsync(name, target, run); }
        finally { _gate.Release(); }
    }

    // Must be called inside _gate. run: the flow's Stop for a flow step, null for a tick or an automation.
    private async Task<bool> DispatchCoreAsync(string name, int? target, CancellationToken? run)
    {
        if (!IsAvailable) return false;
        await PaceAsync();
        // Again after the pacing wait: a closed window or a disconnect detaches the executor meanwhile.
        var sc = _sc;
        if (sc is not { IsConnected: true } || _def == null) return false;

        int value = target ?? 1;
        // A test: its own writes and reads, under this same gate (FOC-9).
        if (C680FoTests.Handles(name))
        {
            bool ran = await C680FoTests.RunAsync(name, this, run ?? CancellationToken.None);
            _lastWriteUtc = DateTime.UtcNow;
            return ran;
        }
        bool ok = Apply(sc, name, value);
        // An avionics setting goes out over the MFD view: done only once the view took it, never a quiet success (FOC-1).
        if (ok && C680AvionicsSettings.Handles(name)) ok = await _def.AvionicsSendResultAsync();
        // A starter a flow pressed: a stop of that run before the engine runs puts the start back (FOC-6).
        if (ok && value > 0 && run is { } flowRun && Starters.TryGetValue(name, out int engine))
            Interlocked.Exchange(ref _flowStart, new FlowStart(engine, flowRun));
        _lastWriteUtc = DateTime.UtcNow;
        return ok;
    }

    /// <summary>
    /// One control through the definition's own write, its speech muted and its echo marked. False when the
    /// definition does not claim the key: the First Officer never guesses a transport.
    /// </summary>
    private bool Apply(SimConnectManager sc, string varKey, double value)
    {
        var def = _def!;
        var announcer = _announcer!;
        if (!def.GetVariables().TryGetValue(varKey, out var varDef))
        {
            Log.Warn("FO", $"C680 First Officer: {varKey} is not a C680 variable; nothing written");
            return false;
        }

        def.UiEchoMark?.Invoke(def.SimKey(varKey), value);
        bool prior = announcer.OwnerMute;
        if (!SpeakingKeys.Contains(varKey)) announcer.OwnerMute = true;
        try
        {
            bool claimed = def.HandleUIVariableSet(varKey, value, varDef, sc, announcer);
            if (!claimed) Log.Warn("FO", $"C680 First Officer: the definition does not write {varKey}; nothing written");
            // The row that reads this write back (a trim, the squawk, the transponder mode) speaks after the mute is
            // gone: the definition keeps it quiet for this write, so the step's line is the one voice (CORE-7).
            else if (!SpeakingKeys.Contains(varKey)) def.NoteFirstOfficerWrite(varKey, value);
            return claimed;
        }
        finally { announcer.OwnerMute = prior; }
    }

    // ---- IC680TestHost: what a test uses, called while its dispatch holds the gate ----

    Task<bool> IC680TestHost.WriteAsync(string key, int value) => TestWriteAsync(key, value);

    string? IC680TestHost.PitchTrimKey => _state?.PitchTrimReadingKey;

    Task<bool> IC680TestHost.SetPitchTrimAsync(double degrees) => TestWriteAsync(C680FoStateEvaluator.PitchTrimSetKey, degrees);

    private async Task<bool> TestWriteAsync(string key, double value)
    {
        await PaceAsync();
        var sc = _sc;
        if (sc is not { IsConnected: true } || _def == null || _announcer == null) return false;
        bool ok = Apply(sc, key, value);
        _lastWriteUtc = DateTime.UtcNow;
        return ok;
    }

    double IC680TestHost.Read(string field) => _state?.GetValue(field) ?? double.NaN;

    void IC680TestHost.Refresh(IEnumerable<string> keys)
    {
        if (_sc is not { IsConnected: true } sc || _state == null) return;
        foreach (string key in keys) sc.RequestVariable(_state.Key(key));
    }

    void IC680TestHost.Say(string text) => _announcer?.Announce(text);

    IReadOnlyList<string>? IC680TestHost.Cas => _state?.CasTexts;

    async Task<bool> IC680TestHost.RunTouchscreenTestsAsync(CancellationToken stop)
    {
        var def = _def;
        if (def == null) return false;
        // The First Officer's own side: the other seat's MFD touchscreen, so the pilot's page never moves.
        int gtc = C680Seat.GtcIndexFor(C680Seat.Other(def.CurrentSeat), isMfd: true);
        return await def.WithTouchscreenAsync(gtc, invoke => C680SystemTests.RunAsync(invoke, t => _announcer?.Announce(t), stop));
    }

    private IReadOnlyList<C680ChecklistPage>? _normal;
    private bool _normalLoaded;

    IReadOnlyList<C680ChecklistPage>? IC680TestHost.NormalChecklists
    {
        get
        {
            if (!_normalLoaded) { _normal = C680ChecklistFile.Load(C680ChecklistFile.NormalList); _normalLoaded = true; }
            return _normal;
        }
    }

    private async Task PaceAsync()
    {
        if (PaceGap() is { } gap && gap > TimeSpan.Zero) await Task.Delay(gap);
    }

    // How long until the next write may go: WriteSpacingMs after the last one.
    private TimeSpan? PaceGap()
    {
        var since = DateTime.UtcNow - _lastWriteUtc;
        var gap = TimeSpan.FromMilliseconds(WriteSpacingMs);
        return since < gap ? gap - since : null;
    }
}
