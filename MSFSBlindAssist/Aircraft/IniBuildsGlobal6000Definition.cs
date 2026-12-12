using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// iniBuilds Global 6000 (MSFS 2024, package <c>fs24-inibuilds-aircraft-glex</c>, sim title
/// "iniBuilds Global Jet"). Every cockpit switch is an L:var listed in iniBuilds' own
/// "Interior Mappable LVars" sheet (v1.0); the sheet says to set the L:var AND fire the H: event
/// of the same name, so the switch animation and the system both follow. Measured 2026-12-07
/// on the beacon: the L:var write alone already drives the system, and the H: event does NOT
/// toggle (writing 2 then firing it left the switch at 2), so every write is the pair, unique per
/// call (<see cref="SwitchRpn"/>). The behaviour XML is encrypted, so the sheet is the source of
/// truth for names and values. The autopilot is the stock/WT one: the selected heading, speed and
/// V/S take their stock set events; the stock altitude set event moves the preselector by one
/// step instead, so the altitude writes the stock simvar directly (measured cold and dark).
/// </summary>
public class IniBuildsGlobal6000Definition : BaseAircraftDefinition
{
    public const string Code = "INI_GLOBAL6000";

    public override string AircraftName => "iniBuilds Global 6000";
    public override string AircraftCode => Code;

    /// <summary>How long a momentary push-button is held before its release write.</summary>
    internal const int PressHoldMs = 250;

    /// <summary>How long a "Held" test button (CVR, oxygen) is held before its release write.</summary>
    internal const int TestHoldMs = 2000;

    /// <summary>How long a spring-loaded selector position (APU START, the manual pressurisation
    /// and pack temperature toggles) is held before the selector returns to its rest position.</summary>
    internal const int SpringHoldMs = 1000;

    private static Dictionary<double, string> V(params string[] names)
    {
        var d = new Dictionary<double, string>();
        for (int i = 0; i < names.Length; i++) d[i] = names[i];
        return d;
    }

    private static SimVarDefinition Sw(string lvar, string display, Dictionary<double, string> values) => new()
    {
        Name = lvar,
        DisplayName = display,
        Type = SimVarType.LVar,
        UpdateFrequency = UpdateFrequency.OnRequest,
        ValueDescriptions = values
    };

    private static SimVarDefinition Btn(string lvar, string display) => new()
    {
        Name = lvar,
        DisplayName = display,
        Type = SimVarType.LVar,
        UpdateFrequency = UpdateFrequency.Never,
        RenderAsButton = true,
        IsMomentary = true
    };

    /// <summary>Selectors whose positions are spring-loaded: the position written, the rest position
    /// it returns to, and how long it is held. Never <c>KNOB_APU</c>: the aircraft springs START back
    /// to RUN by itself, and a RUN written during the start cuts it short (APU state 1, RPM 0;
    /// measured 2026-12-11, docs/global-6000.md).</summary>
    internal static readonly IReadOnlyDictionary<string, (double Momentary, double RestValue)[]> SpringPositions =
        new Dictionary<string, (double, double)[]>
        {
            ["TOGGLE_L_TEMP"] = new[] { (0.0, 1.0), (2.0, 1.0) },
            ["TOGGLE_R_TEMP"] = new[] { (0.0, 1.0), (2.0, 1.0) },
            ["TOGGLE_PRESS_MAN_ALT"] = new[] { (0.0, 1.0), (2.0, 1.0) },
            ["TOGGLE_LDG_ELEV_UP"] = new[] { (0.0, 1.0), (2.0, 1.0) },
        };

    /// <summary>The "Held" test buttons, which get <see cref="TestHoldMs"/>.</summary>
    internal static readonly HashSet<string> TestButtons = new()
    {
        "BUTTON_CVR_TEST", "BUTTON_CVR_ERASE",
        "BUTTON_OXY_TEST_1", "BUTTON_OXY_MASK_TEST_1", "BUTTON_OXY_TEST_2", "BUTTON_OXY_MASK_TEST_2",
    };

