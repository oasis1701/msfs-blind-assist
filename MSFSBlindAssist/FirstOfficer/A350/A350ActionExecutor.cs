using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.FirstOfficer.A350;

/// <summary>
/// Drives the iniBuilds A350 for the First Officer through the panel rows' own write path
/// (<see cref="IniBuildsA350Definition.ApplyForFirstOfficer"/>), so a flow moves a switch exactly as the pilot's panel does, plus
/// a few names of its own for what is more than one row (<see cref="ExternalPowerKey"/>, the baros) or a held press. A button
/// that flips what it switches is pressed only on a definite mismatch: an unread state is refused and reported, never guessed.
/// A suppressed announcer keeps the First Officer's own step call-outs the single voice.
/// </summary>
public sealed class A350ActionExecutor : IFoActionExecutor
{
    private const int WriteSpacingMs = 200;

    /// <summary>The executor's own names. None chooses the baro unit: hectopascals or inches is the Captain's ([FOA-15]).</summary>
    public const string FireTestKey = "FIRE_TEST", ToConfigTestKey = "TO_CONFIG_TEST", BaroStdKey = "BARO_STD", BaroQnhKey = "BARO_QNH",
        ExternalPowerKey = "EXTERNAL_POWER";

    /// <summary>How long the fire test is held: its warnings and chime come only after 2.5 s (A350WritePlan, measured).</summary>
    public const int FireTestHoldMs = 3000;

    /// <summary>How long T.O CONFIG is held: at 250 ms the memo's TO CONFIG TEST stayed undone (A350WritePlan, measured); the
    /// A380's and the A32NX's 2 s.</summary>
    public const int ToConfigHoldMs = 2000;

    private const string FireTestRow = "A350_FIRE_TEST", ToConfigRow = "A350_ECAM_TO_CONFIG";

