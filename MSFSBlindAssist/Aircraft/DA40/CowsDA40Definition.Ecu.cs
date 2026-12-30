using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Instrument Panel → ECU (DA40-NG only).
///
/// The AE300 is FADEC-controlled by two redundant ECUs (A and B). The pilot has two
/// controls — the VOTER switch and the ECU TEST button — and the AFM before-takeoff
/// check runs the test once per ECU.
///
/// The held button. ECU_TEST:1 is declared in the model as ASOBO_GT_Push_Button_Held, whose
/// template drains it to 0 within a few frames, so a single write does not run the test: the
/// value must be re-written for the whole press, which is what <see cref="HoldLVar"/> does.
/// During the test the propeller cycles twice, once per ECU, as the POH describes, then
/// settles back to idle.
///
/// ECU_TEST:1 rarely reads back the value written, because of that drain. Any "is it pressed"
/// test must therefore be a threshold, never an equality.
///
/// The stage machine advances only when the SENSED propeller speed (PROP_RPM_SENS:1)
/// reaches 1890 rpm. If the engine cannot reach it the test loops between the first two
/// stages instead of progressing — seen live — which is why that value is on the scan.
///
/// The voter. L:ECU_VOTER:1 is 0 = ECU A, 1 = AUTO, 2 = ECU B (DA40E-1). ⚠️ The model's tooltips
/// (ANIMTIP_0 "ECU B", ANIMTIP_2 "ECU A") have A and B swapped and were followed here until
/// 2026-12-30: at 0 the switch points up at the printed ECU A and ECU A runs, at 2 it points down
/// at ECU B and ECU B runs (cockpit switch moved with the mouse, photographed). L:STATE_VOTER
/// mirrors the value one frame later.
///
/// PRECONDITIONS ARE REPORTED, NEVER ENFORCED. The AFM lists five conditions for the
/// test (power lever idle, voter auto, propeller below 1100 rpm, weight on wheels,
/// gearbox above 35 °C — the checklist recommends 38). All five are readable, so the
/// status display shows each with its live value and the panel can say which one is not
/// met. Nothing here refuses to run the test: a sighted pilot can press the button at
/// any time and so can this one.
///
/// FAILURES. The POH distinguishes unlatched (clears itself) from latched (does not)
/// errors, and the airframe models both: FADEC_ECU_FAIL_A/B against
/// FADEC_ECU_FAIL_LATCH_A/B. Verified live — an ECU A FAIL raised by cycling the engine
/// master does not clear via the voter cycle the POH prescribes for unlatched errors,
/// only by the MFD "Reset: ECU".
/// </summary>
public partial class CowsDA40Definition
{
    private const string EcuPanel = "ECU";

    /// <summary>AFM: gearbox minimum for the ECU test. The checklist recommends 38.</summary>
    private const double EcuTestGearboxMinC = 38.0;

    /// <summary>AFM: the test needs the propeller below this.</summary>
    private const double EcuTestMaxPropRpm = 1100.0;

    /// <summary>
    /// POH: "Hold the button down until all CAS messages are gone and the engine has
    /// rested at idle. The test takes around 20-25s."
    ///
    /// ⚠️ It takes 30.6 seconds in COWS 1.2.0, and letting go early resets the whole test. Timed
    /// live on the NG (2026-10-05): stage 0.5 at 0.6 s, ECU A to 15.0 s, ECU B from 15.6 s,
    /// complete (stage 10) at 30.6 s. So never a fixed time: the button is held until the model
    /// reports the test COMPLETE (<see cref="NoteEcuTestStage"/>) and released then - holding
    /// past the end is harmless, the stage stays at 10 until it is let go. This is the first
    /// ceiling, which every stage change extends (<see cref="EcuTestStageGraceMs"/>).
    /// </summary>
    internal const int EcuTestHoldMs = 45000;