    protected override Dictionary<string, SimVarDefinition> BuildVariables()
    {
        var variables = GetBaseVariables();
        var onOff = V("Off", "On");
        var normalOff = V("On", "Off");           // 0 = ON (Normal), 1 = OFF / Reset
        var autoOff = V("Auto", "Off");
        var guard = V("Closed", "Open");
        var offAutoOn = V("Off", "Auto", "On");
        var inhibit = V("Normal", "Inhibited");
        var muted = V("Normal", "Muted");

        var g = new Dictionary<string, SimVarDefinition>
        {
            // Overhead — Electrical
            ["TOGGLE_BAT_MASTER"] = Sw("TOGGLE_BAT_MASTER", "Battery Master", V("Off", "Emergency", "On")),
            ["SWITCH_EXT_AC"] = Sw("SWITCH_EXT_AC", "External AC Power", onOff),
            ["SWITCH_EXT_DC"] = Sw("SWITCH_EXT_DC", "External DC Power", onOff),
            ["GUARD_EMER_DC"] = Sw("GUARD_EMER_DC", "Emergency DC Guard", guard),
            ["SWITCH_EMER_DC"] = Sw("SWITCH_EMER_DC", "Emergency DC Override", V("Normal", "On")),
            ["SWITCH_GEN_1"] = Sw("SWITCH_GEN_1", "Generator 1", normalOff),
            ["SWITCH_GEN_2"] = Sw("SWITCH_GEN_2", "Generator 2", normalOff),
            ["SWITCH_GEN_3"] = Sw("SWITCH_GEN_3", "Generator 3", normalOff),
            ["SWITCH_GEN_4"] = Sw("SWITCH_GEN_4", "Generator 4", normalOff),
            ["SWITCH_APU_GEN"] = Sw("SWITCH_APU_GEN", "APU Generator", normalOff),
            ["GUARD_RAT"] = Sw("GUARD_RAT", "RAT Generator Guard", guard),
            ["SWITCH_RAT"] = Sw("SWITCH_RAT", "RAT Generator", normalOff),

            // Overhead — APU
            ["KNOB_APU"] = Sw("KNOB_APU", "APU Master", V("Off", "Run", "Start")),
            ["KNOB_APU_BLEED"] = Sw("KNOB_APU_BLEED", "APU Bleed", offAutoOn),

            // Overhead and pedestal — Engines
            ["TOGGLE_RUN_ENG_1"] = Sw("TOGGLE_RUN_ENG_1", "Left Engine Run Switch", V("Off", "Run")),
            ["TOGGLE_RUN_ENG_2"] = Sw("TOGGLE_RUN_ENG_2", "Right Engine Run Switch", V("Off", "Run")),
            ["KNOB_ENG_START"] = Sw("KNOB_ENG_START", "Engine Start Selector", V("Left Crank", "Auto", "Right Crank")),
            ["SWITCH_IGNITION"] = Sw("SWITCH_IGNITION", "Continuous Ignition", V("Normal", "On")),
            ["TOGGLE_ENG_L_MODE"] = Sw("TOGGLE_ENG_L_MODE", "Left Engine Control Mode", V("EPR", "N1")),
            ["TOGGLE_ENG_R_MODE"] = Sw("TOGGLE_ENG_R_MODE", "Right Engine Control Mode", V("EPR", "N1")),

            // Overhead — Fuel
            ["SWITCH_FUEL_PRI_L"] = Sw("SWITCH_FUEL_PRI_L", "Left Primary Boost Pump", autoOff),
            ["SWITCH_FUEL_PRI_R"] = Sw("SWITCH_FUEL_PRI_R", "Right Primary Boost Pump", autoOff),
            ["SWITCH_FUEL_AUX_L"] = Sw("SWITCH_FUEL_AUX_L", "Left Auxiliary Pump", autoOff),
            ["SWITCH_FUEL_AUX_R"] = Sw("SWITCH_FUEL_AUX_R", "Right Auxiliary Pump", autoOff),
            ["SWITCH_XFEED_SOV"] = Sw("SWITCH_XFEED_SOV", "Crossfeed Valve", V("Closed", "Open")),
            ["SWITCH_FUEL_RECIRC_L"] = Sw("SWITCH_FUEL_RECIRC_L", "Left Fuel Recirculation", autoOff),
            ["SWITCH_FUEL_RECIRC_R"] = Sw("SWITCH_FUEL_RECIRC_R", "Right Fuel Recirculation", autoOff),
            ["KNOB_AFT_XFR_MODE"] = Sw("KNOB_AFT_XFR_MODE", "Aft Transfer", offAutoOn),
            ["KNOB_FUEL_WING_XFR"] = Sw("KNOB_FUEL_WING_XFR", "Wing Transfer", V("Auto", "To Right Wing", "Off", "To Left Wing")),

            // Overhead — Hydraulics
            ["GUARD_L_HYD_SOV"] = Sw("GUARD_L_HYD_SOV", "Left Shutoff Valve Guard", guard),
            ["SWITCH_L_HYD_SOV"] = Sw("SWITCH_L_HYD_SOV", "Left Shutoff Valve", V("Open", "Closed")),
            ["GUARD_R_HYD_SOV"] = Sw("GUARD_R_HYD_SOV", "Right Shutoff Valve Guard", guard),
            ["SWITCH_R_HYD_SOV"] = Sw("SWITCH_R_HYD_SOV", "Right Shutoff Valve", V("Open", "Closed")),
            ["TOGGLE_HYDRAULIC_1B"] = Sw("TOGGLE_HYDRAULIC_1B", "Pump 1B", V("On", "Off", "Auto")),
            ["TOGGLE_HYDRAULIC_2B"] = Sw("TOGGLE_HYDRAULIC_2B", "Pump 2B", V("On", "Off", "Auto")),
            ["TOGGLE_HYDRAULIC_3B"] = Sw("TOGGLE_HYDRAULIC_3B", "Pump 3B", V("On", "Off", "Auto")),
            ["TOGGLE_HYDRAULIC_3A"] = Sw("TOGGLE_HYDRAULIC_3A", "Pump 3A", onOff),

            // Overhead — Bleed air and air conditioning
            ["KNOB_L_ENG_BLEED"] = Sw("KNOB_L_ENG_BLEED", "Left Engine Bleed", offAutoOn),
            ["KNOB_R_ENG_BLEED"] = Sw("KNOB_R_ENG_BLEED", "Right Engine Bleed", offAutoOn),
            ["KNOB_XBLEED_MODE"] = Sw("KNOB_XBLEED_MODE", "Crossbleed", V("Closed", "Auto", "Open")),
            ["SWITCH_L_PACK"] = Sw("SWITCH_L_PACK", "Left Pack", autoOff),
            ["SWITCH_R_PACK"] = Sw("SWITCH_R_PACK", "Right Pack", autoOff),
            ["KNOB_PACK_CTRL"] = Sw("KNOB_PACK_CTRL", "Pack Control", V("Normal", "High", "Manual", "Low")),
            ["TOGGLE_L_TEMP"] = Sw("TOGGLE_L_TEMP", "Left Pack Manual Temperature", V("Colder", "Neutral", "Hotter")),
            ["TOGGLE_R_TEMP"] = Sw("TOGGLE_R_TEMP", "Right Pack Manual Temperature", V("Colder", "Neutral", "Hotter")),
            ["SWITCH_AIR_TRM"] = Sw("SWITCH_AIR_TRM", "Trim Air", normalOff),
            ["SWITCH_AIR_RECIRC"] = Sw("SWITCH_AIR_RECIRC", "Recirculation Fans", normalOff),
            ["GUARD_AIR_RAM"] = Sw("GUARD_AIR_RAM", "Ram Air Guard", guard),
            ["SWITCH_AIR_RAM"] = Sw("SWITCH_AIR_RAM", "Ram Air", V("Closed", "Open")),
            ["GUARD_AUX_PRESS"] = Sw("GUARD_AUX_PRESS", "Auxiliary Pressurization Guard", guard),
            ["SWITCH_AUX_PRESS"] = Sw("SWITCH_AUX_PRESS", "Auxiliary Pressurization", onOff),

            // Overhead — Pressurization
            ["SWITCH_PRESS_MAN"] = Sw("SWITCH_PRESS_MAN", "Pressurization Mode", V("Auto", "Manual")),
            ["TOGGLE_PRESS_MAN_ALT"] = Sw("TOGGLE_PRESS_MAN_ALT", "Manual Cabin Altitude", V("Up", "Neutral", "Down")),
            ["TOGGLE_PRESS_RATE"] = Sw("TOGGLE_PRESS_RATE", "Cabin Rate Limit", V("Normal", "High")),
            ["TOGGLE_LDG_ELEV_MAN"] = Sw("TOGGLE_LDG_ELEV_MAN", "Landing Elevation Mode", V("FMS", "Manual")),
            ["TOGGLE_LDG_ELEV_UP"] = Sw("TOGGLE_LDG_ELEV_UP", "Manual Landing Elevation", V("Up", "Neutral", "Down")),
            ["SWITCH_OUTFLOW_VLV_1"] = Sw("SWITCH_OUTFLOW_VLV_1", "Outflow Valve 1", V("Normal", "Closed")),
            ["SWITCH_OUTFLOW_VLV_2"] = Sw("SWITCH_OUTFLOW_VLV_2", "Outflow Valve 2", V("Normal", "Closed")),
            ["SWITCH_EMER_DEPRESS"] = Sw("SWITCH_EMER_DEPRESS", "Emergency Depressurization", onOff),
            ["SWITCH_EMER_DEPRESS_GUARD"] = Sw("SWITCH_EMER_DEPRESS_GUARD", "Ditching Guard", guard),
            ["SWITCH_DITCHING"] = Sw("SWITCH_DITCHING", "Ditching", onOff),

            // Overhead — Anti-ice
            ["KNOB_WINDSHIELD_HT_L"] = Sw("KNOB_WINDSHIELD_HT_L", "Left Windshield Heat", onOff),
            ["KNOB_WINDSHIELD_HT_R"] = Sw("KNOB_WINDSHIELD_HT_R", "Right Windshield Heat", onOff),
            ["KNOB_ICE_L_COWL"] = Sw("KNOB_ICE_L_COWL", "Left Cowl Anti-Ice", offAutoOn),
            ["KNOB_ICE_R_COWL"] = Sw("KNOB_ICE_R_COWL", "Right Cowl Anti-Ice", offAutoOn),
            ["KNOB_ICE_WING"] = Sw("KNOB_ICE_WING", "Wing Anti-Ice", offAutoOn),
            ["KNOB_WING_XBLEED"] = Sw("KNOB_WING_XBLEED", "Wing Anti-Ice Crossbleed", V("From Left", "Off", "From Right")),

            // Overhead — Exterior lights
            ["TOGGLE_LX_TAXI"] = Sw("TOGGLE_LX_TAXI", "Taxi and Wingtip Lights", V("Wingtip", "Off", "On")),
            ["TOGGLE_LX_NLG"] = Sw("TOGGLE_LX_NLG", "Nose Gear Light", V("Pulse", "Off", "Steady")),
            ["TOGGLE_LX_L_WING"] = Sw("TOGGLE_LX_L_WING", "Left Wing Landing Light", V("Pulse", "Off", "Steady")),
            ["TOGGLE_LX_R_WING"] = Sw("TOGGLE_LX_R_WING", "Right Wing Landing Light", V("Pulse", "Off", "Steady")),
            ["TOGGLE_LX_BEACON"] = Sw("TOGGLE_LX_BEACON", "Beacon", V("White", "Off", "Red")),

            // Overhead — Signs and interior lights
            ["TOGGLE_PAX_SMKG"] = Sw("TOGGLE_PAX_SMKG", "No Smoking", V("On", "Off", "Auto")),
            ["TOGGLE_PAX_BELTS"] = Sw("TOGGLE_PAX_BELTS", "Seat Belts", V("On", "Off", "Auto")),
            ["TOGGLE_EMER_LIGHTS"] = Sw("TOGGLE_EMER_LIGHTS", "Emergency Lights", V("On", "Off", "Armed")),
            ["TOGGLE_LX_MASTER_INTEG"] = Sw("TOGGLE_LX_MASTER_INTEG", "Master Integral Lights", V("On", "Auto", "Off")),
            ["TOGGLE_LX_PB"] = Sw("TOGGLE_LX_PB", "Annunciator Brightness", V("Bright", "Dim")),
            ["SWITCH_DOME_LIGHT"] = Sw("SWITCH_DOME_LIGHT", "Dome Light", onOff),
            ["TOGGLE_LX_FOOT"] = Sw("TOGGLE_LX_FOOT", "Footwell Lights", onOff),
            ["TOGGLE_LX_EYE_REF"] = Sw("TOGGLE_LX_EYE_REF", "Eye Reference Light", onOff),
            ["TOGGLE_JUMP_LIGHT"] = Sw("TOGGLE_JUMP_LIGHT", "Jump Seat Reading Light", onOff),

            // Overhead — Fire protection
            ["INI_LEVER_FIRE_ENG_L"] = Sw("INI_LEVER_FIRE_ENG_L", "Left Engine Fire Handle", V("Stowed", "Pulled")),
            ["INI_LEVER_FIRE_ENG_R"] = Sw("INI_LEVER_FIRE_ENG_R", "Right Engine Fire Handle", V("Stowed", "Pulled")),
            ["INI_LEVER_FIRE_APU"] = Sw("INI_LEVER_FIRE_APU", "APU Fire Handle", V("Stowed", "Pulled")),
            ["INI_LEVER_FIRE_ENG_L_TURN"] = Sw("INI_LEVER_FIRE_ENG_L_TURN", "Left Engine Fire Handle Discharge", FireTurn()),
            ["INI_LEVER_FIRE_ENG_R_TURN"] = Sw("INI_LEVER_FIRE_ENG_R_TURN", "Right Engine Fire Handle Discharge", FireTurn()),
            ["INI_LEVER_FIRE_APU_TURN"] = Sw("INI_LEVER_FIRE_APU_TURN", "APU Fire Handle Discharge", FireTurn()),

            // Oxygen
            ["KNOB_PAX_OXY_SEL"] = Sw("KNOB_PAX_OXY_SEL", "Passenger Oxygen", V("Closed", "Normal", "Override")),
            ["SWITCH_THERA_OXY"] = Sw("SWITCH_THERA_OXY", "Therapeutic Oxygen", onOff),
            ["BUTTON_OXY_TEST_1"] = Btn("BUTTON_OXY_TEST_1", "Captain Oxygen System Test"),
            ["BUTTON_OXY_MASK_TEST_1"] = Btn("BUTTON_OXY_MASK_TEST_1", "Captain Oxygen Mask Test"),
            ["BUTTON_OXY_TEST_2"] = Btn("BUTTON_OXY_TEST_2", "First Officer Oxygen System Test"),
            ["BUTTON_OXY_MASK_TEST_2"] = Btn("BUTTON_OXY_MASK_TEST_2", "First Officer Oxygen Mask Test"),

            // Glareshield — Flight control panel
            ["BUTTON_FCP_cpl"] = Btn("BUTTON_FCP_cpl", "Couple"),
            ["BUTTON_FCP_EDM_GUARD"] = Sw("BUTTON_FCP_EDM_GUARD", "Emergency Descent Guard", guard),
            ["BUTTON_FCP_EDM"] = Btn("BUTTON_FCP_EDM", "Emergency Descent"),
            ["INI_ALT_KNOB_MODE"] = Sw("INI_ALT_KNOB_MODE", "Altitude Preselector Units", V("Feet", "Meters")),
            ["XMLVAR_Autopilot_Altitude_Increment"] = Sw("XMLVAR_Autopilot_Altitude_Increment", "Altitude Step",
                new Dictionary<double, string> { [100] = "100 feet", [1000] = "1000 feet" }),
            ["XMLVAR_SpeedIsManuallySet"] = Sw("XMLVAR_SpeedIsManuallySet", "Speed Mode", V("FMS", "Manual")),
            ["XMLVAR_AirSpeedIsInMach"] = Sw("XMLVAR_AirSpeedIsInMach", "Speed Units", V("Knots", "Mach")),

            // Glareshield — Control tuning panels (barometric settings)
            ["ROTARY_CTP_BARO_BIG_1"] = Sw("ROTARY_CTP_BARO_BIG_1", "Captain Baro Units", V("Inches", "Hectopascals")),
            ["XMLVAR_Baro1_ForcedToSTD"] = Sw("XMLVAR_Baro1_ForcedToSTD", "Captain Baro Standard", V("Local QNH", "Standard")),
            ["ROTARY_CTP_BARO_BIG_2"] = Sw("ROTARY_CTP_BARO_BIG_2", "First Officer Baro Units", V("Inches", "Hectopascals")),
            ["XMLVAR_Baro2_ForcedToSTD"] = Sw("XMLVAR_Baro2_ForcedToSTD", "First Officer Baro Standard", V("Local QNH", "Standard")),

            // Main panel — Standby instruments and clocks
            ["BUTTON_ISI_STD"] = Btn("BUTTON_ISI_STD", "Standby Baro Standard"),
            ["BUTTON_ISI_CAGE"] = Btn("BUTTON_ISI_CAGE", "Standby Cage"),
            ["BUTTON_ISI_BRT_PLUS"] = Btn("BUTTON_ISI_BRT_PLUS", "Standby Brightness Up"),
            ["BUTTON_ISI_BRT_MINUS"] = Btn("BUTTON_ISI_BRT_MINUS", "Standby Brightness Down"),
            ["SWITCH_STANDBY_COMPASS"] = Sw("SWITCH_STANDBY_COMPASS", "Standby Compass", V("Retracted", "Extended")),
            ["CHRONO_CHR_1"] = Btn("CHRONO_CHR_1", "Captain Clock Chronograph"),
            ["CHRONO_MODE_1"] = Btn("CHRONO_MODE_1", "Captain Clock Mode"),
            ["CHRONO_RST_1"] = Btn("CHRONO_RST_1", "Captain Clock Reset"),
            ["CHRONO_SEL_1"] = Btn("CHRONO_SEL_1", "Captain Clock Select"),
            ["CHRONO_CHR_2"] = Btn("CHRONO_CHR_2", "First Officer Clock Chronograph"),
            ["CHRONO_MODE_2"] = Btn("CHRONO_MODE_2", "First Officer Clock Mode"),
            ["CHRONO_RST_2"] = Btn("CHRONO_RST_2", "First Officer Clock Reset"),
            ["CHRONO_SEL_2"] = Btn("CHRONO_SEL_2", "First Officer Clock Select"),

            // Main panel — TAWS and warnings
            ["SWITCH_TAWS_GS"] = Sw("SWITCH_TAWS_GS", "TAWS Glideslope Alert", inhibit),
            ["SWITCH_TAWS_FLAPS"] = Sw("SWITCH_TAWS_FLAPS", "TAWS Flap Alert", inhibit),
            ["SWITCH_TAWS_TERRAIN"] = Sw("SWITCH_TAWS_TERRAIN", "TAWS Terrain Alert", inhibit),
            ["GUARD_AURAL_WRN_1"] = Sw("GUARD_AURAL_WRN_1", "Aural Warning 1 Guard", guard),
            ["SWITCH_AURAL_WRN_1"] = Sw("SWITCH_AURAL_WRN_1", "Aural Warning 1", muted),
            ["GUARD_AURAL_WRN_2"] = Sw("GUARD_AURAL_WRN_2", "Aural Warning 2 Guard", guard),
            ["SWITCH_AURAL_WRN_2"] = Sw("SWITCH_AURAL_WRN_2", "Aural Warning 2", muted),
            ["SWITCH_HORN_MUTE"] = Sw("SWITCH_HORN_MUTE", "Horn", muted),
            ["BUTTON_CVR_TEST"] = Btn("BUTTON_CVR_TEST", "Voice Recorder Test"),
            ["BUTTON_CVR_ERASE"] = Btn("BUTTON_CVR_ERASE", "Voice Recorder Erase"),
            ["BUTTON_EVENT"] = Btn("BUTTON_EVENT", "Flight Data Recorder Event"),

            // HUD
            ["SWITCH_HUD"] = Sw("SWITCH_HUD", "HUD Combiner", V("Stowed", "Deployed")),
            ["INI_HUD_COVER"] = Sw("INI_HUD_COVER", "HUD Cover", V("Removed", "Fitted")),
            ["ROTARY_HUD_CPT_MODE"] = Sw("ROTARY_HUD_CPT_MODE", "HUD Vision Mode", V("HUD only", "HUD and EVS", "HUD and SVS", "HUD and CVS")),

            // Flight controls, gear and brakes
            ["MASTER_DISCO_003"] = Btn("MASTER_DISCO_003", "Captain Autopilot Disconnect"),
            ["MASTER_DISCO_2"] = Btn("MASTER_DISCO_2", "First Officer Autopilot Disconnect"),
            ["AT_DISCO_ENG_1"] = Btn("AT_DISCO_ENG_1", "Left Autothrottle Disconnect"),
            ["AT_DISCO_ENG_2"] = Btn("AT_DISCO_ENG_2", "Right Autothrottle Disconnect"),
            ["INI_FPV_CAGE_SWITCH"] = Sw("INI_FPV_CAGE_SWITCH", "Flight Path Vector", V("Uncaged", "Caged")),
            ["INI_GLD_SWITCH_POS"] = Sw("INI_GLD_SWITCH_POS", "Ground Lift Dumping", V("Manual Arm", "Auto", "Off")),
            ["SWITCH_STAB_CH1"] = Sw("SWITCH_STAB_CH1", "Stabilizer Trim Channel 1", V("Connected", "Disconnected")),
            ["SWITCH_STAB_CH2"] = Sw("SWITCH_STAB_CH2", "Stabilizer Trim Channel 2", V("Connected", "Disconnected")),
            ["TOGGLE_STALL_PUSHER_1"] = Sw("TOGGLE_STALL_PUSHER_1", "Captain Stall Pusher", onOff),
            ["TOGGLE_STALL_PUSHER_2"] = Sw("TOGGLE_STALL_PUSHER_2", "First Officer Stall Pusher", onOff),
            ["INI_PARKING_BRAKE"] = Sw("INI_PARKING_BRAKE", "Parking Brake", V("Released", "Set")),
            ["KNOB_AUTOBRAKE_SEL"] = Sw("KNOB_AUTOBRAKE_SEL", "Autobrake", V("Off", "Low", "Medium", "High")),
            ["TOGGLE_NOSE_STEER"] = Sw("TOGGLE_NOSE_STEER", "Nosewheel Steering", V("Disarmed", "Armed")),
            ["BUTTON_BTMS_RESET"] = Btn("BUTTON_BTMS_RESET", "Brake Overheat Reset"),
            ["GEAR_MANUAL_RELEASE_COVER"] = Sw("GEAR_MANUAL_RELEASE_COVER", "Gear and RAT Release Cover", guard),
            ["SWITCH_GEAR_DOWN_LOCK"] = Sw("SWITCH_GEAR_DOWN_LOCK", "Gear Down-Lock Release", V("Normal", "Released")),
            ["RAT_MAN_DEPLOY"] = Sw("RAT_MAN_DEPLOY", "RAT Manual Release", V("Stowed", "Deployed")),

            // Pedestal — Reversion and source panel
            ["KNOB_RSP_DISPLAYS_MODE"] = Sw("KNOB_RSP_DISPLAYS_MODE", "Displays Reversion", V("Normal", "Reversion")),
            ["KNOB_RSP_TUNE"] = Sw("KNOB_RSP_TUNE", "Emergency Tune", V("VHF 2 121.5", "Normal", "Display Inhibit")),
            ["BUTTON_L_PFD_ADC"] = Btn("BUTTON_L_PFD_ADC", "Left PFD Alternate Air Data"),
            ["BUTTON_L_PFD_IRS"] = Btn("BUTTON_L_PFD_IRS", "Left PFD Alternate IRS"),
            ["BUTTON_R_PFD_ADC"] = Btn("BUTTON_R_PFD_ADC", "Right PFD Alternate Air Data"),
            ["BUTTON_R_PFD_IRS"] = Btn("BUTTON_R_PFD_IRS", "Right PFD Alternate IRS"),
            ["BUTTON_RSP_12"] = Btn("BUTTON_RSP_12", "Autopilot Coupled Side"),

            // Crew area
            ["SWITCH_MISC_CABIN_PWR"] = Sw("SWITCH_MISC_CABIN_PWR", "Cabin Power", normalOff),
            ["SWITCH_MISC_CABIN_OUT"] = Sw("SWITCH_MISC_CABIN_OUT", "SATCOM Ground Transmit", onOff),
            ["SWITCH_OIL_SYSTEM"] = Sw("SWITCH_OIL_SYSTEM", "Oil Replenishment Power", onOff),
        };

        foreach (var kvp in g)
            variables[kvp.Key] = kvp.Value;
        return variables;
    }

