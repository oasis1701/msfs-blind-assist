using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Variables the output-mode readouts need that do not belong to any panel built so far.
///
/// A readout hotkey answers from the SimConnect cache, and TWO things about that cache
/// decide what belongs here.
///
/// It is keyed by the MSFSBA VARIABLE KEY, never by the SimVar name (DA40S-1): looking up
/// "FUEL TANK LEFT MAIN QUANTITY" returns null however correct the name is, and a `?? 0`
/// fallback would then say "0.0 gallons" on a full aeroplane.
///
/// And Continuous alone is not enough. What gets a variable polled and cached is
/// `Continuous && IsAnnounced` (SimConnectManager.Setup.cs); ExcludeFromBatch only chooses its
/// own subscription over the shared batch, and both reach the cache. A Continuous variable with
/// IsAnnounced false falls to the individual-data-def branch instead, which is only read on
/// request, so it never reaches the cache at all.
///
/// So everything here is IsAnnounced, and the numbers are silenced instead in
/// ProcessSimVarUpdate, which returns true for these keys so the generic announcer never
/// speaks them. A panel that shows one of these reuses the key, never a second copy.
/// </summary>
public partial class CowsDA40Definition
{
    private static Dictionary<string, SimVarDefinition> BuildSharedReadoutVariables() => new()
    {
        // The G1000's own subscale. The standby one lives on the Standby panel; the B key
        // reads both, because this aeroplane has two and either can be wrong on its own.
        ["DA40_G1000_BARO"] = new SimVarDefinition
        {
            Name = "KOHLSMAN SETTING HG:1",
            DisplayName = "Altimeter Setting",
            Type = SimVarType.SimVar,
            Units = "inHg",
            // ⚠️ The Altimeter Setting box is filled in this format, and Enter sends the text back: on
            // the default F0 it read "30" for 29.92 and set 30.00.
            Format = "F2",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            // SIM_FRAME, not the 1 Hz batch: a subscale the pilot is turning moves faster than
            // the batch samples it.
            //
            // HighFrequency asks for SIM_FRAME with the CHANGED flag, so a value that never
            // moves may never be delivered (the static radio frequencies are not). Both
            // altimeters were checked in the cockpit and do arrive; if a baro readout is ever
            // blank on a panel, start here.
            ExcludeFromBatch = true,
            HighFrequency = true
            // Not excluded from the Monitor Manager: it announces (once the knob settles), so
            // its Ctrl+M row mutes something real.
        },

        // Tank quantities, for the F readout and for the Fuel System scan. BOTH variants
        // register these — the F key must answer on the XLS too, and the NG-only fuel
        // panel reuses these same keys rather than defining second copies.
        //
        // CONTINUOUS, not OnRequest: a readout hotkey answers from the cache, and an
        // OnRequest variable is only polled while its panel is open. They are numbers, so
        // they stay silent and out of the Monitor Manager.
        ["DA40_FUEL_MAIN_ACTUAL"] = new SimVarDefinition
        {
            Name = "FUEL TANK LEFT MAIN QUANTITY",
            DisplayName = "Main Tank Measured",
            Type = SimVarType.SimVar,
            Units = "gallons",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Format = "F1"
        },

        ["DA40_FUEL_AUX_ACTUAL"] = new SimVarDefinition
        {
            Name = "FUEL TANK RIGHT MAIN QUANTITY",
            DisplayName = "Auxiliary Tank Measured",
            Type = SimVarType.SimVar,
            Units = "gallons",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true,
            ExcludeFromMonitorManager = true,
            Format = "F1"
        },

        // Indicated airspeed. The flap panel's overspeed warning needs it from the cache,
        // and airspeed is otherwise only a FIXED data definition in SimConnectManager -
        // not a keyed variable, so there is nothing in lastVariableValues to look up.
        ["DA40_AIRSPEED"] = new SimVarDefinition
        {
            Name = "AIRSPEED INDICATED",
            DisplayName = "Airspeed",
            Type = SimVarType.SimVar,
            Units = "knots",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ExcludeFromMonitorManager = true
        },

        // THE TRANSPONDER, announced. It is tuned on the G1000 and nowhere else, so
        // without this the only way to know a squawk changed is to have the PFD window
        // open on the right page. A code is not a continuously-varying quantity - it
        // changes when someone sets it, and ATC assigning one is exactly the background
        // change worth hearing - so it announces, like the standby subscale and unlike the
        // power lever.
        ["DA40_XPDR_CODE"] = new SimVarDefinition
        {
            Name = "TRANSPONDER CODE:1",
            DisplayName = "Squawk",
            Type = SimVarType.SimVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            Format = "F0",
            // The announcement ignores Format, and without this follows the PC's culture.
            SpokenNumberFormat = "0000"
        },

        ["DA40_XPDR_MODE"] = new SimVarDefinition
        {
            Name = "TRANSPONDER STATE:1",
            DisplayName = "Transponder",
            Type = SimVarType.SimVar,
            Units = "enum",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "Off",
                [1] = "Standby",
                [2] = "Test",
                [3] = "On",
                [4] = "Altitude reporting"
            }
        },