    /// <summary>
    /// How much every stage change extends the hold (<see cref="EcuTestHoldUntil"/>), up to
    /// <see cref="EcuTestMaxHoldMs"/>: the spin-up stage alone can take 36 s (measured live,
    /// 2026-10-19), so 45 s is not always enough. A hold that ends short of Complete says so
    /// (<see cref="EcuTestStoppedText"/>).
    /// </summary>
    internal const int EcuTestStageGraceMs = 20000;
    internal const int EcuTestMaxHoldMs = 120000;

    /// <summary>Where the hold ends after a stage change at <paramref name="nowTicks"/>. Pure for the suite.</summary>
    internal static long EcuTestHoldUntil(long startedTicks, long nowTicks, long currentUntil)
        => Math.Min(startedTicks + EcuTestMaxHoldMs, Math.Max(currentUntil, nowTicks + EcuTestStageGraceMs));

    internal static string EcuTestStoppedText(double seconds, string stage)
        => FormattableString.Invariant($"ECU test released after {Math.Round(seconds):0} seconds, not complete: {stage}");

    /// <summary>The last stage the model reported, for a release short of Complete.</summary>
    private double _ecuLastStage = -1;

    /// <summary>How long the whole test takes, measured (above) - for the elapsed row.</summary>
    private const int EcuTestTypicalMs = 31000;

    /// <summary>The model's last stage: the test has finished and the engine is at idle.</summary>
    internal const double EcuTestCompleteStage = DA40EcuTestResult.CompleteStage;

    /// <summary>
    /// The OTHER hold on the same button, and the aeroplane's own way out of a flat
    /// aircraft.
    ///
    /// From the DA40's shipped Tips and Help page, word for word: "Reseting
    /// failures/Charging battery - Press and hold the ECU test button for 10 seconds with
    /// the engine master turned off." One button, two functions, told apart by the engine
    /// master and the duration.
    ///
    /// The COWS state system saves the cockpit into STATE_* variables and restores it on
    /// load, so an aeroplane parked with flat batteries comes back flat every time and
    /// nothing will crank - and reloading does not help, because the state reloads with it.
    /// The Reset panel and the State Saving option are two ways round it; this is the
    /// aircraft's own documented way.
    /// </summary>
    private const int EcuResetHoldMs = 10000;

    private static Dictionary<string, SimVarDefinition> BuildEcuVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---------- Controls ----------