    private static Dictionary<double, string> FireTurn() => new()
    {
        [-1] = "Discharge bottle 1",
        [0] = "Centered",
        [1] = "Discharge bottle 2"
    };

    public override Dictionary<string, List<string>> GetPanelStructure() => new()
    {
        ["Overhead"] = new() { "Electrical", "APU", "Engines", "Fuel", "Hydraulics", "Air Conditioning",
            "Pressurization", "Anti-Ice", "Exterior Lights", "Interior Lights and Signs", "Fire Protection", "Oxygen" },
        ["Glareshield"] = new() { "Flight Control Panel", "Barometric Settings" },
        ["Main Panel"] = new() { "Standby Instruments and Clocks", "Warnings and TAWS", "HUD" },
        ["Pedestal"] = new() { "Flight Controls and Brakes", "Reversion Panel", "Crew Area" },
    };

    protected override Dictionary<string, List<string>> BuildPanelControls() => new()
    {
        ["Electrical"] = new() { "TOGGLE_BAT_MASTER", "SWITCH_EXT_AC", "SWITCH_EXT_DC", "SWITCH_GEN_1", "SWITCH_GEN_2",
            "SWITCH_GEN_3", "SWITCH_GEN_4", "SWITCH_APU_GEN", "GUARD_EMER_DC", "SWITCH_EMER_DC", "GUARD_RAT", "SWITCH_RAT" },
        ["APU"] = new() { "KNOB_APU", "KNOB_APU_BLEED" },
        ["Engines"] = new() { "TOGGLE_RUN_ENG_1", "TOGGLE_RUN_ENG_2", "KNOB_ENG_START", "SWITCH_IGNITION",
            "TOGGLE_ENG_L_MODE", "TOGGLE_ENG_R_MODE" },
        ["Fuel"] = new() { "SWITCH_FUEL_PRI_L", "SWITCH_FUEL_PRI_R", "SWITCH_FUEL_AUX_L", "SWITCH_FUEL_AUX_R",
            "SWITCH_XFEED_SOV", "SWITCH_FUEL_RECIRC_L", "SWITCH_FUEL_RECIRC_R", "KNOB_AFT_XFR_MODE", "KNOB_FUEL_WING_XFR" },
        ["Hydraulics"] = new() { "TOGGLE_HYDRAULIC_1B", "TOGGLE_HYDRAULIC_2B", "TOGGLE_HYDRAULIC_3A", "TOGGLE_HYDRAULIC_3B",
            "GUARD_L_HYD_SOV", "SWITCH_L_HYD_SOV", "GUARD_R_HYD_SOV", "SWITCH_R_HYD_SOV" },
        ["Air Conditioning"] = new() { "KNOB_L_ENG_BLEED", "KNOB_R_ENG_BLEED", "KNOB_XBLEED_MODE", "SWITCH_L_PACK",
            "SWITCH_R_PACK", "KNOB_PACK_CTRL", "TOGGLE_L_TEMP", "TOGGLE_R_TEMP", "SWITCH_AIR_TRM", "SWITCH_AIR_RECIRC",
            "GUARD_AIR_RAM", "SWITCH_AIR_RAM", "GUARD_AUX_PRESS", "SWITCH_AUX_PRESS" },
        ["Pressurization"] = new() { "SWITCH_PRESS_MAN", "TOGGLE_PRESS_MAN_ALT", "TOGGLE_PRESS_RATE", "TOGGLE_LDG_ELEV_MAN",
            "TOGGLE_LDG_ELEV_UP", "SWITCH_OUTFLOW_VLV_1", "SWITCH_OUTFLOW_VLV_2", "SWITCH_EMER_DEPRESS",
            "SWITCH_EMER_DEPRESS_GUARD", "SWITCH_DITCHING" },
        ["Anti-Ice"] = new() { "KNOB_WINDSHIELD_HT_L", "KNOB_WINDSHIELD_HT_R", "KNOB_ICE_L_COWL", "KNOB_ICE_R_COWL",
            "KNOB_ICE_WING", "KNOB_WING_XBLEED" },
        ["Exterior Lights"] = new() { "TOGGLE_LX_BEACON", "TOGGLE_LX_NLG", "TOGGLE_LX_L_WING", "TOGGLE_LX_R_WING", "TOGGLE_LX_TAXI" },
        ["Interior Lights and Signs"] = new() { "TOGGLE_PAX_BELTS", "TOGGLE_PAX_SMKG", "TOGGLE_EMER_LIGHTS",
            "TOGGLE_LX_MASTER_INTEG", "TOGGLE_LX_PB", "SWITCH_DOME_LIGHT", "TOGGLE_LX_FOOT", "TOGGLE_LX_EYE_REF", "TOGGLE_JUMP_LIGHT" },
        ["Fire Protection"] = new() { "INI_LEVER_FIRE_ENG_L", "INI_LEVER_FIRE_ENG_L_TURN", "INI_LEVER_FIRE_ENG_R",
            "INI_LEVER_FIRE_ENG_R_TURN", "INI_LEVER_FIRE_APU", "INI_LEVER_FIRE_APU_TURN" },
        ["Oxygen"] = new() { "KNOB_PAX_OXY_SEL", "SWITCH_THERA_OXY", "BUTTON_OXY_TEST_1", "BUTTON_OXY_MASK_TEST_1",
            "BUTTON_OXY_TEST_2", "BUTTON_OXY_MASK_TEST_2" },
        ["Flight Control Panel"] = new() { "BUTTON_FCP_cpl", "XMLVAR_SpeedIsManuallySet", "XMLVAR_AirSpeedIsInMach",
            "XMLVAR_Autopilot_Altitude_Increment", "INI_ALT_KNOB_MODE", "BUTTON_FCP_EDM_GUARD", "BUTTON_FCP_EDM" },
        ["Barometric Settings"] = new() { "XMLVAR_Baro1_ForcedToSTD", "ROTARY_CTP_BARO_BIG_1",
            "XMLVAR_Baro2_ForcedToSTD", "ROTARY_CTP_BARO_BIG_2" },
        ["Standby Instruments and Clocks"] = new() { "BUTTON_ISI_STD", "BUTTON_ISI_CAGE", "BUTTON_ISI_BRT_PLUS",
            "BUTTON_ISI_BRT_MINUS", "SWITCH_STANDBY_COMPASS", "CHRONO_CHR_1", "CHRONO_MODE_1", "CHRONO_RST_1", "CHRONO_SEL_1",
            "CHRONO_CHR_2", "CHRONO_MODE_2", "CHRONO_RST_2", "CHRONO_SEL_2" },
        ["Warnings and TAWS"] = new() { "SWITCH_TAWS_GS", "SWITCH_TAWS_FLAPS", "SWITCH_TAWS_TERRAIN", "GUARD_AURAL_WRN_1",
            "SWITCH_AURAL_WRN_1", "GUARD_AURAL_WRN_2", "SWITCH_AURAL_WRN_2", "SWITCH_HORN_MUTE", "BUTTON_CVR_TEST",
            "BUTTON_CVR_ERASE", "BUTTON_EVENT" },
        ["HUD"] = new() { "SWITCH_HUD", "INI_HUD_COVER", "ROTARY_HUD_CPT_MODE" },
        ["Flight Controls and Brakes"] = new() { "INI_PARKING_BRAKE", "KNOB_AUTOBRAKE_SEL", "TOGGLE_NOSE_STEER",
            "INI_GLD_SWITCH_POS", "MASTER_DISCO_003", "MASTER_DISCO_2", "AT_DISCO_ENG_1", "AT_DISCO_ENG_2",
            "SWITCH_STAB_CH1", "SWITCH_STAB_CH2", "TOGGLE_STALL_PUSHER_1", "TOGGLE_STALL_PUSHER_2", "INI_FPV_CAGE_SWITCH",
            "BUTTON_BTMS_RESET", "GEAR_MANUAL_RELEASE_COVER", "SWITCH_GEAR_DOWN_LOCK", "RAT_MAN_DEPLOY" },
        ["Reversion Panel"] = new() { "KNOB_RSP_DISPLAYS_MODE", "KNOB_RSP_TUNE", "BUTTON_L_PFD_ADC", "BUTTON_L_PFD_IRS",
            "BUTTON_R_PFD_ADC", "BUTTON_R_PFD_IRS", "BUTTON_RSP_12" },
        ["Crew Area"] = new() { "SWITCH_MISC_CABIN_PWR", "SWITCH_MISC_CABIN_OUT", "SWITCH_OIL_SYSTEM" },
    };