    /// <summary>Buttons that flip what they switch, each with the variable that reads it.</summary>
    private static readonly IReadOnlyDictionary<string, string> FlippingButtons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["A350_LDG_AUTO_BRK"] = A350StateEvaluator.AutoBrakeArmed,
        ["A350_APU_START"] = A350StateEvaluator.ApuStartButton,
        ["A350_EFIS_BSK_2_LEFT"] = A350StateEvaluator.WeatherRadar1,
        ["A350_EFIS_BSK_2_RIGHT"] = A350StateEvaluator.WeatherRadar2,
    };

    /// <summary>Momentary keys whose state the cockpit shows only on lamps or in a unit (2.0.0): an ADR or IR key and a display's power
    /// key. A press writes 1 and the aircraft takes it a moment later, so a step presses one only to change the state it reads, and
    /// waits for the state to follow. The state is the one the panel's label says (the definition's
    /// <see cref="IniBuildsA350Definition.TryDescribeControlState"/>), never a second reader.</summary>
    internal static readonly IReadOnlySet<string> LampReadKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "A350_IRS_ADR_1", "A350_IRS_ADR_2", "A350_IRS_ADR_3", "A350_IRS_IR_1", "A350_IRS_IR_2", "A350_IRS_IR_3",
        "A350_DISPLAY_OIS_LEFT_PWR", "A350_DISPLAY_EFIS_LEFT_PWR", "A350_DISPLAY_PFDND_MFD_PWR", "A350_DISPLAY_SD_PWR",
        "A350_DISPLAY_EFIS_RIGHT_PWR", "A350_DISPLAY_OIS_RIGHT_PWR",
    };

    /// <summary>The keys a step may set to 0 or to 1 though their row only presses: the executor reads what each switches first and
    /// presses only to change it. Any other press row is set to 1 alone.</summary>
    internal static IEnumerable<string> StateGuardedKeys => FlippingButtons.Keys.Concat(LampReadKeys);

    /// <summary>How long a lamp-read key's state is awaited after its press, polled every <see cref="LampPollMs"/>: a key is taken on a
    /// later frame, within about a second (measured on the ADR and IR keys).</summary>
    internal const int LampSettleMs = 3000, LampPollMs = 150;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HeldPresses _held = new();

    /// <summary>What a flipping button was just commanded to: the 1 Hz cache holds the old state for up to a second after a press, and a
    /// second tick judged from it would flip the button back.</summary>
    private readonly A350CommandedState _commanded = new();

    /// <summary>The milliseconds the commanded states are timed by (a test stands it still).</summary>
    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;

    /// <summary>The state a lamp-read key reads, as its panel label says it ("On", "Off", "Fault", "Fault and off"), or null while it is
    /// unread; null reads the definition's own description. A test stands a fake state source in.</summary>
    internal Func<string, string?>? RowState { get; set; }

    /// <summary>The wait between two reads of a lamp-read key's state (a test stands it still).</summary>
    internal Func<int, Task> Delay { get; set; } = ms => Task.Delay(ms);

    /// <summary>Whether the running step has already said a lamp-read key's state unread (inside <c>_gate</c>).</summary>
    private bool _saidUnread;

    private SimConnectManager? _sc;
    private IniBuildsA350Definition? _def;
    private ScreenReaderAnnouncer? _announcer;
    private DateTime _lastWriteUtc = DateTime.MinValue;

    public void SetSimConnect(SimConnectManager? sc) => _sc = sc;
    public void SetDefinition(IniBuildsA350Definition def) => _def = def;
    public void SetAnnouncer(ScreenReaderAnnouncer announcer) => _announcer = announcer;

    public bool IsAvailable => _sc is { IsConnected: true } sc && _def != null && _announcer != null && _def.CanLand(sc);

    /// <summary>The window is closing: a held test is let go now, while the sim still listens.</summary>
    public void ReleaseHeldPresses() => _held.ReleaseAll();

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
                if (step.EventName == FireTestKey) return await FireTestAsync();
                if (step.EventName == ToConfigTestKey) return await TakeoffConfigTestAsync();
                return await DispatchAsync(step.EventName, step.TargetValue);

            case FlowStepActionType.SetSwitchMultiple:
                await _gate.WaitAsync();
                try
                {
                    bool ok = true;
                    _saidUnread = false;
                    foreach (var (name, target) in step.MultiActions)
                        ok &= await DispatchCoreAsync(name, target);
                    return ok;
                }
                finally { _gate.Release(); }

            default:
                return false;
        }
    }

    private async Task<bool> DispatchAsync(string name, int? target)
    {
        await _gate.WaitAsync();
        try { _saidUnread = false; return await DispatchCoreAsync(name, target); }
        finally { _gate.Release(); }
    }

    // Must be called inside _gate.
    private async Task<bool> DispatchCoreAsync(string name, int? target)
    {
        if (_sc is not { IsConnected: true } || _def == null || _announcer == null) return false;
        await PaceAsync();
        // Again after the pacing wait: a closed window (an aircraft switch) detaches the executor meanwhile, and the write must
        // not reach the next aircraft.
        if (_sc is not { IsConnected: true } sc) return false;
        bool ok = name switch
        {
            BaroStdKey => ApplySilent("A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH", 1, sc) & ApplySilent("A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PUSH", 1, sc),
            BaroQnhKey => ApplySilent("A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL", 1, sc) & ApplySilent("A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PULL", 1, sc),
            ExternalPowerKey => PressEachNotAt(target ?? 1, sc, ("A350_ELEC_EXT_1", A350StateEvaluator.ExtAOnline), ("A350_ELEC_EXT_2", A350StateEvaluator.ExtBOnline)),
            _ when FlippingButtons.TryGetValue(name, out var state) => PressEachNotAt(target ?? 1, sc, (name, state)),
            // An ND mode or range knob steps to the position and succeeds only when a later read shows it (A350SteppedSelector).
            _ when A350SteppedSelector.ForRow(name) != null => await _def.SetSteppedForFirstOfficerAsync(name, target ?? 1, sc),
            _ when LampReadKeys.Contains(name) => await SetLampReadAsync(name, target ?? 1, sc),
            _ => ApplySilent(name, target ?? 1, sc),
        };
        _lastWriteUtc = DateTime.UtcNow;
        return ok;
    }

    /// <summary>A momentary key with a lamp-read state, brought to <paramref name="target"/> (1 on, 0 off): pressed once only when its
    /// state reads the other way, then its state awaited. An unread state presses nothing and says so, naming the key as its panel
    /// row is named; the step fails and the framework says the step as it says any failed one.</summary>
    private async Task<bool> SetLampReadAsync(string row, int target, SimConnectManager sc)
    {
        bool want = target != 0;
        if (ReadOn(row) is not bool now)
        {
            Log.Warn("fo_a350", $"{row}: state unread; nothing pressed");
            // Once for the step, naming the first unread key: a step on several says it once, not once per key.
            if (!_saidUnread)
                _announcer?.Announce($"{RowName(row)} state could not be read");
            _saidUnread = true;
            return false;
        }
        if (now == want)
            return true;
        if (!ApplySilent(row, 1, sc))
            return false;
        for (int waited = 0; waited < LampSettleMs; waited += LampPollMs)
        {
            await Delay(LampPollMs);
            if (ReadOn(row) == want)
                return true;
        }
        Log.Warn("fo_a350", $"{row}: pressed, but its state did not become {(want ? "on" : "off")} in {LampSettleMs} ms");
        return false;
    }

    /// <summary>Whether a lamp-read key reads on (true) or off (false); null while its state is unread or says neither.</summary>
    private bool? ReadOn(string row)
    {
        string? state = RowState != null ? RowState(row) : _def != null && _def.TryDescribeControlState(row, out var described) ? described : null;
        return state switch
        {
            "On" or "Fault" => true,
            "Off" or "Fault and off" => false,
            _ => null,
        };
    }

    /// <summary>The key's full name with its side ("IR 1", "Captain outer display"), never its label in a side's panel ([A350-25]).</summary>
    private string RowName(string row) =>
        _def != null && _def.GetVariables().TryGetValue(row, out var variable) && variable.DisplayName.Length > 0 ? variable.DisplayName : row;

    /// <summary>Presses each button whose state differs from <paramref name="target"/>. Any state unread presses nothing and fails:
    /// a press flips, so a guess could undo what the pilot set.</summary>
    private bool PressEachNotAt(int target, SimConnectManager sc, params (string Row, string State)[] buttons)
    {
        long now = Clock();
        var states = buttons.Select(b => _commanded.Resolve(b.State, _def!.CachedInput(sc, b.State), now)).ToList();
        if (states.Contains(null))
        {
            Log.Warn("fo_a350", $"{string.Join(", ", buttons.Select(b => b.Row))}: state unread; nothing pressed");
            return false;
        }
        bool ok = true;
        for (int n = 0; n < buttons.Length; n++)
        {
            if ((states[n]!.Value > 0.5 ? 1 : 0) == target)
                continue;
            if (ApplySilent(buttons[n].Row, 1, sc))
                _commanded.Record(buttons[n].State, target, now);
            else
                ok = false;
        }
        return ok;
    }

    // The panel's write under a Suppressed wrap: the definition's own "<name> pressed" and refusals are dropped and the First
    // Officer's call-out stays the one voice; the prior state is restored (never clobbering the startup grace period).
    private bool ApplySilent(string rowKey, double value, SimConnectManager sc)
    {
        if (_def == null || _announcer == null) return false;
        bool prior = _announcer.Suppressed;
        _announcer.Suppressed = true;
        try
        {
            if (_def.ApplyForFirstOfficer(rowKey, value, sc, _announcer)) return true;
            Log.Warn("fo_a350", $"{rowKey}: nothing written (no such row, refused, unavailable or not fitted)");
            return false;
        }
        finally { _announcer.Suppressed = prior; }
    }

    /// <summary>A held test's press or release, as <see cref="ApplySilent"/>.</summary>
    private bool HoldSilent(string rowKey, bool down, SimConnectManager sc)
    {
        if (_def == null || _announcer == null) return false;
        bool prior = _announcer.Suppressed;
        _announcer.Suppressed = true;
        try
        {
            if (_def.HoldForFirstOfficer(rowKey, down, sc, _announcer)) return true;
            Log.Warn("fo_a350", $"{rowKey}: {(down ? "press" : "release")} not sent");
            return false;
        }
        finally { _announcer.Suppressed = prior; }
    }

    private async Task PaceAsync()
    {
        var since = DateTime.UtcNow - _lastWriteUtc;
        var gap = TimeSpan.FromMilliseconds(WriteSpacingMs);
        if (since < gap) await Task.Delay(gap - since);
    }

    /// <summary>Write one control by its row key (the checklist's CheckAction path).</summary>
    public Task<bool> Set(string varKey, int value) => DispatchAsync(varKey, value);

    /// <summary>The fire test, held: warnings and the chime while held are the blind pilot's verification.</summary>
    public Task<bool> FireTestAsync() => HoldAsync(FireTestRow, FireTestHoldMs);

    /// <summary>The T.O CONFIG key, held so the memo's TO CONFIG TEST completes.</summary>
    public Task<bool> TakeoffConfigTestAsync() => HoldAsync(ToConfigRow, ToConfigHoldMs);

    /// <summary>A button the aircraft holds until let go (A350WritePlan.IsLatched): pressed down, held, let go, whatever happens, through
    /// the manager the press went through, and at once if the window closes mid-hold; a press that did not go fails, with nothing to let
    /// go. Holds the gate for the whole test, so WaitForDispatchDrainAsync covers the checklist's grace.</summary>
    public async Task<bool> HoldAsync(string rowKey, int holdMs)
    {
        await _gate.WaitAsync();
        try
        {
            if (_sc is not { IsConnected: true } || _def == null || _announcer == null) return false;
            await PaceAsync();
            if (_sc is not { IsConnected: true } sc) return false;   // detached during the wait: presses nothing
            if (!HoldSilent(rowKey, down: true, sc))
                return false;
            long hold = _held.Begin(() => { if (sc.IsConnected) HoldSilent(rowKey, down: false, sc); });
            try
            {
                _lastWriteUtc = DateTime.UtcNow;
                await Task.Delay(holdMs);
                return true;
            }
            finally
            {
                _held.End(hold);
                _lastWriteUtc = DateTime.UtcNow;
            }
        }
        finally { _gate.Release(); }
    }

    // ---- Convenience methods for the auto-manager and the phase monitor ----

    /// <summary>Both baros to STD or QNH (live 2026-10-30: each knob's push is STD and its pull QNH, pressed again no change).</summary>
    public Task<bool> SetBaroStd(bool std) => DispatchAsync(std ? BaroStdKey : BaroQnhKey, 1);
    public Task<bool> SetLandingLights(int on) => DispatchAsync("A350_LIGHTS_EXT_LANDING", on);

    /// <summary>The nose light's selector: 0 T.O, 1 Taxi, 2 Off.</summary>
    public Task<bool> SetNoseLight(int position) => DispatchAsync("A350_LIGHTS_EXT_NOSE", position);

    /// <summary>The seat belt switch for the automation: On, or AUTO above 10,000 ft and in the cruise (the manual's walk-through: "the
    /// passenger seat belt sign can also be set to Auto"), which keeps the sign working in the descent; Off is for the stand.</summary>
    public Task<bool> SetSeatbeltSign(bool on) => Set("A350_SIGNS_SEAT_BELTS", on ? 0 : 1);
}