        v["DA40_ECU_VOTER"] = new SimVarDefinition
        {
            Name = "ECU_VOTER:1",
            DisplayName = "ECU Voter",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            // The panel's print and the ECU that runs, never the model's ANIMTIPs (DA40E-1).
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "ECU A",
                [1] = "Auto",
                [2] = "ECU B"
            }
        };

        // The same physical button, held for ten seconds with the engine master OFF. See
        // EcuResetHoldMs for the aircraft's own wording and for why it matters so much.
        v["DA40_ECU_RESET_HOLD"] = new SimVarDefinition
        {
            Name = "DA40_ECU_RESET_HOLD",
            DisplayName = "Reset Failures and Charge Battery",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        v["DA40_ECU_TEST"] = new SimVarDefinition
        {
            Name = "DA40_ECU_TEST",
            DisplayName = "ECU Test",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Never,
            RenderAsButton = true,
            SuppressRestingButtonState = true,
            IsAnnounced = false
        };

        // ---------- Status ----------

        v["DA40_ECU_TEST_ACTIVE"] = new SimVarDefinition
        {
            Name = "FADEC_ECUTEST_ACTIVE:1",
            DisplayName = "ECU Test",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "Not running",
                [1] = "Running"
            }
        };

        // Decoded from the model's ECUTEST1 macro rather than shown as a bare number.
        // The sequence swaps to the other ECU, drives the propeller up and down twice,
        // then restores the original ECU and repeats — hence "once per ECU" in the POH.
        v["DA40_ECU_TEST_STEP"] = new SimVarDefinition
        {
            Name = "FADEC_ECUTEST_STEP:1",
            DisplayName = "ECU Test Stage",
            Type = SimVarType.LVar,
            // Delivered (silent - SilentCachedReadouts) so the button is let go when the
            // test completes, never after a fixed time.
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0]   = "Not running",
                [0.5] = "Starting, spinning up",
                [1]   = "Checking governor, first ECU",
                [2]   = "Spinning up",
                [3]   = "Winding down",
                [4]   = "Changing over",
                [5]   = "Spinning up, second ECU",
                [6]   = "Checking governor, second ECU",
                [7]   = "Spinning up",
                [8]   = "Winding down",
                [9]   = "Finishing",
                [EcuTestCompleteStage] = "Complete"
            }
        };

        // NOT an elapsed-test timer. In the model this counts up only during stages 1
        // and 6, half a unit per tick, and RESETS when the stage advances — so it reads
        // zero for most of the test, which is correct. It is a governor-response
        // watchdog: reaching 4 is what LATCHES an ECU fail. Labelled for what it is.
        v["DA40_ECU_TEST_WATCHDOG"] = new SimVarDefinition
        {
            Name = "FADEC_ECUTEST_TIMER:1",
            DisplayName = "Governor Watchdog",
            Type = SimVarType.LVar,
            // "number": an L:var is a raw number (DA40S-3).
            Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            Format = "F1"
        };

        // MSFSBA's own elapsed timer for the press — the thing a pilot actually wants,
        // since the airframe exposes no whole-test clock. Bound to the active flag so it
        // refreshes with the rest of the panel; the text comes from TryGetDisplayOverride.
        v["DA40_ECU_TEST_ELAPSED"] = new SimVarDefinition
        {
            Name = "FADEC_ECUTEST_ACTIVE:1",
            DisplayName = "ECU Test Elapsed",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true
        };

        // ⚠️ The flags these hang on are not a result (DA40EcuTestResult): they are 1 through every
        // healthy test and 0 otherwise. The rows show, and NoteEcuTestStage speaks, what the test's
        // stage and the ECUs' faults say. They stay delivered for their Ctrl+M rows and for the
        // First Officer, which reads them only after a test it saw complete.
        AddFlag(v, "DA40_ECU_TEST_FAIL_A", "FADEC_ECUTEST_FAIL_A:1", "ECU A Test Result", "Pass", "Fail");
        AddFlag(v, "DA40_ECU_TEST_FAIL_B", "FADEC_ECUTEST_FAIL_B:1", "ECU B Test Result", "Pass", "Fail");
        AddFlag(v, "DA40_ECU_FAIL_A", "FADEC_ECU_FAIL_A:1", "ECU A", "Normal", "Fail");
        AddFlag(v, "DA40_ECU_FAIL_B", "FADEC_ECU_FAIL_B:1", "ECU B", "Normal", "Fail");
        // Delivered (silent - SilentCachedReadouts): a fault during the test is its failure.
        foreach (string k in new[] { "DA40_ECU_FAIL_A", "DA40_ECU_FAIL_B" })
        {
            v[k].UpdateFrequency = UpdateFrequency.Continuous;
            v[k].IsAnnounced = true;
        }
        // Latched failures cannot be cleared by the voter cycle — only Reset: ECU on the MFD.
        AddFlag(v, "DA40_ECU_LATCH_A", "FADEC_ECU_FAIL_LATCH_A:1", "ECU A Fault Latched", "No", "Yes, latched");
        AddFlag(v, "DA40_ECU_LATCH_B", "FADEC_ECU_FAIL_LATCH_B:1", "ECU B Fault Latched", "No", "Yes, latched");

        // The Hobbs meter, which has its own VCockpit gauge beside the two G1000 screens.
        //
        // Never the MFD Engine page's "Total Service", which read 0.0 hours while L:HOBBS
        // read 45.9 on the same airframe.
        AddReadout(v, "DA40_HOBBS", "HOBBS", "Hobbs Meter", "hours", "F1");

        // Counted in MINUTES (Logic 1862 adds a sixtieth once a second), said in hours.
        AddReadout(v, "DA40_ECU_RUNTIME_A", "STATE_ECU_A_RUNTIME:1", "ECU A Runtime", "number", "F1");
        AddReadout(v, "DA40_ECU_RUNTIME_B", "STATE_ECU_B_RUNTIME:1", "ECU B Runtime", "number", "F1");
        v["DA40_ECU_RUNTIME_A"].Scale = 1 / 60.0;
        v["DA40_ECU_RUNTIME_B"].Scale = 1 / 60.0;

        // The five AFM preconditions, each shown with its live value so the pilot can see
        // which one is short rather than being told "not ready".
        // ONE propeller reading, not two. PROP_RPM_SENS:1 is the sensed speed the stage
        // machine actually gates on (it will not advance out of a spin-up stage until this
        // reaches 1890 rpm, and the test loops if the engine cannot get there — seen live).
        // DISP_PROP_RPM tracks it within about 10 rpm, so showing both would be two nearly
        // identical numbers.
        AddReadout(v, "DA40_ECU_PROP_SENSED", "PROP_RPM_SENS:1", "Propeller RPM", "rpm", "F0");

        AddReadout(v, "DA40_ECU_PRE_GEARBOX", "DISP_GT", "Gearbox Temperature", "celsius", "F0");
        AddReadout(v, "DA40_ECU_PRE_POWER_LEVER", "FADEC_POWER_LEVER:1", "Power Lever", "percent", "F0");

        v["DA40_ECU_PRE_ON_GROUND"] = new SimVarDefinition
        {
            Name = "SIM ON GROUND",
            DisplayName = "Weight On Wheels",
            Type = SimVarType.SimVar,
            Units = "bool",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Airborne", [1] = "On ground" }
        };

        return v;
    }

    /// <summary>Read-only two-state flag readout.</summary>
    private static void AddFlag(Dictionary<string, SimVarDefinition> v, string key,
        string lvar, string display, string offText, string onText)
    {
        v[key] = new SimVarDefinition
        {
            Name = lvar,
            DisplayName = display,
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsReadOnlyStatus = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = offText, [1] = onText }
        };
    }

    private static readonly List<string> EcuControls = new()
    {
        "DA40_ECU_VOTER",
        "DA40_ECU_TEST",
        "DA40_ECU_RESET_HOLD"
    };

    private static readonly List<string> EcuDisplay = new()
    {
        "DA40_ECU_TEST_ACTIVE",
        "DA40_ECU_TEST_STEP",
        "DA40_ECU_TEST_ELAPSED",
        "DA40_ECU_TEST_WATCHDOG",
        "DA40_ECU_TEST_FAIL_A",
        "DA40_ECU_TEST_FAIL_B",
        "DA40_ECU_FAIL_A",
        "DA40_ECU_FAIL_B",
        "DA40_ECU_LATCH_A",
        "DA40_ECU_LATCH_B",
        "DA40_HEALTH_BLOCK",
        "DA40_HEALTH_OIL",
        "DA40_HEALTH_FUEL",
        "DA40_HEALTH_PUMP1",
        "DA40_HEALTH_PUMP2",
        "DA40_HOBBS",
        "DA40_ECU_RUNTIME_A",
        "DA40_ECU_RUNTIME_B",
        // Preconditions last — the pilot reads down to them when the test will not run.
        "DA40_ECU_PRE_POWER_LEVER",
        "DA40_ECU_PROP_SENSED",
        "DA40_ECU_PRE_GEARBOX",
        "DA40_ECU_PRE_ON_GROUND"
    };

    // ==================================================================================
    // Held L-var writer
    // ==================================================================================

    /// <summary>When the ECU test button was pressed, for the elapsed readout.</summary>
    private long _ecuTestStartedTicks;

    /// <summary>When the press ended, so "finished" reports time since the END.</summary>
    private long _ecuTestEndedTicks;

    /// <summary>
    /// What a held Asobo push button (<c>ASOBO_GT_Push_Button_Held</c>: the ECU test, the gyro cage)
    /// is written to while held: 2, what COWS's OWN key bindings write (<c>MAGNETO1_START</c> writes
    /// <c>2 (&gt;L:ECU_TEST:1)</c>, <c>ATTITUDE_CAGE_BUTTON</c> <c>2 (&gt;L:ATT_CAGE)</c>). The model tests
    /// the variable for non-zero and the template drains it a third per frame, so 2 survives six
    /// frames between rewrites where 1 survives three.
    ///
    /// ⚠️ Never 1: three frames at a high frame rate are shorter than one WinForms tick (~15.6 ms)
    /// plus any pause on the UI thread, so the button reads 0 between rewrites, the model restarts
    /// the test, and it never gets past "spinning up" (measured live, 2026-10-20).
    /// </summary>
    internal const double HeldButtonPressValue = 2;

    /// <summary>One timer for every held control; it runs while anything is held.</summary>
    private System.Windows.Forms.Timer? _holdTimer;
    private SimConnectManager? _holdSim;
    private readonly DA40HoldSet _holds = new();

    /// <summary>
    /// Holds an L:var at <paramref name="value"/> for <paramref name="holdMs"/> by re-writing it
    /// every ~15 ms, then releases it to 0.
    ///
    /// This exists because a whole class of COWS DA40 controls (ECU_TEST:1, ATT_CAGE,
    /// FUEL_SELECTOR_WIRE_CUT, the trim buttons) are declared as *_Held / momentary in
    /// the model, which takes the value back to 0 by itself. A single SetLVar does not last as a
    /// press (measured: ATT_CAGE written once reads back 0), so the existing press/release
    /// helpers — which send two H: events, or write once and wait — cannot drive them.
    ///
    /// One hold PER VAR (<see cref="DA40HoldSet"/>): a second press of the same control
    /// replaces the first, so a stray double-press cannot leave it stuck down, while a
    /// press of a different control does not cut the ECU test short.
    /// </summary>
    private void HoldLVar(string lvar, int holdMs, SimConnectManager simConnect,
        Action? onComplete = null, double value = 1)
    {
        _holdSim = simConnect;
        if (_holds.Start(lvar, Environment.TickCount64 + holdMs, onComplete, value))
            Log.Debug("DA40", $"Re-pressed L:{lvar}; the earlier press does not complete");

        simConnect.SetLVar(lvar, value);

        if (_holdTimer == null)
        {
            // ⚠️ 15 ms, never slower (DA40-13). The held-button template drains its variable a
            // third per frame (measured: 1, 0.667, 0.333, 0 - gone in three frames, ~36 ms at
            // 83 fps), so a 40 ms rewrite lets it reach 0 between writes, and the ECU test's
            // 2 Hz check reads that 0 and restarts the test. 15 ms is about the finest a
            // WinForms timer ticks.
            _holdTimer = new System.Windows.Forms.Timer { Interval = 15 };
            _holdTimer.Tick += (_, _) => TickHolds();
            _holdTimer.Start();
        }

        Log.Debug("DA40", $"Holding L:{lvar} for {holdMs} ms");
    }

    private void TickHolds()
    {
        var sim = _holdSim;
        if (sim == null) { StopHoldTimer(); return; }

        try
        {
            var (write, release, complete) = _holds.Tick(Environment.TickCount64, sim.IsConnected);
            foreach (string lvar in write) sim.SetLVar(lvar, _holds.ValueOf(lvar));
            foreach (string lvar in release) WriteReleased(sim, lvar);
            if (_holds.IsEmpty) StopHoldTimer();
            foreach (var done in complete) done();
        }
        catch (Exception ex)
        {
            Log.Debug("DA40", $"Held-write tick failed: {ex.Message}");
            ReleaseAllHeldLVars();
        }
    }

    private void WriteReleased(SimConnectManager sim, string lvar)
    {
        if (lvar == "ECU_TEST:1") _ecuTestEndedTicks = Environment.TickCount64;
        try { if (sim.IsConnected) sim.SetLVar(lvar, 0); } catch { /* release must never throw */ }
        Log.Debug("DA40", $"Released L:{lvar}");
    }

    private void StopHoldTimer()
    {
        if (_holdTimer == null) return;
        _holdTimer.Stop();
        _holdTimer.Dispose();
        _holdTimer = null;
    }

    /// <summary>
    /// Lets go of the ECU test button the moment the model reports the test complete,
    /// which is what the POH means by holding it "until ... the engine has rested at idle".
    /// </summary>
    private void NoteEcuTestStage(string varKey, double value,
        Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (varKey is "DA40_ECU_FAIL_A" or "DA40_ECU_FAIL_B")
        {
            _ecuTestResult.NoteFault(varKey == "DA40_ECU_FAIL_A" ? 0 : 1, value >= 0.5, Environment.TickCount64);
            SayEcuTestFailure(announcer);
            return;
        }
        if (varKey != "DA40_ECU_TEST_STEP") return;
        bool moved = Math.Abs(value - _ecuLastStage) > 0.01;
        _ecuLastStage = value;
        bool held = _holds.IsHeld("ECU_TEST:1");
        bool completed = _ecuTestResult.NoteStage(value, Environment.TickCount64);
        SayEcuTestFailure(announcer);
        // The press said "ECU test running"; the end is what a sighted pilot sees as the
        // CAS messages clearing and the engine settling at idle, and both ECUs passing.
        if (completed || (held && value >= EcuTestCompleteStage))
        {
            var muted = Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet;
            string? said = DA40EcuTestResult.CompletedText(!muted.Contains("DA40_ECU_TEST_STEP"),
                !muted.Contains("DA40_ECU_TEST_FAIL_A"), !muted.Contains("DA40_ECU_TEST_FAIL_B"));
            if (said != null) announcer?.AnnounceImmediate(said);
        }
        if (!held) return;
        if (value < EcuTestCompleteStage)
        {
            // Still going: a stage change keeps the button down for the next one (above).
            if (moved && value > 0)
            {
                long now = Environment.TickCount64;
                _holds.ExtendTo("ECU_TEST:1", EcuTestHoldUntil(_ecuTestStartedTicks, now, 0));
            }
            return;
        }
        ReleaseHeldLVar("ECU_TEST:1");
        EcuTestCompletedTicks = Environment.TickCount64;
    }

    /// <summary>The ECU test's result, per ECU, from its stage and the ECUs' faults.</summary>
    private readonly DA40EcuTestResult _ecuTestResult = new();

    /// <summary>Says an ECU failing the test, once, as its row reads.</summary>
    private void SayEcuTestFailure(Accessibility.ScreenReaderAnnouncer? announcer)
    {
        var muted = Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet;
        if (_ecuTestResult.TakeFailure(0) && !muted.Contains("DA40_ECU_TEST_FAIL_A"))
            announcer?.AnnounceImmediate("ECU A Test Result: Fail");
        if (_ecuTestResult.TakeFailure(1) && !muted.Contains("DA40_ECU_TEST_FAIL_B"))
            announcer?.AnnounceImmediate("ECU B Test Result: Fail");
    }

    /// <summary>Lets go of one held control without completing it.</summary>
    private void ReleaseHeldLVar(string lvar)
    {
        if (_holds.Release(lvar) && _holdSim != null) WriteReleased(_holdSim, lvar);
        if (_holds.IsEmpty) StopHoldTimer();
    }

    /// <summary>
    /// The First Officer's ECU test is being abandoned (its flow stopped, its window closed): the
    /// button is let go now rather than at the end of its hold, completing nothing. A press of any
    /// other control is left alone.
    /// </summary>
    internal void ReleaseEcuTestHold() => ReleaseHeldLVar("ECU_TEST:1");

    /// <summary>When the model last reported the ECU test Complete and the button was let go for
    /// it (<see cref="Environment.TickCount64"/>), 0 when never: the First Officer's verdict, which
    /// the stage alone cannot give once it has dropped back.</summary>
    internal long EcuTestCompletedTicks { get; private set; }

    /// <summary>Whether the ECU test button is being held right now.</summary>
    internal bool EcuTestHeld => _holds.IsHeld("ECU_TEST:1");

    /// <summary>Lets go of everything held, completing nothing — the aircraft is being left.</summary>
    private void ReleaseAllHeldLVars()
    {
        StopHoldTimer();
        var sim = _holdSim;
        foreach (string lvar in _holds.ReleaseAll())
            if (sim != null) WriteReleased(sim, lvar);
    }

    /// <summary>
    /// Reports which ECU test preconditions are not met, in the AFM's own terms and with
    /// the live value that fails. Returns an empty list when the test should run.
    /// This is spoken; it never blocks the button.
    /// </summary>
    private static List<string> EcuTestBlockers(SimConnectManager simConnect)
    {
        var blockers = new List<string>();

        // ⚠️ Cached keys only, each a literal so CowsDA40LiveControlFindingsTests can check it
        // is delivered. Never the ECU panel's own DA40_ECU_PRE_* rows: they are OnRequest, read
        // only while that panel is open, so pressed from anywhere else this would report "not
        // on the ground, gearbox 0 degrees". The same indications, from keys that are always
        // delivered:
        double powerLever = simConnect.GetCachedVariableValue("DA40_POWER_LEVER_SET") ?? 0;
        double propRpm = simConnect.GetCachedVariableValue("DA40_POWER_RPM") ?? 0;
        double gearbox = simConnect.GetCachedVariableValue("DA40_START_GEARBOX_TEMP") ?? 0;
        double voter = simConnect.GetCachedVariableValue("DA40_ECU_VOTER") ?? 0;
        double onGround = simConnect.GetCachedVariableValue("SIM_ON_GROUND") ?? 0;

        if (powerLever > 1) blockers.Add($"power lever {powerLever:0} percent, not idle");
        if (voter != 1) blockers.Add("voter not in auto");
        if (propRpm >= EcuTestMaxPropRpm) blockers.Add($"propeller {propRpm:0} rpm, needs below {EcuTestMaxPropRpm:0}");
        if (onGround < 0.5) blockers.Add("not on the ground");
        if (gearbox < EcuTestGearboxMinC) blockers.Add($"gearbox {gearbox:0} degrees, needs {EcuTestGearboxMinC:0}");

        return blockers;
    }

    /// <summary>
    /// Why the ECU test button would do the OTHER of its two functions, or null (DA40E-7). The
    /// engine master picks: on, the ECU test; off, the 10 s reset and charge. Each control refuses
    /// the side that is not its own: pressed with the master off, the test control would say "ECU
    /// test held" while the aeroplane reset and charged. An undelivered master refuses nothing.
    /// </summary>
    internal static string? EcuButtonRefusal(bool testControl, double? engineMaster)
    {
        if (engineMaster is not double m) return null;
        bool on = m > 0.5;
        if (testControl && !on)
            return "Engine master is off. This button resets latched failures and charges the batteries instead.";
        if (!testControl && on)
            return "Engine master is on. This button runs the ECU test instead.";
        return null;
    }

    private bool HandleEcuSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        switch (varKey)
        {
            case "DA40_ECU_VOTER":
                simConnect.SetLVar("ECU_VOTER:1", value);
                return true;

            case "DA40_ECU_TEST":
            {
                string? wrongSide = EcuButtonRefusal(testControl: true,
                    simConnect.GetCachedVariableValue("DA40_START_ENGINE_MASTER"));
                if (wrongSide != null) { announcer.AnnounceImmediate(wrongSide); return true; }

                // Say what is not met, then run it anyway — the pilot decides.
                var blockers = EcuTestBlockers(simConnect);
                announcer.AnnounceImmediate(blockers.Count == 0
                    ? "ECU test running."
                    // Not "running": with a condition unmet the aeroplane does not start the
                    // sequence (measured: gearbox 29 C, step stayed 0 through the hold).
                    : "ECU test held. Not met: " + string.Join(", ", blockers) + ".");

                _ecuTestResult.NewPress();
                _ecuTestStartedTicks = Environment.TickCount64;
                _ecuTestEndedTicks = 0;
                // The completion runs only when the TIME runs out - the model reaching Complete
                // lets go first and says so - so this is the test ending short of it.
                HoldLVar("ECU_TEST:1", EcuTestHoldMs, simConnect, () =>
                {
                    var vars = GetVariables();
                    string stage = vars.TryGetValue("DA40_ECU_TEST_STEP", out var d) &&
                                   d.ValueDescriptions.TryGetValue(_ecuLastStage, out var name) ? name : "not started";
                    announcer.AnnounceImmediate(EcuTestStoppedText(
                        (Environment.TickCount64 - _ecuTestStartedTicks) / 1000.0, stage));
                }, HeldButtonPressValue);
                return true;
            }

            case "DA40_ECU_RESET_HOLD":
            {
                // The engine master must be off: with it on, the same hold starts the ECU TEST
                // instead, which cycles the propeller. Said and refused - the one blocker on
                // this aeroplane that is not merely reported, because the alternative is a
                // different function entirely (DA40E-7).
                // The refusal names the condition, never the remedy ("Turn the engine master off
                // first"), which is the house pattern ("Will not open at 34 knots. The limit is
                // 30."), and what the button would do instead, which is the hazard.
                string? wrongSide = EcuButtonRefusal(testControl: false,
                    simConnect.GetCachedVariableValue("DA40_START_ENGINE_MASTER"));
                if (wrongSide != null) { announcer.AnnounceImmediate(wrongSide); return true; }

                announcer.AnnounceImmediate(
                    "Holding the ECU test button for 10 seconds. Resets latched failures " +
                    "and charges the batteries.");

                HoldLVar("ECU_TEST:1", EcuResetHoldMs, simConnect, () =>
                    announcer.AnnounceImmediate("Reset complete."), HeldButtonPressValue);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Renders the ECU-test elapsed field. The airframe has no whole-test clock — its
    /// only timer is the per-stage governor watchdog — so MSFSBA times the press itself
    /// and reports how far through the test the pilot is (<see cref="EcuTestTypicalMs"/>).
    /// </summary>
    private bool TryGetEcuDisplayOverride(string varKey, double value, out string displayText)
    {
        displayText = "";
        if (varKey is "DA40_ECU_TEST_FAIL_A" or "DA40_ECU_TEST_FAIL_B")
        {
            displayText = DA40EcuTestResult.Describe(
                varKey == "DA40_ECU_TEST_FAIL_A" ? _ecuTestResult.A : _ecuTestResult.B);
            return true;
        }
        if (varKey != "DA40_ECU_TEST_ELAPSED") return false;

        if (_ecuTestStartedTicks == 0)
        {
            displayText = "not run yet";
            return true;
        }

        long now = Environment.TickCount64;

        if (value >= 0.5 || _ecuTestEndedTicks == 0)
        {
            // Still running: how far through the press we are.
            displayText = $"{(now - _ecuTestStartedTicks) / 1000.0:0} s of about {EcuTestTypicalMs / 1000} s";
            return true;
        }

        // Finished. Time since the press ENDED, plus how long it ran — measured from the
        // press START, a just-finished test would report half a minute ago.
        double ranFor = (_ecuTestEndedTicks - _ecuTestStartedTicks) / 1000.0;
        double sinceEnd = (now - _ecuTestEndedTicks) / 1000.0;

        displayText = $"ran {ranFor:0} s, finished {sinceEnd:0} s ago";
        return true;
    }
}
