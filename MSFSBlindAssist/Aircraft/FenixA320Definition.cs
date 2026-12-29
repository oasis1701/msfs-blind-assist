using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.FirstOfficer.Fenix;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Aircraft definition for Fenix A320 CEO.
/// Fenix uses increment/decrement controls for FCU instead of direct value input.
/// </summary>
public partial class FenixA320Definition : BaseAircraftDefinition
{
    public override string AircraftName => "Fenix A320 CEO";
    public override string AircraftCode => "FENIX_A320CEO";

    // Fenix FCU uses increment/decrement buttons, not direct value input like FlyByWire
    public override FCUControlType GetAltitudeControlType() => FCUControlType.IncrementDecrement;
    public override FCUControlType GetHeadingControlType() => FCUControlType.IncrementDecrement;
    public override FCUControlType GetSpeedControlType() => FCUControlType.IncrementDecrement;
    public override FCUControlType GetVerticalSpeedControlType() => FCUControlType.IncrementDecrement;

    // Visual-guidance profile — Fenix A320. Declared explicitly so the math is keyed to this
    // specific profile rather than inherited from the base default. The rate caps are the
    // A320 numbers validated in earlier flight testing on the Fenix and are left unchanged. The glidepath bias (GlideslopeAltitude) is an estimate pending an
    // in-sim coupled-ILS-autoland check. The wheel offset (FlareAltitude) is read from the
    // Fenix A320's flight_model.cfg, the same for CFM and IAE, sharklets and wingtip fences
    // (2026-11-09): 10.7 ft at 3° of pitch, and three recorded touchdowns read 10.0 to
    // 10.8 ft. The A319 and A321 were not read.
    public override VisualGuidanceProfile GetVisualGuidanceProfile() => new()
    {
        MaxPitchRateDegPerSec     = 2.5,
        MaxBankRateDegPerSec      = 3.0,
        GlideslopeAltitudeBiasFt  = 60.0,   // estimate — calibrate vs a coupled ILS autoland
        FlareAltitudeBiasFt       = 11.0,   // read from the file: 10.7 at 3°
        FlareTriggerWheelHeightFt = 30.0    // A320 FCTM: flare initiation at 30 ft RA
    };

    // Waypoint Flight Director: MEASURED in-sim (2026-09-08). Four 90° AP heading-select captures,
    // both directions at 180 kt and at 280 kt, level at 4000 ft. Bank cap read directly at
    // 25.0-25.2° on every run, which is also the Airbus FG "Roll Limit 2" ceiling (Roll Limit 1
    // reaches 30°, engine-out clamps to 15°). Roll-in 2.9°/s at both speeds; roll-out 2.4-2.8°/s.
    // Captures settle within 0.2° and hunt ±0.15°.
    //
    // The gain is deliberately tuned to APPROACH/TERMINAL speeds. At 180 kt the Fenix autopilot is
    // a near-perfect proportional law: bank ÷ track error held 2.06-2.12 through both rollouts,
    // widening only at the rate-limited entry and the capture tail. At 280 kt it is not — the bank
    // stays pinned at the cap until the error is down to ~5°, where a 2.10 gain predicts 11.9°.
    // Fenix anticipates its own rollout arc rather than steering proportionally, and no single
    // speed-invariant gain reproduces both speeds. Two points cannot identify that law, so it is
    // not guessed at here: 2.10 is right where the director is actually used (course tracking and
    // approaches, 140-250 kt), and above ~250 kt it calls the roll-out early on a large capture.
    // Raising the gain to match cruise captures was rejected — the gain also multiplies the
    // small-error command a hand-flying pilot lives on (a 3° error would order 15° of bank at
    // K=5.0), inviting exactly the pilot-induced oscillation the director exists to prevent.
    //
    // Note this characterises the ADD-ON's autopilot, not the airframe: the FBW A320 neo measures
    // 4.95 with a saturate-then-rate-limit strategy on the same aircraft type. See
    // docs/waypoint-flight-director.md.
    public override WaypointFlightDirectorProfile GetWaypointFlightDirectorProfile() => new()
    {
        KRollDegPerDegTrack   = 2.10,   // measured, both directions at 180 kt
        MaxBankDeg            = 25.0,   // measured 25.0-25.2; = Airbus FG Roll Limit 2 upper bound
        MaxBankRateDegPerSec  = 2.9,    // measured roll-in, same at 180 and 280 kt
        BankRateLeadSec       = 0.0,    // proportional at tracking speeds; no anticipation term
        TypicalApproachAoaDeg = 5.0     // ~2° approach pitch on a 3° path
    };

    // Taxi-turn leads (see IAircraftDefinition.TaxiTurnLeadSeconds / TaxiSharpTurnLeadSeconds /
    // TaxiTurnLeadMaxDegrees). MEASURED on Fenix v3 over two sets of taxis, as the lead each turn
    // needed: heading swept after the tone centred / yaw rate then.
    //  - 22 turns, 2026-10-22/23 (KBUR, KATL, KBNA, KCLE), on a constant 1.3 s (a proxy from the
    //    FBW A320): gentle turns needed a median 1.28 s; sharp turns (route turn 60 deg or more)
    //    1.75 s, with a tail to 3.1 s where the yaw kept building ~1 s after the tone centred.
    //  - 2026-10-23 PM (KCLE, KEWR x2, KMIA), on 1.3 s ramping to 2.4 s: gentle 1.34 s, sharp
    //    1.66 s. The pilot unwinds when the tone says so: the sharp turns that centred with
    //    1.5-1.8 s in force ended within 6 deg, the two that centred at 2.1-2.4 s, 12-20 deg SHORT
    //    (the tone fell quiet 33-43 deg before the heading). 2.4 s chased that tail; the median is
    //    the target. 45 deg ceiling: those turns peak at 15-25 deg/s, and at 30 deg a 1.7 s lead
    //    stops growing at 17.6 deg/s. Re-measure from telemetry.
    public override double TaxiTurnLeadSeconds => 1.3;
    public override double TaxiSharpTurnLeadSeconds => 1.7;
    public override double TaxiTurnLeadMaxDegrees => 45.0;

    // Private fields for FCU readout tracking
    private double? pendingHeadingValue = null;
    private double? pendingHeadingStatus = null;
    private double? pendingSpeedValue = null;
    private double? pendingSpeedStatus = null;
    private double? pendingAltitudeValue = null;
    private double? pendingAltitudeStatus = null;
    private double? pendingVSValue = null;
    private double? pendingVSStatus = null;

    private double? pendingBaroHpa = null;
    private double? pendingBaroInch = null;

    // Boolean flags to track active FCU readout requests
    private bool isRequestingHeading = false;
    private bool isRequestingSpeed = false;
    private bool isRequestingAltitude = false;
    private bool isRequestingVS = false;
    private bool isRequestingBaro = false;
    private bool isSettingBaro = false;

    // Track last known announced values (RMP frequencies in kHz, squawk codes) to suppress initial load.
    // Value 0 means "not yet seen" — first update stores silently, subsequent updates announce.
    private Dictionary<string, double> _lastAnnouncedValues = new Dictionary<string, double>();

    private Accessibility.ScreenReaderAnnouncer? lastAnnouncer = null;

    // Hotkey-readout twins ([A320-41]): the same L:vars as the continuous originals, read on
    // request. Each original streams on its own once-a-second subscription (ExcludeFromBatch, so
    // the readouts kept an individual definition after the SimConnect-ceiling work), and a forced
    // read of such a var waits for its next delivery, 0-1 s; a twin's forced read is a one-off read
    // answered within a frame. Never point a readout back at an original.
    internal const string ReadoutSuffix = "_READOUT";
    private const string HeadingReadout = "N_FCU_HEADING" + ReadoutSuffix;
    private const string HeadingManagedReadout = "I_FCU_HEADING_MANAGED" + ReadoutSuffix;
    private const string SpeedReadout = "N_FCU_SPEED" + ReadoutSuffix;
    private const string SpeedManagedReadout = "I_FCU_SPEED_MANAGED" + ReadoutSuffix;
    private const string AltitudeReadout = "N_FCU_ALTITUDE" + ReadoutSuffix;
    private const string AltitudeManagedReadout = "I_FCU_ALTITUDE_MANAGED" + ReadoutSuffix;
    private const string VsReadout = "N_FCU_VS" + ReadoutSuffix;
    private const string VsDashedReadout = "B_FCU_VERTICALSPEED_DASHED" + ReadoutSuffix;
    private const string BaroHpaReadout = "N_FCU_EFIS1_BARO_HPA" + ReadoutSuffix;
    private const string BaroInchReadout = "N_FCU_EFIS1_BARO_INCH" + ReadoutSuffix;

    internal static readonly IReadOnlyList<string> FcuReadoutVariables = new[]
    {
        HeadingReadout, HeadingManagedReadout,
        SpeedReadout, SpeedManagedReadout,
        AltitudeReadout, AltitudeManagedReadout,
        VsReadout, VsDashedReadout,
        BaroHpaReadout, BaroInchReadout,
    };

    /// <summary>The TO CONFIG watch's on-request twins (the button and both captain master lights),
    /// read fresh by <see cref="FenixTakeoffConfigVerdict.WatchAsync"/>.</summary>
    internal static readonly IReadOnlyList<string> TakeoffConfigReadoutVariables = FenixTakeoffConfigVerdict.FreshKeys;

    // ACP reception knobs ([VAR-1]): each knob's latch and its light are labelled from ONE
    // constant, the light with AcpLightSuffix, so the two never drift apart. Each latch also
    // names its light as UiEchoVariable: the light follows the pick the screen reader just spoke.
    private const string AcpLightSuffix = " Light";
    private const string AcpVhf1Receive = "ACP VHF 1 Receive";
    private const string AcpVhf2Receive = "ACP VHF 2 Receive";
    private const string AcpVhf3Receive = "ACP VHF 3 Receive";
    private const string AcpHf1Receive = "ACP HF 1 Receive";
    private const string AcpHf2Receive = "ACP HF 2 Receive";
    private const string AcpIntReceive = "ACP INT Receive";
    private const string AcpCabReceive = "ACP CAB Receive";
    private const string AcpVor1Receive = "ACP VOR 1 Receive";
    private const string AcpVor2Receive = "ACP VOR 2 Receive";
    private const string AcpMarkerReceive = "ACP MARKER Receive";
    private const string AcpIlsReceive = "ACP ILS Receive";
    private const string AcpAdf1Receive = "ACP ADF 1 Receive";
    private const string AcpAdf2Receive = "ACP ADF 2 Receive";
    private const string AcpPaReceive = "ACP PA Receive";

    // The EFIS FD and LS buttons and their lamps ([VAR-1]'s pair rule: one constant for both). The lamp is the
    // button's own "on" light, never a fault (measured 2026-10-24: at power-up both FD lamps read 1; one Left FD
    // press set the Left lamp and left the Right one), so it is named as the button the pilot presses and
    // says what the button reads: "EFIS Left LS: On". The lamps are announced variables, not panel controls
    // ([VAR-6]). Each button opts in to PressTogglesStateVariable, so the lamp stays quiet after the pilot's
    // own panel press (the reader reads the button's new label) and speaks any other change ([CORE-7]).
    private const string EfisLeftFdName = "EFIS Left FD";
    private const string EfisLeftLsName = "EFIS Left LS";
    private const string EfisRightFdName = "EFIS Right FD";
    private const string EfisRightLsName = "EFIS Right LS";

    // Shared ValueDescriptions dictionaries for the two exactly-identical patterns that
    // recur hundreds of times across this aircraft's ~500 switch/knob definitions below.
    // Safe to share a single instance: nothing in the codebase mutates a SimVarDefinition's
    // ValueDescriptions dictionary at runtime (verified — no .Add/.Remove/indexer-assign
    // sites anywhere), it is only ever read. Definitions whose wording varies even slightly
    // (e.g. "Off"/"Activated", "Closed"/"Open") are left as their own inline dictionaries.
    private static readonly Dictionary<double, string> OffOn = new Dictionary<double, string> { [0] = "Off", [1] = "On" };
    // An OFF-legend lamp spoken as its system: dark is On, lit is Off (the ADR and IR lower legends, measured 2026-10-22)
    private static readonly Dictionary<double, string> OffLegendOnOff = new Dictionary<double, string> { [0] = "On", [1] = "Off", [2] = "Off" };
    private static readonly Dictionary<double, string> PercentSteps5 = new Dictionary<double, string>
    {
        [0.00] = "0%", [0.05] = "5%", [0.10] = "10%", [0.15] = "15%", [0.20] = "20%",
        [0.25] = "25%", [0.30] = "30%", [0.35] = "35%", [0.40] = "40%", [0.45] = "45%",
        [0.50] = "50%", [0.55] = "55%", [0.60] = "60%", [0.65] = "65%", [0.70] = "70%",
        [0.75] = "75%", [0.80] = "80%", [0.85] = "85%", [0.90] = "90%", [0.95] = "95%",
        [1.00] = "100%"
    };

    /// <summary>The MobiFlight calc-path probe target MainForm's timer looks for ([SIM-8]).</summary>
    public const string BridgeProbeKey = "MSFSBA_BRIDGE_PROBE";

    protected override Dictionary<string, SimConnect.SimVarDefinition> BuildVariables()
    {
        // Start with common base variables (e.g., SIM ON GROUND)
        var variables = GetBaseVariables();

        // Add aircraft-specific variables
        var aircraftVariables = new Dictionary<string, SimConnect.SimVarDefinition>
        {
            // End-to-end MobiFlight probe target, as the FBW defs, the MD-11 and the 757 register it.
            // Every knob and push/pull step is a calculator write ([FNX-5]), so with no WASM module
            // they all go nowhere: registering this opts the Fenix into the probe, its verdict
            // (CalcWriteCanLand) and the spoken warning ([SIM-8]). OnRequest, in no panel, never announced.
            [BridgeProbeKey] = new SimConnect.SimVarDefinition
            {
                Name = BridgeProbeKey, DisplayName = "Bridge Probe",
                Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest
            },
            // ========== ADIRS (13 variables) ==========
            ["I_OH_NAV_IR3_SWITCH_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_IR3_SWITCH_L",
                DisplayName = "IR 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffLegendOnOff
            },
            ["I_OH_NAV_IR3_SWITCH_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_IR3_SWITCH_U",
                DisplayName = "ADIRS IR 3 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_NAV_IR2_SWITCH_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_IR2_SWITCH_L",
                DisplayName = "IR 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffLegendOnOff
            },
            ["I_OH_NAV_IR2_SWITCH_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_IR2_SWITCH_U",
                DisplayName = "ADIRS IR 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_NAV_IR1_SWITCH_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_IR1_SWITCH_L",
                DisplayName = "IR 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffLegendOnOff
            },
            ["I_OH_NAV_IR1_SWITCH_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_IR1_SWITCH_U",
                DisplayName = "ADIRS IR 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_NAV_ADR1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADR1_L",
                DisplayName = "ADR 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffLegendOnOff
            },
            ["I_OH_NAV_ADR1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADR1_U",
                DisplayName = "OH ADIRS ADR1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_NAV_ADR2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADR2_L",
                DisplayName = "ADR 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffLegendOnOff
            },
            ["I_OH_NAV_ADR2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADR2_U",
                DisplayName = "OH ADIRS ADR2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_NAV_ADR3_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADR3_L",
                DisplayName = "ADR 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffLegendOnOff
            },
            ["I_OH_NAV_ADR3_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADR3_U",
                DisplayName = "OH ADIRS ADR3 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_NAV_ADIRS_ON_BAT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADIRS_ON_BAT",
                DisplayName = "OH ADIRS ON BAT",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== AIR CONDITIONING AND PRESSURIZATION (22 variables) ==========
            ["I_OH_PNEUMATIC_EXTRACT_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_EXTRACT_U",
                DisplayName = "Ventilation Extract Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_EXTRACT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_EXTRACT_L",
                DisplayName = "Ventilation Extract Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_CAB_FANS_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_CAB_FANS_U",
                DisplayName = "Ventilation Cabin Fans Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_CAB_FANS_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_CAB_FANS_L",
                DisplayName = "Ventilation Cabin Fans Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_BLOWER_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_BLOWER_U",
                DisplayName = "Ventilation Blower Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_BLOWER_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_BLOWER_L",
                DisplayName = "Ventilation Blower Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_PRESS_MODE_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_PRESS_MODE_U",
                DisplayName = "Pressurization Mode Select Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_PRESS_MODE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_PRESS_MODE_L",
                DisplayName = "Pressurization Mode Select Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_DITCHING_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_DITCHING_L",
                DisplayName = "Pressurization Ditching",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_RAM_AIR_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_RAM_AIR_L",
                DisplayName = "Pneumatic Ram Air",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_PACK_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_PACK_2_U",
                DisplayName = "Pneumatic Pack 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_PACK_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_PACK_2_L",
                DisplayName = "Pneumatic Pack 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_PACK_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_PACK_1_U",
                DisplayName = "Pneumatic Pack 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_PACK_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_PACK_1_L",
                DisplayName = "Pneumatic Pack 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_HOT_AIR_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_HOT_AIR_U",
                DisplayName = "Pneumatic Hot Air Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_HOT_AIR_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_HOT_AIR_L",
                DisplayName = "Pneumatic Hot Air Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG2_BLEED_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG2_BLEED_U",
                DisplayName = "Pneumatic Engine Bleed 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG2_BLEED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG2_BLEED_L",
                DisplayName = "Pneumatic Engine Bleed 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG1_BLEED_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG1_BLEED_U",
                DisplayName = "Pneumatic Engine Bleed 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG1_BLEED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG1_BLEED_L",
                DisplayName = "Pneumatic Engine Bleed 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_APU_BLEED_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_APU_BLEED_U",
                DisplayName = "Pneumatic APU Bleed Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_APU_BLEED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_APU_BLEED_L",
                DisplayName = "Pneumatic APU Bleed Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== ANTI-ICE (8 variables) ==========
            ["I_OH_PNEUMATIC_WING_ANTI_ICE_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_WING_ANTI_ICE_U",
                DisplayName = "Icing Wing Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_WING_ANTI_ICE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_WING_ANTI_ICE_L",
                DisplayName = "Icing Wing Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PROBE_HEAT_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PROBE_HEAT_U",
                DisplayName = "Icing Probe Heat Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PROBE_HEAT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PROBE_HEAT_L",
                DisplayName = "Icing Probe Heat Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG2_ANTI_ICE_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG2_ANTI_ICE_U",
                DisplayName = "Icing Engine 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG2_ANTI_ICE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG2_ANTI_ICE_L",
                DisplayName = "Icing Engine 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG1_ANTI_ICE_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG1_ANTI_ICE_U",
                DisplayName = "Icing Engine 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_ENG1_ANTI_ICE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_ENG1_ANTI_ICE_L",
                DisplayName = "Icing Engine 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== AUTOPILOT (21 variables) ==========
            ["I_FCU_EXPED"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EXPED",
                DisplayName = "FCU EXPED mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Activated"}
            },
            ["I_FCU_ATHR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_ATHR",
                DisplayName = "FCU ATHR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Activated"}
            },
            ["I_FCU_APPR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_APPR",
                DisplayName = "FCU APPR mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Activated"}
            },
            ["I_FCU_AP2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_AP2",
                DisplayName = "FCU AUTOPILOT 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Activated"}
            },
            ["I_FCU_AP1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_AP1",
                DisplayName = "FCU AUTOPILOT 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Activated"}
            },
            ["I_FCU_LOC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_LOC",
                DisplayName = "FCU LOC MODE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Activated"}
            },
            ["I_FCU_SPEED_MANAGED"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_SPEED_MANAGED", ExcludeFromBatch = true, // own subscription since f500915db; the FCU readout reads the _READOUT twin ([A320-41])
                DisplayName = "FCU SPEED Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Selected", [1] = "Managed"}
            },
            ["I_FCU_HEADING_MANAGED"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_HEADING_MANAGED", ExcludeFromBatch = true,
                DisplayName = "FCU HEADING Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Selected", [1] = "Managed"}
            },
            ["I_FCU_ALTITUDE_MANAGED"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_ALTITUDE_MANAGED", ExcludeFromBatch = true,
                DisplayName = "FCU ALTITUDE MODE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Selected", [1] = "Managed"}
            },
            ["I_FCU_TRACK_FPA_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_TRACK_FPA_MODE",
                DisplayName = "FCU HDG TRK MODE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "HDG/VS", [1] = "TRK/FPA"}
            },
            ["I_FCU_MACH_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_MACH_MODE",
                DisplayName = "FCU SPD MACH MODE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Speed", [1] = "Mach"}
            },
            ["N_FCU_SPEED"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_SPEED", ExcludeFromBatch = true,
                DisplayName = "FCU SPEED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_FCU_HEADING"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_HEADING", ExcludeFromBatch = true,
                DisplayName = "FCU HEADING",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_FCU_ALTITUDE"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_ALTITUDE", ExcludeFromBatch = true,
                DisplayName = "FCU ALTITUDE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_FCU_VS"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_VS", ExcludeFromBatch = true,
                DisplayName = "FCU VERTICAL SPEED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                SpokenNumberFormat = "+0;-0;0",   // "+300", as the FBW A320's V/S (owner, 2026-10-22)
            },
            ["B_FCU_SPEED_DASHED"] = new SimConnect.SimVarDefinition
            {
                Name = "B_FCU_SPEED_DASHED",
                DisplayName = "FCU SPEED DISPLAY",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Shown", [1] = "Dashed"}
            },
            ["B_FCU_HEADING_DASHED"] = new SimConnect.SimVarDefinition
            {
                Name = "B_FCU_HEADING_DASHED",
                DisplayName = "FCU HEADING DISPLAY",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Shown", [1] = "Dashed"}
            },
            ["B_FCU_VERTICALSPEED_DASHED"] = new SimConnect.SimVarDefinition
            {
                Name = "B_FCU_VERTICALSPEED_DASHED", ExcludeFromBatch = true,
                DisplayName = "FCU VERTICAL SPEED DISPLAY",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Shown", [1] = "Dashed"}
            },
            ["B_FCU_POWER"] = new SimConnect.SimVarDefinition
            {
                Name = "B_FCU_POWER",
                DisplayName = "FCU POWER",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_FCU_SPEED_MACH"] = new SimConnect.SimVarDefinition
            {
                Name = "B_FCU_SPEED_MACH",
                DisplayName = "FCU SPEED MACH MODE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Speed", [1] = "Mach"}
            },
            ["B_FCU_TRACK_FPA_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "B_FCU_TRACK_FPA_MODE",
                DisplayName = "FCU TRACK FPA MODE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "HDG/VS", [1] = "TRK/FPA"}
            },

            // ========== AVIONICS (9 variables) ==========
            ["I_XPDR_FAIL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_XPDR_FAIL",
                DisplayName = "Transponder ATC FAIL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GPWS_TERRAIN_ON_ND_FO_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GPWS_TERRAIN_ON_ND_FO_L",
                DisplayName = "MainPanel Terrain On ND FO LOWER",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GPWS_TERRAIN_ON_ND_CAPT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GPWS_TERRAIN_ON_ND_CAPT_L",
                DisplayName = "MainPanel Terrain On ND Captain LOWER",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_ATC_MSG_FO_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_ATC_MSG_FO_L",
                DisplayName = "Glareshield MSG FO LOWER",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_ATC_MSG_FO_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_ATC_MSG_FO_U",
                DisplayName = "Glareshield ATC FO UPPER",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_ATC_MSG_CAPT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_ATC_MSG_CAPT_L",
                DisplayName = "Glareshield MSG Captain LOWER",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_ATC_MSG_CAPT_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_ATC_MSG_CAPT_U",
                DisplayName = "Glareshield ATC Captain UPPER",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOLAND_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOLAND_FO",
                DisplayName = "Glareshield Autoland FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOLAND_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOLAND_CAPT",
                DisplayName = "Glareshield Autoland Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== CONTROLS (21 variables) ==========
            ["I_FC_SIDESTICK_PRIORITY_FO_ARROW"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FC_SIDESTICK_PRIORITY_FO_ARROW",
                DisplayName = "Glareshield Sidestick Priority FO Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FC_SIDESTICK_PRIORITY_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FC_SIDESTICK_PRIORITY_FO",
                DisplayName = "Glareshield Sidestick Priority FO Available",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FC_SIDESTICK_PRIORITY_CAPT_ARROW"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FC_SIDESTICK_PRIORITY_CAPT_ARROW",
                DisplayName = "Glareshield Sidestick Priority Captain Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FC_SIDESTICK_PRIORITY_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FC_SIDESTICK_PRIORITY_CAPT",
                DisplayName = "Glareshield Sidestick Priority Captain Available",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_SEC_3_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_SEC_3_U",
                DisplayName = "FlightControl SEC 3 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_SEC_3_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_SEC_3_L",
                DisplayName = "FlightControl SEC 3 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_SEC_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_SEC_2_U",
                DisplayName = "FlightControl SEC 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_SEC_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_SEC_2_L",
                DisplayName = "FlightControl SEC 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_SEC_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_SEC_1_U",
                DisplayName = "FlightControl SEC 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_SEC_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_SEC_1_L",
                DisplayName = "FlightControl SEC 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_FAC_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_FAC_2_U",
                DisplayName = "FlightControl FAC 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_FAC_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_FAC_2_L",
                DisplayName = "FlightControl FAC 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_FAC_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_FAC_1_U",
                DisplayName = "FlightControl FAC 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_FAC_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_FAC_1_L",
                DisplayName = "FlightControl FAC 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_ELAC_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_ELAC_2_U",
                DisplayName = "FlightControl ELAC 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_ELAC_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_ELAC_2_L",
                DisplayName = "FlightControl ELAC 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_ELAC_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_ELAC_1_U",
                DisplayName = "FlightControl ELAC 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FLT_CTL_ELAC_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FLT_CTL_ELAC_1_L",
                DisplayName = "FlightControl ELAC 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["B_FC_RUDDER_TRIM_DASHED"] = new SimConnect.SimVarDefinition
            {
                Name = "B_FC_RUDDER_TRIM_DASHED",
                DisplayName = "RUDDER TRIM  DISPLAY",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Displayed", [1] = "Dashed"}
            },
            // ========== ECAM (16 variables) ==========
            ["I_ECAM_WHEEL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_WHEEL",
                DisplayName = "ECAM WHEEL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_STATUS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_STATUS",
                DisplayName = "ECAM STS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_CAB_PRESS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_CAB_PRESS",
                DisplayName = "ECAM PRESS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_HYD"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_HYD",
                DisplayName = "ECAM HYD",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_FUEL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_FUEL",
                DisplayName = "ECAM FUEL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_FCTL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_FCTL",
                DisplayName = "ECAM FCTL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_ENGINE"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_ENGINE",
                DisplayName = "ECAM ENG",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_ELEC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_ELEC",
                DisplayName = "ECAM ELEC",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_DOOR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_DOOR",
                DisplayName = "ECAM DOOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_COND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_COND",
                DisplayName = "ECAM COND",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_CLR_RIGHT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_CLR_RIGHT",
                DisplayName = "ECAM CLR Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_CLR_LEFT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_CLR_LEFT",
                DisplayName = "ECAM CLR Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_BLEED"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_BLEED",
                DisplayName = "ECAM BLEED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_APU"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_APU",
                DisplayName = "ECAM APU",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ECAM_EMER_CANCEL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ECAM_EMER_CANCEL",
                DisplayName = "ECAM EMER CANC Button",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== DCDU (11 variables) ==========
            // The captain's DCDU keys and brightness switch, and the brightness itself. No panel lists them: the DCDU window
            // (Ctrl+Shift+D, and the Fenix windows list) presses the keys and steps the switch through the branches below, and
            // reads the brightness (FenixA320Definition.ChannelDcdu.cs). There is no first officer's DCDU window, so no
            // brightness for it.
            ["S_DCDU1_DIM_BRT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_DIM_BRT",
                DisplayName = "DCDU Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                // Spring-loaded both ways: a press of Dim or Bright is one step (about 50 in the Fenix's count behind the level below), then back to Mid
                // (PulseSpringSwitch).
                ValueDescriptions = new Dictionary<double, string> {[0] = "Dim", [1] = "Mid", [2] = "Bright"}
            },
            // What lights the captain's DCDU (Cockpit_Behavior.xml), the Fenix's count (0 dark, 510 full) over 1023: the window reads it on request, to
            // say it after a press. Consumed by the window alone, silently, so it stays out of the Ctrl+M list ([VAR-9]).
            ["N_DCDU1_BRIGHTNESS"] = new SimConnect.SimVarDefinition
            {
                Name = "N_DCDU1_BRIGHTNESS",
                DisplayName = "DCDU Brightness Level",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ExcludeFromMonitorManager = true
            },
            ["S_DCDU1_LSK1L"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_LSK1L",
                DisplayName = "LSK 1 Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_LSK1R"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_LSK1R",
                DisplayName = "LSK 1 Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_LSK2L"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_LSK2L",
                DisplayName = "LSK 2 Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_LSK2R"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_LSK2R",
                DisplayName = "LSK 2 Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_MSGUP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_MSGUP",
                DisplayName = "Message Plus",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_MSGDWN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_MSGDWN",
                DisplayName = "Message Minus",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_PGUP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_PGUP",
                DisplayName = "Page Minus",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_PGDN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_PGDN",
                DisplayName = "Page Plus",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_DCDU1_PRINT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DCDU1_PRINT",
                DisplayName = "Print",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },

            // ========== EFB (4 variables) ==========
            ["S_EFB_VISIBLE_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_EFB_VISIBLE_CAPT",
                DisplayName = "Captain EFB Visibility",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Hidden", [1] = "Visible"}
            },
            ["S_EFB_VISIBLE_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_EFB_VISIBLE_FO",
                DisplayName = "FO EFB Visibility",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Hidden", [1] = "Visible"}
            },
            ["S_EFB_CHARGING_CABLE_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_EFB_CHARGING_CABLE_FO",
                DisplayName = "FO EFB Cable Visibility",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Disconnected", [1] = "Connected"}
            },
            ["S_EFB_CHARGING_CABLE_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_EFB_CHARGING_CABLE_CAPT",
                DisplayName = "Captain EFB Cable Visibility",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Disconnected", [1] = "Connected"}
            },

            // ========== EFIS (28 variables) ==========
            ["I_FCU_EFIS2_WPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_WPT",
                DisplayName = "EFIS 2 WPT Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS2_VORD"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_VORD",
                DisplayName = "EFIS 2 VORD Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS2_NDB"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_NDB",
                DisplayName = "EFIS 2 NDB Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS2_LS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_LS",
                DisplayName = EfisRightLsName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS2_FD"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_FD",
                DisplayName = EfisRightFdName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS2_CSTR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_CSTR",
                DisplayName = "EFIS 2 CSTR Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS2_ARPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_ARPT",
                DisplayName = "EFIS 2 ARPT Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS1_WPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_WPT",
                DisplayName = "EFIS 1 WPT Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS1_VORD"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_VORD",
                DisplayName = "EFIS 1 VORD Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS1_NDB"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_NDB",
                DisplayName = "EFIS 1 NDB Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS1_LS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_LS",
                DisplayName = EfisLeftLsName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS1_FD"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_FD",
                DisplayName = EfisLeftFdName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS1_CSTR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_CSTR",
                DisplayName = "EFIS 1 CSTR Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_FCU_EFIS1_ARPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_ARPT",
                DisplayName = "EFIS 1 ARPT Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["S_FCU_EFIS1_BARO_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_BARO_MODE",
                DisplayName = "EFIS 1 Baro Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "inHg", [1] = "hPa"}
            },
            ["S_FCU_EFIS2_BARO_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_BARO_MODE",
                DisplayName = "EFIS 2 Baro Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "inHg", [1] = "hPa"}
            },
            ["I_FCU_EFIS1_QNH"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS1_QNH",
                DisplayName = "EFIS1 BARO STD Status",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "STD", [1] = "QNH"}
            },
            ["I_FCU_EFIS2_QNH"] = new SimConnect.SimVarDefinition
            {
                Name = "I_FCU_EFIS2_QNH",
                DisplayName = "EFIS2 BARO STD Status",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "STD", [1] = "QNH"}
            },
            ["N_FCU_EFIS1_BARO_INCH"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_EFIS1_BARO_INCH", ExcludeFromBatch = true, // own subscription since f500915db; the baro readout reads the _READOUT twin ([A320-41])
                DisplayName = "EFIS1 BARO INHG Value",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "inHg"
            },
            ["N_FCU_EFIS1_BARO_HPA"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_EFIS1_BARO_HPA", ExcludeFromBatch = true, // own subscription since f500915db; the baro readout reads the _READOUT twin ([A320-41])
                DisplayName = "EFIS1 BARO HPA Value",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "millibars"
            },
            ["N_FCU_EFIS2_BARO_HPA"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_EFIS2_BARO_HPA",
                DisplayName = "EFIS2 BARO HPA Value",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "millibars"
            },
            ["N_FCU_EFIS2_BARO_INCH"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FCU_EFIS2_BARO_INCH",
                DisplayName = "EFIS2 BARO INHG Value",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "inHg"
            },
            // Note: KOHLSMAN SimVars removed - Fenix uses N_FCU_EFIS1/2_BARO_HPA/INCH instead

            // ========== ELECTRICAL (48 variables) ==========
            ["I_OH_ELEC_IDG2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_IDG2_U",
                DisplayName = "Electrical IDG 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_IDG1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_IDG1_U",
                DisplayName = "Electrical IDG 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GEN2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GEN2_U",
                DisplayName = "Electrical Generator 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GEN2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GEN2_L",
                DisplayName = "Electrical Generator 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GEN1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GEN1_U",
                DisplayName = "Electrical Generator 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GEN1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GEN1_L",
                DisplayName = "Electrical Generator 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GALY_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GALY_U",
                DisplayName = "Electrical Galley Cabin Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GALY_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GALY_L",
                DisplayName = "Electrical Galley Cabin Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_EXT_PWR_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_EXT_PWR_U",
                DisplayName = "Electrical External Power Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_EXT_PWR_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_EXT_PWR_L",
                DisplayName = "Electrical External Power Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_COMMERCIAL_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_COMMERCIAL_L",
                DisplayName = "Electrical Commercial Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_BUSTIE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_BUSTIE_L",
                DisplayName = "Electrical Bus Tie",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                // The OFF legend, as S_OH_ELEC_BUS_TIE's state: spoken as the bus tie, not the lamp
                ValueDescriptions = new Dictionary<double, string> {[0] = "Auto", [1] = "Off", [2] = "Off"}
            },
            ["I_OH_ELEC_BAT2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_BAT2_U",
                DisplayName = "Electrical Battery 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_BAT2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_BAT2_L",
                DisplayName = "Electrical Battery 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_BAT1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_BAT1_U",
                DisplayName = "Electrical Battery 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_BAT1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_BAT1_L",
                DisplayName = "Electrical Battery 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_APU_GENERATOR_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_APU_GENERATOR_U",
                DisplayName = "Electrical APU Generator Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_APU_GENERATOR_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_APU_GENERATOR_L",
                DisplayName = "Electrical APU Generator Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_AC_ESS_FEED_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_AC_ESS_FEED_U",
                DisplayName = "Electrical AC Essential Feed Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_AC_ESS_FEED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_AC_ESS_FEED_L",
                DisplayName = "Electrical AC Essential Feed Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // Switch Position Variables (combo boxes - read/write state)
            ["S_OH_ELEC_BAT1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_BAT1",
                DisplayName = "Battery 1 Switch",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_BAT2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_BAT2",
                DisplayName = "Battery 2 Switch",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Button Controls (write-only - execute RPN operations)
            ["S_OH_ELEC_GEN1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_GEN1",
                DisplayName = "Generator 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_GEN2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_GEN2",
                DisplayName = "Generator 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_EXT_PWR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_EXT_PWR",
                DisplayName = "External Power",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_ELEC_EXT_PWR_L"
            },
            ["S_OH_ELEC_APU_GEN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_APU_GENERATOR",
                DisplayName = "APU Generator",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            // Momentary (v3 Button_Momentary): each press flips the bus tie, shown in its light.
            ["S_OH_ELEC_BUS_TIE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_BUSTIE",
                DisplayName = "Bus Tie",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                // Its one light is the OFF legend, dark at AUTO (Cockpit_Behavior.xml: one annunciator node)
                StateVariable = "I_OH_ELEC_BUSTIE_L",
                StateLitText = "Off",
                StateDarkText = "Auto"
            },
            ["S_OH_ELEC_AC_ESS_FEED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_AC_ESS_FEED",
                DisplayName = "AC ESS Feed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_IDG1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_IDG1",
                DisplayName = "IDG 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_IDG2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_IDG2",
                DisplayName = "IDG 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_GALY"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_GALY",
                DisplayName = "Galley",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_COMMERCIAL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_COMMERCIAL",
                DisplayName = "Commercial",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_APU_MASTER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_APU_MASTER",
                DisplayName = "APU Master",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_APU_START"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_APU_START",
                DisplayName = "APU Start",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_ELEC_APU_START_L"
            },
            ["S_OH_ELEC_GEN1_LINE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_GEN1_LINE",
                DisplayName = "Emergency Gen 1 Line",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_EMER_GEN_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_EMER_GEN_TEST",
                DisplayName = "Emergency Gen Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_EMER_GEN_MAN_ON"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_EMER_GEN_MAN_ON",
                DisplayName = "Emergency Gen Manual On",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELEC_EMER_GEN_MAN_ON_Cover"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_EMER_GEN_MAN_ON_Cover",
                DisplayName = "Emergency Gen Manual On Cover",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Closed", [1] = "Open"}
            },
            ["S_OH_ELEC_EMER_GEN_TEST_Cover"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELEC_EMER_GEN_TEST_Cover",
                DisplayName = "Emergency Gen Test Cover",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Closed", [1] = "Open"}
            },

            // ========== ADIRS (11 variables) ==========
            // Note: Numeric keypad (0-9, CLR, ENT) will be added later

            // IR Mode Knobs
            ["S_OH_NAV_IR1_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_IR1_MODE",
                DisplayName = "IR 1 Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Nav", [2] = "Att"}
            },
            ["S_OH_NAV_IR2_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_IR2_MODE",
                DisplayName = "IR 2 Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Nav", [2] = "Att"}
            },
            ["S_OH_NAV_IR3_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_IR3_MODE",
                DisplayName = "IR 3 Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Nav", [2] = "Att"}
            },

            // ADR Buttons. The lower light is the OFF legend, the upper FAULT (measured 2026-10-22:
            // a press lit _L and switched ADR 1 off; _U lit during the self-test), so a lit _L is Off.
            ["S_OH_NAV_ADR1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_ADR1",
                DisplayName = "ADR 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_NAV_ADR1_L",
                StateLitText = "Off",
                StateDarkText = "On"
            },
            ["S_OH_NAV_ADR2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_ADR2",
                DisplayName = "ADR 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_NAV_ADR2_L",
                StateLitText = "Off",
                StateDarkText = "On"
            },
            ["S_OH_NAV_ADR3"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_ADR3",
                DisplayName = "ADR 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_NAV_ADR3_L",
                StateLitText = "Off",
                StateDarkText = "On"
            },

            // IR Push Buttons. As the ADRs: _L is the OFF legend (measured on IR 1, 2026-10-22).
            ["S_OH_NAV_IR1_SWITCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_IR1_SWITCH",
                DisplayName = "IR 1 Push",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_NAV_IR1_SWITCH_L",
                StateLitText = "Off",
                StateDarkText = "On"
            },
            ["S_OH_NAV_IR2_SWITCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_IR2_SWITCH",
                DisplayName = "IR 2 Push",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_NAV_IR2_SWITCH_L",
                StateLitText = "Off",
                StateDarkText = "On"
            },
            ["S_OH_NAV_IR3_SWITCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_IR3_SWITCH",
                DisplayName = "IR 3 Push",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_NAV_IR3_SWITCH_L",
                StateLitText = "Off",
                StateDarkText = "On"
            },

            // Display Selectors
            ["S_OH_NAV_DATA_DISP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_DATA_DISP",
                DisplayName = "Data Display",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Wind", [1] = "PPOS", [2] = "HDG", [3] = "STS", [4] = "TK/GS", [5] = "TEST"}
            },
            ["S_OH_NAV_SYS_DISP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_NAV_SYS_DISP",
                DisplayName = "System Display",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                // v3 model Knob_Increment 0..3, in the real SYS DISP selector's order (OFF, 1, 3, 2).
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "IR 1", [2] = "IR 3", [3] = "IR 2"}
            },

            // Keypad Buttons
            ["S_OH_ADIRS_KEY_0"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_0",
                DisplayName = "Key 0",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_1",
                DisplayName = "Key 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_2",
                DisplayName = "Key 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_3"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_3",
                DisplayName = "Key 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_4"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_4",
                DisplayName = "Key 4",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_5"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_5",
                DisplayName = "Key 5",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_6"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_6",
                DisplayName = "Key 6",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_7"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_7",
                DisplayName = "Key 7",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_8"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_8",
                DisplayName = "Key 8",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_9"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_9",
                DisplayName = "Key 9",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_CLR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_CLR",
                DisplayName = "Key Clear",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_ADIRS_KEY_ENT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ADIRS_KEY_ENT",
                DisplayName = "Key Enter",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // ========== RADIO MANAGEMENT PANEL (RMP) (42 variables) ==========

            // RMP1 Power Switch
            ["S_PED_RMP1_POWER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_POWER",
                DisplayName = "RMP1 Power",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // RMP1 Mode Selection Buttons (Momentary)
            ["S_PED_RMP1_VHF1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_VHF1",
                DisplayName = "RMP1 VHF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_VHF1"
            },
            ["S_PED_RMP1_VHF2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_VHF2",
                DisplayName = "RMP1 VHF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_VHF2"
            },
            ["S_PED_RMP1_VHF3"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_VHF3",
                DisplayName = "RMP1 VHF 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_VHF3"
            },
            ["S_PED_RMP1_HF1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_HF1",
                DisplayName = "RMP1 HF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_HF1"
            },
            ["S_PED_RMP1_HF2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_HF2",
                DisplayName = "RMP1 HF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_HF2"
            },
            ["S_PED_RMP1_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_NAV",
                DisplayName = "RMP1 NAV",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_NAV"
            },
            ["S_PED_RMP1_VOR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_VOR",
                DisplayName = "RMP1 VOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_VOR"
            },
            ["S_PED_RMP1_ILS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_ILS",
                DisplayName = "RMP1 ILS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_ILS"
            },
            ["S_PED_RMP1_MLS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_MLS",
                DisplayName = "RMP1 GLS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_MLS"
            },
            ["S_PED_RMP1_ADF"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_ADF",
                DisplayName = "RMP1 ADF",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_ADF"
            },
            ["S_PED_RMP1_BFO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_BFO",
                DisplayName = "RMP1 BFO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_BFO"
            },
            ["S_PED_RMP1_AM"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_AM",
                DisplayName = "RMP1 AM",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP1_AM"
            },

            // RMP2 Power Switch
            ["S_PED_RMP2_POWER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_POWER",
                DisplayName = "RMP2 Power",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // RMP2 Mode Selection Buttons (Momentary)
            ["S_PED_RMP2_VHF1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_VHF1",
                DisplayName = "RMP2 VHF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_VHF1"
            },
            ["S_PED_RMP2_VHF2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_VHF2",
                DisplayName = "RMP2 VHF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_VHF2"
            },
            ["S_PED_RMP2_VHF3"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_VHF3",
                DisplayName = "RMP2 VHF 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_VHF3"
            },
            ["S_PED_RMP2_HF1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_HF1",
                DisplayName = "RMP2 HF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_HF1"
            },
            ["S_PED_RMP2_HF2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_HF2",
                DisplayName = "RMP2 HF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_HF2"
            },
            ["S_PED_RMP2_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_NAV",
                DisplayName = "RMP2 NAV",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_NAV"
            },
            ["S_PED_RMP2_VOR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_VOR",
                DisplayName = "RMP2 VOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_VOR"
            },
            ["S_PED_RMP2_ILS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_ILS",
                DisplayName = "RMP2 ILS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_ILS"
            },
            ["S_PED_RMP2_MLS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_MLS",
                DisplayName = "RMP2 GLS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_MLS"
            },
            ["S_PED_RMP2_ADF"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_ADF",
                DisplayName = "RMP2 ADF",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_ADF"
            },
            ["S_PED_RMP2_BFO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_BFO",
                DisplayName = "RMP2 BFO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_BFO"
            },
            ["S_PED_RMP2_AM"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_AM",
                DisplayName = "RMP2 AM",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP2_AM"
            },

            // RMP3 Power Switch
            ["S_PED_RMP3_POWER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_POWER",
                DisplayName = "RMP3 Power",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // RMP3 Mode Selection Buttons (Momentary)
            ["S_PED_RMP3_VHF1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_VHF1",
                DisplayName = "RMP3 VHF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_VHF1"
            },
            ["S_PED_RMP3_VHF2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_VHF2",
                DisplayName = "RMP3 VHF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_VHF2"
            },
            ["S_PED_RMP3_VHF3"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_VHF3",
                DisplayName = "RMP3 VHF 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_VHF3"
            },
            ["S_PED_RMP3_HF1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_HF1",
                DisplayName = "RMP3 HF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_HF1"
            },
            ["S_PED_RMP3_HF2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_HF2",
                DisplayName = "RMP3 HF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_HF2"
            },
            ["S_PED_RMP3_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_NAV",
                DisplayName = "RMP3 NAV",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_NAV"
            },
            ["S_PED_RMP3_VOR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_VOR",
                DisplayName = "RMP3 VOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_VOR"
            },
            ["S_PED_RMP3_ILS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_ILS",
                DisplayName = "RMP3 ILS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_ILS"
            },
            ["S_PED_RMP3_MLS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_MLS",
                DisplayName = "RMP3 GLS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_MLS"
            },
            ["S_PED_RMP3_ADF"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_ADF",
                DisplayName = "RMP3 ADF",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_ADF"
            },
            ["S_PED_RMP3_BFO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_BFO",
                DisplayName = "RMP3 BFO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_BFO"
            },
            ["S_PED_RMP3_AM"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_AM",
                DisplayName = "RMP3 AM",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_PED_RMP3_AM"
            },

            // RMP Transfer Buttons
            ["S_PED_RMP1_XFER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP1_XFER",
                DisplayName = "RMP1 Transfer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_PED_RMP2_XFER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP2_XFER",
                DisplayName = "RMP2 Transfer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_PED_RMP3_XFER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_RMP3_XFER",
                DisplayName = "RMP3 Transfer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // ========== AUDIO CONTROL PANEL (ACP) (39 variables) ==========
            // No MLS channel: the model has the MLS knob, but the Fenix does not model MLS
            // reception, so its light I_ASP_MLS_1_REC never lights, even from the cockpit click
            // (measured 2026-10-16), and its volume and switch would drive nothing.
            // FenixAcpReceptionTests pins the omission.

            // Volume Controls (14 knobs)
            ["A_ASP_VHF_1_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_VHF_1_VOLUME",
                DisplayName = "ACP VHF 1 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_VHF_2_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_VHF_2_VOLUME",
                DisplayName = "ACP VHF 2 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_VHF_3_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_VHF_3_VOLUME",
                DisplayName = "ACP VHF 3 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_HF_1_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_HF_1_VOLUME",
                DisplayName = "ACP HF 1 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_HF_2_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_HF_2_VOLUME",
                DisplayName = "ACP HF 2 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_CAB_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_CAB_VOLUME",
                DisplayName = "ACP CAB Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_PA_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_PA_VOLUME",
                DisplayName = "ACP PA Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_INT_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_INT_VOLUME",
                DisplayName = "ACP INT Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_ILS_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_ILS_VOLUME",
                DisplayName = "ACP ILS Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_ADF_1_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_ADF_1_VOLUME",
                DisplayName = "ACP ADF 1 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_ADF_2_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_ADF_2_VOLUME",
                DisplayName = "ACP ADF 2 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_MARKER_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_MARKER_VOLUME",
                DisplayName = "ACP MARKER Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_VOR_1_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_VOR_1_VOLUME",
                DisplayName = "ACP VOR 1 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_ASP_VOR_2_VOLUME"] = new SimConnect.SimVarDefinition
            {
                Name = "A_ASP_VOR_2_VOLUME",
                DisplayName = "ACP VOR 2 Volume",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },

            // INTRAD Switch
            ["S_ASP_INTRAD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_INTRAD",
                DisplayName = "ACP INTRAD Switch",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "INT", [1] = "OFF", [2] = "RAD"}
            },

            // Transmit Buttons (8 momentary buttons)
            ["S_ASP_VHF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VHF_1_SEND",
                DisplayName = "ACP VHF 1 Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_VHF_1_SEND"
            },
            ["S_ASP_VHF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VHF_2_SEND",
                DisplayName = "ACP VHF 2 Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_VHF_2_SEND"
            },
            ["S_ASP_VHF_3_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VHF_3_SEND",
                DisplayName = "ACP VHF 3 Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_VHF_3_SEND"
            },
            ["S_ASP_HF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_HF_1_SEND",
                DisplayName = "ACP HF 1 Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_HF_1_SEND"
            },
            ["S_ASP_HF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_HF_2_SEND",
                DisplayName = "ACP HF 2 Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_HF_2_SEND"
            },
            ["S_ASP_CAB_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_CAB_SEND",
                DisplayName = "ACP CAB Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_CAB_SEND"
            },
            ["S_ASP_INT_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_INT_SEND",
                DisplayName = "ACP INT Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_INT_SEND"
            },
            ["S_ASP_PA_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_PA_SEND",
                DisplayName = "ACP PA Transmit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_PA_SEND"
            },

            // Additional Buttons (2 buttons)
            ["S_ASP_RESET"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_RESET",
                DisplayName = "ACP RESET",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_ASP_VOICE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VOICE",
                DisplayName = "ACP VOICE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ASP_VOICE"
            },

            // Receive Toggle Controls (14 combo boxes). Each latch's light is its UiEchoVariable;
            // VOR 1/2 light as NAV_1/NAV_2.
            ["S_ASP_VHF_1_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VHF_1_REC_LATCH",
                DisplayName = AcpVhf1Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_VHF_1_REC"
            },
            ["S_ASP_VHF_2_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VHF_2_REC_LATCH",
                DisplayName = AcpVhf2Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_VHF_2_REC"
            },
            ["S_ASP_VHF_3_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VHF_3_REC_LATCH",
                DisplayName = AcpVhf3Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_VHF_3_REC"
            },
            ["S_ASP_HF_1_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_HF_1_REC_LATCH",
                DisplayName = AcpHf1Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_HF_1_REC"
            },
            ["S_ASP_HF_2_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_HF_2_REC_LATCH",
                DisplayName = AcpHf2Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_HF_2_REC"
            },
            ["S_ASP_INT_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_INT_REC_LATCH",
                DisplayName = AcpIntReceive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_INT_REC"
            },
            ["S_ASP_CAB_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_CAB_REC_LATCH",
                DisplayName = AcpCabReceive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_CAB_REC"
            },
            ["S_ASP_PA_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_PA_REC_LATCH",
                DisplayName = AcpPaReceive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_PA_REC"
            },
            ["S_ASP_ILS_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_ILS_REC_LATCH",
                DisplayName = AcpIlsReceive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_ILS_REC"
            },
            ["S_ASP_VOR_1_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VOR_1_REC_LATCH",
                DisplayName = AcpVor1Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_NAV_1_REC"
            },
            ["S_ASP_VOR_2_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_VOR_2_REC_LATCH",
                DisplayName = AcpVor2Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_NAV_2_REC"
            },
            ["S_ASP_MARKER_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_MARKER_REC_LATCH",
                DisplayName = AcpMarkerReceive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_MARKER_REC"
            },
            ["S_ASP_ADF_1_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_ADF_1_REC_LATCH",
                DisplayName = AcpAdf1Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_ADF_1_REC"
            },
            ["S_ASP_ADF_2_REC_LATCH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ASP_ADF_2_REC_LATCH",
                DisplayName = AcpAdf2Receive,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn,
                UiEchoVariable = "I_ASP_ADF_2_REC"
            },

            // ========== EFIS LEFT (16 variables) ==========

            // ND Mode Selector
            ["S_FCU_EFIS1_ND_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_ND_MODE",
                DisplayName = "EFIS Left ND Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "LS", [1] = "VOR", [2] = "NAV", [3] = "ARC", [4] = "PLAN"}
            },

            // ND Range Selector
            ["S_FCU_EFIS1_ND_ZOOM"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_ND_ZOOM",
                DisplayName = "EFIS Left ND Range",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "10", [1] = "20", [2] = "40", [3] = "80", [4] = "160", [5] = "320"}
            },

            // Baro STD: a push/pull counter (v3 Knob_PushPullButton). Any increase selects STD, any
            // decrease QNH, so the panel offers a pull (+1) and a push (-1) stepped from the sim's own
            // count; the result is heard from I_FCU_EFIS1_QNH. The STD definition stays registered
            // (the First Officer's evaluator reads it) but is no panel control.
            ["S_FCU_EFIS1_BARO_STD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_BARO_STD",
                DisplayName = "EFIS Left Baro STD",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_FCU_EFIS1_BARO_PULL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_BARO_STD",
                DisplayName = "EFIS Left Baro Pull (STD)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_EFIS1_BARO_PUSH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_BARO_STD",
                DisplayName = "EFIS Left Baro Push (QNH)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Baro Knob Inc/Dec (Counter pattern)
            ["E_FCU_EFIS1_BARO_INC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_EFIS1_BARO_INC",
                DisplayName = "EFIS Left Baro Inc",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["E_FCU_EFIS1_BARO_DEC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_EFIS1_BARO_DEC",
                DisplayName = "EFIS Left Baro Dec",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // NAV Source Selectors
            ["S_FCU_EFIS1_NAV1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_NAV1",
                DisplayName = "EFIS Left NAV 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "ADF", [1] = "OFF", [2] = "VOR"}
            },
            ["S_FCU_EFIS1_NAV2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_NAV2",
                DisplayName = "EFIS Left NAV 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "ADF", [1] = "OFF", [2] = "VOR"}
            },

            // Navigation Filter Buttons
            ["S_FCU_EFIS1_ARPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_ARPT",
                DisplayName = "EFIS Left ARPT",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS1_ARPT",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS1_CSTR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_CSTR",
                DisplayName = "EFIS Left CSTR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS1_CSTR",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS1_WPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_WPT",
                DisplayName = "EFIS Left WPT",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS1_WPT",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS1_VORD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_VORD",
                DisplayName = "EFIS Left VOR-D",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS1_VORD",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS1_NDB"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_NDB",
                DisplayName = "EFIS Left NDB",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS1_NDB",
                PressTogglesStateVariable = true
            },

            // Flight Director & ILS Buttons
            ["S_FCU_EFIS1_FD_PRESS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_FD_PRESS",
                DisplayName = EfisLeftFdName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS1_FD",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS1_LS_PRESS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS1_LS_PRESS",
                DisplayName = EfisLeftLsName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS1_LS",
                PressTogglesStateVariable = true
            },

            // ========== EFIS RIGHT (16 variables) ==========

            // ND Mode Selector
            ["S_FCU_EFIS2_ND_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_ND_MODE",
                DisplayName = "EFIS Right ND Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "LS", [1] = "VOR", [2] = "NAV", [3] = "ARC", [4] = "PLAN"}
            },

            // ND Range Selector
            ["S_FCU_EFIS2_ND_ZOOM"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_ND_ZOOM",
                DisplayName = "EFIS Right ND Range",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "10", [1] = "20", [2] = "40", [3] = "80", [4] = "160", [5] = "320"}
            },

            // Baro STD: a push/pull counter, as on the left (pull +1 = STD, push -1 = QNH; heard from
            // I_FCU_EFIS2_QNH). The STD definition stays registered but is no panel control.
            ["S_FCU_EFIS2_BARO_STD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_BARO_STD",
                DisplayName = "EFIS Right Baro STD",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_FCU_EFIS2_BARO_PULL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_BARO_STD",
                DisplayName = "EFIS Right Baro Pull (STD)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_EFIS2_BARO_PUSH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_BARO_STD",
                DisplayName = "EFIS Right Baro Push (QNH)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Baro Knob Inc/Dec (Counter pattern)
            ["E_FCU_EFIS2_BARO_INC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_EFIS2_BARO_INC",
                DisplayName = "EFIS Right Baro Inc",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["E_FCU_EFIS2_BARO_DEC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_EFIS2_BARO_DEC",
                DisplayName = "EFIS Right Baro Dec",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // NAV Source Selectors
            ["S_FCU_EFIS2_NAV1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_NAV1",
                DisplayName = "EFIS Right NAV 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "ADF", [1] = "OFF", [2] = "VOR"}
            },
            ["S_FCU_EFIS2_NAV2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_NAV2",
                DisplayName = "EFIS Right NAV 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "ADF", [1] = "OFF", [2] = "VOR"}
            },

            // Navigation Filter Buttons
            ["S_FCU_EFIS2_ARPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_ARPT",
                DisplayName = "EFIS Right ARPT",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS2_ARPT",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS2_CSTR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_CSTR",
                DisplayName = "EFIS Right CSTR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS2_CSTR",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS2_WPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_WPT",
                DisplayName = "EFIS Right WPT",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS2_WPT",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS2_VORD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_VORD",
                DisplayName = "EFIS Right VOR-D",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS2_VORD",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS2_NDB"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_NDB",
                DisplayName = "EFIS Right NDB",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS2_NDB",
                PressTogglesStateVariable = true
            },

            // Flight Director & ILS Buttons
            ["S_FCU_EFIS2_FD_PRESS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_FD_PRESS",
                DisplayName = EfisRightFdName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS2_FD",
                PressTogglesStateVariable = true
            },
            ["S_FCU_EFIS2_LS_PRESS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EFIS2_LS_PRESS",
                DisplayName = EfisRightLsName,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EFIS2_LS",
                PressTogglesStateVariable = true
            },

            // ========== FCU (23 variables) ==========

            // Autopilot Buttons
            ["S_FCU_AP1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_AP1",
                DisplayName = "FCU AP1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_AP1"
            },
            ["S_FCU_AP2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_AP2",
                DisplayName = "FCU AP2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_AP2"
            },
            ["S_FCU_ATHR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_ATHR",
                DisplayName = "FCU ATHR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_ATHR"
            },

            // Mode Buttons
            ["S_FCU_LOC"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_LOC",
                DisplayName = "FCU LOC",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_LOC"
            },
            ["S_FCU_APPR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_APPR",
                DisplayName = "FCU APPR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_APPR"
            },
            ["S_FCU_EXPED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_EXPED",
                DisplayName = "FCU EXPED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_FCU_EXPED"
            },
            ["S_FCU_HDGVS_TRKFPA"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_HDGVS_TRKFPA",
                DisplayName = "FCU HDG/VS TRK/FPA",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Display Mode Buttons
            ["S_FCU_SPD_MACH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_SPD_MACH",
                DisplayName = "FCU SPD/MACH",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_METRIC_ALT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_METRIC_ALT",
                DisplayName = "FCU Metric Alt",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Altitude Controls
            ["E_FCU_ALTITUDE_INC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_ALTITUDE",
                DisplayName = "FCU Altitude Inc",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["E_FCU_ALTITUDE_DEC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_ALTITUDE",
                DisplayName = "FCU Altitude Dec",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_ALTITUDE_PUSH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_ALTITUDE",
                DisplayName = "FCU Altitude Push",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_ALTITUDE_PULL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_ALTITUDE",
                DisplayName = "FCU Altitude Pull",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_ALTITUDE_SCALE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_ALTITUDE_SCALE",
                DisplayName = "FCU Altitude Scale",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "100", [1] = "1000"}
            },

            // Heading Controls
            ["E_FCU_HEADING_INC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_HEADING",
                DisplayName = "FCU Heading Inc",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["E_FCU_HEADING_DEC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_HEADING",
                DisplayName = "FCU Heading Dec",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_HEADING_PUSH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_HEADING",
                DisplayName = "FCU Heading Push",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_HEADING_PULL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_HEADING",
                DisplayName = "FCU Heading Pull",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Speed Controls
            ["E_FCU_SPEED_INC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_SPEED",
                DisplayName = "FCU Speed Inc",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["E_FCU_SPEED_DEC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_SPEED",
                DisplayName = "FCU Speed Dec",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_SPEED_PUSH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_SPEED",
                DisplayName = "FCU Speed Push",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_SPEED_PULL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_SPEED",
                DisplayName = "FCU Speed Pull",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Vertical Speed Controls
            ["E_FCU_VS_INC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_VS",
                DisplayName = "FCU V/S Inc",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["E_FCU_VS_DEC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_FCU_VS",
                DisplayName = "FCU V/S Dec",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_VERTICAL_SPEED_PUSH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_VERTICAL_SPEED",
                DisplayName = "FCU V/S Push",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_FCU_VERTICAL_SPEED_PULL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FCU_VERTICAL_SPEED",
                DisplayName = "FCU V/S Pull",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // ========== AIR CONDITIONING AND PRESSURIZATION (18 variables) ==========

            // Bleed Buttons
            ["S_OH_PNEUMATIC_APU_BLEED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_APU_BLEED",
                DisplayName = "APU Bleed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_ENG1_BLEED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_ENG1_BLEED",
                DisplayName = "Engine 1 Bleed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_ENG2_BLEED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_ENG2_BLEED",
                DisplayName = "Engine 2 Bleed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Pack Buttons
            ["S_OH_PNEUMATIC_PACK_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_PACK_1",
                DisplayName = "Pack 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_PACK_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_PACK_2",
                DisplayName = "Pack 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Air Buttons
            ["S_OH_PNEUMATIC_HOT_AIR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_HOT_AIR",
                DisplayName = "Hot Air",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_RAM_AIR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_RAM_AIR",
                DisplayName = "Ram Air",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Pressurization
            ["S_OH_PNEUMATIC_DITCHING"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_DITCHING",
                DisplayName = "Ditching",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_PRESS_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_PRESS_MODE",
                DisplayName = "Pressurization Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Select", [1] = "Auto"}
            },
            ["A_OH_PNEUMATIC_LDG_ELEV"] = new SimConnect.SimVarDefinition
            {
                Name = "A_OH_PNEUMATIC_LDG_ELEV",
                DisplayName = "Landing Elevation",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[-3.00] = "-3.00", [-2.75] = "-2.75", [-2.50] = "-2.50", [-2.25] = "-2.25", [-2.00] = "-2.00", [-1.75] = "-1.75", [-1.50] = "-1.50", [-1.25] = "-1.25", [-1.00] = "-1.00", [-0.75] = "-0.75", [-0.50] = "-0.50", [-0.25] = "-0.25", [0.00] = "0.00", [0.25] = "0.25", [0.50] = "0.50", [0.75] = "0.75", [1.00] = "1.00", [1.25] = "1.25", [1.50] = "1.50", [1.75] = "1.75", [2.00] = "2.00", [2.25] = "2.25", [2.50] = "2.50", [2.75] = "2.75", [3.00] = "3.00", [3.25] = "3.25", [3.50] = "3.50", [3.75] = "3.75", [4.00] = "4.00", [4.25] = "4.25", [4.50] = "4.50", [4.75] = "4.75", [5.00] = "5.00", [5.25] = "5.25", [5.50] = "5.50", [5.75] = "5.75", [6.00] = "6.00", [6.25] = "6.25", [6.50] = "6.50", [6.75] = "6.75", [7.00] = "7.00", [7.25] = "7.25", [7.50] = "7.50", [7.75] = "7.75", [8.00] = "8.00", [8.25] = "8.25", [8.50] = "8.50", [8.75] = "8.75", [9.00] = "9.00", [9.25] = "9.25", [9.50] = "9.50", [9.75] = "9.75", [10.00] = "10.00", [10.25] = "10.25", [10.50] = "10.50", [10.75] = "10.75", [11.00] = "11.00", [11.25] = "11.25", [11.50] = "11.50", [11.75] = "11.75", [12.00] = "12.00", [12.25] = "12.25", [12.50] = "12.50", [12.75] = "12.75", [13.00] = "13.00", [13.25] = "13.25", [13.50] = "13.50", [13.75] = "13.75", [14.00] = "14.00"}
            },
            ["S_OH_PNEUMATIC_PRESS_MAN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_PRESS_MAN",
                DisplayName = "Manual Vertical Speed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                // Measured 2026-10-21 in MAN: 0 closes the outflow valve (DOWN), 2 opens it (UP).
                // Held, not sprung back: the valve moves while the switch is held.
                ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Mid", [2] = "Up"}
            },

            // Ventilation Buttons
            ["S_OH_PNEUMATIC_BLOWER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_BLOWER",
                DisplayName = "Blower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_EXTRACT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_EXTRACT",
                DisplayName = "Extract",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_CAB_FANS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_CAB_FANS",
                DisplayName = "Cabin Fans",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Selectors
            ["S_OH_PNEUMATIC_XBLEED_SELECTOR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_XBLEED_SELECTOR",
                DisplayName = "Cross Bleed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Shut", [1] = "Auto", [2] = "Open"}
            },
            ["S_OH_PNEUMATIC_PACK_FLOW"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_PACK_FLOW",
                DisplayName = "Pack Flow",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Low", [1] = "Normal", [2] = "High"}
            },

            // Temperature Controls
            ["A_OH_PNEUMATIC_COCKPIT_TEMP"] = new SimConnect.SimVarDefinition
            {
                Name = "A_OH_PNEUMATIC_COCKPIT_TEMP",
                DisplayName = "Cockpit Temperature",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0.0] = "0.0", [0.1] = "0.1", [0.2] = "0.2", [0.3] = "0.3", [0.4] = "0.4", [0.5] = "0.5", [0.6] = "0.6", [0.7] = "0.7", [0.8] = "0.8", [0.9] = "0.9", [1.0] = "1.0"}
            },
            ["A_OH_PNEUMATIC_FWD_TEMP"] = new SimConnect.SimVarDefinition
            {
                Name = "A_OH_PNEUMATIC_FWD_TEMP",
                DisplayName = "Forward Cabin Temperature",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0.0] = "0.0", [0.1] = "0.1", [0.2] = "0.2", [0.3] = "0.3", [0.4] = "0.4", [0.5] = "0.5", [0.6] = "0.6", [0.7] = "0.7", [0.8] = "0.8", [0.9] = "0.9", [1.0] = "1.0"}
            },
            ["A_OH_PNEUMATIC_AFT_TEMP"] = new SimConnect.SimVarDefinition
            {
                Name = "A_OH_PNEUMATIC_AFT_TEMP",
                DisplayName = "Aft Cabin Temperature",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0.0] = "0.0", [0.1] = "0.1", [0.2] = "0.2", [0.3] = "0.3", [0.4] = "0.4", [0.5] = "0.5", [0.6] = "0.6", [0.7] = "0.7", [0.8] = "0.8", [0.9] = "0.9", [1.0] = "1.0"}
            },

            // Cargo Controls
            ["S_OH_PNEUMATIC_HOT_AIR_AFT_CARGO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_HOT_AIR_AFT_CARGO",
                DisplayName = "Aft Cargo Hot Air",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE",
                DisplayName = "Cargo Aft Isolation Valve",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== FIRE PANEL ==========
            // Main Fire Push Buttons
            ["S_OH_FIRE_ENG1_BUTTON"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG1_BUTTON",
                DisplayName = "Engine 1 Fire Push Button",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Pressed"}
            },
            ["S_OH_FIRE_ENG2_BUTTON"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG2_BUTTON",
                DisplayName = "Engine 2 Fire Push Button",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Pressed"}
            },
            ["S_OH_FIRE_APU_BUTTON"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_APU_BUTTON",
                DisplayName = "APU Fire Push Button",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Pressed"}
            },

            // Fire Test Buttons
            ["S_OH_FIRE_ENG1_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG1_TEST",
                DisplayName = "Engine 1 Fire Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Test"}
            },
            ["S_OH_FIRE_ENG2_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG2_TEST",
                DisplayName = "Engine 2 Fire Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Test"}
            },
            ["S_OH_FIRE_APU_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_APU_TEST",
                DisplayName = "APU Fire Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Test"}
            },

            // Agent Discharge Buttons
            ["S_OH_FIRE_ENG1_AGENT1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG1_AGENT1",
                DisplayName = "Engine 1 Agent 1 Discharge",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Discharge"}
            },
            ["S_OH_FIRE_ENG1_AGENT2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG1_AGENT2",
                DisplayName = "Engine 1 Agent 2 Discharge",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Discharge"}
            },
            ["S_OH_FIRE_ENG2_AGENT1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG2_AGENT1",
                DisplayName = "Engine 2 Agent 1 Discharge",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Discharge"}
            },
            ["S_OH_FIRE_ENG2_AGENT2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_ENG2_AGENT2",
                DisplayName = "Engine 2 Agent 2 Discharge",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Discharge"}
            },
            ["S_OH_FIRE_APU_AGENT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FIRE_APU_AGENT",
                DisplayName = "APU Agent Discharge",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Discharge"}
            },

            // ========== HYDRAULIC PANEL ==========
            // Engine Pumps
            ["S_OH_HYD_ENG_1_PUMP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_ENG_1_PUMP",
                DisplayName = "Engine 1 Pump (Green)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_HYD_ENG_2_PUMP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_ENG_2_PUMP",
                DisplayName = "Engine 2 Pump (Yellow)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Electric Pumps
            ["S_OH_HYD_BLUE_ELEC_PUMP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_BLUE_ELEC_PUMP",
                DisplayName = "Blue Electric Pump",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_HYD_YELLOW_ELEC_PUMP"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_YELLOW_ELEC_PUMP",
                DisplayName = "Yellow Electric Pump",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_HYD_YELLOW_ELEC_PUMP_L"
            },

            // PTU and RAT
            ["S_OH_HYD_PTU"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_PTU",
                DisplayName = "Power Transfer Unit (PTU)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_HYD_RAT_MAN_ON"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_RAT_MAN_ON",
                DisplayName = "RAT Manual On",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Low Mechanical Valves
            ["S_OH_HYD_LMV_YELLOW"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_LMV_YELLOW",
                DisplayName = "LMV Yellow",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_HYD_LMV_GREEN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_LMV_GREEN",
                DisplayName = "LMV Green",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_HYD_LMV_BLUE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_LMV_BLUE",
                DisplayName = "LMV Blue",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_HYD_BLUE_PUMP_OVERRIDE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_HYD_BLUE_PUMP_OVERRIDE",
                DisplayName = "Blue Pump Override",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== FUEL PANEL ==========
            // Left Wing Tank Pumps
            ["S_OH_FUEL_LEFT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_LEFT_1",
                DisplayName = "Left Tank Pump 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_FUEL_LEFT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_LEFT_2",
                DisplayName = "Left Tank Pump 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Center Tank Pumps
            ["S_OH_FUEL_CENTER_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_CENTER_1",
                DisplayName = "Center Tank Pump 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_FUEL_CENTER_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_CENTER_2",
                DisplayName = "Center Tank Pump 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Right Wing Tank Pumps
            ["S_OH_FUEL_RIGHT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_RIGHT_1",
                DisplayName = "Right Tank Pump 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_FUEL_RIGHT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_RIGHT_2",
                DisplayName = "Right Tank Pump 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Crossfeed and Mode
            ["S_OH_FUEL_XFEED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_XFEED",
                DisplayName = "Crossfeed Valve",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Closed", [1] = "Open"}
            },
            ["S_OH_FUEL_MODE_SEL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FUEL_MODE_SEL",
                DisplayName = "Mode Selector",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== ANTI-ICE PANEL ==========
            // Engine Anti-Ice
            ["S_OH_PNEUMATIC_ENG1_ANTI_ICE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_ENG1_ANTI_ICE",
                DisplayName = "Engine 1 Anti-Ice",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_PNEUMATIC_ENG2_ANTI_ICE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_ENG2_ANTI_ICE",
                DisplayName = "Engine 2 Anti-Ice",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Wing Anti-Ice
            ["S_OH_PNEUMATIC_WING_ANTI_ICE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PNEUMATIC_WING_ANTI_ICE",
                DisplayName = "Wing Anti-Ice",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Probe Heat
            ["S_OH_PROBE_HEAT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_PROBE_HEAT",
                DisplayName = "Probe Heat",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Auto", [1] = "On"}
            },

            // ========== SWITCHING PANEL (6 variables) ==========

            // ATT HDG Selector (3-position knob)
            ["S_DISPLAY_ATT_HDG"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DISPLAY_ATT_HDG",
                DisplayName = "ATT HDG",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Capt on 3", [1] = "Normal", [2] = "F/O on 3"}
            },
            // AIR DATA Selector (3-position knob)
            ["S_DISPLAY_AIR_DATA"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DISPLAY_AIR_DATA",
                DisplayName = "AIR DATA",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Capt on 3", [1] = "Normal", [2] = "F/O on 3"}
            },
            // EIS DMC Selector (3-position knob)
            ["S_DISPLAY_EIS_DMC"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DISPLAY_EIS_DMC",
                DisplayName = "EIS DMC",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Capt on 3", [1] = "Normal", [2] = "F/O on 3"}
            },
            // ECAM/ND XFR Selector (3-position knob)
            ["S_DISPLAY_ECAM_ND_XFR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DISPLAY_ECAM_ND_XFR",
                DisplayName = "ECAM/ND XFR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Capt on 3", [1] = "Normal", [2] = "F/O on 3"}
            },

            // PFD/ND Transfer Captain (momentary button)
            ["S_DISPLAY_PFDND_XFER_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DISPLAY_PFDND_XFER_CAPT",
                DisplayName = "PFD/ND XFR Capt",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            // PFD/ND Transfer F/O (momentary button)
            ["S_DISPLAY_PFDND_XFER_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_DISPLAY_PFDND_XFER_FO",
                DisplayName = "PFD/ND XFR F/O",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },

            // ========== MAIN INSTRUMENT PANEL ==========
            // Auto Brakes - 3 momentary push buttons
            ["S_MIP_AUTOBRAKE_LO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_AUTOBRAKE_LO",
                DisplayName = "Autobrake Low",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_AUTOBRAKE_LO_L"
            },
            ["S_MIP_AUTOBRAKE_MED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_AUTOBRAKE_MED",
                DisplayName = "Autobrake Medium",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_AUTOBRAKE_MED_L"
            },
            ["S_MIP_AUTOBRAKE_MAX"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_AUTOBRAKE_MAX",
                DisplayName = "Autobrake Max",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_AUTOBRAKE_MAX_L"
            },

            // Landing Gear - Lever control
            ["S_MIP_GEAR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_GEAR",
                DisplayName = "Landing Gear",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Up", [1] = "Down"}
            },

            // Brake Fan
            ["S_MIP_BRAKE_FAN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_BRAKE_FAN",
                DisplayName = "Brake Fan",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Anti-Skid
            ["S_FC_MIP_ANTI_SKID"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_MIP_ANTI_SKID",
                DisplayName = "Anti-Skid",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Console Floor Lights
            ["S_MIP_LIGHT_CONSOLEFLOOR_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_LIGHT_CONSOLEFLOOR_CAPT",
                DisplayName = "Console Floor Light Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Dim", [2] = "Bright"}
            },
            ["S_MIP_LIGHT_CONSOLEFLOOR_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_LIGHT_CONSOLEFLOOR_FO",
                DisplayName = "Console Floor Light First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Dim", [2] = "Bright"}
            },

            // ISIS (Standby Instrument) - 6 momentary buttons
            ["S_MIP_ISFD_BUGS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_ISFD_BUGS",
                DisplayName = "ISIS Bugs",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_MIP_ISFD_LS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_ISFD_LS",
                DisplayName = "ISIS Localizer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_MIP_ISFD_PLUS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_ISFD_PLUS",
                DisplayName = "ISIS Plus",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_MIP_ISFD_MINUS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_ISFD_MINUS",
                DisplayName = "ISIS Minus",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_MIP_ISFD_RST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_ISFD_RST",
                DisplayName = "ISIS Reset",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // ISIS Baro Knob Inc/Dec (Counter pattern). Ctrl+B sets the ISIS baro too (the owner, 2026-11-05), but the knob
            // stays: on the ISIS's bugs page it steps the selected bug's value, the only way to set one.
            ["E_MIP_ISFD_BARO_INC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_MIP_ISFD_BARO_INC",
                DisplayName = "ISIS Baro Inc",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["E_MIP_ISFD_BARO_DEC"] = new SimConnect.SimVarDefinition
            {
                Name = "E_MIP_ISFD_BARO_DEC",
                DisplayName = "ISIS Baro Dec",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },

            // GPWS/Terrain Buttons
            ["S_MIP_GPWS_VISUAL_ALERT_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_GPWS_VISUAL_ALERT_CAPT",
                DisplayName = "GPWS GS Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_GPWS_VISUAL_ALERT_CAPT_L"
            },
            ["S_MIP_GPWS_VISUAL_ALERT_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_GPWS_VISUAL_ALERT_FO",
                DisplayName = "GPWS GS First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_GPWS_VISUAL_ALERT_FO_L"
            },
            ["S_MIP_GPWS_TERRAIN_ON_ND_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_GPWS_TERRAIN_ON_ND_CAPT",
                DisplayName = "Terrain on ND Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_GPWS_TERRAIN_ON_ND_CAPT_L"
            },
            ["S_MIP_GPWS_TERRAIN_ON_ND_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_GPWS_TERRAIN_ON_ND_FO",
                DisplayName = "Terrain on ND First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_GPWS_TERRAIN_ON_ND_FO_L"
            },

            // Warning/Message Buttons
            ["S_MIP_MASTER_WARNING_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_MASTER_WARNING_CAPT",
                DisplayName = "Master Warning Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_MASTER_WARNING_CAPT"
            },
            ["S_MIP_MASTER_WARNING_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_MASTER_WARNING_FO",
                DisplayName = "Master Warning First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_MASTER_WARNING_FO"
            },
            ["S_MIP_MASTER_CAUTION_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_MASTER_CAUTION_CAPT",
                DisplayName = "Master Caution Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_MASTER_CAUTION_CAPT"
            },
            ["S_MIP_MASTER_CAUTION_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_MASTER_CAUTION_FO",
                DisplayName = "Master Caution First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_MASTER_CAUTION_FO"
            },
            ["S_MIP_ATC_MSG_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_ATC_MSG_CAPT",
                DisplayName = "ATC Message Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_ATC_MSG_CAPT_L"
            },
            ["S_MIP_ATC_MSG_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_ATC_MSG_FO",
                DisplayName = "ATC Message First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_ATC_MSG_FO_L"
            },
            ["S_MIP_CHRONO_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_CHRONO_CAPT",
                DisplayName = "Chronometer Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_MIP_CHRONO_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_CHRONO_FO",
                DisplayName = "Chronometer First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Autoland Buttons
            ["S_MIP_AUTOLAND_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_AUTOLAND_CAPT",
                DisplayName = "Autoland Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_AUTOLAND_CAPT"
            },
            ["S_MIP_AUTOLAND_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_AUTOLAND_FO",
                DisplayName = "Autoland First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_MIP_AUTOLAND_FO"
            },

            // Main Instrument Panel Lights
            ["A_MIP_LIGHTING_MAP_L"] = new SimConnect.SimVarDefinition
            {
                Name = "A_MIP_LIGHTING_MAP_L",
                DisplayName = "Map Light Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },
            ["A_MIP_LIGHTING_MAP_R"] = new SimConnect.SimVarDefinition
            {
                Name = "A_MIP_LIGHTING_MAP_R",
                DisplayName = "Map Light Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },
            ["A_MIP_LIGHTING_FLOOD_MAIN"] = new SimConnect.SimVarDefinition
            {
                Name = "A_MIP_LIGHTING_FLOOD_MAIN",
                DisplayName = "Main Panel Flood Light",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },
            ["A_MIP_LIGHTING_FLOOD_PEDESTAL"] = new SimConnect.SimVarDefinition
            {
                Name = "A_MIP_LIGHTING_FLOOD_PEDESTAL",
                DisplayName = "Pedestal Flood Light",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },

            // Display Brightness Controls (PFD, ND, ND WX)
            ["A_DISPLAY_BRIGHTNESS_CO"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_CO",
                DisplayName = "Captain PFD Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },
            ["A_DISPLAY_BRIGHTNESS_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_FO",
                DisplayName = "First Officer PFD Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },
            ["A_DISPLAY_BRIGHTNESS_CI"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_CI",
                DisplayName = "Captain ND Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },
            ["A_DISPLAY_BRIGHTNESS_FI"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_FI",
                DisplayName = "First Officer ND Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },
            ["A_DISPLAY_BRIGHTNESS_CI_OUTER"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_CI_OUTER",
                DisplayName = "Captain ND WX Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },
            ["A_DISPLAY_BRIGHTNESS_FI_OUTER"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_FI_OUTER",
                DisplayName = "First Officer ND WX Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },

            // Chart Light Controls
            ["A_CHART_LIGHT_TEMP_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_CHART_LIGHT_TEMP_CAPT",
                DisplayName = "Captain Chart Light",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },
            ["A_CHART_LIGHT_TEMP_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "A_CHART_LIGHT_TEMP_FO",
                DisplayName = "First Officer Chart Light",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },

            // FCU and Pedestal Lighting Controls
            ["A_FCU_LIGHTING_TEXT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FCU_LIGHTING_TEXT",
                DisplayName = "FCU Display Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },
            ["A_PED_LIGHTING_PEDESTAL"] = new SimConnect.SimVarDefinition
            {
                Name = "A_PED_LIGHTING_PEDESTAL",
                DisplayName = "Pedestal Integral Lighting",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "Off",
                    [0.05] = "5%",
                    [0.1] = "10%",
                    [0.15] = "15%",
                    [0.2] = "20%",
                    [0.25] = "25%",
                    [0.3] = "30%",
                    [0.35] = "35%",
                    [0.4] = "40%",
                    [0.45] = "45%",
                    [0.5] = "50%",
                    [0.55] = "55%",
                    [0.6] = "60%",
                    [0.65] = "65%",
                    [0.7] = "70%",
                    [0.75] = "75%",
                    [0.8] = "80%",
                    [0.85] = "85%",
                    [0.9] = "90%",
                    [0.95] = "95%",
                    [1.0] = "100%"
                }
            },

            // Audio - Loudspeaker Volume Controls
            ["A_MIP_LOUDSPEAKER_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_MIP_LOUDSPEAKER_CAPT",
                DisplayName = "Loudspeaker Volume Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "0%",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },
            ["A_MIP_LOUDSPEAKER_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "A_MIP_LOUDSPEAKER_FO",
                DisplayName = "Loudspeaker Volume First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0.0] = "0%",
                    [0.1] = "10%",
                    [0.2] = "20%",
                    [0.3] = "30%",
                    [0.4] = "40%",
                    [0.5] = "50%",
                    [0.6] = "60%",
                    [0.7] = "70%",
                    [0.8] = "80%",
                    [0.9] = "90%",
                    [1.0] = "100%"
                }
            },

            // ========== OXYGEN PANEL ==========
            ["S_OH_OXYGEN_CREW_OXYGEN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_OXYGEN_CREW_OXYGEN",
                DisplayName = "Crew Oxygen",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_OXYGEN_HIGH_ALT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_OXYGEN_HIGH_ALT",
                DisplayName = "High Altitude Landing",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_OXYGEN_MASK_MAN_ON"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_OXYGEN_MASK_MAN_ON",
                DisplayName = "Mask Manual On",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Auto", [1] = "On"}
            },
            ["S_OH_OXYGEN_TMR_RESET"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_OXYGEN_TMR_RESET",
                DisplayName = "Oxygen Timer Reset",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_OXYGEN_TMR_RESET_L"
            },
            ["S_OXYGEN_MASK_1_TEST_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OXYGEN_MASK_1_TEST_CAPT",
                DisplayName = "Oxygen Mask 1 Test Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OXYGEN_MASK_1_TEST_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OXYGEN_MASK_1_TEST_FO",
                DisplayName = "Oxygen Mask 1 Test First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OXYGEN_MASK_2_TEST_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OXYGEN_MASK_2_TEST_CAPT",
                DisplayName = "Oxygen Mask 2 Test Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OXYGEN_MASK_2_TEST_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OXYGEN_MASK_2_TEST_FO",
                DisplayName = "Oxygen Mask 2 Test First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // ========== EVACUATION PANEL ==========
            ["S_OH_EVAC_CAPT_PURSER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EVAC_CAPT_PURSER",
                DisplayName = "Evac Capt/Purser Switch",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_EVAC_COMMAND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EVAC_COMMAND",
                DisplayName = "Evac Command",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_EVAC_HORN_SHUTOFF"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EVAC_HORN_SHUTOFF",
                DisplayName = "Evac Horn Shutoff",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== CALLS PANEL ==========
            // MECH, ALL, FWD and AFT are momentary pushbuttons (press and release); no light is registered.
            ["S_OH_CALLS_MECH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CALLS_MECH",
                DisplayName = "Calls Mechanic",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_CALLS_ALL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CALLS_ALL",
                DisplayName = "Calls All",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_CALLS_FWD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CALLS_FWD",
                DisplayName = "Calls Forward",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_CALLS_AFT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CALLS_AFT",
                DisplayName = "Calls Aft",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_CALLS_EMER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CALLS_EMER",
                DisplayName = "Calls Emergency",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_CALLS_EMER_Cover"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CALLS_EMER_Cover",
                DisplayName = "Calls Emergency Cover",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Closed", [1] = "Open"}
            },

            // ========== WIPERS PANEL ==========
            ["S_MISC_WIPER_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MISC_WIPER_CAPT",
                DisplayName = "Captain Wiper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Slow", [2] = "Fast"}
            },
            ["S_MISC_WIPER_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MISC_WIPER_FO",
                DisplayName = "First Officer Wiper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Slow", [2] = "Fast"}
            },
            ["S_MISC_WIPER_REPELLENT_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MISC_WIPER_REPELLENT_CAPT",
                DisplayName = "Captain Rain Repellent",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_MISC_WIPER_REPELLENT_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MISC_WIPER_REPELLENT_FO",
                DisplayName = "First Officer Rain Repellent",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== CARGO SMOKE PANEL ==========
            ["S_OH_CARGO_SMOKE_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CARGO_SMOKE_TEST",
                DisplayName = "Cargo Smoke Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            // Spring-loaded 3-position switches (v3 Switch_3Position_Hold), positions from the model's
            // tooltips: an end is written, then the switch returns to Rest (PulseSpringSwitch).
            ["S_OH_CARGO_DISC_1_OLD_LAYOUT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CARGO_DISC_1_OLD_LAYOUT",
                DisplayName = "Cargo Discharge 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Agent 2", [1] = "Rest", [2] = "Agent 1"}
            },
            ["S_OH_CARGO_DISC_2_OLD_LAYOUT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_CARGO_DISC_2_OLD_LAYOUT",
                DisplayName = "Cargo Discharge 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Agent 2", [1] = "Rest", [2] = "Agent 1"}
            },

            // ========== GPWS PANEL ==========
            ["S_OH_GPWS_TERR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_GPWS_TERR",
                DisplayName = "GPWS Terrain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_GPWS_SYS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_GPWS_SYS",
                DisplayName = "GPWS System",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_GPWS_LDG_FLAP3"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_GPWS_LDG_FLAP3",
                DisplayName = "GPWS Landing Flap 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_GPWS_GS_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_GPWS_GS_MODE",
                DisplayName = "GPWS Glideslope Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_GPWS_FLAP_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_GPWS_FLAP_MODE",
                DisplayName = "GPWS Flap Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== ENGINE PANEL ==========
            ["S_OH_ENG_MANSTART_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ENG_MANSTART_1",
                DisplayName = "Engine 1 Manual Start",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ENG_MANSTART_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ENG_MANSTART_2",
                DisplayName = "Engine 2 Manual Start",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            // Registered once each, here (a second, Continuous entry further down used to override
            // these). The labels are the ones pilots heard from it.
            ["S_OH_ENG_N1_MODE_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ENG_N1_MODE_1",
                DisplayName = "Engine N1 Mode 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ENG_N1_MODE_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ENG_N1_MODE_2",
                DisplayName = "Engine N1 Mode 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== MAINTENANCE PANEL ==========
            ["S_OH_AFT_FADEC_GND_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_AFT_FADEC_GND_1",
                DisplayName = "FADEC Ground 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_AFT_FADEC_GND_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_AFT_FADEC_GND_2",
                DisplayName = "FADEC Ground 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELT",
                DisplayName = "Emergency Locator Transmitter",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_ELT_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_ELT_TEST",
                DisplayName = "ELT Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_APU_AUTOEXTING_RESET"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_APU_AUTOEXTING_RESET",
                DisplayName = "APU Auto Extinguishing Reset",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_OH_APU_AUTOEXTING_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_APU_AUTOEXTING_TEST",
                DisplayName = "APU Auto Extinguishing Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            // Momentary pushbuttons. No StateVariable: measured 2026-10-21, their lights
            // (I_OH_SVCE_INT_OVRD, I_OH_LIGHTING_AVIONICS_COMPT) stay 0 on the ground whatever the press.
            ["S_OH_SVCE_INT_OVRD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_SVCE_INT_OVRD",
                DisplayName = "Service Interphone Override",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },
            ["S_OH_LIGHTING_AVIONICS_COMPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_LIGHTING_AVIONICS_COMPT",
                DisplayName = "Avionics Compartment Light",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // ========== PEDESTAL - ENGINES PANEL (3 variables) ==========
            ["S_ENG_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ENG_MODE",
                DisplayName = "Engine Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Crank", [1] = "Norm", [2] = "Ign/Start"}
            },
            ["S_ENG_MASTER_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ENG_MASTER_1",
                DisplayName = "Engine 1 Master",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["S_ENG_MASTER_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ENG_MASTER_2",
                DisplayName = "Engine 2 Master",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== PEDESTAL - WEATHER RADAR PANEL (7 variables) ==========
            // PWS Switch (Combo box)
            ["S_WR_PRED_WS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_WR_PRED_WS",
                DisplayName = "PWS (Predictive Wind Shear)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Auto"}
            },

            // System Switch (Combo box with 3 positions)
            ["S_WR_SYS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_WR_SYS",
                DisplayName = "System",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "1", [1] = "Off", [2] = "2"}
            },

            // GCS pushbutton (momentary; no light registered)
            ["S_WR_GCS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_WR_GCS",
                DisplayName = "GCS (Ground Clutter Suppression)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true
            },

            // Multiscan Switch (Combo box)
            ["S_WR_MULTISCAN"] = new SimConnect.SimVarDefinition
            {
                Name = "S_WR_MULTISCAN",
                DisplayName = "Multiscan",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // Tilt Knob (Combo box with 31 positions: -15 to +15)
            ["A_WR_TILT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_WR_TILT",
                DisplayName = "Tilt",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [-15] = "-15°", [-14] = "-14°", [-13] = "-13°", [-12] = "-12°", [-11] = "-11°",
                    [-10] = "-10°", [-9] = "-9°", [-8] = "-8°", [-7] = "-7°", [-6] = "-6°",
                    [-5] = "-5°", [-4] = "-4°", [-3] = "-3°", [-2] = "-2°", [-1] = "-1°",
                    [0] = "0°", [1] = "+1°", [2] = "+2°", [3] = "+3°", [4] = "+4°",
                    [5] = "+5°", [6] = "+6°", [7] = "+7°", [8] = "+8°", [9] = "+9°",
                    [10] = "+10°", [11] = "+11°", [12] = "+12°", [13] = "+13°", [14] = "+14°", [15] = "+15°"
                }
            },

            // Gain Knob (Combo box with 10 positions: -5 to +4)
            ["A_WR_GAIN"] = new SimConnect.SimVarDefinition
            {
                Name = "A_WR_GAIN",
                DisplayName = "Gain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [-5] = "-5", [-4] = "-4", [-3] = "-3", [-2] = "-2", [-1] = "-1",
                    [0] = "0", [1] = "+1", [2] = "+2", [3] = "+3", [4] = "+4"
                }
            },

            // Image Selector Knob (v3 model 0..3 in whole steps, in the real selector's order)
            ["S_WR_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_WR_MODE",
                DisplayName = "Image Selector",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "WX", [1] = "WX+T", [2] = "TURB", [3] = "MAP"}
            },

            // ========== COCKPIT — seats, comfort, standby, gravity gear ==========
            // All live-verified settable via the MobiFlight calculator path (SetLVar). Seats are
            // 3-position direction switches that HOLD the written value: the seat moves while the
            // switch is Up/Down (0/2) and the model auto-centers to Stop (1) at the travel limit.
            // Seat height/distance are Continuous+IsAnnounced so the combo auto-updates when the
            // model springs the 3-position switch back to Stop (1) at the travel limit. The spoken
            // call-out is silenced by default (seeded into FenixDisabledMonitorVariables — the combo
            // update runs BEFORE the announce gate in MainForm.OnSimVarUpdated, so the label tracks
            // the value without speech). The user can re-enable the call-out in the Ctrl+M monitor.
            ["S_SEAT_HEIGHT_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_SEAT_HEIGHT_CAPT", DisplayName = "Captain Seat Height", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Stop", [2] = "Up"} },
            ["S_SEAT_DISTANCE_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_SEAT_DISTANCE_CAPT", DisplayName = "Captain Seat Distance", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = new Dictionary<double, string> {[0] = "Aft", [1] = "Stop", [2] = "Forward"} },
            ["S_ARMREST_LEFT_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_ARMREST_LEFT_CAPT", DisplayName = "Captain Armrest Left", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Up"} },
            ["S_ARMREST_RIGHT_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_ARMREST_RIGHT_CAPT", DisplayName = "Captain Armrest Right", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Up"} },
            ["S_SEAT_HEIGHT_FO"] = new SimConnect.SimVarDefinition { Name = "S_SEAT_HEIGHT_FO", DisplayName = "First Officer Seat Height", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Stop", [2] = "Up"} },
            ["S_SEAT_DISTANCE_FO"] = new SimConnect.SimVarDefinition { Name = "S_SEAT_DISTANCE_FO", DisplayName = "First Officer Seat Distance", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = new Dictionary<double, string> {[0] = "Aft", [1] = "Stop", [2] = "Forward"} },
            ["S_ARMREST_LEFT_FO"] = new SimConnect.SimVarDefinition { Name = "S_ARMREST_LEFT_FO", DisplayName = "First Officer Armrest Left", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Up"} },
            ["S_ARMREST_RIGHT_FO"] = new SimConnect.SimVarDefinition { Name = "S_ARMREST_RIGHT_FO", DisplayName = "First Officer Armrest Right", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Up"} },
            ["S_SUNSHADE_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_SUNSHADE_CAPT", DisplayName = "Captain Sunshade", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Open", [1] = "Closed"} },
            ["S_SUNSHADE_FO"] = new SimConnect.SimVarDefinition { Name = "S_SUNSHADE_FO", DisplayName = "First Officer Sunshade", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Open", [1] = "Closed"} },
            ["S_WINDOW_BLINDS_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_WINDOW_BLINDS_CAPT", DisplayName = "Captain Window Blind", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Open", [1] = "Closed"} },
            ["S_WINDOW_BLINDS_FO"] = new SimConnect.SimVarDefinition { Name = "S_WINDOW_BLINDS_FO", DisplayName = "First Officer Window Blind", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Open", [1] = "Closed"} },
            ["S_WINDOW_BLINDS_REAR_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_WINDOW_BLINDS_REAR_CAPT", DisplayName = "Captain Rear Window Blind", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Open", [1] = "Closed"} },
            ["S_WINDOW_BLINDS_REAR_FO"] = new SimConnect.SimVarDefinition { Name = "S_WINDOW_BLINDS_REAR_FO", DisplayName = "First Officer Rear Window Blind", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Open", [1] = "Closed"} },
            ["S_STANDBY_COMPASS"] = new SimConnect.SimVarDefinition { Name = "S_STANDBY_COMPASS", DisplayName = "Standby Compass", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Stowed", [1] = "Deployed"} },
            ["S_STANDBY_ATTITUDE_CAGE"] = new SimConnect.SimVarDefinition { Name = "S_STANDBY_ATTITUDE_CAGE", DisplayName = "Standby Attitude Cage", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Normal", [1] = "Caged"} },
            ["S_JUMPSEAT"] = new SimConnect.SimVarDefinition { Name = "S_JUMPSEAT", DisplayName = "Jumpseat", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Stowed", [1] = "Deployed"} },
            ["S_JUMPSEAT_HEADREST"] = new SimConnect.SimVarDefinition { Name = "S_JUMPSEAT_HEADREST", DisplayName = "Jumpseat Headrest", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Down", [1] = "Up"} },
            ["S_PED_COCKPIT_DOOR_VIDEO"] = new SimConnect.SimVarDefinition { Name = "S_PED_COCKPIT_DOOR_VIDEO", DisplayName = "Pedestal Video", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, RenderAsButton = true },   // no light of its own: I_OH_COCKPIT_DOOR_VIDEO is the overhead VIDEO pb's (measured 2026-10-22)
            ["S_OXYGEN_MASK_COVER_CAPT"] = new SimConnect.SimVarDefinition { Name = "S_OXYGEN_MASK_COVER_CAPT", DisplayName = "Captain Oxygen Mask Cover", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Closed", [1] = "Open"} },
            ["S_OXYGEN_MASK_COVER_FO"] = new SimConnect.SimVarDefinition { Name = "S_OXYGEN_MASK_COVER_FO", DisplayName = "First Officer Oxygen Mask Cover", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Closed", [1] = "Open"} },
            // NOTE: S_OH_CALLS_EMER_Cover ("Calls Emergency Cover") is already defined+paneled in the overhead Calls panel — not re-added here.
            ["S_HYD_GRAVITY_GEAR_EXTEND"] = new SimConnect.SimVarDefinition { Name = "S_HYD_GRAVITY_GEAR_EXTEND", DisplayName = "Gravity Gear Extension", Type = SimConnect.SimVarType.LVar, UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, ValueDescriptions = new Dictionary<double, string> {[0] = "Stowed", [3] = "Extended"}, ValueToDescriptionKey = FenixA320GravityGear.DescriptionKey },

            // ========== PEDESTAL - ECAM PANEL (20 variables) ==========
            // Brightness Knobs (2 step-based combo boxes)
            ["A_DISPLAY_BRIGHTNESS_ECAM_U"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_ECAM_U",
                DisplayName = "Upper ECAM Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },
            ["A_DISPLAY_BRIGHTNESS_ECAM_L"] = new SimConnect.SimVarDefinition
            {
                Name = "A_DISPLAY_BRIGHTNESS_ECAM_L",
                DisplayName = "Lower ECAM Brightness",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = PercentSteps5
            },

            // ECAM System Page Buttons (18 buttons)
            ["S_ECAM_ENGINE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_ENGINE",
                DisplayName = "ECAM ENG",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_ENGINE"
            },
            ["S_ECAM_BLEED"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_BLEED",
                DisplayName = "ECAM BLEED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_BLEED"
            },
            ["S_ECAM_CAB_PRESS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_CAB_PRESS",
                DisplayName = "ECAM PRESS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_CAB_PRESS"
            },
            ["S_ECAM_ELEC"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_ELEC",
                DisplayName = "ECAM ELEC",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_ELEC"
            },
            ["S_ECAM_HYD"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_HYD",
                DisplayName = "ECAM HYD",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_HYD"
            },
            ["S_ECAM_FUEL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_FUEL",
                DisplayName = "ECAM FUEL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_FUEL"
            },
            ["S_ECAM_APU"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_APU",
                DisplayName = "ECAM APU",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_APU"
            },
            ["S_ECAM_COND"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_COND",
                DisplayName = "ECAM COND",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_COND"
            },
            ["S_ECAM_DOOR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_DOOR",
                DisplayName = "ECAM DOOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_DOOR"
            },
            ["S_ECAM_WHEEL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_WHEEL",
                DisplayName = "ECAM WHEEL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_WHEEL"
            },
            ["S_ECAM_FCTL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_FCTL",
                DisplayName = "ECAM F/CTL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_FCTL"
            },
            ["S_ECAM_ALL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_ALL",
                DisplayName = "ECAM ALL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_ECAM_STATUS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_STATUS",
                DisplayName = "ECAM STS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_STATUS"
            },
            ["S_ECAM_CLR_LEFT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_CLR_LEFT",
                DisplayName = "ECAM CLR Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_CLR_LEFT"
            },
            ["S_ECAM_CLR_RIGHT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_CLR_RIGHT",
                DisplayName = "ECAM CLR Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_CLR_RIGHT"
            },
            ["S_ECAM_RCL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_RCL",
                DisplayName = "ECAM RCL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_ECAM_TO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_TO",
                DisplayName = "ECAM TO CONFIG",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_ECAM_EMER_CANCEL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_ECAM_EMER_CANCEL",
                DisplayName = "ECAM EMER CANC",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_ECAM_EMER_CANCEL"
            },

            // ========== PEDESTAL - FLIGHT CONTROLS PANEL (5 variables) ==========
            ["S_MIP_PARKING_BRAKE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_PARKING_BRAKE",
                DisplayName = "Parking Brake",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["A_FC_SPEEDBRAKE"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_SPEEDBRAKE",
                DisplayName = "Speedbrake/Spoilers",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Armed", [1] = "Disarmed/Stowed", [2] = "Half Extended", [3] = "Fully Extended"}
            },
            ["S_FC_RUDDER_TRIM_LEFT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_RUDDER_TRIM",
                DisplayName = "Rudder Trim Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_FC_RUDDER_TRIM_RIGHT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_RUDDER_TRIM",
                DisplayName = "Rudder Trim Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_FC_RUDDER_TRIM_RESET"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_RUDDER_TRIM_RESET",
                DisplayName = "Rudder Trim Reset",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            // Pitch trim as a typed entry in degrees (0.3 = UP 0.3, -0.8 = DN 0.8), the scale the MCDU's
            // take-off trim and the ECAM show. It was a dropdown of the raw L:var in 1000 steps, a whole
            // degree each, which could not reach a real take-off trim. "_SET" makes it a text field.
            [FenixA320ElevatorTrim.SetKey] = new SimConnect.SimVarDefinition
            {
                Name = FenixA320ElevatorTrim.LVar,
                DisplayName = "Pitch Trim",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                UnparseableTextAsNaN = true,
                EntryHelpText = "Degrees, as the MCDU writes it: 0.3 for up 0.3, minus 0.8 for down 0.8. Range down 4 to up 13.5. Press Enter to set.",
            },
            ["S_FC_FLAPS_LEVER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_FLAPS",
                DisplayName = "Flaps Lever",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "0 (Retracted)", [1] = "1 (Config 1)", [2] = "2 (Config 2)", [3] = "3 (Config 3)", [4] = "4 (Full)"}
            },
            ["A_FC_THROTTLE_LEFT_INPUT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_THROTTLE_LEFT_INPUT",
                DisplayName = "Left Thrust Lever",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[1] = "Reverse", [2] = "Idle", [3] = "CLB", [4] = "FLX/MCT", [5] = "TOGA"}
            },
            ["A_FC_THROTTLE_RIGHT_INPUT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_THROTTLE_RIGHT_INPUT",
                DisplayName = "Right Thrust Lever",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[1] = "Reverse", [2] = "Idle", [3] = "CLB", [4] = "FLX/MCT", [5] = "TOGA"}
            },
            ["A_FC_THROTTLE_BOTH_INPUT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_THROTTLE_BOTH_INPUT",
                DisplayName = "Both Thrust Levers",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[1] = "Reverse", [2] = "Idle", [3] = "CLB", [4] = "FLX/MCT", [5] = "TOGA"}
            },
            ["S_FC_THR_INST_DISCONNECT1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_THR_INST_DISCONNECT1",
                DisplayName = "A/THR Disconnect Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_FC_THR_INST_DISCONNECT2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_THR_INST_DISCONNECT2",
                DisplayName = "A/THR Disconnect Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_FC_CAPT_INST_DISCONNECT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_CAPT_INST_DISCONNECT",
                DisplayName = "AP Disconnect Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },
            ["S_FC_FO_INST_DISCONNECT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_FO_INST_DISCONNECT",
                DisplayName = "AP Disconnect First Officer",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },

            // ========== PEDESTAL - ATC TCAS PANEL (9 variables) ==========

            // Transponder Mode Knob
            ["S_XPDR_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_XPDR_MODE",
                DisplayName = "TCAS Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "STBY", [1] = "TA", [2] = "TA/RA"}
            },

            // Transponder Operation Knob
            ["S_XPDR_OPERATION"] = new SimConnect.SimVarDefinition
            {
                Name = "S_XPDR_OPERATION",
                DisplayName = "Transponder Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "STBY", [1] = "AUTO", [2] = "ON"}
            },

            // ATC Switch
            ["S_XPDR_ATC"] = new SimConnect.SimVarDefinition
            {
                Name = "S_XPDR_ATC",
                DisplayName = "ATC Switch",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "ATC 1", [1] = "ATC 2"}
            },

            // Altitude Reporting Switch
            ["S_XPDR_ALTREPORTING"] = new SimConnect.SimVarDefinition
            {
                Name = "S_XPDR_ALTREPORTING",
                DisplayName = "Altitude Reporting",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // TCAS Traffic/Range Knob
            ["S_TCAS_RANGE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_TCAS_RANGE",
                DisplayName = "TCAS Traffic",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "THRT", [1] = "ALL", [2] = "ABV", [3] = "BLW"}
            },

            // IDENT Button
            ["S_XPDR_IDENT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_XPDR_IDENT",
                DisplayName = "IDENT",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },

            // CLR Button
            ["S_PED_ATC_CLR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_PED_ATC_CLR",
                DisplayName = "CLR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
            },

            // Transponder Code Set (Standard MSFS Event)
            ["TRANSPONDER_CODE_SET"] = new SimConnect.SimVarDefinition
            {
                Name = "XPNDR_SET",
                DisplayName = "Squawk Code",
                Type = SimConnect.SimVarType.Event,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest
            },

            // ========== SIGNS PANEL ==========
            // Seat Belt Signs
            ["S_OH_SIGNS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_SIGNS",
                DisplayName = "Seat Belt Signs",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // No Smoking Signs
            ["S_OH_SIGNS_SMOKING"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_SIGNS_SMOKING",
                DisplayName = "No Smoking Signs",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Auto", [2] = "On"}
            },

            // Emergency Exit Lights
            ["S_OH_INT_LT_EMER"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_INT_LT_EMER",
                DisplayName = "Emergency Exit Lights",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Arm", [2] = "On"}
            },

            // ========== EXTERNAL LIGHTS PANEL ==========
            // NAV & LOGO
            ["S_OH_EXT_LT_NAV_LOGO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_NAV_LOGO",
                DisplayName = "NAV & LOGO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Position one", [2] = "Position two"}
            },

            // STROBE
            ["S_OH_EXT_LT_STROBE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_STROBE",
                DisplayName = "Strobe",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Auto", [2] = "On"}
            },

            // BEACON
            ["S_OH_EXT_LT_BEACON"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_BEACON",
                DisplayName = "Beacon",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // WING
            ["S_OH_EXT_LT_WING"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_WING",
                DisplayName = "Wing",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // LANDING LEFT
            ["S_OH_EXT_LT_LANDING_L"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_LANDING_L",
                DisplayName = "Landing Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Retract", [1] = "Off", [2] = "On"}
            },

            // LANDING RIGHT
            ["S_OH_EXT_LT_LANDING_R"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_LANDING_R",
                DisplayName = "Landing Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Retract", [1] = "Off", [2] = "On"}
            },

            // LANDING BOTH
            ["S_OH_EXT_LT_LANDING_BOTH"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_LANDING_BOTH",
                DisplayName = "Landing Both",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Retract", [1] = "Off", [2] = "On"}
            },

            // RWY TURN OFF
            ["S_OH_EXT_LT_RWY_TURNOFF"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_RWY_TURNOFF",
                DisplayName = "Runway Turn Off",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // NOSE
            ["S_OH_EXT_LT_NOSE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_EXT_LT_NOSE",
                DisplayName = "Nose",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Taxi", [2] = "TO"}
            },

            // ========== INTERIOR LIGHTS PANEL ==========
            // DOME
            ["S_OH_INT_LT_DOME"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_INT_LT_DOME",
                DisplayName = "Dome",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Dim", [2] = "Bright"}
            },

            // ANNUNCIATOR
            ["S_OH_IN_LT_ANN_LT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_IN_LT_ANN_LT",
                DisplayName = "Annunciator",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Dim", [1] = "Bright", [2] = "Test"}
            },

            // ICE STANDBY
            ["S_OH_IN_LT_ICE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_IN_LT_ICE",
                DisplayName = "Ice Standby",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // CAPTAIN READING (0.1 steps)
            ["A_OH_LIGHTING_READING_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "A_OH_LIGHTING_READING_CAPT",
                DisplayName = "Captain Reading",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0.0] = "0.0", [0.1] = "0.1", [0.2] = "0.2", [0.3] = "0.3", [0.4] = "0.4", [0.5] = "0.5", [0.6] = "0.6", [0.7] = "0.7", [0.8] = "0.8", [0.9] = "0.9", [1.0] = "1.0"}
            },

            // FO READING (0.1 steps)
            ["A_OH_LIGHTING_READING_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "A_OH_LIGHTING_READING_FO",
                DisplayName = "FO Reading",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0.0] = "0.0", [0.1] = "0.1", [0.2] = "0.2", [0.3] = "0.3", [0.4] = "0.4", [0.5] = "0.5", [0.6] = "0.6", [0.7] = "0.7", [0.8] = "0.8", [0.9] = "0.9", [1.0] = "1.0"}
            },

            // OVERHEAD INTEGRAL (0.05 steps)
            ["A_OH_LIGHTING_OVD"] = new SimConnect.SimVarDefinition
            {
                Name = "A_OH_LIGHTING_OVD",
                DisplayName = "Overhead Integral",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> {[0.0] = "0.00", [0.05] = "0.05", [0.1] = "0.10", [0.15] = "0.15", [0.2] = "0.20", [0.25] = "0.25", [0.3] = "0.30", [0.35] = "0.35", [0.4] = "0.40", [0.45] = "0.45", [0.5] = "0.50", [0.55] = "0.55", [0.6] = "0.60", [0.65] = "0.65", [0.7] = "0.70", [0.75] = "0.75", [0.8] = "0.80", [0.85] = "0.85", [0.9] = "0.90", [0.95] = "0.95", [1.0] = "1.00"}
            },

            // ========== FLIGHT CONTROLS PANEL ==========
            // ELAC 1
            ["S_OH_FLT_CTL_ELAC_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FLT_CTL_ELAC_1",
                DisplayName = "ELAC 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ELAC 2
            ["S_OH_FLT_CTL_ELAC_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FLT_CTL_ELAC_2",
                DisplayName = "ELAC 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // SEC 1
            ["S_OH_FLT_CTL_SEC_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FLT_CTL_SEC_1",
                DisplayName = "SEC 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // SEC 2
            ["S_OH_FLT_CTL_SEC_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FLT_CTL_SEC_2",
                DisplayName = "SEC 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // SEC 3
            ["S_OH_FLT_CTL_SEC_3"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FLT_CTL_SEC_3",
                DisplayName = "SEC 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // FAC 1
            ["S_OH_FLT_CTL_FAC_1"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FLT_CTL_FAC_1",
                DisplayName = "FAC 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // FAC 2
            ["S_OH_FLT_CTL_FAC_2"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_FLT_CTL_FAC_2",
                DisplayName = "FAC 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== VOICE RECORDER PANEL ==========
            // GND CTL
            ["S_OH_RCRD_GND_CTL"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_RCRD_GND_CTL",
                DisplayName = "GND CTL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                RenderAsButton = true,
                StateVariable = "I_OH_RCRD_GND_CTL_L"
            },

            // CVR ERASE
            ["S_OH_RCRD_ERASE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_RCRD_ERASE",
                DisplayName = "CVR Erase",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // CVR TEST
            ["S_OH_RCRD_TEST"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_RCRD_TEST",
                DisplayName = "CVR Test",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            // ========== COCKPIT DOOR PANEL ==========
            // The door itself, as the First Officer closes it before start and opens it at shutdown
            // (FenixActionExecutor.SetCockpitDoor; a model L:var, 0 closed / 1 open, a write holds: measured
            // 2026-10-23). It says itself when it moves (the First Officer's write, a click in the cockpit);
            // a panel set is the combo's own echo (CORE-8). The two lights that only mirror it stay silent.
            ["S_COCKPIT_DOOR"] = new SimConnect.SimVarDefinition
            {
                Name = "S_COCKPIT_DOOR",
                DisplayName = "Cockpit Door",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },
            // The overhead VIDEO pushbutton
            ["S_OH_COCKPIT_DOOR_VIDEO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_COCKPIT_DOOR_VIDEO",
                DisplayName = "Overhead Video",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },

            ["N_ELEC_VOLT_BAT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "N_ELEC_VOLT_BAT_1",
                DisplayName = "Battery 1 Voltage Display",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_ELEC_VOLT_BAT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "N_ELEC_VOLT_BAT_2",
                DisplayName = "Battery 2 Voltage Display",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["B_ELEC_BUS_POWER_AC_STAT_INV"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_AC_STAT_INV",
                DisplayName = "ELEC BUS POWER AC STAT INV STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_AC_ESS"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_AC_ESS",
                DisplayName = "ELEC BUS POWER AC ESS STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_AC_1"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_AC_1",
                DisplayName = "ELEC BUS POWER AC 1 STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_AC_2"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_AC_2",
                DisplayName = "ELEC BUS POWER AC 2 STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_AC_ESS_SHED"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_AC_ESS_SHED",
                DisplayName = "ELEC BUS POWER AC ESS SHED STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_DC_ESS"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_DC_ESS",
                DisplayName = "ELEC BUS POWER DC ESS STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_DC_SERVICE"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_DC_SERVICE",
                DisplayName = "ELEC BUS POWER DC SERVICE STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_DC_BAT"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_DC_BAT",
                DisplayName = "ELEC BUS POWER DC BAT STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_DC_ESS_SHED"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_DC_ESS_SHED",
                DisplayName = "ELEC BUS POWER DC ESS SHED STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_DC_1"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_DC_1",
                DisplayName = "ELEC BUS POWER DC 1 STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },
            ["B_ELEC_BUS_POWER_DC_2"] = new SimConnect.SimVarDefinition
            {
                Name = "B_ELEC_BUS_POWER_DC_2",
                DisplayName = "ELEC BUS POWER DC 2 STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Unpowered", [1] = "Powered"}
            },

            // ========== ENGINES (6 variables; N1 MODE is registered with the overhead Engine panel) ==========
            ["I_OH_ENG_MANSTART_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ENG_MANSTART_2_L",
                DisplayName = "Engine Manual Start 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ENG_MANSTART_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ENG_MANSTART_1_L",
                DisplayName = "Engine Manual Start 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_APU_START_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_APU_START_U",
                DisplayName = "APU Start Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_APU_START_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_APU_START_L",
                DisplayName = "APU Start Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_APU_MASTER_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_APU_MASTER_U",
                DisplayName = "APU Master Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_APU_MASTER_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_APU_MASTER_L",
                DisplayName = "APU Master Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== FLIGHT CONTROLS (3 variables) ==========
            ["S_FC_FLAPS"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_FLAPS",
                DisplayName = "Flaps",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Up", [1] = "1", [2] = "2", [3] = "3", [4] = "Full"}
            },

            // ========== FUEL (16 variables) ==========
            ["I_OH_FUEL_RIGHT_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_RIGHT_2_U",
                DisplayName = "Fuel Wing Tank Pump Right 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_RIGHT_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_RIGHT_2_L",
                DisplayName = "Fuel Wing Tank Pump Right 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_RIGHT_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_RIGHT_1_U",
                DisplayName = "Fuel Wing Tank Pump Right 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_RIGHT_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_RIGHT_1_L",
                DisplayName = "Fuel Wing Tank Pump Right 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_LEFT_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_LEFT_2_U",
                DisplayName = "Fuel Wing Tank Pump Left 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_LEFT_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_LEFT_2_L",
                DisplayName = "Fuel Wing Tank Pump Left 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_LEFT_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_LEFT_1_U",
                DisplayName = "Fuel Wing Tank Pump Left 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_LEFT_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_LEFT_1_L",
                DisplayName = "Fuel Wing Tank Pump Left 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_MODE_SEL_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_MODE_SEL_U",
                DisplayName = "Fuel Mode Select Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_MODE_SEL_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_MODE_SEL_L",
                DisplayName = "Fuel Mode Select Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_XFEED_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_XFEED_U",
                DisplayName = "Fuel Crossfeed Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_XFEED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_XFEED_L",
                DisplayName = "Fuel Crossfeed Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_CENTER_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_CENTER_2_U",
                DisplayName = "Fuel Center Tank Pump 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_CENTER_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_CENTER_2_L",
                DisplayName = "Fuel Center Tank Pump 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_CENTER_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_CENTER_1_U",
                DisplayName = "Fuel Center Tank Pump 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FUEL_CENTER_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FUEL_CENTER_1_L",
                DisplayName = "Fuel Center Tank Pump 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== GEAR (17 variables) ==========
            ["I_MIP_GEAR_RED"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GEAR_RED",
                DisplayName = "MainPanel Landing Gear Arrow",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GEAR_3_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GEAR_3_U",
                DisplayName = "MainPanel Landing Gear 3 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GEAR_3_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GEAR_3_L",
                DisplayName = "MainPanel Landing Gear 3 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GEAR_2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GEAR_2_U",
                DisplayName = "MainPanel Landing Gear 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GEAR_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GEAR_2_L",
                DisplayName = "MainPanel Landing Gear 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GEAR_1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GEAR_1_U",
                DisplayName = "MainPanel Landing Gear 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GEAR_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GEAR_1_L",
                DisplayName = "MainPanel Landing Gear 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_BRAKE_FAN_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_BRAKE_FAN_U",
                DisplayName = "MainPanel Brake Fan Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_BRAKE_FAN_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_BRAKE_FAN_L",
                DisplayName = "MainPanel Brake Fan Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOBRAKE_MED_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOBRAKE_MED_U",
                DisplayName = "MainPanel Autobrake Medium Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOBRAKE_MED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOBRAKE_MED_L",
                DisplayName = "MainPanel Autobrake Medium Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOBRAKE_MAX_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOBRAKE_MAX_U",
                DisplayName = "MainPanel Autobrake Max Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOBRAKE_MAX_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOBRAKE_MAX_L",
                DisplayName = "MainPanel Autobrake Max Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOBRAKE_LO_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOBRAKE_LO_U",
                DisplayName = "MainPanel Autobrake Low Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_AUTOBRAKE_LO_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_AUTOBRAKE_LO_L",
                DisplayName = "MainPanel Autobrake Low Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["S_MIP_PARKING_BRAKE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_MIP_PARKING_BRAKE",
                DisplayName = "PARKING BRAKE STATE LED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["S_FC_CAPT_TILLER_PEDAL_DISCONNECT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_FC_CAPT_TILLER_PEDAL_DISCONNECT",
                DisplayName = "Led PedalDisc Capt",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== HYDRAULIC (13 variables) ==========
            ["I_OH_HYD_PTU_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_PTU_U",
                DisplayName = "Hydraulic PTU Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_PTU_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_PTU_L",
                DisplayName = "Hydraulic PTU Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_ENG_2_PUMP_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_ENG_2_PUMP_U",
                DisplayName = "Hydraulic Engine 2 Pump Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_ENG_2_PUMP_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_ENG_2_PUMP_L",
                DisplayName = "Hydraulic Engine 2 Pump Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_ENG_1_PUMP_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_ENG_1_PUMP_U",
                DisplayName = "Hydraulic Engine 1 Pump Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_ENG_1_PUMP_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_ENG_1_PUMP_L",
                DisplayName = "Hydraulic Engine 1 Pump Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_YELLOW_ELEC_PUMP_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_YELLOW_ELEC_PUMP_U",
                DisplayName = "Hydraulic Electrical Pump Yellow Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_YELLOW_ELEC_PUMP_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_YELLOW_ELEC_PUMP_L",
                DisplayName = "Hydraulic Electrical Pump Yellow Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_BLUE_ELEC_PUMP_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_BLUE_ELEC_PUMP_U",
                DisplayName = "Hydraulic Electrical Pump Blue Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_BLUE_ELEC_PUMP_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_BLUE_ELEC_PUMP_L",
                DisplayName = "Hydraulic Electrical Pump Blue Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== LIGHTS (2 variables) ==========
            // A_MIP_LIGHTING_FLOOD_MAIN is not here: it is the Main Instrument Lights panel knob
            // (OnRequest, 0-100 %), defined once above. A second entry here silently replaced it.
            ["A_FCU_LIGHTING"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FCU_LIGHTING",
                DisplayName = "FCU INTEG BRIGHTNESS VALUE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_PED_LIGHTING_PEDESTAL"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_LIGHTING_PEDESTAL",
                DisplayName = "FNX32 Pedestal Back Lighting Value",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== LIGHTS (INTERIOR) (1 variables) ==========

            // ========== MCDU (20 variables) ==========
            ["I_CDU2_RDY"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_RDY",
                DisplayName = "MCDU RDY FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_RDY"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_RDY",
                DisplayName = "MCDU RDY Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU2_MCDU_MENU"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_MCDU_MENU",
                DisplayName = "MCDU MENU FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_MCDU_MENU"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_MCDU_MENU",
                DisplayName = "MCDU MENU Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU2_IND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_IND",
                DisplayName = "MCDU IND FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_IND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_IND",
                DisplayName = "MCDU IND Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU2_FM2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_FM2",
                DisplayName = "MCDU FM2 FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_FM2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_FM2",
                DisplayName = "MCDU FM2 Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU2_FM1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_FM1",
                DisplayName = "MCDU FM1 FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_FM1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_FM1",
                DisplayName = "MCDU FM1 Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU2_FM"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_FM",
                DisplayName = "MCDU FM FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_FM"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_FM",
                DisplayName = "MCDU FM Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU2_FAIL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_FAIL",
                DisplayName = "MCDU FAIL FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_FAIL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_FAIL",
                DisplayName = "MCDU FAIL Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU2_DASH"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU2_DASH",
                DisplayName = "MCDU Dash FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_CDU1_DASH"] = new SimConnect.SimVarDefinition
            {
                Name = "I_CDU1_DASH",
                DisplayName = "MCDU Dash Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["N_MISC_PERF_TO_V1"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MISC_PERF_TO_V1",
                DisplayName = "MCDU V1 Speed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "knots",
                NotSetBelow = 1,   // a cleared speed reads 0: "not set", never "0"
            },
            ["N_MISC_PERF_TO_V2"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MISC_PERF_TO_V2",
                DisplayName = "MCDU V2 Speed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "knots",
                NotSetBelow = 1,
            },
            ["N_MISC_PERF_TO_VR"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MISC_PERF_TO_VR",
                DisplayName = "MCDU VR Speed",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "knots",
                NotSetBelow = 1,
            },
            // Take-off roll "V1" / "Rotate" / "V2" as those speeds are reached (FenixTakeoffCallouts),
            // the A320 pattern: indicated airspeed per SIM_FRAME (ExcludeFromBatch + HighFrequency),
            // consumed, never spoken, hidden from Ctrl+M; each call is muted by its speed's row above.
            [FenixTakeoffCallouts.IasKey] = new SimConnect.SimVarDefinition
            {
                Name = "AIRSPEED INDICATED",
                DisplayName = "Take-off callout airspeed",
                Type = SimConnect.SimVarType.SimVar,
                Units = "knots",
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ExcludeFromBatch = true,
                HighFrequency = true,
                ExcludeFromMonitorManager = true,
            },
            ["N_MISC_PERF_TO_FLEX"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MISC_PERF_TO_FLEX",
                DisplayName = "MCDU Flex Temp",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },

            // ========== MISCELLANEOUS (31 variables) ==========
            ["I_OH_CARGO_SMOKE_FWD_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_CARGO_SMOKE_FWD_U",
                DisplayName = "CargoSmoke Forward",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_CARGO_SMOKE_AFT_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_CARGO_SMOKE_AFT_U",
                DisplayName = "CargoSmoke Aft",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_HOT_AIR_AFT_CARGO_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_HOT_AIR_AFT_CARGO_U",
                DisplayName = "CargoHeat Hot Air Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_HOT_AIR_AFT_CARGO_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_HOT_AIR_AFT_CARGO_L",
                DisplayName = "CargoHeat Hot Air Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE_U",
                DisplayName = "CargoHeat Aft Isolation Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE_L",
                DisplayName = "CargoHeat Aft Isolation Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_RCRD_GND_CTL_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_RCRD_GND_CTL_L",
                DisplayName = "Recorder Ground Control",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_SVCE_INT_OVRD"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_SVCE_INT_OVRD",
                DisplayName = "OverheadMisc Svce Int",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_OXYGEN_TMR_RESET_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_OXYGEN_TMR_RESET_U",
                DisplayName = "OverheadMisc Oxygen TMR Reset Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_OXYGEN_TMR_RESET_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_OXYGEN_TMR_RESET_L",
                DisplayName = "OverheadMisc Oxygen TMR Reset Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_LMV_YELLOW_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_LMV_YELLOW_L",
                DisplayName = "OverheadMisc LMV Yellow",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_LMV_GREEN_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_LMV_GREEN_L",
                DisplayName = "OverheadMisc LMV Green",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_HYD_LMV_BLUE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_LMV_BLUE_L",
                DisplayName = "OverheadMisc LMV Blue",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_AFT_FADEC_GND_2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_AFT_FADEC_GND_2_L",
                DisplayName = "OverheadMisc Engine FADEC Ground 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_AFT_FADEC_GND_1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_AFT_FADEC_GND_1_L",
                DisplayName = "OverheadMisc Engine FADEC Ground 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_COCKPIT_DOOR_VIDEO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_COCKPIT_DOOR_VIDEO",
                DisplayName = "OverheadMisc Cockpit Door Video",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                // The overhead VIDEO pb's OFF legend (S_OH_COCKPIT_DOOR_VIDEO 0 lights it, measured
                // 2026-10-22): spoken as the video, not the lamp
                ValueDescriptions = new Dictionary<double, string> {[0] = "On", [1] = "Off", [2] = "Off"}
            },
            ["I_OH_HYD_BLUE_PUMP_OVERRIDE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_HYD_BLUE_PUMP_OVERRIDE_L",
                DisplayName = "OverheadMisc Blue Pump Override",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_LIGHTING_AVIONICS_COMPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_LIGHTING_AVIONICS_COMPT",
                DisplayName = "OverheadMisc Avionics Compt Light",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_APU_AUTOEXTING_TEST_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_APU_AUTOEXTING_TEST_U",
                DisplayName = "OverheadMisc APU Auto Exiting Test Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_APU_AUTOEXTING_TEST_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_APU_AUTOEXTING_TEST_L",
                DisplayName = "OverheadMisc APU Auto Exiting Test Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            // Lit while the cockpit door is open (measured 2026-10-23), so silent: S_COCKPIT_DOOR says the door.
            ["I_OH_DOOR_CTL_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_DOOR_CTL_U",
                DisplayName = "OverheadMisc Cockpit Door CTL Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["I_OH_DOOR_CTL_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_DOOR_CTL_L",
                DisplayName = "OverheadMisc Cockpit Door CTL Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_TOILET"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_TOILET",
                DisplayName = "OverheadMisc Toilet",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["S_TRAY_TABLE_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "S_TRAY_TABLE_CAPT",
                DisplayName = "MISC CAPT TRAY TABLE STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Stowed", [1] = "Deployed"}
            },
            ["S_TRAY_TABLE_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "S_TRAY_TABLE_FO",
                DisplayName = "MISC FO TRAY TABLE STATUS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Stowed", [1] = "Deployed"}
            },
            ["N_MIP_CLOCK_CHRONO"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MIP_CLOCK_CHRONO",
                DisplayName = "CLOCK CHRONO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_MIP_CLOCK_ELAPSED"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MIP_CLOCK_ELAPSED",
                DisplayName = "CLOCK ELAPSED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_MIP_CLOCK_MODE"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MIP_CLOCK_MODE",
                DisplayName = "CLOCK UTC MODE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            // The pedestal OPEN light: lit while the cockpit door is open (measured 2026-10-23), so silent:
            // S_COCKPIT_DOOR says the door.
            ["I_PED_COCKPIT_DOOR_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_COCKPIT_DOOR_U",
                DisplayName = "PedestalMisc Cockpit Door Open (V2)",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = OffOn
            },
            ["I_PED_COCKPIT_DOOR_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_COCKPIT_DOOR_L",
                DisplayName = "Cockpit Door Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== NAVIGATION (3 variables) ==========
            ["I_OH_NAV_ADIRS_QUEUE_CLR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADIRS_QUEUE_CLR",
                DisplayName = "ADIRS Key Clear Dot",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_NAV_ADIRS_QUEUE_ENT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_NAV_ADIRS_QUEUE_ENT",
                DisplayName = "ADIRS Key Enter Dot",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            // ========== RADIO (119 variables) ==========
            ["I_ASP3_VOICE"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_VOICE",
                DisplayName = "ACP3 VOICE Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_VHF_3_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_VHF_3_SEND",
                DisplayName = "ACP3 VHF 3 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_VHF_3_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_VHF_3_CALL",
                DisplayName = "ACP3 VHF 3 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_VHF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_VHF_2_SEND",
                DisplayName = "ACP3 VHF 2 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_VHF_2_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_VHF_2_CALL",
                DisplayName = "ACP3 VHF 2 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_VHF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_VHF_1_SEND",
                DisplayName = "ACP3 VHF 1 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_VHF_1_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_VHF_1_CALL",
                DisplayName = "ACP3 VHF 1 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_INT_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_INT_SEND",
                DisplayName = "ACP3 INT Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_INT_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_INT_CALL",
                DisplayName = "ACP3 INT Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_HF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_HF_2_SEND",
                DisplayName = "ACP3 HF 2 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_HF_2_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_HF_2_CALL",
                DisplayName = "ACP3 HF 2 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_HF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_HF_1_SEND",
                DisplayName = "ACP3 HF 1 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_HF_1_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_HF_1_CALL",
                DisplayName = "ACP3 HF 1 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_CAB_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_CAB_SEND",
                DisplayName = "ACP3 CAB Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_VOICE"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_VOICE",
                DisplayName = "ACP2 VOICE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_VHF_3_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_VHF_3_SEND",
                DisplayName = "ACP2 VHF 3 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_VHF_3_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_VHF_3_CALL",
                DisplayName = "ACP2 VHF 3 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_VHF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_VHF_2_SEND",
                DisplayName = "ACP2 VHF 2 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_VHF_2_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_VHF_2_CALL",
                DisplayName = "ACP2 VHF 2 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_VHF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_VHF_1_SEND",
                DisplayName = "ACP2 VHF 1 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_VHF_1_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_VHF_1_CALL",
                DisplayName = "ACP2 VHF 1 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_PA_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_PA_SEND",
                DisplayName = "ACP2 PA SEND",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_INT_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_INT_SEND",
                DisplayName = "ACP2 INT Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_INT_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_INT_CALL",
                DisplayName = "ACP2 INT Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_HF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_HF_2_SEND",
                DisplayName = "ACP2 HF 2 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_HF_2_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_HF_2_CALL",
                DisplayName = "ACP2 HF 2 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_HF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_HF_1_SEND",
                DisplayName = "ACP2 HF 1 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_HF_1_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_HF_1_CALL",
                DisplayName = "ACP2 HF 1 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_CAB_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_CAB_SEND",
                DisplayName = "ACP2 CAB Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VOICE"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VOICE",
                DisplayName = "ACP1 VOICE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_3_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_3_SEND",
                DisplayName = "ACP1 VHF 3 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_3_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_3_CALL",
                DisplayName = "ACP1 VHF 3 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_2_SEND",
                DisplayName = "ACP1 VHF 2 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_2_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_2_CALL",
                DisplayName = "ACP1 VHF 2 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_1_SEND",
                DisplayName = "ACP1 VHF 1 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_1_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_1_CALL",
                DisplayName = "ACP1 VHF 1 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_PA_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_PA_SEND",
                DisplayName = "ACP1 PA SEND",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_INT_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_INT_SEND",
                DisplayName = "ACP1 INT Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_INT_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_INT_CALL",
                DisplayName = "ACP1 INT Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_HF_2_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_HF_2_SEND",
                DisplayName = "ACP1 HF 2 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_HF_2_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_HF_2_CALL",
                DisplayName = "ACP1 HF 2 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_HF_1_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_HF_1_SEND",
                DisplayName = "ACP1 HF 1 Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_HF_1_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_HF_1_CALL",
                DisplayName = "ACP1 HF 1 Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_CAB_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_CAB_SEND",
                DisplayName = "ACP1 CAB Send",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_VOR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_VOR",
                DisplayName = "RMP3 VOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_VHF3"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_VHF3",
                DisplayName = "RMP3 VHF 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_VHF2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_VHF2",
                DisplayName = "RMP3 VHF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_VHF1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_VHF1",
                DisplayName = "RMP3 VHF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_SEL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_SEL",
                DisplayName = "RMP3 SEL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_NAV",
                DisplayName = "RMP3 NAV",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_ILS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_ILS",
                DisplayName = "RMP3 LS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_HF2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_HF2",
                DisplayName = "RMP3 HF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_HF1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_HF1",
                DisplayName = "RMP3 HF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_MLS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_MLS",
                DisplayName = "RMP3 GLS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_BFO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_BFO",
                DisplayName = "RMP3 BFO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_AM"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_AM",
                DisplayName = "RMP3 AM",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP3_ADF"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP3_ADF",
                DisplayName = "RMP3 ADF",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_VOR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_VOR",
                DisplayName = "RMP2 VOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_VHF3"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_VHF3",
                DisplayName = "RMP2 VHF 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_VHF2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_VHF2",
                DisplayName = "RMP2 VHF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_VHF1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_VHF1",
                DisplayName = "RMP2 VHF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_SEL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_SEL",
                DisplayName = "RMP2 SEL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_NAV",
                DisplayName = "RMP2 NAV",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_ILS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_ILS",
                DisplayName = "RMP2 LS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_HF2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_HF2",
                DisplayName = "RMP2 HF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_HF1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_HF1",
                DisplayName = "RMP2 HF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_MLS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_MLS",
                DisplayName = "RMP2 GLS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_BFO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_BFO",
                DisplayName = "RMP2 BFO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_AM"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_AM",
                DisplayName = "RMP2 AM",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP2_ADF"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP2_ADF",
                DisplayName = "RMP2 ADF",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_VOR"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_VOR",
                DisplayName = "RMP1 VOR",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_VHF3"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_VHF3",
                DisplayName = "RMP1 VHF 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_VHF2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_VHF2",
                DisplayName = "RMP1 VHF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_VHF1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_VHF1",
                DisplayName = "RMP1 VHF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_SEL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_SEL",
                DisplayName = "RMP1 SEL",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_NAV",
                DisplayName = "RMP1 NAV",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_ILS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_ILS",
                DisplayName = "RMP1 LS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_HF2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_HF2",
                DisplayName = "RMP1 HF 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_HF1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_HF1",
                DisplayName = "RMP1 HF 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_MLS"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_MLS",
                DisplayName = "RMP1 GLS",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_BFO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_BFO",
                DisplayName = "RMP1 BFO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_AM"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_AM",
                DisplayName = "RMP1 AM",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_PED_RMP1_ADF"] = new SimConnect.SimVarDefinition
            {
                Name = "I_PED_RMP1_ADF",
                DisplayName = "RMP1 ADF",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_PA_SEND"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_PA_SEND",
                DisplayName = "ACP3 PA SEND",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            // ========== COM RADIO FREQUENCIES (standard SimConnect for direct tuning) ==========
            ["COM_STANDBY_FREQUENCY_SET:1"] = new SimConnect.SimVarDefinition
            {
                Name = "COM STANDBY FREQUENCY:1",
                DisplayName = "COM1 Standby",
                Type = SimConnect.SimVarType.SimVar,
                Units = "MHz",
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
            },
            ["COM_STANDBY_FREQUENCY_SET:2"] = new SimConnect.SimVarDefinition
            {
                Name = "COM STANDBY FREQUENCY:2",
                DisplayName = "COM2 Standby",
                Type = SimConnect.SimVarType.SimVar,
                Units = "MHz",
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
            },
            ["COM_STANDBY_FREQUENCY_SET:3"] = new SimConnect.SimVarDefinition
            {
                Name = "COM STANDBY FREQUENCY:3",
                DisplayName = "COM3 Standby",
                Type = SimConnect.SimVarType.SimVar,
                Units = "MHz",
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
            },
            // ========== RMP FREQUENCY INDICATORS (Fenix LVars for monitoring) ==========
            ["N_PED_RMP1_ACTIVE"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_RMP1_ACTIVE",
                DisplayName = "RMP1 Active",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_PED_RMP1_STDBY"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_RMP1_STDBY",
                DisplayName = "RMP1 Standby",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_PED_RMP2_ACTIVE"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_RMP2_ACTIVE",
                DisplayName = "RMP2 Active",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_PED_RMP2_STDBY"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_RMP2_STDBY",
                DisplayName = "RMP2 Standby",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_PED_RMP3_ACTIVE"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_RMP3_ACTIVE",
                DisplayName = "RMP3 Active",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_PED_RMP3_STDBY"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_RMP3_STDBY",
                DisplayName = "RMP3 Standby",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_FREQ_STANDBY_XPDR_SELECTED"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FREQ_STANDBY_XPDR_SELECTED",
                DisplayName = "Squawk standby",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_FREQ_XPDR_SELECTED"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FREQ_XPDR_SELECTED",
                DisplayName = "Squawk",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_PED_XPDR_CHAR_DISPLAYED"] = new SimConnect.SimVarDefinition
            {
                Name = "N_PED_XPDR_CHAR_DISPLAYED",
                DisplayName = "PED XPDR CHARED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["I_ASP_VHF_1_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_1_REC",
                DisplayName = AcpVhf1Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_2_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_2_REC",
                DisplayName = AcpVhf2Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_VHF_3_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_VHF_3_REC",
                DisplayName = AcpVhf3Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_HF_1_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_HF_1_REC",
                DisplayName = AcpHf1Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_HF_2_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_HF_2_REC",
                DisplayName = AcpHf2Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_INT_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_INT_REC",
                DisplayName = AcpIntReceive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_CAB_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_CAB_REC",
                DisplayName = AcpCabReceive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_PA_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_PA_REC",
                DisplayName = AcpPaReceive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_NAV_1_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_NAV_1_REC",
                DisplayName = AcpVor1Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_NAV_2_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_NAV_2_REC",
                DisplayName = AcpVor2Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_MARKER_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_MARKER_REC",
                DisplayName = AcpMarkerReceive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_ILS_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_ILS_REC",
                DisplayName = AcpIlsReceive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_ADF_1_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_ADF_1_REC",
                DisplayName = AcpAdf1Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP_ADF_2_REC"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_ADF_2_REC",
                DisplayName = AcpAdf2Receive + AcpLightSuffix,
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // ========== SAFETY (20 variables) ==========
            ["I_OH_OXYGEN_PASSENGER_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_OXYGEN_PASSENGER_U",
                DisplayName = "Oxygen Passenger",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_OXYGEN_CREW_OXYGEN_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_OXYGEN_CREW_OXYGEN_L",
                DisplayName = "Oxygen Crew",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_OXYGEN_HIGH_ALT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_OXYGEN_HIGH_ALT_L",
                DisplayName = "Oxygen High Alt Landing",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_CARGO_SMOKE_DISCHARGE_2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_CARGO_SMOKE_DISCHARGE_2",
                DisplayName = "CargoSmoke Discharge Available",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_CARGO_SMOKE_DISCHARGE_1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_CARGO_SMOKE_DISCHARGE_1",
                DisplayName = "CargoSmoke Discharge Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_CARGO_SMOKE_DISCHARGE_AGENT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_CARGO_SMOKE_DISCHARGE_AGENT_2",
                DisplayName = "CargoSmoke Discharge Agent",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG2_AGENT2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG2_AGENT2_U",
                DisplayName = "Fire Engine 2 Agent 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG2_AGENT2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG2_AGENT2_L",
                DisplayName = "Fire Engine 2 Agent 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG2_AGENT1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG2_AGENT1_U",
                DisplayName = "Fire Engine 2 Agent 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG2_AGENT1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG2_AGENT1_L",
                DisplayName = "Fire Engine 2 Agent 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG1_AGENT2_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG1_AGENT2_U",
                DisplayName = "Fire Engine 1 Agent 2 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG1_AGENT2_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG1_AGENT2_L",
                DisplayName = "Fire Engine 1 Agent 2 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG1_AGENT1_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG1_AGENT1_U",
                DisplayName = "Fire Engine 1 Agent 1 Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG1_AGENT1_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG1_AGENT1_L",
                DisplayName = "Fire Engine 1 Agent 1 Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_APU_AGENT_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_APU_AGENT_U",
                DisplayName = "Fire APU Agent Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_APU_AGENT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_APU_AGENT_L",
                DisplayName = "Fire APU Agent Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG1_BUTTON"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG1_BUTTON",
                DisplayName = "OH Fire Eng1 Button LED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_ENG2_BUTTON"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_ENG2_BUTTON",
                DisplayName = "OH Fire Eng2 Button LED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_FIRE_APU_BUTTON"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_FIRE_APU_BUTTON",
                DisplayName = "OH Fire APU Button LED",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["B_INT_CFSBLT"] = new SimConnect.SimVarDefinition
            {
                Name = "B_INT_CFSBLT",
                DisplayName = "OVHD SEAT BELT SIGN ON",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["S_OH_SIGNS_SMOKING_STATE"] = new SimConnect.SimVarDefinition
            {
                Name = "S_OH_SIGNS_SMOKING",
                DisplayName = "No Smoking Sign State",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "Auto", [2] = "On"}
            },
            ["A_FC_THROTTLE_LEFT_INPUT_STATE"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_THROTTLE_LEFT_INPUT",
                DisplayName = "Left Thrust Lever",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> {[1] = "Reverse", [2] = "Idle", [3] = "CLB", [4] = "FLX/MCT", [5] = "TOGA"}
            },
            ["A_FC_THROTTLE_RIGHT_INPUT_STATE"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_THROTTLE_RIGHT_INPUT",
                DisplayName = "Right Thrust Lever",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> {[1] = "Reverse", [2] = "Idle", [3] = "CLB", [4] = "FLX/MCT", [5] = "TOGA"}
            },
            ["A_FC_SPEEDBRAKE_STATE"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_SPEEDBRAKE",
                DisplayName = "Spoilers",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Armed", [1] = "Disarmed/Stowed", [2] = "Half Extended", [3] = "Fully Extended"}
            },

            // ========== WARNING (31 variables) ==========
            ["I_OH_EVAC_COMMAND_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_EVAC_COMMAND_U",
                DisplayName = "Evacuation Command Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_EVAC_COMMAND_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_EVAC_COMMAND_L",
                DisplayName = "Evacuation Command Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_EMERG_GEN_FAULT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_EMERG_GEN_FAULT",
                DisplayName = "EmergencyElectrical RAT Emergency Generator",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GEN1_LINE_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GEN1_LINE_U",
                DisplayName = "EmergencyElectrical Generator 1 Line Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_ELEC_GEN1_LINE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_ELEC_GEN1_LINE_L",
                DisplayName = "EmergencyElectrical Generator 1 Line Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_CALLS_EMER_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_CALLS_EMER_U",
                DisplayName = "Call Emergency Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_CALLS_EMER_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_CALLS_EMER_L",
                DisplayName = "Call Emergency Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ENG_FIRE_2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ENG_FIRE_2",
                DisplayName = "Throttle Engine Fire 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ENG_FIRE_1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ENG_FIRE_1",
                DisplayName = "Throttle Engine Fire 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ENG_FAULT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ENG_FAULT_2",
                DisplayName = "Throttle Engine Fault 2",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ENG_FAULT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ENG_FAULT_1",
                DisplayName = "Throttle Engine Fault 1",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_INT_LT_EMER_OFF"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_INT_LT_EMER_OFF",
                DisplayName = "Sign Emergency Exit",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GPWS_VISUAL_ALERT_FO_u"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GPWS_VISUAL_ALERT_FO_u",
                DisplayName = "MainPanel GPWS GS FO Fault",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GPWS_VISUAL_ALERT_FO_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GPWS_VISUAL_ALERT_FO_L",
                DisplayName = "MainPanel GPWS GS FO Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GPWS_VISUAL_ALERT_CAPT_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GPWS_VISUAL_ALERT_CAPT_U",
                DisplayName = "MainPanel GPWS GS Captain Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_GPWS_VISUAL_ALERT_CAPT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_GPWS_VISUAL_ALERT_CAPT_L",
                DisplayName = "MainPanel GPWS GS Captain Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_GPWS_TERR_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_GPWS_TERR_U",
                DisplayName = "GPWS Terrain Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_GPWS_TERR_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_GPWS_TERR_L",
                DisplayName = "GPWS Terrain Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_GPWS_SYS_U"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_GPWS_SYS_U",
                DisplayName = "GPWS System Upper",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_GPWS_SYS_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_GPWS_SYS_L",
                DisplayName = "GPWS System Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_GPWS_LDG_FLAP3_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_GPWS_LDG_FLAP3_L",
                DisplayName = "GPWS Landing Flap 3",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_GPWS_GS_MODE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_GPWS_GS_MODE_L",
                DisplayName = "GPWS GS Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_OH_GPWS_FLAP_MODE_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_OH_GPWS_FLAP_MODE_L",
                DisplayName = "GPWS Flap Mode",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_MASTER_WARNING_FO_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_WARNING_FO_L",
                DisplayName = "Master Warning FO Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            // A lit master warning reads 2 on v3 (measured 2026-10-21, both sides): its own Off/On/On,
            // never the shared OffOn. The cautions read 1 when lit.
            ["I_MIP_MASTER_WARNING_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_WARNING_FO",
                DisplayName = "Master Warning FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "On", [2] = "On"}
            },
            ["I_MIP_MASTER_WARNING_CAPT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_WARNING_CAPT_L",
                DisplayName = "Master Warning Captain Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_MASTER_WARNING_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_WARNING_CAPT",
                DisplayName = "Master Warning Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> {[0] = "Off", [1] = "On", [2] = "On"}   // lit = 2 on v3
            },
            ["I_MIP_MASTER_CAUTION_FO_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_CAUTION_FO_L",
                DisplayName = "Master Caution FO Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_MASTER_CAUTION_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_CAUTION_FO",
                DisplayName = "Master Caution FO",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_MASTER_CAUTION_CAPT_L"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_CAUTION_CAPT_L",
                DisplayName = "Master Caution Captain Lower",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_MIP_MASTER_CAUTION_CAPT"] = new SimConnect.SimVarDefinition
            {
                Name = "I_MIP_MASTER_CAUTION_CAPT",
                DisplayName = "Master Caution Captain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },

            // TAKEOFF ASSIST VARIABLES (dynamically monitored when takeoff assist is active)
            // PLANE_PITCH_DEGREES and PLANE_BANK_DEGREES now in BaseAircraftDefinition.cs
            ["PLANE_HEADING_DEGREES_MAGNETIC"] = new SimConnect.SimVarDefinition
            {
                Name = "PLANE HEADING DEGREES MAGNETIC",
                DisplayName = "Magnetic Heading",
                Type = SimConnect.SimVarType.SimVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest, // Registered at startup, monitored when takeoff assist is active
                IsAnnounced = false, // Handled by TakeoffAssistManager
                Units = "radians" // Note: Despite name, returns radians!
            },

            // Total fuel on board for the First Officer's Cockpit Preparation read-back ("Fuel
            // quantity: CHECKED"): the stock weight in POUNDS, the same name and unit the fuel
            // hotkey reads (HotkeyAction.ReadFuelInfo -> RequestFuelQuantityKg); FenixStateEvaluator.FuelText turns it
            // into kilograms. OnRequest — the FO window polls it (OnRequestPollFields) — and a
            // silent cache, so it is hidden from the Ctrl+M monitor list and not a panel control.
            ["FUEL TOTAL QUANTITY WEIGHT"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL TOTAL QUANTITY WEIGHT",
                DisplayName = "Total Fuel Weight",
                Type = SimConnect.SimVarType.SimVar,
                Units = "pounds",
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ExcludeFromMonitorManager = true,
            },

            // Unused Variables - Available for future use
            // Comment out variables here when they're not needed for active monitoring
            // Uncomment and move back up when needed

            /*
            ["A_FC_ELEVATOR_TRIM"] = new SimConnect.SimVarDefinition
            {
                Name = "A_FC_ELEVATOR_TRIM",
                DisplayName = "ELEVATOR TRIM POSITION",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["A320_FC_L_FLAPS"] = new SimConnect.SimVarDefinition
            {
                Name = "A320_FC_L_FLAPS",
                DisplayName = "FC FLAPS EFFECTIVE LEFT POSITION",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["A320_FC_R_FLAPS"] = new SimConnect.SimVarDefinition
            {
                Name = "A320_FC_R_FLAPS",
                DisplayName = "FC FLAPS EFFECTIVE RIGHT POSITION",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_MIP_CLOCK_UTC"] = new SimConnect.SimVarDefinition
            {
                Name = "N_MIP_CLOCK_UTC",
                DisplayName = "CLOCK UTC",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_HYD_PRESSURE_BRAKE_LEFT"] = new SimConnect.SimVarDefinition
            {
                Name = "N_HYD_PRESSURE_BRAKE_LEFT",
                DisplayName = "BRAKE HYD PRESSURE LEFT NEEDLE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_HYD_PRESSURE_BRAKE_RIGHT"] = new SimConnect.SimVarDefinition
            {
                Name = "N_HYD_PRESSURE_BRAKE_RIGHT",
                DisplayName = "BRAKE HYD PRESSURE RIGHT NEEDLE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["N_HYD_PRESSURE_BRAKE_ACCU"] = new SimConnect.SimVarDefinition
            {
                Name = "N_HYD_PRESSURE_BRAKE_ACCU",
                DisplayName = "BRAKE HYD ACCU PRESSURE NEEDLE",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
            },
            ["I_ASP_CAB_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP_CAB_CALL",
                DisplayName = "ACP1 CAB Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP2_CAB_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP2_CAB_CALL",
                DisplayName = "ACP2 CAB Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["I_ASP3_CAB_CALL"] = new SimConnect.SimVarDefinition
            {
                Name = "I_ASP3_CAB_CALL",
                DisplayName = "ACP3 CAB Call",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OffOn
            },
            ["N_FC_RUDDER_TRIM_DECIMAL"] = new SimConnect.SimVarDefinition
            {
                Name = "N_FC_RUDDER_TRIM_DECIMAL",
                DisplayName = "RUDDER TRIM",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                Units = "number",
            },
            */
        };

        // Merge aircraft-specific variables into base variables
        foreach (var kvp in aircraftVariables)
        {
            variables[kvp.Key] = kvp.Value;
        }

        // The shared "Trim up 1.7" call-out reads the Fenix's own THS, never the stock ELEVATOR TRIM
        // POSITION, which the Fenix does not drive (0.29° against a real UP 1.7, 2026-11-04). Same
        // key, so the Shift+T toggle and the Ctrl+M row are unchanged; ElevatorTrimDegrees converts.
        // The panel's typed entry reads the same L:var on request only, so the two never share a
        // continuous batch slot ([VAR-7]).
        variables["MON_ElevatorTrim"] = new SimConnect.SimVarDefinition
        {
            Name = FenixA320ElevatorTrim.LVar,
            DisplayName = "Elevator Trim",
            Type = SimConnect.SimVarType.LVar,
            Units = "number",
            UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
            IsAnnounced = true,
        };

        // The readout twins ([A320-41]), copied from their originals so the two can never disagree
        // on the L:var or its units. An original that is missing fails here, at load.
        foreach (string readoutKey in FcuReadoutVariables.Concat(TakeoffConfigReadoutVariables))
        {
            var original = variables[readoutKey[..^ReadoutSuffix.Length]];
            variables[readoutKey] = new SimConnect.SimVarDefinition
            {
                Name = original.Name,
                DisplayName = original.DisplayName + " (readout)",
                Type = SimConnect.SimVarType.LVar,
                Units = original.Units,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = original.ValueDescriptions,
                ExcludeFromMonitorManager = true,
            };
        }

        AddConfigVariables(variables);
        AddVariantVariables(variables);
        return variables;
    }

    public override Dictionary<string, List<string>> GetPanelStructure()
    {
        var structure = new Dictionary<string, List<string>>
        {
            ["Overhead"] = new List<string>
            {
                "Electrical",
                "ADIRS",
                "Air Conditioning and Pressurization",
                "Fire",
                "Hydraulic",
                "Fuel",
                "Anti-Ice",
                "Signs",
                "Exterior Lights",
                "Interior Lights",
                "Voice Recorder",
                "Oxygen",
                "Evacuation",
                "Calls",
                "Wipers",
                "Cargo Smoke",
                "GPWS",
                "Flight Control Computers",
                "Engine",
                "Maintenance"
            },

            ["Pedestal"] = new List<string>
            {
                "Engines",
                "Weather Radar",
                "ECAM",
                "Flight Controls",
                "ATC TCAS",
                "Radio Management Panel (RMP)",
                "Audio Control Panel (ACP)"
            },

            ["Main Instrument Panel"] = new List<string>
            {
                "Auto Brakes",
                "Landing Gear",
                "Switching",
                "Console Floor Lights",
                "ISIS",
                "GPWS/Terrain",
                "Warnings/Messages",
                "Autoland",
                "Main Instrument Lights",
                "Audio"
            },

            ["Glareshield"] = new List<string>
            {
                "EFIS Left",
                "EFIS Right",
                "FCU"
            },

            ["Cockpit"] = new List<string>
            {
                "Cockpit Door",
                "Captain Seat",
                "First Officer Seat",
                "Windows and Shades",
                "Standby Instruments",
                "Cockpit Other"
            }
        };
        AddVariantPanelStructure(structure);
        return structure;
    }

    protected override Dictionary<string, List<string>> BuildPanelControls()
    {
        var panels = new Dictionary<string, List<string>>
        {
            ["Electrical"] = new List<string>
            {
                // Battery Switches (Combo boxes - 2 controls)
                "S_OH_ELEC_BAT1",
                "S_OH_ELEC_BAT2",

                // Generator Buttons (4 controls)
                "S_OH_ELEC_GEN1",
                "S_OH_ELEC_GEN2",
                "S_OH_ELEC_APU_GEN",
                "S_OH_ELEC_EXT_PWR",

                // APU Controls (2 controls)
                "S_OH_ELEC_APU_MASTER",
                "S_OH_ELEC_APU_START",

                // Bus Controls (2 controls)
                "S_OH_ELEC_BUS_TIE",
                "S_OH_ELEC_AC_ESS_FEED",

                // IDG Buttons (2 controls)
                "S_OH_ELEC_IDG1",
                "S_OH_ELEC_IDG2",

                // Galley Buttons (2 controls)
                "S_OH_ELEC_GALY",
                "S_OH_ELEC_COMMERCIAL",

                // Emergency Electrical (5 controls)
                "S_OH_ELEC_GEN1_LINE",
                "S_OH_ELEC_EMER_GEN_TEST",
                "S_OH_ELEC_EMER_GEN_MAN_ON",
                "S_OH_ELEC_EMER_GEN_MAN_ON_Cover",
                "S_OH_ELEC_EMER_GEN_TEST_Cover"
            },

            ["ADIRS"] = new List<string>
            {
                // IR Mode Knobs (3 controls)
                "S_OH_NAV_IR1_MODE",
                "S_OH_NAV_IR2_MODE",
                "S_OH_NAV_IR3_MODE",

                // ADR Buttons (3 controls)
                "S_OH_NAV_ADR1",
                "S_OH_NAV_ADR2",
                "S_OH_NAV_ADR3",

                // IR Push Buttons (3 controls)
                "S_OH_NAV_IR1_SWITCH",
                "S_OH_NAV_IR2_SWITCH",
                "S_OH_NAV_IR3_SWITCH",

                // Display Selectors (2 controls)
                "S_OH_NAV_DATA_DISP",
                "S_OH_NAV_SYS_DISP",

                // Keypad Buttons (12 controls)
                "S_OH_ADIRS_KEY_0",
                "S_OH_ADIRS_KEY_1",
                "S_OH_ADIRS_KEY_2",
                "S_OH_ADIRS_KEY_3",
                "S_OH_ADIRS_KEY_4",
                "S_OH_ADIRS_KEY_5",
                "S_OH_ADIRS_KEY_6",
                "S_OH_ADIRS_KEY_7",
                "S_OH_ADIRS_KEY_8",
                "S_OH_ADIRS_KEY_9",
                "S_OH_ADIRS_KEY_CLR",
                "S_OH_ADIRS_KEY_ENT"
            },

            ["Air Conditioning and Pressurization"] = new List<string>
            {
                // Bleed Buttons (3 controls)
                "S_OH_PNEUMATIC_APU_BLEED",
                "S_OH_PNEUMATIC_ENG1_BLEED",
                "S_OH_PNEUMATIC_ENG2_BLEED",

                // Pack Buttons (2 controls)
                "S_OH_PNEUMATIC_PACK_1",
                "S_OH_PNEUMATIC_PACK_2",

                // Air Buttons (2 controls)
                "S_OH_PNEUMATIC_HOT_AIR",
                "S_OH_PNEUMATIC_RAM_AIR",

                // Pressurization (4 controls)
                "S_OH_PNEUMATIC_DITCHING",
                "S_OH_PNEUMATIC_PRESS_MODE",
                "A_OH_PNEUMATIC_LDG_ELEV",
                "S_OH_PNEUMATIC_PRESS_MAN",

                // Ventilation Buttons (3 controls)
                "S_OH_PNEUMATIC_BLOWER",
                "S_OH_PNEUMATIC_EXTRACT",
                "S_OH_PNEUMATIC_CAB_FANS",

                // Selectors (2 controls)
                "S_OH_PNEUMATIC_XBLEED_SELECTOR",
                "S_OH_PNEUMATIC_PACK_FLOW",

                // Temperature Controls (3 controls)
                "A_OH_PNEUMATIC_COCKPIT_TEMP",
                "A_OH_PNEUMATIC_FWD_TEMP",
                "A_OH_PNEUMATIC_AFT_TEMP",

                // Cargo Controls (2 controls)
                "S_OH_PNEUMATIC_HOT_AIR_AFT_CARGO",
                "S_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE"
            },

            ["Fire"] = new List<string>
            {
                // Main Fire Push Buttons (3 controls)
                "S_OH_FIRE_ENG1_BUTTON",
                "S_OH_FIRE_ENG2_BUTTON",
                "S_OH_FIRE_APU_BUTTON",

                // Test Buttons (3 controls)
                "S_OH_FIRE_ENG1_TEST",
                "S_OH_FIRE_ENG2_TEST",
                "S_OH_FIRE_APU_TEST",

                // Agent Discharge Buttons (5 controls)
                "S_OH_FIRE_ENG1_AGENT1",
                "S_OH_FIRE_ENG1_AGENT2",
                "S_OH_FIRE_ENG2_AGENT1",
                "S_OH_FIRE_ENG2_AGENT2",
                "S_OH_FIRE_APU_AGENT"
            },

            ["Hydraulic"] = new List<string>
            {
                // Engine Pumps (2 controls)
                "S_OH_HYD_ENG_1_PUMP",
                "S_OH_HYD_ENG_2_PUMP",

                // Electric Pumps (2 controls)
                "S_OH_HYD_BLUE_ELEC_PUMP",
                "S_OH_HYD_YELLOW_ELEC_PUMP",

                // PTU and RAT (2 controls)
                "S_OH_HYD_PTU",
                "S_OH_HYD_RAT_MAN_ON",

                // Low Mechanical Valves (4 controls)
                "S_OH_HYD_LMV_YELLOW",
                "S_OH_HYD_LMV_GREEN",
                "S_OH_HYD_LMV_BLUE",
                "S_OH_HYD_BLUE_PUMP_OVERRIDE"
            },

            ["Fuel"] = new List<string>
            {
                // Left Wing Tank Pumps (2 controls)
                "S_OH_FUEL_LEFT_1",
                "S_OH_FUEL_LEFT_2",

                // Center Tank Pumps (2 controls)
                "S_OH_FUEL_CENTER_1",
                "S_OH_FUEL_CENTER_2",

                // Right Wing Tank Pumps (2 controls)
                "S_OH_FUEL_RIGHT_1",
                "S_OH_FUEL_RIGHT_2",

                // Crossfeed and Mode (2 controls)
                "S_OH_FUEL_XFEED",
                "S_OH_FUEL_MODE_SEL"
            },

            ["Anti-Ice"] = new List<string>
            {
                // Engine Anti-Ice (2 controls)
                "S_OH_PNEUMATIC_ENG1_ANTI_ICE",
                "S_OH_PNEUMATIC_ENG2_ANTI_ICE",

                // Wing Anti-Ice (1 control)
                "S_OH_PNEUMATIC_WING_ANTI_ICE",

                // Probe Heat (1 control)
                "S_OH_PROBE_HEAT"
            },

            ["Exterior Lights"] = new List<string>
            {
                // Exterior Lights (9 controls)
                "S_OH_EXT_LT_NAV_LOGO",
                "S_OH_EXT_LT_STROBE",
                "S_OH_EXT_LT_BEACON",
                "S_OH_EXT_LT_WING",
                "S_OH_EXT_LT_LANDING_L",
                "S_OH_EXT_LT_LANDING_R",
                "S_OH_EXT_LT_RWY_TURNOFF",
                "S_OH_EXT_LT_NOSE",
                "S_OH_EXT_LT_LANDING_BOTH"
            },

            ["Interior Lights"] = new List<string>
            {
                // Interior Lights (6 controls)
                "S_OH_INT_LT_DOME",
                "S_OH_IN_LT_ANN_LT",
                "S_OH_IN_LT_ICE",
                "A_OH_LIGHTING_READING_CAPT",
                "A_OH_LIGHTING_READING_FO",
                "A_OH_LIGHTING_OVD"
            },

            ["Flight Control Computers"] = new List<string>
            {
                // Flight Control Computers (7 controls)
                "S_OH_FLT_CTL_ELAC_1",
                "S_OH_FLT_CTL_ELAC_2",
                "S_OH_FLT_CTL_SEC_1",
                "S_OH_FLT_CTL_SEC_2",
                "S_OH_FLT_CTL_SEC_3",
                "S_OH_FLT_CTL_FAC_1",
                "S_OH_FLT_CTL_FAC_2"
            },

            ["Voice Recorder"] = new List<string>
            {
                // Voice Recorder Controls (3 controls)
                "S_OH_RCRD_GND_CTL",
                "S_OH_RCRD_ERASE",
                "S_OH_RCRD_TEST"
            },

            ["Cockpit Door"] = new List<string>
            {
                // The door, the overhead VIDEO pushbutton and the pedestal video button (3 controls)
                "S_COCKPIT_DOOR",
                "S_OH_COCKPIT_DOOR_VIDEO",
                "S_PED_COCKPIT_DOOR_VIDEO"
            },

            ["Signs"] = new List<string>
            {
                // Seat Belt Signs (1 control)
                "S_OH_SIGNS",

                // No Smoking Signs (1 control)
                "S_OH_SIGNS_SMOKING",

                // Emergency Exit Lights (1 control)
                "S_OH_INT_LT_EMER"
            },

            ["Oxygen"] = new List<string>
            {
                // Oxygen Controls (8 controls)
                "S_OH_OXYGEN_CREW_OXYGEN",
                "S_OH_OXYGEN_HIGH_ALT",
                "S_OH_OXYGEN_MASK_MAN_ON",
                "S_OH_OXYGEN_TMR_RESET",
                "S_OXYGEN_MASK_1_TEST_CAPT",
                "S_OXYGEN_MASK_1_TEST_FO",
                "S_OXYGEN_MASK_2_TEST_CAPT",
                "S_OXYGEN_MASK_2_TEST_FO"
            },

            ["Evacuation"] = new List<string>
            {
                // Evacuation Controls (3 controls)
                "S_OH_EVAC_CAPT_PURSER",
                "S_OH_EVAC_COMMAND",
                "S_OH_EVAC_HORN_SHUTOFF"
            },

            ["Calls"] = new List<string>
            {
                // Call Controls (6 controls)
                "S_OH_CALLS_MECH",
                "S_OH_CALLS_ALL",
                "S_OH_CALLS_FWD",
                "S_OH_CALLS_AFT",
                "S_OH_CALLS_EMER",
                "S_OH_CALLS_EMER_Cover"
            },

            ["Wipers"] = new List<string>
            {
                // Wiper Controls (4 controls)
                "S_MISC_WIPER_CAPT",
                "S_MISC_WIPER_FO",
                "S_MISC_WIPER_REPELLENT_CAPT",
                "S_MISC_WIPER_REPELLENT_FO"
            },

            ["Cargo Smoke"] = new List<string>
            {
                // Cargo Smoke Controls (3 controls)
                "S_OH_CARGO_SMOKE_TEST",
                "S_OH_CARGO_DISC_1_OLD_LAYOUT",
                "S_OH_CARGO_DISC_2_OLD_LAYOUT"
            },

            ["GPWS"] = new List<string>
            {
                // GPWS Controls (5 controls)
                "S_OH_GPWS_TERR",
                "S_OH_GPWS_SYS",
                "S_OH_GPWS_LDG_FLAP3",
                "S_OH_GPWS_GS_MODE",
                "S_OH_GPWS_FLAP_MODE"
            },

            ["Engine"] = new List<string>
            {
                // Engine Controls (4 controls)
                "S_OH_ENG_MANSTART_1",
                "S_OH_ENG_MANSTART_2",
                "S_OH_ENG_N1_MODE_1",
                "S_OH_ENG_N1_MODE_2"
            },

            ["Maintenance"] = new List<string>
            {
                // Maintenance Controls (8 controls)
                "S_OH_AFT_FADEC_GND_1",
                "S_OH_AFT_FADEC_GND_2",
                "S_OH_ELT",
                "S_OH_ELT_TEST",
                "S_OH_APU_AUTOEXTING_RESET",
                "S_OH_APU_AUTOEXTING_TEST",
                "S_OH_SVCE_INT_OVRD",
                "S_OH_LIGHTING_AVIONICS_COMPT"
            },

            // ========== PEDESTAL PANELS ==========
            ["Engines"] = new List<string>
            {
                // Engine Controls (3 controls)
                "S_ENG_MODE",
                "S_ENG_MASTER_1",
                "S_ENG_MASTER_2"
            },

            ["Weather Radar"] = new List<string>
            {
                // Weather Radar Controls (7 controls)
                "S_WR_PRED_WS",        // PWS Switch (Combo box)
                "S_WR_SYS",            // System Switch (Combo box)
                "S_WR_GCS",            // GCS Button
                "S_WR_MULTISCAN",      // Multiscan Button
                "A_WR_TILT",           // Tilt Knob
                "A_WR_GAIN",           // Gain Knob
                "S_WR_MODE"            // Image Selector
            },

            // ========== COCKPIT (seats, comfort, standby, gravity gear) ==========
            ["Captain Seat"] = new List<string> { "S_SEAT_HEIGHT_CAPT", "S_SEAT_DISTANCE_CAPT", "S_ARMREST_LEFT_CAPT", "S_ARMREST_RIGHT_CAPT" },
            ["First Officer Seat"] = new List<string> { "S_SEAT_HEIGHT_FO", "S_SEAT_DISTANCE_FO", "S_ARMREST_LEFT_FO", "S_ARMREST_RIGHT_FO" },
            ["Windows and Shades"] = new List<string> { "S_SUNSHADE_CAPT", "S_SUNSHADE_FO", "S_WINDOW_BLINDS_CAPT", "S_WINDOW_BLINDS_FO", "S_WINDOW_BLINDS_REAR_CAPT", "S_WINDOW_BLINDS_REAR_FO" },
            ["Standby Instruments"] = new List<string> { "S_STANDBY_COMPASS", "S_STANDBY_ATTITUDE_CAGE" },
            ["Cockpit Other"] = new List<string> { "S_JUMPSEAT", "S_JUMPSEAT_HEADREST", "S_OXYGEN_MASK_COVER_CAPT", "S_OXYGEN_MASK_COVER_FO", "S_HYD_GRAVITY_GEAR_EXTEND" },

            ["ECAM"] = new List<string>
            {
                // T/O Config Test Button (first in tab order)
                "S_ECAM_TO",

                // ECAM System Page Buttons (17 buttons)
                "S_ECAM_ENGINE",
                "S_ECAM_BLEED",
                "S_ECAM_CAB_PRESS",
                "S_ECAM_ELEC",
                "S_ECAM_HYD",
                "S_ECAM_FUEL",
                "S_ECAM_APU",
                "S_ECAM_COND",
                "S_ECAM_DOOR",
                "S_ECAM_WHEEL",
                "S_ECAM_FCTL",
                "S_ECAM_ALL",
                "S_ECAM_STATUS",
                "S_ECAM_CLR_LEFT",
                "S_ECAM_CLR_RIGHT",
                "S_ECAM_RCL",
                "S_ECAM_EMER_CANCEL",

                // Brightness Knobs (last in tab order - 2 step-based combo boxes)
                "A_DISPLAY_BRIGHTNESS_ECAM_U",
                "A_DISPLAY_BRIGHTNESS_ECAM_L"
            },

            ["Flight Controls"] = new List<string>
            {
                "S_MIP_PARKING_BRAKE",
                "A_FC_SPEEDBRAKE",
                "S_FC_RUDDER_TRIM_LEFT",
                "S_FC_RUDDER_TRIM_RIGHT",
                "S_FC_RUDDER_TRIM_RESET",
                FenixA320ElevatorTrim.SetKey,
                "S_FC_FLAPS_LEVER",
                "A_FC_THROTTLE_LEFT_INPUT",
                "A_FC_THROTTLE_RIGHT_INPUT",
                "A_FC_THROTTLE_BOTH_INPUT",
                "S_FC_THR_INST_DISCONNECT1",
                "S_FC_THR_INST_DISCONNECT2",
                "S_FC_CAPT_INST_DISCONNECT",
                "S_FC_FO_INST_DISCONNECT"
            },

            ["ATC TCAS"] = new List<string>
            {
                // Transponder Controls (8 controls)
                "S_XPDR_MODE",             // Mode Knob (STBY/TA/TA-RA)
                "S_XPDR_OPERATION",        // Operation Knob (STBY/AUTO/ON)
                "S_XPDR_ATC",              // ATC Switch (ATC 1/ATC 2)
                "S_XPDR_ALTREPORTING",     // Altitude Reporting (Off/On)
                "S_TCAS_RANGE",            // TCAS Traffic (THRT/ALL/ABV/BLW)
                "S_XPDR_IDENT",            // IDENT Button
                "S_PED_ATC_CLR",           // CLR Button
                "TRANSPONDER_CODE_SET"     // Set Transponder Code (replaces keypad 0-7)
            },

            ["Radio Management Panel (RMP)"] = new List<string>
            {
                // COM Radio Frequencies (direct tuning via SimConnect)
                "COM_STANDBY_FREQUENCY_SET:1", "S_PED_RMP1_XFER",
                "COM_STANDBY_FREQUENCY_SET:2", "S_PED_RMP2_XFER",
                "COM_STANDBY_FREQUENCY_SET:3", "S_PED_RMP3_XFER",

                // RMP1 Controls
                "S_PED_RMP1_POWER",
                "S_PED_RMP1_VHF1",
                "S_PED_RMP1_VHF2",
                "S_PED_RMP1_VHF3",
                "S_PED_RMP1_HF1",
                "S_PED_RMP1_HF2",
                "S_PED_RMP1_NAV",
                "S_PED_RMP1_VOR",
                "S_PED_RMP1_ILS",
                "S_PED_RMP1_MLS",
                "S_PED_RMP1_ADF",
                "S_PED_RMP1_BFO",
                "S_PED_RMP1_AM",

                // RMP2 Controls
                "S_PED_RMP2_POWER",
                "S_PED_RMP2_VHF1",
                "S_PED_RMP2_VHF2",
                "S_PED_RMP2_VHF3",
                "S_PED_RMP2_HF1",
                "S_PED_RMP2_HF2",
                "S_PED_RMP2_NAV",
                "S_PED_RMP2_VOR",
                "S_PED_RMP2_ILS",
                "S_PED_RMP2_MLS",
                "S_PED_RMP2_ADF",
                "S_PED_RMP2_BFO",
                "S_PED_RMP2_AM",

                // RMP3 Controls
                "S_PED_RMP3_POWER",
                "S_PED_RMP3_VHF1",
                "S_PED_RMP3_VHF2",
                "S_PED_RMP3_VHF3",
                "S_PED_RMP3_HF1",
                "S_PED_RMP3_HF2",
                "S_PED_RMP3_NAV",
                "S_PED_RMP3_VOR",
                "S_PED_RMP3_ILS",
                "S_PED_RMP3_MLS",
                "S_PED_RMP3_ADF",
                "S_PED_RMP3_BFO",
                "S_PED_RMP3_AM"
            },

            ["Audio Control Panel (ACP)"] = new List<string>
            {
                // Every group lists its channels in the Fenix model's own order
                // (Panel_ACP_*_Behavior.xml): VHF 1-3, HF 1-2, INT, CAB, VOR 1-2, MARKER,
                // ILS, (MLS, left out: see the ACP definitions), ADF 1-2, PA.

                // Volume Controls (14 knobs)
                "A_ASP_VHF_1_VOLUME",
                "A_ASP_VHF_2_VOLUME",
                "A_ASP_VHF_3_VOLUME",
                "A_ASP_HF_1_VOLUME",
                "A_ASP_HF_2_VOLUME",
                "A_ASP_INT_VOLUME",
                "A_ASP_CAB_VOLUME",
                "A_ASP_VOR_1_VOLUME",
                "A_ASP_VOR_2_VOLUME",
                "A_ASP_MARKER_VOLUME",
                "A_ASP_ILS_VOLUME",
                "A_ASP_ADF_1_VOLUME",
                "A_ASP_ADF_2_VOLUME",
                "A_ASP_PA_VOLUME",

                // INTRAD Switch
                "S_ASP_INTRAD",

                // Transmit Buttons (8 buttons)
                "S_ASP_VHF_1_SEND",
                "S_ASP_VHF_2_SEND",
                "S_ASP_VHF_3_SEND",
                "S_ASP_HF_1_SEND",
                "S_ASP_HF_2_SEND",
                "S_ASP_INT_SEND",
                "S_ASP_CAB_SEND",
                "S_ASP_PA_SEND",

                // Additional Buttons (2 buttons)
                "S_ASP_RESET",
                "S_ASP_VOICE",

                // Receive Toggle Controls (14 combo boxes)
                "S_ASP_VHF_1_REC_LATCH",
                "S_ASP_VHF_2_REC_LATCH",
                "S_ASP_VHF_3_REC_LATCH",
                "S_ASP_HF_1_REC_LATCH",
                "S_ASP_HF_2_REC_LATCH",
                "S_ASP_INT_REC_LATCH",
                "S_ASP_CAB_REC_LATCH",
                "S_ASP_VOR_1_REC_LATCH",
                "S_ASP_VOR_2_REC_LATCH",
                "S_ASP_MARKER_REC_LATCH",
                "S_ASP_ILS_REC_LATCH",
                "S_ASP_ADF_1_REC_LATCH",
                "S_ASP_ADF_2_REC_LATCH",
                "S_ASP_PA_REC_LATCH"
            },

            // ========== GLARESHIELD ==========
            ["EFIS Left"] = new List<string>
            {
                // ND Mode and Range
                "S_FCU_EFIS1_ND_MODE",
                "S_FCU_EFIS1_ND_ZOOM",

                // Barometric Reference
                "S_FCU_EFIS1_BARO_PULL",
                "S_FCU_EFIS1_BARO_PUSH",
                "S_FCU_EFIS1_BARO_MODE",
                "E_FCU_EFIS1_BARO_INC",
                "E_FCU_EFIS1_BARO_DEC",

                // NAV Source Selectors
                "S_FCU_EFIS1_NAV1",
                "S_FCU_EFIS1_NAV2",

                // Navigation Filter Buttons
                "S_FCU_EFIS1_ARPT",
                "S_FCU_EFIS1_CSTR",
                "S_FCU_EFIS1_WPT",
                "S_FCU_EFIS1_VORD",
                "S_FCU_EFIS1_NDB",

                // Flight Director & ILS
                "S_FCU_EFIS1_FD_PRESS",
                "S_FCU_EFIS1_LS_PRESS"
            },

            ["EFIS Right"] = new List<string>
            {
                // ND Mode and Range
                "S_FCU_EFIS2_ND_MODE",
                "S_FCU_EFIS2_ND_ZOOM",

                // Barometric Reference
                "S_FCU_EFIS2_BARO_PULL",
                "S_FCU_EFIS2_BARO_PUSH",
                "S_FCU_EFIS2_BARO_MODE",
                "E_FCU_EFIS2_BARO_INC",
                "E_FCU_EFIS2_BARO_DEC",

                // NAV Source Selectors
                "S_FCU_EFIS2_NAV1",
                "S_FCU_EFIS2_NAV2",

                // Navigation Filter Buttons
                "S_FCU_EFIS2_ARPT",
                "S_FCU_EFIS2_CSTR",
                "S_FCU_EFIS2_WPT",
                "S_FCU_EFIS2_VORD",
                "S_FCU_EFIS2_NDB",

                // Flight Director & ILS
                "S_FCU_EFIS2_FD_PRESS",
                "S_FCU_EFIS2_LS_PRESS"
            },

            ["FCU"] = new List<string>
            {
                // Autopilot Engagement
                "S_FCU_AP1",
                "S_FCU_AP2",
                "S_FCU_ATHR",

                // Navigation Modes
                "S_FCU_LOC",
                "S_FCU_APPR",
                "S_FCU_EXPED",

                // Display Modes
                "S_FCU_HDGVS_TRKFPA",
                "S_FCU_SPD_MACH",
                "S_FCU_METRIC_ALT",

                // Altitude Controls
                "E_FCU_ALTITUDE_DEC",
                "E_FCU_ALTITUDE_INC",
                "S_FCU_ALTITUDE_PUSH",
                "S_FCU_ALTITUDE_PULL",
                "S_FCU_ALTITUDE_SCALE",

                // Heading Controls
                "E_FCU_HEADING_DEC",
                "E_FCU_HEADING_INC",
                "S_FCU_HEADING_PUSH",
                "S_FCU_HEADING_PULL",

                // Speed Controls
                "E_FCU_SPEED_DEC",
                "E_FCU_SPEED_INC",
                "S_FCU_SPEED_PUSH",
                "S_FCU_SPEED_PULL",

                // Vertical Speed Controls
                "E_FCU_VS_DEC",
                "E_FCU_VS_INC",
                "S_FCU_VERTICAL_SPEED_PUSH",
                "S_FCU_VERTICAL_SPEED_PULL"
            },

            // ========== MAIN INSTRUMENT PANEL ==========
            ["Auto Brakes"] = new List<string>
            {
                "S_MIP_AUTOBRAKE_LO",
                "S_MIP_AUTOBRAKE_MED",
                "S_MIP_AUTOBRAKE_MAX",
                "S_MIP_BRAKE_FAN"
            },

            ["Landing Gear"] = new List<string>
            {
                "S_MIP_GEAR",
                "S_FC_MIP_ANTI_SKID"
            },

            ["Console Floor Lights"] = new List<string>
            {
                "S_MIP_LIGHT_CONSOLEFLOOR_CAPT",
                "S_MIP_LIGHT_CONSOLEFLOOR_FO"
            },

            ["ISIS"] = new List<string>
            {
                "S_MIP_ISFD_BUGS",
                "S_MIP_ISFD_LS",
                "S_MIP_ISFD_PLUS",
                "S_MIP_ISFD_MINUS",
                "S_MIP_ISFD_RST",
                "E_MIP_ISFD_BARO_INC",
                "E_MIP_ISFD_BARO_DEC"
            },

            ["GPWS/Terrain"] = new List<string>
            {
                "S_MIP_GPWS_VISUAL_ALERT_CAPT",
                "S_MIP_GPWS_VISUAL_ALERT_FO",
                "S_MIP_GPWS_TERRAIN_ON_ND_CAPT",
                "S_MIP_GPWS_TERRAIN_ON_ND_FO"
            },

            ["Warnings/Messages"] = new List<string>
            {
                "S_MIP_MASTER_WARNING_CAPT",
                "S_MIP_MASTER_WARNING_FO",
                "S_MIP_MASTER_CAUTION_CAPT",
                "S_MIP_MASTER_CAUTION_FO",
                "S_MIP_ATC_MSG_CAPT",
                "S_MIP_ATC_MSG_FO",
                "S_MIP_CHRONO_CAPT",
                "S_MIP_CHRONO_FO"
            },

            ["Autoland"] = new List<string>
            {
                "S_MIP_AUTOLAND_CAPT",
                "S_MIP_AUTOLAND_FO"
            },

            ["Main Instrument Lights"] = new List<string>
            {
                "A_MIP_LIGHTING_MAP_L",
                "A_MIP_LIGHTING_MAP_R",
                "A_MIP_LIGHTING_FLOOD_MAIN",
                "A_MIP_LIGHTING_FLOOD_PEDESTAL",
                "A_DISPLAY_BRIGHTNESS_CO",
                "A_DISPLAY_BRIGHTNESS_FO",
                "A_DISPLAY_BRIGHTNESS_CI",
                "A_DISPLAY_BRIGHTNESS_FI",
                "A_DISPLAY_BRIGHTNESS_CI_OUTER",
                "A_DISPLAY_BRIGHTNESS_FI_OUTER",
                "A_DISPLAY_BRIGHTNESS_ECAM_U",
                "A_DISPLAY_BRIGHTNESS_ECAM_L",
                "A_CHART_LIGHT_TEMP_CAPT",
                "A_CHART_LIGHT_TEMP_FO",
                "A_FCU_LIGHTING_TEXT",
                "A_PED_LIGHTING_PEDESTAL"
            },

            ["Audio"] = new List<string>
            {
                "A_MIP_LOUDSPEAKER_CAPT",
                "A_MIP_LOUDSPEAKER_FO"
            },

            ["Switching"] = new List<string>
            {
                // 3-Position Knobs (4 controls)
                "S_DISPLAY_ATT_HDG",
                "S_DISPLAY_AIR_DATA",
                "S_DISPLAY_EIS_DMC",
                "S_DISPLAY_ECAM_ND_XFR",

                // PFD/ND Transfer Buttons (2 controls)
                "S_DISPLAY_PFDND_XFER_CAPT",
                "S_DISPLAY_PFDND_XFER_FO"
            }
        };
        AddVariantPanelControls(panels);
        return panels;
    }

    public override Dictionary<string, List<string>> GetPanelDisplayVariables()
    {
        var displayVariables = new Dictionary<string, List<string>>
        {
            // Display-only variables can be added here as needed
        };
        AddVariantPanelDisplayVariables(displayVariables);
        return displayVariables;
    }

    public override Dictionary<string, string> GetButtonStateMapping()
    {
        return new Dictionary<string, string>
        {
            // Button-to-state mappings will be added here
        };
    }

    private FenixA320GravityGearWalker? _gravityGearWalker;
    private SimConnect.SimConnectManager? _gravityGearSim;

    /// <summary>Test seam: puts a walker with fake delegates into the definition.</summary>
    internal void SetGravityGearWalkerForTests(FenixA320GravityGearWalker walker) => _gravityGearWalker = walker;

    private async Task MoveGravityGearAsync(bool extend, SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer? announcer)
    {
        _gravityGearSim = simConnect;
        // An aircraft switch or a disconnect stops the crank before its next write, as for the typed FCU sets.
        _gravityGearWalker ??= new FenixA320GravityGearWalker(
            (k, v) => _gravityGearSim!.SetLVar(k, v),
            k => _gravityGearSim!.ReadFreshAsync(k, FenixA320GravityGear.ReadTimeoutMs),
            t => Task.Delay(t),
            () => !_switchedAway && _gravityGearSim is { IsConnected: true });
        try
        {
            string? result = await _gravityGearWalker.MoveAsync(extend);
            if (result == null)
            {
                // Stopped part-way. After a switch the aircraft is gone: nothing to say. After a dropped connection
                // the same Fenix may hold a part-turned crank, so the pilot hears that it stopped.
                if (!_switchedAway) announcer?.AnnounceImmediate(FenixA320GravityGear.StoppedText);
                return;
            }
            // Refusals and "no read-back" cut in; the completion read-back lands about 6 s after the pick.
            bool refused = result.Contains("already turning");
            if (refused || result.Contains("nothing moved"))
                announcer?.AnnounceImmediate(result);
            else
                announcer?.Announce(result);
            // The move that ran re-syncs the combo once to where the crank really is ([MD11-27]). A
            // refusal does not: the move still running does its own end-read.
            if (!refused && simConnect.IsConnected)
                simConnect.RequestVariable(FenixA320GravityGear.CrankKey, forceUpdate: true);
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Gravity gear move failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Handle UI variable setting for Fenix A320 electrical panel controls.
    /// - Batteries: Use SetLVar (direct SimConnect)
    /// - Buttons: Use ExecuteButtonTransition (0→1 transition via SetLVar)
    /// </summary>
    public override bool HandleUIVariableSet(string varKey, double value, SimConnect.SimVarDefinition varDef,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer)
    {
        try
        {
            bool handled = false;
            HandleVariantUIVariableSet(varKey, value, varDef, simConnect, announcer, ref handled);
            if (handled) return true;

            // Opening the cockpit door and deploying the jumpseat block each other, as in the cockpit
            // (FenixA320CockpitDoor): the other one is read first, then written or refused. Every pick is
            // counted first, closing and stowing too, so a write still waiting for its read yields to a newer one.
            if (FenixA320CockpitDoor.IsInterlocked(varKey))
            {
                int pick = _cockpitDoorPicks.Next(varKey);
                if (FenixA320CockpitDoor.BlockingKey(varKey, value) is string blockingKey)
                {
                    _ = WriteUnlessBlockedAsync(varKey, value, pick, blockingKey, simConnect, announcer);
                    return true;
                }
            }

            // ========== COCKPIT (seats, comfort, standby) ==========
            // All hold their written value; SetLVar routes through the MobiFlight calc path.
            // Seats are 3-position direction switches (Down/Stop/Up, Aft/Stop/Forward) that hold —
            // pick Up/Down to start moving, Stop to halt (the model auto-centers at the travel limit).
            // The cockpit door video button and the DCDU brightness switch spring back: see below.
            switch (varKey)
            {
                case "S_SEAT_HEIGHT_CAPT":
                case "S_SEAT_DISTANCE_CAPT":
                case "S_ARMREST_LEFT_CAPT":
                case "S_ARMREST_RIGHT_CAPT":
                case "S_SEAT_HEIGHT_FO":
                case "S_SEAT_DISTANCE_FO":
                case "S_ARMREST_LEFT_FO":
                case "S_ARMREST_RIGHT_FO":
                case "S_SUNSHADE_CAPT":
                case "S_SUNSHADE_FO":
                case "S_WINDOW_BLINDS_CAPT":
                case "S_WINDOW_BLINDS_FO":
                case "S_WINDOW_BLINDS_REAR_CAPT":
                case "S_WINDOW_BLINDS_REAR_FO":
                case "S_STANDBY_COMPASS":
                case "S_STANDBY_ATTITUDE_CAGE":
                case "S_JUMPSEAT":
                case "S_JUMPSEAT_HEADREST":
                case "S_OXYGEN_MASK_COVER_CAPT":
                case "S_OXYGEN_MASK_COVER_FO":
                    simConnect.SetLVar(varKey, value);
                    return true;
            }

            // Cockpit door video (pedestal): a momentary pushbutton (press and release) with no light
            // to read back (Cockpit_Behavior.xml gives it no annunciator; a press left the overhead
            // VIDEO pb's light unchanged, 2026-10-22), so the press confirms itself (CORE-7).
            if (varKey == "S_PED_COCKPIT_DOOR_VIDEO" && value == 1)
            {
                ExecuteButtonTransition("S_PED_COCKPIT_DOOR_VIDEO", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            // DCDU brightness: spring-loaded both ways, one step per press, then back to Mid.
            if (varKey == "S_DCDU1_DIM_BRT")
            {
                PulseSpringSwitch("S_DCDU1_DIM_BRT", value, simConnect);
                return true;
            }

            // Gravity gear: one pick raises the handle and cranks 3 turns (or cranks back and stows).
            if (varKey == FenixA320GravityGear.CrankKey)
            {
                _ = MoveGravityGearAsync(value >= FenixA320GravityGear.FullTurns / 2, simConnect, announcer);
                return true;
            }

            // ========== COM RADIO FREQUENCIES (standard SimConnect) ==========
            // COM standby frequency set — validate, convert to Hz, send via SimConnect.
            // Return true to prevent MainForm's generic announcement.
            if (varKey.StartsWith("COM_STANDBY_FREQUENCY_SET"))
            {
                if (value >= 118.0 && value <= 136.975)
                {
                    uint frequencyHz = (uint)Math.Round(value * 1000000);
                    string setEvent = varKey.Contains(":3") ? "COM3_STBY_RADIO_SET_HZ" :
                                      varKey.Contains(":2") ? "COM2_STBY_RADIO_SET_HZ" : "COM_STBY_RADIO_SET_HZ";
                    simConnect.SendEvent(setEvent, frequencyHz);
                }
                else
                {
                    announcer.AnnounceImmediate("Invalid frequency. Range: 118.000 to 136.975");
                }
                return true;
            }

            // ========== BATTERY SWITCHES (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_OH_ELEC_BAT1")
            {
                simConnect.SetLVar("S_OH_ELEC_BAT1", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_BAT2")
            {
                simConnect.SetLVar("S_OH_ELEC_BAT2", value);
                return true;
            }

            // ========== ELECTRICAL PANEL CONTROLS ==========
            // These work like batteries - combo boxes with Off (0) / On (1) states
            // External Power and Bus Tie are buttons (use ExecuteButtonTransition)

            if (varKey == "S_OH_ELEC_GEN1")
            {
                simConnect.SetLVar("S_OH_ELEC_GEN1", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_GEN2")
            {
                simConnect.SetLVar("S_OH_ELEC_GEN2", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_EXT_PWR" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ELEC_EXT_PWR", "External Power", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ELEC_APU_GEN")
            {
                simConnect.SetLVar("S_OH_ELEC_APU_GENERATOR", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_BUS_TIE" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ELEC_BUSTIE", "Bus Tie", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ELEC_AC_ESS_FEED")
            {
                simConnect.SetLVar("S_OH_ELEC_AC_ESS_FEED", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_IDG1")
            {
                simConnect.SetLVar("S_OH_ELEC_IDG1", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_IDG2")
            {
                simConnect.SetLVar("S_OH_ELEC_IDG2", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_GALY")
            {
                simConnect.SetLVar("S_OH_ELEC_GALY", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_COMMERCIAL")
            {
                simConnect.SetLVar("S_OH_ELEC_COMMERCIAL", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_APU_MASTER")
            {
                simConnect.SetLVar("S_OH_ELEC_APU_MASTER", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_APU_START" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ELEC_APU_START", "APU Start", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ELEC_GEN1_LINE")
            {
                simConnect.SetLVar("S_OH_ELEC_GEN1_LINE", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_EMER_GEN_TEST")
            {
                simConnect.SetLVar("S_OH_ELEC_EMER_GEN_TEST", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_EMER_GEN_MAN_ON")
            {
                simConnect.SetLVar("S_OH_ELEC_EMER_GEN_MAN_ON", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_EMER_GEN_MAN_ON_Cover")
            {
                simConnect.SetLVar("S_OH_ELEC_EMER_GEN_MAN_ON_Cover", value);
                return true;
            }

            if (varKey == "S_OH_ELEC_EMER_GEN_TEST_Cover")
            {
                simConnect.SetLVar("S_OH_ELEC_EMER_GEN_TEST_Cover", value);
                return true;
            }

            // ========== ADIRS PANEL CONTROLS ==========

            // IR Mode Knobs
            if (varKey == "S_OH_NAV_IR1_MODE")
            {
                simConnect.SetLVar("S_OH_NAV_IR1_MODE", value);
                return true;
            }

            if (varKey == "S_OH_NAV_IR2_MODE")
            {
                simConnect.SetLVar("S_OH_NAV_IR2_MODE", value);
                return true;
            }

            if (varKey == "S_OH_NAV_IR3_MODE")
            {
                simConnect.SetLVar("S_OH_NAV_IR3_MODE", value);
                return true;
            }

            // ADR Buttons
            if (varKey == "S_OH_NAV_ADR1" && value == 1)
            {
                ExecuteButtonTransition("S_OH_NAV_ADR1", "ADR 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_NAV_ADR2" && value == 1)
            {
                ExecuteButtonTransition("S_OH_NAV_ADR2", "ADR 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_NAV_ADR3" && value == 1)
            {
                ExecuteButtonTransition("S_OH_NAV_ADR3", "ADR 3", simConnect, announcer);
                return true;
            }

            // IR Push Buttons
            if (varKey == "S_OH_NAV_IR1_SWITCH" && value == 1)
            {
                ExecuteButtonTransition("S_OH_NAV_IR1_SWITCH", "IR 1 Push", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_NAV_IR2_SWITCH" && value == 1)
            {
                ExecuteButtonTransition("S_OH_NAV_IR2_SWITCH", "IR 2 Push", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_NAV_IR3_SWITCH" && value == 1)
            {
                ExecuteButtonTransition("S_OH_NAV_IR3_SWITCH", "IR 3 Push", simConnect, announcer);
                return true;
            }

            // Display Selectors
            if (varKey == "S_OH_NAV_DATA_DISP")
            {
                simConnect.SetLVar("S_OH_NAV_DATA_DISP", value);
                return true;
            }

            if (varKey == "S_OH_NAV_SYS_DISP")
            {
                simConnect.SetLVar("S_OH_NAV_SYS_DISP", value);
                return true;
            }

            // Keypad Buttons
            if (varKey == "S_OH_ADIRS_KEY_0" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_0", "Key 0", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_1" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_1", "Key 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_2" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_2", "Key 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_3" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_3", "Key 3", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_4" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_4", "Key 4", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_5" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_5", "Key 5", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_6" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_6", "Key 6", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_7" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_7", "Key 7", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_8" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_8", "Key 8", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_9" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_9", "Key 9", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_CLR" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_CLR", "Key Clear", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OH_ADIRS_KEY_ENT" && value == 1)
            {
                ExecuteButtonTransition("S_OH_ADIRS_KEY_ENT", "Key Enter", simConnect, announcer);
                return true;
            }

            // ========== AIR CONDITIONING AND PRESSURIZATION PANEL CONTROLS ==========

            // Bleed Buttons
            if (varKey == "S_OH_PNEUMATIC_APU_BLEED")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_APU_BLEED", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_ENG1_BLEED")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_ENG1_BLEED", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_ENG2_BLEED")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_ENG2_BLEED", value);
                return true;
            }

            // Pack Buttons
            if (varKey == "S_OH_PNEUMATIC_PACK_1")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_PACK_1", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_PACK_2")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_PACK_2", value);
                return true;
            }

            // Air Buttons
            if (varKey == "S_OH_PNEUMATIC_HOT_AIR")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_HOT_AIR", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_RAM_AIR")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_RAM_AIR", value);
                return true;
            }

            // Pressurization
            if (varKey == "S_OH_PNEUMATIC_DITCHING")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_DITCHING", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_PRESS_MODE")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_PRESS_MODE", value);
                return true;
            }

            if (varKey == "A_OH_PNEUMATIC_LDG_ELEV")
            {
                simConnect.SetLVar("A_OH_PNEUMATIC_LDG_ELEV", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_PRESS_MAN")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_PRESS_MAN", value);
                return true;
            }

            // Ventilation Buttons
            if (varKey == "S_OH_PNEUMATIC_BLOWER")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_BLOWER", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_EXTRACT")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_EXTRACT", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_CAB_FANS")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_CAB_FANS", value);
                return true;
            }

            // Selectors
            if (varKey == "S_OH_PNEUMATIC_XBLEED_SELECTOR")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_XBLEED_SELECTOR", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_PACK_FLOW")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_PACK_FLOW", value);
                return true;
            }

            // Temperature Controls
            if (varKey == "A_OH_PNEUMATIC_COCKPIT_TEMP")
            {
                simConnect.SetLVar("A_OH_PNEUMATIC_COCKPIT_TEMP", value);
                return true;
            }

            if (varKey == "A_OH_PNEUMATIC_FWD_TEMP")
            {
                simConnect.SetLVar("A_OH_PNEUMATIC_FWD_TEMP", value);
                return true;
            }

            if (varKey == "A_OH_PNEUMATIC_AFT_TEMP")
            {
                simConnect.SetLVar("A_OH_PNEUMATIC_AFT_TEMP", value);
                return true;
            }

            // Cargo Controls
            if (varKey == "S_OH_PNEUMATIC_HOT_AIR_AFT_CARGO")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_HOT_AIR_AFT_CARGO", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_CARGO_AFT_ISOL_VALVE", value);
                return true;
            }

            // ========== FIRE PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // Main Fire Push Buttons
            if (varKey == "S_OH_FIRE_ENG1_BUTTON")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG1_BUTTON", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_ENG2_BUTTON")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG2_BUTTON", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_APU_BUTTON")
            {
                simConnect.SetLVar("S_OH_FIRE_APU_BUTTON", value);
                return true;
            }

            // Fire Test Buttons
            if (varKey == "S_OH_FIRE_ENG1_TEST")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG1_TEST", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_ENG2_TEST")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG2_TEST", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_APU_TEST")
            {
                simConnect.SetLVar("S_OH_FIRE_APU_TEST", value);
                return true;
            }

            // Agent Discharge Buttons
            if (varKey == "S_OH_FIRE_ENG1_AGENT1")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG1_AGENT1", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_ENG1_AGENT2")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG1_AGENT2", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_ENG2_AGENT1")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG2_AGENT1", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_ENG2_AGENT2")
            {
                simConnect.SetLVar("S_OH_FIRE_ENG2_AGENT2", value);
                return true;
            }

            if (varKey == "S_OH_FIRE_APU_AGENT")
            {
                simConnect.SetLVar("S_OH_FIRE_APU_AGENT", value);
                return true;
            }

            // ========== HYDRAULIC PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // Engine Pumps
            if (varKey == "S_OH_HYD_ENG_1_PUMP")
            {
                simConnect.SetLVar("S_OH_HYD_ENG_1_PUMP", value);
                return true;
            }

            if (varKey == "S_OH_HYD_ENG_2_PUMP")
            {
                simConnect.SetLVar("S_OH_HYD_ENG_2_PUMP", value);
                return true;
            }

            // Electric Pumps
            if (varKey == "S_OH_HYD_BLUE_ELEC_PUMP")
            {
                simConnect.SetLVar("S_OH_HYD_BLUE_ELEC_PUMP", value);
                return true;
            }

            if (varKey == "S_OH_HYD_YELLOW_ELEC_PUMP" && value == 1)
            {
                ExecuteButtonTransition("S_OH_HYD_YELLOW_ELEC_PUMP", "Yellow Electric Pump", simConnect, announcer);
                return true;
            }

            // PTU and RAT
            if (varKey == "S_OH_HYD_PTU")
            {
                simConnect.SetLVar("S_OH_HYD_PTU", value);
                return true;
            }

            if (varKey == "S_OH_HYD_RAT_MAN_ON")
            {
                simConnect.SetLVar("S_OH_HYD_RAT_MAN_ON", value);
                return true;
            }

            // Low Mechanical Valves
            if (varKey == "S_OH_HYD_LMV_YELLOW")
            {
                simConnect.SetLVar("S_OH_HYD_LMV_YELLOW", value);
                return true;
            }

            if (varKey == "S_OH_HYD_LMV_GREEN")
            {
                simConnect.SetLVar("S_OH_HYD_LMV_GREEN", value);
                return true;
            }

            if (varKey == "S_OH_HYD_LMV_BLUE")
            {
                simConnect.SetLVar("S_OH_HYD_LMV_BLUE", value);
                return true;
            }

            if (varKey == "S_OH_HYD_BLUE_PUMP_OVERRIDE")
            {
                simConnect.SetLVar("S_OH_HYD_BLUE_PUMP_OVERRIDE", value);
                return true;
            }

            // ========== FUEL PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // Left Wing Tank Pumps
            if (varKey == "S_OH_FUEL_LEFT_1")
            {
                simConnect.SetLVar("S_OH_FUEL_LEFT_1", value);
                return true;
            }

            if (varKey == "S_OH_FUEL_LEFT_2")
            {
                simConnect.SetLVar("S_OH_FUEL_LEFT_2", value);
                return true;
            }

            // Center Tank Pumps
            if (varKey == "S_OH_FUEL_CENTER_1")
            {
                simConnect.SetLVar("S_OH_FUEL_CENTER_1", value);
                return true;
            }

            if (varKey == "S_OH_FUEL_CENTER_2")
            {
                simConnect.SetLVar("S_OH_FUEL_CENTER_2", value);
                return true;
            }

            // Right Wing Tank Pumps
            if (varKey == "S_OH_FUEL_RIGHT_1")
            {
                simConnect.SetLVar("S_OH_FUEL_RIGHT_1", value);
                return true;
            }

            if (varKey == "S_OH_FUEL_RIGHT_2")
            {
                simConnect.SetLVar("S_OH_FUEL_RIGHT_2", value);
                return true;
            }

            // Crossfeed and Mode
            if (varKey == "S_OH_FUEL_XFEED")
            {
                simConnect.SetLVar("S_OH_FUEL_XFEED", value);
                return true;
            }

            if (varKey == "S_OH_FUEL_MODE_SEL")
            {
                simConnect.SetLVar("S_OH_FUEL_MODE_SEL", value);
                return true;
            }

            // ========== ANTI-ICE PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // Engine Anti-Ice
            if (varKey == "S_OH_PNEUMATIC_ENG1_ANTI_ICE")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_ENG1_ANTI_ICE", value);
                return true;
            }

            if (varKey == "S_OH_PNEUMATIC_ENG2_ANTI_ICE")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_ENG2_ANTI_ICE", value);
                return true;
            }

            // Wing Anti-Ice
            if (varKey == "S_OH_PNEUMATIC_WING_ANTI_ICE")
            {
                simConnect.SetLVar("S_OH_PNEUMATIC_WING_ANTI_ICE", value);
                return true;
            }

            // Probe Heat
            if (varKey == "S_OH_PROBE_HEAT")
            {
                simConnect.SetLVar("S_OH_PROBE_HEAT", value);
                return true;
            }

            // ========== MAIN INSTRUMENT PANEL CONTROLS ==========
            // Auto Brakes - 3 momentary push buttons (use ExecuteButtonTransition)
            if (varKey == "S_MIP_AUTOBRAKE_LO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_AUTOBRAKE_LO", "Autobrake Low", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_AUTOBRAKE_MED" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_AUTOBRAKE_MED", "Autobrake Medium", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_AUTOBRAKE_MAX" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_AUTOBRAKE_MAX", "Autobrake Max", simConnect, announcer);
                return true;
            }

            // Landing Gear - Lever control (combo box, use SetLVar)
            if (varKey == "S_MIP_GEAR")
            {
                simConnect.SetLVar("S_MIP_GEAR", value);
                return true;
            }

            // Brake Fan - Combo box control
            if (varKey == "S_MIP_BRAKE_FAN")
            {
                simConnect.SetLVar("S_MIP_BRAKE_FAN", value);
                return true;
            }

            // Anti-Skid - Combo box control
            if (varKey == "S_FC_MIP_ANTI_SKID")
            {
                simConnect.SetLVar("S_FC_MIP_ANTI_SKID", value);
                return true;
            }

            // Console Floor Lights - Combo box controls
            if (varKey == "S_MIP_LIGHT_CONSOLEFLOOR_CAPT")
            {
                simConnect.SetLVar("S_MIP_LIGHT_CONSOLEFLOOR_CAPT", value);
                return true;
            }

            if (varKey == "S_MIP_LIGHT_CONSOLEFLOOR_FO")
            {
                simConnect.SetLVar("S_MIP_LIGHT_CONSOLEFLOOR_FO", value);
                return true;
            }

            // ISIS (Standby Instrument) - 6 momentary push buttons
            if (varKey == "S_MIP_ISFD_BUGS" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_ISFD_BUGS", "ISIS Bugs", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_ISFD_LS" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_ISFD_LS", "ISIS Localizer", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_ISFD_PLUS" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_ISFD_PLUS", "ISIS Plus", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_ISFD_MINUS" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_ISFD_MINUS", "ISIS Minus", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_ISFD_RST" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_ISFD_RST", "ISIS Reset", simConnect, announcer,
                    pressHoldMs: IsisResetHoldMs, confirmPress: true);
                return true;
            }

            // ISIS Baro Knob Inc/Dec (Counter pattern)
            if (varKey == "E_MIP_ISFD_BARO_INC" && value == 1)
            {
                IncrementCounter("E_MIP_ISFD_BARO", simConnect);
                return true;
            }

            if (varKey == "E_MIP_ISFD_BARO_DEC" && value == 1)
            {
                DecrementCounter("E_MIP_ISFD_BARO", simConnect);
                return true;
            }

            // ========== GPWS/TERRAIN PANEL CONTROLS ==========
            if (varKey == "S_MIP_GPWS_VISUAL_ALERT_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_GPWS_VISUAL_ALERT_CAPT", "GPWS GS Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_GPWS_VISUAL_ALERT_FO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_GPWS_VISUAL_ALERT_FO", "GPWS GS First Officer", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_GPWS_TERRAIN_ON_ND_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_GPWS_TERRAIN_ON_ND_CAPT", "Terrain on ND Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_GPWS_TERRAIN_ON_ND_FO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_GPWS_TERRAIN_ON_ND_FO", "Terrain on ND First Officer", simConnect, announcer);
                return true;
            }

            // ========== WARNINGS/MESSAGES PANEL CONTROLS ==========
            if (varKey == "S_MIP_MASTER_WARNING_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_MASTER_WARNING_CAPT", "Master Warning Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_MASTER_WARNING_FO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_MASTER_WARNING_FO", "Master Warning First Officer", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_MASTER_CAUTION_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_MASTER_CAUTION_CAPT", "Master Caution Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_MASTER_CAUTION_FO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_MASTER_CAUTION_FO", "Master Caution First Officer", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_ATC_MSG_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_ATC_MSG_CAPT", "ATC Message Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_ATC_MSG_FO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_ATC_MSG_FO", "ATC Message First Officer", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_CHRONO_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_CHRONO_CAPT", "Chronometer Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_CHRONO_FO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_CHRONO_FO", "Chronometer First Officer", simConnect, announcer);
                return true;
            }

            // ========== AUTOLAND PANEL CONTROLS ==========
            if (varKey == "S_MIP_AUTOLAND_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_AUTOLAND_CAPT", "Autoland Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_MIP_AUTOLAND_FO" && value == 1)
            {
                ExecuteButtonTransition("S_MIP_AUTOLAND_FO", "Autoland First Officer", simConnect, announcer);
                return true;
            }

            // ========== MAIN INSTRUMENT LIGHTS PANEL CONTROLS ==========
            if (varKey == "A_MIP_LIGHTING_MAP_L")
            {
                simConnect.SetLVar("A_MIP_LIGHTING_MAP_L", value);
                return true;
            }

            if (varKey == "A_MIP_LIGHTING_MAP_R")
            {
                simConnect.SetLVar("A_MIP_LIGHTING_MAP_R", value);
                return true;
            }

            if (varKey == "A_MIP_LIGHTING_FLOOD_MAIN")
            {
                simConnect.SetLVar("A_MIP_LIGHTING_FLOOD_MAIN", value);
                return true;
            }

            if (varKey == "A_MIP_LIGHTING_FLOOD_PEDESTAL")
            {
                simConnect.SetLVar("A_MIP_LIGHTING_FLOOD_PEDESTAL", value);
                return true;
            }

            if (varKey == "A_DISPLAY_BRIGHTNESS_CO")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_CO", value);
                return true;
            }

            if (varKey == "A_DISPLAY_BRIGHTNESS_FO")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_FO", value);
                return true;
            }

            if (varKey == "A_DISPLAY_BRIGHTNESS_CI")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_CI", value);
                return true;
            }

            if (varKey == "A_DISPLAY_BRIGHTNESS_FI")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_FI", value);
                return true;
            }

            if (varKey == "A_DISPLAY_BRIGHTNESS_CI_OUTER")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_CI_OUTER", value);
                return true;
            }

            if (varKey == "A_DISPLAY_BRIGHTNESS_FI_OUTER")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_FI_OUTER", value);
                return true;
            }

            if (varKey == "A_CHART_LIGHT_TEMP_CAPT")
            {
                simConnect.SetLVar("A_CHART_LIGHT_TEMP_CAPT", value);
                return true;
            }

            if (varKey == "A_CHART_LIGHT_TEMP_FO")
            {
                simConnect.SetLVar("A_CHART_LIGHT_TEMP_FO", value);
                return true;
            }

            if (varKey == "A_FCU_LIGHTING_TEXT")
            {
                simConnect.SetLVar("A_FCU_LIGHTING_TEXT", value);
                return true;
            }

            if (varKey == "A_PED_LIGHTING_PEDESTAL")
            {
                simConnect.SetLVar("A_PED_LIGHTING_PEDESTAL", value);
                return true;
            }

            // ========== AUDIO PANEL CONTROLS ==========
            if (varKey == "A_MIP_LOUDSPEAKER_CAPT")
            {
                simConnect.SetLVar("A_MIP_LOUDSPEAKER_CAPT", value);
                return true;
            }

            if (varKey == "A_MIP_LOUDSPEAKER_FO")
            {
                simConnect.SetLVar("A_MIP_LOUDSPEAKER_FO", value);
                return true;
            }

            // ========== SWITCHING PANEL CONTROLS ==========

            // ATT HDG Selector (3-position knob - use SetLVar)
            if (varKey == "S_DISPLAY_ATT_HDG")
            {
                simConnect.SetLVar("S_DISPLAY_ATT_HDG", value);
                return true;
            }

            // AIR DATA Selector (3-position knob - use SetLVar)
            if (varKey == "S_DISPLAY_AIR_DATA")
            {
                simConnect.SetLVar("S_DISPLAY_AIR_DATA", value);
                return true;
            }

            // EIS DMC Selector (3-position knob - use SetLVar)
            if (varKey == "S_DISPLAY_EIS_DMC")
            {
                simConnect.SetLVar("S_DISPLAY_EIS_DMC", value);
                return true;
            }

            // ECAM/ND XFR Selector (3-position knob - use SetLVar)
            if (varKey == "S_DISPLAY_ECAM_ND_XFR")
            {
                simConnect.SetLVar("S_DISPLAY_ECAM_ND_XFR", value);
                return true;
            }

            // PFD/ND Transfer Captain (momentary button)
            if (varKey == "S_DISPLAY_PFDND_XFER_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_DISPLAY_PFDND_XFER_CAPT", "PFD/ND XFR Capt", simConnect, announcer);
                return true;
            }

            // PFD/ND Transfer F/O (momentary button)
            if (varKey == "S_DISPLAY_PFDND_XFER_FO" && value == 1)
            {
                ExecuteButtonTransition("S_DISPLAY_PFDND_XFER_FO", "PFD/ND XFR F/O", simConnect, announcer);
                return true;
            }

            // ========== EXTERNAL LIGHTS PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // NAV & LOGO
            if (varKey == "S_OH_EXT_LT_NAV_LOGO")
            {
                simConnect.SetLVar("S_OH_EXT_LT_NAV_LOGO", value);
                return true;
            }

            // STROBE
            if (varKey == "S_OH_EXT_LT_STROBE")
            {
                simConnect.SetLVar("S_OH_EXT_LT_STROBE", value);
                return true;
            }

            // BEACON
            if (varKey == "S_OH_EXT_LT_BEACON")
            {
                simConnect.SetLVar("S_OH_EXT_LT_BEACON", value);
                return true;
            }

            // WING
            if (varKey == "S_OH_EXT_LT_WING")
            {
                simConnect.SetLVar("S_OH_EXT_LT_WING", value);
                return true;
            }

            // LANDING LEFT
            if (varKey == "S_OH_EXT_LT_LANDING_L")
            {
                simConnect.SetLVar("S_OH_EXT_LT_LANDING_L", value);
                return true;
            }

            // LANDING RIGHT
            if (varKey == "S_OH_EXT_LT_LANDING_R")
            {
                simConnect.SetLVar("S_OH_EXT_LT_LANDING_R", value);
                return true;
            }

            // LANDING BOTH
            if (varKey == "S_OH_EXT_LT_LANDING_BOTH")
            {
                simConnect.SetLVar("S_OH_EXT_LT_LANDING_BOTH", value);
                return true;
            }

            // RWY TURN OFF
            if (varKey == "S_OH_EXT_LT_RWY_TURNOFF")
            {
                simConnect.SetLVar("S_OH_EXT_LT_RWY_TURNOFF", value);
                return true;
            }

            // NOSE
            if (varKey == "S_OH_EXT_LT_NOSE")
            {
                simConnect.SetLVar("S_OH_EXT_LT_NOSE", value);
                return true;
            }

            // ========== INTERIOR LIGHTS PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // DOME
            if (varKey == "S_OH_INT_LT_DOME")
            {
                simConnect.SetLVar("S_OH_INT_LT_DOME", value);
                return true;
            }

            // ANNUNCIATOR
            if (varKey == "S_OH_IN_LT_ANN_LT")
            {
                simConnect.SetLVar("S_OH_IN_LT_ANN_LT", value);
                return true;
            }

            // ICE STANDBY
            if (varKey == "S_OH_IN_LT_ICE")
            {
                simConnect.SetLVar("S_OH_IN_LT_ICE", value);
                return true;
            }

            // CAPTAIN READING
            if (varKey == "A_OH_LIGHTING_READING_CAPT")
            {
                simConnect.SetLVar("A_OH_LIGHTING_READING_CAPT", value);
                return true;
            }

            // FO READING
            if (varKey == "A_OH_LIGHTING_READING_FO")
            {
                simConnect.SetLVar("A_OH_LIGHTING_READING_FO", value);
                return true;
            }

            // OVERHEAD INTEGRAL
            if (varKey == "A_OH_LIGHTING_OVD")
            {
                simConnect.SetLVar("A_OH_LIGHTING_OVD", value);
                return true;
            }

            // ========== FLIGHT CONTROLS PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // ELAC 1
            if (varKey == "S_OH_FLT_CTL_ELAC_1")
            {
                simConnect.SetLVar("S_OH_FLT_CTL_ELAC_1", value);
                return true;
            }

            // ELAC 2
            if (varKey == "S_OH_FLT_CTL_ELAC_2")
            {
                simConnect.SetLVar("S_OH_FLT_CTL_ELAC_2", value);
                return true;
            }

            // SEC 1
            if (varKey == "S_OH_FLT_CTL_SEC_1")
            {
                simConnect.SetLVar("S_OH_FLT_CTL_SEC_1", value);
                return true;
            }

            // SEC 2
            if (varKey == "S_OH_FLT_CTL_SEC_2")
            {
                simConnect.SetLVar("S_OH_FLT_CTL_SEC_2", value);
                return true;
            }

            // SEC 3
            if (varKey == "S_OH_FLT_CTL_SEC_3")
            {
                simConnect.SetLVar("S_OH_FLT_CTL_SEC_3", value);
                return true;
            }

            // FAC 1
            if (varKey == "S_OH_FLT_CTL_FAC_1")
            {
                simConnect.SetLVar("S_OH_FLT_CTL_FAC_1", value);
                return true;
            }

            // FAC 2
            if (varKey == "S_OH_FLT_CTL_FAC_2")
            {
                simConnect.SetLVar("S_OH_FLT_CTL_FAC_2", value);
                return true;
            }

            // ========== VOICE RECORDER PANEL CONTROLS ==========
            // GND CTL (Button - uses ExecuteButtonTransition)
            if (varKey == "S_OH_RCRD_GND_CTL" && value == 1)
            {
                ExecuteButtonTransition("S_OH_RCRD_GND_CTL", "GND CTL", simConnect, announcer);
                return true;
            }

            // CVR ERASE
            if (varKey == "S_OH_RCRD_ERASE")
            {
                simConnect.SetLVar("S_OH_RCRD_ERASE", value);
                return true;
            }

            // CVR TEST
            if (varKey == "S_OH_RCRD_TEST")
            {
                simConnect.SetLVar("S_OH_RCRD_TEST", value);
                return true;
            }

            // ========== COCKPIT DOOR PANEL CONTROLS ==========
            // The door: the same write as the First Officer's (FenixActionExecutor.SetCockpitDoor)
            if (varKey == "S_COCKPIT_DOOR")
            {
                simConnect.SetLVar("S_COCKPIT_DOOR", value);
                return true;
            }

            // VIDEO
            if (varKey == "S_OH_COCKPIT_DOOR_VIDEO")
            {
                simConnect.SetLVar("S_OH_COCKPIT_DOOR_VIDEO", value);
                return true;
            }

            // ========== SIGNS PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            // Seat Belt Signs
            if (varKey == "S_OH_SIGNS")
            {
                simConnect.SetLVar("S_OH_SIGNS", value);
                return true;
            }

            // No Smoking Signs
            if (varKey == "S_OH_SIGNS_SMOKING")
            {
                simConnect.SetLVar("S_OH_SIGNS_SMOKING", value);
                return true;
            }

            // Emergency Exit Lights
            if (varKey == "S_OH_INT_LT_EMER")
            {
                simConnect.SetLVar("S_OH_INT_LT_EMER", value);
                return true;
            }

            // ========== OXYGEN PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_OH_OXYGEN_CREW_OXYGEN")
            {
                simConnect.SetLVar("S_OH_OXYGEN_CREW_OXYGEN", value);
                return true;
            }

            if (varKey == "S_OH_OXYGEN_HIGH_ALT")
            {
                simConnect.SetLVar("S_OH_OXYGEN_HIGH_ALT", value);
                return true;
            }

            if (varKey == "S_OH_OXYGEN_MASK_MAN_ON")
            {
                simConnect.SetLVar("S_OH_OXYGEN_MASK_MAN_ON", value);
                return true;
            }

            if (varKey == "S_OH_OXYGEN_TMR_RESET" && value == 1)
            {
                ExecuteButtonTransition("S_OH_OXYGEN_TMR_RESET", "Oxygen Timer Reset", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OXYGEN_MASK_1_TEST_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_OXYGEN_MASK_1_TEST_CAPT", "Oxygen Mask 1 Test Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OXYGEN_MASK_1_TEST_FO" && value == 1)
            {
                ExecuteButtonTransition("S_OXYGEN_MASK_1_TEST_FO", "Oxygen Mask 1 Test First Officer", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OXYGEN_MASK_2_TEST_CAPT" && value == 1)
            {
                ExecuteButtonTransition("S_OXYGEN_MASK_2_TEST_CAPT", "Oxygen Mask 2 Test Captain", simConnect, announcer);
                return true;
            }

            if (varKey == "S_OXYGEN_MASK_2_TEST_FO" && value == 1)
            {
                ExecuteButtonTransition("S_OXYGEN_MASK_2_TEST_FO", "Oxygen Mask 2 Test First Officer", simConnect, announcer);
                return true;
            }

            // ========== EVACUATION PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_OH_EVAC_CAPT_PURSER")
            {
                simConnect.SetLVar("S_OH_EVAC_CAPT_PURSER", value);
                return true;
            }

            if (varKey == "S_OH_EVAC_COMMAND")
            {
                simConnect.SetLVar("S_OH_EVAC_COMMAND", value);
                return true;
            }

            if (varKey == "S_OH_EVAC_HORN_SHUTOFF")
            {
                simConnect.SetLVar("S_OH_EVAC_HORN_SHUTOFF", value);
                return true;
            }

            // ========== CALLS PANEL CONTROLS ==========
            // MECH, ALL, FWD and AFT are momentary pushbuttons (use ExecuteButtonTransition); with no
            // light registered, each confirms its press (CORE-7). EMER and its cover are combo boxes (use SetLVar).
            if (varKey == "S_OH_CALLS_MECH" && value == 1)
            {
                ExecuteButtonTransition("S_OH_CALLS_MECH", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            if (varKey == "S_OH_CALLS_ALL" && value == 1)
            {
                ExecuteButtonTransition("S_OH_CALLS_ALL", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            if (varKey == "S_OH_CALLS_FWD" && value == 1)
            {
                ExecuteButtonTransition("S_OH_CALLS_FWD", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            if (varKey == "S_OH_CALLS_AFT" && value == 1)
            {
                ExecuteButtonTransition("S_OH_CALLS_AFT", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            if (varKey == "S_OH_CALLS_EMER")
            {
                simConnect.SetLVar("S_OH_CALLS_EMER", value);
                return true;
            }

            if (varKey == "S_OH_CALLS_EMER_Cover")
            {
                simConnect.SetLVar("S_OH_CALLS_EMER_Cover", value);
                return true;
            }

            // ========== WIPERS PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_MISC_WIPER_CAPT")
            {
                simConnect.SetLVar("S_MISC_WIPER_CAPT", value);
                return true;
            }

            if (varKey == "S_MISC_WIPER_FO")
            {
                simConnect.SetLVar("S_MISC_WIPER_FO", value);
                return true;
            }

            if (varKey == "S_MISC_WIPER_REPELLENT_CAPT")
            {
                simConnect.SetLVar("S_MISC_WIPER_REPELLENT_CAPT", value);
                return true;
            }

            if (varKey == "S_MISC_WIPER_REPELLENT_FO")
            {
                simConnect.SetLVar("S_MISC_WIPER_REPELLENT_FO", value);
                return true;
            }

            // ========== CARGO SMOKE PANEL CONTROLS (Combo Boxes) ==========
            if (varKey == "S_OH_CARGO_SMOKE_TEST")
            {
                simConnect.SetLVar("S_OH_CARGO_SMOKE_TEST", value);
                return true;
            }

            // The discharge switches are spring-loaded: the picked agent fires, then the switch rests.
            if (varKey == "S_OH_CARGO_DISC_1_OLD_LAYOUT")
            {
                PulseSpringSwitch("S_OH_CARGO_DISC_1_OLD_LAYOUT", value, simConnect);
                return true;
            }

            if (varKey == "S_OH_CARGO_DISC_2_OLD_LAYOUT")
            {
                PulseSpringSwitch("S_OH_CARGO_DISC_2_OLD_LAYOUT", value, simConnect);
                return true;
            }

            // ========== GPWS PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_OH_GPWS_TERR")
            {
                simConnect.SetLVar("S_OH_GPWS_TERR", value);
                return true;
            }

            if (varKey == "S_OH_GPWS_SYS")
            {
                simConnect.SetLVar("S_OH_GPWS_SYS", value);
                return true;
            }

            if (varKey == "S_OH_GPWS_LDG_FLAP3")
            {
                simConnect.SetLVar("S_OH_GPWS_LDG_FLAP3", value);
                return true;
            }

            if (varKey == "S_OH_GPWS_GS_MODE")
            {
                simConnect.SetLVar("S_OH_GPWS_GS_MODE", value);
                return true;
            }

            if (varKey == "S_OH_GPWS_FLAP_MODE")
            {
                simConnect.SetLVar("S_OH_GPWS_FLAP_MODE", value);
                return true;
            }

            // ========== ENGINE PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_OH_ENG_MANSTART_1")
            {
                simConnect.SetLVar("S_OH_ENG_MANSTART_1", value);
                return true;
            }

            if (varKey == "S_OH_ENG_MANSTART_2")
            {
                simConnect.SetLVar("S_OH_ENG_MANSTART_2", value);
                return true;
            }

            if (varKey == "S_OH_ENG_N1_MODE_1")
            {
                simConnect.SetLVar("S_OH_ENG_N1_MODE_1", value);
                return true;
            }

            if (varKey == "S_OH_ENG_N1_MODE_2")
            {
                simConnect.SetLVar("S_OH_ENG_N1_MODE_2", value);
                return true;
            }

            // ========== MAINTENANCE PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_OH_AFT_FADEC_GND_1")
            {
                simConnect.SetLVar("S_OH_AFT_FADEC_GND_1", value);
                return true;
            }

            if (varKey == "S_OH_AFT_FADEC_GND_2")
            {
                simConnect.SetLVar("S_OH_AFT_FADEC_GND_2", value);
                return true;
            }

            if (varKey == "S_OH_ELT")
            {
                simConnect.SetLVar("S_OH_ELT", value);
                return true;
            }

            if (varKey == "S_OH_ELT_TEST")
            {
                simConnect.SetLVar("S_OH_ELT_TEST", value);
                return true;
            }

            if (varKey == "S_OH_APU_AUTOEXTING_RESET")
            {
                simConnect.SetLVar("S_OH_APU_AUTOEXTING_RESET", value);
                return true;
            }

            if (varKey == "S_OH_APU_AUTOEXTING_TEST")
            {
                simConnect.SetLVar("S_OH_APU_AUTOEXTING_TEST", value);
                return true;
            }

            // Momentary pushbuttons (use ExecuteButtonTransition). Their lights stay dark on the ground,
            // so no state is read and each confirms its press (CORE-7).
            if (varKey == "S_OH_SVCE_INT_OVRD" && value == 1)
            {
                ExecuteButtonTransition("S_OH_SVCE_INT_OVRD", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            if (varKey == "S_OH_LIGHTING_AVIONICS_COMPT" && value == 1)
            {
                ExecuteButtonTransition("S_OH_LIGHTING_AVIONICS_COMPT", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            // ========== PEDESTAL - ENGINES PANEL CONTROLS (Combo Boxes - use SetLVar) ==========
            if (varKey == "S_ENG_MODE")
            {
                simConnect.SetLVar("S_ENG_MODE", value);
                return true;
            }

            if (varKey == "S_ENG_MASTER_1")
            {
                simConnect.SetLVar("S_ENG_MASTER_1", value);
                return true;
            }

            if (varKey == "S_ENG_MASTER_2")
            {
                simConnect.SetLVar("S_ENG_MASTER_2", value);
                return true;
            }

            // ========== PEDESTAL - WEATHER RADAR PANEL CONTROLS ==========
            // PWS Switch (Combo Box - use SetLVar)
            if (varKey == "S_WR_PRED_WS")
            {
                simConnect.SetLVar("S_WR_PRED_WS", value);
                return true;
            }

            // System Switch (Combo Box - use SetLVar)
            if (varKey == "S_WR_SYS")
            {
                simConnect.SetLVar("S_WR_SYS", value);
                return true;
            }

            // GCS pushbutton (momentary - use ExecuteButtonTransition); no light, so it confirms its press (CORE-7)
            if (varKey == "S_WR_GCS" && value == 1)
            {
                ExecuteButtonTransition("S_WR_GCS", varDef.DisplayName, simConnect, announcer, confirmPress: true);
                return true;
            }

            // Multiscan Switch (Combo Box - use SetLVar)
            if (varKey == "S_WR_MULTISCAN")
            {
                simConnect.SetLVar("S_WR_MULTISCAN", value);
                return true;
            }

            // Tilt Knob (Combo Box - use SetLVar)
            if (varKey == "A_WR_TILT")
            {
                simConnect.SetLVar("A_WR_TILT", value);
                return true;
            }

            // Gain Knob (Combo Box - use SetLVar)
            if (varKey == "A_WR_GAIN")
            {
                simConnect.SetLVar("A_WR_GAIN", value);
                return true;
            }

            // Image Selector (Combo Box of whole positions 0..3 - use SetLVar)
            if (varKey == "S_WR_MODE")
            {
                simConnect.SetLVar("S_WR_MODE", value);
                return true;
            }

            // ========== PEDESTAL - ECAM PANEL CONTROLS ==========
            // Brightness Knobs (Combo Boxes - use SetLVar)
            if (varKey == "A_DISPLAY_BRIGHTNESS_ECAM_U")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_ECAM_U", value);
                return true;
            }

            if (varKey == "A_DISPLAY_BRIGHTNESS_ECAM_L")
            {
                simConnect.SetLVar("A_DISPLAY_BRIGHTNESS_ECAM_L", value);
                return true;
            }

            // ECAM System Page Buttons (use ExecuteButtonTransition)
            if (varKey == "S_ECAM_ENGINE" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_ENGINE", "ECAM ENG", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_BLEED" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_BLEED", "ECAM BLEED", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_CAB_PRESS" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_CAB_PRESS", "ECAM PRESS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_ELEC" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_ELEC", "ECAM ELEC", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_HYD" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_HYD", "ECAM HYD", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_FUEL" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_FUEL", "ECAM FUEL", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_APU" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_APU", "ECAM APU", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_COND" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_COND", "ECAM COND", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_DOOR" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_DOOR", "ECAM DOOR", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_WHEEL" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_WHEEL", "ECAM WHEEL", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_FCTL" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_FCTL", "ECAM F/CTL", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_ALL" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_ALL", "ECAM ALL", simConnect, announcer, confirmPress: true);
                return true;
            }

            if (varKey == "S_ECAM_STATUS" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_STATUS", "ECAM STS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_CLR_LEFT" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_CLR_LEFT", "ECAM CLR Left", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_CLR_RIGHT" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_CLR_RIGHT", "ECAM CLR Right", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_RCL" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_RCL", "ECAM RCL", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_TO" && value == 1)
            {
                // TO CONFIG is a level-triggered test, then RELEASED (leaving it held was the
                // stuck-at-1 bug that re-fired the check after landing). The verdict is a watch of
                // fresh reads from the observed press: v3 delays the master warning.
                _ = RunTakeoffConfigTestAsync(simConnect, announcer);
                return true;
            }

            if (varKey == "S_ECAM_EMER_CANCEL" && value == 1)
            {
                ExecuteButtonTransition("S_ECAM_EMER_CANCEL", "ECAM EMER CANC", simConnect, announcer);
                return true;
            }

            // ========== DCDU WINDOW KEYS ==========

            // The DCDU window's nine keys (FenixA320Definition.PressDcdu; use ExecuteButtonTransition). The window is
            // their only way in since the "DCDU Left" panel left, and TryRefuseNotFitted still guards them first.
            if (varKey == "S_DCDU1_LSK1L" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_LSK1L", "DCDU LSK 1 Left", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_LSK1R" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_LSK1R", "DCDU LSK 1 Right", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_LSK2L" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_LSK2L", "DCDU LSK 2 Left", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_LSK2R" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_LSK2R", "DCDU LSK 2 Right", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_MSGUP" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_MSGUP", "DCDU Message Plus", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_MSGDWN" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_MSGDWN", "DCDU Message Minus", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_PGUP" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_PGUP", "DCDU Page Minus", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_PGDN" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_PGDN", "DCDU Page Plus", simConnect, announcer);
                return true;
            }

            if (varKey == "S_DCDU1_PRINT" && value == 1)
            {
                ExecuteButtonTransition("S_DCDU1_PRINT", "DCDU Print", simConnect, announcer);
                return true;
            }

            // ========== PEDESTAL - ATC TCAS PANEL CONTROLS ==========

            // Transponder Mode Knob (Combo Box - use SetLVar)
            if (varKey == "S_XPDR_MODE")
            {
                simConnect.SetLVar("S_XPDR_MODE", value);
                return true;
            }

            // Transponder Operation Knob (Combo Box - use SetLVar)
            if (varKey == "S_XPDR_OPERATION")
            {
                simConnect.SetLVar("S_XPDR_OPERATION", value);
                return true;
            }

            // ATC Switch (Combo Box - use SetLVar)
            if (varKey == "S_XPDR_ATC")
            {
                simConnect.SetLVar("S_XPDR_ATC", value);
                return true;
            }

            // Altitude Reporting (Combo Box - use SetLVar)
            if (varKey == "S_XPDR_ALTREPORTING")
            {
                simConnect.SetLVar("S_XPDR_ALTREPORTING", value);
                return true;
            }

            // TCAS Traffic/Range Knob (Combo Box - use SetLVar)
            if (varKey == "S_TCAS_RANGE")
            {
                simConnect.SetLVar("S_TCAS_RANGE", value);
                return true;
            }

            // IDENT Button (use ExecuteButtonTransition)
            if (varKey == "S_XPDR_IDENT" && value == 1)
            {
                ExecuteButtonTransition("S_XPDR_IDENT", "IDENT", simConnect, announcer);
                return true;
            }

            // CLR Button (use ExecuteButtonTransition)
            if (varKey == "S_PED_ATC_CLR" && value == 1)
            {
                ExecuteButtonTransition("S_PED_ATC_CLR", "CLR", simConnect, announcer);
                return true;
            }

            // Transponder Code Set (Standard MSFS Event - handled by MainForm)
            // Uses XPNDR_SET event with user-entered 4-digit code
            // MainForm will display a text box that Enter applies automatically

            // ========== RADIO MANAGEMENT PANEL (RMP) ==========

            // RMP1 Power Switch (Combo Box - use SetLVar)
            if (varKey == "S_PED_RMP1_POWER")
            {
                simConnect.SetLVar("S_PED_RMP1_POWER", value);
                return true;
            }

            // RMP1 Mode Buttons (Momentary - use ExecuteButtonTransition)
            if (varKey == "S_PED_RMP1_VHF1" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_VHF1", "RMP1 VHF 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_VHF2" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_VHF2", "RMP1 VHF 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_VHF3" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_VHF3", "RMP1 VHF 3", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_HF1" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_HF1", "RMP1 HF 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_HF2" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_HF2", "RMP1 HF 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_NAV" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_NAV", "RMP1 NAV", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_VOR" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_VOR", "RMP1 VOR", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_ILS" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_ILS", "RMP1 ILS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_MLS" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_MLS", "RMP1 GLS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_ADF" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_ADF", "RMP1 ADF", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_BFO" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_BFO", "RMP1 BFO", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP1_AM" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_AM", "RMP1 AM", simConnect, announcer);
                return true;
            }

            // RMP1 Transfer Button (Momentary - use ExecuteButtonTransition)
            if (varKey == "S_PED_RMP1_XFER" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP1_XFER", "RMP1 Transfer", simConnect, announcer);
                return true;
            }

            // RMP2 Power Switch
            if (varKey == "S_PED_RMP2_POWER")
            {
                simConnect.SetLVar("S_PED_RMP2_POWER", value);
                return true;
            }

            // RMP2 Mode Buttons
            if (varKey == "S_PED_RMP2_VHF1" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_VHF1", "RMP2 VHF 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_VHF2" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_VHF2", "RMP2 VHF 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_VHF3" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_VHF3", "RMP2 VHF 3", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_HF1" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_HF1", "RMP2 HF 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_HF2" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_HF2", "RMP2 HF 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_NAV" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_NAV", "RMP2 NAV", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_VOR" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_VOR", "RMP2 VOR", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_ILS" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_ILS", "RMP2 ILS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_MLS" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_MLS", "RMP2 GLS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_ADF" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_ADF", "RMP2 ADF", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_BFO" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_BFO", "RMP2 BFO", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP2_AM" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_AM", "RMP2 AM", simConnect, announcer);
                return true;
            }

            // RMP2 Transfer Button (Momentary - use ExecuteButtonTransition)
            if (varKey == "S_PED_RMP2_XFER" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP2_XFER", "RMP2 Transfer", simConnect, announcer);
                return true;
            }

            // RMP3 Power Switch
            if (varKey == "S_PED_RMP3_POWER")
            {
                simConnect.SetLVar("S_PED_RMP3_POWER", value);
                return true;
            }

            // RMP3 Mode Buttons
            if (varKey == "S_PED_RMP3_VHF1" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_VHF1", "RMP3 VHF 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_VHF2" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_VHF2", "RMP3 VHF 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_VHF3" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_VHF3", "RMP3 VHF 3", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_HF1" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_HF1", "RMP3 HF 1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_HF2" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_HF2", "RMP3 HF 2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_NAV" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_NAV", "RMP3 NAV", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_VOR" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_VOR", "RMP3 VOR", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_ILS" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_ILS", "RMP3 ILS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_MLS" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_MLS", "RMP3 GLS", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_ADF" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_ADF", "RMP3 ADF", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_BFO" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_BFO", "RMP3 BFO", simConnect, announcer);
                return true;
            }

            if (varKey == "S_PED_RMP3_AM" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_AM", "RMP3 AM", simConnect, announcer);
                return true;
            }

            // RMP3 Transfer Button (Momentary - use ExecuteButtonTransition)
            if (varKey == "S_PED_RMP3_XFER" && value == 1)
            {
                ExecuteButtonTransition("S_PED_RMP3_XFER", "RMP3 Transfer", simConnect, announcer);
                return true;
            }

            // ========== AUDIO CONTROL PANEL (ACP) ==========

            // Volume Controls (Combo Boxes - use SetLVar)
            if (varKey == "A_ASP_VHF_1_VOLUME")
            {
                simConnect.SetLVar("A_ASP_VHF_1_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_VHF_2_VOLUME")
            {
                simConnect.SetLVar("A_ASP_VHF_2_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_VHF_3_VOLUME")
            {
                simConnect.SetLVar("A_ASP_VHF_3_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_HF_1_VOLUME")
            {
                simConnect.SetLVar("A_ASP_HF_1_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_HF_2_VOLUME")
            {
                simConnect.SetLVar("A_ASP_HF_2_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_CAB_VOLUME")
            {
                simConnect.SetLVar("A_ASP_CAB_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_PA_VOLUME")
            {
                simConnect.SetLVar("A_ASP_PA_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_INT_VOLUME")
            {
                simConnect.SetLVar("A_ASP_INT_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_ILS_VOLUME")
            {
                simConnect.SetLVar("A_ASP_ILS_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_ADF_1_VOLUME")
            {
                simConnect.SetLVar("A_ASP_ADF_1_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_ADF_2_VOLUME")
            {
                simConnect.SetLVar("A_ASP_ADF_2_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_MARKER_VOLUME")
            {
                simConnect.SetLVar("A_ASP_MARKER_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_VOR_1_VOLUME")
            {
                simConnect.SetLVar("A_ASP_VOR_1_VOLUME", value);
                return true;
            }

            if (varKey == "A_ASP_VOR_2_VOLUME")
            {
                simConnect.SetLVar("A_ASP_VOR_2_VOLUME", value);
                return true;
            }

            // INTRAD Switch (Combo Box - use SetLVar)
            if (varKey == "S_ASP_INTRAD")
            {
                simConnect.SetLVar("S_ASP_INTRAD", value);
                return true;
            }

            // Transmit Buttons (8 momentary buttons)
            // Momentary Buttons (use ExecuteButtonTransition)
            if (varKey == "S_ASP_VHF_1_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_VHF_1_SEND", "VHF 1 Transmit", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ASP_VHF_2_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_VHF_2_SEND", "VHF 2 Transmit", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ASP_VHF_3_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_VHF_3_SEND", "VHF 3 Transmit", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ASP_HF_1_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_HF_1_SEND", "HF 1 Transmit", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ASP_HF_2_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_HF_2_SEND", "HF 2 Transmit", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ASP_CAB_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_CAB_SEND", "CAB Transmit", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ASP_INT_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_INT_SEND", "INT Transmit", simConnect, announcer);
                return true;
            }

            // PA Transmit: momentary like the others (a held 1 kept PA transmitting for good)
            if (varKey == "S_ASP_PA_SEND" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_PA_SEND", "PA Transmit", simConnect, announcer);
                return true;
            }

            // Additional Buttons (use ExecuteButtonTransition)
            if (varKey == "S_ASP_RESET" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_RESET", "RESET", simConnect, announcer);
                return true;
            }

            if (varKey == "S_ASP_VOICE" && value == 1)
            {
                ExecuteButtonTransition("S_ASP_VOICE", "VOICE", simConnect, announcer);
                return true;
            }

            // Receive Toggle Controls (use SetLVar). VHF 2, VHF 3, HF 2 and INT have no case here:
            // a plain L:var combo needs none, MainForm's generic combo write covers it
            // (docs/architecture.md, the catch-all verdict).
            if (varKey == "S_ASP_VHF_1_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_VHF_1_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_HF_1_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_HF_1_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_CAB_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_CAB_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_PA_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_PA_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_ILS_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_ILS_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_VOR_1_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_VOR_1_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_VOR_2_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_VOR_2_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_MARKER_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_MARKER_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_ADF_1_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_ADF_1_REC_LATCH", value);
                return true;
            }

            if (varKey == "S_ASP_ADF_2_REC_LATCH")
            {
                simConnect.SetLVar("S_ASP_ADF_2_REC_LATCH", value);
                return true;
            }

            // ========== EFIS LEFT ==========

            // ND Mode Selector (Combo Box - use SetLVar)
            if (varKey == "S_FCU_EFIS1_ND_MODE")
            {
                simConnect.SetLVar("S_FCU_EFIS1_ND_MODE", value);
                return true;
            }

            // ND Range Selector (Combo Box - use SetLVar)
            if (varKey == "S_FCU_EFIS1_ND_ZOOM")
            {
                simConnect.SetLVar("S_FCU_EFIS1_ND_ZOOM", value);
                return true;
            }

            // Baro STD push/pull counter: pull +1 selects STD, push -1 selects QNH, from the sim's own
            // count (an absolute write could be a decrease after cockpit pulls, and select QNH).
            if (varKey == "S_FCU_EFIS1_BARO_PULL" && value == 1)
            {
                if (simConnect.IsConnected)
                    simConnect.ExecuteCalculatorCodeUnique(CounterStepCode("S_FCU_EFIS1_BARO_STD", 1));
                return true;
            }

            if (varKey == "S_FCU_EFIS1_BARO_PUSH" && value == 1)
            {
                if (simConnect.IsConnected)
                    simConnect.ExecuteCalculatorCodeUnique(CounterStepCode("S_FCU_EFIS1_BARO_STD", -1));
                return true;
            }

            // Baro Mode (Combo Box - use SetLVar)
            if (varKey == "S_FCU_EFIS1_BARO_MODE")
            {
                simConnect.SetLVar("S_FCU_EFIS1_BARO_MODE", value);
                return true;
            }

            // Baro Knob Inc/Dec (Counter pattern)
            if (varKey == "E_FCU_EFIS1_BARO_INC" && value == 1)
            {
                IncrementCounter("E_FCU_EFIS1_BARO", simConnect);
                return true;
            }

            if (varKey == "E_FCU_EFIS1_BARO_DEC" && value == 1)
            {
                DecrementCounter("E_FCU_EFIS1_BARO", simConnect);
                return true;
            }

            // NAV Source Selectors (Combo Boxes - use SetLVar)
            if (varKey == "S_FCU_EFIS1_NAV1")
            {
                simConnect.SetLVar("S_FCU_EFIS1_NAV1", value);
                return true;
            }

            if (varKey == "S_FCU_EFIS1_NAV2")
            {
                simConnect.SetLVar("S_FCU_EFIS1_NAV2", value);
                return true;
            }

            // Navigation Filter Buttons (ExecuteButtonTransition)
            if (varKey == "S_FCU_EFIS1_ARPT" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS1_ARPT", "EFIS Left ARPT", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS1_CSTR" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS1_CSTR", "EFIS Left CSTR", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS1_WPT" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS1_WPT", "EFIS Left WPT", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS1_VORD" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS1_VORD", "EFIS Left VOR-D", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS1_NDB" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS1_NDB", "EFIS Left NDB", simConnect, announcer);
                return true;
            }

            // Flight Director & ILS Buttons (ExecuteButtonTransition)
            if (varKey == "S_FCU_EFIS1_FD_PRESS" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS1_FD", EfisLeftFdName, simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS1_LS_PRESS" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS1_LS", EfisLeftLsName, simConnect, announcer);
                return true;
            }

            // ========== EFIS RIGHT ==========

            // ND Mode Selector (Combo Box - use SetLVar)
            if (varKey == "S_FCU_EFIS2_ND_MODE")
            {
                simConnect.SetLVar("S_FCU_EFIS2_ND_MODE", value);
                return true;
            }

            // ND Range Selector (Combo Box - use SetLVar)
            if (varKey == "S_FCU_EFIS2_ND_ZOOM")
            {
                simConnect.SetLVar("S_FCU_EFIS2_ND_ZOOM", value);
                return true;
            }

            // Baro STD push/pull counter (see EFIS Left)
            if (varKey == "S_FCU_EFIS2_BARO_PULL" && value == 1)
            {
                if (simConnect.IsConnected)
                    simConnect.ExecuteCalculatorCodeUnique(CounterStepCode("S_FCU_EFIS2_BARO_STD", 1));
                return true;
            }

            if (varKey == "S_FCU_EFIS2_BARO_PUSH" && value == 1)
            {
                if (simConnect.IsConnected)
                    simConnect.ExecuteCalculatorCodeUnique(CounterStepCode("S_FCU_EFIS2_BARO_STD", -1));
                return true;
            }

            // Baro Mode (Combo Box - use SetLVar)
            if (varKey == "S_FCU_EFIS2_BARO_MODE")
            {
                simConnect.SetLVar("S_FCU_EFIS2_BARO_MODE", value);
                return true;
            }

            // Baro Knob Inc/Dec (Counter pattern)
            if (varKey == "E_FCU_EFIS2_BARO_INC" && value == 1)
            {
                IncrementCounter("E_FCU_EFIS2_BARO", simConnect);
                return true;
            }

            if (varKey == "E_FCU_EFIS2_BARO_DEC" && value == 1)
            {
                DecrementCounter("E_FCU_EFIS2_BARO", simConnect);
                return true;
            }

            // NAV Source Selectors (Combo Boxes - use SetLVar)
            if (varKey == "S_FCU_EFIS2_NAV1")
            {
                simConnect.SetLVar("S_FCU_EFIS2_NAV1", value);
                return true;
            }

            if (varKey == "S_FCU_EFIS2_NAV2")
            {
                simConnect.SetLVar("S_FCU_EFIS2_NAV2", value);
                return true;
            }

            // Navigation Filter Buttons (ExecuteButtonTransition)
            if (varKey == "S_FCU_EFIS2_ARPT" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS2_ARPT", "EFIS Right ARPT", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS2_CSTR" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS2_CSTR", "EFIS Right CSTR", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS2_WPT" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS2_WPT", "EFIS Right WPT", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS2_VORD" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS2_VORD", "EFIS Right VOR-D", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS2_NDB" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS2_NDB", "EFIS Right NDB", simConnect, announcer);
                return true;
            }

            // Flight Director & ILS Buttons (ExecuteButtonTransition)
            if (varKey == "S_FCU_EFIS2_FD_PRESS" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS2_FD", EfisRightFdName, simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EFIS2_LS_PRESS" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EFIS2_LS", EfisRightLsName, simConnect, announcer);
                return true;
            }

            // ========== FCU ==========

            // Autopilot Engagement Buttons
            if (varKey == "S_FCU_AP1" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_AP1", "FCU AP1", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_AP2" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_AP2", "FCU AP2", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_ATHR" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_ATHR", "FCU ATHR", simConnect, announcer);
                return true;
            }

            // Navigation Mode Buttons
            if (varKey == "S_FCU_LOC" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_LOC", "FCU LOC", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_APPR" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_APPR", "FCU APPR", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_EXPED" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_EXPED", "FCU EXPED", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_HDGVS_TRKFPA" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_HDGVS_TRKFPA", "FCU HDG/VS TRK/FPA", simConnect, announcer);
                return true;
            }

            // Display Mode Buttons
            if (varKey == "S_FCU_SPD_MACH" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_SPD_MACH", "FCU SPD/MACH", simConnect, announcer);
                return true;
            }

            if (varKey == "S_FCU_METRIC_ALT" && value == 1)
            {
                ExecuteButtonTransition("S_FCU_METRIC_ALT", "FCU Metric Alt", simConnect, announcer);
                return true;
            }

            // Altitude Controls
            if (varKey == "E_FCU_ALTITUDE_INC" && value == 1)
            {
                IncrementCounter("E_FCU_ALTITUDE", simConnect);
                return true;
            }

            if (varKey == "E_FCU_ALTITUDE_DEC" && value == 1)
            {
                DecrementCounter("E_FCU_ALTITUDE", simConnect);
                return true;
            }

            // S_FCU_ALTITUDE push/pull: same atomic RPN fix as S_FCU_HEADING / S_FCU_SPEED
            // below (the First Officer's PushFcuManaged pushes this L:var before start).
            if (varKey == "S_FCU_ALTITUDE_PUSH" && value == 1)
            {
                AdjustFcuPushPullCounter("S_FCU_ALTITUDE", -1, simConnect);
                return true;
            }

            if (varKey == "S_FCU_ALTITUDE_PULL" && value == 1)
            {
                AdjustFcuPushPullCounter("S_FCU_ALTITUDE", 1, simConnect);
                return true;
            }

            if (varKey == "S_FCU_ALTITUDE_SCALE")
            {
                simConnect.SetLVar("S_FCU_ALTITUDE_SCALE", value);
                return true;
            }

            // Heading Controls
            if (varKey == "E_FCU_HEADING_INC" && value == 1)
            {
                IncrementCounter("E_FCU_HEADING", simConnect);
                return true;
            }

            if (varKey == "E_FCU_HEADING_DEC" && value == 1)
            {
                DecrementCounter("E_FCU_HEADING", simConnect);
                return true;
            }

            // S_FCU_HEADING push/pull: atomic RPN read-modify-write, never an absolute write of
            // an app-side count. FenixActionExecutor.PushFcuManaged (the First Officer) writes
            // this same L:var independently via its own atomic RPN write; two independent
            // absolute-counter writers on one relative-encoder var desync (a stale counter write
            // can swallow or double the FO's push). See AdjustFcuPushPullCounter /
            // AdjustBaroCounter, and CounterStepCode for the knobs.
            if (varKey == "S_FCU_HEADING_PUSH" && value == 1)
            {
                AdjustFcuPushPullCounter("S_FCU_HEADING", -1, simConnect);
                return true;
            }

            if (varKey == "S_FCU_HEADING_PULL" && value == 1)
            {
                AdjustFcuPushPullCounter("S_FCU_HEADING", 1, simConnect);
                return true;
            }

            // Speed Controls
            if (varKey == "E_FCU_SPEED_INC" && value == 1)
            {
                IncrementCounter("E_FCU_SPEED", simConnect);
                return true;
            }

            if (varKey == "E_FCU_SPEED_DEC" && value == 1)
            {
                DecrementCounter("E_FCU_SPEED", simConnect);
                return true;
            }

            // S_FCU_SPEED push/pull: same atomic RPN fix as S_FCU_HEADING above (the First
            // Officer's PushFcuManaged writes this L:var independently).
            if (varKey == "S_FCU_SPEED_PUSH" && value == 1)
            {
                AdjustFcuPushPullCounter("S_FCU_SPEED", -1, simConnect);
                return true;
            }

            if (varKey == "S_FCU_SPEED_PULL" && value == 1)
            {
                AdjustFcuPushPullCounter("S_FCU_SPEED", 1, simConnect);
                return true;
            }

            // Vertical Speed Controls
            if (varKey == "E_FCU_VS_INC" && value == 1)
            {
                IncrementCounter("E_FCU_VS", simConnect);
                return true;
            }

            if (varKey == "E_FCU_VS_DEC" && value == 1)
            {
                DecrementCounter("E_FCU_VS", simConnect);
                return true;
            }

            if (varKey == "S_FCU_VERTICAL_SPEED_PUSH" && value == 1)
            {
                DecrementCounter("S_FCU_VERTICAL_SPEED", simConnect);
                return true;
            }

            if (varKey == "S_FCU_VERTICAL_SPEED_PULL" && value == 1)
            {
                IncrementCounter("S_FCU_VERTICAL_SPEED", simConnect);
                return true;
            }

            // ========== FLIGHT CONTROLS PANEL (Pedestal) ==========
            // Parking Brake - Simple SetLVar
            if (varKey == "S_MIP_PARKING_BRAKE")
            {
                simConnect.SetLVar("S_MIP_PARKING_BRAKE", value);
                return true;
            }

            // Speedbrake/Spoilers - Simple SetLVar
            if (varKey == "A_FC_SPEEDBRAKE")
            {
                simConnect.SetLVar("A_FC_SPEEDBRAKE", value);
                return true;
            }

            // Rudder Trim Left - Momentary button (0 then back to 1)
            if (varKey == "S_FC_RUDDER_TRIM_LEFT" && value == 1)
            {
                ExecuteRudderTrimTransition(0, "Rudder Trim Left", simConnect, announcer);
                return true;
            }

            // Rudder Trim Right - Momentary button (2 then back to 1)
            if (varKey == "S_FC_RUDDER_TRIM_RIGHT" && value == 1)
            {
                ExecuteRudderTrimTransition(2, "Rudder Trim Right", simConnect, announcer);
                return true;
            }

            // Rudder Trim Reset - Press button (1 then 0)
            if (varKey == "S_FC_RUDDER_TRIM_RESET" && value == 1)
            {
                ExecuteButtonTransition("S_FC_RUDDER_TRIM_RESET", "Rudder Trim Reset", simConnect, announcer);
                return true;
            }

            // Pitch trim, typed in degrees (positive = UP). A typed number always confirms (CORE-7); the
            // call-out is told, so the THS arriving at that value is not spoken again.
            if (varKey == FenixA320ElevatorTrim.SetKey)
            {
                if (!FenixA320ElevatorTrim.TryToRaw(value, out double raw, out string? error))
                {
                    announcer.Announce(error!);
                    return true;
                }
                double degrees = FenixA320ElevatorTrim.ToDegrees(raw);
                simConnect.SetLVar(FenixA320ElevatorTrim.LVar, raw);
                NoteElevatorTrimAnnounced(degrees);
                announcer.Announce($"Pitch trim set to {FenixA320ElevatorTrim.Describe(degrees)}");
                return true;
            }

            // Flaps Lever - Simple SetLVar
            if (varKey == "S_FC_FLAPS_LEVER")
            {
                simConnect.SetLVar("S_FC_FLAPS", value);
                return true;
            }

            // Left Thrust Lever - Simple SetLVar
            if (varKey == "A_FC_THROTTLE_LEFT_INPUT")
            {
                simConnect.SetLVar("A_FC_THROTTLE_LEFT_INPUT", value);
                return true;
            }

            // Right Thrust Lever - Simple SetLVar
            if (varKey == "A_FC_THROTTLE_RIGHT_INPUT")
            {
                simConnect.SetLVar("A_FC_THROTTLE_RIGHT_INPUT", value);
                return true;
            }

            // Both Thrust Levers - Special handling (sets both left and right)
            if (varKey == "A_FC_THROTTLE_BOTH_INPUT")
            {
                simConnect.SetLVar("A_FC_THROTTLE_LEFT_INPUT", value);
                simConnect.SetLVar("A_FC_THROTTLE_RIGHT_INPUT", value);
                return true;
            }

            // Autothrottle Disconnect Left - Button
            if (varKey == "S_FC_THR_INST_DISCONNECT1" && value == 1)
            {
                ExecuteButtonTransition("S_FC_THR_INST_DISCONNECT1", "A/THR Disconnect Left", simConnect, announcer);
                return true;
            }

            // Autothrottle Disconnect Right - Button
            if (varKey == "S_FC_THR_INST_DISCONNECT2" && value == 1)
            {
                ExecuteButtonTransition("S_FC_THR_INST_DISCONNECT2", "A/THR Disconnect Right", simConnect, announcer);
                return true;
            }

            // Autopilot Disconnect Captain - Button
            if (varKey == "S_FC_CAPT_INST_DISCONNECT" && value == 1)
            {
                ExecuteButtonTransition("S_FC_CAPT_INST_DISCONNECT", "AP Disconnect Captain", simConnect, announcer);
                return true;
            }

            // Autopilot Disconnect First Officer - Button
            if (varKey == "S_FC_FO_INST_DISCONNECT" && value == 1)
            {
                ExecuteButtonTransition("S_FC_FO_INST_DISCONNECT", "AP Disconnect F/O", simConnect, announcer);
                return true;
            }
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error setting {varKey} to {value}: {ex.Message}");
            announcer.Announce($"Error setting {varDef.DisplayName}");
            // Return true to indicate we handled it (even though it failed)
            // This prevents the generic handler from also failing
            return true;
        }

        // Not handled - use default behavior
        return false;
    }

    // ---- Take-off roll "V1" / "Rotate" / "V2" (FenixTakeoffCallouts, on the shared
    // TakeoffVSpeedCallouts machine, TKO-5). Its ARM is dropped on every context reset and on a
    // reconnect, never the speeds, as every user of the machine does.
    private readonly TakeoffVSpeedCallouts _takeoffCallouts = new();
    // The last SIM_ON_GROUND sample. Starts true: a ramp start is the norm, and an airborne start is
    // harmless, because the machine arms only on a sample below 40 kt, which the air never delivers.
    private bool _calloutOnGround = true;

    /// <summary>Last B_FCU_VERTICALSPEED_DASHED seen; null until read (and after a cache clear, which
    /// re-delivers it).</summary>
    private double? _fcuVsDashed;

    /// <summary>
    /// v3 sends the LIVE vertical speed on N_FCU_VS while the V/S window is dashed (managed climb or
    /// descent), so it is not spoken then. Only an exact 1 silences it; unread, 0 and NaN do not.
    /// </summary>
    internal static bool FcuVsIsSilenced(double? dashed) => dashed == 1;

    /// <inheritdoc />
    public override string? TakeoffCalloutFeedKey => FenixTakeoffCallouts.IasKey;

    /// <inheritdoc />
    public override bool TakeoffCalloutFeedNeeded => _takeoffCallouts.NeedsSamples(_calloutOnGround);

    /// <summary>
    /// The take-off airspeed feed speaks V1, Rotate and V2, whose Ctrl+M rows are the V-speeds', so it
    /// is kept out of MainForm's mute wrap and checks each call's row itself (VAR-8).
    /// </summary>
    public override bool IsMuteWrapExempt(string varName) => varName == FenixTakeoffCallouts.IasKey;

    /// <inheritdoc />
    public override void OnSimContextReset()
    {
        // A flight load delivers the per-frame airspeed ahead of the 1 Hz SIM_ON_GROUND, so an arm
        // kept from a parked aircraft would call V1, Rotate and V2 at the loaded cruise.
        _takeoffCallouts.Reset();
        base.OnSimContextReset();
    }

    /// <inheritdoc />
    public override void ResetAnnouncementBaselines()
    {
        // Nothing armed before a drop may fire on a later landing rollout. The speeds are kept.
        _takeoffCallouts.Reset();
        base.ResetAnnouncementBaselines();
    }

    /// <inheritdoc />
    /// <remarks>The dashed flag mirrors a state, so it is forgotten only here, where every var
    /// re-fires and re-seeds it. Never in <see cref="OnSimContextReset"/> (a flight load clears no
    /// cache) or <see cref="ResetAnnouncementBaselines"/> (it runs after the reconnect's first batch):
    /// an unchanged flag is not delivered again, so the V/S would speak for a whole managed climb.</remarks>
    public override void OnVariableCacheCleared()
    {
        _fcuVsDashed = null;
        base.OnVariableCacheCleared();
    }

    /// <summary><c>MON_ElevatorTrim</c> is the Fenix's <c>A_FC_ELEVATOR_TRIM</c> here, thousandths of a degree.</summary>
    protected override double ElevatorTrimDegrees(double value) => FenixA320ElevatorTrim.ToDegrees(value);

    /// <summary>
    /// Processes SimConnect variable updates, combining the FCU and altimeter readout twins' two legs for the hotkey readouts ([A320-41]).
    /// </summary>
    public override bool ProcessSimVarUpdate(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        // Gravity gear walk ([MD11-8]): the walker's own reads of the crank are consumed silently while
        // it runs, so none reaches MainForm's combo refresh and snaps the pick back mid-walk. The
        // fresh-read waiter is completed in SimConnectManager before this runs.
        if (varName == FenixA320GravityGear.CrankKey && _gravityGearWalker is { IsRunning: true })
            return true;

        // Take-off roll V-speed callouts, fed per SIM_FRAME (hot path, first branch). The contract is
        // TakeoffVSpeedCallouts': arms on the ground below 40 kt with V1 and VR set, upward crossings
        // only, once per roll, a rejected take-off re-arms. AnnounceImmediate, deliberately: "V1" and
        // "Rotate" are action cues whose value IS the timing. It interrupts, so the calls one sample
        // crosses go out as ONE utterance (Compose). AnnounceImmediate bypasses both MainForm's
        // Suppressed wrap and the Ctrl+M mute, so both are applied here, per speed, keyed on the
        // V1 / VR / V2 rows (FenixTakeoffCallouts.Keys), as the A320 does.
        if (varName == FenixTakeoffCallouts.IasKey)
        {
            var callouts = _takeoffCallouts.ProcessSample(value, _calloutOnGround);
            if (callouts.Count > 0 && !announcer.Suppressed)
            {
                var muted = Settings.SettingsManager.Current.FenixDisabledMonitorVariablesSet;
                string? sentence = TakeoffVSpeedCallouts.Compose(callouts, callout => FenixTakeoffCallouts.Keys.IsMuted(callout, muted));
                if (sentence != null) announcer.AnnounceImmediate(sentence);   // "V1, Rotate": one utterance, never two
            }
            return true;
        }
        // Air/ground and the MCDU V-speeds that arm the callouts are PEEKED, never consumed:
        // SIM_ON_GROUND still reaches the base's "On ground"/"Airborne", and the monitor still speaks
        // "MCDU V1 Speed: 140 knots" as the pilot enters a speed.
        if (varName == "SIM_ON_GROUND") _calloutOnGround = value >= 0.5;
        else if (FenixTakeoffCallouts.Keys.IsVSpeedKey(varName)) FenixTakeoffCallouts.Keys.Feed(_takeoffCallouts, varName, value);

        // Only process if we have the announcer saved
        if (lastAnnouncer == null)
            lastAnnouncer = announcer;

        EnsureFenixBackground(announcer);
        if (TryApplyConfigValue(varName, value)) return true;
        bool handled = false;
        OnVariantSimVarUpdate(varName, value, announcer, ref handled);
        if (handled) return true;

        // ========== FCU and Altimeter Readouts ==========
        // Each readout is two legs, a value and its status, answered by the on-request twins.
        switch (varName)
        {
            case HeadingReadout or HeadingManagedReadout:
                return ReadoutLeg(ref isRequestingHeading, ref pendingHeadingValue, ref pendingHeadingStatus,
                    varName == HeadingReadout, value,
                    static (heading, managed) => managed == 1 ? "Heading is managed" : $"FCU heading {heading:000}, selected");
            case SpeedReadout or SpeedManagedReadout:
                return ReadoutLeg(ref isRequestingSpeed, ref pendingSpeedValue, ref pendingSpeedStatus,
                    varName == SpeedReadout, value,
                    static (speed, managed) => managed == 1 ? "Speed is managed" : $"FCU speed {speed:000}, selected");
            case AltitudeReadout or AltitudeManagedReadout:
                return ReadoutLeg(ref isRequestingAltitude, ref pendingAltitudeValue, ref pendingAltitudeStatus,
                    varName == AltitudeReadout, value,
                    static (altitude, managed) => $"FCU altitude {altitude:00000}, {(managed == 1 ? "managed" : "selected")}");
            case VsReadout or VsDashedReadout:
                return ReadoutLeg(ref isRequestingVS, ref pendingVSValue, ref pendingVSStatus,
                    varName == VsReadout, value,
                    static (vs, dashed) => dashed == 1 ? "VS is managed" : $"FCU vertical speed {vs:0000}, selected"); // dashed = managed
            case BaroHpaReadout or BaroInchReadout:
                // Invariant, so the inches read 29.92 on a comma-decimal Windows too, never 29,92.
                return ReadoutLeg(ref isRequestingBaro, ref pendingBaroHpa, ref pendingBaroInch,
                    varName == BaroHpaReadout, value,
                    static (hpa, inch) => FormattableString.Invariant($"Altimeter: {hpa:0}, {inch:0.00}"));
            // The TO CONFIG watch's fresh-read waiter already has the value; nothing is spoken.
            case FenixTakeoffConfigVerdict.ButtonFreshKey
                or FenixTakeoffConfigVerdict.MasterWarningFreshKey
                or FenixTakeoffConfigVerdict.MasterCautionFreshKey:
                return true;
        }

        // The dashed flag is only peeked, so "FCU VERTICAL SPEED DISPLAY: Dashed" is still heard.
        if (varName == "B_FCU_VERTICALSPEED_DASHED") _fcuVsDashed = value;
        if (varName == "N_FCU_VS" && FcuVsIsSilenced(_fcuVsDashed)) return true;

        // ========== Suppress the steps of a typed FCU set ([FNX-20], [CORE-7]) ==========
        // While a set turns the knob, the values it passes through are consumed and its target passes on to
        // the generic announcement, so a landed set is heard once ("FCU ALTITUDE: 7000"), as before; after a
        // miss the knob stays quiet for about a second, so the miss sentence is the only thing heard.
        if (FenixFcuKnob.ForValueVar(varName) is { } setKnob && _fcuSetTurns.Swallows(setKnob, value, Environment.TickCount64))
            return true;

        // ========== Suppress baro announcements during set operation ==========
        if (isSettingBaro && (varName == "N_FCU_EFIS1_BARO_HPA" || varName == "N_FCU_EFIS1_BARO_INCH" ||
            varName == "N_FCU_EFIS2_BARO_HPA" || varName == "N_FCU_EFIS2_BARO_INCH"))
        {
            return true; // Consume the event silently
        }

        // ========== RMP Frequency Announcements ==========
        // Fenix RMP LVars store frequencies in kHz (e.g., 132475 = 132.475 MHz).
        // Format as clean MHz with 3 decimal places, suppress initial load.
        if (varName == "N_PED_RMP1_ACTIVE" || varName == "N_PED_RMP1_STDBY" ||
            varName == "N_PED_RMP2_ACTIVE" || varName == "N_PED_RMP2_STDBY" ||
            varName == "N_PED_RMP3_ACTIVE" || varName == "N_PED_RMP3_STDBY")
        {
            _lastAnnouncedValues.TryGetValue(varName, out double lastValue);

            if (lastValue > 0 && Math.Abs(value - lastValue) > 0.5)
                announcer.Announce(RmpFrequencyAnnouncement(varName, value));
            _lastAnnouncedValues[varName] = value;
            return true;
        }

        // ========== Squawk Code Announcements ==========
        // Format as 4-digit code, suppress initial load.
        if (varName == "N_FREQ_XPDR_SELECTED" || varName == "N_FREQ_STANDBY_XPDR_SELECTED")
        {
            _lastAnnouncedValues.TryGetValue(varName, out double lastValue);

            if (lastValue > 0 && Math.Abs(value - lastValue) > 0.5)
            {
                string label = varName == "N_FREQ_XPDR_SELECTED" ? "Squawk" : "Squawk standby";
                announcer.Announce($"{label} {(int)value:D4}");
            }
            _lastAnnouncedValues[varName] = value;
            return true;
        }

        // Call base implementation to handle common variables (e.g., altitude thousand-foot crossings)
        return base.ProcessSimVarUpdate(varName, value, announcer);
    }

    /// <summary>
    /// "RMP1 active 132.475": a Fenix RMP frequency (<paramref name="kHz"/>, as the L:var stores it) as
    /// MHz with three decimals. Invariant, so a comma-decimal Windows never speaks "132,475".
    /// </summary>
    internal static string RmpFrequencyAnnouncement(string varName, double kHz)
    {
        string rmpNum = varName.Contains("RMP1") ? "RMP1" : varName.Contains("RMP2") ? "RMP2" : "RMP3";
        string type = varName.Contains("ACTIVE") ? "active" : "standby";
        return FormattableString.Invariant($"{rmpNum} {type} {kHz / 1000.0:F3}");
    }

    /// <summary>
    /// One leg of a two-leg readout ([A320-41]): stores it, and once the value and its status are
    /// both in, speaks <paramref name="compose"/>(value, status) and ends the readout. A twin that
    /// answers no pending readout (a late answer to an abandoned one) is consumed silently: the twin
    /// speaks only for a readout.
    /// </summary>
    private bool ReadoutLeg(ref bool requesting, ref double? pendingValue, ref double? pendingStatus,
        bool isValueLeg, double value, Func<double, double, string> compose)
    {
        if (!requesting)
            return true;

        if (isValueLeg) pendingValue = value;
        else pendingStatus = value;

        if (pendingValue is double readValue && pendingStatus is double status)
        {
            lastAnnouncer?.AnnounceImmediate(compose(readValue, status));
            pendingValue = null;
            pendingStatus = null;
            requesting = false;
        }
        return true;
    }

    // ========== FCU Readout Request Methods ==========

    /// <summary>
    /// Requests FCU heading value with managed status for hotkey readout.
    /// </summary>
    private void RequestFCUHeadingWithStatus(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (simConnectMgr.IsConnected)
        {
            lastAnnouncer = announcer;
            isRequestingHeading = true;
            pendingHeadingValue = null;
            pendingHeadingStatus = null;

            simConnectMgr.RequestVariable(HeadingReadout, forceUpdate: true);
            simConnectMgr.RequestVariable(HeadingManagedReadout, forceUpdate: true);
        }
    }

    /// <summary>
    /// Requests FCU speed value with managed status for hotkey readout.
    /// </summary>
    private void RequestFCUSpeedWithStatus(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (simConnectMgr.IsConnected)
        {
            lastAnnouncer = announcer;
            isRequestingSpeed = true;
            pendingSpeedValue = null;
            pendingSpeedStatus = null;

            simConnectMgr.RequestVariable(SpeedReadout, forceUpdate: true);
            simConnectMgr.RequestVariable(SpeedManagedReadout, forceUpdate: true);
        }
    }

    /// <summary>
    /// Requests FCU altitude value with managed status for hotkey readout.
    /// </summary>
    private void RequestFCUAltitudeWithStatus(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (simConnectMgr.IsConnected)
        {
            lastAnnouncer = announcer;
            isRequestingAltitude = true;
            pendingAltitudeValue = null;
            pendingAltitudeStatus = null;

            simConnectMgr.RequestVariable(AltitudeReadout, forceUpdate: true);
            simConnectMgr.RequestVariable(AltitudeManagedReadout, forceUpdate: true);
        }
    }

    /// <summary>
    /// Requests FCU vertical speed value with managed status for hotkey readout.
    /// Note: VS uses B_FCU_VERTICALSPEED_DASHED instead of I_FCU_VS_MANAGED.
    /// </summary>
    private void RequestFCUVerticalSpeedWithStatus(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (simConnectMgr.IsConnected)
        {
            lastAnnouncer = announcer;
            isRequestingVS = true;
            pendingVSValue = null;
            pendingVSStatus = null;

            simConnectMgr.RequestVariable(VsReadout, forceUpdate: true);
            simConnectMgr.RequestVariable(VsDashedReadout, forceUpdate: true);
        }
    }

    private void RequestAltimeter(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (simConnectMgr.IsConnected)
        {
            // Check if in STD mode
            double? qnhStatus = simConnectMgr.GetCachedVariableValue("I_FCU_EFIS1_QNH");
            if (qnhStatus != null && qnhStatus.Value < 0.5)
            {
                announcer.AnnounceImmediate("Altimeter standard");
                return;
            }

            lastAnnouncer = announcer;
            isRequestingBaro = true;
            pendingBaroHpa = null;
            pendingBaroInch = null;
            simConnectMgr.RequestVariable(BaroHpaReadout, forceUpdate: true);
            simConnectMgr.RequestVariable(BaroInchReadout, forceUpdate: true);
        }
    }

    /// <summary>
    /// Sets the altimeter on both EFIS. Pass targetHpa for hPa input, targetInHg for inHg input.
    /// Uses hPa mode (1 step = 1 hPa) for hPa input, temporarily switches to inHg mode
    /// (1 step = 0.01 inHg) for inHg input to avoid rounding.
    /// </summary>
    public async System.Threading.Tasks.Task SetFCUBaro(int? targetHpa, double? targetInHg, SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer)
    {
        // The STD push and the baro knobs are calculator writes too ([FNX-5]): refused before the first write
        // (the mode write would land), never a read-back of the unchanged setting as "Both altimeters set".
        if (RefusedWithoutModule("Altimeter", targetHpa ?? targetInHg ?? 0, simConnect, announcer)) return;

        isSettingBaro = true;
        try
        {
            bool useInHgMode = targetInHg.HasValue;
            // Required baro mode: 0=inHg (0.01 inHg/step), 1=hPa (1 hPa/step)
            int requiredMode = useInHgMode ? 0 : 1;

            // Set both EFIS1 and EFIS2 for sync
            string[] efisIds = { "1", "2" };
            foreach (var efis in efisIds)
            {
                // Switch from STD to QNH if needed: one push step from the sim's own count (the
                // STD knob is a push/pull counter, any decrease selects QNH). An absolute 0 was no
                // change when the count already read 0, and the side stayed in STD.
                double? qnhStatus = simConnect.GetCachedVariableValue($"I_FCU_EFIS{efis}_QNH");
                if (qnhStatus != null && qnhStatus.Value < 0.5)
                {
                    simConnect.ExecuteCalculatorCodeUnique(CounterStepCode($"S_FCU_EFIS{efis}_BARO_STD", -1));
                    await System.Threading.Tasks.Task.Delay(750);
                }

                // Set baro mode to match the input unit (hPa or inHg)
                simConnect.SetLVar($"S_FCU_EFIS{efis}_BARO_MODE", requiredMode);
                await System.Threading.Tasks.Task.Delay(300);

                string counterVar = $"E_FCU_EFIS{efis}_BARO";

                if (useInHgMode)
                {

                    // Read current inHg
                    simConnect.RequestVariable($"N_FCU_EFIS{efis}_BARO_INCH");
                    await System.Threading.Tasks.Task.Delay(500);
                    double? currentInHg = simConnect.GetCachedVariableValue($"N_FCU_EFIS{efis}_BARO_INCH");
                    if (currentInHg == null) continue;

                    double currentRounded = Math.Round(currentInHg.Value, 2);
                    int delta = (int)Math.Round((targetInHg!.Value - currentRounded) / 0.01, MidpointRounding.AwayFromZero);
                    if (delta != 0)
                    {
                        AdjustBaroCounter(counterVar, delta, simConnect);

                        // Verify and correct ±1 step, on the next delivery, never the cache: the var
                        // streams once a second, so a forced read is a no-op and the cache can predate
                        // the counter write, and the correction would then repeat the whole delta.
                        await System.Threading.Tasks.Task.Delay(750);
                        double? verifyInHg = await simConnect.ReadFreshAsync($"N_FCU_EFIS{efis}_BARO_INCH", timeoutMs: 1500);
                        if (verifyInHg != null)
                        {
                            double verifyRounded = Math.Round(verifyInHg.Value, 2);
                            if (Math.Abs(verifyRounded - targetInHg.Value) > 0.005)
                            {
                                int correction = verifyRounded < targetInHg.Value ? 1 : -1;
                                AdjustBaroCounter(counterVar, correction, simConnect);
                            }
                        }
                    }

                }
                else
                {
                    // hPa mode (1 step = 1 hPa) — exact integer steps
                    simConnect.RequestVariable($"N_FCU_EFIS{efis}_BARO_HPA");
                    await System.Threading.Tasks.Task.Delay(500);
                    double? currentHpa = simConnect.GetCachedVariableValue($"N_FCU_EFIS{efis}_BARO_HPA");
                    if (currentHpa == null) continue;

                    int delta = targetHpa!.Value - (int)Math.Round(currentHpa.Value);
                    if (delta != 0)
                    {
                        AdjustBaroCounter(counterVar, delta, simConnect);

                        // Verify and correct ±1 step, on the next delivery (see the inHg branch).
                        await System.Threading.Tasks.Task.Delay(750);
                        double? verifyHpa = await simConnect.ReadFreshAsync($"N_FCU_EFIS{efis}_BARO_HPA", timeoutMs: 1500);
                        if (verifyHpa != null)
                        {
                            int verifyInt = (int)Math.Round(verifyHpa.Value);
                            if (verifyInt != targetHpa.Value)
                            {
                                int correction = targetHpa.Value - verifyInt;
                                AdjustBaroCounter(counterVar, correction, simConnect);
                            }
                        }
                    }
                }

            }

            // Announce final value, both sides, from their NEXT deliveries: these are 1 Hz vars, so a
            // plain request reads nothing new and the cache can predate the last correction step (as
            // in the verify above), which would claim a side missed when it did not.
            await System.Threading.Tasks.Task.Delay(500);
            string[] finalKeys =
            {
                "N_FCU_EFIS1_BARO_HPA", "N_FCU_EFIS1_BARO_INCH", "I_FCU_EFIS1_QNH",
                "N_FCU_EFIS2_BARO_HPA", "N_FCU_EFIS2_BARO_INCH", "I_FCU_EFIS2_QNH",
            };
            var finalReads = finalKeys.Select(k => simConnect.ReadFreshAsync(k, timeoutMs: 1500)).ToArray();
            await System.Threading.Tasks.Task.WhenAll(finalReads);
            double? Final(int i) => finalReads[i].Result ?? simConnect.GetCachedVariableValue(finalKeys[i]);
            string? setText = AltimeterSetText(
                Final(0), Final(1), IsStdLight(Final(2)),
                Final(3), Final(4), IsStdLight(Final(5)));
            if (setText != null)
            {
                announcer.AnnounceImmediate(setText);
            }
        }
        finally
        {
            isSettingBaro = false;
        }
    }

    /// <summary>
    /// The read-back after <see cref="SetFCUBaro"/>, which sets both sides: one sentence when both
    /// read alike as spoken ("Both altimeters set: 1015, 29.97."), else each side named, so a side
    /// that missed the setting is heard, a side whose push out of STD did not take included (owner,
    /// 2026-10-22: keep both units, say both sides). Null when neither side read.
    /// </summary>
    internal static string? AltimeterSetText(double? captHpa, double? captInch, bool captStd,
                                             double? foHpa, double? foInch, bool foStd)
    {
        string? capt = AltimeterSide(captHpa, captInch, captStd);
        string? fo = AltimeterSide(foHpa, foInch, foStd);
        if (capt == null && fo == null) return null;
        if (capt == fo && !captStd) return $"Both altimeters set: {capt}.";
        return $"Captain altimeter {capt ?? "not read"}. First officer altimeter {fo ?? "not read"}.";
    }

    private static string? AltimeterSide(double? hpa, double? inch, bool std) =>
        std ? "still in STD"
            : hpa != null && inch != null ? FormattableString.Invariant($"{hpa.Value:0}, {inch.Value:0.00}") : null;

    /// <summary>I_FCU_EFISn_QNH reads 1 in QNH and 0 in STD; unread is not STD.</summary>
    private static bool IsStdLight(double? qnhLight) => qnhLight is < 0.5;

    private void ShowFenixBaroWindow(
        SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var window = new Forms.FenixA320.FenixBaroWindow(this, simConnect, announcer);
        window.ShowForm();
    }

    /// <summary>
    /// Adjusts the baro counter by the given delta using atomic RPN read-modify-write.
    /// This avoids an app-side count desyncing after aircraft reload by always reading the
    /// actual sim counter value before modifying. Uniquified (SIM-17): the ±1 verify correction
    /// is the same string as a ±1 set, and MobiFlight drops an identical repeat.
    /// </summary>
    private void AdjustBaroCounter(string counterVar, int delta, SimConnect.SimConnectManager simConnect)
    {
        if (delta == 0) return;

        simConnect.ExecuteCalculatorCodeUnique(CounterStepCode(counterVar, delta));

        Log.Debug("Fenix", $"AdjustBaroCounter: {counterVar} delta={delta}");
    }

    /// <summary>
    /// Adjusts an FCU push/pull knob (S_FCU_SPEED / S_FCU_HEADING / S_FCU_ALTITUDE) by +/-1 using an atomic
    /// RPN read-modify-write, same reasoning as AdjustBaroCounter: the First Officer
    /// (FenixActionExecutor.PushFcuManaged) writes these same L:vars independently of this
    /// panel, so two absolute-counter writers would desync (a stale app-side counter
    /// overwrites the FO's push, producing a swallowed or doubled delta). Reading
    /// the live sim value on every call keeps both writers coherent.
    ///
    /// Sent through <see cref="SimConnect.SimConnectManager.ExecuteCalculatorCodeUnique"/> (SIM-17):
    /// MobiFlight's command channel coalesces two consecutive IDENTICAL calc strings, and a
    /// push/pull is always the same fixed delta (+1/-1). The "{seq} 0 *" prefix must come from the
    /// manager's ONE counter, shared with the First Officer's push: two private counters, each
    /// starting at 0, could build byte-identical consecutive strings (a panel push numbered 1 right
    /// after an FO push numbered 1) and the second push would be dropped.
    /// </summary>
    private void AdjustFcuPushPullCounter(string counterVar, int delta, SimConnect.SimConnectManager simConnect)
    {
        if (delta == 0) return;

        string op = delta > 0 ? $"{delta} +" : $"{Math.Abs(delta)} -";
        simConnect.ExecuteCalculatorCodeUnique($"(L:{counterVar}) {op} (>L:{counterVar})");

        Log.Debug("Fenix", $"AdjustFcuPushPullCounter: {counterVar} delta={delta}");
    }

    private void RequestGearPosition(SimConnect.SimConnectManager simConnectMgr)
    {
        var simConnect = simConnectMgr.SimConnectInstance;
        if (simConnectMgr.IsConnected && simConnect != null)
        {
            try
            {
                var tempDefId = SimConnect.SimConnectManager.DATA_DEFINITIONS.DEF_GEAR_POSITION;
                simConnect.ClearDataDefinition(tempDefId);
                simConnect.AddToDataDefinition(tempDefId,
                    "GEAR HANDLE POSITION", "bool",
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATATYPE.FLOAT64, 0.0f, 0);
                simConnect.RegisterDataDefineStruct<SimConnect.SimConnectManager.SingleValue>(tempDefId);
                simConnect.RequestDataOnSimObject(SimConnect.SimConnectManager.DATA_REQUESTS.REQUEST_GEAR_POSITION,
                    tempDefId, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_OBJECT_ID_USER,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_PERIOD.ONCE,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            }
            catch (Exception ex)
            {
                Log.Debug("Fenix", $"Error requesting gear position: {ex.Message}");
            }
        }
    }

    private void RequestFlapPosition(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (!simConnectMgr.IsConnected) return;

        // Use Fenix LVar S_FC_FLAPS (0-4) instead of generic FLAPS HANDLE INDEX
        // which has a different detent count and doesn't match A320 positions
        double? flapValue = simConnectMgr.GetCachedVariableValue("S_FC_FLAPS");
        if (flapValue == null) return;

        int flapIndex = (int)Math.Round(flapValue.Value);
        string flapDescription = flapIndex switch
        {
            0 => "Flaps up",
            1 => "Flaps 1",
            2 => "Flaps 2",
            3 => "Flaps 3",
            4 => "Flaps full",
            _ => $"Flaps {flapIndex}"
        };
        announcer.AnnounceImmediate(flapDescription);
    }

    private void RequestGrossWeight(SimConnect.SimConnectManager simConnectMgr)
    {
        var simConnect = simConnectMgr.SimConnectInstance;
        if (simConnectMgr.IsConnected && simConnect != null)
        {
            try
            {
                var tempDefId = SimConnect.SimConnectManager.DATA_DEFINITIONS.DEF_GROSS_WEIGHT;
                simConnect.ClearDataDefinition(tempDefId);
                simConnect.AddToDataDefinition(tempDefId,
                    "TOTAL WEIGHT", "pounds",
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATATYPE.FLOAT64, 0.0f, 0);
                simConnect.RegisterDataDefineStruct<SimConnect.SimConnectManager.SingleValue>(tempDefId);
                simConnect.RequestDataOnSimObject(SimConnect.SimConnectManager.DATA_REQUESTS.REQUEST_GROSS_WEIGHT,
                    tempDefId, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_OBJECT_ID_USER,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_PERIOD.ONCE,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            }
            catch (Exception ex)
            {
                Log.Debug("Fenix", $"Error requesting gross weight: {ex.Message}");
            }
        }
    }

    private void RequestGrossWeightKg(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        var simConnect = simConnectMgr.SimConnectInstance;
        if (simConnectMgr.IsConnected && simConnect != null)
        {
            try
            {
                var tempDefId = SimConnect.SimConnectManager.DATA_DEFINITIONS.DEF_GROSS_WEIGHT_KG;
                simConnect.ClearDataDefinition(tempDefId);
                simConnect.AddToDataDefinition(tempDefId,
                    "TOTAL WEIGHT", "pounds",
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATATYPE.FLOAT64, 0.0f, 0);
                simConnect.RegisterDataDefineStruct<SimConnect.SimConnectManager.SingleValue>(tempDefId);
                simConnect.RequestDataOnSimObject(SimConnect.SimConnectManager.DATA_REQUESTS.REQUEST_GROSS_WEIGHT_KG,
                    tempDefId, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_OBJECT_ID_USER,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_PERIOD.ONCE,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
                lastAnnouncer = announcer;
            }
            catch (Exception ex)
            {
                Log.Debug("Fenix", $"Error requesting gross weight kg: {ex.Message}");
            }
        }
    }

    private void RequestFuelQuantityKg(SimConnect.SimConnectManager simConnectMgr, Accessibility.ScreenReaderAnnouncer announcer)
    {
        var simConnect = simConnectMgr.SimConnectInstance;
        if (simConnectMgr.IsConnected && simConnect != null)
        {
            try
            {
                var tempDefId = SimConnect.SimConnectManager.DATA_DEFINITIONS.DEF_FUEL_QUANTITY_KG;
                simConnect.ClearDataDefinition(tempDefId);
                simConnect.AddToDataDefinition(tempDefId,
                    "FUEL TOTAL QUANTITY WEIGHT", "pounds",
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATATYPE.FLOAT64, 0.0f, 0);
                simConnect.RegisterDataDefineStruct<SimConnect.SimConnectManager.SingleValue>(tempDefId);
                simConnect.RequestDataOnSimObject(SimConnect.SimConnectManager.DATA_REQUESTS.REQUEST_FUEL_QUANTITY_KG,
                    tempDefId, Microsoft.FlightSimulator.SimConnect.SimConnect.SIMCONNECT_OBJECT_ID_USER,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_PERIOD.ONCE,
                    Microsoft.FlightSimulator.SimConnect.SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
                lastAnnouncer = announcer;
            }
            catch (Exception ex)
            {
                Log.Debug("Fenix", $"Error requesting fuel quantity kg: {ex.Message}");
            }
        }
    }

    // RequestFuelQuantity moved to BaseAircraftDefinition (byte-identical Fenix/FBW A320
    // pair, now parameterized on the Log.Debug category).

    /// <summary>
    /// Delay (ms) after the initial reset-to-0 before the button is pressed (0 → 1).
    /// Establishes a clean rising edge even if the button was somehow already at 1.
    /// </summary>
    private const int ButtonReleaseGapMs = 200;

    /// <summary>
    /// Default time (ms) a momentary button is held at 1 before being RELEASED back to 0.
    /// Fenix cockpit pushbuttons are momentary: the systems logic latches the effect on the
    /// 0 → 1 rising edge and keeps it in a separate I_* indicator, so releasing to 0 afterwards
    /// is the correct real-cockpit behavior and never loses state (verified live for RMP mode
    /// selects, EFIS filters, and ECAM page selectors — the indicator persists after release).
    /// Leaving a button HELD at 1 (the previous behavior) breaks level-triggered functions such
    /// as the TO CONFIG test, which re-fires against a landing config after touchdown (FWC
    /// phase 9) → a spurious CONFIG / master-warning alarm on rollout.
    /// </summary>
    private const int ButtonPressHoldMs = 200;

    // The ISIS's reset starts its quick realignment only when held: a normal press starts nothing, and a hold of about 3 s
    // started it (measured 2026-11-04, "ATT 10s" for 10 s).
    private const int IsisResetHoldMs = 3000;

    // =========================================================================
    // Universal auto-AP engage (UniversalAutomationService)
    // =========================================================================

    /// <summary>
    /// Engage autopilot 1 through the FCU's own AP1 pushbutton (<c>S_FCU_AP1</c>), the same press
    /// pulse the panel button sends. The base stock <c>AUTOPILOT_ON</c> is not the Fenix's
    /// autopilot, and the service once announced "Autopilot engaged" on it with nothing read back.
    /// AP1 is a TOGGLE, so it is pressed only on a definite OFF (<see cref="AutopilotEngageWaitsForState"/>
    /// keeps the service from pressing on an unread state, and this guard keeps a press off an
    /// autopilot already on).
    /// </summary>
    public override void EngageAutopilot(SimConnect.SimConnectManager simConnect)
    {
        if (IsAutopilotEngaged(simConnect) != false) return;
        ExecuteButtonTransition("S_FCU_AP1", "FCU AP1", simConnect, announcer: null);
    }

    /// <summary>Engaged when either FCU AP light (<c>I_FCU_AP1</c>, <c>I_FCU_AP2</c>, both Continuous)
    /// is lit; off when both read dark; null until both have been read. A cached NaN is unread too,
    /// never dark (FO-18: unread is null, never false), or the toggle was pressed over an autopilot
    /// that may already be on.</summary>
    public override bool? IsAutopilotEngaged(SimConnect.SimConnectManager simConnect)
    {
        double? ap1 = simConnect.GetCachedVariableValue("I_FCU_AP1");
        double? ap2 = simConnect.GetCachedVariableValue("I_FCU_AP2");
        if (ap1 > 0.5 || ap2 > 0.5) return true;
        return ap1 is double a && !double.IsNaN(a) && ap2 is double b && !double.IsNaN(b) ? false : null;
    }

    /// <summary>The AP lights reach the cache with the 1 Hz batch: a retry sooner could land on an
    /// autopilot the previous press already engaged, and the toggle would switch it off.</summary>
    public override int AutopilotEngageRetryIntervalMs => ToggleAutopilotEngageRetryIntervalMs;

    /// <summary>AP1 is a toggle: never pressed on an unread state (the service waits for a reading).</summary>
    public override bool AutopilotEngageWaitsForState => true;

    /// <summary>
    /// Helper method to execute a Fenix momentary-button press (0 → 1 → 0).
    /// Fenix buttons are transition-activated: they trigger on the 0 → 1 rising edge. This method
    /// resets to 0, waits, presses (1), holds briefly, then RELEASES back to 0 so the button does
    /// not stay latched down (which would keep re-triggering level-sensitive functions such as the
    /// TO CONFIG TEST). Edge-triggered buttons keep their latched state after the release; the
    /// release is a no-op for pure momentary actions (ECAM page, keypad, master-warning cancel…).
    /// </summary>
    /// <param name="pressHoldMs">How long to hold the button at 1 before releasing. A level-triggered
    /// test may need a longer hold than the default (TO CONFIG holds
    /// <see cref="FenixTakeoffConfigVerdict.HoldMs"/>).</param>
    /// <param name="confirmPress">Speak "<paramref name="displayName"/> pressed" once as the press is
    /// sent (CORE-7). Only for a button with no readable state: one with a light stays silent, the
    /// light speaks. Pass the panel's DisplayName, the name the reader just spoke.</param>
    private void ExecuteButtonTransition(string varName, string displayName,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer? announcer,
        int pressHoldMs = ButtonPressHoldMs, bool confirmPress = false)
    {
        try
        {
            Log.Debug("Fenix", $"ExecuteButtonTransition START: {displayName} ({varName})");

            // Phase 1: reset to 0 (establishes a clean rising edge if the button was left at 1)
            if (simConnect != null && simConnect.IsConnected)
            {
                Log.Debug("Fenix", $"Setting {varName} = 0 (Release)");
                simConnect.SetLVar(varName, 0);
            }

            // Phase 2: press (0 → 1) after the release gap
            var pressTimer = new System.Windows.Forms.Timer();
            pressTimer.Interval = ButtonReleaseGapMs;
            pressTimer.Tick += (sender, e) =>
            {
                pressTimer.Stop();
                pressTimer.Dispose();

                try
                {
                    if (simConnect != null && simConnect.IsConnected)
                    {
                        Log.Debug("Fenix", $"Setting {varName} = 1 (Press)");
                        simConnect.SetLVar(varName, 1);
                        if (confirmPress) announcer?.Announce($"{displayName} pressed");
                    }

                    // Phase 3: release (1 → 0) after the hold, so the button does not stay latched down.
                    // This is the fix for the stuck-at-1 bug (spurious TO CONFIG warning after landing).
                    var releaseTimer = new System.Windows.Forms.Timer();
                    releaseTimer.Interval = pressHoldMs > 0 ? pressHoldMs : 1;
                    releaseTimer.Tick += (s2, e2) =>
                    {
                        releaseTimer.Stop();
                        releaseTimer.Dispose();

                        try
                        {
                            if (simConnect != null && simConnect.IsConnected)
                            {
                                Log.Debug("Fenix", $"Setting {varName} = 0 (Release after hold)");
                                simConnect.SetLVar(varName, 0);
                                Log.Debug("Fenix", $"ExecuteButtonTransition COMPLETE: {displayName}");
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Debug("Fenix", $"Error in {displayName} transition (release phase): {ex.Message}");
                        }
                    };
                    releaseTimer.Start();
                }
                catch (Exception ex)
                {
                    Log.Debug("Fenix", $"Error in {displayName} transition (press phase): {ex.Message}");
                }
            };
            pressTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error in {displayName} transition (first phase): {ex.Message}");
            announcer?.Announce($"Error pressing {displayName}");
        }
    }

    /// <summary>
    /// The panel's ECAM TO CONFIG test: presses the button (held <c>HoldMs</c>, then released), and
    /// speaks the shared <see cref="FenixTakeoffConfigVerdict"/> watch's verdict,
    /// the same words the First Officer says. The watch reads fresh on-request twins of the button
    /// and the two captain master lights, because v3 delays the master warning after the press and
    /// a cached read said "normal" over a bad config. The button's 0 is written at once, so the
    /// watch's first read sees it released before the press lands 200 ms later. Fail-safe: any lit
    /// master light is "check", an unread one never "normal".
    /// </summary>
    private async Task RunTakeoffConfigTestAsync(SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer? announcer)
    {
        try
        {
            ExecuteButtonTransition(FenixTakeoffConfigVerdict.ButtonKey, "ECAM TO CONFIG",
                simConnect, announcer, pressHoldMs: FenixTakeoffConfigVerdict.HoldMs);
            // ReadFreshAsync returns null on a timeout or disconnect; a throw is made null too, so
            // the watch (which has no try/catch around reads) always reaches a verdict.
            // A switch away stops the watch at its next read: its verdict would not be spoken.
            using var cancelWatch = new CancellationTokenSource();
            string verdict = await FenixTakeoffConfigVerdict.WatchAsync(
                async k =>
                {
                    if (_switchedAway)
                    {
                        cancelWatch.Cancel();
                        return null;
                    }
                    try { return await simConnect.ReadFreshAsync(k, FenixTakeoffConfigVerdict.ReadTimeoutMs); }
                    catch (Exception) { return null; }
                },
                FenixTakeoffConfigVerdict.PanelPressWait, cancelWatch.Token);
            // Not over the next aircraft: a switch during the 2-5 s watch drops the verdict.
            if (simConnect.IsConnected && !_switchedAway) announcer?.AnnounceImmediate(verdict);
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"RunTakeoffConfigTestAsync error: {ex.Message}");
        }
    }

    /// <summary>
    /// Moves a spring-loaded three-position switch (v3 model <c>Switch_3Position_Hold</c>: a written
    /// end stays held) to <paramref name="position"/>, then back to the middle (1) after
    /// <see cref="ButtonPressHoldMs"/>, as the real switch springs back when let go. Picking the
    /// middle writes it and nothing more. After the return, one forced read re-syncs the open combo
    /// to the middle ([MD11-27] pattern): WinForms ignores a same-index pick, so a combo left on the
    /// picked end committed nothing on a second step the same way. <paramref name="lvar"/> is also the
    /// panel's var key (every caller's key is its L:var name). Writes only while connected, through
    /// the same one-shot WinForms timer idiom as <see cref="ExecuteButtonTransition"/>.
    /// </summary>
    private void PulseSpringSwitch(string lvar, double position, SimConnect.SimConnectManager simConnect)
    {
        try
        {
            if (simConnect == null || !simConnect.IsConnected) return;

            Log.Debug("Fenix", $"PulseSpringSwitch: {lvar} = {position.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            simConnect.SetLVar(lvar, position);
            if (position == 1) return;

            // Return to the middle after the hold
            var returnTimer = new System.Windows.Forms.Timer();
            returnTimer.Interval = ButtonPressHoldMs;
            returnTimer.Tick += async (sender, e) =>
            {
                returnTimer.Stop();
                returnTimer.Dispose();

                try
                {
                    if (simConnect != null && simConnect.IsConnected)
                    {
                        Log.Debug("Fenix", $"PulseSpringSwitch: {lvar} = 1 (return to middle)");
                        simConnect.SetLVar(lvar, 1);
                        // Read after a gap, so the read is not answered before the write lands.
                        await Task.Delay(ButtonReleaseGapMs);
                        if (simConnect.IsConnected) simConnect.RequestVariable(lvar, forceUpdate: true);
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug("Fenix", $"Error in {lvar} spring switch (return phase): {ex.Message}");
                }
            };
            returnTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error in {lvar} spring switch (first phase): {ex.Message}");
        }
    }

    // How long the cockpit door / jumpseat interlock waits for a fresh read of the other control.
    private const int CockpitDoorInterlockReadTimeoutMs = 1000;

    // The pilot's picks of the door and the jumpseat (UI thread only), see WriteUnlessBlockedAsync.
    private readonly FenixA320CockpitDoor.Picks _cockpitDoorPicks = new();

    /// <summary>
    /// Writes the cockpit door or the jumpseat unless the other one blocks it (<see cref="FenixA320CockpitDoor"/>).
    /// The other is read where that is quick: the jumpseat (on request) answers a fresh read within a frame;
    /// the door rides the 1 s batch, so its cache (at most a batch old) is read rather than waiting for the
    /// next batch; an unread value never refuses. A newer pick of the same control made while this one waited
    /// wins: this write and its refusal are dropped. A refusal speaks why (a validation message, CORE-7) and
    /// forces a read of the refused control so its open combo goes back to what the sim shows; that read-back
    /// is not spoken (the door's monitor sees an unchanged value; the on-request jumpseat is never announced).
    /// Runs on the UI thread: every await resumes
    /// there (no ConfigureAwait(false)).
    /// </summary>
    private async Task WriteUnlessBlockedAsync(string varKey, double value, int pick, string blockingKey,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer)
    {
        try
        {
            if (simConnect == null || !simConnect.IsConnected) return;

            double? blocking = null;
            if (simConnect.SupportsFreshReads(blockingKey))
            {
                try { blocking = await simConnect.ReadFreshAsync(blockingKey, CockpitDoorInterlockReadTimeoutMs); }
                catch (Exception ex) { Log.Debug("Fenix", $"Interlock read of {blockingKey} failed: {ex.Message}"); }
            }
            blocking ??= simConnect.GetCachedVariableValue(blockingKey);

            if (!_cockpitDoorPicks.IsLatest(varKey, pick)) return;   // the pilot has picked again meanwhile

            string? refusal = FenixA320CockpitDoor.Refusal(varKey, value, blocking);
            if (refusal == null)
            {
                if (simConnect.IsConnected) simConnect.SetLVar(varKey, value);
                return;
            }

            Log.Debug("Fenix", $"{varKey} refused: {blockingKey} is set");
            announcer.AnnounceImmediate(refusal);
            if (simConnect.IsConnected) simConnect.RequestVariable(varKey, forceUpdate: true);
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error setting {varKey}: {ex.Message}");
        }
    }

    /// <summary>
    /// The RPN that steps a Fenix knob or push/pull counter by <paramref name="steps"/> from the
    /// sim's OWN value: <c>(L:lvar) n + (>L:lvar)</c>, or <c>n -</c> for a negative step. The cockpit
    /// counts every click on the same L:var (measured 2026-10-21: <c>E_FCU_SPEED</c> at 3 after three
    /// clicks), and the Fenix acts on the difference, so an app-side count written as an absolute
    /// value moved the knob by the wrong amount after any cockpit click or app restart. Send it with
    /// <see cref="SimConnect.SimConnectManager.ExecuteCalculatorCodeUnique"/> (SIM-17): a repeated
    /// step is the same string. Invariant digits (VAR-5): sv-SE writes a minus as U+2212.
    /// </summary>
    internal static string CounterStepCode(string lvar, int steps) =>
        FormattableString.Invariant($"(L:{lvar}) {Math.Abs(steps)} {(steps < 0 ? "-" : "+")} (>L:{lvar})");

    /// <summary>
    /// Steps a knob counter (FCU, EFIS baro, ISIS baro) up one click, from the sim's own value.
    /// </summary>
    private void IncrementCounter(string varName, SimConnect.SimConnectManager simConnect)
    {
        try
        {
            Log.Debug("Fenix", $"IncrementCounter: {varName} +1");

            if (simConnect != null && simConnect.IsConnected)
            {
                simConnect.ExecuteCalculatorCodeUnique(CounterStepCode(varName, 1));
            }
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error incrementing counter {varName}: {ex.Message}");
        }
    }

    /// <summary>
    /// Steps a knob counter (FCU, EFIS baro, ISIS baro) down one click, from the sim's own value.
    /// </summary>
    private void DecrementCounter(string varName, SimConnect.SimConnectManager simConnect)
    {
        try
        {
            Log.Debug("Fenix", $"DecrementCounter: {varName} -1");

            if (simConnect != null && simConnect.IsConnected)
            {
                simConnect.ExecuteCalculatorCodeUnique(CounterStepCode(varName, -1));
            }
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error decrementing counter {varName}: {ex.Message}");
        }
    }

    /// <summary>
    /// Jumps a counter variable by the given number of steps in a single calculator write,
    /// instead of incrementing one-by-one with delays. The Fenix WASM module detects
    /// the counter delta each sim frame and processes all steps at once. With the Fenix's encoder
    /// acceleration on it multiplies a large or quick jump, so the typed FCU sets write through
    /// <see cref="FenixA320FcuKnobSet.RunAsync"/>, never one unchecked jump ([FNX-20]).
    /// </summary>
    private void JumpCounter(string varName, int steps, SimConnect.SimConnectManager simConnect)
    {
        if (steps == 0) return;

        try
        {
            Log.Debug("Fenix", $"JumpCounter: {varName} by {steps}");

            if (simConnect != null && simConnect.IsConnected)
            {
                simConnect.ExecuteCalculatorCodeUnique(CounterStepCode(varName, steps));
            }
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error jumping counter {varName}: {ex.Message}");
        }
    }

    // The typed FCU sets in progress, one turn per knob ([FNX-20]); closed by OnSwitchedAway.
    private readonly FenixA320FcuKnobSet.Turns _fcuSetTurns = new();

    /// <summary>For the tests: the typed FCU sets' turns, whose running sets ProcessSimVarUpdate filters by.</summary>
    internal FenixA320FcuKnobSet.Turns FcuSetTurns => _fcuSetTurns;

    // The Fenix's Encoder Acceleration option, read once per short while for the typed FCU sets ([FNX-20]).
    private Services.FenixEncoderAcceleration? _encoderAcceleration;

    private Services.FenixEncoderAcceleration EncoderAcceleration =>
        _encoderAcceleration ??= new Services.FenixEncoderAcceleration(
            ct => DataService.GetSettingsAsync(ct), () => Environment.TickCount64);

    /// <summary>
    /// True, once said, when a typed FCU or altimeter set cannot land: its knobs turn only through the calculator
    /// ([FNX-5]), and the probe has concluded that nothing lands there ([SIM-8], <c>CalcWriteCanLand</c>). Asked
    /// before the set's FIRST write, the altitude scale and the baro mode included, so a refused set changes
    /// nothing. A probe false negative refuses too: the same trade as the MD-11 and the 757 ([FNX-20]).
    /// </summary>
    private static bool RefusedWithoutModule(string what, double target,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (simConnect.CalcWriteCanLand) return false;
        Log.Warn("Fenix", FormattableString.Invariant($"{what} set to {target} refused: calc path not available (no MobiFlight WASM module)"));
        announcer.AnnounceImmediate(FenixA320FcuKnobSet.NoModule(what));
        return true;
    }

    /// <summary>
    /// A typed FCU set ([FNX-20]): turns <paramref name="knob"/> to <paramref name="target"/> as a closed loop
    /// (<see cref="FenixA320FcuKnobSet.RunAsync"/>), at most 20 counts a write with the Fenix's encoder
    /// acceleration on or unread, one write of the whole difference with it off, each write read back before
    /// the next. A newer set of the same knob, an aircraft switch or a disconnect ends it silently. Success is
    /// silent ([CORE-7]): while it runs, the knob's own value announcements of the steps it passes through are
    /// consumed (<see cref="FenixA320FcuKnobSet.Turns.Swallows"/>), the target still speaks; a miss is said once
    /// ("Altitude set to 7100, not 7000."), with the value announcements quiet for a second after it. Runs on
    /// the UI thread: the awaits keep its context, so the writes stay there. Returns how the set ended, or
    /// null when it failed.
    /// </summary>
    private async Task<FenixFcuSetEnd?> SetFcuKnobAsync(FenixFcuKnob knob, double target,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (RefusedWithoutModule(knob.Name, target, simConnect, announcer)) return null;

        int turn = _fcuSetTurns.Begin(knob, target);
        bool StillWanted() => _fcuSetTurns.IsLatest(knob.CounterVar, turn) && simConnect.IsConnected;
        try
        {
            bool? acceleration = await EncoderAcceleration.ReadAsync();
            if (!StillWanted()) return FenixFcuSetEnd.Superseded;

            var io = new FenixFcuKnobIo
            {
                Write = counts =>
                {
                    JumpCounter(knob.CounterVar, counts, simConnect);
                    _fcuSetTurns.Wrote(knob.CounterVar, Environment.TickCount64);
                },
                Read = () => ReadFcuKnobAsync(knob, simConnect),
                Delay = ms => Task.Delay(ms),
                NowMs = () => Environment.TickCount64,
                StillWanted = StillWanted,
            };
            FenixFcuSetResult result = await FenixA320FcuKnobSet.RunAsync(
                knob, target, acceleration, _fcuSetTurns.LastWriteMs(knob.CounterVar), io);

            string accelerationText = acceleration switch { true => "on", false => "off", null => "unread" };
            Log.Debug("Fenix", FormattableString.Invariant(
                $"{knob.Name} set to {target}: {result.End}, read {result.Value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "nothing"}, {result.Writes} writes in {result.ElapsedMs} ms, encoder acceleration {accelerationText}"));

            // Finished before the sentence, so the quiet after a miss covers the value's next delivery.
            _fcuSetTurns.Finish(knob.CounterVar, turn, result.End, Environment.TickCount64);
            if (!StillWanted()) return FenixFcuSetEnd.Superseded;
            // While the probe is still running, a first write that moved nothing is said as the module's.
            string? text = FenixA320FcuKnobSet.Spoken(knob, result, target, simConnect.CalcPathVerified);
            if (text != null) announcer.AnnounceImmediate(text);
            return result.End;
        }
        catch (Exception ex)
        {
            Log.Error("Fenix", $"{knob.Name} set failed: {ex.GetType().Name}: {ex.Message}", ex);
            return null;
        }
        finally
        {
            // Ends the turn on every other way out (no-op when already finished or a newer set owns the knob).
            _fcuSetTurns.Finish(knob.CounterVar, turn, FenixFcuSetEnd.Superseded, Environment.TickCount64);
        }
    }

    /// <summary>
    /// One fresh read of a knob through its on-request twin ([A320-41]), answered within a frame, never the
    /// once-a-second original's cache, which can predate the last write. The V/S reads its dashes flag beside
    /// it. A twin that answers no pending readout is consumed silently by ProcessSimVarUpdate.
    /// </summary>
    private static async Task<FenixFcuReading> ReadFcuKnobAsync(FenixFcuKnob knob, SimConnect.SimConnectManager simConnect)
    {
        async Task<double?> Fresh(string key)
        {
            try { return await simConnect.ReadFreshAsync(key, FenixA320FcuKnobSet.ReadTimeoutMs); }
            catch (Exception ex)
            {
                Log.Debug("Fenix", $"Fresh read of {key} failed: {ex.Message}");
                return null;
            }
        }

        Task<double?> value = Fresh(knob.ReadoutVar);
        if (knob.DashedReadoutVar is not string dashedKey) return new FenixFcuReading(await value);
        Task<double?> dashed = Fresh(dashedKey);
        return new FenixFcuReading(await value, FcuVsIsSilenced(await dashed));
    }

    /// <summary>
    /// Sets FCU heading value by calculating delta and sending counter increments.
    /// Uses shortest path with wraparound logic (340° → 20° = 40 increments).
    /// </summary>
    public async System.Threading.Tasks.Task SetFCUHeading(
        int targetHeading,
        SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator");
            return;
        }

        // Read current heading from cached continuous monitoring
        double? currentValue = simConnect.GetCachedVariableValue("N_FCU_HEADING");
        if (currentValue == null)
        {
            announcer.AnnounceImmediate("Unable to read current heading");
            return;
        }

        int currentHeading = (int)currentValue.Value;
        int delta = FenixA320FcuKnobSet.HeadingDelta(currentHeading, targetHeading);

        // The cache can show a step of a set still turning the knob: then the new set takes over and reads fresh.
        if (delta == 0 && !_fcuSetTurns.IsRunning(FenixFcuKnob.Heading.CounterVar))
        {
            announcer.AnnounceImmediate(FenixA320FcuKnobSet.AlreadyAt("heading", targetHeading));
            return;
        }

        // No announcement - screen reader already announced the user's input

        // A closed loop from the knob's fresh value, the short way round ([FNX-20])
        await SetFcuKnobAsync(FenixFcuKnob.Heading, targetHeading, simConnect, announcer);
    }

    /// <summary>
    /// Sets FCU altitude value using 100ft mode only for reliability.
    /// Always forces 100ft mode to avoid rounding issues with 1000ft mode.
    /// </summary>
    public async System.Threading.Tasks.Task SetFCUAltitude(
        int targetAltitude,
        SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer announcer,
        int userPreferredScaleMode)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator");
            return;
        }

        // Validate altitude is in 100ft increments
        if (targetAltitude % 100 != 0)
        {
            targetAltitude = (targetAltitude / 100) * 100;
            announcer.Announce($"Rounding to {targetAltitude} feet");
        }

        // Read current altitude from cached continuous monitoring
        double? currentValue = simConnect.GetCachedVariableValue("N_FCU_ALTITUDE");
        if (currentValue == null)
        {
            announcer.AnnounceImmediate("Unable to read current altitude");
            return;
        }

        int currentAltitude = (int)currentValue.Value;
        int totalDelta = targetAltitude - currentAltitude;

        // The cache can show a step of a set still turning the knob: then the new set takes over and reads fresh.
        if (totalDelta == 0 && !_fcuSetTurns.IsRunning(FenixFcuKnob.Altitude.CounterVar))
        {
            announcer.AnnounceImmediate(FenixA320FcuKnobSet.AlreadyAt("altitude", targetAltitude));
            return;
        }

        // No announcement - screen reader already announced the user's input

        // Refused before the scale write: that write lands without the module, so a refused set would
        // otherwise leave the FCU on 100 ft steps.
        if (RefusedWithoutModule(FenixFcuKnob.Altitude.Name, targetAltitude, simConnect, announcer)) return;

        // ALWAYS use 100ft mode to avoid rounding issues with 1000ft mode
        // (In 1000ft mode, increments round to nearest thousand instead of adding 1000)
        simConnect.SetLVar("S_FCU_ALTITUDE_SCALE", 0);  // Force 100ft mode
        await System.Threading.Tasks.Task.Delay(100);  // Wait for mode to activate

        // A closed loop from the knob's fresh value, one click = 100 ft in 100 ft mode ([FNX-20])
        FenixFcuSetEnd? end = await SetFcuKnobAsync(FenixFcuKnob.Altitude, targetAltitude, simConnect, announcer);

        // Restore user's preferred mode, unless a newer set, an aircraft switch or a disconnect took over: the
        // newer set needs 100 ft mode, and the aircraft may not be the Fenix any more.
        if (end != FenixFcuSetEnd.Superseded)
            simConnect.SetLVar("S_FCU_ALTITUDE_SCALE", userPreferredScaleMode);
    }

    /// <summary>
    /// Sets FCU speed value by calculating delta and sending counter increments.
    /// </summary>
    public async System.Threading.Tasks.Task SetFCUSpeed(
        int targetSpeed,
        SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator");
            return;
        }

        // Read current speed from cached continuous monitoring
        double? currentValue = simConnect.GetCachedVariableValue("N_FCU_SPEED");
        if (currentValue == null)
        {
            announcer.AnnounceImmediate("Unable to read current speed");
            return;
        }

        int currentSpeed = (int)currentValue.Value;
        int delta = targetSpeed - currentSpeed;

        // The cache can show a step of a set still turning the knob: then the new set takes over and reads fresh.
        if (delta == 0 && !_fcuSetTurns.IsRunning(FenixFcuKnob.Speed.CounterVar))
        {
            announcer.AnnounceImmediate(FenixA320FcuKnobSet.AlreadyAt("speed", targetSpeed));
            return;
        }

        // No announcement - screen reader already announced the user's input

        // A closed loop from the knob's fresh value, one click = 1 knot or Mach 0.01 ([FNX-20])
        await SetFcuKnobAsync(FenixFcuKnob.Speed, targetSpeed, simConnect, announcer);
    }

    /// <summary>
    /// Sets FCU vertical speed value by calculating delta and sending counter increments.
    /// </summary>
    public async System.Threading.Tasks.Task SetFCUVS(
        int targetVS,
        SimConnect.SimConnectManager simConnect,
        Accessibility.ScreenReaderAnnouncer announcer)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator");
            return;
        }

        // Read current VS from cached continuous monitoring
        double? currentValue = simConnect.GetCachedVariableValue("N_FCU_VS");
        if (currentValue == null)
        {
            announcer.AnnounceImmediate("Unable to read current vertical speed");
            return;
        }

        // The knob moves in 100 fpm clicks: a typed value off that grid goes to the click toward zero, as the
        // old step count (delta / 100) did. While the window is dashed the cache holds the live V/S.
        targetVS = targetVS / 100 * 100;
        int currentVS = (int)currentValue.Value;
        int delta = targetVS - currentVS;

        // The cache can show a step of a set still turning the knob: then the new set takes over and reads fresh.
        if (delta == 0 && !_fcuSetTurns.IsRunning(FenixFcuKnob.VerticalSpeed.CounterVar))
        {
            announcer.AnnounceImmediate(FenixA320FcuKnobSet.AlreadyAt("vertical speed", targetVS));
            return;
        }

        // No announcement - screen reader already announced the user's input

        // A closed loop from the knob's fresh value; a dashed window is aimed from the live V/S once ([FNX-20])
        await SetFcuKnobAsync(FenixFcuKnob.VerticalSpeed, targetVS, simConnect, announcer);
    }

    /// <summary>
    /// Helper method for rudder trim momentary buttons.
    /// Sends the trim direction value, waits, then returns to center (1).
    /// </summary>
    /// <param name="trimValue">The trim direction: 0 = left, 2 = right</param>
    private void ExecuteRudderTrimTransition(int trimValue, string displayName,
        SimConnect.SimConnectManager simConnect, Accessibility.ScreenReaderAnnouncer announcer)
    {
        try
        {
            // Set trim direction (0 = left, 2 = right)
            if (simConnect != null && simConnect.IsConnected)
            {
                simConnect.SetLVar("S_FC_RUDDER_TRIM", trimValue);
            }

            // Set up timer to return to center (1) after delay
            var transitionTimer = new System.Windows.Forms.Timer();
            transitionTimer.Interval = 200;
            transitionTimer.Tick += (sender, e) =>
            {
                transitionTimer.Stop();
                transitionTimer.Dispose();

                try
                {
                    // Return to center position
                    if (simConnect != null && simConnect.IsConnected)
                    {
                        simConnect.SetLVar("S_FC_RUDDER_TRIM", 1);
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug("Fenix", $"Error in {displayName} transition (second phase): {ex.Message}");
                }
            };
            transitionTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Debug("Fenix", $"Error in {displayName} transition (first phase): {ex.Message}");
            announcer.Announce($"Error executing {displayName}");
        }
    }
    /// <summary>
    /// The five AI display reads, on v3's measured instrument views; the standby prompt follows
    /// the fitted standby (FenixA320DisplayReads).
    /// </summary>
    protected override IReadOnlyList<AiDisplayRead> DisplayReads => FenixA320DisplayReads.For(Variant);


    /// <summary>
    /// Handle hotkey actions for Fenix A320 (including AI display reading).
    /// </summary>
    public override bool HandleHotkeyAction(HotkeyAction action,
                                           SimConnect.SimConnectManager simConnect,
                                           ScreenReaderAnnouncer announcer,
                                           System.Windows.Forms.Form parentForm,
                                           HotkeyManager hotkeyManager)
    {
        // Ctrl+Shift+F (input mode): the Fenix windows list (FenixA320Definition.Hooks.cs).
        if (action == HotkeyAction.ShowAircraftWindows)
        {
            ShowFenixWindows(simConnect, announcer, parentForm, hotkeyManager);
            return true;
        }

        // The Fenix display channel's key dispatch, asked first for any key (FenixA320Definition.DisplayChannel.cs): a
        // channel key goes to the seam of the feature that owns it. With no seam implemented, or the seam leaving the
        // key unhandled (its display not trusted) or throwing, the key does what it did before: a display key gives its
        // AI read, ShowDCDU reaches MainForm's sentence, and the others do nothing.
        bool channelHandled = false;
        TryChannelDisplayRead(action,
            new ChannelKeyContext(simConnect, announcer, parentForm, hotkeyManager, _displayChannelMonitor),
            ref channelHandled);
        if (channelHandled) return true;

        // Handle display reading actions
        switch (action)
        {
            // Alt+P / Alt+N / Alt+E / Alt+S / Alt+I are dispatched from FenixA320DisplayReads by
            // the base, on measured views.

            // FCU knob push/pull actions (use atomic RPN, not button transitions)
            case HotkeyAction.FCUHeadingPush:
                AdjustFcuPushPullCounter("S_FCU_HEADING", -1, simConnect);
                return true;

            case HotkeyAction.FCUHeadingPull:
                AdjustFcuPushPullCounter("S_FCU_HEADING", 1, simConnect);
                return true;

            case HotkeyAction.FCUAltitudePush:
                AdjustFcuPushPullCounter("S_FCU_ALTITUDE", -1, simConnect);
                return true;

            case HotkeyAction.FCUAltitudePull:
                AdjustFcuPushPullCounter("S_FCU_ALTITUDE", 1, simConnect);
                return true;

            case HotkeyAction.FCUSpeedPush:
                AdjustFcuPushPullCounter("S_FCU_SPEED", -1, simConnect);
                return true;

            case HotkeyAction.FCUSpeedPull:
                AdjustFcuPushPullCounter("S_FCU_SPEED", 1, simConnect);
                return true;

            case HotkeyAction.FCUVSPush:
                DecrementCounter("S_FCU_VERTICAL_SPEED", simConnect);
                return true;

            case HotkeyAction.FCUVSPull:
                IncrementCounter("S_FCU_VERTICAL_SPEED", simConnect);
                return true;

            // FCU value readouts (Shift+H, Shift+S, Shift+A, Shift+V in output mode)
            case HotkeyAction.ReadHeading:
                RequestFCUHeadingWithStatus(simConnect, announcer);
                return true;

            case HotkeyAction.ReadSpeed:
                RequestFCUSpeedWithStatus(simConnect, announcer);
                return true;

            case HotkeyAction.ReadAltitude:
                RequestFCUAltitudeWithStatus(simConnect, announcer);
                return true;

            case HotkeyAction.ReadFCUVerticalSpeedFPA:
                RequestFCUVerticalSpeedWithStatus(simConnect, announcer);
                return true;

            case HotkeyAction.ReadFuelQuantity:
                RequestFuelQuantity(simConnect, "Fenix");
                return true;

            // Fenix has no waypoint info feature — W key repurposed for gross weight (lbs)
            case HotkeyAction.ReadWaypointInfo:
                RequestGrossWeight(simConnect);
                return true;

            case HotkeyAction.ReadGrossWeightKg:
                RequestGrossWeightKg(simConnect, announcer);
                return true;

            case HotkeyAction.ReadFuelInfo:
                RequestFuelQuantityKg(simConnect, announcer);
                return true;

            case HotkeyAction.ReadFlaps:
                RequestFlapPosition(simConnect, announcer);
                return true;

            case HotkeyAction.ReadGear:
                RequestGearPosition(simConnect);
                return true;

            case HotkeyAction.ReadAltimeter:
                RequestAltimeter(simConnect, announcer);
                return true;

            // FCU set windows (Ctrl+H, Ctrl+S, Ctrl+A, Ctrl+V, Ctrl+P in input mode)
            case HotkeyAction.FCUSetHeading:
                hotkeyManager.ExitInputHotkeyMode();
                ShowFenixHeadingWindow(simConnect, announcer, parentForm);
                return true;

            case HotkeyAction.FCUSetSpeed:
                hotkeyManager.ExitInputHotkeyMode();
                ShowFenixSpeedWindow(simConnect, announcer, parentForm);
                return true;

            case HotkeyAction.FCUSetAltitude:
                hotkeyManager.ExitInputHotkeyMode();
                ShowFenixAltitudeWindow(simConnect, announcer, parentForm);
                return true;

            case HotkeyAction.FCUSetVS:
                hotkeyManager.ExitInputHotkeyMode();
                ShowFenixVSWindow(simConnect, announcer, parentForm);
                return true;

            case HotkeyAction.FCUSetAutopilot:
                hotkeyManager.ExitInputHotkeyMode();
                ShowFenixAutopilotWindow(simConnect, announcer, parentForm);
                return true;

            case HotkeyAction.FCUSetBaro:
                hotkeyManager.ExitInputHotkeyMode();
                ShowFenixBaroWindow(simConnect, announcer, parentForm);
                return true;

            case HotkeyAction.MonitorManager:
                hotkeyManager.ExitOutputHotkeyMode();
                if (parentForm is MainForm mf)
                {
                    mf.ShowFenixMonitorManagerDialog();
                }
                return true;

            default:
                // Let base class handle other actions
                return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
        }
    }

    /// <summary>
    /// Public wrapper for HandleUIVariableSet to be called from Fenix FCU windows.
    /// </summary>
    public bool SetFCUVariable(string varKey, double value,
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        return HandleUIVariableSet(varKey, value, null!, simConnect, announcer);
    }

    /// <summary>
    /// Shows the Fenix A320 Altitude window with altitude controls.
    /// </summary>
    private void ShowFenixAltitudeWindow(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var window = new Forms.FenixA320.FenixAltitudeWindow(this, simConnect, announcer);
        window.ShowForm();
    }

    /// <summary>
    /// Shows the Fenix A320 Heading window with heading controls.
    /// </summary>
    private void ShowFenixHeadingWindow(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var window = new Forms.FenixA320.FenixHeadingWindow(this, simConnect, announcer);
        window.ShowForm();
    }

    /// <summary>
    /// Shows the Fenix A320 Speed window with speed controls.
    /// </summary>
    private void ShowFenixSpeedWindow(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var window = new Forms.FenixA320.FenixSpeedWindow(this, simConnect, announcer);
        window.ShowForm();
    }

    /// <summary>
    /// Shows the Fenix A320 Vertical Speed window with V/S controls.
    /// </summary>
    private void ShowFenixVSWindow(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var window = new Forms.FenixA320.FenixVSWindow(this, simConnect, announcer);
        window.ShowForm();
    }

    /// <summary>
    /// Shows the Fenix A320 Autopilot window with autopilot controls.
    /// </summary>
    private void ShowFenixAutopilotWindow(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        System.Windows.Forms.Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var window = new Forms.FenixA320.FenixAutopilotWindow(this, simConnect, announcer);
        window.ShowForm();
    }
}