    public override Dictionary<string, List<string>> GetPanelDisplayVariables() => new();

    public override Dictionary<string, string> GetButtonStateMapping() => new();

    public override FCUControlType GetAltitudeControlType() => FCUControlType.SetValue;
    public override FCUControlType GetHeadingControlType() => FCUControlType.SetValue;
    public override FCUControlType GetSpeedControlType() => FCUControlType.SetValue;
    public override FCUControlType GetVerticalSpeedControlType() => FCUControlType.SetValue;

    /// <summary>Stock autopilot events; the Global's FCP keys are not in iniBuilds' sheet.</summary>
    protected override Dictionary<HotkeyAction, string> GetHotkeyVariableMap() => new()
    {
        [HotkeyAction.ToggleAutopilot1] = "AP_MASTER",
        [HotkeyAction.ToggleApproachMode] = "AP_APR_HOLD",
        [HotkeyAction.ToggleAutothrust] = "AUTO_THROTTLE_ARM",
    };

    /// <summary>The RPN for one switch write: the L:var, then the H: event of the same name
    /// (iniBuilds' rule). The value is invariant-formatted (VAR-5). Run it through
    /// <c>ExecuteCalculatorCodeUnique</c>: the string is byte-identical for a repeated position.</summary>
    public static string SwitchRpn(string lvar, double value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value:0.###} (>L:{lvar}) (>H:{lvar})");

    /// <summary>The RPN that sets the selected altitude: the stock AP_ALT_VAR_SET_ENGLISH event
    /// moves the Global's preselector one step instead, so write the simvar the stock autopilot reads.</summary>
    public static string AltitudeSetRpn(double feet) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(feet):0} (>A:AUTOPILOT ALTITUDE LOCK VAR, feet)");

