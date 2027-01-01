using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Instrument Panel → Magnetos (DA40-XLS).
///
/// The Lycoming's ignition switch: one five-position key, OFF / R / L / BOTH / START, and
/// it is ALSO the starter — the START detent cranks and springs back to BOTH. So this panel
/// owns the key and the crank together, because they are one control in the cockpit and no
/// control is duplicated across panels; the Engine Start panel gets a read-only "Ignition"
/// row and points here.
///
/// Built from a cold start and a full run-up on the live aircraft at EGNX
/// (docs/da40-xls-variables.md). What the variable list does not show:
///
///  • <c>L:STARTER_SWITCH</c> is the key POSITION and on the XLS it is WRITABLE for 0–3 —
///    the opposite of the NG, where the same variable is a read-only mirror. Positions
///    decoded from the firing map: 1 is RIGHT (<c>ENG_MAG_CYL:1R</c> = 1, <c>:1L</c> = 0),
///    2 is LEFT, 3 BOTH, 4 START.
///  • ⚠️ WRITING 4 DOES NOT CRANK. It springs back to 3 within a second (the template's
///    <c>MOMENTARY_SWITCH</c> / <c>STATE_MAX_TIMER 1</c>) and the crank in <c>CODE_POS_4</c>
///    runs on a cockpit CLICK, never on an L:var write — six sustained writes turned
///    nothing over. The crank is <c>L:STARTER_SPAD:1</c>: 1 engages, 0 releases, it HOLDS,
///    and it does not auto-release on the XLS the way the NG's does. So the combo's START
///    entry writes SPAD, every other entry lets it go first (<see cref="MagnetoKeyWrite"/>), and
///    there is a Release button.
///  • The stock <c>RECIP ENG LEFT/RIGHT MAGNETO</c> read 1/1 at every position — dead. Which
///    magnetos are live is the per-cylinder firing map, <c>ENG_MAG_CYL:1L</c> / <c>:1R</c>.
///    <c>ENG_MAG_PWR</c> is NOT switch state: it read 0.85 with that magneto OFF, and rises
///    with RPM (0.75 at idle, 1.0 at 2000). It is not used here.
///  • The tachometer is <c>DISP_PROP_RPM</c>, the indication, through the Power and Levers
///    panel's row. <c>PROP_RPM_SENS:1</c> — the NG's tach — does not exist on the XLS.
///
/// THE MAG CHECK IS SPOKEN AS NUMBERS. A sighted pilot reads the drop off the needle and
/// the differential by eye; here the RPM at BOTH is remembered when the key leaves it, the
/// drop is announced once the engine has settled on one magneto, and the differential is
/// announced when the key returns to BOTH. Limits are the AFM's (175 / 50) and are spoken
/// only when exceeded. Nothing here stops the pilot doing anything — it reports.
///
/// NO SOUND ON PROGRAMMATIC WRITES: the key's WWISE events are on the clickspot. Verify by
/// readback, which the combo does by itself.
/// </summary>
public partial class CowsDA40Definition
{
    private const string MagnetosPanel = "Magnetos";

    private static Dictionary<string, SimVarDefinition> BuildMagnetoVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---------- Controls ----------

