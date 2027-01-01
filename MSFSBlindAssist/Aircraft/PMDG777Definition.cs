using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Aircraft definition scaffold for the PMDG 777.
/// Panel structure and event ID dictionary are defined here.
/// Variables and panel controls will be populated in subsequent tasks.
/// </summary>
public partial class PMDG777Definition : BaseAircraftDefinition, IPMDGAircraft
{
    public override string AircraftName => "PMDG 777";
    // One spelling, shared with the speed-brake callout's Ctrl+M lookup (DefAnnounceMuteSets).
    private const string Code = "PMDG_777";
    public override string AircraftCode => Code;

    public bool HasEFBSupport => true;

    // Cached set of RenderAsButton keys that are NOT annunciators.
    // Used in ProcessSimVarUpdate to suppress raw value announcements
    // without re-allocating GetVariables() on every call.
    private HashSet<string>? _suppressedButtonKeys;

    private HashSet<string> SuppressedButtonKeys =>
        _suppressedButtonKeys ??= BuildSuppressedButtonKeys();

    // BuildSuppressedButtonKeys moved to BaseAircraftDefinition (byte-identical PMDG 737/777 pair).

    // PMDG 777 MCP uses increment/decrement selectors for speed/heading/altitude/VS
    public override FCUControlType GetAltitudeControlType() => FCUControlType.SetValue;
    public override FCUControlType GetHeadingControlType() => FCUControlType.SetValue;
    public override FCUControlType GetSpeedControlType() => FCUControlType.SetValue;
    public override FCUControlType GetVerticalSpeedControlType() => FCUControlType.SetValue;

    // Heavy widebody. The rate caps are the measured ones every airliner has (2.5 and 3;
    // VisualGuidanceToneRateTests): the pitch 2.0 that stood here, for a slower pitch
    // authority, was never measured and changed nothing to hear (2026-11-09). The glideslope bias and the flare height were measured against the PMDG 777's
    // coupled ILS autoland; the wheel offset is read from its file:
    // - GlideslopeAltitudeBiasFt = 80: a correctly-flown glideslope reads near-zero on VG (the
    //   first uncorrected run measured ~80 ft high; corrected residual is ±10 ft, acceptable).
    // - FlareAltitudeBiasFt = 16: read from the 777-300ER's flight_model.cfg (2026-11-09): the
    //   main wheels hang 15.8 ft below the datum at 3° of pitch (15.1 level, 16.3 at 5°). The
    //   -200 variants and the freighter were not read, and no recorded landing has confirmed
    //   it yet (the recording's last height before the stop is this number). It was 40, chased
    //   over three in-sim runs that do not agree: bias 0 with the cue at 30 ft fired at RA 10
    //   (an offset of 20), bias 20 at 30 ft fired at RA 20 (30), bias 30 at 40 ft fired at
    //   RA 30 (40). With 40 the flare and its calls came about 2 s early at 700 fpm, and the
    //   flare reached its touchdown rate with the wheels 24 ft up.
    // - FlareTriggerWheelHeightFt = 40: the PMDG 777 autoland begins its flare at ~40 ft RA;
    //   timing VG's cue to match lets a hand-flying pilot mirror the autoland. Since visual
    //   guidance stage 6 it is the backstop: the flare starts about 4.3 s before touchdown or
    //   here, whichever comes first, and eases the descent rate instead of asking a fixed pitch.
    // - The pitch tone covers the default 6° (50 Hz/°), as on every aircraft
    //   (VisualGuidanceToneSoundTests; the owner, 2026-11-09, until the tones themselves are
    //   redesigned). It was 10° here (30 Hz/°) from May 2026: 6° was found too dissonant at the
    //   ±0.1° pitch errors a stabilized approach produces. Worth weighing in that redesign.
    public override VisualGuidanceProfile GetVisualGuidanceProfile() => new()
    {
        MaxPitchRateDegPerSec     = 2.5,
        MaxBankRateDegPerSec      = 3.0,
        GlideslopeAltitudeBiasFt  = 80.0,
        FlareAltitudeBiasFt       = 16.0,
        FlareTriggerWheelHeightFt = 40.0
    };

    // Waypoint Flight Director: heavy widebody — gentler roll gain + longer rate-lead to avoid
    // overshoot, larger capture radius (covers ~0.8 NM in ~16 s at cruise/descent speeds),
    // higher low-speed floor (it taxis/flies slow above 40 kt where ground track is noisy).
    // Best-effort class defaults; calibrate in-sim.
    public override WaypointFlightDirectorProfile GetWaypointFlightDirectorProfile() => new()
    {
        // MEASURED off the aeroplane, 2026-09 (four AP-flown HDG SEL turns, PMDG 777 at 4000 ft:
        // 90° right and 90° left at 180 kt, then right and left at 280 kt). Sampled bank + magnetic
        // heading at 4 Hz over SimConnect and fitted against remaining heading error.
        //
        // The AFDS is a PURE PROPORTIONAL law. Three usable rollouts fitted 2.40, 2.39 and 2.26
        // degrees of bank per degree of error — mean 2.35, and every individual sample inside
        // 2.02-2.48 across both speeds and both directions. The previous 0.9 was a class guess that
        // commanded barely a third of the bank the aeroplane itself uses — at 10° off track it asked
        // for 9° where the autopilot uses 25 — which is why the FD felt like it never stopped
        // deviating: it could not converge.
        KRollDegPerDegTrack = 2.35,
        // Measured 25.0-25.5° of steady bank at BOTH 180 and 280 kt, so the cap is FIXED, not
        // scaled by true airspeed as the BANK LIMIT AUTO range (15-25) had suggested it might be.
        // The 30 taken from the LNAV spec is not what this aeroplane actually flies.
        MaxBankDeg          = 25.0,
        MaxPitchDeg         = 10.0,
        CaptureRadiusNm     = 0.8,
        LowSpeedFloorKts    = 60.0,
        // The measured rollout needs NO time-lead to reproduce: it begins where the proportional
        // command falls under the cap (25 / 2.35 = 10.6° of error), and that is exactly where the
        // aeroplane started rolling out — 10.3-10.5° at 280 kt, 10.8° at 180 kt. Note that is a constant
        // HEADING lead, not a constant time one: the same 10.4° was 4.3 s of flying at 180 kt and
        // 6.4 s at 280 kt, so a time-based lead cannot express it. Kept small but non-zero purely to
        // damp yaw-rate noise; 1.3 s would have rolled out early.
        BankRateLeadSec     = 0.5,
        // Measured roll-in rate 3.45-3.59°/s across the runs. The 5.0 default never clipped, so the
        // tone was free to move faster than the aeroplane can roll.
        MaxBankRateDegPerSec = 3.5,
        TypicalApproachAoaDeg = 4.5,
        TonePitchRangeDeg   = 10.0
    };

    // MEASURED 2026-06-11 (KSFO, B77W, 6 turns): the 1.0 s prior over-led —
    // 5 of 6 rollouts stopped 5.5–10.5° SHORT (median correction −0.97 s).
    // Same pattern as the 737: the pilot self-anticipates Boeing rollouts, so
    // tone lead stacks on their habit. Set near the measured optimum with a
    // small margin; re-measure once the pilot trusts the cue.
    public override double TaxiTurnLeadSeconds => 0.3;

    // =========================================================================
    // Panel Structure
    // =========================================================================

    public override Dictionary<string, List<string>> GetPanelStructure()
    {
        return new Dictionary<string, List<string>>
        {
            ["Overhead"] = new List<string>
            {
                "Electrical", "ADIRU", "Hydraulic", "Fuel", "Engines", "Bleed Air",
                "Air Conditioning", "Pressurization", "Anti-Ice", "Fire",
                "Lights", "Signs", "Oxygen", "Wipers", "Panel Lighting"
            },
            ["Overhead Maintenance"] = new List<string>
            {
                "Flight Controls", "Backup Systems", "EEC/APU Maintenance"
            },
            ["Glareshield"] = new List<string>
            {
                "EFIS Captain", "EFIS First Officer", "MCP", "Display Select Panel"
            },
            ["Forward Panel"] = new List<string>
            {
                "Landing Gear", "Brakes", "GPWS", "Instruments"
            },
            ["Pedestal"] = new List<string>
            {
                "Control Stand", "Transponder/TCAS", "Weather Radar",
                "Evacuation", "Warning", "Engine Fire", "Radio", "Calls",
                "Boris Audio Works"
            },
            ["Cockpit"] = new List<string>
            {
                "Captain Seat", "First Officer Seat", "Windows and Shades", "Doors and Tables"
            },
            ["Displays"] = new List<string> { "System Display" },
        };
    }

    // =========================================================================
    // Variables — scaffold (populated in Tasks 6-8)
    // =========================================================================

    protected override Dictionary<string, SimConnect.SimVarDefinition> BuildVariables()
    {
        var variables = GetBaseVariables();
        var pmdgVars = GetPMDGVariables();
        foreach (var kvp in pmdgVars)
            variables[kvp.Key] = kvp.Value;
        RegisterSystemDisplayVars(variables);
        return variables;
    }

    // Each hydraulic pump is spoken twice - once as the switch, once as its FAULT light -
    // and the two reach the pilot through different channels (the switch is on the
    // Hydraulic panel, the annunciator is background-announced only), so a drift between
    // them surfaces as a FAULT for a pump the panel appears not to have. Typing the name
    // twice is how "Isolation Valve Left" and "Isolation Valve L CLOSED Light" drifted
    // apart (fixed 2026-09, and bound the same way below), so each name is bound once here
    // and the annunciator label is derived from it.
    private const string HydFaultLightSuffix = " FAULT Light";
    private const string HydPumpPrimEngL     = "Left Primary Engine Pump";
    private const string HydPumpPrimEngR     = "Right Primary Engine Pump";
    private const string HydPumpPrimElecC1   = "Center 1 Primary Electric Pump";
    private const string HydPumpPrimElecC2   = "Center 2 Primary Electric Pump";
    private const string HydPumpDemandElecL  = "Left Demand Electric Pump";
    private const string HydPumpDemandElecR  = "Right Demand Electric Pump";
    private const string HydPumpDemandAirC1  = "Center 1 Demand Air Pump";
    private const string HydPumpDemandAirC2  = "Center 2 Demand Air Pump";

    // The two outflow valves each have THREE rows -- a Manual/Auto mode switch, an
    // Open/Auto/Close manual selector, and a MAN annunciator -- and each row used a
    // different convention: "Outflow Valve Forward" vs "Outflow Valve Fwd" vs "Outflow
    // Valve 1". Two of them collided exactly: the mode switch and the manual selector for
    // the aft valve were BOTH "Outflow Valve Aft", so "Outflow Valve Aft: Auto" named
    // either of two different controls with different meanings. Bound once per valve here,
    // with the role as a suffix, so a fourth spelling cannot appear.
    private const string OutflowValveFwd            = "Forward Outflow Valve";
    private const string OutflowValveAft            = "Aft Outflow Valve";
    private const string OutflowValveModeSuffix     = " Mode";            // Manual / Auto
    private const string OutflowValveManualSuffix   = " Manual Selector"; // Open / Neutral / Close
    private const string OutflowValveManLightSuffix = " MAN Light";

    // SDK PMDG_777X_SDK.h: AIR_OutflowValveManual_Selector[2]
    //   // fwd / aft   0: OPEN  1: Neutral  2: CLOSE
    // The middle detent is spring-loaded NEUTRAL, not "Auto" - that word belongs to the Mode
    // row, where it means the opposite thing. ONE table for both valves, so the detent words
    // cannot drift between them. Sharing an instance is safe: nothing mutates a definition's
    // ValueDescriptions after construction (the same note is on FenixA320Definition.OffOn).
    private static readonly Dictionary<double, string> OutflowManualDetents =
        new() { [0] = "Open", [1] = "Neutral", [2] = "Close" };

    // The three bleed-air isolation valves share the phrase "Isolation Valve", so the
    // discriminator leads (the same reason the hydraulic pumps do). Binding the name once
    // is what stops the switch and its CLOSED light drifting apart - they did exactly that
    // ("Isolation Valve Left" against "Isolation Valve L CLOSED Light") until 2026-09.
    private const string IsolationValveClosedSuffix = " CLOSED Light";
    private const string IsolationValveL   = "Left Isolation Valve";
    private const string IsolationValveR   = "Right Isolation Valve";
    private const string IsolationValveCtr = "Center Isolation Valve";

    // The fuel boost pumps: the array index names a SIDE, not a slot - the SDK header
    // annotates all three pairs (// left fwd / right fwd, // left aft / right aft,
    // // ctr left / ctr right). Six rows share the word "Pump", so the discriminator
    // leads, and each LOW PRESS light is derived from its pump so the two cannot drift.
    private const string FuelLowPressSuffix = " LOW PRESS Light";
    private const string FuelPumpFwdL = "Left Forward Pump";
    private const string FuelPumpFwdR = "Right Forward Pump";
    private const string FuelPumpAftL = "Left Aft Pump";
    private const string FuelPumpAftR = "Right Aft Pump";
    private const string FuelPumpCtrL = "Center Left Pump";
    private const string FuelPumpCtrR = "Center Right Pump";

    // Jettison nozzles and cargo-fire compartments: the same header-annotated pairs
    // (FUEL_JettisonNozle_Sw[2] // left / right; FIRE_annunCargoFire[2] // FWD/AFT) whose
    // lights carried a bare 1/2 while their switches named the side - so a "Cargo Fire 2
    // Light" left the pilot guessing which of "Forward"/"Aft" to arm. Bound once, like the
    // pumps; the main-deck (777F) pair already read "Main Deck Cargo Fire Arm/Light".
    private const string JettisonNozzleValveLightSuffix = " VALVE Light";
    private const string JettisonNozzleL = "Left Jettison Nozzle";
    private const string JettisonNozzleR = "Right Jettison Nozzle";
    private const string CargoFireArmSuffix   = " Arm";
    private const string CargoFireLightSuffix = " Light";
    private const string CargoFireFwd = "Forward Cargo Fire";
    private const string CargoFireAft = "Aft Cargo Fire";