    /// <summary>Controls that take a stock K: event instead of the pair, keyed by their variable key.
    /// Measured in flight 2026-12-11 (docs/global-6000.md): these drive the Global's FCP. TOGA is the
    /// stock go-around event, since the thrust lever's H: event registers but flies no go-around.
    /// The stock <c>AUTO_THROTTLE_ARM</c> does nothing on the Global and is never mapped.</summary>
    internal static readonly IReadOnlyDictionary<string, string> KEventWrites = new Dictionary<string, string>
    {
        ["FCP_AP"] = "AP_MASTER",
        ["FCP_FD"] = "TOGGLE_FLIGHT_DIRECTOR",
        ["FCP_HDG"] = "AP_PANEL_HEADING_HOLD",
        ["FCP_NAV"] = "AP_NAV1_HOLD",
        ["FCP_APPR"] = "AP_APR_HOLD",
        ["FCP_BC"] = "AP_BC_HOLD",
        ["FCP_FLC"] = "FLIGHT_LEVEL_CHANGE",
        ["FCP_ALT"] = "AP_ALT_HOLD",
        ["FCP_VS"] = "AP_PANEL_VS_HOLD",
        ["FCP_YD"] = "YAW_DAMPER_TOGGLE",
        ["FCP_TOGA"] = "AUTO_THROTTLE_TO_GA",
    };