        // The key. START is offered as a combo entry because that is what the real key
        // does — turn to START and it cranks — and a combo entry that silently sprang back
        // would be a dead control. Selecting it writes the starter (see HandleMagnetoSet),
        // and the readback snaps the combo to BOTH while the Starter row says Engaged,
        // which is exactly what the hardware is doing.
        v["DA40_MAG_KEY"] = new SimVarDefinition
        {
            Name = "STARTER_SWITCH",
            DisplayName = "Ignition Key",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [DA40MagnetoCheck.PositionOff] = "Off",
                [DA40MagnetoCheck.PositionRight] = "Right",
                [DA40MagnetoCheck.PositionLeft] = "Left",
                [DA40MagnetoCheck.PositionBoth] = "Both",
                [DA40MagnetoCheck.PositionStart] = "Start"
            }
        };

        v["DA40_MAG_RELEASE"] = new SimVarDefinition
        {
            Name = "DA40_MAG_RELEASE",
            DisplayName = "Release Starter",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        // ---------- Status ----------

        v["DA40_MAG_STARTER"] = new SimVarDefinition
        {
            Name = "GENERAL ENG STARTER:1",
            DisplayName = "Starter",
            Type = SimVarType.SimVar,
            Units = "bool",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "Disengaged",
                [1] = "Engaged"
            }
        };

        // The firing map, cylinder 1, one row per magneto. This is the switch truth on
        // this aeroplane; the stock magneto simvars are not.
        v["DA40_MAG_LEFT_LIVE"] = new SimVarDefinition
        {
            Name = "ENG_MAG_CYL:1L",
            DisplayName = "Left Magneto",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Firing" }
        };

        v["DA40_MAG_RIGHT_LIVE"] = new SimVarDefinition
        {
            Name = "ENG_MAG_CYL:1R",
            DisplayName = "Right Magneto",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Firing" }
        };

        // The tachometer, DA40_XLS_RPM, is owned by the Power and Levers panel and shared
        // here: the drop announcer needs the RPM at the moment the key leaves BOTH, and a
        // callback cannot request anything, so it must be the one batched key on that
        // SimVar - a second batched key on the same name corrupts the whole batch.

        return v;
    }

    private static readonly List<string> MagnetoControls = new()
    {
        "DA40_MAG_KEY",
        "DA40_MAG_RELEASE"
    };

    private static readonly List<string> MagnetoDisplay = new()
    {
        "DA40_MAG_STARTER",
        "DA40_MAG_LEFT_LIVE",
        "DA40_MAG_RIGHT_LIVE",
        "DA40_XLS_RPM"
    };

    /// <summary>
    /// Magnetos writes. Positions 0–3 let go of the starter and turn the key itself
    /// (<see cref="MagnetoKeyWrite"/>), through the calculator path and uniquified — the same
    /// position twice running is a byte-identical string and the second would be dropped. START
    /// goes to the starter, not the key (see the file comment); a bare "button pressed" from the
    /// reader says nothing about whether the engine is being cranked, which is the whole question,
    /// so it speaks — the same deliberate exception the NG's start key makes. Turning the key back
    /// from START says that the starter is released, which "Both" from the reader does not.
    /// </summary>
    private bool HandleMagnetoSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        switch (varKey)
        {
            case "DA40_MAG_KEY":
                int position = (int)Math.Round(value);
                if (position == DA40MagnetoCheck.PositionStart)
                {
                    simConnect.ExecuteCalculatorCodeUnique("1 (>L:STARTER_SPAD:1)");
                    _starterHeld = true;
                    _starterHeldAtMs = Environment.TickCount64;
                    announcer.AnnounceImmediate("Cranking");
                    return true;
                }
                if (position < DA40MagnetoCheck.PositionOff || position > DA40MagnetoCheck.PositionBoth)
                    return true;
                simConnect.ExecuteCalculatorCodeUnique(MagnetoKeyWrite(position));
                if (_starterHeld && StarterLetGoElsewhere(simConnect.GetCachedVariableValue("DA40_MAG_STARTER"),
                        _magLastPosition, Environment.TickCount64 - _starterHeldAtMs))
                    _starterHeld = false;
                if (_starterHeld)
                    // Not "engine running" with the key turned to OFF: it is about to stop.
                    AnnounceStarterReleased(announcer, sayRunning: position != DA40MagnetoCheck.PositionOff);
                return true;

            case "DA40_MAG_RELEASE":
                simConnect.ExecuteCalculatorCodeUnique("0 (>L:STARTER_SPAD:1)");
                AnnounceStarterReleased(announcer, sayRunning: true);
                return true;
        }

        return false;
    }

    /// <summary>MSFSBA is holding the key in START: set by the combo's START, cleared by whatever lets go.</summary>
    private bool _starterHeld;
    private long _starterHeldAtMs;

    /// <summary>How long after START the starter's row, on the 1 s batch, may still show it off.</summary>
    private const long StarterRowSettleMs = 3000;

    /// <summary>
    /// Whether a crank started here has already ended in the cockpit, on BOTH. The key cannot tell: a crank bounces it
    /// through BOTH every second (DA40X-11). The starter itself can, once its row has had time to follow the press.
    /// </summary>
    internal static bool StarterLetGoElsewhere(double? starter, int keyPosition, long msSinceStart)
        => starter is < 0.5 && keyPosition == DA40MagnetoCheck.PositionBoth && msSinceStart >= StarterRowSettleMs;

    /// <summary>
    /// The key turned to OFF, R, L or BOTH, letting go of START first.
    ///
    /// ⚠️ TURNING THE KEY ALONE DOES NOT STOP A CRANK. While <c>STARTER_SPAD:1</c> is set the model keeps the starter
    /// held and puts the key back in START, engine running or not (Inputs.xml PRESET_ENGINE); seen live 2026-12-30 as
    /// "WARNING: STARTER" after START and then BOTH. <c>SET_STARTER1_HELD</c> 0 is what the cockpit's own key does in
    /// each of these four positions (CODE_POS_0 to 3). One string, so the model never runs between them.
    /// </summary>
    internal static string MagnetoKeyWrite(int position) => FormattableString.Invariant(
        $"0 (>L:STARTER_SPAD:1) 0 (>K:SET_STARTER1_HELD) {position} (>L:STARTER_SWITCH)");

    private void AnnounceStarterReleased(ScreenReaderAnnouncer announcer, bool sayRunning)
    {
        _starterHeld = false;
        announcer.AnnounceImmediate(sayRunning && _magRpmNow >= DA40MagnetoCheck.RunningRpm
            ? "Starter released, engine running"
            : "Starter released");
    }

    // ==================================================================================
    // The mag check, spoken
    // ==================================================================================

    /// <summary>
    /// How often the settle is checked while a side is pending. When the drop is read is
    /// <see cref="DA40MagnetoSettle"/>'s decision: the needle has stopped moving, never a fixed
    /// time (DA40X-12).
    /// </summary>
    private const int MagnetoSettlePollMs = 250;
    private readonly DA40MagnetoSettle _magSettle = new();

    private double _magRpmNow;
    private double _magRpmBefore;
    private long _magRpmAtMs;
    private int _magLastPosition = -1;
    private double _magBaselineRpm;
    private int _magPendingPosition = -1;
    private int? _magDropLeft;
    private int? _magDropRight;
    private System.Windows.Forms.Timer? _magSettleTimer;
    private ScreenReaderAnnouncer? _magAnnouncer;

    /// <summary>
    /// Watches the key and the tachometer. The key's own change is the generic announcer's to
    /// speak ("Right", "Left", "Both"), and the drop is an extra call-out on top of it, made from
    /// the settle timer, so this returns FALSE, with one exception: the crank's own movement.
    ///
    /// ⚠️ While <c>STARTER_SPAD:1</c> cranks, the key bounces START → BOTH → START every second
    /// (the template's one-second spring-back, then the crank sets START again; DA40X-11). A
    /// sighted pilot sees a key held in START, and the crank speaks for itself ("Cranking",
    /// "Starter released"). So a move INTO Start, and Start back to Both, returns TRUE: handled,
    /// silent. Every other position still speaks.
    /// </summary>
    private bool NoteMagnetoChange(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        if (varKey == "DA40_XLS_RPM")
        {
            long now = Environment.TickCount64;
            _magRpmBefore = _magRpmNow;
            _magRpmNow = value;
            _magRpmAtMs = now;
            _magSettle.Sample(value, now);
            return false;
        }

        if (varKey != "DA40_MAG_KEY") return false;

        _magAnnouncer = announcer;
        int position = (int)Math.Round(value);
        int previous = _magLastPosition;
        _magLastPosition = position;

        // A crank only ever shows START and BOTH, so somewhere else the key was turned in the cockpit.
        if (position != previous && position < DA40MagnetoCheck.PositionBoth) _starterHeld = false;

        // A first reading is not a change.
        if (previous < 0) return false;

        bool crankMovement = position == DA40MagnetoCheck.PositionStart
            || (previous == DA40MagnetoCheck.PositionStart && position == DA40MagnetoCheck.PositionBoth);

        if (DA40MagnetoCheck.IsSingleMagneto(position))
        {
            // Leaving BOTH: remember the RPM the engine was doing on both magnetos. Going
            // straight from one side to the other keeps the baseline already taken. START fires on both too.
            if (previous is DA40MagnetoCheck.PositionBoth or DA40MagnetoCheck.PositionStart)
                _magBaselineRpm = DA40MagnetoCheck.BaselineRpm(_magRpmNow, _magRpmAtMs, _magRpmBefore, Environment.TickCount64);

            // A stopped engine is being prepared, not checked.
            if (_magBaselineRpm < DA40MagnetoCheck.RunningRpm) return false;

            _magPendingPosition = position;
            RestartMagnetoSettle();
            return false;
        }

        // Any other position ends a pending side read.
        _magSettleTimer?.Stop();
        _magSettle.Cancel();
        _magPendingPosition = -1;

        if (position == DA40MagnetoCheck.PositionBoth
            && _magDropLeft.HasValue && _magDropRight.HasValue)
        {
            SpeakMagneto(DA40MagnetoCheck.DescribeDifferential(_magDropLeft.Value, _magDropRight.Value));
        }

        if (position != DA40MagnetoCheck.PositionBoth || (_magDropLeft.HasValue && _magDropRight.HasValue))
        {
            _magDropLeft = null;
            _magDropRight = null;
        }

        return crankMovement;
    }

    private void RestartMagnetoSettle()
    {
        _magSettle.Start(Environment.TickCount64);
        if (_magSettleTimer == null)
        {
            _magSettleTimer = new System.Windows.Forms.Timer { Interval = MagnetoSettlePollMs };
            _magSettleTimer.Tick += (_, _) =>
            {
                if (_magSettle.IsDue(Environment.TickCount64)) UnderLoadSettle(_magAnnouncer, FlushMagnetoSettle);
            };
        }

        _magSettleTimer.Stop();
        _magSettleTimer.Start();
    }

    private void FlushMagnetoSettle()
    {
        _magSettleTimer?.Stop();
        _magSettle.Cancel();
        int position = _magPendingPosition;
        _magPendingPosition = -1;
        if (!DA40MagnetoCheck.IsSingleMagneto(position)) return;

        int drop = DA40MagnetoCheck.Drop(_magBaselineRpm, _magRpmNow);
        if (position == DA40MagnetoCheck.PositionLeft) _magDropLeft = drop;
        else _magDropRight = drop;

        SpeakMagneto(DA40MagnetoCheck.DescribeSide(position, _magBaselineRpm, _magRpmNow));
    }

    /// <summary>
    /// ⚠️ THE Ctrl+M MUTE IS CHECKED HERE, not left to the caller: this speaks from a
    /// timer, outside the wrap that gates ProcessSimVarUpdate. The key's own row is the
    /// mute — un-tick "Ignition Key" and the drop goes quiet with it. Immediate, not queued:
    /// it is the number the pilot is sitting waiting for.
    /// </summary>
    private void SpeakMagneto(string text)
    {
        if (_magAnnouncer == null) return;
        if (Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet.Contains("DA40_MAG_KEY")) return;
        _magAnnouncer.AnnounceImmediate(text);
    }

    /// <summary>Stops the settle timer. Called when the aircraft is switched away.</summary>
    private void StopMagnetoAnnounce()
    {
        try { _magSettleTimer?.Stop(); _magSettleTimer?.Dispose(); } catch { }
        _magSettleTimer = null;
        _magSettle.Cancel();
        _magPendingPosition = -1;
        _magLastPosition = -1;
        _starterHeld = false;
        _magDropLeft = null;
        _magDropRight = null;
        _magAnnouncer = null;
    }
}