    private Dictionary<string, SimConnect.SimVarDefinition> GetPMDGVariables()
    {
        return new Dictionary<string, SimConnect.SimVarDefinition>
        {
            // =================================================================
            // ELECTRICAL
            // =================================================================
            ["ELEC_Battery"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_Battery_Sw_ON",
                DisplayName = "Battery",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_APUGen"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_APUGen_Sw_ON",
                DisplayName = "APU Generator",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_APU_Selector"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_APU_Selector",
                DisplayName = "APU Selector",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_APU_Start"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_APU_Start",
                DisplayName = "APU Start",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
                HelpText = "Press twice to start the APU."
            },
            ["ELEC_BusTie_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_BusTie_Sw_AUTO_0",
                DisplayName = "Bus Tie Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Isln", [1] = "Auto" }
            },
            ["ELEC_BusTie_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_BusTie_Sw_AUTO_1",
                DisplayName = "Bus Tie Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Isln", [1] = "Auto" }
            },
            ["ELEC_ExtPwrPrim"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunExtPowr_ON_0",
                DisplayName = "External Power Primary",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_ExtPwrSec"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunExtPowr_ON_1",
                DisplayName = "External Power Secondary",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_Gen_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_Gen_Sw_ON_0",
                DisplayName = "Generator Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_Gen_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_Gen_Sw_ON_1",
                DisplayName = "Generator Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_BackupGen_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_BackupGen_Sw_ON_0",
                DisplayName = "Backup Generator Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_BackupGen_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_BackupGen_Sw_ON_1",
                DisplayName = "Backup Generator Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_IDGDisc_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_IDGDiscSw_0",
                DisplayName = "IDG Disconnect Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["ELEC_IDGDisc_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_IDGDiscSw_1",
                DisplayName = "IDG Disconnect Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["ELEC_CabUtil"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_CabUtilSw",
                DisplayName = "Cabin Utility",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_IFEPassSeats"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_IFEPassSeatsSw",
                DisplayName = "IFE Passenger Seats",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ELEC_StandbyPwr"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_StandbyPowerSw",
                DisplayName = "Standby Power",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "Bat" }
            },
            // Electrical annunciators
            ["ELEC_annunBattery_OFF"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunBattery_OFF",
                DisplayName = "Battery OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunAPU_GEN_OFF"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunAPU_GEN_OFF",
                DisplayName = "APU GEN OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunAPU_FAULT"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunAPU_FAULT",
                DisplayName = "APU FAULT Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunBusTieISLN_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunBusTieISLN_0",
                DisplayName = "Bus Tie Left ISLN Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunBusTieISLN_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunBusTieISLN_1",
                DisplayName = "Bus Tie Right ISLN Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunExtPwrAVAIL_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunExtPowr_AVAIL_0",
                DisplayName = "Ext Power 1 AVAIL Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunExtPwrAVAIL_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunExtPowr_AVAIL_1",
                DisplayName = "Ext Power 2 AVAIL Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunGenOFF_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunGenOFF_0",
                DisplayName = "Generator Left OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunGenOFF_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunGenOFF_1",
                DisplayName = "Generator Right OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunBackupGenOFF_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunBackupGenOFF_0",
                DisplayName = "Backup Generator Left OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunBackupGenOFF_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunBackupGenOFF_1",
                DisplayName = "Backup Generator Right OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunIDGDiscDRIVE_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunIDGDiscDRIVE_0",
                DisplayName = "IDG Left Disc Drive Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunIDGDiscDRIVE_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunIDGDiscDRIVE_1",
                DisplayName = "IDG Right Disc Drive Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunCabUtilOFF"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunCabUtilOFF",
                DisplayName = "Cabin Utility OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunIFEPassSeatsOFF"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunIFEPassSeatsOFF",
                DisplayName = "IFE Pass Seats OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ELEC_annunTowingPowerON_BATT"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_annunTowingPowerON_BATT",
                DisplayName = "Towing Power ON BATT Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // HYDRAULIC
            //
            // An SDK array index is a SLOT, never a side NUMBER. PMDG_777X_SDK.h
            // declares these four arrays with NO index comment, so the slot
            // meaning comes from the convention the header states everywhere it
            // DOES annotate a pair: SIDES FIRST, CENTER LAST. Checked against the
            // header - FCTL_WingHydValve_Sw_SHUT_OFF[3] "left/right/center",
            // LTS_LandingLights_Sw_ON[3] "Left/Right/Nose", COMM_SelectedMic[3]
            // "0=capt, 1=F/O, 2=observer", and every annotated 2-element pair
            // (AIR_Pack_Sw_AUTO, AIR_TrimAir_Sw_On, ENG_EECMode_Sw_NORM,
            // FUEL_PumpFwd_Sw ...) reads "left / right". So [0]/[1] is
            // Left/Right wherever the pair IS a pair of sides, which here is the
            // engine primaries and the electric demands. The other two pairs are
            // not sides at all: the Center hydraulic system carries BOTH electric
            // primaries and BOTH air demand pumps, so those read Center 1/Center 2.
            //
            // Do NOT re-derive this from event-id order. Ids order EVENTS, not
            // array slots, and the SDK header itself disproves the equivalence:
            // FCTL_WingHydValve_Sw_SHUT_OFF[3] is annotated "left/right/center"
            // while its ids run WING_L +60 < WING_C +63 < WING_R +66. And
            // ELEC_ExtPwr* (see _simpleEventMap) has the event NAMES swapped
            // against the array outright. As corroboration only, these eight ids
            // do happen to trace the panel rows - DEMAND_ELEC1 +35, AIR1 +36,
            // AIR2 +37, DEMAND_ELEC2 +38, then ENG1 +39, ELEC1 +40, ELEC2 +41,
            // ENG2 +42 (THIRD_PARTY_EVENT_ID_MIN 69632). That is 8 of the 22
            // EVT_OH_HYD_* events; the RAM_AIR and VLV_PWR ones are excluded
            // precisely because they do not follow it.
            //
            // The C1/C2 ORDER within each center pair is the one part inferred
            // rather than corroborated - the header annotates neither array, and
            // the NG3 SDK inverts exactly this array on the 737
            // (PMDG737Definition, HYD_PumpSw_elec). What the 737 inversion was
            // spotted BY is absent here though: there ELEC2 carries the LOWER
            // id, while on the 777 ELEC1 +40 < ELEC2 +41 runs in order. Still
            // called out for in-sim confirmation rather than presented as settled.
            //
            // The dictionary KEYS keep their _1/_2 suffixes: Ctrl+M persists a
            // mute under the key, and SettingsManager has no rename migration,
            // so renaming one silently un-mutes it for every existing pilot.
            // =================================================================
            ["HYD_PrimEngPump_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_PrimaryEngPump_Sw_ON_0",
                DisplayName = HydPumpPrimEngL,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["HYD_PrimEngPump_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_PrimaryEngPump_Sw_ON_1",
                DisplayName = HydPumpPrimEngR,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["HYD_PrimElecPump_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_PrimaryElecPump_Sw_ON_0",
                DisplayName = HydPumpPrimElecC1,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["HYD_PrimElecPump_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_PrimaryElecPump_Sw_ON_1",
                DisplayName = HydPumpPrimElecC2,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["HYD_DemandElecPump_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_DemandElecPump_Selector_0",
                DisplayName = HydPumpDemandElecL,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["HYD_DemandElecPump_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_DemandElecPump_Selector_1",
                DisplayName = HydPumpDemandElecR,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["HYD_DemandAirPump_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_DemandAirPump_Selector_0",
                DisplayName = HydPumpDemandAirC1,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["HYD_DemandAirPump_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_DemandAirPump_Selector_1",
                DisplayName = HydPumpDemandAirC2,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["HYD_RAT"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_RamAirTurbineSw",
                DisplayName = "RAM Air Turbine",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Deploy" }
            },
            // Hydraulic annunciators
            ["HYD_annunPrimEngPumpFAULT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunPrimaryEngPumpFAULT_0",
                DisplayName = HydPumpPrimEngL + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunPrimEngPumpFAULT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunPrimaryEngPumpFAULT_1",
                DisplayName = HydPumpPrimEngR + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunPrimElecPumpFAULT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunPrimaryElecPumpFAULT_0",
                DisplayName = HydPumpPrimElecC1 + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunPrimElecPumpFAULT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunPrimaryElecPumpFAULT_1",
                DisplayName = HydPumpPrimElecC2 + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunDemandElecPumpFAULT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunDemandElecPumpFAULT_0",
                DisplayName = HydPumpDemandElecL + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunDemandElecPumpFAULT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunDemandElecPumpFAULT_1",
                DisplayName = HydPumpDemandElecR + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunDemandAirPumpFAULT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunDemandAirPumpFAULT_0",
                DisplayName = HydPumpDemandAirC1 + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunDemandAirPumpFAULT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunDemandAirPumpFAULT_1",
                DisplayName = HydPumpDemandAirC2 + HydFaultLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunRATPress"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunRamAirTurbinePRESS",
                DisplayName = "RAM Air Turbine PRESS Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["HYD_annunRATUnlkd"] = new SimConnect.SimVarDefinition
            {
                Name = "HYD_annunRamAirTurbineUNLKD",
                DisplayName = "RAM Air Turbine UNLKD Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // FUEL
            // =================================================================
            ["FUEL_FwdPump_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_PumpFwd_Sw_0",
                DisplayName = FuelPumpFwdL,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_FwdPump_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_PumpFwd_Sw_1",
                DisplayName = FuelPumpFwdR,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_AftPump_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_PumpAft_Sw_0",
                DisplayName = FuelPumpAftL,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_AftPump_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_PumpAft_Sw_1",
                DisplayName = FuelPumpAftR,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_CtrPump_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_PumpCtr_Sw_0",
                DisplayName = FuelPumpCtrL,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_CtrPump_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_PumpCtr_Sw_1",
                DisplayName = FuelPumpCtrR,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_CrossfeedFwd"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_CrossFeedFwd_Sw",
                DisplayName = "Crossfeed Forward",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },
            ["FUEL_CrossfeedAft"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_CrossFeedAft_Sw",
                DisplayName = "Crossfeed Aft",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },
            ["FUEL_JettisonNozzleL"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_JettisonNozle_Sw_0",
                DisplayName = JettisonNozzleL,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_JettisonNozzleR"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_JettisonNozle_Sw_1",
                DisplayName = JettisonNozzleR,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FUEL_JettisonArm"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_JettisonArm_Sw",
                DisplayName = "Jettison Arm",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Arm" }
            },
            ["FUEL_FuelToRemainPulled"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_FuelToRemain_Sw_Pulled",
                DisplayName = "Fuel To Remain Pull",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["FUEL_FuelToRemainSelector"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_FuelToRemain_Selector",
                DisplayName = "Fuel To Remain Selector",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Decr", [1] = "Neutral", [2] = "Incr" }
            },
            // Fuel annunciators
            ["FUEL_annunFwdXFEED_VALVE"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunFwdXFEED_VALVE",
                DisplayName = "Fwd XFEED VALVE Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunAftXFEED_VALVE"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunAftXFEED_VALVE",
                DisplayName = "Aft XFEED VALVE Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunLOWPRESS_Fwd_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunLOWPRESS_Fwd_0",
                DisplayName = FuelPumpFwdL + FuelLowPressSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunLOWPRESS_Fwd_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunLOWPRESS_Fwd_1",
                DisplayName = FuelPumpFwdR + FuelLowPressSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunLOWPRESS_Aft_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunLOWPRESS_Aft_0",
                DisplayName = FuelPumpAftL + FuelLowPressSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunLOWPRESS_Aft_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunLOWPRESS_Aft_1",
                DisplayName = FuelPumpAftR + FuelLowPressSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunLOWPRESS_Ctr_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunLOWPRESS_Ctr_0",
                DisplayName = FuelPumpCtrL + FuelLowPressSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunLOWPRESS_Ctr_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunLOWPRESS_Ctr_1",
                DisplayName = FuelPumpCtrR + FuelLowPressSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunJettisonNozzleVALVE_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunJettisonNozleVALVE_0",
                DisplayName = JettisonNozzleL + JettisonNozzleValveLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunJettisonNozzleVALVE_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunJettisonNozleVALVE_1",
                DisplayName = JettisonNozzleR + JettisonNozzleValveLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_annunArmFAULT"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_annunArmFAULT",
                DisplayName = "Arm FAULT Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FUEL_AuxPump"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_PumpAux_Sw",
                DisplayName = "Aux Fuel Pump",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },

            // =================================================================
            // ENGINES
            // =================================================================
            ["ENG_EECMode_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_EECMode_Sw_NORM_0",
                DisplayName = "EEC Mode Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Altn", [1] = "Norm" }
            },
            ["ENG_EECMode_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_EECMode_Sw_NORM_1",
                DisplayName = "EEC Mode Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Altn", [1] = "Norm" }
            },
            ["ENG_StartSelector_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_Start_Selector_0",
                DisplayName = "Start Selector Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Start", [1] = "Norm" }
            },
            ["ENG_StartSelector_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_Start_Selector_1",
                DisplayName = "Start Selector Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Start", [1] = "Norm" }
            },
            ["ENG_Autostart"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_Autostart_Sw_ON",
                DisplayName = "Autostart",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            // Engine annunciators
            ["ENG_annunALTN_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_annunALTN_0",
                DisplayName = "EEC ALTN Left Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ENG_annunALTN_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_annunALTN_1",
                DisplayName = "EEC ALTN Right Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ENG_annunAutostartOFF"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_annunAutostartOFF",
                DisplayName = "Autostart OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // BLEED AIR
            // =================================================================
            ["AIR_EngBleed_1"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_EngBleedAir_Sw_AUTO_0",
                DisplayName = "Engine Bleed 1",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto" }
            },
            ["AIR_EngBleed_2"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_EngBleedAir_Sw_AUTO_1",
                DisplayName = "Engine Bleed 2",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto" }
            },
            ["AIR_APUBleed"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_APUBleedAir_Sw_AUTO",
                DisplayName = "APU Bleed",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto" }
            },
            ["AIR_IsolationValve_L"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_IsolationValve_Sw_0",
                DisplayName = IsolationValveL,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Auto" }
            },
            ["AIR_IsolationValve_R"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_IsolationValve_Sw_1",
                DisplayName = IsolationValveR,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Auto" }
            },
            ["AIR_CtrIsolationValve"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_CtrIsolationValve_Sw",
                DisplayName = IsolationValveCtr,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Auto" }
            },
            // Bleed air annunciators
            ["AIR_annunEngBleedOFF_1"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunEngBleedAirOFF_0",
                DisplayName = "Engine 1 Bleed OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunEngBleedOFF_2"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunEngBleedAirOFF_1",
                DisplayName = "Engine 2 Bleed OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunAPUBleedOFF"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunAPUBleedAirOFF",
                DisplayName = "APU Bleed OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunIsolationValveCLOSED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunIsolationValveCLOSED_0",
                DisplayName = IsolationValveL + IsolationValveClosedSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunIsolationValveCLOSED_R"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunIsolationValveCLOSED_1",
                DisplayName = IsolationValveR + IsolationValveClosedSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunCtrIsolationValveCLOSED"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunCtrIsolationValveCLOSED",
                DisplayName = IsolationValveCtr + IsolationValveClosedSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // AIR CONDITIONING
            // =================================================================
            ["AIR_Pack_1"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_Pack_Sw_AUTO_0",
                DisplayName = "Pack Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto" }
            },
            ["AIR_Pack_2"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_Pack_Sw_AUTO_1",
                DisplayName = "Pack Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto" }
            },
            ["AIR_TrimAir_1"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_TrimAir_Sw_On_0",
                DisplayName = "Trim Air Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["AIR_TrimAir_2"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_TrimAir_Sw_On_1",
                DisplayName = "Trim Air Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["AIR_RecircFanUpper"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_RecircFan_Sw_On_0",
                DisplayName = "Recirc Fan Upper",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["AIR_RecircFanLower"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_RecircFan_Sw_On_1",
                DisplayName = "Recirc Fan Lower",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["AIR_EquipCooling"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_EquipCooling_Sw_AUTO",
                DisplayName = "Equipment Cooling",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Ovrd", [1] = "Auto" }
            },
            ["AIR_Gasper"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_Gasper_Sw_On",
                DisplayName = "Gasper",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["AIR_AltnVent"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_AltnVentSw_ON",
                DisplayName = "Alt Ventilation",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            // Flight deck / cabin temperature selectors are CONTINUOUS rotary
            // knobs. The SDK event (EVT_OH_AIRCOND_TEMP_SELECTOR_*) ignores a
            // position parameter (live-verified 2026-07: param, wheel and click
            // flags all no-op), so — like the shoulder heaters — the control is
            // the cockpit-model L:var, which IS the pilot input: writing
            // L:FLTDeckTempKnob 60 moved the SDK AIR_TempSelector_0 read-back
            // 30 -> 48 (knob 0-75 scales to SDK 0-60 Cold..Warm; the knob's
            // 76-100 band is the flight-deck MAN detent zone, release-snap 87
            // -> SDK 70). Stepped combos on the L:var, set via MainForm's
            // generic SetLVar fall-through (MobiFlight calc path) — no event
            // mapping. The old PMDGVar combos (SDK read-back + dead event set)
            // were replaced by these in 2026-07.
            ["AIR_TempKnobFlightDeck"] = new SimConnect.SimVarDefinition
            {
                Name = "FLTDeckTempKnob",
                DisplayName = "Temp Selector Flight Deck",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Full Cold", [19] = "Cool", [37] = "Neutral", [56] = "Warm", [75] = "Full Warm", [87] = "Manual" }
            },
            ["AIR_TempKnobCabin"] = new SimConnect.SimVarDefinition
            {
                Name = "CABINTempKnob",
                DisplayName = "Temp Selector Cabin",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                // No Manual option: the SDK marks MAN as flt-deck-only.
                // DIFFERENT scale from the flight deck knob: the cabin knob is
                // 0-60 mapping 1:1 onto the SDK value (its cockpit XML clamps
                // at 60; live-verified 2026-07: write 15 -> SDK 15, 60 -> 60,
                // and an out-of-range 75 passes through UNCLAMPED to SDK 75 —
                // so never use the flt-deck 0-75 steps here).
                ValueDescriptions = new Dictionary<double, string> { [0] = "Full Cold", [15] = "Cool", [30] = "Neutral", [45] = "Warm", [60] = "Full Warm" }
            },
            // Air conditioning annunciators
            ["AIR_annunPackOFF_1"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunPackOFF_0",
                DisplayName = "Pack Left OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunPackOFF_2"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunPackOFF_1",
                DisplayName = "Pack Right OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunTrimAirFAULT_1"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunTrimAirFAULT_0",
                DisplayName = "Trim Air Left FAULT Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunTrimAirFAULT_2"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunTrimAirFAULT_1",
                DisplayName = "Trim Air Right FAULT Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunEquipCoolingOVRD"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunEquipCoolingOVRD",
                DisplayName = "Equipment Cooling OVRD Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunAltnVentFAULT"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunAltnVentFAULT",
                DisplayName = "Alt Vent FAULT Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_MainDeckFlow"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_MainDeckFlowSw_NORM",
                DisplayName = "Main Deck Flow",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "High", [1] = "Normal" }
            },

            // =================================================================
            // PRESSURIZATION
            // =================================================================
            ["AIR_OutflowValveFwd"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_OutflowValveManual_Selector_0",
                DisplayName = OutflowValveFwd + OutflowValveManualSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OutflowManualDetents
            },
            ["AIR_OutflowValveAft"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_OutflowValveManual_Selector_1",
                DisplayName = OutflowValveAft + OutflowValveManualSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = OutflowManualDetents
            },
            ["AIR_LdgAltSelector"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_LdgAlt_Selector",
                DisplayName = "Landing Altitude Selector",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                // NOT announced, and deliberately has no panel control. The knob is a
                // spring-loaded DECR/Neutral/INCR rotary and the PMDG SDK broadcasts no
                // variable for the manual landing altitude it sets (FMC_LandingAltitude is
                // the FMC's computed destination elevation, a different quantity - verified
                // live 2026-09). So a call-out could only ever report a transient position
                // that leads nowhere, and a Decr/Incr control could give no readback of the
                // value chosen. The definition and its event mapping stay so the knob keeps
                // its place in the event map.
                IsAnnounced = false,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Decr", [1] = "Neutral", [2] = "Incr" }
            },
            ["AIR_LdgAltPulled"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_LdgAlt_Sw_Pulled",
                DisplayName = "Landing Altitude Pull",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["AIR_OutflowValve_Fwd"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_OutflowValve_Sw_AUTO_0",
                DisplayName = OutflowValveFwd + OutflowValveModeSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Manual", [1] = "Auto" }
            },
            ["AIR_OutflowValve_Aft"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_OutflowValve_Sw_AUTO_1",
                DisplayName = OutflowValveAft + OutflowValveModeSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Manual", [1] = "Auto" }
            },
            // Pressurization annunciators
            ["AIR_annunOutflowValveMAN_1"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunOutflowValve_MAN_0",
                DisplayName = OutflowValveFwd + OutflowValveManLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["AIR_annunOutflowValveMAN_2"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_annunOutflowValve_MAN_1",
                DisplayName = OutflowValveAft + OutflowValveManLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // ANTI-ICE
            // =================================================================
            ["ICE_WindowHeat_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_WindowHeat_Sw_ON_0",
                DisplayName = "Window Heat 1 (Left Side)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ICE_WindowHeat_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_WindowHeat_Sw_ON_1",
                DisplayName = "Window Heat 2 (Left Forward)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ICE_WindowHeat_3"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_WindowHeat_Sw_ON_2",
                DisplayName = "Window Heat 3 (Right Forward)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ICE_WindowHeat_4"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_WindowHeat_Sw_ON_3",
                DisplayName = "Window Heat 4 (Right Side)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ICE_WingAntiIce"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_WingAntiIceSw",
                DisplayName = "Wing Anti-Ice",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["ICE_EngAntiIce_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_EngAntiIceSw_0",
                DisplayName = "Engine Anti-Ice 1",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["ICE_EngAntiIce_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_EngAntiIceSw_1",
                DisplayName = "Engine Anti-Ice 2",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            // Anti-ice annunciators
            ["ICE_annunWindowHeatINOP_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_annunWindowHeatINOP_0",
                DisplayName = "Window Heat 1 (Left Side) INOP Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ICE_annunWindowHeatINOP_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_annunWindowHeatINOP_1",
                DisplayName = "Window Heat 2 (Left Forward) INOP Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ICE_annunWindowHeatINOP_3"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_annunWindowHeatINOP_2",
                DisplayName = "Window Heat 3 (Right Forward) INOP Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["ICE_annunWindowHeatINOP_4"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_annunWindowHeatINOP_3",
                DisplayName = "Window Heat 4 (Right Side) INOP Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // FIRE
            // =================================================================
            ["FIRE_CargoFireArmFwd"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_CargoFire_Sw_Arm_0",
                DisplayName = CargoFireFwd + CargoFireArmSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Arm" }
            },
            ["FIRE_CargoFireArmAft"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_CargoFire_Sw_Arm_1",
                DisplayName = CargoFireAft + CargoFireArmSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Arm" }
            },
            ["FIRE_CargoFireArmMainDeck"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_CargoFire_Sw_MainDeckArm",
                DisplayName = "Main Deck Cargo Fire Arm",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Arm" }
            },
            ["FIRE_CargoFireDisch"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_CargoFireDisch_Sw",
                DisplayName = "Cargo Fire Discharge",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["FIRE_CargoDepr"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_CargoDepr",
                DisplayName = "Cargo Depressurization",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["FIRE_FireOvhtTest"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_FireOvhtTest_Sw",
                DisplayName = "Fire Overheat Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["FIRE_APUHandle"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_APUHandle",
                DisplayName = "APU Fire Handle",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Pulled", [2] = "Left", [3] = "Right" }
            },
            ["FIRE_APUHandleUnlock"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_APUHandleUnlock_Sw",
                DisplayName = "APU Handle Unlock",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            // ENGINE FIRE HANDLES (Pedestal)
            ["FIRE_EngineHandle_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandle_0",
                DisplayName = "Engine 1 Fire Handle",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "Normal", [1] = "Pulled", [2] = "Disch Left", [3] = "Disch Right"
                }
            },
            ["FIRE_EngineHandle_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandle_1",
                DisplayName = "Engine 2 Fire Handle",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "Normal", [1] = "Pulled", [2] = "Disch Left", [3] = "Disch Right"
                }
            },
            ["FIRE_EngineHandleUnlock_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandleUnlock_Sw_0",
                DisplayName = "Engine 1 Handle Unlock",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["FIRE_EngineHandleUnlock_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandleUnlock_Sw_1",
                DisplayName = "Engine 2 Handle Unlock",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["FIRE_annunENG_BTL_DISCH_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunENG_BTL_DISCH_0",
                DisplayName = "Engine 1 Bottle Discharged",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FIRE_annunENG_BTL_DISCH_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunENG_BTL_DISCH_1",
                DisplayName = "Engine 2 Bottle Discharged",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FIRE_EngineHandleIsUnlocked_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandleIsUnlocked_0",
                DisplayName = "Engine 1 Handle Unlocked",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["FIRE_EngineHandleIsUnlocked_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandleIsUnlocked_1",
                DisplayName = "Engine 2 Handle Unlocked",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            // Fire annunciators
            ["FIRE_annunCargoFire_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunCargoFire_0",
                DisplayName = CargoFireFwd + CargoFireLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunCargoFire_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunCargoFire_1",
                DisplayName = CargoFireAft + CargoFireLightSuffix,
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunCargoDISCH"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunCargoDISCH",
                DisplayName = "Cargo DISCH Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunAPU_BTL_DISCH"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunAPU_BTL_DISCH",
                DisplayName = "APU Bottle DISCH Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunEngHandle_1"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandleIlluminated_0",
                DisplayName = "Engine 1 Handle Illuminated",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunEngHandle_2"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_EngineHandleIlluminated_1",
                DisplayName = "Engine 2 Handle Illuminated",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunAPUHandleIllum"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_APUHandleIlluminated",
                DisplayName = "APU Fire Handle Illuminated",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunMainDeckCargoFire"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunMainDeckCargoFire",
                DisplayName = "Main Deck Cargo Fire Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FIRE_annunCargoDEPR"] = new SimConnect.SimVarDefinition
            {
                Name = "FIRE_annunCargoDEPR",
                DisplayName = "Cargo DEPR Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // LIGHTS
            // =================================================================
            ["LTS_LandingLightL"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_LandingLights_Sw_ON_0",
                DisplayName = "Landing Light Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_LandingLightR"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_LandingLights_Sw_ON_1",
                DisplayName = "Landing Light Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_LandingLightNose"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_LandingLights_Sw_ON_2",
                DisplayName = "Landing Light Nose",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_RunwayTurnoffL"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_RunwayTurnoff_Sw_ON_0",
                DisplayName = "Runway Turnoff Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_RunwayTurnoffR"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_RunwayTurnoff_Sw_ON_1",
                DisplayName = "Runway Turnoff Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_Taxi"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_Taxi_Sw_ON",
                DisplayName = "Taxi",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_Strobe"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_Strobe_Sw_ON",
                DisplayName = "Strobe",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_Beacon"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_Beacon_Sw_ON",
                DisplayName = "Beacon",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_NAV_Sw_ON",
                DisplayName = "Nav Lights",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_Logo"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_Logo_Sw_ON",
                DisplayName = "Logo",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_Wing"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_Wing_Sw_ON",
                DisplayName = "Wing",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_Storm"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_Storm_Sw_ON",
                DisplayName = "Storm Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_CameraLights"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_Camera_LTS_Sw_ON",
                DisplayName = "Camera Lights",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },

            // =================================================================
            // SIGNS
            // =================================================================
            ["SIGNS_NoSmoking"] = new SimConnect.SimVarDefinition
            {
                Name = "SIGNS_NoSmokingSelector",
                DisplayName = "No Smoking",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["SIGNS_SeatBelts"] = new SimConnect.SimVarDefinition
            {
                Name = "SIGNS_SeatBeltsSelector",
                DisplayName = "Seat Belts",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto", [2] = "On" }
            },
            ["OXY_PassOxygen"] = new SimConnect.SimVarDefinition
            {
                Name = "OXY_PassOxygen_Sw_On",
                DisplayName = "Passenger Oxygen",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "On" }
            },
            ["OXY_Suprnmry"] = new SimConnect.SimVarDefinition
            {
                Name = "OXY_Suprnmry_Sw_On",
                DisplayName = "Supernumerary Oxygen",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["OXY_TestReset_L"] = new SimConnect.SimVarDefinition
            {
                Name = "OXY_TestReset_L",
                DisplayName = "Captain Oxygen Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["OXY_TestReset_R"] = new SimConnect.SimVarDefinition
            {
                Name = "OXY_TestReset_R",
                DisplayName = "First Officer Oxygen Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            // Signs annunciators
            ["OXY_annunPassOxygenON"] = new SimConnect.SimVarDefinition
            {
                Name = "OXY_annunPassOxygenON",
                DisplayName = "Passenger Oxygen ON Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // WIPERS
            // =================================================================
            ["WIPERS_Left"] = new SimConnect.SimVarDefinition
            {
                Name = "WIPERS_Selector_0",
                DisplayName = "Wiper Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Int", [2] = "Low", [3] = "High" }
            },
            ["WIPERS_Right"] = new SimConnect.SimVarDefinition
            {
                Name = "WIPERS_Selector_1",
                DisplayName = "Wiper Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Int", [2] = "Low", [3] = "High" }
            },
            ["COMM_ServiceInterphone"] = new SimConnect.SimVarDefinition
            {
                Name = "COMM_ServiceInterphoneSw",
                DisplayName = "Service Interphone",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },

            // =================================================================
            // PANEL LIGHTING
            // =================================================================
            ["LTS_MasterBrightSw"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_MasterBright_Sw_ON",
                DisplayName = "Master Bright Switch",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["LTS_MasterBrightKnob"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_MasterBrigntKnob",
                DisplayName = "Master Bright Knob",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [25] = "Dim", [50] = "Medium", [75] = "Bright", [100] = "Full" }
            },
            ["LTS_IndLightsTest"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_IndLightsTestSw",
                DisplayName = "Indicator Lights Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Test", [1] = "Bright", [2] = "Dim" }
            },
            ["LTS_DomeLight"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_DomeLightKnob",
                DisplayName = "Dome Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [25] = "Dim", [50] = "Medium", [75] = "Bright", [100] = "Full" }
            },
            ["LTS_CircuitBreakerLight"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_CircuitBreakerKnob",
                DisplayName = "Circuit Breaker Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [25] = "Dim", [50] = "Medium", [75] = "Bright", [100] = "Full" }
            },
            ["LTS_OverheadPanel"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_OvereadPanelKnob",
                DisplayName = "Overhead Panel",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [25] = "Dim", [50] = "Medium", [75] = "Bright", [100] = "Full" }
            },
            ["LTS_GlareshieldPanel"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_GlareshieldPNLlKnob",
                DisplayName = "Glareshield Panel",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [25] = "Dim", [50] = "Medium", [75] = "Bright", [100] = "Full" }
            },
            ["LTS_GlareshieldFlood"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_GlareshieldFLOODKnob",
                DisplayName = "Glareshield Flood",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [25] = "Dim", [50] = "Medium", [75] = "Bright", [100] = "Full" }
            },
            ["LTS_EmerLights"] = new SimConnect.SimVarDefinition
            {
                Name = "LTS_EmerLightsSelector",
                DisplayName = "Emergency Lights",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Armed", [2] = "On" }
            },

            // =================================================================
            // CARGO TEMPERATURE
            // The AFT and BULK 3-position selectors (SDK AIR_CargoTemp_Selector[2]
            // — the header comment says "aft / bulk", NOT fwd/aft; the old keys
            // here were mislabeled) work on BOTH variants — live-verified on the
            // -300ER AND the 77F (LOW -> HIGH with SDK read-back on each).
            // The four continuous knobs below are the 77F FREIGHTER's panel,
            // driven by their cockpit L:vars (same pattern as the flight deck
            // temp knob but a DIFFERENT scale: cargo knob L:var maps 1:1 onto
            // the SDK 0-60 C..W value — live-verified 55->55, 60->60 on the
            // 77F; the flight deck knob is x0.8). The lower-aft knob continues
            // past Warm into the bulk-heat detents, and the L:var takes those
            // SDK values DIRECTLY: 67 = HEAT HIGH, 70 = HEAT OFF, 73 = HEAT LOW
            // (each live-verified with SDK read-back). On the -300ER the knob
            // L:vars move the visual only — PMDG's systems never sample them
            // (SDK field stays put) — so HandleUIVariableSet has a variant
            // guard (keyed on the CDA AircraftModel field, NOT ICAO — the 777F
            // and pax 777-200LR share ICAO B77L) that says so instead of
            // writing a dead value. Conversely the CABIN temp knob is dead on
            // the 77F (no passenger cabin; L:var holds, SDK never follows) and
            // gets the inverse guard.
            // =================================================================
            ["AIR_CargoTempAftSel"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_CargoTemp_Selector_0",
                DisplayName = "Cargo Temp Aft",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Low", [2] = "High" }
            },
            ["AIR_CargoTempBulkSel"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_CargoTemp_Selector_1",
                DisplayName = "Cargo Temp Bulk",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Low", [2] = "High" }
            },
            ["AIR_CargoTempKnobMainDeckFwd"] = new SimConnect.SimVarDefinition
            {
                Name = "MAINDECKFWDTempKnob",
                DisplayName = "Cargo Temp Main Deck Forward",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Full Cold", [15] = "Cool", [30] = "Neutral", [45] = "Warm", [60] = "Full Warm" }
            },
            ["AIR_CargoTempKnobMainDeckAft"] = new SimConnect.SimVarDefinition
            {
                Name = "MAINDECKAFTTempKnob",
                DisplayName = "Cargo Temp Main Deck Aft",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Full Cold", [15] = "Cool", [30] = "Neutral", [45] = "Warm", [60] = "Full Warm" }
            },
            ["AIR_CargoTempKnobLowerFwd"] = new SimConnect.SimVarDefinition
            {
                Name = "LOWERDECKFWDTempKnob",
                DisplayName = "Cargo Temp Lower Forward",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Full Cold", [15] = "Cool", [30] = "Neutral", [45] = "Warm", [60] = "Full Warm" }
            },
            ["AIR_CargoTempKnobLowerAft"] = new SimConnect.SimVarDefinition
            {
                Name = "LOWERDECKAFTTempKnob",
                DisplayName = "Cargo Temp Lower Aft",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                // Past Full Warm the knob enters the bulk-heat detents (SDK
                // values written directly — see the block comment above).
                ValueDescriptions = new Dictionary<double, string> { [0] = "Full Cold", [15] = "Cool", [30] = "Neutral", [45] = "Warm", [60] = "Full Warm", [67] = "Heat High", [70] = "Heat Off", [73] = "Heat Low" }
            },

            // =================================================================
            // OVERHEAD — ADIRU
            // =================================================================
            ["ADIRU_Switch"] = new SimConnect.SimVarDefinition
            {
                Name = "ADIRU_Sw_On",
                DisplayName = "ADIRU Switch",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ADIRU_annunOFF"] = new SimConnect.SimVarDefinition
            {
                Name = "ADIRU_annunOFF",
                DisplayName = "ADIRU OFF Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["ADIRU_annunON_BAT"] = new SimConnect.SimVarDefinition
            {
                Name = "ADIRU_annunON_BAT",
                DisplayName = "ADIRU ON BAT Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },

            // =================================================================
            // OVERHEAD MAINTENANCE — FLIGHT CONTROLS
            // =================================================================
            ["FCTL_WingHydValve_L"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_WingHydValve_Sw_SHUT_OFF_0",
                DisplayName = "Wing Hydraulic Valve Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Shut Off" }
            },
            ["FCTL_WingHydValve_R"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_WingHydValve_Sw_SHUT_OFF_1",
                DisplayName = "Wing Hydraulic Valve Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Shut Off" }
            },
            ["FCTL_WingHydValve_C"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_WingHydValve_Sw_SHUT_OFF_2",
                DisplayName = "Wing Hydraulic Valve Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Shut Off" }
            },
            ["FCTL_TailHydValve_L"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_TailHydValve_Sw_SHUT_OFF_0",
                DisplayName = "Tail Hydraulic Valve Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Shut Off" }
            },
            ["FCTL_TailHydValve_R"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_TailHydValve_Sw_SHUT_OFF_1",
                DisplayName = "Tail Hydraulic Valve Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Shut Off" }
            },
            ["FCTL_TailHydValve_C"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_TailHydValve_Sw_SHUT_OFF_2",
                DisplayName = "Tail Hydraulic Valve Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Shut Off" }
            },
            ["FCTL_PrimFltComputers"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_PrimFltComputersSw_AUTO",
                DisplayName = "Primary Flight Computers",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Disc", [1] = "Auto" }
            },
            ["FCTL_ThrustAsymComp"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_ThrustAsymComp_Sw_AUTO",
                DisplayName = "Thrust Asymmetry Comp",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Auto" }
            },
            // Flight controls annunciators
            ["FCTL_annunWingHydVALVE_CLOSED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_annunWingHydVALVE_CLOSED_0",
                DisplayName = "Wing Hyd Valve Left CLOSED Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FCTL_annunWingHydVALVE_CLOSED_R"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_annunWingHydVALVE_CLOSED_1",
                DisplayName = "Wing Hyd Valve Right CLOSED Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FCTL_annunWingHydVALVE_CLOSED_C"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_annunWingHydVALVE_CLOSED_2",
                DisplayName = "Wing Hyd Valve Center CLOSED Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FCTL_annunTailHydVALVE_CLOSED_L"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_annunTailHydVALVE_CLOSED_0",
                DisplayName = "Tail Hyd Valve Left CLOSED Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FCTL_annunTailHydVALVE_CLOSED_R"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_annunTailHydVALVE_CLOSED_1",
                DisplayName = "Tail Hyd Valve Right CLOSED Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FCTL_annunTailHydVALVE_CLOSED_C"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_annunTailHydVALVE_CLOSED_2",
                DisplayName = "Tail Hyd Valve Center CLOSED Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["FCTL_annunPrimFltComputersDISC"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_annunPrimFltComputersDISC",
                DisplayName = "Primary Flight Computers DISC Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // OVERHEAD MAINTENANCE — BACKUP SYSTEMS
            // =================================================================
            ["ICE_BackupWindowHeat_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_WindowHeatBackUp_Sw_OFF_0",
                DisplayName = "Backup Window Heat Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Off" }
            },
            ["ICE_BackupWindowHeat_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ICE_WindowHeatBackUp_Sw_OFF_1",
                DisplayName = "Backup Window Heat Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Off" }
            },
            ["ELEC_TowingPower"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_TowingPower_Sw_BATT",
                DisplayName = "Towing Power",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Batt" }
            },
            ["CVR_Test"] = new SimConnect.SimVarDefinition
            {
                Name = "CVR_Test",
                DisplayName = "CVR Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["CVR_Erase"] = new SimConnect.SimVarDefinition
            {
                Name = "CVR_Erase",
                DisplayName = "CVR Erase",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["ELEC_GndTest"] = new SimConnect.SimVarDefinition
            {
                Name = "ELEC_GndTest",
                DisplayName = "Ground Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },

            // =================================================================
            // OVERHEAD MAINTENANCE — EEC/APU MAINTENANCE
            // =================================================================
            ["ENG_EECTest_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_EECPower_Sw_TEST_0",
                DisplayName = "EEC Test Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["ENG_EECTest_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_EECPower_Sw_TEST_1",
                DisplayName = "EEC Test Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["APU_PowerTest"] = new SimConnect.SimVarDefinition
            {
                Name = "APU_Power_Sw_TEST",
                DisplayName = "APU Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },

            // =================================================================
            // GLARESHIELD — EFIS CAPTAIN (index 0)
            // =================================================================
            ["EFIS_MinsSelBARO_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MinsSelBARO_0",
                DisplayName = "Minimums Type (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Radio", [1] = "Baro" }
            },
            ["EFIS_BaroSelHPA_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_BaroSelHPA_0",
                DisplayName = "Baro Unit (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "IN", [1] = "HPA" }
            },
            ["EFIS_VORADFSel1_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_VORADFSel1_0",
                DisplayName = "VOR/ADF 1 (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "VOR", [1] = "Off", [2] = "ADF" }
            },
            ["EFIS_VORADFSel2_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_VORADFSel2_0",
                DisplayName = "VOR/ADF 2 (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "VOR", [1] = "Off", [2] = "ADF" }
            },
            ["EFIS_ModeSel_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_ModeSel_0",
                DisplayName = "Mode (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "APP", [1] = "VOR", [2] = "MAP", [3] = "PLAN" }
            },
            ["EFIS_RangeSel_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_RangeSel_0",
                DisplayName = "Range (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "10", [1] = "20", [2] = "40", [3] = "80", [4] = "160", [5] = "320", [6] = "640" }
            },
            ["EFIS_MinsKnob_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MinsKnob_0",
                DisplayName = "Mins Knob (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["EFIS_BaroKnob_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_BaroKnob_0",
                DisplayName = "Baro Knob (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["EFIS_MinsRST_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MinsRST_Sw_Pushed_0",
                DisplayName = "Mins RST (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_BaroSTD_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_BaroSTD_Sw_Pushed_0",
                DisplayName = "Baro STD (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_ModeCTR_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_ModeCTR_Sw_Pushed_0",
                DisplayName = "Mode CTR (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_RangeTFC_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_RangeTFC_Sw_Pushed_0",
                DisplayName = "Range TFC (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_WXR_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_WXR_Sw_Pushed_0",
                DisplayName = "WXR (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_STA_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_STA_Sw_Pushed_0",
                DisplayName = "STA (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_WPT_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_WPT_Sw_Pushed_0",
                DisplayName = "WPT (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_ARPT_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_ARPT_Sw_Pushed_0",
                DisplayName = "ARPT (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_DATA_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_DATA_Sw_Pushed_0",
                DisplayName = "DATA (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_POS_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_POS_Sw_Pushed_0",
                DisplayName = "POS (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_TERR_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_TERR_Sw_Pushed_0",
                DisplayName = "TERR (Capt)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_FPV_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_FPV_Capt",
                DisplayName = "FPV",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["EFIS_MTRS_Capt"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MTRS_Capt",
                DisplayName = "MTRS",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },

            // =================================================================
            // GLARESHIELD — EFIS FIRST OFFICER (index 1)
            // =================================================================
            ["EFIS_MinsSelBARO_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MinsSelBARO_1",
                DisplayName = "Minimums Type (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Radio", [1] = "Baro" }
            },
            ["EFIS_BaroSelHPA_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_BaroSelHPA_1",
                DisplayName = "Baro Unit (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "IN", [1] = "HPA" }
            },
            ["EFIS_VORADFSel1_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_VORADFSel1_1",
                DisplayName = "VOR/ADF 1 (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "VOR", [1] = "Off", [2] = "ADF" }
            },
            ["EFIS_VORADFSel2_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_VORADFSel2_1",
                DisplayName = "VOR/ADF 2 (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "VOR", [1] = "Off", [2] = "ADF" }
            },
            ["EFIS_ModeSel_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_ModeSel_1",
                DisplayName = "Mode (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "APP", [1] = "VOR", [2] = "MAP", [3] = "PLAN" }
            },
            ["EFIS_RangeSel_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_RangeSel_1",
                DisplayName = "Range (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "10", [1] = "20", [2] = "40", [3] = "80", [4] = "160", [5] = "320", [6] = "640" }
            },
            ["EFIS_MinsKnob_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MinsKnob_1",
                DisplayName = "Mins Knob (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["EFIS_BaroKnob_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_BaroKnob_1",
                DisplayName = "Baro Knob (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["EFIS_MinsRST_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MinsRST_Sw_Pushed_1",
                DisplayName = "Mins RST (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_BaroSTD_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_BaroSTD_Sw_Pushed_1",
                DisplayName = "Baro STD (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_ModeCTR_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_ModeCTR_Sw_Pushed_1",
                DisplayName = "Mode CTR (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_RangeTFC_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_RangeTFC_Sw_Pushed_1",
                DisplayName = "Range TFC (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_WXR_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_WXR_Sw_Pushed_1",
                DisplayName = "WXR (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_STA_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_STA_Sw_Pushed_1",
                DisplayName = "STA (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_WPT_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_WPT_Sw_Pushed_1",
                DisplayName = "WPT (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_ARPT_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_ARPT_Sw_Pushed_1",
                DisplayName = "ARPT (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_DATA_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_DATA_Sw_Pushed_1",
                DisplayName = "DATA (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_POS_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_POS_Sw_Pushed_1",
                DisplayName = "POS (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_TERR_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_TERR_Sw_Pushed_1",
                DisplayName = "TERR (FO)",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["EFIS_FPV_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_FPV_FO",
                DisplayName = "FPV",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["EFIS_MTRS_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_MTRS_FO",
                DisplayName = "MTRS",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },

            // =================================================================
            // GLARESHIELD — MODE CONTROL PANEL (MCP) — Read-only displays
            // =================================================================
            ["MCP_IASMach"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_IASMach",
                DisplayName = "Speed",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true
            },
            ["MCP_Heading"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_Heading",
                DisplayName = "Heading",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true
            },
            ["MCP_Altitude"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_Altitude",
                DisplayName = "Altitude",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true
            },
            ["MCP_VertSpeed"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_VertSpeed",
                DisplayName = "Vertical Speed",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true
            },

            // MCP — Boolean switches
            ["MCP_FD_L"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_FD_Sw_On_0",
                DisplayName = "Flight Director Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["MCP_FD_R"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_FD_Sw_On_1",
                DisplayName = "Flight Director Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["MCP_ATArm_L"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_ATArm_Sw_On_0",
                DisplayName = "AT Arm Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Arm" }
            },
            ["MCP_ATArm_R"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_ATArm_Sw_On_1",
                DisplayName = "AT Arm Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Arm" }
            },
            ["MCP_AltIncrSel"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_AltIncrSel",
                DisplayName = "Alt Increment",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Auto", [1] = "1000" }
            },
            ["MCP_DisengageBar"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_DisengageBar",
                DisplayName = "Disengage Bar",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Up", [1] = "Down" }
            },

            // MCP — Selectors
            ["MCP_BankLimitSel"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_BankLimitSel",
                DisplayName = "Bank Limit",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Auto", [1] = "5", [2] = "10", [3] = "15", [4] = "20", [5] = "25" }
            },
            ["MCP_HDGDialMode"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_HDGDial_Mode",
                DisplayName = "HDG/TRK Mode",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "HDG", [1] = "TRK" }
            },
            ["MCP_VSDialMode"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_VSDial_Mode",
                DisplayName = "VS/FPA Mode",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "VS", [1] = "FPA" }
            },

            // MCP — Mode engage buttons (momentary)
            ["MCP_LNAV"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunLNAV",
                DisplayName = "LNAV",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_VNAV"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunVNAV",
                DisplayName = "VNAV",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_FLCH"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunFLCH",
                DisplayName = "FLCH",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_HDG_HOLD"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunHDG_HOLD",
                DisplayName = "HDG HOLD",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_VS_FPA"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunVS_FPA",
                DisplayName = "VS/FPA",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_ALT_HOLD"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunALT_HOLD",
                DisplayName = "ALT HOLD",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_LOC"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunLOC",
                DisplayName = "LOC",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_APP"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunAPP",
                DisplayName = "APP",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_AT"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunAT",
                DisplayName = "A/T",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_CLB_CON"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_CLB_CON_Sw_Pushed",
                DisplayName = "CLB CON",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["MCP_AP_L"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunAP_0",
                DisplayName = "AP Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_AP_R"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_annunAP_1",
                DisplayName = "AP Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Engaged" }
            },
            ["MCP_SpeedPush"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_Speeed_Sw_Pushed",
                DisplayName = "Speed Push",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["MCP_HeadingPush"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_Heading_Sw_Pushed",
                DisplayName = "Heading Push",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["MCP_AltitudePush"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_Altitude_Sw_Pushed",
                DisplayName = "Altitude Push",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["MCP_IAS_MACH_Toggle"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_IAS_MACH_Toggle_Sw_Pushed",
                DisplayName = "IAS/MACH Toggle",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["MCP_HDG_TRK_Toggle"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_HDG_TRK_Toggle_Sw_Pushed",
                DisplayName = "HDG/TRK Toggle",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["MCP_VS_FPA_Toggle"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_VS_FPA_Toggle_Sw_Pushed",
                DisplayName = "VS/FPA Toggle",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },

            ["MCP_CRS_L_Push"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_CRS_L_Push",
                DisplayName = "Course Left Push",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["MCP_CRS_R_Push"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_CRS_R_Push",
                DisplayName = "Course Right Push",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },

            // MCP — Annunciators (monitored, not in panel controls)
            // MCP — Display state variables (monitored, not in panel controls)
            ["MCP_IASBlank"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_IASBlank",
                DisplayName = "IAS Blank",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["MCP_VertSpeedBlank"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_VertSpeedBlank",
                DisplayName = "Vertical Speed Blank",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["MCP_FPA"] = new SimConnect.SimVarDefinition
            {
                Name = "MCP_FPA",
                DisplayName = "Flight Path Angle",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },

            // =================================================================
            // GLARESHIELD — DISPLAY SELECT PANEL (DSP)
            // =================================================================
            ["DSP_L_INBD"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_L_INBD_Sw",
                DisplayName = "L INBD",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_R_INBD"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_R_INBD_Sw",
                DisplayName = "R INBD",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_LWR_CTR"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_LWR_CTR_Sw",
                DisplayName = "LWR CTR",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_ENG"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_ENG_Sw",
                DisplayName = "ENG",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_STAT"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_STAT_Sw",
                DisplayName = "STAT",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_ELEC"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_ELEC_Sw",
                DisplayName = "ELEC",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_HYD"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_HYD_Sw",
                DisplayName = "HYD",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_FUEL"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_FUEL_Sw",
                DisplayName = "FUEL",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_AIR"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_AIR_Sw",
                DisplayName = "AIR",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_DOOR"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_DOOR_Sw",
                DisplayName = "DOOR",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_GEAR"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_GEAR_Sw",
                DisplayName = "GEAR",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_FCTL"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_FCTL_Sw",
                DisplayName = "FCTL",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_CAM"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_CAM_Sw",
                DisplayName = "CAM",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_CHKL"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_CHKL_Sw",
                DisplayName = "CHKL",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_COMM"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_COMM_Sw",
                DisplayName = "COMM",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_NAV"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_NAV_Sw",
                DisplayName = "NAV",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["DSP_CANC_RCL"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_CANC_RCL_Sw",
                DisplayName = "CANC/RCL",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true,
                IsMomentary = true
            },
            // DSP — Annunciators (monitored, not in panel controls)
            ["DSP_annunL_INBD"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_annunL_INBD",
                DisplayName = "L INBD Annunciator",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["DSP_annunR_INBD"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_annunR_INBD",
                DisplayName = "R INBD Annunciator",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["DSP_annunLWR_CTR"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_annunLWR_CTR",
                DisplayName = "LWR CTR Annunciator",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // GLARESHIELD — WARNING
            // =================================================================
            ["WARN_Reset_L"] = new SimConnect.SimVarDefinition
            {
                Name = "WARN_Reset_Sw_Pushed_0",
                DisplayName = "Master Warning Reset Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["WARN_Reset_R"] = new SimConnect.SimVarDefinition
            {
                Name = "WARN_Reset_Sw_Pushed_1",
                DisplayName = "Master Warning Reset Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["WARN_annunMasterWarning_L"] = new SimConnect.SimVarDefinition
            {
                Name = "WARN_annunMASTER_WARNING_0",
                DisplayName = "Master Warning Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["WARN_annunMasterCaution_L"] = new SimConnect.SimVarDefinition
            {
                Name = "WARN_annunMASTER_CAUTION_0",
                DisplayName = "Master Caution Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // FORWARD PANEL — LANDING GEAR
            // =================================================================
            ["GEAR_Lever"] = new SimConnect.SimVarDefinition
            {
                Name = "GEAR_Lever",
                DisplayName = "Gear Lever",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Up", [1] = "Down" }
            },
            ["GEAR_LockOvrd"] = new SimConnect.SimVarDefinition
            {
                Name = "GEAR_LockOvrd_Sw",
                DisplayName = "Gear Lock Override",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Override" }
            },
            ["GEAR_AltnGearDown"] = new SimConnect.SimVarDefinition
            {
                Name = "GEAR_AltnGear_Sw_DOWN",
                DisplayName = "Alternate Gear Down",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Down" }
            },

            // =================================================================
            // FORWARD PANEL — BRAKES
            // =================================================================
            ["BRAKES_AutobrakeSelector"] = new SimConnect.SimVarDefinition
            {
                Name = "BRAKES_AutobrakeSelector",
                DisplayName = "Autobrake Selector",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                // SDK PMDG_777X_SDK.h line 272: "0: RTO  1: OFF  2: DISARM  3: \"1\" ...".
                // The DISARM detent was MISSING here, so every label from index 2 up was one
                // step ahead of reality: selecting "4" wrote 5, which is autobrake 3 — the
                // ACARS/EICAS reported one setting lower than MSFSBA claimed, and landing
                // rollouts ran long against the calculated setting (user-reported, then
                // confirmed position-by-position against hardware via MobiFlight, including
                // that index 7 exists and is the top detent). Verified live 2026-08-01.
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "RTO", [1] = "Off", [2] = "Disarm", [3] = "1",
                    [4] = "2", [5] = "3", [6] = "4", [7] = "Max Auto"
                }
            },
            ["BRAKES_ParkingBrake"] = new SimConnect.SimVarDefinition
            {
                Name = "BRAKES_ParkingBrakeLeverOn",
                DisplayName = "Parking Brake",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["BRAKES_annunBRAKE_SOURCE"] = new SimConnect.SimVarDefinition
            {
                Name = "BRAKES_annunBRAKE_SOURCE",
                DisplayName = "Brake Source Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // FORWARD PANEL — GPWS
            // =================================================================
            ["GPWS_TerrInhibit"] = new SimConnect.SimVarDefinition
            {
                Name = "GPWS_TerrInhibitSw_OVRD",
                DisplayName = "GPWS Terrain Inhibit",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Override" }
            },
            ["GPWS_GearInhibit"] = new SimConnect.SimVarDefinition
            {
                Name = "GPWS_GearInhibitSw_OVRD",
                DisplayName = "GPWS Gear Inhibit",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Override" }
            },
            ["GPWS_FlapInhibit"] = new SimConnect.SimVarDefinition
            {
                Name = "GPWS_FlapInhibitSw_OVRD",
                DisplayName = "GPWS Flap Inhibit",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Override" }
            },
            ["GPWS_GSInhibit"] = new SimConnect.SimVarDefinition
            {
                Name = "GPWS_GSInhibit_Sw",
                DisplayName = "GPWS G/S Inhibit",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Inhibit" }
            },
            ["GPWS_RunwayOvrd"] = new SimConnect.SimVarDefinition
            {
                Name = "GPWS_RunwayOvrdSw_OVRD",
                DisplayName = "GPWS Runway Override",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Override" }
            },
            ["GPWS_annunGND_PROX_top"] = new SimConnect.SimVarDefinition
            {
                Name = "GPWS_annunGND_PROX_top",
                DisplayName = "GND PROX Top Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["GPWS_annunGND_PROX_bottom"] = new SimConnect.SimVarDefinition
            {
                Name = "GPWS_annunGND_PROX_bottom",
                DisplayName = "GND PROX Bottom Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // FORWARD PANEL — INSTRUMENTS
            // =================================================================
            ["ISP_Nav_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_Nav_L_Sw_CDU",
                DisplayName = "Nav Source Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "FMC", [1] = "VOR" }
            },
            ["ISP_DsplCtrl_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_DsplCtrl_L_Sw_Altn",
                DisplayName = "Display Control Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Altn" }
            },
            ["ISP_AirDataAtt_L"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_AirDataAtt_L_Sw_Altn",
                DisplayName = "Air Data Attitude Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Altn" }
            },
            ["ISP_Nav_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_Nav_R_Sw_CDU",
                DisplayName = "Nav Source Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "FMC", [1] = "VOR" }
            },
            ["ISP_DsplCtrl_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_DsplCtrl_R_Sw_Altn",
                DisplayName = "Display Control Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Altn" }
            },
            ["ISP_AirDataAtt_R"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_AirDataAtt_R_Sw_Altn",
                DisplayName = "Air Data Attitude Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Altn" }
            },
            ["ISP_DsplCtrl_C"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_DsplCtrl_C_Sw_Altn",
                DisplayName = "Display Control Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Altn" }
            },
            ["ISP_FMC_Selector"] = new SimConnect.SimVarDefinition
            {
                Name = "ISP_FMC_Selector",
                DisplayName = "FMC Selector",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Left", [1] = "Auto", [2] = "Right" }
            },
            ["DSP_InbdDspl_L"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_InbdDspl_L_Selector",
                DisplayName = "Inboard Display Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "ND", [1] = "NAV", [2] = "MFD", [3] = "EICAS" }
            },
            ["DSP_InbdDspl_R"] = new SimConnect.SimVarDefinition
            {
                Name = "DSP_InbdDspl_R_Selector",
                DisplayName = "Inboard Display Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "EICAS", [1] = "MFD", [2] = "ND", [3] = "PFD" }
            },
            ["EFIS_HdgRef"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_HdgRef_Sw_Norm",
                DisplayName = "Heading Reference",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "True", [1] = "Normal" }
            },
            ["EFIS_annunHdgRefTRUE"] = new SimConnect.SimVarDefinition
            {
                Name = "EFIS_annunHdgRefTRUE",
                DisplayName = "Heading Ref TRUE Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            // ISFD momentary buttons
            ["ISFD_Baro"] = new SimConnect.SimVarDefinition
            {
                Name = "ISFD_Baro_Sw_Pushed",
                DisplayName = "ISFD Baro",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["ISFD_RST"] = new SimConnect.SimVarDefinition
            {
                Name = "ISFD_RST_Sw_Pushed",
                DisplayName = "ISFD RST",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["ISFD_Minus"] = new SimConnect.SimVarDefinition
            {
                Name = "ISFD_Minus_Sw_Pushed",
                DisplayName = "ISFD Minus",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["ISFD_Plus"] = new SimConnect.SimVarDefinition
            {
                Name = "ISFD_Plus_Sw_Pushed",
                DisplayName = "ISFD Plus",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["ISFD_APP"] = new SimConnect.SimVarDefinition
            {
                Name = "ISFD_APP_Sw_Pushed",
                DisplayName = "ISFD APP",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["ISFD_HP_IN"] = new SimConnect.SimVarDefinition
            {
                Name = "ISFD_HP_IN_Sw_Pushed",
                DisplayName = "ISFD HP/IN",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },


            // =================================================================
            // PEDESTAL — CONTROL STAND
            // =================================================================
            // Speed-brake lever: announced in ProcessSimVarUpdate AND the Control
            // Stand lever COMBO, one key for both. Read from the lever's own
            // L-var switch_498_a (0-400: DOWN 0 / ARM 200 / half 300 / UP 400,
            // measured 2026-09-30), NOT the SDK's FCTL_Speedbrake_Lever byte:
            // that byte is a quarter of it TRUNCATED, so a lever a fraction past
            // ARM — spoilers already 34 percent up — still read exactly 50 and
            // was announced "Speed brake armed". The L-var sweeps between
            // detents while the lever moves, like the 737's switch_679_73X. The
            // combo keys are the rest values and the classifier seeds it with
            // the lever's position — Down short of ARM, and past ARM the nearest
            // DEPLOYED detent, never Armed (PmdgSpeedBrakeLever.NearestDetentValue).
            // One key matters: it is what MainForm's UI-echo suppression is
            // keyed on, so a pick is not spoken a second time as the lever
            // travels.
            // A pick is dispatched to the per-detent click events in
            // HandleUIVariableSet; the 777 has no flight-detent click (only
            // DOWN/ARM/50/UP), so four positions where the 737 has five.
            // NOTE: the open combo does NOT follow a lever moved by anything else
            // (the sim shortcut, auto speed brake) — ProcessSimVarUpdate handles
            // this var and MainForm's def-handled branch refreshes button labels
            // only. It re-reads the field whenever the panel is rebuilt.
            ["FCTL_Speedbrake"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_498_a",
                DisplayName = "Speed Brake",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = PmdgSpeedBrakeLever.ComboDescriptions(PmdgSpeedBrakeLever.B777),
                ValueToDescriptionKey = v => PmdgSpeedBrakeLever.NearestDetentValue(PmdgSpeedBrakeLever.B777, v, PmdgSpeedBrakeLever.B777SettleTolerance)
            },
            ["FCTL_Flaps"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_Flaps_Lever",
                DisplayName = "Flaps",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "Up", [1] = "1", [2] = "5", [3] = "15",
                    [4] = "20", [5] = "25", [6] = "30"
                }
            },
            ["FCTL_AltnFlapsArm"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_AltnFlaps_Sw_ARM",
                DisplayName = "Alternate Flaps Arm",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "Arm" }
            },
            ["FCTL_AltnFlapsControl"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_AltnFlaps_Control_Sw",
                DisplayName = "Alternate Flaps Control",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Retract", [1] = "Off", [2] = "Extend" }
            },
            ["FCTL_StabCutout_C"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_StabCutOutSw_C_NORMAL",
                DisplayName = "Stab Cutout Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Cutout", [1] = "Normal" }
            },
            ["FCTL_StabCutout_R"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_StabCutOutSw_R_NORMAL",
                DisplayName = "Stab Cutout Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Cutout", [1] = "Normal" }
            },
            ["FCTL_AltnPitch"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_AltnPitch_Lever",
                DisplayName = "Alternate Pitch Trim",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Nose Down", [1] = "Neutral", [2] = "Nose Up" }
            },
            ["ENG_FuelControl_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_FuelControl_Sw_RUN_0",
                DisplayName = "Fuel Control 1",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Cutoff", [1] = "Run" }
            },
            ["ENG_FuelControl_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_FuelControl_Sw_RUN_1",
                DisplayName = "Fuel Control 2",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Cutoff", [1] = "Run" }
            },

            ["ENG_TOGA_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_TOGA_1",
                DisplayName = "TOGA Switch 1",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["ENG_TOGA_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_TOGA_2",
                DisplayName = "TOGA Switch 2",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["ENG_ATDisengage_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_ATDisengage_1",
                DisplayName = "AT Disengage 1",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["ENG_ATDisengage_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_ATDisengage_2",
                DisplayName = "AT Disengage 2",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },

            // =================================================================
            // FORWARD PANEL — Yoke / Standby Instruments
            // =================================================================
            ["YOKE_APDisc"] = new SimConnect.SimVarDefinition
            {
                Name = "YOKE_APDisc",
                DisplayName = "Yoke AP Disconnect",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["STBY_ASI_Push"] = new SimConnect.SimVarDefinition
            {
                Name = "STBY_ASI_Push",
                DisplayName = "Standby ASI Push",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["STBY_ALT_Push"] = new SimConnect.SimVarDefinition
            {
                Name = "STBY_ALT_Push",
                DisplayName = "Standby Altimeter Push",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },

            // =================================================================
            // PEDESTAL — TRANSPONDER/TCAS
            // =================================================================
            ["XPDR_XpndrSelector"] = new SimConnect.SimVarDefinition
            {
                Name = "XPDR_XpndrSelector_R",
                DisplayName = "Transponder Selector",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "L", [1] = "R" }
            },
            ["XPDR_AltSource"] = new SimConnect.SimVarDefinition
            {
                Name = "XPDR_AltSourceSel_ALTN",
                DisplayName = "Altitude Source",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Normal", [1] = "Altn" }
            },
            ["XPDR_ModeSel"] = new SimConnect.SimVarDefinition
            {
                Name = "XPDR_ModeSel",
                DisplayName = "Mode Selector",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "Stby", [1] = "Alt Rptg Off", [2] = "Xpndr",
                    [3] = "TA Only", [4] = "TA/RA"
                }
            },
            ["XPDR_Ident"] = new SimConnect.SimVarDefinition
            {
                Name = "XPDR_Ident_Sw_Pushed",
                DisplayName = "IDENT",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["XPDR_Test"] = new SimConnect.SimVarDefinition
            {
                Name = "XPDR_Test",
                DisplayName = "TCAS Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["WXR_Test"] = new SimConnect.SimVarDefinition
            {
                Name = "WXR_Test",
                DisplayName = "Weather Radar Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["TRANSPONDER_CODE_SET"] = new SimConnect.SimVarDefinition
            {
                Name = "TRANSPONDER CODE:1",
                DisplayName = "Squawk Code",
                Type = SimConnect.SimVarType.SimVar,
                Units = "BCO16",
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },

            // =================================================================
            // PEDESTAL — COMMUNICATION
            // =================================================================
            ["COMM_RadioTransfer_1"] = new SimConnect.SimVarDefinition
            {
                Name = "COMM_RadioTransfer_Sw_Pushed_0",
                DisplayName = "Radio Transfer 1",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["COMM_RadioTransfer_2"] = new SimConnect.SimVarDefinition
            {
                Name = "COMM_RadioTransfer_Sw_Pushed_1",
                DisplayName = "Radio Transfer 2",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            ["COMM_RadioTransfer_3"] = new SimConnect.SimVarDefinition
            {
                Name = "COMM_RadioTransfer_Sw_Pushed_2",
                DisplayName = "Radio Transfer 3",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                RenderAsButton = true
            },
            // =================================================================
            // PEDESTAL — CDU
            // =================================================================
            ["CDU_OpenCDU"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_OpenCDU",
                DisplayName = "Open CDU",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                IsAnnounced = false,
                RenderAsButton = true
            },
            // CDU array index convention: 0=Captain(L), 1=F/O(R), 2=Observer(C)
            ["CDU_BrtKnob_L"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_BrtKnob_0",
                DisplayName = "CDU Brightness Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["CDU_BrtKnob_C"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_BrtKnob_2",
                DisplayName = "CDU Brightness Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["CDU_BrtKnob_R"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_BrtKnob_1",
                DisplayName = "CDU Brightness Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            // CDU annunciators
            ["CDU_annunEXEC_L"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunEXEC_0",
                DisplayName = "CDU EXEC Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunEXEC_C"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunEXEC_2",
                DisplayName = "CDU EXEC Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunEXEC_R"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunEXEC_1",
                DisplayName = "CDU EXEC Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunFAIL_L"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunFAIL_0",
                DisplayName = "CDU FAIL Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunFAIL_C"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunFAIL_2",
                DisplayName = "CDU FAIL Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunFAIL_R"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunFAIL_1",
                DisplayName = "CDU FAIL Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunMSG_L"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunMSG_0",
                DisplayName = "CDU MSG Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunMSG_C"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunMSG_2",
                DisplayName = "CDU MSG Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunMSG_R"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunMSG_1",
                DisplayName = "CDU MSG Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunOFST_L"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunOFST_0",
                DisplayName = "CDU OFST Left",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunOFST_C"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunOFST_2",
                DisplayName = "CDU OFST Center",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },
            ["CDU_annunOFST_R"] = new SimConnect.SimVarDefinition
            {
                Name = "CDU_annunOFST_1",
                DisplayName = "CDU OFST Right",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // PEDESTAL — EICAS EVENT RECORD
            // =================================================================
            ["EICAS_EventRcd"] = new SimConnect.SimVarDefinition
            {
                Name = "EICAS_EventRcd_Sw_Pushed",
                DisplayName = "EICAS Event Record",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },

            // =================================================================
            // OVERHEAD — AIR CONDITIONING RESET
            // =================================================================
            ["AIR_AirCondReset"] = new SimConnect.SimVarDefinition
            {
                Name = "AIR_AirCondReset_Sw_Pushed",
                DisplayName = "Air Cond Reset",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },

            // =================================================================
            // PEDESTAL — FLIGHT CONTROLS (TRIM)
            // =================================================================
            ["FCTL_AileronTrim"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_AileronTrim_Switches",
                DisplayName = "Aileron Trim",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "Left Wing Down", [1] = "Neutral", [2] = "Right Wing Down"
                }
            },
            ["FCTL_RudderTrim"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_RudderTrim_Knob",
                DisplayName = "Rudder Trim",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "Nose Left", [1] = "Neutral", [2] = "Nose Right"
                }
            },

            // =================================================================
            // PEDESTAL — FLIGHT CONTROLS (RUDDER TRIM CANCEL)
            // =================================================================
            ["FCTL_RudderTrimCancel"] = new SimConnect.SimVarDefinition
            {
                Name = "FCTL_RudderTrimCancel_Sw_Pushed",
                DisplayName = "Rudder Trim Cancel",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },

            // =================================================================
            // PEDESTAL — EVACUATION
            // =================================================================
            ["EVAC_Command"] = new SimConnect.SimVarDefinition
            {
                Name = "EVAC_Command_Sw_ON",
                DisplayName = "Evacuation Command",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" }
            },
            ["EVAC_HornShutoff"] = new SimConnect.SimVarDefinition
            {
                Name = "EVAC_HornSutOff_Sw_Pulled",
                DisplayName = "Evacuation Horn Shutoff",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["EVAC_PressToTest"] = new SimConnect.SimVarDefinition
            {
                Name = "EVAC_PressToTest_Sw_Pressed",
                DisplayName = "Evacuation Press to Test",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true,
            },
            ["EVAC_annunLight"] = new SimConnect.SimVarDefinition
            {
                Name = "EVAC_LightIlluminated",
                DisplayName = "Evacuation Light",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                OnlyAnnounceValueDescriptionMatches = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "off", [1] = "on" }
            },

            // =================================================================
            // PEDESTAL — CALL PANEL
            // =================================================================
            ["CALL_Ground"] = new SimConnect.SimVarDefinition
            {
                Name = "CALL_Ground",
                DisplayName = "Call Ground",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["CALL_CrewRest"] = new SimConnect.SimVarDefinition
            {
                Name = "CALL_CrewRest",
                DisplayName = "Call Crew Rest",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["CALL_Suprnmry"] = new SimConnect.SimVarDefinition
            {
                Name = "CALL_Suprnmry",
                DisplayName = "Call Supernumerary",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["CALL_Cargo"] = new SimConnect.SimVarDefinition
            {
                Name = "CALL_Cargo",
                DisplayName = "Call Cargo",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["CALL_CargoAudio"] = new SimConnect.SimVarDefinition
            {
                Name = "CALL_CargoAudio",
                DisplayName = "Call Cargo Audio",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },
            ["CALL_MainDeckAlert"] = new SimConnect.SimVarDefinition
            {
                Name = "CALL_MainDeckAlert",
                DisplayName = "Main Deck Alert",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Never,
                RenderAsButton = true,
                IsMomentary = true
            },

            // =================================================================
            // DOORS
            // =================================================================
            ["DOOR_Entry_1L"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_0",
                DisplayName = "Entry 1L",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_1R"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_1",
                DisplayName = "Entry 1R",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_2L"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_2",
                DisplayName = "Entry 2L",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_2R"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_3",
                DisplayName = "Entry 2R",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_3L"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_4",
                DisplayName = "Entry 3L",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_3R"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_5",
                DisplayName = "Entry 3R",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_4L"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_6",
                DisplayName = "Entry 4L",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_4R"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_7",
                DisplayName = "Entry 4R",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_5L"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_8",
                DisplayName = "Entry 5L",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Entry_5R"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_9",
                DisplayName = "Entry 5R",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Cargo_Fwd"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_10",
                DisplayName = "Cargo Forward",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Cargo_Aft"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_11",
                DisplayName = "Cargo Aft",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Cargo_Bulk"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_12",
                DisplayName = "Cargo Bulk",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Cargo_Main"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_13",
                DisplayName = "Cargo Main",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_Fwd_Access"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_14",
                DisplayName = "Forward Access",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_EE_Access"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_state_15",
                DisplayName = "E/E Access",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [1] = "Closed", [2] = "Closed and Armed", [3] = "Closing", [4] = "Opening" }
            },
            ["DOOR_CockpitDoor"] = new SimConnect.SimVarDefinition
            {
                Name = "DOOR_CockpitDoorOpen",
                DisplayName = "Cockpit Door",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },

            // FMC DATA (background monitoring — no panel placement)
            ["FMC_V1"] = new SimConnect.SimVarDefinition
            {
                Name = "FMC_V1",
                DisplayName = "V1",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["FMC_VR"] = new SimConnect.SimVarDefinition
            {
                Name = "FMC_VR",
                DisplayName = "VR",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["FMC_V2"] = new SimConnect.SimVarDefinition
            {
                Name = "FMC_V2",
                DisplayName = "V2",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["FMC_CruiseAlt"] = new SimConnect.SimVarDefinition
            {
                Name = "FMC_CruiseAlt",
                DisplayName = "Cruise Altitude",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            // Gross weight for the CALCULATED flap maneuvering speeds (Pmdg777FlapSpeeds;
            // the bugs are exposed nowhere). OnRequest, never a stream, as
            // PMDG737_FLAP_SPEEDS_GW: the Shift+1..5 readout reads it fresh per press
            // (AnnounceFlapManeuverSpeed).
            ["PMDG777_FLAP_SPEEDS_GW"] = new SimConnect.SimVarDefinition
            {
                Name = "TOTAL WEIGHT",
                DisplayName = "Gross Weight (flap speeds)",
                Type = SimConnect.SimVarType.SimVar,
                Units = "pounds",
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
            },

            // Altimeter setting — read from SimConnect for reliable STD detection
            ["ALTIMETER_SETTING"] = new SimConnect.SimVarDefinition
            {
                Name = "KOHLSMAN SETTING HG",
                DisplayName = "Altimeter Setting",
                Type = SimConnect.SimVarType.SimVar,
                Units = "inHg",
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true  // Required for continuous monitoring cache; suppressed in ProcessSimVarUpdate
            },

            // MONITORING ENHANCEMENTS (background — no panel placement)
            ["MON_APURunning"] = new SimConnect.SimVarDefinition
            {
                Name = "APURunning",
                DisplayName = "APU",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Shut Down", [1] = "Running" }
            },
            ["MON_IRS_Aligned"] = new SimConnect.SimVarDefinition
            {
                Name = "IRS_aligned",
                DisplayName = "IRS",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Not Aligned", [1] = "Aligned" }
            },
            ["MON_ENG_StartValve_1"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_StartValve_0",
                DisplayName = "Engine 1 Start Valve",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },
            ["MON_ENG_StartValve_2"] = new SimConnect.SimVarDefinition
            {
                Name = "ENG_StartValve_1",
                DisplayName = "Engine 2 Start Valve",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },
            ["MON_WheelChocks"] = new SimConnect.SimVarDefinition
            {
                Name = "WheelChocksSet",
                DisplayName = "Wheel Chocks",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Removed", [1] = "Set" }
            },
            ["MON_GroundConn"] = new SimConnect.SimVarDefinition
            {
                Name = "GroundConnAvailable",
                DisplayName = "Ground Connections",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Not Available", [1] = "Available" }
            },

            // BRAKES — panel control

            // FUEL QUANTITY (continuous monitoring for hotkey reads — no auto announcements)
            ["MON_FUEL_QtyLeft"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_QtyLeft",
                DisplayName = "Fuel Left Tank",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = false
            },
            ["MON_FUEL_QtyCenter"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_QtyCenter",
                DisplayName = "Fuel Center Tank",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = false
            },
            ["MON_FUEL_QtyRight"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_QtyRight",
                DisplayName = "Fuel Right Tank",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = false
            },
            ["MON_FUEL_QtyAux"] = new SimConnect.SimVarDefinition
            {
                Name = "FUEL_QtyAux",
                DisplayName = "Fuel Aux Tank",
                Type = SimConnect.SimVarType.PMDGVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = false
            },

            // =================================================================
            // RADIO — COM1/COM2 Frequencies (standard SimConnect, not PMDG SDK)
            // =================================================================
            ["COM1_ActiveFreq"] = new SimConnect.SimVarDefinition
            {
                Name = "COM ACTIVE FREQUENCY:1",
                DisplayName = "COM1 Active",
                Type = SimConnect.SimVarType.SimVar,
                Units = "MHz",
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true
            },
            ["COM_STANDBY_FREQUENCY_SET:1"] = new SimConnect.SimVarDefinition
            {
                Name = "COM STANDBY FREQUENCY:1",
                DisplayName = "COM1 Standby",
                Type = SimConnect.SimVarType.SimVar,
                Units = "MHz",
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["COM1_RADIO_SWAP"] = new SimConnect.SimVarDefinition
            {
                Name = "COM_STBY_RADIO_SWAP",
                DisplayName = "COM1 Swap",
                Type = SimConnect.SimVarType.Event,
                RenderAsButton = true,
                IsMomentary = true,
                HelpText = "Swap COM1 active and standby frequencies"
            },
            ["COM2_ActiveFreq"] = new SimConnect.SimVarDefinition
            {
                Name = "COM ACTIVE FREQUENCY:2",
                DisplayName = "COM2 Active",
                Type = SimConnect.SimVarType.SimVar,
                Units = "MHz",
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                PreventTextInput = true
            },
            ["COM_STANDBY_FREQUENCY_SET:2"] = new SimConnect.SimVarDefinition
            {
                Name = "COM STANDBY FREQUENCY:2",
                DisplayName = "COM2 Standby",
                Type = SimConnect.SimVarType.SimVar,
                Units = "MHz",
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true
            },
            ["COM2_RADIO_SWAP"] = new SimConnect.SimVarDefinition
            {
                Name = "COM2_RADIO_SWAP",
                DisplayName = "COM2 Swap",
                Type = SimConnect.SimVarType.Event,
                RenderAsButton = true,
                IsMomentary = true,
                HelpText = "Swap COM2 active and standby frequencies"
            },

            // =================================================================
            // BORIS / xBAW AUDIO WORKS SOUNDPACK
            // -----------------------------------------------------------------
            // RESOLVED: the ~100 ms blink-then-revert was diagnosed via live
            // SimConnect testing — these switch_NNN_a L-vars are PMDG SDK-owned
            // read-back mirrors. PMDG rewrites them from the real switch state
            // every frame, so a raw SetLVar never sticks (confirmed: writing
            // switch_622_a = 0 read back as 100 the same frame). They are
            // driven correctly via K:ROTOR_BRAKE with PMDG's <index><action>
            // encoding — see the xBAW handler block in HandleUIVariableSet
            // (search "1b. xBAW"). Encodings cross-checked against the
            // FSCopilot PMDG 777 profile. The earlier MOUSE_FLAG_LEFTSINGLE
            // attempt failed because it was still a direct write, not a
            // ROTOR_BRAKE event. Keep these as LVar reads (the combo reflects
            // PMDG's authoritative state); the write path is the event.
            // =================================================================
            // Continuous + IsAnnounced: the actual state is PMDG-owned and can
            // change without a direct combo interaction (the ROTOR_BRAKE click
            // landing, FSCopilot re-syncing it in shared cockpit, or PMDG
            // reverting a stale write). Auto-announce confirms what the switch
            // actually did — "Headphone Simulation: On/Off" — rather than
            // leaving the pilot guessing whether the toggle stuck.
            ["switch_622_a"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_622_a",
                DisplayName = "Headphone Simulation",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [100] = "On" }
            },
            // Passenger chatter — controlled via switch_623_a (CAB AUDIO
            // SELECTOR), NOT switch_49_a. The soundset gates paxchatter_2024 on
            // THREE conditions (verified across every passenger variant: 200ER
            // GE/PW/RR, 200LR, 300ER; 777F is cargo, no chatter):
            //   <Requires switch_49_a  >= 50>   emergency-exit-lights index
            //   <Requires switch_623_a <= 0>    CAB AUDIO SELECTOR
            //   PAYLOAD STATION WEIGHT:2 >= 100 (pax loaded)
            // switch_49_a is the emergency-exit-lights switch — its NORMAL
            // flight position is ARMED (>= 50), so that gate is satisfied
            // without action. MSFSBA must NOT drive switch_49_a: it's a safety
            // system, and moving it (the previous "Passenger Ambience" control,
            // via ROTOR_BRAKE 4907/4908) toggled the real emergency exit lights
            // as a side effect — never the intended chatter lever. The clean,
            // safety-neutral lever is switch_623_a: <= 0 → chatter audible,
            // > 0 → chatter muted (it's just a flight-deck audio listening
            // selector). So we present "Passenger Chatter" backed by
            // switch_623_a with INVERTED semantics: selector 0 = chatter On,
            // selector 100 = chatter Off (muted). Driven via K:ROTOR_BRAKE
            // 62301 (FSCopilot encoding, same single-click family as 622),
            // because switch_623_a is also a PMDG SDK-owned read-back that
            // reverts a raw SetLVar within a frame.
            ["switch_623_a"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_623_a",
                DisplayName = "Passenger Chatter",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                // 0 = chatter audible (On), >0 = muted (Off). Combo sorts by
                // key, so {0:On,100:Off} would list On first. ReverseDisplayOrder
                // flips it to Off-then-On so the combo matches every other
                // MSFSBA on/off combo (Off at the top), despite On being the
                // default/zero value here.
                ReverseDisplayOrder = true,
                ValueDescriptions = new Dictionary<double, string>
                {
                    [0] = "On", [100] = "Off"
                }
            },
            ["switch_319_a"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_319_a",
                DisplayName = "Hydraulic Pump Model",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.Continuous,
                IsAnnounced = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Vickers 1", [100] = "Vickers 2" }
            },

            // =================================================================
            // COCKPIT FURNITURE (Cockpit section — Captain/FO Seat, Windows
            // and Shades, Doors and Tables). All live-verified 2026-06-11 on
            // the 777-300ER. Two mechanism families:
            //
            // (a) PMDG SDK events with direct-position CDA params: armrests
            //     (switch_100N_a anim L:vars are SDK-OWNED read-backs — PMDG
            //     rewrites them from the real switch state every frame, same
            //     family as the xBAW switches, so a raw SetLVar reverts; the
            //     EVT_*_ARMREST_* event is the actuator and the L:var then
            //     follows for display). (Foot heaters were REMOVED — the xBAW
            //     Boris soundpack repurposes the CA FOOT HEATER knob / SDK
            //     switch 319 as its hydraulic-pump gate, so they cross-wired.)
            //
            // (b) Cockpit-model anim L:vars that ARE the pilot input (from
            //     77W_Cockpit_Behavior.xml): visors, worktables, shoulder
            //     heaters, window handle/clipboard, cockpit/crew doors,
            //     curtain, shades. Writes hold and the model/system follows
            //     (door_cockpit write flips the SDK DOOR_CockpitDoorOpen
            //     read-back; LEFT_SHOULDER_HEATER write moves the SDK
            //     AIR_ShoulderHeaterKnob field). These take MainForm's
            //     generic SetLVar fall-through — no event mapping needed.
            //     The sliding WINDOW itself is the one exception: no SDK
            //     event AND no plain write — see the WINDOW_CA/FO branch in
            //     HandleUIVariableSet (stock exit 17/18 + companion L:vars).
            // =================================================================
            ["switch_1006_a"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_1006_a",
                DisplayName = "Captain Armrest Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Down", [100] = "Up" }
            },
            ["switch_1007_a"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_1007_a",
                DisplayName = "Captain Armrest Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Down", [100] = "Up" }
            },
            ["switch_1008_a"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_1008_a",
                DisplayName = "First Officer Armrest Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Down", [100] = "Up" }
            },
            ["switch_1009_a"] = new SimConnect.SimVarDefinition
            {
                Name = "switch_1009_a",
                DisplayName = "First Officer Armrest Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Down", [100] = "Up" }
            },
            // Captain / First Officer Foot Heater controls REMOVED (2026-06). The xBAW
            // "Boris Audio Works" soundpack repurposes the CAPTAIN FOOT HEATER knob
            // (SDK switch 319) as its hydraulic-pump-model gate, so the foot-heater combo
            // and the Boris "Hydraulic Pump Model" combo (switch_319_a) drove the SAME
            // physical knob — selecting a Vickers model moved the foot heater and vice
            // versa (the reported cross-wiring). They are one control, so only the Boris
            // hydraulic-pump combo is exposed now; the FO foot heater was removed too for
            // symmetry. (Shoulder heaters below are independent and stay.)
            // Shoulder heaters are continuous 0-100 knobs; the named L:var IS
            // the input (write 60 -> SDK AIR_ShoulderHeaterKnob reads 60,
            // live-verified) — the old "continuous knobs cannot be controlled
            // via SDK" rule does not apply to cockpit-model L:var knobs.
            // Stepped combo because this branch has no slider control.
            ["SHOULDER_HEATER_CA"] = new SimConnect.SimVarDefinition
            {
                Name = "LEFT_SHOULDER_HEATER",
                DisplayName = "Captain Shoulder Heater",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [33] = "Low", [66] = "Medium", [100] = "High" }
            },
            ["SHOULDER_HEATER_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "RIGHT_SHOULDER_HEATER",
                DisplayName = "First Officer Shoulder Heater",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [33] = "Low", [66] = "Medium", [100] = "High" }
            },
            // Visor stow/unstow is a VISIBILITY mesh-swap with EXACT compares
            // in the model (`0 ==` shows the stowed mesh, `1 ==` the deployed
            // one) — any other value (e.g. 100) matches neither and the visor
            // VANISHES. These four combos are strictly 0/1; the slide combos
            // below are normal 0-100 anim positions.
            ["VISOR_CA_FRONT"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_L_front_stow_unstow",
                DisplayName = "Captain Front Visor",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Deployed" }
            },
            ["VISOR_CA_FRONT_SLIDE"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_L_front_drag",
                DisplayName = "Captain Front Visor Slide",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "0 percent", [25] = "25 percent", [50] = "50 percent", [75] = "75 percent", [100] = "100 percent" }
            },
            ["VISOR_CA_SIDE"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_L_side_stow_unstow",
                DisplayName = "Captain Side Visor",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Deployed" }
            },
            ["VISOR_CA_SIDE_SLIDE"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_L_side_drag",
                DisplayName = "Captain Side Visor Slide",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "0 percent", [25] = "25 percent", [50] = "50 percent", [75] = "75 percent", [100] = "100 percent" }
            },
            ["VISOR_FO_FRONT"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_R_front_stow_unstow",
                DisplayName = "First Officer Front Visor",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Deployed" }
            },
            ["VISOR_FO_FRONT_SLIDE"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_R_front_drag",
                DisplayName = "First Officer Front Visor Slide",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "0 percent", [25] = "25 percent", [50] = "50 percent", [75] = "75 percent", [100] = "100 percent" }
            },
            ["VISOR_FO_SIDE"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_R_side_stow_unstow",
                DisplayName = "First Officer Side Visor",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Deployed" }
            },
            ["VISOR_FO_SIDE_SLIDE"] = new SimConnect.SimVarDefinition
            {
                Name = "visor_R_side_drag",
                DisplayName = "First Officer Side Visor Slide",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "0 percent", [25] = "25 percent", [50] = "50 percent", [75] = "75 percent", [100] = "100 percent" }
            },
            // Windows: clipboard must be moved aside AND handle unlocked
            // before the window itself can move (the cockpit interlock).
            // The WINDOW_CA/FO combos auto-perform that sequence on Open.
            ["WINDOW_CLIPBOARD_CA"] = new SimConnect.SimVarDefinition
            {
                Name = "WindowClipboardCA",
                DisplayName = "Captain Window Clipboard",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Over window", [100] = "Moved aside" }
            },
            ["WINDOW_HANDLE_CA"] = new SimConnect.SimVarDefinition
            {
                Name = "WindowHandleCA",
                DisplayName = "Captain Window Handle",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Locked", [100] = "Unlocked" }
            },
            ["WINDOW_CA"] = new SimConnect.SimVarDefinition
            {
                Name = "Window_OpenClose_CA",
                DisplayName = "Captain Sliding Window",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },
            ["WINDOW_CLIPBOARD_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "WindowClipboardFO",
                DisplayName = "First Officer Window Clipboard",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Over window", [100] = "Moved aside" }
            },
            ["WINDOW_HANDLE_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "WindowHandleFO",
                DisplayName = "First Officer Window Handle",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Locked", [100] = "Unlocked" }
            },
            ["WINDOW_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "Window_OpenClose_FO",
                DisplayName = "First Officer Sliding Window",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [1] = "Open" }
            },
            ["SHADE_LF"] = new SimConnect.SimVarDefinition
            {
                Name = "7X7X_shade_LF",
                DisplayName = "Window Shade Left Forward",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Extended" }
            },
            ["SHADE_LR"] = new SimConnect.SimVarDefinition
            {
                Name = "7X7X_shade_LR",
                DisplayName = "Window Shade Left Rear",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Extended" }
            },
            ["SHADE_RF"] = new SimConnect.SimVarDefinition
            {
                Name = "7X7X_shade_RF",
                DisplayName = "Window Shade Right Forward",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Extended" }
            },
            ["SHADE_RR"] = new SimConnect.SimVarDefinition
            {
                Name = "7X7X_shade_RR",
                DisplayName = "Window Shade Right Rear",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [1] = "Extended" }
            },
            ["DOOR_COCKPIT"] = new SimConnect.SimVarDefinition
            {
                Name = "door_cockpit",
                DisplayName = "Cockpit Door",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [100] = "Open" }
            },
            ["DOOR_CREW_LEFT"] = new SimConnect.SimVarDefinition
            {
                Name = "door_crew_area_left",
                DisplayName = "Crew Rest Door Left",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [100] = "Open" }
            },
            ["DOOR_CREW_RIGHT"] = new SimConnect.SimVarDefinition
            {
                Name = "door_crew_area_right",
                DisplayName = "Crew Rest Door Right",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Closed", [100] = "Open" }
            },
            ["CURTAIN_COCKPIT"] = new SimConnect.SimVarDefinition
            {
                Name = "curtain_cockpit",
                DisplayName = "Cockpit Curtain",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Open", [100] = "Drawn" }
            },
            ["WORKTABLE_CA"] = new SimConnect.SimVarDefinition
            {
                Name = "worktable_ca",
                DisplayName = "Captain Worktable",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [100] = "Deployed" }
            },
            ["WORKTABLE_FO"] = new SimConnect.SimVarDefinition
            {
                Name = "worktable_fo",
                DisplayName = "First Officer Worktable",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [100] = "Deployed" }
            },
            ["WORKTABLE_OBS_L"] = new SimConnect.SimVarDefinition
            {
                Name = "worktable_obs_l",
                DisplayName = "Left Observer Worktable",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [100] = "Deployed" }
            },
            ["WORKTABLE_OBS_R"] = new SimConnect.SimVarDefinition
            {
                Name = "worktable_obs_r",
                DisplayName = "Right Observer Worktable",
                Type = SimConnect.SimVarType.LVar,
                UpdateFrequency = SimConnect.UpdateFrequency.OnRequest,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Stowed", [100] = "Deployed" }
            },
        };
    }

    // =========================================================================
    // Panel Controls — scaffold (populated in Tasks 6-8)
    // =========================================================================

    protected override Dictionary<string, List<string>> BuildPanelControls()
    {
        return new Dictionary<string, List<string>>
        {
            // Displays — accessible synoptic read-out: page selector + read-only status box
            ["System Display"] = new List<string> { "PMDG777_SD_PAGE" },

            // Overhead — Electrical
            ["Electrical"] = new List<string>
            {
                "ELEC_Battery", "ELEC_APUGen", "ELEC_APU_Selector", "ELEC_APU_Start",
                "ELEC_ExtPwrPrim", "ELEC_ExtPwrSec",
                "ELEC_BusTie_1", "ELEC_BusTie_2",
                "ELEC_Gen_1", "ELEC_Gen_2",
                "ELEC_BackupGen_1", "ELEC_BackupGen_2",
                "ELEC_IDGDisc_1", "ELEC_IDGDisc_2",
                "ELEC_CabUtil", "ELEC_IFEPassSeats", "ELEC_StandbyPwr",
                "ELEC_GndTest"
            },

            // Overhead — Hydraulic
            ["Hydraulic"] = new List<string>
            {
                // Listed in panel order, left to right, so tabbing traces the
                // real overhead: the labels name positions, so the traversal
                // has to agree with them.
                // PRIMARY row: L ENG, C1 ELEC, C2 ELEC, R ENG
                "HYD_PrimEngPump_1", "HYD_PrimElecPump_1",
                "HYD_PrimElecPump_2", "HYD_PrimEngPump_2",
                // DEMAND row:  L ELEC, C1 AIR, C2 AIR, R ELEC
                "HYD_DemandElecPump_1", "HYD_DemandAirPump_1",
                "HYD_DemandAirPump_2", "HYD_DemandElecPump_2",
                "HYD_RAT"
            },

            // Overhead — Fuel
            ["Fuel"] = new List<string>
            {
                "FUEL_FwdPump_1", "FUEL_FwdPump_2",
                "FUEL_AftPump_1", "FUEL_AftPump_2",
                "FUEL_CtrPump_1", "FUEL_CtrPump_2",
                "FUEL_CrossfeedFwd", "FUEL_CrossfeedAft",
                "FUEL_JettisonNozzleL", "FUEL_JettisonNozzleR",
                "FUEL_JettisonArm", "FUEL_FuelToRemainPulled",
                "FUEL_AuxPump"
            },

            // Overhead — Engines
            ["Engines"] = new List<string>
            {
                "ENG_EECMode_L", "ENG_EECMode_R",
                "ENG_Autostart",
                "ENG_StartSelector_L", "ENG_FuelControl_1",
                "ENG_StartSelector_R", "ENG_FuelControl_2"
            },

            // Overhead — Bleed Air
            ["Bleed Air"] = new List<string>
            {
                "AIR_EngBleed_1", "AIR_EngBleed_2", "AIR_APUBleed",
                "AIR_IsolationValve_L", "AIR_IsolationValve_R", "AIR_CtrIsolationValve"
            },

            // Overhead — Air Conditioning
            ["Air Conditioning"] = new List<string>
            {
                "AIR_Pack_1", "AIR_Pack_2",
                "AIR_TrimAir_1", "AIR_TrimAir_2",
                "AIR_RecircFanUpper", "AIR_RecircFanLower",
                "AIR_EquipCooling", "AIR_Gasper", "AIR_AltnVent",
                "AIR_TempKnobFlightDeck", "AIR_TempKnobCabin",
                "AIR_CargoTempAftSel", "AIR_CargoTempBulkSel",
                "AIR_CargoTempKnobMainDeckFwd", "AIR_CargoTempKnobMainDeckAft",
                "AIR_CargoTempKnobLowerFwd", "AIR_CargoTempKnobLowerAft",
                "AIR_AirCondReset",
                "AIR_MainDeckFlow"
            },

            // Overhead — Pressurization
            ["Pressurization"] = new List<string>
            {
                "AIR_OutflowValveFwd", "AIR_OutflowValveAft",
                "AIR_LdgAltPulled",
                "AIR_OutflowValve_Fwd", "AIR_OutflowValve_Aft"
            },

            // Overhead — Anti-Ice
            ["Anti-Ice"] = new List<string>
            {
                "ICE_WindowHeat_1", "ICE_WindowHeat_2", "ICE_WindowHeat_3", "ICE_WindowHeat_4",
                "ICE_WingAntiIce", "ICE_EngAntiIce_1", "ICE_EngAntiIce_2"
            },

            // Overhead — Fire
            ["Fire"] = new List<string>
            {
                "FIRE_CargoFireArmFwd", "FIRE_CargoFireArmAft", "FIRE_CargoFireArmMainDeck",
                "FIRE_CargoFireDisch", "FIRE_CargoDepr", "FIRE_FireOvhtTest",
                "FIRE_APUHandle", "FIRE_APUHandleUnlock"
            },

            // Overhead — Lights
            ["Lights"] = new List<string>
            {
                "LTS_LandingLightL", "LTS_LandingLightR", "LTS_LandingLightNose",
                "LTS_RunwayTurnoffL", "LTS_RunwayTurnoffR",
                "LTS_Taxi", "LTS_Strobe", "LTS_Beacon",
                "LTS_NAV", "LTS_Logo", "LTS_Wing", "LTS_Storm",
                "LTS_CameraLights"
            },

            // Overhead — Signs
            ["Signs"] = new List<string>
            {
                "SIGNS_NoSmoking", "SIGNS_SeatBelts"
            },

            // Overhead — Oxygen
            ["Oxygen"] = new List<string>
            {
                "OXY_PassOxygen", "OXY_Suprnmry",
                "OXY_TestReset_L", "OXY_TestReset_R"
            },

            // Overhead — Wipers
            ["Wipers"] = new List<string>
            {
                "WIPERS_Left", "WIPERS_Right"
            },

            // Overhead — Panel Lighting
            ["Panel Lighting"] = new List<string>
            {
                "LTS_MasterBrightSw",
                "LTS_IndLightsTest",
                "LTS_EmerLights"
            },

            // Overhead — ADIRU
            ["ADIRU"] = new List<string>
            {
                "ADIRU_Switch"
            },

            // Overhead Maintenance — Flight Controls
            ["Flight Controls"] = new List<string>
            {
                "FCTL_WingHydValve_L", "FCTL_WingHydValve_R", "FCTL_WingHydValve_C",
                "FCTL_TailHydValve_L", "FCTL_TailHydValve_R", "FCTL_TailHydValve_C",
                "FCTL_PrimFltComputers",
                "FCTL_ThrustAsymComp"
            },

            // Overhead Maintenance — Backup Systems
            ["Backup Systems"] = new List<string>
            {
                "ICE_BackupWindowHeat_L", "ICE_BackupWindowHeat_R",
                "ELEC_TowingPower",
                "CVR_Test", "CVR_Erase"
            },

            // Overhead Maintenance — EEC/APU Maintenance
            ["EEC/APU Maintenance"] = new List<string>
            {
                "ENG_EECTest_L", "ENG_EECTest_R", "APU_PowerTest"
            },

            // Glareshield — EFIS Captain
            ["EFIS Captain"] = new List<string>
            {
                "EFIS_MinsSelBARO_Capt", "EFIS_BaroSelHPA_Capt",
                "EFIS_VORADFSel1_Capt", "EFIS_VORADFSel2_Capt",
                "EFIS_ModeSel_Capt", "EFIS_RangeSel_Capt",
                "EFIS_MinsRST_Capt", "EFIS_BaroSTD_Capt",
                "EFIS_ModeCTR_Capt", "EFIS_RangeTFC_Capt",
                "EFIS_WXR_Capt", "EFIS_STA_Capt", "EFIS_WPT_Capt",
                "EFIS_ARPT_Capt", "EFIS_DATA_Capt", "EFIS_POS_Capt", "EFIS_TERR_Capt",
                "EFIS_FPV_Capt", "EFIS_MTRS_Capt"
            },

            // Glareshield — EFIS First Officer
            ["EFIS First Officer"] = new List<string>
            {
                "EFIS_MinsSelBARO_FO", "EFIS_BaroSelHPA_FO",
                "EFIS_VORADFSel1_FO", "EFIS_VORADFSel2_FO",
                "EFIS_ModeSel_FO", "EFIS_RangeSel_FO",
                "EFIS_MinsRST_FO", "EFIS_BaroSTD_FO",
                "EFIS_ModeCTR_FO", "EFIS_RangeTFC_FO",
                "EFIS_WXR_FO", "EFIS_STA_FO", "EFIS_WPT_FO",
                "EFIS_ARPT_FO", "EFIS_DATA_FO", "EFIS_POS_FO", "EFIS_TERR_FO",
                "EFIS_FPV_FO", "EFIS_MTRS_FO"
            },

            // Glareshield — Mode Control Panel
            ["MCP"] = new List<string>
            {
                "MCP_AP_L", "MCP_AP_R", "MCP_FD_L", "MCP_FD_R",
                "MCP_ATArm_L", "MCP_ATArm_R", "MCP_AT",
                "MCP_LNAV", "MCP_HDG_HOLD", "MCP_LOC",
                "MCP_VNAV", "MCP_FLCH", "MCP_ALT_HOLD", "MCP_VS_FPA", "MCP_APP",
                "MCP_BankLimitSel", "MCP_DisengageBar"
            },

            // Glareshield — Display Select Panel
            ["Display Select Panel"] = new List<string>
            {
                "DSP_ENG", "DSP_STAT", "DSP_ELEC", "DSP_HYD", "DSP_FUEL",
                "DSP_AIR", "DSP_DOOR", "DSP_GEAR", "DSP_FCTL",
                "DSP_CHKL", "DSP_CANC_RCL"
            },

            // Forward Panel — Landing Gear
            ["Landing Gear"] = new List<string>
            {
                "GEAR_Lever", "GEAR_LockOvrd", "GEAR_AltnGearDown"
            },

            // Forward Panel — Brakes
            ["Brakes"] = new List<string>
            {
                "BRAKES_AutobrakeSelector", "BRAKES_ParkingBrake"
            },

            // Forward Panel — GPWS
            ["GPWS"] = new List<string>
            {
                "GPWS_TerrInhibit", "GPWS_GearInhibit", "GPWS_FlapInhibit",
                "GPWS_GSInhibit", "GPWS_RunwayOvrd"
            },

            // Forward Panel — Instruments
            ["Instruments"] = new List<string>
            {
                "ISP_Nav_L", "ISP_DsplCtrl_L", "ISP_AirDataAtt_L",
                "ISP_Nav_R", "ISP_DsplCtrl_R", "ISP_AirDataAtt_R",
                "ISP_DsplCtrl_C", "ISP_FMC_Selector",
                "DSP_InbdDspl_L", "DSP_InbdDspl_R",
                "EFIS_HdgRef",
                "ISFD_Baro", "ISFD_RST", "ISFD_Minus", "ISFD_Plus", "ISFD_APP", "ISFD_HP_IN",
                "STBY_ASI_Push", "STBY_ALT_Push"
            },

            // Pedestal — Control Stand
            ["Control Stand"] = new List<string>
            {
                "FCTL_Speedbrake",
                "FCTL_Flaps",
                "FCTL_AltnFlapsArm", "FCTL_AltnFlapsControl",
                "FCTL_StabCutout_C", "FCTL_StabCutout_R",
                "FCTL_AltnPitch", "FCTL_AileronTrim", "FCTL_RudderTrim", "FCTL_RudderTrimCancel",
                "BRAKES_ParkingBrake",
                "ENG_TOGA_1", "ENG_TOGA_2", "ENG_ATDisengage_1", "ENG_ATDisengage_2"
            },

            // Pedestal — Transponder/TCAS
            ["Transponder/TCAS"] = new List<string>
            {
                "XPDR_XpndrSelector", "XPDR_AltSource",
                "XPDR_ModeSel", "XPDR_Ident", "XPDR_Test",
                "TRANSPONDER_CODE_SET"
            },

            // Pedestal — Weather Radar (managed PWS test sequence)
            ["Weather Radar"] = new List<string>
            {
                "WXR_Test"
            },

            // Pedestal — CDU

            // Pedestal — Evacuation
            ["Evacuation"] = new List<string>
            {
                "EVAC_Command", "EVAC_HornShutoff", "EVAC_PressToTest"
            },

            // Pedestal — Warning
            ["Warning"] = new List<string>
            {
                "WARN_annunMasterWarning_L", "WARN_annunMasterCaution_L",
                "WARN_Reset_L", "WARN_Reset_R"
            },

            // Pedestal — Engine Fire
            ["Engine Fire"] = new List<string>
            {
                "FIRE_EngineHandleUnlock_1", "FIRE_EngineHandle_1",
                "FIRE_EngineHandleUnlock_2", "FIRE_EngineHandle_2"
            },

            // Pedestal — Radio
            ["Radio"] = new List<string>
            {
                "COM1_ActiveFreq", "COM_STANDBY_FREQUENCY_SET:1", "COM1_RADIO_SWAP",
                "COM2_ActiveFreq", "COM_STANDBY_FREQUENCY_SET:2", "COM2_RADIO_SWAP"
            },

            // Pedestal — Calls
            ["Calls"] = new List<string>
            {
                "CALL_Ground", "CALL_CrewRest", "CALL_Suprnmry",
                "CALL_Cargo", "CALL_CargoAudio", "CALL_MainDeckAlert",
                "COMM_ServiceInterphone"
            },

            // Pedestal — Boris Audio Works Soundpack
            // Verified against the soundset's preset sound.xml. xBAW can't
            // declare its own L-vars, so it repurposes three existing PMDG
            // switches as soundpack config gates:
            //   switch_622_a -> RTPC LOCALVAR_A20      : headset/cockpit-muffle
            //   switch_319_a -> RTPC HYD_OPTION        : hydraulic pump sound model
            //   switch_623_a -> chatter <Requires> <=0 : passenger chatter (CAB AUDIO SEL)
            // switch_49_a (emergency-exit-lights) is the OTHER chatter gate but
            // is deliberately NOT exposed — its normal flight position (ARMED)
            // already satisfies the gate and it must not be driven (safety
            // system). The chatter lever is switch_623_a, which is safety-
            // neutral. See the switch_623_a definition for the full gate logic.
            ["Boris Audio Works"] = new List<string>
            {
                "switch_622_a", "switch_623_a", "switch_319_a"
            },

            // Cockpit — furniture (seats/comfort, windows, doors, tables)
            ["Captain Seat"] = new List<string>
            {
                "switch_1006_a", "switch_1007_a",
                "SHOULDER_HEATER_CA",
                "VISOR_CA_FRONT", "VISOR_CA_FRONT_SLIDE",
                "VISOR_CA_SIDE", "VISOR_CA_SIDE_SLIDE"
            },
            ["First Officer Seat"] = new List<string>
            {
                "switch_1008_a", "switch_1009_a",
                "SHOULDER_HEATER_FO",
                "VISOR_FO_FRONT", "VISOR_FO_FRONT_SLIDE",
                "VISOR_FO_SIDE", "VISOR_FO_SIDE_SLIDE"
            },
            ["Windows and Shades"] = new List<string>
            {
                "WINDOW_CLIPBOARD_CA", "WINDOW_HANDLE_CA", "WINDOW_CA",
                "WINDOW_CLIPBOARD_FO", "WINDOW_HANDLE_FO", "WINDOW_FO",
                "SHADE_LF", "SHADE_LR", "SHADE_RF", "SHADE_RR"
            },
            ["Doors and Tables"] = new List<string>
            {
                "DOOR_COCKPIT", "DOOR_CREW_LEFT", "DOOR_CREW_RIGHT", "CURTAIN_COCKPIT",
                "WORKTABLE_CA", "WORKTABLE_FO", "WORKTABLE_OBS_L", "WORKTABLE_OBS_R"
            },

        };
    }

    // =========================================================================
    // Optional overrides — stubs
    // =========================================================================

    public override Dictionary<string, List<string>> GetPanelDisplayVariables()
        => new() { ["System Display"] = new List<string> { SdPageKey } };
    public override Dictionary<string, string> GetButtonStateMapping() => new();

    // =========================================================================
    // Event handling overrides — scaffold (populated in Tasks 9-11)
    // =========================================================================

    // Altimeter announcement suppression (initial value)
    private double _lastAnnouncedAltimeter = double.NaN;

    // After a flight load or a dropped connection (OnSimContextReset) the setting the sim settles
    // on is the loaded aircraft's, not a change: altimeter deliveries go into the baseline, unspoken,
    // until this many batch-1 deliveries pass without one (the FCU callouts' settle rule,
    // FcuValueAnnouncer.SettleQuietDeliveries). The baseline is KEPT, never emptied: a load
    // re-delivers only a CHANGED setting, so an emptied one would make the pilot's first real
    // change a silent baseline whenever the load left the setting as it was.
    private const int AltimeterSettleQuietDeliveries = FcuValueAnnouncer.SettleQuietDeliveries;
    private int _altimeterSettleDeliveriesLeft;

    /// <inheritdoc />
    public override void OnSimContextReset()
    {
        base.OnSimContextReset();
        _altimeterSettleDeliveriesLeft = AltimeterSettleQuietDeliveries;
    }

    /// <inheritdoc />
    public override void OnContinuousBatchDelivered(int batchNum)
    {
        base.OnContinuousBatchDelivered(batchNum);
        if (batchNum == 1 && _altimeterSettleDeliveriesLeft > 0) _altimeterSettleDeliveriesLeft--;
    }

    // Headphone-simulation (switch_622_a / LOCALVAR_A20) announce tracker.
    // -1 = unseen (first poll suppressed). Declared 2-state (0 / 100), but
    // PMDG can transiently land on a mid-detent during a ROTOR_BRAKE click —
    // explicit handler so the generic exact-key ValueDescriptions path can't
    // speak a raw "50.0" at that intermediate value. Any positive reads as On.
    private int _prevHeadphoneSimOn = -1;

    // Passenger-chatter (switch_623_a / CAB AUDIO SELECTOR) announce tracker.
    // -1 = unseen (first poll suppressed). State is binary by gate semantics:
    // chatter audible when the selector is <= 0, muted when > 0 (ANY positive,
    // not just 100 — a mid-detent must still read "Off"). Explicit handler so
    // the generic ValueDescriptions path (exact-key match only) can't announce
    // a raw "50.0" for an intermediate selector position.
    private int _prevPaxChatterOn = -1;

    // Cockpit Door echo suppression. The "Doors and Tables" combo writes
    // L:door_cockpit, which flips the SEPARATE monitored SDK bool
    // DOOR_CockpitDoorOpen — a different varKey, so MainForm's own
    // set-echo bookkeeping can't match them up and the monitor spoke
    // "Cockpit Door: Open" on top of the screen reader's combo echo.
    // The combo set arms a short window; changes inside it stay silent,
    // background changes (cockpit click, ground crew) still announce.
    private int _prevCockpitDoorOpen = -1;
    private DateTime _cockpitDoorSetEcho = DateTime.MinValue;

    // Speed-brake lever callout — the settle announcer shared with the 737
    // (PmdgSpeedBrakeLever.cs). The lever's L-var sweeps through every value
    // while the lever moves (slowly: ~10 s end to end) and rides the 1 Hz
    // continuous batch, so each sample restarts a timer that outlasts one batch
    // and only the resting position is spoken. It reads the one detent table,
    // honours the Ctrl+M mute itself (its timer speaks outside MainForm's
    // suppression wrap) and silences the arrival of the pilot's own combo pick.
    // As on the 737, the first sample is the lever's position at load, recorded
    // silently, and there is NO reset on a context reset: a load re-delivers only
    // CHANGED L-vars, so a reset would make the first real move a silent baseline.
    // Stopped when the pilot switches aircraft (OnSwitchedAway), so a lever moved
    // just before the switch is never announced over the next aircraft.
    private readonly PmdgSpeedBrakeCallout _speedBrakeCallout = new(
        PmdgSpeedBrakeLever.B777, PmdgSpeedBrakeLever.B777SettleTolerance, PmdgSpeedBrakeLever.B777SettleMs,
        aircraftCode: Code, muteKey: "FCTL_Speedbrake", speakFirst: false);

    /// <summary>The speed-brake lever's settle announcer, for the tests that pin its behaviour.</summary>
    internal PmdgSpeedBrakeCallout SpeedBrakeCallout => _speedBrakeCallout;

    /// <inheritdoc />
    public override void OnSwitchedAway() => _speedBrakeCallout.Dispose();

    // Track last known radio/squawk values to suppress initial load announcement.
    // Value 0 means "not yet seen" — first update stores silently, subsequent updates announce.
    private double _lastComActiveFreq1;
    private double _lastComActiveFreq2;
    private double _lastComStandbyFreq1;
    private double _lastComStandbyFreq2;
    private double _lastSquawkCode;

    // Armrest varKey (anim L:var, doubles as the combo's state read-back) →
    // SDK actuator event. Used by the 1c branch in HandleUIVariableSet.
    private static readonly IReadOnlyDictionary<string, string> _armrestEvents =
        new Dictionary<string, string>
        {
            ["switch_1006_a"] = "EVT_CA_ARMREST_LEFT_SWITCH",
            ["switch_1007_a"] = "EVT_CA_ARMREST_RIGHT_SWITCH",
            ["switch_1008_a"] = "EVT_FO_ARMREST_LEFT_SWITCH",
            ["switch_1009_a"] = "EVT_FO_ARMREST_RIGHT_SWITCH",
        };

    private const uint MOUSE_FLAG_LEFTSINGLE_U  = 0x20000000u;
    private const uint MOUSE_FLAG_LEFTRELEASE_U = 0x00020000u;

    /// <summary>Held transmit press/release — for test buttons whose CDA param-1 press is
    /// silent (TCAS TEST) or that need a managed sequence (WXR test). No ConfigureAwait(false),
    /// here or in the WXR sequence: started from HandleUIVariableSet on the UI thread, the awaits
    /// resume there, so the release never goes out from a pool thread ([SIM-20], P777-13's reason
    /// for the emergency-lights sequence).</summary>
    private static async Task HeldTransmitAsync(
        SimConnect.SimConnectManager simConnect, uint eventId, int holdMs)
    {
        simConnect.SendPMDGEventViaTransmitWithTarget(eventId, MOUSE_FLAG_LEFTSINGLE_U);
        await Task.Delay(holdMs);
        simConnect.SendPMDGEventViaTransmitWithTarget(eventId, MOUSE_FLAG_LEFTRELEASE_U);
    }

    /// <summary>WXR/PWS test managed sequence — overlay on (blind toggle, assumed OFF) →
    /// settle → TEST (aural "MONITOR RADAR DISPLAY … WINDSHEAR") → wait → WX mode (never
    /// leave TEST latched) → overlay off. Live-verified on the 777 2026-07-13.</summary>
    private static async Task WxrTestSequenceAsync(SimConnect.SimConnectManager simConnect)
    {
        const int quick = MSFSBlindAssist.FirstOfficer.AircraftActionExecutor.QuickTestHoldMs;
        try
        {
            // Inside the try, so the finally ends the gate on this early return too.
            if (!EventIds.TryGetValue("EVT_EFIS_CPT_WXR", out int overlayEv) ||
                !EventIds.TryGetValue("EVT_WXR_TEST", out int testEv) ||
                !EventIds.TryGetValue("EVT_WXR_L_WX", out int wxEv))
                return;
            await HeldTransmitAsync(simConnect, (uint)overlayEv, quick);
            await Task.Delay(MSFSBlindAssist.FirstOfficer.AircraftActionExecutor.WxrOverlaySettleMs);
            await HeldTransmitAsync(simConnect, (uint)testEv, quick);
            await Task.Delay(MSFSBlindAssist.FirstOfficer.AircraftActionExecutor.WxrTestWaitMs);
            await HeldTransmitAsync(simConnect, (uint)wxEv, quick);
            await Task.Delay(350);
            await HeldTransmitAsync(simConnect, (uint)overlayEv, quick);
        }
        catch (Exception ex)
        {
            // Fire-and-forget: an escaped exception would vanish as an unobserved task fault.
            Log.Debug("PMDG", $"Weather radar test failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            // The caller took the gate the First Officer's test shares (WxrTestGate).
            MSFSBlindAssist.FirstOfficer.WxrTestGate.Pmdg777(simConnect).End();
        }
    }

    // The panel's weather radar test while it runs (about 25 s): a second press during it
    // interleaved its overlay and TEST presses with the first sequence's, and the test stayed
    // silent. UI-thread only (HandleUIVariableSet and the sequence's own continuations), like the
    // 737's _baroKnobOp, so it needs no lock.
    private Task? _wxrTestOp;

    // =========================================================================
    // Variable → event name mapping (simple toggle and momentary controls)
    // =========================================================================
    private static readonly IReadOnlyDictionary<string, string> _simpleEventMap =
        new Dictionary<string, string>
        {
            // --- Electrical ---
            ["ELEC_Battery"]        = "EVT_OH_ELEC_BATTERY_SWITCH",
            ["ELEC_APUGen"]         = "EVT_OH_ELEC_APU_GEN_SWITCH",
            ["ELEC_APU_Selector"]   = "EVT_OH_ELEC_APU_SEL_SWITCH",
            ["ELEC_APU_Start"]      = "EVT_OH_ELEC_APU_SEL_SWITCH",
            ["ELEC_BusTie_1"]       = "EVT_OH_ELEC_BUS_TIE1_SWITCH",
            ["ELEC_BusTie_2"]       = "EVT_OH_ELEC_BUS_TIE2_SWITCH",
            // NOTE: PMDG event names are swapped vs annunciator array indices.
            // SEC event (69639) controls annun index 0 (primary), PRIM event (69640) controls index 1 (secondary).
            ["ELEC_ExtPwrPrim"]     = "EVT_OH_ELEC_GRD_PWR_SEC_SWITCH",
            ["ELEC_ExtPwrSec"]      = "EVT_OH_ELEC_GRD_PWR_PRIM_SWITCH",
            ["ELEC_Gen_1"]          = "EVT_OH_ELEC_GEN1_SWITCH",
            ["ELEC_Gen_2"]          = "EVT_OH_ELEC_GEN2_SWITCH",
            ["ELEC_BackupGen_1"]    = "EVT_OH_ELEC_BACKUP_GEN1_SWITCH",
            ["ELEC_BackupGen_2"]    = "EVT_OH_ELEC_BACKUP_GEN2_SWITCH",
            ["ELEC_CabUtil"]        = "EVT_OH_ELEC_CAB_UTIL",
            ["ELEC_IFEPassSeats"]   = "EVT_OH_ELEC_IFE",
            ["ELEC_StandbyPwr"]     = "EVT_OH_ELEC_STBY_PWR_SWITCH",
            ["ELEC_TowingPower"]    = "EVT_OH_ELEC_TOWING_PWR_SWITCH",
            ["ELEC_GndTest"]        = "EVT_OH_ELEC_GND_TEST_SWITCH",

            // --- ADIRU ---
            ["ADIRU_Switch"]        = "EVT_OH_ADIRU_SWITCH",

            // --- Hydraulic ---
            // The _1/_2 key suffix here is a bare slot number and does NOT mean
            // the same thing on every row: _2 is spoken "Right" for the engine
            // primaries and the electric demands, but "Center 2" for the electric
            // primaries and the air demand pumps. See the HYDRAULIC comment on
            // GetPMDGVariables() before re-pairing any of these - swapping a pair
            // to fix a routing makes a label name a system its switch does not
            // control, and no test pins the labels.
            ["HYD_PrimEngPump_1"]   = "EVT_OH_HYD_ENG1",
            ["HYD_PrimEngPump_2"]   = "EVT_OH_HYD_ENG2",
            ["HYD_PrimElecPump_1"]  = "EVT_OH_HYD_ELEC1",
            ["HYD_PrimElecPump_2"]  = "EVT_OH_HYD_ELEC2",
            ["HYD_DemandElecPump_1"]= "EVT_OH_HYD_DEMAND_ELEC1",
            ["HYD_DemandElecPump_2"]= "EVT_OH_HYD_DEMAND_ELEC2",
            ["HYD_DemandAirPump_1"] = "EVT_OH_HYD_AIR1",
            ["HYD_DemandAirPump_2"] = "EVT_OH_HYD_AIR2",
            ["HYD_RAT"]             = "EVT_OH_HYD_RAM_AIR",

            // --- Hydraulic valve guards (guarded toggle handled separately) ---
            ["FCTL_WingHydValve_L"] = "EVT_OH_HYD_VLV_PWR_WING_L",
            ["FCTL_WingHydValve_R"] = "EVT_OH_HYD_VLV_PWR_WING_R",
            ["FCTL_WingHydValve_C"] = "EVT_OH_HYD_VLV_PWR_WING_C",
            ["FCTL_TailHydValve_L"] = "EVT_OH_HYD_VLV_PWR_TAIL_L",
            ["FCTL_TailHydValve_R"] = "EVT_OH_HYD_VLV_PWR_TAIL_R",
            ["FCTL_TailHydValve_C"] = "EVT_OH_HYD_VLV_PWR_TAIL_C",
            ["FCTL_PrimFltComputers"]= "EVT_OH_PRIM_FLT_COMPUTERS",
            ["FCTL_ThrustAsymComp"] = "EVT_OH_THRUST_ASYM_COMP",

            // --- Fuel ---
            ["FUEL_FwdPump_1"]          = "EVT_OH_FUEL_PUMP_1_FORWARD",
            ["FUEL_FwdPump_2"]          = "EVT_OH_FUEL_PUMP_2_FORWARD",
            ["FUEL_AftPump_1"]          = "EVT_OH_FUEL_PUMP_1_AFT",
            ["FUEL_AftPump_2"]          = "EVT_OH_FUEL_PUMP_2_AFT",
            ["FUEL_CtrPump_1"]          = "EVT_OH_FUEL_PUMP_L_CENTER",
            ["FUEL_CtrPump_2"]          = "EVT_OH_FUEL_PUMP_R_CENTER",
            ["FUEL_CrossfeedFwd"]       = "EVT_OH_FUEL_CROSSFEED_FORWARD",
            ["FUEL_CrossfeedAft"]       = "EVT_OH_FUEL_CROSSFEED_AFT",
            ["FUEL_JettisonNozzleL"]    = "EVT_OH_FUEL_JETTISON_NOZZLE_L",
            ["FUEL_JettisonNozzleR"]    = "EVT_OH_FUEL_JETTISON_NOZZLE_R",
            ["FUEL_JettisonArm"]        = "EVT_OH_FUEL_JETTISON_ARM",
            ["FUEL_FuelToRemainPulled"] = "EVT_OH_FUEL_TO_REMAIN_PULL",
            ["FUEL_FuelToRemainSelector"]= "EVT_OH_FUEL_TO_REMAIN_ROTATE",
            ["FUEL_AuxPump"]            = "EVT_OH_FUEL_PUMP_AUX",

            // --- Engines ---
            ["ENG_Autostart"]       = "EVT_OH_ENGINE_AUTOSTART",
            ["ENG_StartSelector_L"] = "EVT_OH_ENGINE_L_START",
            ["ENG_StartSelector_R"] = "EVT_OH_ENGINE_R_START",
            ["ENG_EECTest_L"]       = "EVT_OH_EEC_TEST_L_SWITCH",
            ["ENG_EECTest_R"]       = "EVT_OH_EEC_TEST_R_SWITCH",
            ["ENG_FuelControl_1"]   = "EVT_CONTROL_STAND_ENG1_START_LEVER",
            ["ENG_FuelControl_2"]   = "EVT_CONTROL_STAND_ENG2_START_LEVER",
            ["APU_PowerTest"]       = "EVT_OH_APU_TEST_SWITCH",
            ["CVR_Test"]            = "EVT_OH_CVR_TEST",
            ["CVR_Erase"]           = "EVT_OH_CVR_ERASE",

            // --- Bleed Air ---
            ["AIR_EngBleed_1"]          = "EVT_OH_BLEED_ENG_1_SWITCH",
            ["AIR_EngBleed_2"]          = "EVT_OH_BLEED_ENG_2_SWITCH",
            ["AIR_APUBleed"]            = "EVT_OH_BLEED_APU_SWITCH",
            ["AIR_IsolationValve_L"]    = "EVT_OH_BLEED_ISOLATION_VALVE_SWITCH_L",
            ["AIR_IsolationValve_R"]    = "EVT_OH_BLEED_ISOLATION_VALVE_SWITCH_R",
            ["AIR_CtrIsolationValve"]   = "EVT_OH_BLEED_ISOLATION_VALVE_SWITCH_C",

            // --- Air Conditioning ---
            ["AIR_AirCondReset"]        = "EVT_OH_AIRCOND_RESET_SWITCH",
            ["AIR_Pack_1"]              = "EVT_OH_AIRCOND_PACK_SWITCH_L",
            ["AIR_Pack_2"]              = "EVT_OH_AIRCOND_PACK_SWITCH_R",
            ["AIR_TrimAir_1"]           = "EVT_OH_AIRCOND_TRIM_AIR_SWITCH_L",
            ["AIR_TrimAir_2"]           = "EVT_OH_AIRCOND_TRIM_AIR_SWITCH_R",
            ["AIR_RecircFanUpper"]      = "EVT_OH_AIRCOND_RECIRC_FAN_UPP_SWITCH",
            ["AIR_RecircFanLower"]      = "EVT_OH_AIRCOND_RECIRC_FAN_LWR_SWITCH",
            ["AIR_EquipCooling"]        = "EVT_OH_AIRCOND_EQUIP_COOLING_SWITCH",
            ["AIR_Gasper"]              = "EVT_OH_AIRCOND_GASPER_SWITCH",
            ["AIR_AltnVent"]            = "EVT_OH_AIRCOND_ALT_VENT_SWITCH",
            // Flight deck / cabin temp knobs are NOT event-mapped: they're
            // continuous rotaries whose SDK event ignores a position param —
            // they're L:var combos (FLTDeckTempKnob / CABINTempKnob) that set
            // through MainForm's generic SetLVar fall-through. The freighter
            // cargo knob events (MAIN/LWR_CARGO) went with their dead combos.
            ["AIR_CargoTempAftSel"]     = "EVT_OH_AIRCOND_TEMP_SELECTOR_CARGO_AFT",
            ["AIR_CargoTempBulkSel"]    = "EVT_OH_AIRCOND_TEMP_SELECTOR_CARGO_BULK",
            ["AIR_MainDeckFlow"]        = "EVT_OH_AIRCOND_MAIN_DECK_FLOW_SWITCH",

            // --- Pressurization ---
            // All four outflow-valve bindings live here together. The keys differ by a
            // single underscore (AIR_OutflowValveFwd is the MANUAL SELECTOR,
            // AIR_OutflowValve_Fwd is the AUTO/MAN MODE switch) and this is one
            // dictionary initializer, where a duplicate key overwrites silently rather
            // than failing to compile - so they must not be separated again.
            ["AIR_OutflowValveFwd"]     = "EVT_OH_PRESS_VALVE_SWITCH_MANUAL_1",
            ["AIR_OutflowValveAft"]     = "EVT_OH_PRESS_VALVE_SWITCH_MANUAL_2",
            ["AIR_OutflowValve_Fwd"]    = "EVT_OH_PRESS_VALVE_SWITCH_1",
            ["AIR_OutflowValve_Aft"]    = "EVT_OH_PRESS_VALVE_SWITCH_2",
            ["AIR_LdgAltSelector"]      = "EVT_OH_PRESS_LAND_ALT_KNOB_ROTATE",
            ["AIR_LdgAltPulled"]        = "EVT_OH_PRESS_LAND_ALT_KNOB_PULL",

            // --- Anti-Ice ---
            ["ICE_WindowHeat_1"]        = "EVT_OH_ICE_WINDOW_HEAT_1",
            ["ICE_WindowHeat_2"]        = "EVT_OH_ICE_WINDOW_HEAT_2",
            ["ICE_WindowHeat_3"]        = "EVT_OH_ICE_WINDOW_HEAT_3",
            ["ICE_WindowHeat_4"]        = "EVT_OH_ICE_WINDOW_HEAT_4",
            ["ICE_WingAntiIce"]         = "EVT_OH_ICE_WING_ANTIICE",
            ["ICE_EngAntiIce_1"]        = "EVT_OH_ICE_ENGINE_ANTIICE_1",
            ["ICE_EngAntiIce_2"]        = "EVT_OH_ICE_ENGINE_ANTIICE_2",
            ["ICE_BackupWindowHeat_L"]  = "EVT_OH_ICE_BU_WINDOW_HEAT_L",
            ["ICE_BackupWindowHeat_R"]  = "EVT_OH_ICE_BU_WINDOW_HEAT_R",

            // --- Fire ---
            ["FIRE_CargoFireArmFwd"]    = "EVT_OH_FIRE_CARGO_ARM_FWD",
            ["FIRE_CargoFireArmAft"]    = "EVT_OH_FIRE_CARGO_ARM_AFT",
            ["FIRE_CargoFireArmMainDeck"]  = "EVT_OH_FIRE_CARGO_ARM_MAIN_DECK",
            ["FIRE_CargoFireDisch"]     = "EVT_OH_FIRE_CARGO_DISCH",
            ["FIRE_CargoDepr"]          = "EVT_OH_FIRE_CARGO_DISCH_DEPR",
            ["FIRE_FireOvhtTest"]       = "EVT_OH_FIRE_OVHT_TEST",
            ["FIRE_APUHandle"]          = "EVT_OH_FIRE_HANDLE_APU_TOP",
            ["FIRE_APUHandleUnlock"]    = "EVT_OH_FIRE_UNLOCK_SWITCH_APU",
            ["FIRE_EngineHandle_1"]     = "EVT_FIRE_HANDLE_ENGINE_1_TOP",
            ["FIRE_EngineHandle_2"]     = "EVT_FIRE_HANDLE_ENGINE_2_TOP",

            // --- Lights ---
            ["LTS_LandingLightL"]       = "EVT_OH_LIGHTS_LANDING_L",
            ["LTS_LandingLightR"]       = "EVT_OH_LIGHTS_LANDING_R",
            ["LTS_LandingLightNose"]    = "EVT_OH_LIGHTS_LANDING_NOSE",
            ["LTS_RunwayTurnoffL"]      = "EVT_OH_LIGHTS_L_TURNOFF",
            ["LTS_RunwayTurnoffR"]      = "EVT_OH_LIGHTS_R_TURNOFF",
            ["LTS_Taxi"]                = "EVT_OH_LIGHTS_TAXI",
            ["LTS_Strobe"]              = "EVT_OH_LIGHTS_STROBE",
            ["LTS_Beacon"]              = "EVT_OH_LIGHTS_BEACON",
            ["LTS_NAV"]                 = "EVT_OH_LIGHTS_NAV",
            ["LTS_Logo"]                = "EVT_OH_LIGHTS_LOGO",
            ["LTS_Wing"]                = "EVT_OH_LIGHTS_WING",
            ["LTS_Storm"]               = "EVT_OH_LIGHTS_STORM",
            ["LTS_CameraLights"]        = "EVT_OH_CAMERA_LTS_SWITCH",
            ["LTS_MasterBrightSw"]      = "EVT_OH_MASTER_BRIGHT_PUSH",
            ["LTS_MasterBrightKnob"]    = "EVT_OH_MASTER_BRIGHT_ROTATE",
            ["LTS_IndLightsTest"]       = "EVT_OH_LIGHTS_IND_LTS_SWITCH",
            ["LTS_DomeLight"]           = "EVT_OH_DOME_SWITCH",
            ["LTS_CircuitBreakerLight"] = "EVT_OH_CB_LIGHT_CONTROL",
            ["LTS_OverheadPanel"]       = "EVT_OH_PANEL_LIGHT_CONTROL",
            ["LTS_GlareshieldPanel"]    = "EVT_OH_GS_PANEL_LIGHT_CONTROL",
            ["LTS_GlareshieldFlood"]    = "EVT_OH_GS_FLOOD_LIGHT_CONTROL",
            ["LTS_EmerLights"]          = "EVT_OH_EMER_EXIT_LIGHT_SWITCH",

            // --- Signs ---
            ["SIGNS_NoSmoking"]         = "EVT_OH_NO_SMOKING_LIGHT_SWITCH",
            ["SIGNS_SeatBelts"]         = "EVT_OH_FASTEN_BELTS_LIGHT_SWITCH",

            // --- Cockpit furniture (foot-heater event maps REMOVED 2026-06: the
            //     captain foot heater is the same SDK switch 319 the Boris soundpack
            //     uses for its hydraulic-pump model, so the controls were unified onto
            //     the Boris combo — see the def-removal note. Armrests are handled by
            //     the dedicated branch in HandleUIVariableSet.) ---
            ["OXY_PassOxygen"]          = "EVT_OH_OXY_PASS_SWITCH",
            ["OXY_Suprnmry"]            = "EVT_OH_OXY_SUPRNMRY_SWITCH",
            ["OXY_TestReset_L"]         = "EVT_OXY_TEST_RESET_SWITCH_L",
            ["OXY_TestReset_R"]         = "EVT_OXY_TEST_RESET_SWITCH_R",

            // --- Wipers / Comms ---
            ["WIPERS_Left"]             = "EVT_OH_WIPER_LEFT_SWITCH",
            ["WIPERS_Right"]            = "EVT_OH_WIPER_RIGHT_SWITCH",
            ["COMM_ServiceInterphone"]  = "EVT_OH_SERVICE_INTERPHONE_SWITCH",

            // --- EFIS Captain ---
            ["EFIS_MinsSelBARO_Capt"]   = "EVT_EFIS_CPT_MINIMUMS_RADIO_BARO",
            ["EFIS_BaroSelHPA_Capt"]    = "EVT_EFIS_CPT_BARO_IN_HPA",
            ["EFIS_VORADFSel1_Capt"]    = "EVT_EFIS_CPT_VOR_ADF_SELECTOR_L",
            ["EFIS_VORADFSel2_Capt"]    = "EVT_EFIS_CPT_VOR_ADF_SELECTOR_R",
            ["EFIS_ModeSel_Capt"]       = "EVT_EFIS_CPT_MODE",
            ["EFIS_RangeSel_Capt"]      = "EVT_EFIS_CPT_RANGE",
            ["EFIS_MinsKnob_Capt"]      = "EVT_EFIS_CPT_MINIMUMS",
            ["EFIS_BaroKnob_Capt"]      = "EVT_EFIS_CPT_BARO",
            ["EFIS_MinsRST_Capt"]       = "EVT_EFIS_CPT_MINIMUMS_RST",
            ["EFIS_BaroSTD_Capt"]       = "EVT_EFIS_CPT_BARO_STD",
            ["EFIS_ModeCTR_Capt"]       = "EVT_EFIS_CPT_MODE_CTR",
            ["EFIS_RangeTFC_Capt"]      = "EVT_EFIS_CPT_RANGE_TFC",
            ["EFIS_WXR_Capt"]           = "EVT_EFIS_CPT_WXR",
            ["EFIS_STA_Capt"]           = "EVT_EFIS_CPT_STA",
            ["EFIS_WPT_Capt"]           = "EVT_EFIS_CPT_WPT",
            ["EFIS_ARPT_Capt"]          = "EVT_EFIS_CPT_ARPT",
            ["EFIS_DATA_Capt"]          = "EVT_EFIS_CPT_DATA",
            ["EFIS_POS_Capt"]           = "EVT_EFIS_CPT_POS",
            ["EFIS_TERR_Capt"]          = "EVT_EFIS_CPT_TERR",
            ["EFIS_FPV_Capt"]           = "EVT_EFIS_CPT_FPV",
            ["EFIS_MTRS_Capt"]          = "EVT_EFIS_CPT_MTRS",

            // --- EFIS First Officer ---
            ["EFIS_MinsSelBARO_FO"]     = "EVT_EFIS_FO_MINIMUMS_RADIO_BARO",
            ["EFIS_BaroSelHPA_FO"]      = "EVT_EFIS_FO_BARO_IN_HPA",
            ["EFIS_VORADFSel1_FO"]      = "EVT_EFIS_FO_VOR_ADF_SELECTOR_L",
            ["EFIS_VORADFSel2_FO"]      = "EVT_EFIS_FO_VOR_ADF_SELECTOR_R",
            ["EFIS_ModeSel_FO"]         = "EVT_EFIS_FO_MODE",
            ["EFIS_RangeSel_FO"]        = "EVT_EFIS_FO_RANGE",
            ["EFIS_MinsKnob_FO"]        = "EVT_EFIS_FO_MINIMUMS",
            ["EFIS_BaroKnob_FO"]        = "EVT_EFIS_FO_BARO",
            ["EFIS_MinsRST_FO"]         = "EVT_EFIS_FO_MINIMUMS_RST",
            ["EFIS_BaroSTD_FO"]         = "EVT_EFIS_FO_BARO_STD",
            ["EFIS_ModeCTR_FO"]         = "EVT_EFIS_FO_MODE_CTR",
            ["EFIS_RangeTFC_FO"]        = "EVT_EFIS_FO_RANGE_TFC",
            ["EFIS_WXR_FO"]             = "EVT_EFIS_FO_WXR",
            ["EFIS_STA_FO"]             = "EVT_EFIS_FO_STA",
            ["EFIS_WPT_FO"]             = "EVT_EFIS_FO_WPT",
            ["EFIS_ARPT_FO"]            = "EVT_EFIS_FO_ARPT",
            ["EFIS_DATA_FO"]            = "EVT_EFIS_FO_DATA",
            ["EFIS_POS_FO"]             = "EVT_EFIS_FO_POS",
            ["EFIS_TERR_FO"]            = "EVT_EFIS_FO_TERR",
            ["EFIS_FPV_FO"]             = "EVT_EFIS_FO_FPV",
            ["EFIS_MTRS_FO"]            = "EVT_EFIS_FO_MTRS",
            ["EFIS_HdgRef"]             = "EVT_EFIS_HDG_REF_SWITCH",

            // --- MCP switches (toggles) ---
            ["MCP_FD_L"]                = "EVT_MCP_FD_SWITCH_L",
            ["MCP_FD_R"]                = "EVT_MCP_FD_SWITCH_R",
            ["MCP_ATArm_L"]             = "EVT_MCP_AT_ARM_SWITCH_L",
            ["MCP_ATArm_R"]             = "EVT_MCP_AT_ARM_SWITCH_R",
            ["MCP_AltIncrSel"]          = "EVT_MCP_ALT_INCR_SELECTOR",
            ["MCP_DisengageBar"]        = "EVT_MCP_DISENGAGE_BAR",
            ["MCP_BankLimitSel"]        = "EVT_MCP_BANK_ANGLE_SELECTOR",
            ["MCP_HDGDialMode"]         = "EVT_MCP_HDG_TRK_SWITCH",
            ["MCP_VSDialMode"]          = "EVT_MCP_VS_FPA_SWITCH",

            // --- MCP momentary mode buttons ---
            ["MCP_LNAV"]                = "EVT_MCP_LNAV_SWITCH",
            ["MCP_VNAV"]                = "EVT_MCP_VNAV_SWITCH",
            ["MCP_FLCH"]                = "EVT_MCP_LVL_CHG_SWITCH",
            ["MCP_HDG_HOLD"]            = "EVT_MCP_HDG_HOLD_SWITCH",
            ["MCP_VS_FPA"]              = "EVT_MCP_VS_SWITCH",
            ["MCP_ALT_HOLD"]            = "EVT_MCP_ALT_HOLD_SWITCH",
            ["MCP_LOC"]                 = "EVT_MCP_LOC_SWITCH",
            ["MCP_APP"]                 = "EVT_MCP_APP_SWITCH",
            ["MCP_AT"]                  = "EVT_MCP_AT_SWITCH",
            ["MCP_CLB_CON"]             = "EVT_MCP_CLB_CON_SWITCH",
            ["MCP_AP_L"]                = "EVT_MCP_AP_L_SWITCH",
            ["MCP_AP_R"]                = "EVT_MCP_AP_R_SWITCH",
            ["MCP_SpeedPush"]           = "EVT_MCP_SPEED_PUSH_SWITCH",
            ["MCP_HeadingPush"]         = "EVT_MCP_HEADING_PUSH_SWITCH",
            ["MCP_AltitudePush"]        = "EVT_MCP_ALTITUDE_PUSH_SWITCH",
            ["MCP_IAS_MACH_Toggle"]     = "EVT_MCP_IAS_MACH_SWITCH",
            ["MCP_HDG_TRK_Toggle"]      = "EVT_MCP_HDG_TRK_SWITCH",
            ["MCP_VS_FPA_Toggle"]       = "EVT_MCP_VS_FPA_SWITCH",

            // --- MCP numeric selectors (wheel stepped) ---
            ["MCP_IASMach"]             = "EVT_MCP_SPEED_SELECTOR",
            ["MCP_Heading"]             = "EVT_MCP_HEADING_SELECTOR",
            ["MCP_Altitude"]            = "EVT_MCP_ALTITUDE_SELECTOR",
            ["MCP_VertSpeed"]           = "EVT_MCP_VS_SELECTOR",

            // --- Display Select Panel (momentary buttons) ---
            ["DSP_L_INBD"]              = "EVT_DSP_L_INBD_SWITCH",
            ["DSP_R_INBD"]              = "EVT_DSP_R_INBD_SWITCH",
            ["DSP_LWR_CTR"]             = "EVT_DSP_LWR_CTR_SWITCH",
            ["DSP_ENG"]                 = "EVT_DSP_ENG_SWITCH",
            ["DSP_STAT"]                = "EVT_DSP_STAT_SWITCH",
            ["DSP_ELEC"]                = "EVT_DSP_ELEC_SWITCH",
            ["DSP_HYD"]                 = "EVT_DSP_HYD_SWITCH",
            ["DSP_FUEL"]                = "EVT_DSP_FUEL_SWITCH",
            ["DSP_AIR"]                 = "EVT_DSP_AIR_SWITCH",
            ["DSP_DOOR"]                = "EVT_DSP_DOOR_SWITCH",
            ["DSP_GEAR"]                = "EVT_DSP_GEAR_SWITCH",
            ["DSP_FCTL"]                = "EVT_DSP_FCTL_SWITCH",
            ["DSP_CAM"]                 = "EVT_DSP_CAM_SWITCH",
            ["DSP_CHKL"]                = "EVT_DSP_CHKL_SWITCH",
            ["DSP_COMM"]                = "EVT_DSP_COMM_SWITCH",
            ["DSP_NAV"]                 = "EVT_DSP_NAV_SWITCH",
            ["DSP_CANC_RCL"]            = "EVT_DSP_CANC_RCL_SWITCH",
            ["DSP_InbdDspl_L"]          = "EVT_DSP_INDB_DSPL_L",
            ["DSP_InbdDspl_R"]          = "EVT_DSP_INDB_DSPL_R",

            // --- Landing Gear ---
            ["GEAR_Lever"]              = "EVT_GEAR_LEVER",
            ["GEAR_LockOvrd"]           = "EVT_GEAR_LEVER_UNLOCK",
            ["GEAR_AltnGearDown"]       = "EVT_GEAR_ALTN_GEAR_DOWN",

            // --- Brakes ---
            ["BRAKES_AutobrakeSelector"]= "EVT_ABS_AUTOBRAKE_SELECTOR",
            ["BRAKES_ParkingBrake"]     = "EVT_CONTROL_STAND_PARK_BRAKE_LEVER",

            // --- GPWS ---
            ["GPWS_TerrInhibit"]        = "EVT_GPWS_TERR_OVRD_SWITCH",
            ["GPWS_GearInhibit"]        = "EVT_GPWS_GEAR_OVRD_SWITCH",
            ["GPWS_FlapInhibit"]        = "EVT_GPWS_FLAP_OVRD_SWITCH",
            ["GPWS_GSInhibit"]          = "EVT_GPWS_GS_INHIBIT_SWITCH",
            ["GPWS_RunwayOvrd"]         = "EVT_GPWS_RWY_OVRD_SWITCH",

            // --- Instruments (ISP switches) ---
            ["ISP_FMC_Selector"]        = "EVT_FWD_FMC_SELECTOR",
            ["ISP_Nav_L"]               = "EVT_FWD_NAV_SOURCE_L",
            ["ISP_Nav_R"]               = "EVT_FWD_NAV_SOURCE_R",
            ["ISP_DsplCtrl_L"]          = "EVT_FWD_DSPL_CTRL_SOURCE_L",
            ["ISP_DsplCtrl_R"]          = "EVT_FWD_DSPL_CTRL_SOURCE_R",
            ["ISP_AirDataAtt_L"]        = "EVT_FWD_AIR_DATA_ATT_SOURCE_L",
            ["ISP_AirDataAtt_R"]        = "EVT_FWD_AIR_DATA_ATT_SOURCE_R",

            // --- ISFD momentary buttons ---
            ["ISFD_Baro"]               = "EVT_ISFD_BARO",
            ["ISFD_RST"]                = "EVT_ISFD_ATT_RST",
            ["ISFD_Minus"]              = "EVT_ISFD_MINUS",
            ["ISFD_Plus"]               = "EVT_ISFD_PLUS",
            ["ISFD_APP"]                = "EVT_ISFD_APP",
            ["ISFD_HP_IN"]              = "EVT_ISFD_HP_IN",

            // --- Control Stand (pedestal) ---
            // NOTE: no FCTL_Speedbrake entry — the base
            // EVT_CONTROL_STAND_SPEED_BRAKE_LEVER is a drag event (same trap
            // as the flap lever's base event, see branch 2f); the panel's
            // FCTL_Speedbrake combo is dispatched to the per-detent click
            // events in its own HandleUIVariableSet branch (1-speedbrake).
            ["FCTL_Flaps"]              = "EVT_CONTROL_STAND_FLAPS_LEVER",
            ["FCTL_AltnFlapsArm"]       = "EVT_ALTN_FLAPS_ARM",
            ["FCTL_AltnFlapsControl"]   = "EVT_ALTN_FLAPS_POS",
            ["FCTL_StabCutout_C"]       = "EVT_CONTROL_STAND_STABCUTOUT_SWITCH_C",
            ["FCTL_StabCutout_R"]       = "EVT_CONTROL_STAND_STABCUTOUT_SWITCH_R",
            ["FCTL_AltnPitch"]          = "EVT_CONTROL_STAND_ALT_PITCH_TRIM_LEVER",
            ["FCTL_AileronTrim"]        = "EVT_FCTL_AILERON_TRIM",
            ["FCTL_RudderTrim"]         = "EVT_FCTL_RUDDER_TRIM",
            ["FCTL_RudderTrimCancel"]   = "EVT_FCTL_RUDDER_TRIM_CANCEL",

            // --- CDU ---
            ["CDU_BrtKnob_L"]           = "EVT_CDU_L_BRITENESS",
            ["CDU_BrtKnob_R"]           = "EVT_CDU_R_BRITENESS",
            ["CDU_BrtKnob_C"]           = "EVT_CDU_C_BRITENESS",

            // --- XPDR/TCAS ---
            ["XPDR_XpndrSelector"]     = "EVT_TCAS_XPNDR",
            ["XPDR_AltSource"]          = "EVT_TCAS_ALTSOURCE",
            ["XPDR_ModeSel"]             = "EVT_TCAS_MODE",
            ["XPDR_Ident"]              = "EVT_TCAS_IDENT",
            // XPDR_Test is deliberately NOT in this map — its CDA param-1 press is
            // SILENT (live-verified 2026-07-13); it dispatches via the dedicated
            // transmit press/release branch in HandleUIVariableSet.

            // --- Warning ---
            ["WARN_Reset_L"]            = "EVT_MASTER_WARNING_RESET_LEFT",
            ["WARN_Reset_R"]            = "EVT_MASTER_WARNING_RESET_RIGHT",

            // --- Pedestal misc ---
            ["EVAC_Command"]            = "EVT_PED_EVAC_SWITCH",
            ["EVAC_HornShutoff"]        = "EVT_PED_EVAC_HORN_SHUTOFF",
            ["EVAC_PressToTest"]        = "EVT_PED_EVAC_TEST_SWITCH",
            ["EICAS_EventRcd"]          = "EVT_PED_EICAS_EVENT_RCD",
            ["ISP_DsplCtrl_C"]          = "EVT_PED_DSPL_CTRL_SOURCE_C",

            // --- Call Panel ---
            ["CALL_Ground"]         = "EVT_PED_CALL_GND",
            ["CALL_CrewRest"]       = "EVT_PED_CALL_CREW_REST",
            ["CALL_Suprnmry"]       = "EVT_PED_CALL_SUPRNMRY",
            ["CALL_Cargo"]          = "EVT_PED_CALL_CARGO",
            ["CALL_CargoAudio"]     = "EVT_PED_CALL_CARGO_AUDIO",
            ["CALL_MainDeckAlert"]  = "EVT_PED_CALL_MAIN_DK_ALERT",

            // --- MCP Course Push ---
            ["MCP_CRS_L_Push"]  = "EVT_MCP_CRS_L_PUSH",
            ["MCP_CRS_R_Push"]  = "EVT_MCP_CRS_R_PUSH",

            // --- TOGA / AT Disengage ---
            ["ENG_TOGA_1"]        = "EVT_CONTROL_STAND_TOGA1_SWITCH",
            ["ENG_TOGA_2"]        = "EVT_CONTROL_STAND_TOGA2_SWITCH",
            ["ENG_ATDisengage_1"] = "EVT_CONTROL_STAND_AT1_DISENGAGE_SWITCH",
            ["ENG_ATDisengage_2"] = "EVT_CONTROL_STAND_AT2_DISENGAGE_SWITCH",

            // --- Yoke / Standby Instruments ---
            ["YOKE_APDisc"]           = "EVT_YOKE_AP_DISC_SWITCH",
            ["STBY_ASI_Push"]         = "EVT_STANDBY_ASI_KNOB_PUSH",
            ["STBY_ALT_Push"]         = "EVT_STANDBY_ALTIMETER_KNOB_PUSH",
        };

    // =========================================================================
    // Guarded switch table: varKey → (guardEvent, switchEvent)
    // =========================================================================
    private static readonly IReadOnlyDictionary<string, (string Guard, string Switch)> _guardedMap =
        new Dictionary<string, (string, string)>
        {
            ["ELEC_IDGDisc_1"]      = ("EVT_OH_ELEC_DISCONNECT1_GUARD", "EVT_OH_ELEC_DISCONNECT1_SWITCH"),
            ["ELEC_IDGDisc_2"]      = ("EVT_OH_ELEC_DISCONNECT2_GUARD", "EVT_OH_ELEC_DISCONNECT2_SWITCH"),
            ["ELEC_StandbyPwr"]     = ("EVT_OH_ELEC_STBY_PWR_GUARD",   "EVT_OH_ELEC_STBY_PWR_SWITCH"),
            ["ELEC_TowingPower"]    = ("EVT_OH_ELEC_TOWING_PWR_GUARD",  "EVT_OH_ELEC_TOWING_PWR_SWITCH"),
            ["ENG_EECMode_L"]       = ("EVT_OH_EEC_L_GUARD",            "EVT_OH_EEC_L_SWITCH"),
            ["ENG_EECMode_R"]       = ("EVT_OH_EEC_R_GUARD",            "EVT_OH_EEC_R_SWITCH"),
            ["ENG_EECTest_L"]       = ("EVT_OH_EEC_TEST_L_SWITCH_GUARD","EVT_OH_EEC_TEST_L_SWITCH"),
            ["ENG_EECTest_R"]       = ("EVT_OH_EEC_TEST_R_SWITCH_GUARD","EVT_OH_EEC_TEST_R_SWITCH"),
            ["APU_PowerTest"]       = ("EVT_OH_APU_TEST_SWITCH_GUARD",  "EVT_OH_APU_TEST_SWITCH"),
            ["HYD_RAT"]             = ("EVT_OH_HYD_RAM_AIR_COVER",      "EVT_OH_HYD_RAM_AIR"),
            ["FCTL_WingHydValve_L"] = ("EVT_OH_HYD_VLV_PWR_WING_L_GUARD","EVT_OH_HYD_VLV_PWR_WING_L"),
            ["FCTL_WingHydValve_R"] = ("EVT_OH_HYD_VLV_PWR_WING_R_GUARD","EVT_OH_HYD_VLV_PWR_WING_R"),
            ["FCTL_WingHydValve_C"] = ("EVT_OH_HYD_VLV_PWR_WING_C_GUARD","EVT_OH_HYD_VLV_PWR_WING_C"),
            ["FCTL_TailHydValve_L"] = ("EVT_OH_HYD_VLV_PWR_TAIL_L_GUARD","EVT_OH_HYD_VLV_PWR_TAIL_L"),
            ["FCTL_TailHydValve_R"] = ("EVT_OH_HYD_VLV_PWR_TAIL_R_GUARD","EVT_OH_HYD_VLV_PWR_TAIL_R"),
            ["FCTL_TailHydValve_C"] = ("EVT_OH_HYD_VLV_PWR_TAIL_C_GUARD","EVT_OH_HYD_VLV_PWR_TAIL_C"),
            ["FCTL_PrimFltComputers"]= ("EVT_OH_PRIM_FLT_COMPUTERS_GUARD","EVT_OH_PRIM_FLT_COMPUTERS"),
            ["FUEL_JettisonNozzleL"]= ("EVT_OH_FUEL_JETTISON_NOZZLE_L_GUARD","EVT_OH_FUEL_JETTISON_NOZZLE_L"),
            ["FUEL_JettisonNozzleR"]= ("EVT_OH_FUEL_JETTISON_NOZZLE_R_GUARD","EVT_OH_FUEL_JETTISON_NOZZLE_R"),
            ["FIRE_CargoFireDisch"]  = ("EVT_OH_FIRE_CARGO_DISCH_GUARD", "EVT_OH_FIRE_CARGO_DISCH"),
            ["FIRE_EngineHandleUnlock_1"] = ("EVT_FIRE_UNLOCK_SWITCH_ENGINE_1", "EVT_FIRE_HANDLE_ENGINE_1_TOP"),
            ["FIRE_EngineHandleUnlock_2"] = ("EVT_FIRE_UNLOCK_SWITCH_ENGINE_2", "EVT_FIRE_HANDLE_ENGINE_2_TOP"),
            ["ICE_BackupWindowHeat_L"]= ("EVT_OH_ICE_BU_WINDOW_HEAT_L_GUARD","EVT_OH_ICE_BU_WINDOW_HEAT_L"),
            ["ICE_BackupWindowHeat_R"]= ("EVT_OH_ICE_BU_WINDOW_HEAT_R_GUARD","EVT_OH_ICE_BU_WINDOW_HEAT_R"),
            ["OXY_PassOxygen"]       = ("EVT_OH_OXY_PASS_GUARD",         "EVT_OH_OXY_PASS_SWITCH"),
            ["OXY_Suprnmry"]         = ("EVT_OH_OXY_SUPRNMRY_GUARD",    "EVT_OH_OXY_SUPRNMRY_SWITCH"),
            ["ELEC_GndTest"]         = ("EVT_OH_ELEC_GND_TEST_GUARD",   "EVT_OH_ELEC_GND_TEST_SWITCH"),
            ["LTS_EmerLights"]       = ("EVT_OH_EMER_EXIT_LIGHT_GUARD",  "EVT_OH_EMER_EXIT_LIGHT_SWITCH"),
            ["GEAR_AltnGearDown"]    = ("EVT_GEAR_ALTN_GEAR_DOWN_GUARD", "EVT_GEAR_ALTN_GEAR_DOWN"),
            ["FCTL_AltnFlapsArm"]    = ("EVT_ALTN_FLAPS_ARM_GUARD",      "EVT_ALTN_FLAPS_ARM"),
            ["FCTL_StabCutout_C"]    = ("EVT_CONTROL_STAND_STABCUTOUT_SWITCH_C_GUARD","EVT_CONTROL_STAND_STABCUTOUT_SWITCH_C"),
            ["FCTL_StabCutout_R"]    = ("EVT_CONTROL_STAND_STABCUTOUT_SWITCH_R_GUARD","EVT_CONTROL_STAND_STABCUTOUT_SWITCH_R"),
            ["GPWS_TerrInhibit"]     = ("EVT_GPWS_TERR_OVRD_GUARD",     "EVT_GPWS_TERR_OVRD_SWITCH"),
            ["GPWS_GearInhibit"]     = ("EVT_GPWS_GEAR_OVRD_GUARD",     "EVT_GPWS_GEAR_OVRD_SWITCH"),
            ["GPWS_FlapInhibit"]     = ("EVT_GPWS_FLAP_OVRD_GUARD",     "EVT_GPWS_FLAP_OVRD_SWITCH"),
            ["GPWS_RunwayOvrd"]      = ("EVT_GPWS_RWY_OVRD_GUARD",      "EVT_GPWS_RWY_OVRD_SWITCH"),
            ["EFIS_HdgRef"]          = ("EVT_EFIS_HDG_REF_GUARD",       "EVT_EFIS_HDG_REF_SWITCH"),
            ["AIR_AltnVent"]         = ("EVT_OH_AIRCOND_ALT_VENT_GUARD", "EVT_OH_AIRCOND_ALT_VENT_SWITCH"),
            ["EVAC_Command"]         = ("EVT_PED_EVAC_SWITCH_GUARD",    "EVT_PED_EVAC_SWITCH"),
        };

    // ----------------------------------------------------------------------
    // 777 variant identity — from the CDA's own AircraftModel field (SDK:
    // 1 -200, 2 -200ER, 3 -300, 4 -200LR, 5 777F, 6 -300ER). NEVER from the
    // ICAO type: the 777F and the pax 777-200LR both declare
    // icao_type_designator B77L, and livery TITLEs are freeform. Returns 0
    // when the CDA has no snapshot yet (variant unknown).
    // ----------------------------------------------------------------------
    private const int Model777Freighter = 5;

    private static int GetAircraftModel(SimConnect.SimConnectManager? simConnect)
    {
        var dm = simConnect?.PMDGDataManager;
        return (dm != null && dm.IsReady) ? (int)dm.GetFieldValue("AircraftModel") : 0;
    }

    private static bool IsCargoTempKnobKey(string varKey) =>
        varKey is "AIR_CargoTempKnobMainDeckFwd" or "AIR_CargoTempKnobMainDeckAft"
               or "AIR_CargoTempKnobLowerFwd" or "AIR_CargoTempKnobLowerAft";

    /// <summary>
    /// Hide variant-specific temperature knobs from panels the running airframe
    /// doesn't have: the four cargo temp knobs exist only on the 777F, and the
    /// CABIN temp knob only on the passenger variants (the freighter has no
    /// passenger cabin). Unknown model (CDA not ready yet) shows everything —
    /// the HandleUIVariableSet guards still refuse a dead write in that window.
    /// </summary>
    public override bool IsPanelControlVisible(string varKey, SimConnect.SimConnectManager? simConnect)
    {
        bool isCargoKnob = IsCargoTempKnobKey(varKey);
        if (!isCargoKnob && varKey != "AIR_TempKnobCabin")
        {
            return true;
        }
        int model = GetAircraftModel(simConnect);
        if (model is < 1 or > 6)
        {
            return true; // variant unknown — show; set-time guards protect
        }
        bool isFreighter = model == Model777Freighter;
        return isCargoKnob ? isFreighter : !isFreighter;
    }

    /// <summary>
    /// Engage the autopilot via the MCP left A/P engage switch (A/P L). The 777 momentary
    /// convention is <c>SendPMDGEvent(name, id, 1)</c>. Guarded on both A/P engaged annunciators
    /// (<see cref="IsAutopilotEngaged"/>) so re-engaging (a toggle) can't disconnect an
    /// already-engaged autopilot, and never pressed on an unread snapshot.
    /// </summary>
    public override void EngageAutopilot(SimConnect.SimConnectManager simConnect)
    {
        if (IsAutopilotEngaged(simConnect) != false) return;   // engaged, or not read yet
        if (EventIds.TryGetValue("EVT_MCP_AP_L_SWITCH", out int id))
            simConnect.SendPMDGEvent("EVT_MCP_AP_L_SWITCH", (uint)id, 1);
    }

    /// <summary>
    /// Minimum A/P engage height after takeoff (777 FCOM). Below the 350 ft default, so this
    /// changes nothing unless the pilot lowers the setting — it exists so they can't set the
    /// auto-engage under the aircraft's own limit the way the 737 was (see that override).
    /// </summary>
    public override int MinimumAutopilotEngageAltitudeAgl => 200;

    /// <summary>
    /// A/P engaged state for the universal auto-engage's verify/retry loop: either A/P engage
    /// annunciator (<c>MCP_annunAP[2]</c>) lit, so an autopilot engaged on A/P R reads engaged too.
    /// NULL until the first CDA snapshot — see the 737's override for why "unknown" must not read
    /// as false.
    /// </summary>
    public override bool? IsAutopilotEngaged(SimConnect.SimConnectManager simConnect)
    {
        var dm = simConnect.PMDGDataManager;
        if (dm is not { IsReady: true }) return null;
        return dm.GetFieldValue("MCP_annunAP_0") > 0.5 || dm.GetFieldValue("MCP_annunAP_1") > 0.5;
    }

    /// <summary>A/P L is read back through the 1 Hz CDA snapshot: presses 3 s apart, as on the 737, so a
    /// retry never reads the snapshot from before the press.</summary>
    public override int AutopilotEngageRetryIntervalMs => ToggleAutopilotEngageRetryIntervalMs;

    /// <summary>Never pressed on an unread snapshot (null): the service waits for a reading.</summary>
    public override bool AutopilotEngageWaitsForState => true;

    // ----------------------------------------------------------------------
    // Serializes the emergency-exit light guard→switch sequence (see the
    // LTS_EmerLights block in HandleUIVariableSet). The sequence spans an
    // 80 ms settle gap, and a screen-reader user arrowing through the combo
    // commits one set PER ARROW KEY — so a second sequence starts while the
    // first is still mid-gap. Left to interleave, the Armed sequence's
    // guard-CLOSE can land between the Off sequence's guard-OPEN and its
    // switch write: PMDG then refuses the switch and the combo displays a
    // position the aircraft never reached — the exact "pick it twice"
    // symptom the settle gap exists to prevent. (This is cooperative
    // interleaving across awaits on ONE thread, not a data race; the gate is
    // required even though every write stays on the UI thread.)
    //
    // A burst additionally collapses to its LAST selection via
    // _emerLightsRequest — superseded picks are skipped WHOLE, never
    // half-applied, so the guard can't be left open over a closed position.
    // ----------------------------------------------------------------------
    private static readonly SemaphoreSlim _emerLightsGate = new(1, 1);
    private static int _emerLightsRequest;

    /// <summary>The same gate, for the First Officer's own guarded sequence
    /// (AircraftActionExecutor.SetEmerExitLightsAsync, whose Secure flow and checklist lines drive
    /// this switch too): a combo pick then never lands between its guard and switch writes, nor the
    /// reverse. It takes no part in the latest-selection collapse (<c>_emerLightsRequest</c>):
    /// the gate's first-come order already lets the later of the two finish last.</summary>
    internal static SemaphoreSlim EmerLightsSequenceGate => _emerLightsGate;

    public override bool HandleUIVariableSet(
        string varKey, double value,
        SimConnect.SimVarDefinition varDef,
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        // System Display page selector (accessible synoptic read-out).
        if (varKey == SdPageKey)
            return HandleSystemDisplaySelect(value, simConnect, announcer);

        // ------------------------------------------------------------------
        // 0. Standard SimConnect events and COM frequency set
        //    Handled here to prevent MainForm's redundant announcements.
        //    ProcessSimVarUpdate announces when the SimVar actually changes.
        // ------------------------------------------------------------------
        if (varDef.Type == SimConnect.SimVarType.Event)
        {
            simConnect.SendEvent(varDef.Name);
            return true;
        }

        // COM standby frequency set — validate, convert to Hz, send via SimConnect.
        // Return true to prevent MainForm's "Standby frequency set to xxx" announcement.
        if (varKey.StartsWith("COM_STANDBY_FREQUENCY_SET"))
        {
            if (value >= 118.0 && value <= 136.975)
            {
                uint frequencyHz = (uint)Math.Round(value * 1000000);
                string setEvent = varKey.Contains(":2") ? "COM2_STBY_RADIO_SET_HZ" : "COM_STBY_RADIO_SET_HZ";
                simConnect.SendEvent(setEvent, frequencyHz);
            }
            else
            {
                announcer.AnnounceImmediate("Invalid frequency. Range: 118.000 to 136.975");
            }
            return true;
        }

        // ------------------------------------------------------------------
        // 0a. Emergency Lights selector — sending the SDK event via CDA
        //     only ever cycles the lever upward, leaving Armed → Off
        //     unreachable. TFM's PMDG 747 implementation showed that the
        //     same SDK event accepts the absolute target position when
        //     fired through the standard SimConnect TransmitClientEvent
        //     path (event name "#<id>"), bypassing PMDG's CDA selector.
        //     Must run BEFORE the guarded-switch block below — LTS_EmerLights
        //     is in `_guardedMap`, so without this early-return the guarded
        //     toggle would intercept and only step one detent.
        // ------------------------------------------------------------------
        if (varKey == "LTS_EmerLights")
        {
            int target = (int)value;
            var dm = simConnect.PMDGDataManager;
            if (dm == null || !dm.IsReady)
            {
                announcer.AnnounceImmediate("Switch not ready, please try again in a moment.");
                return true;
            }
            if ((int)dm.GetFieldValue("LTS_EmerLightsSelector") == target)
            {
                return true;
            }
            if (!EventIds.TryGetValue("EVT_OH_EMER_EXIT_LIGHT_SWITCH", out int switchEventId))
            {
                return false;
            }

            // The switch is GUARDED, and the guard must be driven explicitly (user-verified
            // against the real switch via MobiFlight, 2026-08-01): EVT_OH_EMER_EXIT_LIGHT_GUARD
            // takes 0 = closed, 1 = open. ARMED is the normal, guard-closed position; OFF and ON
            // sit outside the guard, so the guard has to be lifted BEFORE the switch will move
            // there, and it closes again when the switch returns to ARMED.
            //
            // An earlier build deliberately never touched the guard, on the belief that opening
            // it left the switch unusable afterwards. That was wrong — the guard is just another
            // event, and driving it is what makes OFF/ON reachable at all.
            //
            // The SWITCH itself still goes out via TransmitClientEvent with the absolute target
            // ("#<id>", see the block comment above) — the CDA selector only ever steps one
            // detent upward, which is why Armed → Off was unreachable through it. The GUARD is a
            // plain momentary CDA event (SendPMDGEvent), the same path the generic guarded-switch
            // dispatch uses.
            //
            // ⚠️ The guard and the switch travel on DIFFERENT transports — the guard is a CDA
            // write (SendPMDGEvent), the switch a TransmitClientEvent — so they are NOT
            // guaranteed to arrive in the order they were issued. Fired back-to-back, the
            // switch could reach PMDG before the guard had opened, and the write was refused:
            // the pilot had to pick the position TWICE (press one opened the guard, press two
            // moved the switch, since by then the guard was already up). A MobiFlight profile
            // doesn't show this because both of its writes take the same path.
            //
            // A short settle gap orders them reliably. 80 ms is the user's own hardware-informed
            // figure and tested good; it is far below the generic SendGuardedSet's 150 ms, so
            // the control still feels immediate. Do NOT drop it back to zero.
            const int EmerLightsArmed = 1;      // 0 = Off, 1 = Armed, 2 = On
            const int GuardSettleMs = 80;       // guard→switch ordering gap (see above)
            bool haveGuard = EventIds.TryGetValue("EVT_OH_EMER_EXIT_LIGHT_GUARD", out int guardEventId);

            if (!haveGuard)
            {
                // No guard event resolved — move the switch alone rather than doing nothing.
                simConnect.SendEvent("#" + switchEventId, (uint)target);
                return true;
            }

            // Fire-and-forget, but deliberately NOT via Task.Run. HandleUIVariableSet is only
            // ever called on the UI thread, and with no ConfigureAwait(false) the awaits below
            // resume there too — so every SimConnect call stays on the UI thread, exactly as the
            // generic SendPMDGGuardedSet path does. Task.Run would move SendEvent onto a pool
            // thread, where its lazy "#<id>" registration races the UI thread on SimConnectManager's
            // UNLOCKED eventIds dictionary.
            async Task DriveEmerLightsAsync(int seq)
            {
                // The settle gap makes these sequences overlap: a second combo commit starts
                // while the first is still mid-gap. See _emerLightsGate for why that must be
                // serialized rather than left to interleave.
                await _emerLightsGate.WaitAsync();
                try
                {
                    if (Volatile.Read(ref _emerLightsRequest) != seq)
                    {
                        return; // a later selection superseded this one — skip it WHOLE
                    }
                    if (target != EmerLightsArmed)
                    {
                        // Leaving the guarded position (to Off or On): lift the guard, let it
                        // land, then move the switch.
                        simConnect.SendPMDGEvent("EVT_OH_EMER_EXIT_LIGHT_GUARD", (uint)guardEventId, 1);
                        await Task.Delay(GuardSettleMs);
                        simConnect.SendEvent("#" + switchEventId, (uint)target);
                    }
                    else
                    {
                        // Back to ARMED: move the switch first, then close the guard over it.
                        simConnect.SendEvent("#" + switchEventId, (uint)target);
                        await Task.Delay(GuardSettleMs);
                        simConnect.SendPMDGEvent("EVT_OH_EMER_EXIT_LIGHT_GUARD", (uint)guardEventId, 0);
                    }
                }
                catch (Exception ex)
                {
                    // Fire-and-forget: an escaped exception would otherwise vanish as an
                    // unobserved task fault, leaving the switch unmoved with nothing in the log
                    // to explain it. A failed guard/switch write must never break the panel.
                    Log.Debug("PMDG", $"Emergency exit lights set to {target} failed: " +
                                      $"{ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    _emerLightsGate.Release();
                }
            }

            _ = DriveEmerLightsAsync(Interlocked.Increment(ref _emerLightsRequest));
            return true;
        }

        // ------------------------------------------------------------------
        // 0b. Temperature-knob variant guards. The cargo temp KNOBS are only
        //     sampled by PMDG's systems on the 777F, and the CABIN temp knob
        //     is dead on the 777F — on the wrong variant the L:var write moves
        //     the visual knob but the system never follows (live-verified both
        //     ways on 77W + 77F, 2026-07; every variant's cockpit behavior XML
        //     carries all six knobs, so the write always "sticks"). Announce
        //     why instead of writing a dead value, and re-request the var so
        //     the combo snaps back to the real (unchanged) value instead of
        //     displaying the refused selection.
        //     Variant identity comes from GetAircraftModel (the CDA's own
        //     AircraftModel field — see the helper above HandleUIVariableSet
        //     for why ICAO can never be used). Unknown model (no CDA snapshot
        //     yet, or a future SDK value we don't know) falls through to the
        //     normal write — same net effect as before the guard existed.
        //     These controls are also HIDDEN from the panel on the wrong
        //     variant (IsPanelControlVisible); this guard remains the backstop
        //     for a panel built before variant detection completed.
        // ------------------------------------------------------------------
        bool isCargoTempKnob = IsCargoTempKnobKey(varKey);
        if (isCargoTempKnob || varKey == "AIR_TempKnobCabin")
        {
            int model = GetAircraftModel(simConnect);
            bool isKnownPax = model is >= 1 and <= 6 and not Model777Freighter;
            if (isCargoTempKnob && isKnownPax)
            {
                announcer.AnnounceImmediate("Cargo temperature knobs are only functional on the 777 freighter.");
                simConnect.RequestVariable(varKey, forceUpdate: true);
                return true;
            }
            if (varKey == "AIR_TempKnobCabin" && model == Model777Freighter)
            {
                announcer.AnnounceImmediate("The cabin temperature selector is not functional on the 777 freighter.");
                simConnect.RequestVariable(varKey, forceUpdate: true);
                return true;
            }
        }

        // ------------------------------------------------------------------
        // 1. Guarded switches — require guard open → toggle → guard close
        // ------------------------------------------------------------------
        if (_guardedMap.TryGetValue(varKey, out var guardPair))
        {
            if (EventIds.TryGetValue(guardPair.Guard, out int gId) &&
                EventIds.TryGetValue(guardPair.Switch, out int sId))
            {
                int targetPos = (int)value;
                var dm = simConnect.PMDGDataManager;
                if (dm == null || !dm.IsReady)
                {
                    announcer.AnnounceImmediate("Switch not ready, please try again in a moment.");
                    return true;
                }
                if ((int)dm.GetFieldValue(varDef.Name) == targetPos)
                {
                    return true; // already at target — no-op
                }
                _ = simConnect.SendPMDGGuardedSet(
                    guardPair.Guard,  (uint)gId,
                    guardPair.Switch, (uint)sId,
                    targetPos);
                return true;
            }
        }

        // ------------------------------------------------------------------
        // 1b. xBAW / Boris soundpack switches (Headphone Simulation,
        //     Passenger Chatter, Hydraulic Pump Model). xBAW repurposes three
        //     existing PMDG switch_NNN_a L-vars as soundpack config gates.
        //     These are PMDG SDK-owned: PMDG rewrites them from the real switch
        //     state every frame, so a raw SetLVar (the fall-through when these
        //     aren't in _simpleEventMap) is reverted within ~1 frame — the
        //     "headset blinks off for 100 ms then snaps back on" symptom. They
        //     must be driven through K:ROTOR_BRAKE with PMDG's <index><action>
        //     encoding, exactly as the FSCopilot profile does:
        //       switch_622 (FLT AUDIO SELECTOR / LOCALVAR_A20)        -> 62201 toggle
        //       switch_623 (CAB AUDIO SELECTOR / chatter Requires<=0) -> 62301 toggle
        //       switch_319 (FEET HEATER idx    / HYD_OPTION)          -> 31907 up / 31908 down
        //     switch_49_a (emergency exit lights) is the soundset's other
        //     chatter gate but is NOT driven here — its normal flight position
        //     (ARMED) already satisfies the gate and it's a safety system.
        //     Direction is taken from the requested target, not the (PMDG-owned,
        //     possibly stale) current value. The cached value only gates a
        //     redundant no-op. 622/623 are single-click toggles (62x01, like
        //     the confirmed-working headset). switch_319 is a 3-position PMDG
        //     knob (0/50/100): a single up-click from 0 lands at 50; reaching
        //     100 or fully OFF from 100 may need a second click — the live
        //     announce reports the true state so the pilot can re-toggle.
        // ------------------------------------------------------------------
        if (varKey == "switch_622_a" || varKey == "switch_623_a" || varKey == "switch_319_a")
        {
            int target = (int)value;
            double? cached = simConnect.GetCachedVariableValue(varKey);
            if (cached.HasValue && (int)cached.Value == target)
                return true; // already in the requested state — no click

            // toB is only consumed by the 319 arm (a 3-position knob needing a
            // directional up/down click). 622/623 are single-click toggles and
            // ignore it.
            bool toB = target >= 50; // 319 only: raising toward the higher detent
            uint code = varKey switch
            {
                "switch_622_a" => 62201u,            // single click toggles the 2-state
                "switch_623_a" => 62301u,            // single click toggles (CAB AUDIO SEL)
                "switch_319_a" => toB ? 31907u : 31908u,
                _              => 0u
            };
            if (code != 0)
                simConnect.SendEvent("ROTOR_BRAKE", code);
            return true;
        }

        // ------------------------------------------------------------------
        // 1c. Armrests — the switch_100N_a anim L:vars are PMDG-SDK-OWNED
        //     read-backs (rewritten from the real armrest state every frame,
        //     same family as the xBAW switches above), so a raw SetLVar
        //     reverts. The EVT_*_ARMREST_* SDK event with a direct-position
        //     CDA param (1 = up, 0 = down) is the actuator; the L:var then
        //     follows (0/100) for the combo read-back. Live-verified.
        // ------------------------------------------------------------------
        if (_armrestEvents.TryGetValue(varKey, out string? armrestEvent))
        {
            if (EventIds.TryGetValue(armrestEvent, out int armrestId))
            {
                simConnect.SendPMDGEvent(armrestEvent, (uint)armrestId, value >= 50 ? 1 : 0);
            }
            return true;
        }

        // ------------------------------------------------------------------
        // 1d. Sliding cockpit windows — there is NO PMDG SDK event for the
        //     window itself (EVT_DOOR_WINDOW_* is a different part): the
        //     cockpit click runs RPN that toggles L:Window_OpenClose_* and
        //     fires the stock exit event (exit 17 = captain, 18 = first
        //     officer), gated on the handle being unlocked AND the clipboard
        //     moved aside. Opening auto-performs that prerequisite sequence
        //     (what a sighted pilot does with three clicks); closing only
        //     closes the window — the handle stays unlocked and can be
        //     re-locked with its own combo once the window has finished
        //     travelling (the model blocks the handle while the window
        //     moves). Calc strings are verbatim from the live-verified
        //     sequence (77W_Cockpit_Behavior.xml Window_OpenClose_* callback).
        // ------------------------------------------------------------------
        // Cockpit door — same write the generic LVar fall-through would do,
        // but through this branch so the set can arm the echo window that
        // keeps the DOOR_CockpitDoorOpen monitor quiet (see the field docs).
        if (varKey == "DOOR_COCKPIT")
        {
            _cockpitDoorSetEcho = DateTime.UtcNow;
            simConnect.SetLVar("door_cockpit", value);
            return true;
        }

        if (varKey == "WINDOW_CA" || varKey == "WINDOW_FO")
        {
            string side = varKey == "WINDOW_CA" ? "CA" : "FO";
            int exitIndex = varKey == "WINDOW_CA" ? 17 : 18;
            string code = value >= 0.5
                ? $"100 (>L:WindowHandle{side}) 100 (>L:WindowClipboard{side}) " +
                  $"1 (>L:Window_OpenClose_{side}, Bool) 1 {exitIndex} (>K:TOGGLE_AIRCRAFT_EXIT_FAST) " +
                  $"0 (>L:WindowClose{side}, Bool) 1 (>L:WindowOpen{side}, Bool)"
                : $"0 (>L:Window_OpenClose_{side}, Bool) 0 {exitIndex} (>K:TOGGLE_AIRCRAFT_EXIT_FAST) " +
                  $"1 (>L:WindowClose{side}, Bool) 0 (>L:WindowOpen{side}, Bool)";
            simConnect.ExecuteCalculatorCode(code);
            return true;
        }

        // ------------------------------------------------------------------
        // 1-speedbrake. Speed-brake lever detents (Control Stand combo on
        //     FCTL_Speedbrake — deliberately NOT in _simpleEventMap, so this
        //     must run before the section-2 lookup). The combo values ARE the
        //     lever's detent rest values (one table, PmdgSpeedBrakeLever.B777).
        //     The base EVT_CONTROL_STAND_SPEED_BRAKE_LEVER is a drag event
        //     (same trap as the flap lever, branch 2f); use the SDK's
        //     per-detent click events, which commit ONLY with
        //     MOUSE_FLAG_LEFTSINGLE as the CDA parameter — the proven
        //     FCTL_Flaps convention, and the same click family live-verified
        //     on the NG3 speed-brake detents (2026-07-03: CDA+LEFTSINGLE on
        //     _ARM lit the ARMED annunciator; the bare param was silent).
        //     No already-there guard: a click into the current detent does
        //     nothing, and the polled read-back cannot say where a moving
        //     lever is now. A SENT click is recorded as a pick, so the settle
        //     announcer stays silent when the lever arrives there (the screen
        //     reader has just read the pick). Not ready: said, like FCTL_Flaps.
        // ------------------------------------------------------------------
        if (varKey == "FCTL_Speedbrake")
        {
            int sbIdx = PmdgSpeedBrakeLever.IndexOfComboValue(PmdgSpeedBrakeLever.B777, value);
            if (sbIdx >= 0)
            {
                string sbDetentEvent = PmdgSpeedBrakeLever.B777[sbIdx].EventName;
                if (EventIds.TryGetValue(sbDetentEvent, out int sbEvId))
                {
                    var sbDm = simConnect.PMDGDataManager;
                    if (sbDm == null || !sbDm.IsReady)
                    {
                        announcer.AnnounceImmediate("Switch not ready, please try again in a moment.");
                        return true;
                    }
                    simConnect.SendPMDGEvent(sbDetentEvent, (uint)sbEvId, PmdgMouseFlags.LeftSingle);
                    _speedBrakeCallout.RecordPick(sbIdx);
                }
            }
            return true;
        }

        // ------------------------------------------------------------------
        // 1e. Synthetic system-test buttons (transmit press/hold/release — the
        //     same live-verified mechanism as the FO executor's pseudo-keys;
        //     timings shared from the executor's public consts). TCAS TEST
        //     commits ONLY via the transmit press/release: the generic momentary
        //     CDA param-1 press is SILENT for this button (live-verified
        //     2026-07-13; same finding family as EVT_OH_FIRE_OVHT_TEST).
        //     Aural "TCAS TEST" → ~8 s → "TCAS TEST PASS" is the verification.
        //     Fire-and-forget: the tests announce themselves aurally in-sim,
        //     no app-side announcement. These keys are deliberately NOT in
        //     _simpleEventMap (this branch must run before the section-2
        //     lookup, which early-returns false for unmapped keys).
        // ------------------------------------------------------------------
        if (varKey == "XPDR_Test" && EventIds.TryGetValue("EVT_TCAS_TEST", out int tcasTestEv))
        {
            _ = HeldTransmitAsync(simConnect, (uint)tcasTestEv,
                MSFSBlindAssist.FirstOfficer.AircraftActionExecutor.QuickTestHoldMs);
            return true;
        }
        if (varKey == "WXR_Test")
        {
            // One at a time, refused aloud: see _wxrTestOp. The gate is shared with the First
            // Officer's test (WxrTestGate), so a flow or tick mid-test refuses the button too; the
            // sequence ends it.
            if (!MSFSBlindAssist.FirstOfficer.WxrTestGate.Pmdg777(simConnect).TryBegin())
            {
                announcer.AnnounceImmediate("Weather radar test still running, please wait.");
                return true;
            }
            _wxrTestOp = WxrTestSequenceAsync(simConnect);
            return true;
        }

        // ------------------------------------------------------------------
        // 2. Look up the event name for this variable key
        // ------------------------------------------------------------------
        if (!_simpleEventMap.TryGetValue(varKey, out string? eventName))
        {
            return false;
        }

        if (!EventIds.TryGetValue(eventName, out int evId))
        {
            return false;
        }

        uint eventId = (uint)evId;

        // ------------------------------------------------------------------
        // 2b. Fuel Control levers — CDA doesn't work for these, use
        //     TransmitClientEvent with "#eventId" PMDG convention
        // ------------------------------------------------------------------
        if (varKey == "ENG_FuelControl_1" || varKey == "ENG_FuelControl_2")
        {
            // Parameter is inverted for this lever: 1=Cutoff, 0=Run
            int target = (int)value == 0 ? 1 : 0;
            simConnect.SendPMDGEvent(eventName, eventId, target);
            return true;
        }

        // ------------------------------------------------------------------
        // 2c. FD and AT Arm switches — require mouse flag simulation to toggle.
        //     Unlike most PMDG switches, these ignore direct position values
        //     and need MOUSE_FLAG_LEFTSINGLE (0x20000000) per the SDK example.
        // ------------------------------------------------------------------
        if (varKey == "MCP_FD_L" || varKey == "MCP_FD_R" ||
            varKey == "MCP_ATArm_L" || varKey == "MCP_ATArm_R")
        {
            int target = (int)value;
            var dm = simConnect.PMDGDataManager;
            if (dm == null || !dm.IsReady)
            {
                announcer.AnnounceImmediate("Switch not ready, please try again in a moment.");
                return true;
            }
            int current = (int)dm.GetFieldValue(varDef.Name);
            if (current == target)
            {
                return true;
            }
            const int MOUSE_FLAG_LEFTSINGLE = 0x20000000;
            simConnect.SendPMDGEvent(eventName, eventId, MOUSE_FLAG_LEFTSINGLE);
            return true;
        }

        // ------------------------------------------------------------------
        // 2d. Ground power switches — momentary push buttons, send parameter 1
        // ------------------------------------------------------------------
        if (varKey == "ELEC_ExtPwrPrim" || varKey == "ELEC_ExtPwrSec")
        {
            simConnect.SendPMDGEvent(eventName, eventId, 1);
            return true;
        }

        // ------------------------------------------------------------------
        // 2e. APU Start — special: send position 2 to the APU selector event,
        //     but only when the selector is already at On (1)
        // ------------------------------------------------------------------
        if (varKey == "ELEC_APU_Start")
        {
            var dm = simConnect.PMDGDataManager;
            if (dm == null || !dm.IsReady)
            {
                announcer.AnnounceImmediate("Switch not ready, please try again in a moment.");
                return true;
            }
            int current = (int)dm.GetFieldValue("ELEC_APU_Selector");
            if (current == 1)
                simConnect.SendPMDGEvent(eventName, eventId, 2); // 2 = Start position
            return true;
        }

        // ------------------------------------------------------------------
        // 2f. Flap lever — the base EVT_CONTROL_STAND_FLAPS_LEVER is a drag
        //     event; sending a detent index to it leaves the lever in an
        //     invalid state and breaks subsequent flap input. Use the
        //     per-detent EVT_CONTROL_STAND_FLAPS_LEVER_<deg> click events
        //     defined in PMDG_777X_SDK.h. They go through the same CDA
        //     control channel but expect MOUSE_FLAG_LEFTSINGLE as the
        //     parameter, matching the SDK's mouse-click convention.
        // ------------------------------------------------------------------
        if (varKey == "FCTL_Flaps")
        {
            int target = (int)value;
            var dm = simConnect.PMDGDataManager;
            if (dm == null || !dm.IsReady)
            {
                announcer.AnnounceImmediate("Switch not ready, please try again in a moment.");
                return true;
            }
            if ((int)dm.GetFieldValue("FCTL_Flaps_Lever") == target)
            {
                return true;
            }
            string detentSuffix = target switch
            {
                0 => "_0",
                1 => "_1",
                2 => "_5",
                3 => "_15",
                4 => "_20",
                5 => "_25",
                6 => "_30",
                _ => string.Empty
            };
            if (detentSuffix.Length == 0) return true;
            string detentEvent = "EVT_CONTROL_STAND_FLAPS_LEVER" + detentSuffix;
            if (EventIds.TryGetValue(detentEvent, out int detentId))
            {
                simConnect.SendPMDGEvent(detentEvent, (uint)detentId, PmdgMouseFlags.LeftSingle);
            }
            return true;
        }

        // ------------------------------------------------------------------
        // 3. Momentary / button press — CDA parameter 1 = "pressed"
        //    (CDA parameter 0 means "not pressed" which is a no-op)
        // ------------------------------------------------------------------
        if (varDef.RenderAsButton || varDef.IsMomentary)
        {
            simConnect.SendPMDGEvent(eventName, eventId, 1);
            return true;
        }

        // ------------------------------------------------------------------
        // 4. Switches with ValueDescriptions — send target position directly via CDA.
        //    Works for both two-position toggles and multi-position selectors.
        //    CDA sends {EventId, PositionValue} to set the switch to the exact
        //    target position — no stepping, no direction ambiguity.
        // ------------------------------------------------------------------
        if (varDef.ValueDescriptions.Count >= 2)
        {
            int target = (int)value;
            var dm = simConnect.PMDGDataManager;
            if (dm == null || !dm.IsReady)
            {
                announcer.AnnounceImmediate("Switch not ready, please try again in a moment.");
                return true;
            }
            int current = (int)dm.GetFieldValue(varDef.Name);
            if (current == target)
            {
                return true;
            }
            simConnect.SendPMDGEvent(eventName, eventId, target);
            return true;
        }

        // ------------------------------------------------------------------
        // 6. No ValueDescriptions — treat as a single toggle/press
        // ------------------------------------------------------------------
        simConnect.SendPMDGEvent(eventName, eventId);
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>Stabiliser UNITS, keyed on the quantised value it speaks — see <see cref="Pmdg777StabTrim"/>.</remarks>
    protected override (double Key, string Phrase) DescribeElevatorTrim(double degrees)
    {
        double units = Pmdg777StabTrim.UnitsFromDegrees(degrees);
        return (units, Pmdg777StabTrim.DescribeUnits(units));
    }

    public override bool ProcessSimVarUpdate(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        if (base.ProcessSimVarUpdate(varName, value, announcer))
        {
            return true;
        }

        // Suppress raw value announcements for momentary button/switch states.
        // These fields briefly go to 1 then back to 0. Only allow annunciator
        // lights (_annun) through — they have explicit handlers below.
        if (SuppressedButtonKeys.Contains(varName))
        {
            return true; // Suppress — not an annunciator light
        }

        // Headphone Simulation (switch_622_a / LOCALVAR_A20). Declared 2-state
        // (0 = Off, 100 = On), but PMDG can momentarily report a mid-detent
        // during a ROTOR_BRAKE click — without an explicit handler the generic
        // exact-key ValueDescriptions path would speak a raw "50.0" before
        // settling. Any positive value reads as On; first poll cached silently.
        if (varName == "switch_622_a")
        {
            int now = value <= 0 ? 0 : 1;
            if (_prevHeadphoneSimOn >= 0 && now != _prevHeadphoneSimOn)
                announcer.Announce(now == 1 ? "Headphone Simulation: On" : "Headphone Simulation: Off");
            _prevHeadphoneSimOn = now;
            return true;
        }

        // Passenger chatter (switch_623_a / CAB AUDIO SELECTOR). Gate semantics:
        // chatter plays when the selector is <= 0, muted when > 0 (any positive
        // value, including mid-detents). Announce "Passenger Chatter: On/Off"
        // on a real state change; first poll is cached silently. Return true to
        // suppress the generic exact-key announce (which would say "50.0" for an
        // intermediate selector position).
        if (varName == "switch_623_a")
        {
            int now = value <= 0 ? 1 : 0; // 1 = chatter audible (On)
            if (_prevPaxChatterOn >= 0 && now != _prevPaxChatterOn)
                announcer.Announce(now == 1 ? "Passenger Chatter: On" : "Passenger Chatter: Off");
            _prevPaxChatterOn = now;
            return true;
        }

        // Hydraulic pump model (switch_319_a / HYD_OPTION). The xBAW soundset
        // repurposes the CAPTAIN FOOT HEATER knob (SDK switch 319) as its
        // hydraulic-pump-model gate — they are ONE physical knob. The separate
        // foot-heater combos were removed (2026-06) because exposing both drove
        // the same knob from two controls (the reported cross-wiring), so this
        // is now the single control for switch 319. Auto-announce stays SILENT:
        // the screen reader speaks the combo selection on change (and the global
        // UI-set-echo suppression keeps that from double-speaking), while a
        // background nudge of a niche soundpack gate isn't worth a callout. The
        // Boris panel combo shows the Vickers state on demand. Return true so
        // the generic exact-key path can't speak a raw "50.0" at the mid-detent.
        if (varName == "switch_319_a")
        {
            return true;
        }

        // Cockpit Door. Announce real background changes only — a change
        // inside the combo's echo window stays silent (the screen reader
        // already voiced the combo selection; see _cockpitDoorSetEcho).
        // First poll is cached silently. NOTE: ProcessSimVarUpdate receives
        // the VARKEY ("DOOR_CockpitDoor") — OnPMDGVariableChanged translates
        // the struct field name (DOOR_CockpitDoorOpen) to the key before the
        // event enters the pipeline; matching the field name never fires.
        if (varName == "DOOR_CockpitDoor")
        {
            int now = value >= 0.5 ? 1 : 0;
            bool comboEcho = (DateTime.UtcNow - _cockpitDoorSetEcho).TotalSeconds < 3.0;
            if (_prevCockpitDoorOpen >= 0 && now != _prevCockpitDoorOpen && !comboEcho)
                announcer.Announce(now == 1 ? "Cockpit Door: Open" : "Cockpit Door: Closed");
            _prevCockpitDoorOpen = now;
            return true;
        }

        // Altimeter setting — announce changes, suppress initial value
        if (varName == "ALTIMETER_SETTING")
        {
            double inHg = value;

            // First update, or one inside the settle after a context reset: store silently
            if (double.IsNaN(_lastAnnouncedAltimeter) || _altimeterSettleDeliveriesLeft > 0)
            {
                _lastAnnouncedAltimeter = inHg;
                if (_altimeterSettleDeliveriesLeft > 0)
                    _altimeterSettleDeliveriesLeft = AltimeterSettleQuietDeliveries; // still publishing
                return true;
            }

            // Debounce — skip if less than 0.005 inHg change
            if (Math.Abs(inHg - _lastAnnouncedAltimeter) < 0.005)
                return true;

            _lastAnnouncedAltimeter = inHg;
            announcer.Announce(AltimeterPhrase.Sentence(inHg));
            return true;
        }

        // Speed brake — the resting lever position, from the one detent table,
        // on a trailing-edge settle timer (see _speedBrakeCallout).
        if (varName == "FCTL_Speedbrake")
        {
            _speedBrakeCallout.OnSample(value, announcer);
            return true;
        }

        // MCP display value announcements
        if (varName == "MCP_IASMach")
        {
            if (value < 10)
                announcer.Announce(FormattableString.Invariant($"MCP Mach {value:F2}"));
            else
                announcer.Announce($"MCP speed {(int)Math.Round(value)} knots");
            return true;
        }

        if (varName == "MCP_Heading")
        {
            announcer.Announce($"MCP heading {(int)Math.Round(value)}");
            return true;
        }

        if (varName == "MCP_Altitude")
        {
            announcer.Announce($"MCP altitude {(int)Math.Round(value)} feet");
            return true;
        }

        if (varName == "MCP_VertSpeed")
        {
            announcer.Announce($"VS {(int)Math.Round(value)} feet per minute");
            return true;
        }

        if (varName == "MCP_IASBlank" && value > 0)
        {
            announcer.Announce("Speed managed by FMC");
            return true;
        }

        if (varName == "MCP_VertSpeedBlank" && value > 0)
        {
            announcer.Announce("Vertical speed blank");
            return true;
        }

        if (varName == "MCP_FPA")
        {
            float fpa = (float)value;
            announcer.Announce(FormattableString.Invariant($"FPA {fpa:F1} degrees"));
            return true;
        }

        // MCP mode annunciator announcements
        if (varName == "MCP_AP_L")
        {
            announcer.Announce(value > 0 ? "Autopilot left engaged" : "Autopilot left disengaged");
            return true;
        }

        if (varName == "MCP_AP_R")
        {
            announcer.Announce(value > 0 ? "Autopilot right engaged" : "Autopilot right disengaged");
            return true;
        }

        if (varName == "MCP_AT")
        {
            announcer.Announce(value > 0 ? "Autothrottle engaged" : "Autothrottle disengaged");
            return true;
        }

        if (varName == "MCP_LNAV")
        {
            announcer.Announce(value > 0 ? "LNAV engaged" : "LNAV disengaged");
            return true;
        }

        if (varName == "MCP_VNAV")
        {
            announcer.Announce(value > 0 ? "VNAV engaged" : "VNAV disengaged");
            return true;
        }

        if (varName == "MCP_FLCH")
        {
            announcer.Announce(value > 0 ? "FLCH engaged" : "FLCH disengaged");
            return true;
        }

        if (varName == "MCP_HDG_HOLD")
        {
            announcer.Announce(value > 0 ? "Heading hold engaged" : "Heading hold disengaged");
            return true;
        }

        if (varName == "MCP_VS_FPA")
        {
            announcer.Announce(value > 0 ? "VS/FPA engaged" : "VS/FPA disengaged");
            return true;
        }

        if (varName == "MCP_ALT_HOLD")
        {
            announcer.Announce(value > 0 ? "Altitude hold engaged" : "Altitude hold disengaged");
            return true;
        }

        if (varName == "MCP_LOC")
        {
            announcer.Announce(value > 0 ? "Localizer engaged" : "Localizer disengaged");
            return true;
        }

        if (varName == "MCP_APP")
        {
            announcer.Announce(value > 0 ? "Approach engaged" : "Approach disengaged");
            return true;
        }

        // Master warning and caution
        if (varName == "WARN_annunMasterWarning_L")
        {
            announcer.Announce(value > 0 ? "Master WARNING" : "Master WARNING cleared");
            return true;
        }

        if (varName == "WARN_annunMasterCaution_L")
        {
            announcer.Announce(value > 0 ? "Master CAUTION" : "Master CAUTION cleared");
            return true;
        }

        // FMC V-speeds — suppress when 0 (not yet set)
        if (varName == "FMC_V1")
        {
            if (value > 0)
                announcer.Announce($"V1 {(int)Math.Round(value)} knots");
            return true;
        }
        if (varName == "FMC_VR")
        {
            if (value > 0)
                announcer.Announce($"VR {(int)Math.Round(value)} knots");
            return true;
        }
        if (varName == "FMC_V2")
        {
            if (value > 0)
                announcer.Announce($"V2 {(int)Math.Round(value)} knots");
            return true;
        }
        if (varName == "FMC_CruiseAlt")
        {
            if (value > 0)
                announcer.Announce($"Cruise altitude {(int)Math.Round(value)} feet");
            return true;
        }


        // APU Selector — custom announcement to handle all positions including Start (2)
        if (varName == "ELEC_APU_Selector")
        {
            string state = (int)value switch
            {
                0 => "Off",
                1 => "On",
                2 => "Start",
                _ => ((int)value).ToString()
            };
            announcer.Announce($"APU Selector {state}");
            return true;
        }

        // APU Running state
        if (varName == "MON_APURunning")
        {
            announcer.Announce(value > 0 ? "APU running" : "APU shut down");
            return true;
        }

        // COM/squawk announcements — only announce when value actually changes
        if (varName == "COM1_ActiveFreq")
        {
            if (_lastComActiveFreq1 > 0 && Math.Abs(value - _lastComActiveFreq1) > 0.001)
                announcer.Announce(FormattableString.Invariant($"COM1 active {value:F3}"));
            _lastComActiveFreq1 = value;
            return true;
        }
        if (varName == "COM_STANDBY_FREQUENCY_SET:1")
        {
            if (_lastComStandbyFreq1 > 0 && Math.Abs(value - _lastComStandbyFreq1) > 0.001)
                announcer.Announce(FormattableString.Invariant($"COM1 standby {value:F3}"));
            _lastComStandbyFreq1 = value;
            return true;
        }
        if (varName == "COM2_ActiveFreq")
        {
            if (_lastComActiveFreq2 > 0 && Math.Abs(value - _lastComActiveFreq2) > 0.001)
                announcer.Announce(FormattableString.Invariant($"COM2 active {value:F3}"));
            _lastComActiveFreq2 = value;
            return true;
        }
        if (varName == "COM_STANDBY_FREQUENCY_SET:2")
        {
            if (_lastComStandbyFreq2 > 0 && Math.Abs(value - _lastComStandbyFreq2) > 0.001)
                announcer.Announce(FormattableString.Invariant($"COM2 standby {value:F3}"));
            _lastComStandbyFreq2 = value;
            return true;
        }
        if (varName == "TRANSPONDER_CODE_SET")
        {
            if (_lastSquawkCode > 0 && Math.Abs(value - _lastSquawkCode) > 0.5)
            {
                int bcd = (int)value;
                int d1 = (bcd >> 12) & 0xF;
                int d2 = (bcd >> 8) & 0xF;
                int d3 = (bcd >> 4) & 0xF;
                int d4 = bcd & 0xF;
                announcer.Announce($"Squawk {d1}{d2}{d3}{d4}");
            }
            _lastSquawkCode = value;
            return true;
        }

        return false;
    }
    /// <summary>
    /// No camera move: this aircraft's instrument view indices are unmeasured, so every read
    /// captures the current view (Pmdg777DisplayReads).
    /// </summary>
    protected override IReadOnlyList<AiDisplayRead> DisplayReads => Pmdg777DisplayReads.All;

    /// <summary>Output-mode Shift+1..5 flap maneuver speed readout: a fresh
    /// gross-weight read per press (PMDG777_FLAP_SPEEDS_GW is OnRequest), spoken
    /// through FlapManeuverSpeeds.AnnounceAsync. The variant comes from the CDA
    /// AircraftModel; before the first snapshot it is unknown and the readout says
    /// unavailable.</summary>
    private static void AnnounceFlapManeuverSpeed(int scheduleIndex,
        SimConnect.SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        _ = FlapManeuverSpeeds.AnnounceAsync(simConnect, announcer, "PMDG777_FLAP_SPEEDS_GW", "PMDG", lbs =>
        {
            int model = GetAircraftModel(simConnect);
            if (!Pmdg777FlapSpeeds.IsKnownModel(model))
                Log.Info("PMDG", $"Flap speeds: unknown 777 AircraftModel {model}");
            return Pmdg777FlapSpeeds.Describe(lbs, model, scheduleIndex);
        });
    }


    public override bool HandleHotkeyAction(
        HotkeyAction action,
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        Form parentForm,
        HotkeyManager hotkeyManager)
    {
        switch (action)
        {
            // ------------------------------------------------------------------
            // MCP Readouts
            // ------------------------------------------------------------------

            case HotkeyAction.ReadHeading:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                int heading = (int)dm.GetFieldValue("MCP_Heading");
                string hdgMode = (int)dm.GetFieldValue("MCP_HDGDial_Mode") == 0 ? "HDG" : "TRK";
                string lateralMode = "";
                if ((int)dm.GetFieldValue("MCP_annunLNAV") > 0) lateralMode = ", LNAV";
                else if ((int)dm.GetFieldValue("MCP_annunHDG_HOLD") > 0) lateralMode = ", HDG HOLD";
                announcer.AnnounceImmediate($"{hdgMode} {heading}{lateralMode}");
                return true;
            }

            case HotkeyAction.ReadSpeed:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                bool isBlank = (int)dm.GetFieldValue("MCP_IASBlank") > 0;
                if (isBlank)
                {
                    string mode = "";
                    if ((int)dm.GetFieldValue("MCP_annunVNAV") > 0) mode = ", VNAV";
                    announcer.AnnounceImmediate($"Speed managed by FMC{mode}");
                }
                else
                {
                    float speed = (float)dm.GetFieldValue("MCP_IASMach");
                    string speedText = speed < 10f
                        ? FormattableString.Invariant($"Mach {speed:F2}")
                        : $"Speed {(int)Math.Round(speed)} knots";
                    string speedMode = "";
                    if ((int)dm.GetFieldValue("MCP_annunFLCH") > 0) speedMode = ", FLCH";
                    announcer.AnnounceImmediate($"{speedText}{speedMode}");
                }
                return true;
            }

            case HotkeyAction.ReadAltitude:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                int altitude = (int)dm.GetFieldValue("MCP_Altitude");
                string altMode = "";
                if ((int)dm.GetFieldValue("MCP_annunVNAV") > 0) altMode = ", VNAV";
                else if ((int)dm.GetFieldValue("MCP_annunFLCH") > 0) altMode = ", FLCH";
                else if ((int)dm.GetFieldValue("MCP_annunALT_HOLD") > 0) altMode = ", ALT HOLD";
                announcer.AnnounceImmediate($"Altitude {altitude}{altMode}");
                return true;
            }

            case HotkeyAction.ReadFCUVerticalSpeedFPA:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                int vsMode = (int)dm.GetFieldValue("MCP_VSDial_Mode");
                string vsEngaged = (int)dm.GetFieldValue("MCP_annunVS_FPA") > 0 ? ", engaged" : "";
                if (vsMode == 1)
                {
                    float fpa = (float)dm.GetFieldValue("MCP_FPA");
                    announcer.AnnounceImmediate(FormattableString.Invariant($"FPA {fpa:+0.0;-0.0;0.0} degrees{vsEngaged}"));
                }
                else
                {
                    int vs = (int)dm.GetFieldValue("MCP_VertSpeed");
                    announcer.AnnounceImmediate($"Vertical speed {vs} feet per minute{vsEngaged}");
                }
                return true;
            }

            // ------------------------------------------------------------------
            // Fuel Readout
            // ------------------------------------------------------------------

            case HotkeyAction.ReadFuelQuantity:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                int left   = (int)Math.Round(dm.GetFieldValue("FUEL_QtyLeft"));
                int center = (int)Math.Round(dm.GetFieldValue("FUEL_QtyCenter"));
                int right  = (int)Math.Round(dm.GetFieldValue("FUEL_QtyRight"));
                int aux    = (int)Math.Round(dm.GetFieldValue("FUEL_QtyAux"));
                int total  = left + center + right + aux;
                announcer.AnnounceImmediate(
                    $"Total {total} pounds, left {left}, center {center}, right {right}, aux {aux}");
                return true;
            }

            // ------------------------------------------------------------------
            // Flaps and Gear
            // ------------------------------------------------------------------

            case HotkeyAction.ReadFlaps:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                int lever = (int)dm.GetFieldValue("FCTL_Flaps_Lever");
                string position = lever switch
                {
                    0 => "Up",
                    1 => "1",
                    2 => "5",
                    3 => "15",
                    4 => "20",
                    5 => "25",
                    6 => "30",
                    _ => lever.ToString()
                };
                announcer.AnnounceImmediate($"Flaps {position}");
                return true;
            }

            case HotkeyAction.ReadGear:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                int gear = (int)dm.GetFieldValue("GEAR_Lever");
                // GEAR_Lever: 0 = up, 1 = down
                announcer.AnnounceImmediate(gear == 0 ? "Gear up" : "Gear down");
                return true;
            }

            // ------------------------------------------------------------------
            // Altimeter (EFIS baro)
            // ------------------------------------------------------------------

            case HotkeyAction.ReadAltimeter:
            {
                // Read actual altimeter setting from cached SimConnect variable
                double? inHgRaw = simConnect.GetCachedVariableValue("ALTIMETER_SETTING");
                if (inHgRaw == null)
                {
                    announcer.AnnounceImmediate("Altimeter not available");
                    return true;
                }

                // "Altimeter standard" at 29.92 inHg (1013.25 hPa), otherwise both units, hPa
                // first as on the Fenix, with a decimal point in any Windows culture.
                announcer.AnnounceImmediate(AltimeterPhrase.Sentence(inHgRaw.Value));
                return true;
            }

            case HotkeyAction.ReadDistanceToTOD:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;

                // Enhanced mode: probe the PROG page on demand. The monitor
                // primed the right CDU at startup but doesn't poll between
                // presses — see PMDGProgPageMonitor.ReadProgPageAsync.
                // Fallback chain mirrors TFM's PhaseAwareDescent: TOC if
                // not yet passed → step climb if not "NONE" → TOD →
                // SDK FMC_DistanceToTOD as last resort.
                if (Settings.SettingsManager.Current.PMDGEnhancedDistanceMode &&
                    parentForm is MainForm pfTod)
                {
                    var monitor = pfTod.GetPMDGProgPageMonitor();
                    if (monitor != null)
                    {
                        // Fire-and-forget. Every press live-reads the PROG
                        // page (~150 ms on-PROG, ~500 ms if it must switch
                        // pages first) so the distance is always current —
                        // the FMC ticks every mile and the readout must too.
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                var prog = await monitor.ReadProgPageAsync();
                                if (prog != null && prog.IsValid)
                                {
                                    if (!prog.TOCPassed && prog.DistanceToTOC > 0)
                                    {
                                        string eta = !string.IsNullOrEmpty(prog.ETAToTOC) ? $", {prog.ETAToTOC}" : "";
                                        announcer.AnnounceImmediate(
                                            $"Distance to T O C: {Math.Round(prog.DistanceToTOC)}{eta}");
                                        return;
                                    }
                                    if (!prog.StepClimbIsNone && prog.DistanceToStepClimb > 0)
                                    {
                                        string eta = !string.IsNullOrEmpty(prog.ETAToStepClimb) ? $", {prog.ETAToStepClimb}" : "";
                                        announcer.AnnounceImmediate(
                                            $"Distance to step climb: {Math.Round(prog.DistanceToStepClimb)}{eta}");
                                        return;
                                    }
                                    if (prog.DistanceToTOD > 0)
                                    {
                                        string eta = !string.IsNullOrEmpty(prog.ETAToTOD) ? $", {prog.ETAToTOD}" : "";
                                        announcer.AnnounceImmediate(
                                            $"Distance to T O D: {Math.Round(prog.DistanceToTOD)}{eta}");
                                        return;
                                    }
                                    // PROG showed none of those phases — fall through to SDK.
                                }
                                AnnounceTODFromSDK(simConnect, dm, announcer);
                            }
                            catch (Exception ex)
                            {
                                // Fire-and-forget: an escaped exception would vanish
                                // as an unobserved task fault, leaving the press
                                // silent with nothing in the log to explain it.
                                // ReadProgPageAsync never throws, so reaching here
                                // means the SDK readout itself failed — there is no
                                // further fallback to try, only a record to leave.
                                Log.Debug("PMDG", $"TOD readout failed: {ex.GetType().Name}: {ex.Message}");
                            }
                        });
                        return true;
                    }
                }

                AnnounceTODFromSDK(simConnect, dm, announcer);
                return true;
            }

            case HotkeyAction.ReadDistanceToDest:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;

                // Enhanced mode: probe the PROG DEST line on demand.
                if (Settings.SettingsManager.Current.PMDGEnhancedDistanceMode &&
                    parentForm is MainForm pfd)
                {
                    var monitor = pfd.GetPMDGProgPageMonitor();
                    if (monitor != null)
                    {
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                var prog = await monitor.ReadProgPageAsync();
                                if (prog != null && prog.IsValid && prog.DistanceToDest >= 0)
                                {
                                    string distStr = Math.Round(prog.DistanceToDest)
                                        .ToString(System.Globalization.CultureInfo.InvariantCulture);
                                    string etaStr = !string.IsNullOrEmpty(prog.ETAToDest) ? $" {prog.ETAToDest}" : "";
                                    string fuelStr = prog.LandingFuel >= 0
                                        ? FormattableString.Invariant($", landing fuel {prog.LandingFuel:F1}")
                                        : "";
                                    announcer.AnnounceImmediate(
                                        $"Distance to destination: {distStr}{etaStr}{fuelStr}");
                                    return;
                                }
                                AnnounceDestFromSDK(simConnect, dm, announcer);
                            }
                            catch (Exception ex)
                            {
                                // See the TOD handler — same fire-and-forget rule.
                                Log.Debug("PMDG", $"Destination readout failed: {ex.GetType().Name}: {ex.Message}");
                            }
                        });
                        return true;
                    }
                }

                AnnounceDestFromSDK(simConnect, dm, announcer);
                return true;
            }

            // ------------------------------------------------------------------
            // MCP Direct-Set Input Dialogs
            // ------------------------------------------------------------------

            case HotkeyAction.FCUSetHeading:
            {
                hotkeyManager.ExitInputHotkeyMode();
                ShowPMDGHeadingDialog(simConnect, announcer, parentForm);
                return true;
            }

            case HotkeyAction.FCUSetSpeed:
            {
                hotkeyManager.ExitInputHotkeyMode();
                ShowPMDGSpeedDialog(simConnect, announcer, parentForm);
                return true;
            }

            case HotkeyAction.FCUSetAltitude:
            {
                hotkeyManager.ExitInputHotkeyMode();
                ShowPMDGAltitudeDialog(simConnect, announcer, parentForm);
                return true;
            }

            case HotkeyAction.FCUSetVS:
            {
                hotkeyManager.ExitInputHotkeyMode();
                ShowPMDGVSDialog(simConnect, announcer, parentForm);
                return true;
            }

            case HotkeyAction.FCUSetAutopilot:
            {
                hotkeyManager.ExitInputHotkeyMode();
                ShowPMDGAutopilotWindow(
                    PMDGAutopilotRows.For777(), "777 Autopilot", simConnect, announcer, parentForm);
                return true;
            }

            // CDU handled by MainForm (Task 13)
            case HotkeyAction.ShowFenixMCDU:
                return false;

            // EFB handled by MainForm.
            case HotkeyAction.ShowPMDGEFB:
            case HotkeyAction.ShowPMDGEFBFirstOfficer:
                return false;


            // Alt+P / Alt+N / Alt+I / Alt+E are dispatched from Pmdg777DisplayReads by the base.

            case HotkeyAction.ReadFuelInfo:
            {
                var dm = simConnect.PMDGDataManager;
                if (dm == null) return false;
                int leftKg   = (int)Math.Round(dm.GetFieldValue("FUEL_QtyLeft") * 0.453592);
                int centerKg = (int)Math.Round(dm.GetFieldValue("FUEL_QtyCenter") * 0.453592);
                int rightKg  = (int)Math.Round(dm.GetFieldValue("FUEL_QtyRight") * 0.453592);
                int auxKg    = (int)Math.Round(dm.GetFieldValue("FUEL_QtyAux") * 0.453592);
                int totalKg  = leftKg + centerKg + rightKg + auxKg;
                announcer.AnnounceImmediate(
                    $"Total {totalKg} kilograms, left {leftKg}, center {centerKg}, right {rightKg}, aux {auxKg}");
                return true;
            }

            // W key — PMDG 777 repurposes waypoint-info key for gross weight (lbs)
            case HotkeyAction.ReadWaypointInfo:
            {
                simConnect.RequestSingleValue(
                    (int)SimConnect.SimConnectManager.DATA_DEFINITIONS.DEF_GROSS_WEIGHT,
                    "TOTAL WEIGHT", "pounds", "GROSS_WEIGHT");
                return true;
            }

            case HotkeyAction.ReadGrossWeightKg:
            {
                simConnect.RequestSingleValue(
                    (int)SimConnect.SimConnectManager.DATA_DEFINITIONS.DEF_GROSS_WEIGHT_KG,
                    "TOTAL WEIGHT", "pounds", "GROSS_WEIGHT_KG");
                return true;
            }

            // ------------------------------------------------------------------
            // Flap maneuvering speeds — output-mode Shift+1..5 (the slots the
            // PMDG 737 and iFly use). CALCULATED from live gross weight over this
            // variant's measured VREF30 table (Pmdg777FlapSpeeds); the readout
            // says "calculated" because nothing exposes the PFD bugs.
            // ------------------------------------------------------------------
            case HotkeyAction.ReadSpeedGD:  AnnounceFlapManeuverSpeed(0, simConnect, announcer); return true; // Shift+1: flaps up
            case HotkeyAction.ReadSpeedS:   AnnounceFlapManeuverSpeed(1, simConnect, announcer); return true; // Shift+2: flaps 1
            case HotkeyAction.ReadSpeedF:   AnnounceFlapManeuverSpeed(2, simConnect, announcer); return true; // Shift+3: flaps 5
            case HotkeyAction.ReadSpeedVLS: AnnounceFlapManeuverSpeed(3, simConnect, announcer); return true; // Shift+4: flaps 15
            case HotkeyAction.ReadSpeedVS:  AnnounceFlapManeuverSpeed(4, simConnect, announcer); return true; // Shift+5: flaps 20

            case HotkeyAction.MonitorManager:
                // PMDG announcement monitor (Input + Ctrl+M). Hotkey arrives in
                // Output mode through the global Ctrl+M handler; if the user
                // happens to be in input-mode chord, that path also dispatches
                // here. Either way we want the form, not the alt-aircraft
                // path.
                hotkeyManager.ExitOutputHotkeyMode();
                if (parentForm is MainForm pf)
                {
                    pf.ShowPMDGAnnouncementMonitorDialog();
                }
                return true;

            default:
                return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
        }
    }

    // =========================================================================
    // FCU Request Override Methods
    // =========================================================================

    public override void RequestFCUHeading(SimConnect.SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        var dm = simConnect.PMDGDataManager;
        if (dm == null) return;
        int heading = (int)dm.GetFieldValue("MCP_Heading");
        announcer.AnnounceImmediate($"Heading {heading}");
    }

    public override void RequestFCUSpeed(SimConnect.SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        var dm = simConnect.PMDGDataManager;
        if (dm == null) return;
        float speed = (float)dm.GetFieldValue("MCP_IASMach");
        string speedText = speed < 10f
            ? FormattableString.Invariant($"Mach {speed:F2}")
            : $"Speed {(int)Math.Round(speed)} knots";
        announcer.AnnounceImmediate(speedText);
    }

    public override void RequestFCUAltitude(SimConnect.SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        var dm = simConnect.PMDGDataManager;
        if (dm == null) return;
        int altitude = (int)dm.GetFieldValue("MCP_Altitude");
        announcer.AnnounceImmediate($"Altitude {altitude}");
    }

    public override void RequestFCUVerticalSpeed(SimConnect.SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        var dm = simConnect.PMDGDataManager;
        if (dm == null) return;
        int vsMode = (int)dm.GetFieldValue("MCP_VSDial_Mode");
        if (vsMode == 1)
        {
            float fpa = (float)dm.GetFieldValue("MCP_FPA");
            announcer.AnnounceImmediate(FormattableString.Invariant($"FPA {fpa:+0.0;-0.0;0.0} degrees"));
        }
        else
        {
            int vs = (int)dm.GetFieldValue("MCP_VertSpeed");
            announcer.AnnounceImmediate($"Vertical speed {vs} feet per minute");
        }
    }

    // =========================================================================
    // MCP Direct-Set Dialog Helpers
    // =========================================================================

    private void SendPMDGMomentary(SimConnect.SimConnectManager simConnect, string eventName)
    {
        if (EventIds.TryGetValue(eventName, out int evId))
            simConnect.SendPMDGEvent(eventName, (uint)evId, 1);
    }

    // FormatEtaFromDistance, AnnounceTODFromSDK, AnnounceDestFromSDK moved to
    // BaseAircraftDefinition (byte-identical PMDG 737/777 pair).

    private void ShowPMDGHeadingDialog(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var dm = simConnect.PMDGDataManager;

        var toggles = new List<ToggleButtonDef>
        {
            new("&Intervene", () => "", () => SendPMDGMomentary(simConnect, "EVT_MCP_HEADING_PUSH_SWITCH")),
            new("&Mode", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_HDGDial_Mode") == 0 ? "HDG" : "TRK";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_HDG_TRK_SWITCH")),
            new("&LNAV", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_annunLNAV") > 0 ? "Engaged" : "Off";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_LNAV_SWITCH")),
            new("&Heading Hold", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_annunHDG_HOLD") > 0 ? "Engaged" : "Off";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_HDG_HOLD_SWITCH")),
        };

        var dialog = new ValueInputForm(
            "MCP Heading", "heading", "0-359", announcer,
            input =>
            {
                if (int.TryParse(input, out int val) && val >= 0 && val <= 359)
                    return (true, "");
                return (false, "Enter a heading between 0 and 359");
            },
            toggles,
            input =>
            {
                if (int.TryParse(input, out int hdg))
                {
                    if (EventIds.TryGetValue("EVT_MCP_HDGTRK_SET", out int evId))
                        simConnect.SendPMDGEvent("EVT_MCP_HDGTRK_SET", (uint)evId, hdg);
                }
            });

        dialog.ShowCancelButton = false;
        dialog.Show(parentForm);
    }

    private void ShowPMDGSpeedDialog(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var dm = simConnect.PMDGDataManager;

        var toggles = new List<ToggleButtonDef>
        {
            new("&Intervene", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_IASBlank") > 0 ? "Off" : "Active";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_SPEED_PUSH_SWITCH")),
            new("&Mode", () =>
            {
                if (dm == null) return "?";
                float speed = (float)dm.GetFieldValue("MCP_IASMach");
                return speed < 10f ? "Mach" : "IAS";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_IAS_MACH_SWITCH")),
        };

        var dialog = new ValueInputForm(
            "MCP Speed", "speed", "IAS: 100-399 / Mach: M0.00-M0.99", announcer,
            input =>
            {
                if (TryParseSpeedInput(input, out bool isMach, out double val))
                {
                    if (isMach && val >= 0.0 && val < 10.0) return (true, "");
                    if (!isMach && val >= 100 && val <= 399) return (true, "");
                }
                return (false, "Enter knots (100-399) or Mach (M0.00-M0.99)");
            },
            toggles,
            input =>
            {
                if (!TryParseSpeedInput(input, out bool isMach, out double spd))
                    return;
                if (isMach)
                {
                    int machVal = (int)Math.Round(spd * 1000);
                    if (EventIds.TryGetValue("EVT_MCP_MACH_SET", out int evId))
                        simConnect.SendPMDGEvent("EVT_MCP_MACH_SET", (uint)evId, machVal);
                }
                else
                {
                    int iasVal = (int)Math.Round(spd);
                    if (EventIds.TryGetValue("EVT_MCP_IAS_SET", out int evId))
                        simConnect.SendPMDGEvent("EVT_MCP_IAS_SET", (uint)evId, iasVal);
                }
            });

        dialog.ShowCancelButton = false;
        dialog.Show(parentForm);
    }

    /// <summary>
    /// Parse the speed dialog input. Accepts "M0.85" / "m0.85" / ".85" / "0.85"
    /// as Mach, or "250" as IAS. Anything in [0..10) is treated as Mach.
    /// Ported from PMDG737Definition.TryParseSpeedInput (Task 9.8) so the 777
    /// speed dialog accepts the same M-prefix Mach entries as the 737. Kept as
    /// a separate copy — the two aircraft's speed dialogs build their own
    /// ValueInputForm with different toggle sets and don't share a base
    /// helper — see PMDG737Definition.cs for the canonical original.
    /// </summary>
    private static bool TryParseSpeedInput(string input, out bool isMach, out double value)
    {
        isMach = false;
        value = 0;
        if (string.IsNullOrWhiteSpace(input)) return false;

        string trimmed = input.Trim();
        bool hasMachPrefix = trimmed.StartsWith("M", StringComparison.OrdinalIgnoreCase);
        if (hasMachPrefix) trimmed = trimmed.Substring(1);

        if (!Utils.NumberParsing.TryParseTyped(trimmed, out value))
            return false;

        // Either explicit M prefix, or a value < 10 (interpreted as Mach).
        isMach = hasMachPrefix || value < 10.0;
        return true;
    }

    private void ShowPMDGAltitudeDialog(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var dm = simConnect.PMDGDataManager;

        var toggles = new List<ToggleButtonDef>
        {
            new("&Intervene", () => "", () => SendPMDGMomentary(simConnect, "EVT_MCP_ALTITUDE_PUSH_SWITCH")),
            new("&VNAV", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_annunVNAV") > 0 ? "Engaged" : "Off";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_VNAV_SWITCH")),
            new("&Level Change", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_annunFLCH") > 0 ? "Engaged" : "Off";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_LVL_CHG_SWITCH")),
            new("Altitude &Hold", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_annunALT_HOLD") > 0 ? "Engaged" : "Off";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_ALT_HOLD_SWITCH")),
        };

        var dialog = new ValueInputForm(
            "MCP Altitude", "altitude", "0-45000", announcer,
            input =>
            {
                if (int.TryParse(input, out int val) && val >= 0 && val <= 45000)
                    return (true, "");
                return (false, "Enter a value between 0 and 45000");
            },
            toggles,
            input =>
            {
                if (int.TryParse(input, out int alt))
                {
                    if (EventIds.TryGetValue("EVT_MCP_ALT_SET", out int evId))
                        simConnect.SendPMDGEvent("EVT_MCP_ALT_SET", (uint)evId, alt);
                }
            });

        dialog.ShowCancelButton = false;
        dialog.Show(parentForm);
    }

    private void ShowPMDGVSDialog(
        SimConnect.SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer,
        Form parentForm)
    {
        if (!simConnect.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        var dm = simConnect.PMDGDataManager;

        var toggles = new List<ToggleButtonDef>
        {
            new("&Engage", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_annunVS_FPA") > 0 ? "Engaged" : "Off";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_VS_SWITCH")),
            new("&Mode", () =>
            {
                if (dm == null) return "?";
                return (int)dm.GetFieldValue("MCP_VSDial_Mode") == 1 ? "FPA" : "V/S";
            }, () => SendPMDGMomentary(simConnect, "EVT_MCP_VS_FPA_SWITCH")),
        };

        var dialog = new ValueInputForm(
            "MCP Vertical Speed", "V/S or FPA", "V/S: -8000 to 6000 fpm / FPA: -9.9 to 9.9", announcer,
            input =>
            {
                if (Utils.NumberParsing.TryParseTyped(input, out double val))
                {
                    if (dm != null && (int)dm.GetFieldValue("MCP_VSDial_Mode") == 1)
                    {
                        if (val >= -9.9 && val <= 9.9)
                            return (true, "");
                        return (false, "Enter FPA between -9.9 and 9.9 degrees");
                    }
                    else
                    {
                        // 0 levels off; anything nearer 0 than the 50 fpm dial step is an FPA
                        // typed in V/S mode ("-2,5"), which (int)val would send as -2 fpm.
                        if (val != 0 && Math.Abs(val) < 50)
                            return (false, "V/S must be 0 or at least 50 fpm; for an angle, switch the mode to FPA");
                        if (val >= -8000 && val <= 6000)
                            return (true, "");
                        return (false, "Enter V/S between -8000 and 6000 fpm");
                    }
                }
                return (false, "Enter a numeric value");
            },
            toggles,
            input =>
            {
                if (!Utils.NumberParsing.TryParseTyped(input, out double val))
                    return;

                bool isFPA = dm != null && (int)dm.GetFieldValue("MCP_VSDial_Mode") == 1;

                if (isFPA)
                {
                    int encoded = (int)Math.Round((val + 10) * 10);
                    if (EventIds.TryGetValue("EVT_MCP_FPA_SET", out int evId))
                        simConnect.SendPMDGEvent("EVT_MCP_FPA_SET", (uint)evId, encoded);
                }
                else
                {
                    int encoded = (int)val + 10000;
                    if (EventIds.TryGetValue("EVT_MCP_VS_SET", out int evId))
                        simConnect.SendPMDGEvent("EVT_MCP_VS_SET", (uint)evId, encoded);
                }
            },
            inputEnabledCheck: () => dm != null && (int)dm.GetFieldValue("MCP_annunVS_FPA") > 0);

        dialog.ShowCancelButton = false;
        dialog.Show(parentForm);
    }

    // =========================================================================
    // Static PMDG 777 Event ID Dictionary
    // Source: pmdg_777.json event catalog (event_base = 69632)
    // =========================================================================

    /// <summary>
    /// Maps PMDG 777 event names to their numeric event IDs.
    /// Used when sending events via the PMDG SDK control area.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> EventIds =
        new Dictionary<string, int>
        {
            // -----------------------------------------------------------------
            // OVERHEAD — Electrical
            // -----------------------------------------------------------------
            ["EVT_OH_ELEC_BATTERY_SWITCH"]        = 69633,
            ["EVT_OH_ELEC_APU_GEN_SWITCH"]        = 69634,
            ["EVT_OH_ELEC_APU_SEL_SWITCH"]        = 69635,
            ["EVT_OH_ELEC_BUS_TIE1_SWITCH"]       = 69637,
            ["EVT_OH_ELEC_BUS_TIE2_SWITCH"]       = 69638,
            ["EVT_OH_ELEC_GRD_PWR_PRIM_SWITCH"]   = 69640,
            ["EVT_OH_ELEC_GRD_PWR_SEC_SWITCH"]    = 69639,
            ["EVT_OH_ELEC_GEN1_SWITCH"]            = 69641,
            ["EVT_OH_ELEC_GEN2_SWITCH"]            = 69642,
            ["EVT_OH_ELEC_BACKUP_GEN1_SWITCH"]     = 69643,
            ["EVT_OH_ELEC_BACKUP_GEN2_SWITCH"]     = 69644,
            ["EVT_OH_ELEC_DISCONNECT1_SWITCH"]     = 69645,
            ["EVT_OH_ELEC_DISCONNECT1_GUARD"]      = 69646,
            ["EVT_OH_ELEC_DISCONNECT2_SWITCH"]     = 69647,
            ["EVT_OH_ELEC_DISCONNECT2_GUARD"]      = 69648,
            ["EVT_OH_ELEC_IFE"]                    = 69649,
            ["EVT_OH_ELEC_CAB_UTIL"]               = 69650,
            ["EVT_OH_ELEC_STBY_PWR_SWITCH"]        = 69713,
            ["EVT_OH_ELEC_STBY_PWR_GUARD"]         = 69714,
            ["EVT_OH_ELEC_GND_TEST_SWITCH"]        = 69784,
            ["EVT_OH_ELEC_GND_TEST_GUARD"]         = 69785,
            ["EVT_OH_ELEC_TOWING_PWR_SWITCH"]      = 69782,
            ["EVT_OH_ELEC_TOWING_PWR_GUARD"]       = 69783,

            // -----------------------------------------------------------------
            // OVERHEAD — Hydraulic
            // -----------------------------------------------------------------
            ["EVT_OH_HYD_DEMAND_ELEC1"]            = 69667,
            ["EVT_OH_HYD_AIR1"]                    = 69668,
            ["EVT_OH_HYD_AIR2"]                    = 69669,
            ["EVT_OH_HYD_DEMAND_ELEC2"]            = 69670,
            ["EVT_OH_HYD_ENG1"]                    = 69671,
            ["EVT_OH_HYD_ELEC1"]                   = 69672,
            ["EVT_OH_HYD_ELEC2"]                   = 69673,
            ["EVT_OH_HYD_ENG2"]                    = 69674,
            ["EVT_OH_HYD_RAM_AIR"]                 = 69675,
            ["EVT_OH_HYD_RAM_AIR_COVER"]           = 69676,
            ["EVT_OH_HYD_VLV_PWR_WING_L"]          = 69692,
            ["EVT_OH_HYD_VLV_PWR_WING_L_GUARD"]    = 69693,
            ["EVT_OH_HYD_VLV_PWR_WING_C"]          = 69695,
            ["EVT_OH_HYD_VLV_PWR_WING_C_GUARD"]    = 69696,
            ["EVT_OH_HYD_VLV_PWR_WING_R"]          = 69698,
            ["EVT_OH_HYD_VLV_PWR_WING_R_GUARD"]    = 69699,
            ["EVT_OH_HYD_VLV_PWR_TAIL_L"]          = 69701,
            ["EVT_OH_HYD_VLV_PWR_TAIL_L_GUARD"]    = 69702,
            ["EVT_OH_HYD_VLV_PWR_TAIL_C"]          = 69703,
            ["EVT_OH_HYD_VLV_PWR_TAIL_C_GUARD"]    = 69704,
            ["EVT_OH_HYD_VLV_PWR_TAIL_R"]          = 69706,
            ["EVT_OH_HYD_VLV_PWR_TAIL_R_GUARD"]    = 69707,

            // -----------------------------------------------------------------
            // OVERHEAD — Fuel
            // -----------------------------------------------------------------
            ["EVT_OH_FUEL_JETTISON_NOZZLE_L"]      = 69729,
            ["EVT_OH_FUEL_JETTISON_NOZZLE_L_GUARD"] = 69730,
            ["EVT_OH_FUEL_JETTISON_NOZZLE_R"]      = 69731,
            ["EVT_OH_FUEL_JETTISON_NOZZLE_R_GUARD"] = 69732,
            ["EVT_OH_FUEL_TO_REMAIN_ROTATE"]       = 69733,
            ["EVT_OH_FUEL_TO_REMAIN_PULL"]         = 70643,
            ["EVT_OH_FUEL_JETTISON_ARM"]           = 69734,
            ["EVT_OH_FUEL_PUMP_1_FORWARD"]         = 69735,
            ["EVT_OH_FUEL_PUMP_2_FORWARD"]         = 69736,
            ["EVT_OH_FUEL_PUMP_1_AFT"]             = 69737,
            ["EVT_OH_FUEL_PUMP_2_AFT"]             = 69738,
            ["EVT_OH_FUEL_CROSSFEED_FORWARD"]      = 69739,
            ["EVT_OH_FUEL_CROSSFEED_AFT"]          = 69740,
            ["EVT_OH_FUEL_PUMP_L_CENTER"]          = 69741,
            ["EVT_OH_FUEL_PUMP_R_CENTER"]          = 69742,
            ["EVT_OH_FUEL_PUMP_AUX"]               = 70669,

            // -----------------------------------------------------------------
            // OVERHEAD — Engines
            // -----------------------------------------------------------------
            ["EVT_OH_EEC_L_SWITCH"]                = 69722,
            ["EVT_OH_EEC_L_GUARD"]                 = 69723,
            ["EVT_OH_EEC_R_SWITCH"]                = 69724,
            ["EVT_OH_EEC_R_GUARD"]                 = 69725,
            ["EVT_OH_ENGINE_L_START"]              = 69726,
            ["EVT_OH_ENGINE_R_START"]              = 69727,
            ["EVT_OH_ENGINE_AUTOSTART"]            = 69728,
            ["EVT_OH_EEC_TEST_L_SWITCH"]           = 69793,
            ["EVT_OH_EEC_TEST_L_SWITCH_GUARD"]     = 69794,
            ["EVT_OH_EEC_TEST_R_SWITCH"]           = 69795,
            ["EVT_OH_EEC_TEST_R_SWITCH_GUARD"]     = 69796,

            // -----------------------------------------------------------------
            // OVERHEAD — Bleed Air
            // -----------------------------------------------------------------
            ["EVT_OH_BLEED_ENG_1_SWITCH"]          = 69761,
            ["EVT_OH_BLEED_ENG_2_SWITCH"]          = 69762,
            ["EVT_OH_BLEED_APU_SWITCH"]            = 69763,
            ["EVT_OH_BLEED_ISOLATION_VALVE_SWITCH_L"] = 69764,
            ["EVT_OH_BLEED_ISOLATION_VALVE_SWITCH_C"] = 69765,
            ["EVT_OH_BLEED_ISOLATION_VALVE_SWITCH_R"] = 69766,

            // -----------------------------------------------------------------
            // OVERHEAD — Air Conditioning
            // -----------------------------------------------------------------
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_FLT_DECK"]      = 69771,
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_CABIN"]         = 69772,
            ["EVT_OH_AIRCOND_RESET_SWITCH"]                = 69773,
            ["EVT_OH_AIRCOND_RECIRC_FAN_UPP_SWITCH"]       = 69774,
            ["EVT_OH_AIRCOND_RECIRC_FAN_LWR_SWITCH"]       = 69775,
            ["EVT_OH_AIRCOND_EQUIP_COOLING_SWITCH"]        = 69776,
            ["EVT_OH_AIRCOND_GASPER_SWITCH"]               = 69777,
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_CARGO_AFT"]     = 69780,
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_CARGO_BULK"]    = 69781,
            ["EVT_OH_AIRCOND_PACK_SWITCH_L"]               = 69767,
            ["EVT_OH_AIRCOND_PACK_SWITCH_R"]               = 69768,
            ["EVT_OH_AIRCOND_TRIM_AIR_SWITCH_L"]           = 69769,
            ["EVT_OH_AIRCOND_TRIM_AIR_SWITCH_R"]           = 69770,
            ["EVT_OH_AIRCOND_RECIRC_FANS_SWITCH"]          = 70684,
            ["EVT_OH_AIRCOND_MAIN_DECK_FLOW_SWITCH"]       = 70685,
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_LWR_CARGO_FWD"] = 70682,
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_LWR_CARGO_AFT"] = 70683,
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_MAIN_CARGO_FWD"] = 70686,
            ["EVT_OH_AIRCOND_TEMP_SELECTOR_MAIN_CARGO_AFT"] = 70687,
            ["EVT_OH_AIRCOND_ALT_VENT_SWITCH"]             = 70689,
            ["EVT_OH_AIRCOND_ALT_VENT_GUARD"]              = 70743,

            // -----------------------------------------------------------------
            // OVERHEAD — Pressurization
            // -----------------------------------------------------------------
            ["EVT_OH_PRESS_VALVE_SWITCH_MANUAL_1"] = 69756,
            ["EVT_OH_PRESS_VALVE_SWITCH_MANUAL_2"] = 69757,
            ["EVT_OH_PRESS_LAND_ALT_KNOB_ROTATE"]  = 69758,
            ["EVT_OH_PRESS_LAND_ALT_KNOB_PULL"]    = 70893,
            ["EVT_OH_PRESS_VALVE_SWITCH_1"]        = 69759,
            ["EVT_OH_PRESS_VALVE_SWITCH_2"]        = 69760,
            ["EVT_OH_PRESS_VALVE_SWITCHES_MANUAL"] = 70883,

            // -----------------------------------------------------------------
            // OVERHEAD — Anti-Ice
            // -----------------------------------------------------------------
            ["EVT_OH_ICE_WING_ANTIICE"]            = 69743,
            ["EVT_OH_ICE_ENGINE_ANTIICE_1"]        = 69744,
            ["EVT_OH_ICE_ENGINE_ANTIICE_2"]        = 69745,
            ["EVT_OH_ICE_WINDOW_HEAT_1"]           = 69677,
            ["EVT_OH_ICE_WINDOW_HEAT_2"]           = 69678,
            ["EVT_OH_ICE_WINDOW_HEAT_3"]           = 69679,
            ["EVT_OH_ICE_WINDOW_HEAT_4"]           = 69680,
            ["EVT_OH_ICE_BU_WINDOW_HEAT_L"]        = 69709,
            ["EVT_OH_ICE_BU_WINDOW_HEAT_L_GUARD"]  = 69710,
            ["EVT_OH_ICE_BU_WINDOW_HEAT_R"]        = 69711,
            ["EVT_OH_ICE_BU_WINDOW_HEAT_R_GUARD"]  = 69712,

            // -----------------------------------------------------------------
            // OVERHEAD — Fire
            // -----------------------------------------------------------------
            ["EVT_OH_FIRE_CARGO_ARM_FWD"]          = 69717,
            ["EVT_OH_FIRE_CARGO_ARM_AFT"]          = 69718,
            ["EVT_OH_FIRE_CARGO_ARM_MAIN_DECK"]    = 70706,
            ["EVT_OH_FIRE_CARGO_DISCH"]            = 69719,
            ["EVT_OH_FIRE_CARGO_DISCH_GUARD"]      = 69720,
            ["EVT_OH_FIRE_CARGO_DISCH_DEPR"]       = 70707,
            ["EVT_OH_FIRE_OVHT_TEST"]              = 69721,
            ["EVT_OH_FIRE_HANDLE_APU_TOP"]         = 69716,
            ["EVT_OH_FIRE_HANDLE_APU_BOTTOM"]      = 78033,
            ["EVT_OH_FIRE_UNLOCK_SWITCH_APU"]      = 78034,
            ["EVT_FIRE_HANDLE_ENGINE_1_TOP"]       = 70283,
            ["EVT_FIRE_HANDLE_ENGINE_1_BOTTOM"]    = 76143,
            ["EVT_FIRE_UNLOCK_SWITCH_ENGINE_1"]    = 76144,
            ["EVT_FIRE_HANDLE_ENGINE_2_TOP"]       = 70284,
            ["EVT_FIRE_HANDLE_ENGINE_2_BOTTOM"]    = 76153,
            ["EVT_FIRE_UNLOCK_SWITCH_ENGINE_2"]    = 76154,

            // -----------------------------------------------------------------
            // OVERHEAD — Lights
            // -----------------------------------------------------------------
            ["EVT_OH_LIGHTS_NAV"]                  = 69747,
            ["EVT_OH_LIGHTS_BEACON"]               = 69746,
            ["EVT_OH_LIGHTS_STROBE"]               = 69754,
            ["EVT_OH_LIGHTS_LOGO"]                 = 69748,
            ["EVT_OH_LIGHTS_WING"]                 = 69749,
            ["EVT_OH_LIGHTS_IND_LTS_SWITCH"]       = 69750,
            ["EVT_OH_LIGHTS_L_TURNOFF"]            = 69751,
            ["EVT_OH_LIGHTS_R_TURNOFF"]            = 69752,
            ["EVT_OH_LIGHTS_LR_TURNOFF"]           = 70833,
            ["EVT_OH_LIGHTS_TAXI"]                 = 69753,
            ["EVT_OH_LIGHTS_LANDING_L"]            = 69654,
            ["EVT_OH_LIGHTS_LANDING_R"]            = 69656,
            ["EVT_OH_LIGHTS_LANDING_NOSE"]         = 69655,
            ["EVT_OH_LIGHTS_LANDING_LNR"]          = 71973,
            ["EVT_OH_LIGHTS_STORM"]                = 69659,
            ["EVT_OH_CAMERA_LTS_SWITCH"]           = 69651,

            // -----------------------------------------------------------------
            // OVERHEAD — Signs
            // -----------------------------------------------------------------
            ["EVT_OH_FASTEN_BELTS_LIGHT_SWITCH"]   = 69662,
            ["EVT_OH_NO_SMOKING_LIGHT_SWITCH"]     = 69661,
            ["EVT_OH_EMER_EXIT_LIGHT_SWITCH"]      = 69681,
            ["EVT_OH_EMER_EXIT_LIGHT_GUARD"]       = 69682,

            // -----------------------------------------------------------------
            // OVERHEAD — Wipers
            // -----------------------------------------------------------------
            ["EVT_OH_WIPER_LEFT_SWITCH"]           = 69652,
            ["EVT_OH_WIPER_RIGHT_SWITCH"]          = 69755,

            // -----------------------------------------------------------------
            // OVERHEAD — Panel Lighting
            // -----------------------------------------------------------------
            ["EVT_OH_PANEL_LIGHT_CONTROL"]         = 69657,
            ["EVT_OH_DOME_SWITCH"]                 = 69658,
            ["EVT_OH_MASTER_BRIGHT_ROTATE"]        = 69660,
            ["EVT_OH_MASTER_BRIGHT_PUSH"]          = 72433,
            ["EVT_OH_GS_PANEL_LIGHT_CONTROL"]      = 69653,
            ["EVT_OH_GS_FLOOD_LIGHT_CONTROL"]      = 71733,
            ["EVT_OH_CB_LIGHT_CONTROL"]            = 72133,

            // -----------------------------------------------------------------
            // OVERHEAD — Miscellaneous (maintenance-area panels)
            // -----------------------------------------------------------------
            ["EVT_OH_ADIRU_SWITCH"]                = 69691,
            ["EVT_OH_THRUST_ASYM_COMP"]            = 69686,
            ["EVT_OH_PRIM_FLT_COMPUTERS"]          = 69687,
            ["EVT_OH_PRIM_FLT_COMPUTERS_GUARD"]    = 69688,
            ["EVT_OH_SERVICE_INTERPHONE_SWITCH"]   = 69683,
            ["EVT_OH_OXY_PASS_SWITCH"]             = 69684,
            ["EVT_OH_OXY_PASS_GUARD"]              = 69685,
            ["EVT_OH_OXY_SUPRNMRY_SWITCH"]         = 70708,
            ["EVT_OH_OXY_SUPRNMRY_GUARD"]          = 70709,
            ["EVT_OXY_TEST_RESET_SWITCH_L"]        = 70695,
            ["EVT_OXY_TEST_RESET_SWITCH_R"]        = 70698,
            ["EVT_OH_APU_TEST_SWITCH"]             = 69791,
            ["EVT_OH_APU_TEST_SWITCH_GUARD"]       = 69792,
            ["EVT_OH_CVR_TEST"]                    = 69788,
            ["EVT_OH_CVR_ERASE"]                   = 69789,

            // -----------------------------------------------------------------
            // GLARESHIELD — MCP (Mode Control Panel)
            // -----------------------------------------------------------------
            ["EVT_MCP_FD_SWITCH_L"]                = 69834,
            ["EVT_MCP_FD_SWITCH_R"]                = 69862,
            ["EVT_MCP_AT_ARM_SWITCH_L"]            = 69836,
            ["EVT_MCP_AT_ARM_SWITCH_R"]            = 69837,
            ["EVT_MCP_AT_SWITCH"]                  = 69839,
            ["EVT_MCP_CLB_CON_SWITCH"]             = 69838,
            ["EVT_MCP_LNAV_SWITCH"]                = 69843,
            ["EVT_MCP_VNAV_SWITCH"]                = 69844,
            ["EVT_MCP_LVL_CHG_SWITCH"]             = 69845,
            ["EVT_MCP_HDG_HOLD_SWITCH"]            = 69851,
            ["EVT_MCP_VS_FPA_SWITCH"]              = 69852,
            ["EVT_MCP_ALT_HOLD_SWITCH"]            = 69858,
            ["EVT_MCP_LOC_SWITCH"]                 = 69859,
            ["EVT_MCP_APP_SWITCH"]                 = 69860,
            ["EVT_MCP_AP_L_SWITCH"]                = 69835,
            ["EVT_MCP_AP_R_SWITCH"]                = 69861,
            ["EVT_MCP_IAS_SET"]                    = 84134,
            ["EVT_MCP_MACH_SET"]                   = 84135,
            ["EVT_MCP_HDGTRK_SET"]                 = 84136,
            ["EVT_MCP_ALT_SET"]                    = 84137,
            ["EVT_MCP_VS_SET"]                     = 84138,
            ["EVT_MCP_FPA_SET"]                    = 84139,
            ["EVT_MCP_SPEED_PUSH_SWITCH"]          = 71732,
            ["EVT_MCP_HEADING_PUSH_SWITCH"]        = 69850,
            ["EVT_MCP_ALTITUDE_PUSH_SWITCH"]       = 71883,
            ["EVT_MCP_CRS_L_PUSH"]                 = 69853,
            ["EVT_MCP_CRS_R_PUSH"]                 = 69856,
            ["EVT_MCP_VS_SWITCH"]                  = 69855,
            ["EVT_MCP_IAS_MACH_SWITCH"]            = 69840,
            ["EVT_MCP_HDG_TRK_SWITCH"]             = 69848,
            ["EVT_MCP_BANK_ANGLE_SELECTOR"]        = 71813,
            ["EVT_MCP_ALT_INCR_SELECTOR"]          = 69857,
            ["EVT_MCP_DISENGAGE_BAR"]              = 69846,
            ["EVT_MCP_SPEED_SELECTOR"]             = 69842,
            ["EVT_MCP_HEADING_SELECTOR"]           = 71812,
            ["EVT_MCP_ALTITUDE_SELECTOR"]          = 71882,
            ["EVT_MCP_VS_SELECTOR"]                = 69854,
            ["EVT_MCP_TOGA_SCREW_L"]               = 74633,
            ["EVT_MCP_TOGA_SCREW_R"]               = 74634,

            // -----------------------------------------------------------------
            // GLARESHIELD — EFIS Captain
            // -----------------------------------------------------------------
            ["EVT_EFIS_CPT_MINIMUMS_RADIO_BARO"]   = 69813,
            ["EVT_EFIS_CPT_MINIMUMS"]              = 69814,
            ["EVT_EFIS_CPT_MINIMUMS_RST"]          = 69815,
            ["EVT_EFIS_CPT_VOR_ADF_SELECTOR_L"]    = 69816,
            ["EVT_EFIS_CPT_MODE"]                  = 69817,
            ["EVT_EFIS_CPT_MODE_CTR"]              = 69818,
            ["EVT_EFIS_CPT_RANGE"]                 = 69819,
            ["EVT_EFIS_CPT_RANGE_TFC"]             = 69820,
            ["EVT_EFIS_CPT_VOR_ADF_SELECTOR_R"]    = 69821,
            ["EVT_EFIS_CPT_BARO_IN_HPA"]           = 69822,
            ["EVT_EFIS_CPT_BARO"]                  = 69823,
            ["EVT_EFIS_CPT_BARO_STD"]              = 69824,
            ["EVT_EFIS_CPT_FPV"]                   = 69825,
            ["EVT_EFIS_CPT_MTRS"]                  = 69826,
            ["EVT_EFIS_CPT_WXR"]                   = 69827,
            ["EVT_EFIS_CPT_STA"]                   = 69828,
            ["EVT_EFIS_CPT_WPT"]                   = 69829,
            ["EVT_EFIS_CPT_ARPT"]                  = 69830,
            ["EVT_EFIS_CPT_DATA"]                  = 69831,
            ["EVT_EFIS_CPT_POS"]                   = 69832,
            ["EVT_EFIS_CPT_TERR"]                  = 69833,

            // -----------------------------------------------------------------
            // GLARESHIELD — EFIS First Officer
            // -----------------------------------------------------------------
            ["EVT_EFIS_FO_MINIMUMS_RADIO_BARO"]    = 69880,
            ["EVT_EFIS_FO_MINIMUMS"]               = 69881,
            ["EVT_EFIS_FO_MINIMUMS_RST"]           = 69882,
            ["EVT_EFIS_FO_VOR_ADF_SELECTOR_L"]     = 69883,
            ["EVT_EFIS_FO_MODE"]                   = 69884,
            ["EVT_EFIS_FO_MODE_CTR"]               = 69885,
            ["EVT_EFIS_FO_RANGE"]                  = 69886,
            ["EVT_EFIS_FO_RANGE_TFC"]              = 69887,
            ["EVT_EFIS_FO_VOR_ADF_SELECTOR_R"]     = 69888,
            ["EVT_EFIS_FO_BARO_IN_HPA"]            = 69889,
            ["EVT_EFIS_FO_BARO"]                   = 69890,
            ["EVT_EFIS_FO_BARO_STD"]               = 69891,
            ["EVT_EFIS_FO_FPV"]                    = 69892,
            ["EVT_EFIS_FO_MTRS"]                   = 69893,
            ["EVT_EFIS_FO_WXR"]                    = 69894,
            ["EVT_EFIS_FO_STA"]                    = 69895,
            ["EVT_EFIS_FO_WPT"]                    = 69896,
            ["EVT_EFIS_FO_ARPT"]                   = 69897,
            ["EVT_EFIS_FO_POS"]                    = 69899,
            ["EVT_EFIS_FO_TERR"]                   = 69900,
            ["EVT_EFIS_FO_DATA"]                   = 72293,
            ["EVT_EFIS_HDG_REF_SWITCH"]            = 69945,
            ["EVT_EFIS_HDG_REF_GUARD"]             = 69946,

            // -----------------------------------------------------------------
            // GLARESHIELD — Display Select Panel (DSP)
            // -----------------------------------------------------------------
            ["EVT_DSP_L_INBD_SWITCH"]              = 69863,
            ["EVT_DSP_R_INBD_SWITCH"]              = 69864,
            ["EVT_DSP_LWR_CTR_SWITCH"]             = 69865,
            ["EVT_DSP_ENG_SWITCH"]                 = 69866,
            ["EVT_DSP_STAT_SWITCH"]                = 69867,
            ["EVT_DSP_ELEC_SWITCH"]                = 69868,
            ["EVT_DSP_HYD_SWITCH"]                 = 69869,
            ["EVT_DSP_FUEL_SWITCH"]                = 69870,
            ["EVT_DSP_AIR_SWITCH"]                 = 69871,
            ["EVT_DSP_DOOR_SWITCH"]                = 69872,
            ["EVT_DSP_GEAR_SWITCH"]                = 69873,
            ["EVT_DSP_FCTL_SWITCH"]                = 69874,
            ["EVT_DSP_CAM_SWITCH"]                 = 69875,
            ["EVT_DSP_CHKL_SWITCH"]                = 69876,
            ["EVT_DSP_COMM_SWITCH"]                = 69877,
            ["EVT_DSP_NAV_SWITCH"]                 = 69878,
            ["EVT_DSP_CANC_RCL_SWITCH"]            = 69879,
            ["EVT_DSP_INDB_DSPL_L"]                = 69947,
            ["EVT_DSP_INDB_DSPL_R"]                = 69922,

            // -----------------------------------------------------------------
            // GLARESHIELD — Master Warning Reset
            // -----------------------------------------------------------------
            ["EVT_MASTER_WARNING_RESET_LEFT"]       = 69809,
            ["EVT_MASTER_WARNING_RESET_RIGHT"]      = 69904,

            // -----------------------------------------------------------------
            // FORWARD PANEL — Landing Gear
            // -----------------------------------------------------------------
            ["EVT_GEAR_LEVER"]                     = 69927,
            ["EVT_GEAR_LEVER_UNLOCK"]              = 69928,
            ["EVT_GEAR_ALTN_GEAR_DOWN"]            = 69925,
            ["EVT_GEAR_ALTN_GEAR_DOWN_GUARD"]      = 69926,

            // -----------------------------------------------------------------
            // FORWARD PANEL — Brakes / Autobrake
            // -----------------------------------------------------------------
            ["EVT_ABS_AUTOBRAKE_SELECTOR"]         = 69924,

            // -----------------------------------------------------------------
            // FORWARD PANEL — GPWS
            // -----------------------------------------------------------------
            ["EVT_GPWS_TERR_OVRD_SWITCH"]          = 69929,
            ["EVT_GPWS_TERR_OVRD_GUARD"]           = 69930,
            ["EVT_GPWS_GEAR_OVRD_SWITCH"]          = 69931,
            ["EVT_GPWS_GEAR_OVRD_GUARD"]           = 69932,
            ["EVT_GPWS_FLAP_OVRD_SWITCH"]          = 69933,
            ["EVT_GPWS_FLAP_OVRD_GUARD"]           = 69934,
            ["EVT_GPWS_GS_INHIBIT_SWITCH"]         = 69935,
            ["EVT_GPWS_RWY_OVRD_SWITCH"]           = 70741,
            ["EVT_GPWS_RWY_OVRD_GUARD"]            = 70742,

            // -----------------------------------------------------------------
            // FORWARD PANEL — Instruments (ISFD)
            // -----------------------------------------------------------------
            ["EVT_ISFD_APP"]                       = 70442,
            ["EVT_ISFD_HP_IN"]                     = 70443,
            ["EVT_ISFD_PLUS"]                      = 70444,
            ["EVT_ISFD_MINUS"]                     = 70445,
            ["EVT_ISFD_ATT_RST"]                   = 70446,
            ["EVT_ISFD_BARO"]                      = 70447,
            ["EVT_ISFD_BARO_PUSH"]                 = 70448,

            // -----------------------------------------------------------------
            // PEDESTAL — Control Stand
            // -----------------------------------------------------------------
            ["EVT_CONTROL_STAND_SPEED_BRAKE_LEVER"]        = 70130,
            ["EVT_CONTROL_STAND_SPEED_BRAKE_LEVER_DOWN"]   = 74613,
            ["EVT_CONTROL_STAND_SPEED_BRAKE_LEVER_ARM"]    = 74614,
            ["EVT_CONTROL_STAND_SPEED_BRAKE_LEVER_UP"]     = 74615,
            ["EVT_CONTROL_STAND_SPEED_BRAKE_LEVER_50"]     = 74616,
            ["EVT_CONTROL_STAND_REV_THRUST1_LEVER"]        = 70131,
            ["EVT_CONTROL_STAND_TOGA1_SWITCH"]             = 70132,
            ["EVT_CONTROL_STAND_FWD_THRUST1_LEVER"]        = 70133,
            ["EVT_CONTROL_STAND_AT1_DISENGAGE_SWITCH"]     = 70134,
            ["EVT_CONTROL_STAND_REV_THRUST2_LEVER"]        = 70135,
            ["EVT_CONTROL_STAND_TOGA2_SWITCH"]             = 70136,
            ["EVT_CONTROL_STAND_FWD_THRUST2_LEVER"]        = 70137,
            ["EVT_CONTROL_STAND_AT2_DISENGAGE_SWITCH"]     = 70138,
            ["EVT_CONTROL_STAND_FLAPS_LEVER"]              = 70139,
            ["EVT_CONTROL_STAND_FLAPS_LEVER_0"]            = 74703,
            ["EVT_CONTROL_STAND_FLAPS_LEVER_1"]            = 74704,
            ["EVT_CONTROL_STAND_FLAPS_LEVER_5"]            = 74705,
            ["EVT_CONTROL_STAND_FLAPS_LEVER_15"]           = 74706,
            ["EVT_CONTROL_STAND_FLAPS_LEVER_20"]           = 74707,
            ["EVT_CONTROL_STAND_FLAPS_LEVER_25"]           = 74708,
            ["EVT_CONTROL_STAND_FLAPS_LEVER_30"]           = 74709,
            ["EVT_CONTROL_STAND_ALT_PITCH_TRIM_LEVER"]     = 70128,
            ["EVT_CONTROL_STAND_PARK_BRAKE_LEVER"]         = 70147,
            ["EVT_CONTROL_STAND_STABCUTOUT_SWITCH_C"]      = 70149,
            ["EVT_CONTROL_STAND_STABCUTOUT_SWITCH_C_GUARD"] = 70148,
            ["EVT_CONTROL_STAND_STABCUTOUT_SWITCH_R"]      = 70151,
            ["EVT_CONTROL_STAND_STABCUTOUT_SWITCH_R_GUARD"] = 70150,
            ["EVT_CONTROL_STAND_ENG1_START_LEVER"]         = 70152,
            ["EVT_CONTROL_STAND_ENG2_START_LEVER"]         = 70153,

            // -----------------------------------------------------------------
            // PEDESTAL — Trim
            // -----------------------------------------------------------------
            ["EVT_FCTL_AILERON_TRIM"]             = 70359,
            ["EVT_FCTL_RUDDER_TRIM"]              = 70360,
            ["EVT_FCTL_RUDDER_TRIM_CANCEL"]       = 70361,

            // -----------------------------------------------------------------
            // PEDESTAL — Alternate Flaps
            // -----------------------------------------------------------------
            ["EVT_ALTN_FLAPS_ARM"]                 = 70142,
            ["EVT_ALTN_FLAPS_ARM_GUARD"]           = 70143,
            ["EVT_ALTN_FLAPS_POS"]                 = 70144,

            // -----------------------------------------------------------------
            // PEDESTAL — CDU Left
            // -----------------------------------------------------------------
            ["EVT_CDU_L_L1"]                       = 69960,
            ["EVT_CDU_L_L2"]                       = 69961,
            ["EVT_CDU_L_L3"]                       = 69962,
            ["EVT_CDU_L_L4"]                       = 69963,
            ["EVT_CDU_L_L5"]                       = 69964,
            ["EVT_CDU_L_L6"]                       = 69965,
            ["EVT_CDU_L_R1"]                       = 69966,
            ["EVT_CDU_L_R2"]                       = 69967,
            ["EVT_CDU_L_R3"]                       = 69968,
            ["EVT_CDU_L_R4"]                       = 69969,
            ["EVT_CDU_L_R5"]                       = 69970,
            ["EVT_CDU_L_R6"]                       = 69971,
            ["EVT_CDU_L_INIT_REF"]                 = 69972,
            ["EVT_CDU_L_RTE"]                      = 69973,
            ["EVT_CDU_L_DEP_ARR"]                  = 69974,
            ["EVT_CDU_L_ALTN"]                     = 69975,
            ["EVT_CDU_L_VNAV"]                     = 69976,
            ["EVT_CDU_L_FIX"]                      = 69977,
            ["EVT_CDU_L_LEGS"]                     = 69978,
            ["EVT_CDU_L_HOLD"]                     = 69979,
            ["EVT_CDU_L_PROG"]                     = 69980,
            ["EVT_CDU_L_EXEC"]                     = 69981,
            ["EVT_CDU_L_MENU"]                     = 69982,
            ["EVT_CDU_L_NAV_RAD"]                  = 69983,
            ["EVT_CDU_L_PREV_PAGE"]                = 69984,
            ["EVT_CDU_L_NEXT_PAGE"]                = 69985,
            ["EVT_CDU_L_1"]                        = 69986,
            ["EVT_CDU_L_2"]                        = 69987,
            ["EVT_CDU_L_3"]                        = 69988,
            ["EVT_CDU_L_4"]                        = 69989,
            ["EVT_CDU_L_5"]                        = 69990,
            ["EVT_CDU_L_6"]                        = 69991,
            ["EVT_CDU_L_7"]                        = 69992,
            ["EVT_CDU_L_8"]                        = 69993,
            ["EVT_CDU_L_9"]                        = 69994,
            ["EVT_CDU_L_DOT"]                      = 69995,
            ["EVT_CDU_L_0"]                        = 69996,
            ["EVT_CDU_L_PLUS_MINUS"]               = 69997,
            ["EVT_CDU_L_A"]                        = 69998,
            ["EVT_CDU_L_B"]                        = 69999,
            ["EVT_CDU_L_C"]                        = 70000,
            ["EVT_CDU_L_D"]                        = 70001,
            ["EVT_CDU_L_E"]                        = 70002,
            ["EVT_CDU_L_F"]                        = 70003,
            ["EVT_CDU_L_G"]                        = 70004,
            ["EVT_CDU_L_H"]                        = 70005,
            ["EVT_CDU_L_I"]                        = 70006,
            ["EVT_CDU_L_J"]                        = 70007,
            ["EVT_CDU_L_K"]                        = 70008,
            ["EVT_CDU_L_L"]                        = 70009,
            ["EVT_CDU_L_M"]                        = 70010,
            ["EVT_CDU_L_N"]                        = 70011,
            ["EVT_CDU_L_O"]                        = 70012,
            ["EVT_CDU_L_P"]                        = 70013,
            ["EVT_CDU_L_Q"]                        = 70014,
            ["EVT_CDU_L_R"]                        = 70015,
            ["EVT_CDU_L_S"]                        = 70016,
            ["EVT_CDU_L_T"]                        = 70017,
            ["EVT_CDU_L_U"]                        = 70018,
            ["EVT_CDU_L_V"]                        = 70019,
            ["EVT_CDU_L_W"]                        = 70020,
            ["EVT_CDU_L_X"]                        = 70021,
            ["EVT_CDU_L_Y"]                        = 70022,
            ["EVT_CDU_L_Z"]                        = 70023,
            ["EVT_CDU_L_SPACE"]                    = 70024,
            ["EVT_CDU_L_DEL"]                      = 70025,
            ["EVT_CDU_L_SLASH"]                    = 70026,
            ["EVT_CDU_L_CLR"]                      = 70027,
            ["EVT_CDU_L_BRITENESS"]                = 70032,
            ["EVT_CDU_L_FMCCOMM"]                  = 73103,

            // -----------------------------------------------------------------
            // PEDESTAL — CDU Right
            // -----------------------------------------------------------------
            ["EVT_CDU_R_L1"]                       = 70033,
            ["EVT_CDU_R_L2"]                       = 70034,
            ["EVT_CDU_R_L3"]                       = 70035,
            ["EVT_CDU_R_L4"]                       = 70036,
            ["EVT_CDU_R_L5"]                       = 70037,
            ["EVT_CDU_R_L6"]                       = 70038,
            ["EVT_CDU_R_R1"]                       = 70039,
            ["EVT_CDU_R_R2"]                       = 70040,
            ["EVT_CDU_R_R3"]                       = 70041,
            ["EVT_CDU_R_R4"]                       = 70042,
            ["EVT_CDU_R_R5"]                       = 70043,
            ["EVT_CDU_R_R6"]                       = 70044,
            ["EVT_CDU_R_INIT_REF"]                 = 70045,
            ["EVT_CDU_R_RTE"]                      = 70046,
            ["EVT_CDU_R_DEP_ARR"]                  = 70047,
            ["EVT_CDU_R_ALTN"]                     = 70048,
            ["EVT_CDU_R_VNAV"]                     = 70049,
            ["EVT_CDU_R_FIX"]                      = 70050,
            ["EVT_CDU_R_LEGS"]                     = 70051,
            ["EVT_CDU_R_HOLD"]                     = 70052,
            ["EVT_CDU_R_PROG"]                     = 70053,
            ["EVT_CDU_R_EXEC"]                     = 70054,
            ["EVT_CDU_R_MENU"]                     = 70055,
            ["EVT_CDU_R_NAV_RAD"]                  = 70056,
            ["EVT_CDU_R_PREV_PAGE"]                = 70057,
            ["EVT_CDU_R_NEXT_PAGE"]                = 70058,
            ["EVT_CDU_R_1"]                        = 70059,
            ["EVT_CDU_R_2"]                        = 70060,
            ["EVT_CDU_R_3"]                        = 70061,
            ["EVT_CDU_R_4"]                        = 70062,
            ["EVT_CDU_R_5"]                        = 70063,
            ["EVT_CDU_R_6"]                        = 70064,
            ["EVT_CDU_R_7"]                        = 70065,
            ["EVT_CDU_R_8"]                        = 70066,
            ["EVT_CDU_R_9"]                        = 70067,
            ["EVT_CDU_R_DOT"]                      = 70068,
            ["EVT_CDU_R_0"]                        = 70069,
            ["EVT_CDU_R_PLUS_MINUS"]               = 70070,
            ["EVT_CDU_R_A"]                        = 70071,
            ["EVT_CDU_R_B"]                        = 70072,
            ["EVT_CDU_R_C"]                        = 70073,
            ["EVT_CDU_R_D"]                        = 70074,
            ["EVT_CDU_R_E"]                        = 70075,
            ["EVT_CDU_R_F"]                        = 70076,
            ["EVT_CDU_R_G"]                        = 70077,
            ["EVT_CDU_R_H"]                        = 70078,
            ["EVT_CDU_R_I"]                        = 70079,
            ["EVT_CDU_R_J"]                        = 70080,
            ["EVT_CDU_R_K"]                        = 70081,
            ["EVT_CDU_R_L"]                        = 70082,
            ["EVT_CDU_R_M"]                        = 70083,
            ["EVT_CDU_R_N"]                        = 70084,
            ["EVT_CDU_R_O"]                        = 70085,
            ["EVT_CDU_R_P"]                        = 70086,
            ["EVT_CDU_R_Q"]                        = 70087,
            ["EVT_CDU_R_R"]                        = 70088,
            ["EVT_CDU_R_S"]                        = 70089,
            ["EVT_CDU_R_T"]                        = 70090,
            ["EVT_CDU_R_U"]                        = 70091,
            ["EVT_CDU_R_V"]                        = 70092,
            ["EVT_CDU_R_W"]                        = 70093,
            ["EVT_CDU_R_X"]                        = 70094,
            ["EVT_CDU_R_Y"]                        = 70095,
            ["EVT_CDU_R_Z"]                        = 70096,
            ["EVT_CDU_R_SPACE"]                    = 70097,
            ["EVT_CDU_R_DEL"]                      = 70098,
            ["EVT_CDU_R_SLASH"]                    = 70099,
            ["EVT_CDU_R_CLR"]                      = 70100,
            ["EVT_CDU_R_FMCCOMM"]                  = 73833,

            // -----------------------------------------------------------------
            // PEDESTAL — CDU Center
            // -----------------------------------------------------------------
            ["EVT_CDU_C_L1"]                       = 70285,
            ["EVT_CDU_C_L2"]                       = 70286,
            ["EVT_CDU_C_L3"]                       = 70287,
            ["EVT_CDU_C_L4"]                       = 70288,
            ["EVT_CDU_C_L5"]                       = 70289,
            ["EVT_CDU_C_L6"]                       = 70290,
            ["EVT_CDU_C_R1"]                       = 70291,
            ["EVT_CDU_C_R2"]                       = 70292,
            ["EVT_CDU_C_R3"]                       = 70293,
            ["EVT_CDU_C_R4"]                       = 70294,
            ["EVT_CDU_C_R5"]                       = 70295,
            ["EVT_CDU_C_R6"]                       = 70296,
            ["EVT_CDU_C_INIT_REF"]                 = 70297,
            ["EVT_CDU_C_RTE"]                      = 70298,
            ["EVT_CDU_C_DEP_ARR"]                  = 70299,
            ["EVT_CDU_C_ALTN"]                     = 70300,
            ["EVT_CDU_C_VNAV"]                     = 70301,
            ["EVT_CDU_C_FIX"]                      = 70302,
            ["EVT_CDU_C_LEGS"]                     = 70303,
            ["EVT_CDU_C_HOLD"]                     = 70304,
            ["EVT_CDU_C_PROG"]                     = 70305,
            ["EVT_CDU_C_EXEC"]                     = 70306,
            ["EVT_CDU_C_MENU"]                     = 70307,
            ["EVT_CDU_C_NAV_RAD"]                  = 70308,
            ["EVT_CDU_C_PREV_PAGE"]                = 70309,
            ["EVT_CDU_C_NEXT_PAGE"]                = 70310,
            ["EVT_CDU_C_1"]                        = 70311,
            ["EVT_CDU_C_2"]                        = 70312,
            ["EVT_CDU_C_3"]                        = 70313,
            ["EVT_CDU_C_4"]                        = 70314,
            ["EVT_CDU_C_5"]                        = 70315,
            ["EVT_CDU_C_6"]                        = 70316,
            ["EVT_CDU_C_7"]                        = 70317,
            ["EVT_CDU_C_8"]                        = 70318,
            ["EVT_CDU_C_9"]                        = 70319,
            ["EVT_CDU_C_DOT"]                      = 70320,
            ["EVT_CDU_C_0"]                        = 70321,
            ["EVT_CDU_C_PLUS_MINUS"]               = 70322,
            ["EVT_CDU_C_A"]                        = 70323,
            ["EVT_CDU_C_B"]                        = 70324,
            ["EVT_CDU_C_C"]                        = 70325,
            ["EVT_CDU_C_D"]                        = 70326,
            ["EVT_CDU_C_E"]                        = 70327,
            ["EVT_CDU_C_F"]                        = 70328,
            ["EVT_CDU_C_G"]                        = 70329,
            ["EVT_CDU_C_H"]                        = 70330,
            ["EVT_CDU_C_I"]                        = 70331,
            ["EVT_CDU_C_J"]                        = 70332,
            ["EVT_CDU_C_K"]                        = 70333,
            ["EVT_CDU_C_L"]                        = 70334,
            ["EVT_CDU_C_M"]                        = 70335,
            ["EVT_CDU_C_N"]                        = 70336,
            ["EVT_CDU_C_O"]                        = 70337,
            ["EVT_CDU_C_P"]                        = 70338,
            ["EVT_CDU_C_Q"]                        = 70339,
            ["EVT_CDU_C_R"]                        = 70340,
            ["EVT_CDU_C_S"]                        = 70341,
            ["EVT_CDU_C_T"]                        = 70342,
            ["EVT_CDU_C_U"]                        = 70343,
            ["EVT_CDU_C_V"]                        = 70344,
            ["EVT_CDU_C_W"]                        = 70345,
            ["EVT_CDU_C_X"]                        = 70346,
            ["EVT_CDU_C_Y"]                        = 70347,
            ["EVT_CDU_C_Z"]                        = 70348,
            ["EVT_CDU_C_SPACE"]                    = 70349,
            ["EVT_CDU_C_DEL"]                      = 70350,
            ["EVT_CDU_C_SLASH"]                    = 70351,
            ["EVT_CDU_C_CLR"]                      = 70352,
            ["EVT_CDU_C_FMCCOMM"]                  = 76353,

            // -----------------------------------------------------------------
            // PEDESTAL — Misc
            // -----------------------------------------------------------------
            ["EVT_PED_DSPL_CTRL_SOURCE_C"]         = 70110,
            ["EVT_PED_EICAS_EVENT_RCD"]            = 70111,
            ["EVT_PED_UPPER_BRIGHT_CONTROL"]       = 70112,
            ["EVT_PED_LOWER_BRIGHT_CONTROL"]       = 70113,
            ["EVT_PED_LOWER_TERR_BRIGHT_CONTROL"]  = 74443,
            ["EVT_PED_L_CCD_SIDE"]                 = 70114,
            ["EVT_PED_L_CCD_INBD"]                 = 70115,
            ["EVT_PED_L_CCD_LWR"]                  = 70116,
            ["EVT_PED_R_CCD_SIDE"]                 = 70123,
            ["EVT_PED_R_CCD_INBD"]                 = 70122,
            ["EVT_PED_R_CCD_LWR"]                  = 70121,
            ["EVT_PED_OBS_AUDIO_SELECTOR"]         = 70280,
            ["EVT_PED_FLOOR_LIGHTS"]               = 70367,
            ["EVT_PED_PANEL_LIGHT_CONTROL"]        = 70368,
            ["EVT_PED_FLOOD_LIGHT_CONTROL"]        = 70369,
            ["EVT_PED_EVAC_SWITCH"]                = 70371,
            ["EVT_PED_EVAC_SWITCH_GUARD"]          = 70372,
            ["EVT_PED_EVAC_HORN_SHUTOFF"]          = 70373,
            ["EVT_PED_EVAC_TEST_SWITCH"]           = 70374,
            ["EVT_PED_CALL_GND"]                   = 70710,
            ["EVT_PED_CALL_CREW_REST"]             = 70711,
            ["EVT_PED_CALL_SUPRNMRY"]              = 70712,
            ["EVT_PED_CALL_CARGO"]                 = 70713,
            ["EVT_PED_CALL_CARGO_AUDIO"]           = 70714,
            ["EVT_PED_CALL_MAIN_DK_ALERT"]         = 70715,

            // -----------------------------------------------------------------
            // FORWARD PANEL — FMC Selector
            // -----------------------------------------------------------------
            ["EVT_FWD_FMC_SELECTOR"]               = 69923,

            // -----------------------------------------------------------------
            // FORWARD PANEL — Source Selectors
            // -----------------------------------------------------------------
            ["EVT_FWD_NAV_SOURCE_L"]              = 69800,
            ["EVT_FWD_NAV_SOURCE_R"]              = 69908,
            ["EVT_FWD_DSPL_CTRL_SOURCE_L"]        = 69801,
            ["EVT_FWD_DSPL_CTRL_SOURCE_R"]        = 69909,
            ["EVT_FWD_AIR_DATA_ATT_SOURCE_L"]     = 69802,
            ["EVT_FWD_AIR_DATA_ATT_SOURCE_R"]     = 69910,

            // -----------------------------------------------------------------
            // FORWARD PANEL — Chronometers
            // -----------------------------------------------------------------
            ["EVT_CHRONO_L_CHR"]                   = 69803,
            ["EVT_CHRONO_L_TIME_DATE_SELECT"]      = 69804,
            ["EVT_CHRONO_L_TIME_DATE_PUSH"]        = 71353,
            ["EVT_CHRONO_L_ET"]                    = 69805,
            ["EVT_CHRONO_L_SET"]                   = 69806,
            ["EVT_CHRONO_R_CHR"]                   = 69911,
            ["EVT_CHRONO_R_TIME_DATE_SELECT"]      = 69912,
            ["EVT_CHRONO_R_TIME_DATE_PUSH"]        = 72434,
            ["EVT_CHRONO_R_ET"]                    = 69913,
            ["EVT_CHRONO_R_SET"]                   = 69914,

            // -----------------------------------------------------------------
            // FORWARD PANEL — Standby Instruments
            // -----------------------------------------------------------------
            ["EVT_STANDBY_ASI_KNOB"]              = 69940,
            ["EVT_STANDBY_ASI_KNOB_PUSH"]         = 72712,
            ["EVT_STANDBY_ALTIMETER_KNOB"]        = 69943,
            ["EVT_STANDBY_ALTIMETER_KNOB_PUSH"]   = 72742,

            // -----------------------------------------------------------------
            // FORWARD PANEL — Yoke
            // -----------------------------------------------------------------
            ["EVT_YOKE_AP_DISC_SWITCH"]           = 70716,

            // -----------------------------------------------------------------
            // PEDESTAL — TCAS
            // -----------------------------------------------------------------
            ["EVT_TCAS_XPNDR"]                    = 70383,
            ["EVT_TCAS_ALTSOURCE"]                 = 70375,
            ["EVT_TCAS_MODE"]                      = 70381,
            ["EVT_TCAS_IDENT"]                     = 70378,
            ["EVT_TCAS_TEST"]                      = 77123,
            ["EVT_WXR_TEST"]                       = 70217,   // base + 585 (WXR panel TEST mode)
            ["EVT_WXR_L_WX"]                       = 70209,   // base + 577 (WX mode — exits TEST)

            // CDU Right and Center brightness (missing from initial registration)
            ["EVT_CDU_R_BRITENESS"]                = 70105,
            ["EVT_CDU_C_BRITENESS"]                = 70357,

            // Cockpit furniture (THIRD_PARTY_EVENT_ID_MIN 69632 + SDK offset)
            ["EVT_CA_ARMREST_LEFT_SWITCH"]         = 70638,
            ["EVT_CA_ARMREST_RIGHT_SWITCH"]        = 70639,
            ["EVT_FO_ARMREST_LEFT_SWITCH"]         = 70640,
            ["EVT_FO_ARMREST_RIGHT_SWITCH"]        = 70641,
            ["EVT_FWD_LEFT_FOOT_HEATER"]           = 69951,
            ["EVT_FWD_RIGHT_FOOT_HEATER"]          = 69920,
        };
}