    /// <summary>The RPN for a <see cref="KEventWrites"/> control, invariant-formatted (VAR-5), or null
    /// when the key takes the pair. Send it with <c>ExecuteCalculatorCodeUnique</c> (VAR-4): a
    /// toggle pressed twice is byte-identical.</summary>
    internal static string? KEventRpn(string key, double value) =>
        KEventWrites.TryGetValue(key, out var evt)
            ? string.Create(CultureInfo.InvariantCulture, $"{value:0.###} (>K:{evt})")
            : null;

    /// <summary>Cancelled when the pilot switches to another aircraft, so a pending release write
    /// never reaches the aircraft that follows.</summary>
    private CancellationTokenSource _switchAway = new();

    public override void OnSwitchedAway()
    {
        _switchAway.Cancel();
        _switchAway.Dispose();
        _switchAway = new CancellationTokenSource();
        base.OnSwitchedAway();
    }

    /// <summary>How long a momentary write to <paramref name="lvar"/> holds before it returns to its
    /// rest value, or null when the write is not momentary.</summary>
    internal static (int HoldMs, double RestValue)? MomentaryHold(string lvar, double value, SimVarDefinition? def)
    {
        if (def?.IsMomentary == true)
            return (TestButtons.Contains(lvar) ? TestHoldMs : PressHoldMs, 0);
        if (SpringPositions.TryGetValue(lvar, out var positions))
            foreach (var (momentary, rest) in positions)
                if (momentary == value) return (SpringHoldMs, rest);
        return null;
    }