        // Gross weight, for the W readout.
        ["DA40_GROSS_WEIGHT"] = new SimVarDefinition
        {
            Name = "TOTAL WEIGHT",
            DisplayName = "Gross Weight",
            Type = SimVarType.SimVar,
            Units = "pounds",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ExcludeFromMonitorManager = true
        }

        // DA40_FLAPS_POSITION is the Flaps panel's own selector, and the L readout and the flap
        // limit speeds read that key. Never add a second batched key on its SimVar (VAR-7).
    };

    /// <summary>
    /// EVERYTHING that is polled and never spoken, from both lists.
    ///
    /// It is the union rather than one list because the two have different reasons - these
    /// are readout plumbing, the others are hotkey plumbing - but only one truthful answer
    /// to "will this speak", and the tests that ask it must get that one.
    /// </summary>
    public static IReadOnlyCollection<string> SilentCachedReadoutKeys =>
        SilentCachedReadouts.Concat(HotkeyCachedReadouts).Concat(PrimingCapturedKeys).Concat(XlsStartCapturedKeys).Concat(XlsMixtureCapturedKeys).ToList();

    /// <summary>
    /// Readout plumbing that must be POLLED but must never be SPOKEN.
    ///
    /// These have to be IsAnnounced to earn a place in the continuous batch - that is the
    /// only thing that gets them cached - so the silence has to come from somewhere else,
    /// and ProcessSimVarUpdate is where. Every one is a NUMBER that changes constantly.
    /// </summary>
    private static readonly HashSet<string> SilentCachedReadouts = new()
    {
        // The control surfaces. Announced only so they reach the batch cache; a control
        // check sweeps the stick stop to stop, and speaking every position on the way
        // would bury the one reading the pilot is listening for.
        "DA40_CTL_ELEVATOR",
        "DA40_CTL_AILERON",
        "DA40_CTL_RUDDER",

        // Read by the fuel valve and door handlers; the controls' own announcements say
        // what happened.
        "DA40_FUEL_WIRE_STATE",
        "DA40_DOOR_WIND",
        // Whether either ECU is running decides what the load, RPM and fuel-flow rows say.
        "DA40_ECU_RUNNING_A",
        "DA40_ECU_RUNNING_B",
        // The ECU test's stage: read so the button is let go when the test completes.
        "DA40_ECU_TEST_STEP",
        // Each ECU's fault flag: read so a test one of them failed is told from one let go early.
        // The CAS says ECU A FAIL and ECU B FAIL.
        "DA40_ECU_FAIL_A",
        "DA40_ECU_FAIL_B",
        // The standby altimeter's own error, the flap lights' supply and the pressure behind the
        // parking brake: each read into another row's text.
        "DA40_STBY_ALT_FACTOR",
        "DA40_STBY_ALT_OFFSET",
        "DA40_ANN_LAMP_SUPPLY",
        "DA40_BRAKE_LINE_L",
        "DA40_BRAKE_LINE_R",

        // The three bus voltages the master's read-back speaks. Cached so that announcement
        // can read them; never spoken on their own, because a voltage moves continuously in
        // flight and would talk over everything.
        "DA40_ELEC_BUS_MAIN_VOLT",
        "DA40_ELEC_BUS_ESS_VOLT",
        "DA40_ELEC_BUS_BATT_VOLT",

        // The elevator STICK. Never a row and never spoken on its own - it exists so the
        // surface can be checked against it, which is the only way to tell a jam from an
        // axis sitting off centre. See DescribeElevatorStickAgreement.
        "DA40_CTL_YOKE_Y",

        // DA40_G1000_BARO is deliberately NOT here: the settle-timer announcer speaks the value
        // the knob came to rest on.
        // The outside air temperature the performance tables are entered with. Batched so a
        // row on another panel can read it; silent because it is a number.
        "DA40_PERF_OAT",

        "DA40_FUEL_MAIN_ACTUAL",
        "DA40_FUEL_AUX_ACTUAL",

        // The NG's emergency transfer rate. Batched so its row can be composed from the
        // valve and the tank beside it; silent because it is a rate, and because it is
        // non-zero whenever the propeller turns, valve or no valve.
        "DA40_FUEL_XFER_EMERG",

        "DA40_GROSS_WEIGHT",
        "DA40_AIRSPEED",
        "DA40_TRIM_SET",
        "DA40_POWER_LEVER_SET",

        // The flight director bars. They carry IsAnnounced only to reach the batch cache
        // - the whole AP value family does - but the commanded attitude moves continuously
        // in flight, and a pilot flying the bars reads them from the scan, not from a
        // running commentary of every tenth of a degree.
        "DA40_AP_FD_PITCH",
        "DA40_AP_FD_BANK",

        // Carries the waypoint-passing call's Ctrl+M row and nothing else. The call itself is
        // spoken from the GPS waypoint callback, which checks this key's mute for itself.
        "DA40_WAYPOINT_PASSING",

        // The turn alert's Ctrl+M row, the same way: the CAS watcher speaks it and checks the mute.
        TurnAlertKey,

        // The G1000's VNAV output, polled for the Shift+D readout and never spoken on its own.
        "DA40_VNAV_TOD_DIST",
        "DA40_VNAV_TOD_LEG",

        // The XLS's three levers. Cached so the readout hotkeys can say where they are; never
        // spoken as they move - under hardware each would talk several times a second. NoteLever
        // speaks the propeller and mixture where they come to rest (SilentKeysSpokenByOwnTracker).
        "DA40_XLS_THROTTLE_SET",
        PropLeverKey,
        MixtureLeverKey,
        // Whether the aircraft is moving a lever itself, for that call-out.
        MixtureWalkKey,
        AutoStartLeversKey,
        // The power gauge and the lever again, read per frame for the power call-out, which speaks them.
        PowerCallKey,
        PowerCallLeverKey
    };

    /// <summary>
    /// Every hotkey-cached readout is silent for the same reason the list above is: they
    /// carry IsAnnounced only to reach the batch, and they are engine numbers that move
    /// several times a second. Kept as a separate list so the two reasons stay separate,
    /// and unioned here so neither can be forgotten.
    /// </summary>
    private static bool IsSilentCachedReadout(string varName)
        => SilentCachedReadouts.Contains(varName)
           || HotkeyCachedReadouts.Contains(varName)
           // The XLS priming inputs: polled so the state can be classified from them,
           // never spoken as numbers - the state is spoken instead, on its crossing.
           || PrimingCapturedKeys.Contains(varName)
           // The XLS start inputs: the readiness row is derived from them and the
           // script's narration is spoken from its counter - the numbers stay silent.
           || XlsStartCapturedKeys.Contains(varName)
           // The XLS mixture inputs: eight temperatures, the assist pair, and the states'
           // inputs - spoken as states on their crossings, never as numbers.
           || XlsMixtureCapturedKeys.Contains(varName);

    /// <summary>
    /// Feeds every tracker that speaks for the DA40 itself (doors, lamps, magnetos, the engine
    /// states and more). Returning true means "handled": the generic announcer never runs for
    /// that key.
    /// </summary>
    public override bool ProcessSimVarUpdate(string varName, double value,
        Accessibility.ScreenReaderAnnouncer announcer)
    {
        // ⚠️ After a flight load or a reconnect every tracker below RECORDS but does not
        // speak, and the generic announcer is kept out too (return true) — see DA40LoadSettle.
        NoteEcuRunning(varName, value);
        UnderLoadSettle(announcer, () => NoteEcuTestStage(varName, value, announcer));
        if (!_loadSettle.Settling) return ProcessSimVarUpdateCore(varName, value, announcer);

        _loadSettle.NoteChange();
        UnderLoadSettle(announcer, () => ProcessSimVarUpdateCore(varName, value, announcer));
        return true;
    }

    private readonly DA40LoadSettle _loadSettle = new();

    /// <summary>Whether the GFC 700 is engaged, as last delivered (see the trim gate in Core).</summary>
    private bool _apEngaged;

    /// <summary>
    /// Runs <paramref name="work"/> with <paramref name="announcer"/> muted while the load
    /// settle runs (<see cref="Accessibility.ScreenReaderAnnouncer.OwnerMute"/>, which silences
    /// AnnounceImmediate as well); otherwise runs it as it is. Every timer-driven announcer goes
    /// through this too, because a settle timer armed during the quiet period fires after it.
    /// </summary>
    private void UnderLoadSettle(Accessibility.ScreenReaderAnnouncer? announcer, Action work)
    {
        if (!_loadSettle.Settling || announcer == null) { work(); return; }

        bool previous = announcer.OwnerMute;
        announcer.OwnerMute = true;
        try { work(); }
        finally { announcer.OwnerMute = previous; }
    }

    /// <inheritdoc />
    public override void OnSimContextReset()
    {
        base.OnSimContextReset();
        _ecuTestResult.Reset();
        _loadSettle.Begin();
    }

    /// <inheritdoc />
    public override void OnVariableCacheCleared()
    {
        base.OnVariableCacheCleared();
        _ecuTestResult.Reset();
        _loadSettle.Begin();
    }

    /// <inheritdoc />
    public override void OnContinuousBatchDelivered(int batchNum)
    {
        base.OnContinuousBatchDelivered(batchNum);
        _loadSettle.OnBatchDelivered(batchNum);
    }

    private bool ProcessSimVarUpdateCore(string varName, double value,
        Accessibility.ScreenReaderAnnouncer announcer)
    {
        // Captured BEFORE the silence gate: the stick is silent by design, and a gate that
        // returns first would leave the elevator comparison with nothing to compare against.
        NoteFlightControlValue(varName, value);
        NoteStandbyAltimeterError(varName, value);
        NoteFlapLampSupply(varName, value);
        NoteBrakeLinePressure(varName, value);
        // The ECU test's result flags, which read "Fail" through every healthy test. Consumed:
        // NoteEcuTestStage speaks the real result.
        if (varName is "DA40_ECU_TEST_FAIL_A" or "DA40_ECU_TEST_FAIL_B") return true;
        NoteBusVoltage(varName, value, announcer);
        // The NG's running state, from the RPM alone (DA40E-16: the combustion flag is wrong
        // both ways). Above the silence gate: the RPM is a silent readout.
        if (NoteEngineRunning(varName, value, announcer)) return true;
        // The XLS mag check: the tachometer is silent by design and this must see it, so
        // the drop can be read from the RPM the key left BOTH at. Never announces itself, and
        // claims the key's crank bounce (Start <-> Both) so the generic announcer never reads it.
        if (NoteMagnetoChange(varName, value, announcer)) return true;
        // The XLS priming state: its inputs are silent numbers, so this must see them here.
        NotePrimingChange(varName, value, announcer);
        // The XLS start readiness and auto-start narration: reads the master, selector,
        // combustion and the captured fuel inputs as they pass; speaks on its own terms.
        NoteXlsStartChange(varName, value, announcer);
        // The XLS mixture states: lean-assist peaks, the red box, fouling, shock cooling
        // and cylinder damage, each spoken on its crossing from the captured inputs.
        NoteXlsMixtureChange(varName, value, announcer);
        // The XLS's propeller and mixture levers, spoken where they come to rest.
        NoteLever(varName, value, announcer);
        // The load or the manifold pressure, spoken where it settles and when it drifts.
        NotePowerCall(varName, value, announcer);
        // The XLS's mixture REGIME. Returns true so the generic announcer never reads the
        // ramp; it speaks the settled edge itself. Above the silence gate because it is a
        // state, not one of the captured numbers.
        if (NoteAutomixtureChange(varName, value, announcer)) return true;
        // What the POH's performance tables are entered with - altitude, temperature and
        // the power being made. Every one is already batched and already passes here.
        NotePerfTableValue(varName, value);
        // The NG fuel valve, so the emergency-transfer row can say whether anything is
        // moving. A control is on no display list, so its own override never runs.
        NoteFuelValveChange(varName, value);
        // Which receiver the CDI is on, so only that course speaks. Silent.
        if (NoteCdiSource(varName, value)) return true;
        // For the turn alert. The generic announcer still says "On ground" and "Airborne".
        if (varName == "SIM_ON_GROUND") _onGround = value >= 0.5;
        // Which MIC key is lit, for the two buttons' names. Never announces itself.
        if (varName == "DA40_AUDIO_TRANSMIT") NoteTransmitRadio(value);
        // A COM audio flag that moved because MSFSBA just set one of the others. Silent.
        if (IsComAudioSideEffect(varName)) return true;
        // The squawk the G1000 window just set and reads back itself. Silent.
        if (IsOwnSquawk(varName, value)) return true;

        if (IsSilentCachedReadout(varName)) return true;

        // ⚠️ The autopilot's own trimming is not spoken (DA40F-15). The shared Shift+T announcer
        // reads every 0.1 degree of travel, and with the GFC 700 engaged the trim moves all the
        // time. The position is re-based while it flies, so the first pilot trim after a
        // disconnect speaks only what the pilot moved.
        if (varName == "DA40_AP_MASTER")
        {
            // The disconnect edge keeps the autopilot's last batch of trimming silent too.
            _trimOwnWriteUntil = TrimQuietAfterApChange(_apEngaged, value >= 0.5, DateTime.UtcNow, _trimOwnWriteUntil);
            _apEngaged = value >= 0.5;
        }
        NoteApRowForPress(varName, value, announcer);

        // A GFC 700 mode the FMA already says (ApModeIsSpokenByFma). Handled so the generic
        // announcer stays out; the combo still refreshes (RefreshControlWhenDefHandled).
        if (ApModeIsSpokenByFma(varName, value)) { NoteApModeRow(varName, value); return true; }

        // The AFCS's own health, which a power dip makes churn: settled, then said once.
        if (NoteAfcsStatus(varName, value, announcer)) return true;
        if (varName == "MON_ElevatorTrim" && TrimMoveIsOurs(_apEngaged, DateTime.UtcNow, _trimOwnWriteUntil))
        {
            RebaseTrimAnnouncement(value);
            return true;
        }

        // ⚠️ Returns false by design - the switch keeps its own immediate announcement and
        // this only ARMS the bus read-back that follows it. See NotePowerSwitchChange.
        NotePowerSwitchChange(varName, value, announcer);

        // A door is OPEN or CLOSED, never the percentage, which sweeps as the canopy swings.
        if (NoteDoorChange(varName, value, announcer)) return true;

        // Engine health, which falls rather than switching. Only a material fall speaks.
        if (NoteEngineHealth(varName, value, announcer)) return true;

        // The three graded failures: percentages, spoken on onset and worsening only.
        if (NoteGradedFailure(varName, value, announcer)) return true;

        // A LAMP never speaks on its own; a SWITCH always does. NoteLampChange arms the
        // settle for both and returns true only for the lamp, so the switch carries on to
        // the generic announcer.
        if (NoteLampChange(varName, value, announcer)) return true;

        // Both barometric subscales: recorded and announced once the knob settles, rather
        // than on every 0.01 inHg step. Returns true either way - the generic announcer
        // must not also read them.
        if (NoteBaroChange(varName, value, announcer)) return true;

        // Every COM and NAV frequency, active and standby, announced once tuning settles
        // rather than on every 25 kHz step - and spoken from what the RADIO reported,
        // never from a prediction made before the event was sent.
        if (NoteRadioChange(varName, value, announcer)) return true;

        // Remember every breaker position so the per-panel "how many are out" row can be
        // computed. A display override gets no SimConnect, so it cannot read them itself.
        // Returning FALSE here on purpose: a breaker moving on its own is exactly the kind
        // of background change that must still be announced.
        if (varName.StartsWith("DA40_CB_")) _breakerState[varName] = value;

        return base.ProcessSimVarUpdate(varName, value, announcer);
    }
}