    public override bool HandleUIVariableSet(string varKey, double value, SimVarDefinition varDef,
        SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        if (!GetVariables().TryGetValue(varKey, out var def))
            return base.HandleUIVariableSet(varKey, value, varDef, simConnect, announcer);

        // An InputEvent, when the definition names one the loaded aircraft has.
        if (def.InputEventName is { } inputEvent && simConnect.TrySetInputEvent(inputEvent, value))
            return true;

        string? kEvent = KEventRpn(varKey, value);
        if (kEvent == null && def.Type != SimVarType.LVar)
            return base.HandleUIVariableSet(varKey, value, varDef, simConnect, announcer);

        if (!simConnect.CanExecuteCalculatorCode)
        {
            announcer.AnnounceImmediate("Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global.");
            return true;
        }

        if (kEvent != null)
        {
            simConnect.ExecuteCalculatorCodeUnique(kEvent);
            return true;
        }

        if (def.IsMomentary) value = 1;
        simConnect.ExecuteCalculatorCodeUnique(SwitchRpn(def.Name, value));

        if (MomentaryHold(def.Name, value, def) is { } hold)
        {
            ReleaseAfter(def, hold.HoldMs, hold.RestValue, simConnect, _switchAway.Token);
            // CORE-7: a push-button has no state to read back, so say it was pressed.
            if (def.IsMomentary) announcer.Announce($"{def.DisplayName} pressed");
        }
        return true;
    }

    /// <summary>Returns a momentary write to its rest position after the hold. Awaited on the UI
    /// thread (no ConfigureAwait(false)), so the release write and the re-read stay there.</summary>
    private static async void ReleaseAfter(SimVarDefinition def, int holdMs, double rest, SimConnectManager simConnect,
        CancellationToken switchedAway)
    {
        try
        {
            await Task.Delay(holdMs, switchedAway);
            if (switchedAway.IsCancellationRequested) return;
            simConnect.ExecuteCalculatorCodeUnique(SwitchRpn(def.Name, rest));
            if (!def.IsMomentary)
                simConnect.RequestVariable(def.Name, forceUpdate: true);
        }
        catch (OperationCanceledException)
        {
            // Switched to another aircraft during the hold: the release must not reach it.
        }
        catch (Exception ex)
        {
            Log.Debug("Global6000", $"Release of {def.Name} failed: {ex.Message}");
        }
    }

    public override bool HandleHotkeyAction(HotkeyAction action, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer, Form parentForm, HotkeyManager hotkeyManager)
    {
        switch (action)
        {
            case HotkeyAction.FCUSetHeading:
                ShowFCUInputDialog("Set Heading", "Heading", "0-359 degrees", "HEADING_BUG_SET",
                    simConnect, announcer, parentForm,
                    input => Utils.NumberParsing.TryParseTyped(input, out double h) && h >= 0 && h <= 360
                        ? (true, "") : (false, "Heading must be 0-359"),
                    h => (uint)(Math.Round(h) % 360));
                return true;
            case HotkeyAction.FCUSetSpeed:
                ShowFCUInputDialog("Set Speed", "Speed", "100-350 knots", "AP_SPD_VAR_SET",
                    simConnect, announcer, parentForm,
                    input => Utils.NumberParsing.TryParseTyped(input, out double s) && s >= 100 && s <= 350
                        ? (true, "") : (false, "Speed must be 100-350"),
                    s => (uint)Math.Round(s));
                return true;
            case HotkeyAction.FCUSetVS:
                ShowVerticalSpeedDialog(simConnect, announcer, parentForm);
                return true;
            case HotkeyAction.FCUSetAltitude:
                ShowAltitudeDialog(simConnect, announcer, parentForm);
                return true;
        }
        return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
    }

    private static void ShowAltitudeDialog(SimConnectManager simConnect, ScreenReaderAnnouncer announcer, Form parentForm)
    {
        if (!simConnect.IsConnected) { announcer.AnnounceImmediate("Not connected to simulator."); return; }
        if (!simConnect.CanExecuteCalculatorCode)
        {
            announcer.AnnounceImmediate("Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global.");
            return;
        }
        var dialog = new Forms.ValueInputForm("Set Altitude", "Altitude", "0-51000 feet", announcer,
            input => Utils.NumberParsing.TryParseTyped(input, out double a) && a >= 0 && a <= 51000
                ? (true, "") : (false, "Altitude must be 0-51000"));
        if (dialog.ShowDialog(parentForm) != DialogResult.OK || !dialog.IsValidInput) return;
        if (!Utils.NumberParsing.TryParseTyped(dialog.InputValue, out double feet))
        {
            announcer.AnnounceImmediate("Invalid number format");
            return;
        }
        double rounded = Math.Round(feet / 100) * 100;
        simConnect.ExecuteCalculatorCodeUnique(AltitudeSetRpn(rounded));
        announcer.AnnounceImmediate(string.Create(CultureInfo.InvariantCulture, $"Altitude set to {rounded:0}"));
    }

    private static void ShowVerticalSpeedDialog(SimConnectManager simConnect, ScreenReaderAnnouncer announcer, Form parentForm)
    {
        if (!simConnect.IsConnected) { announcer.AnnounceImmediate("Not connected to simulator."); return; }
        var dialog = new Forms.ValueInputForm("Set Vertical Speed", "Vertical speed", "-6000 to 6000 feet per minute", announcer,
            input => Utils.NumberParsing.TryParseTyped(input, out double v) && v >= -6000 && v <= 6000
                ? (true, "") : (false, "Vertical speed must be -6000 to 6000"));
        if (dialog.ShowDialog(parentForm) != DialogResult.OK || !dialog.IsValidInput) return;
        if (!Utils.NumberParsing.TryParseTyped(dialog.InputValue, out double fpm))
        {
            announcer.AnnounceImmediate("Invalid number format");
            return;
        }
        int rounded = (int)Math.Round(fpm / 100) * 100;
        // The event's parameter is a DWORD: a negative V/S goes as its two's-complement bit pattern.
        simConnect.SendEvent("AP_VS_VAR_SET_ENGLISH", unchecked((uint)rounded));
        announcer.AnnounceImmediate(string.Create(CultureInfo.InvariantCulture, $"Vertical speed set to {rounded}"));
    }

    public override void RequestFCUHeading(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        simConnect.RequestSingleValue(300, "AUTOPILOT HEADING LOCK DIR", "degrees", "FCU_HEADING");

    public override void RequestFCUSpeed(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        simConnect.RequestSingleValue(301, "AUTOPILOT AIRSPEED HOLD VAR", "knots", "FCU_SPEED");

    public override void RequestFCUAltitude(SimConnectManager simConnect, ScreenReaderAnnouncer announcer) =>
        simConnect.RequestSingleValue(302, "AUTOPILOT ALTITUDE LOCK VAR", "feet", "FCU_ALTITUDE");
}
