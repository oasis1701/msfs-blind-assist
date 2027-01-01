using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The variables of Electrical, APU, Engine Start, Anti-Ice, Exterior Lights and the lighting knobs (built here as
/// they were on the first panel tree; each control's panel, by where it sits in the cockpit, is in the .Panels.cs partial).
///
/// The vendor checklist's own words name every control (BATT buttons, STBY PWR switch, ELEC
/// NORM/EMER, TRU, GEN, EXT PWR, APU GEN, BUS TIE, INTERIOR, EMER LTS; APU knob OFF/ON/START,
/// APU BLEED AIR, MAX COOL; ENGINE STARTER, STARTER DISENG, RUN/STOP; PITOT/STATIC, the ANTI-ICE
/// buttons; LDG, TAXI, RECOG, PULSE, ANTI COLL).
///
/// MEASURED 2026-09-09 (cold and dark at the gate): the BATT buttons are the vendor L:vars
/// SW_SOV_ELEC_BATT_1/2 — the plugin's own electrical model closes the contactors from them, and
/// the stock B:ELECTRICAL_Battery_n events set the stock master flag WITHOUT powering the buses
/// (avionics stayed dark until the L:vars were written). The APU knob is the stock template's
/// XMLVAR_APU_StarterKnob_Pos (0 Off, 1 On, 2 Start) plus K:APU_STARTER for the start pulse:
/// knob 1, then 2 + APU_STARTER, back to 1 — RPM 17 → 63 → 100 within 15 s.
/// </summary>
public partial class SkywardC680Definition
{
    /// <summary>The N1 the MFD's N1 gauge shows for an engine (1 left, 2 right): the EISPublisher's n1_n topic.</summary>
    internal static string DisplayedN1(int engine) => $"TURB ENG CORRECTED N1:{engine}";

    /// <summary>The N2 the MFD's N2 row shows for an engine: the EISPublisher's n2_n topic.</summary>
    internal static string DisplayedN2(int engine) => $"TURB ENG CORRECTED N2:{engine}";

    /// <summary>The ITT the MFD's ITT gauge shows for an engine: the EISPublisher's itt_n topic.</summary>
    internal static string DisplayedItt(int engine) => $"TURB ENG ITT:{engine}";

    /// <summary>
    /// The fuel flow the MFD's FUEL PPH row shows: down to a step of 20 pounds per hour, and 160 for a running engine
    /// under that (SovereignMfdPlugins.js formatFuelFlow, package 1.0.7). A stopped engine never reads 0 in the sim: 0.5
    /// on MSFS 2020 (2026-12-09), 1.17 on MSFS 2024 (2026-12-29), while the row shows 0.
    /// </summary>
    internal static double? DisplayedFuelFlow(double? pph, bool running)
        => pph is not { } v || !double.IsFinite(v) ? null : running && v > 7 && v < 160 ? 160 : Math.Floor(v / 20) * 20;

    private bool TryFuelFlowDisplay(string varKey, double value, out string displayText)
    {
        displayText = varKey is "C680_FF_L" or "C680_FF_R"
            ? N(DisplayedFuelFlow(value, Live(varKey == "C680_FF_L" ? "C680_COMB_L" : "C680_COMB_R") > 0.5)) : string.Empty;
        return displayText.Length > 0;
    }

    private static Dictionary<string, SimVarDefinition> BuildLeftTiltVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---- Electrical
        // The latching pushes' rows (C680Pushes): each panel button shows its row and presses as the cockpit push does.
        AddSwitch(v, "C680_BATT_L", "SW_SOV_ELEC_BATT_1", "Left BATT");
        AddSwitch(v, "C680_BATT_R", "SW_SOV_ELEC_BATT_2", "Right BATT");
        AddSelector(v, "C680_STBY_PWR", "XMLVAR_BatterySTBY_SwitchState", "STBY PWR Switch", new[] { "On", "Off", "Test" });
        AddSwitch(v, "C680_AVN_L", "SW_SOV_ELEC_AVN_1", "Left AVN");
        AddSwitch(v, "C680_AVN_R", "SW_SOV_ELEC_AVN_2", "Right AVN");
        AddSwitch(v, "C680_ELEC_L", "SW_SOV_ELEC_ELEC_L", ElecLeft, "Emer", "Norm");
        AddSwitch(v, "C680_ELEC_R", "SW_SOV_ELEC_ELEC_R", ElecRight, "Emer", "Norm");
        AddSwitch(v, "C680_TRU_L", "SW_SOV_ELEC_TRU_1", "Left TRU");
        AddSwitch(v, "C680_TRU_R", "SW_SOV_ELEC_TRU_2", "Right TRU");
        // The switch positions live in B: input events the app cannot read; C680SwitchMirror copies them into these L:vars.
        AddSelector(v, "C680_GEN_L", C680SwitchMirror.GenLeft, "Left GEN Switch", new[] { "On", "Off", "Reset" });
        AddSelector(v, "C680_GEN_R", C680SwitchMirror.GenRight, "Right GEN Switch", new[] { "On", "Off", "Reset" });
        AddButton(v, "C680_EXT_PWR", ExtPwr,"Connects or disconnects external power. Needs the GPU cart placed (Ground Equipment) and its door open.");
        AddSelector(v, "C680_APU_GEN", C680SwitchMirror.ApuGen, "APU GEN Switch", new[] { "On", "Off", "Reset" });
        AddButton(v, "C680_BUS_TIE", BusTie,"The aircraft only answers this button airborne; on the ground the bus tie is automatic.");
        // 1 powers the interior buses (SOV_Logic.xml, the plugin's interior_sw): the checklist's NORM.
        AddSwitch(v, "C680_INTERIOR", "SW_SOV_ELEC_CABIN_PWR", Interior, "Off", "NORM");
        // The push-button lights, as the vendor's MFD plugin sets them (SovereignMfdPlugins.js, both
        // simulators): ELEC n from its ELEC-to-EMER bus connection, BUS TIE from the bus tie connection,
        // INTERIOR from interior power. What the lit legend says is not known from the package, so these
        // read the lamp itself, On (lit) and Off (dark), never a meaning guessed from a variable name: the
        // Fenix's protocol for an unproven light (FNX-7; the default lamp words, SimVarDefinition.StateLitText).
        // Measured 2026-12-04 on 2020: ELEC lit at Norm, dark at EMER.
        AddLamp(v, "C680_ELEC_L_LIGHT", "SW_SOV_ELEC_ELEC_L_EMIS", ElecLeft + LightSuffix, "Off", "On");
        AddLamp(v, "C680_ELEC_R_LIGHT", "SW_SOV_ELEC_ELEC_R_EMIS", ElecRight + LightSuffix, "Off", "On");
        AddLamp(v, "C680_BUS_TIE_LIGHT", "SW_SOV_ELEC_BUS_TIE_EMIS", BusTie + LightSuffix, "Off", "On");
        AddLamp(v, "C680_INTERIOR_LIGHT", "SW_SOV_ELEC_CABIN_PWR_EMIS", Interior + LightSuffix, "Off", "On");
        PairLamp(v, "C680_ELEC_L", "C680_ELEC_L_LIGHT");
        PairLamp(v, "C680_ELEC_R", "C680_ELEC_R_LIGHT");
        PairLamp(v, "C680_INTERIOR", "C680_INTERIOR_LIGHT");
        // BUS TIE is momentary: the button reads its light, and the light's change after a press is
        // the press's read-back, so it stays spoken (as the Fenix's Bus Tie, FNX-7).
        v["C680_BUS_TIE"].StateVariable = "C680_BUS_TIE_LIGHT";
        v["C680_BUS_TIE"].StateLitText = v["C680_BUS_TIE_LIGHT"].ValueDescriptions[1];
        v["C680_BUS_TIE"].StateDarkText = v["C680_BUS_TIE_LIGHT"].ValueDescriptions[0];
        // The CAS posts BUS TIE CLOSED from the same connection (a caution with both sides powered, an advisory on the
        // ground, after a 2 s debounce): while it shows that line, it is the one voice; when it posts nothing (the
        // connection flapping faster than its debounce), the light speaks ([C680-47]).
        SaidByCas(v, "C680_BUS_TIE_LIGHT", "BUS TIE CLOSED");
        AddSelector(v, "C680_EMER_LTS", "SW_SOV_SAFETY_LIGHTS_POSITION", "EMER LTS Switch", new[] { "Arm", "On", "Off" });
        // Whether the cabin emergency lights are on: SOV_Logic.xml's EMER_LIGHTS sets it from the switch, and while
        // armed from the ELEC and EMER buses losing power, PAX SAFETY or a 5 g load. Not paired with the switch: the
        // switch has three positions and the lights two, and whether they came on is the system's answer, not the pick.
        // Its row is on the Emergency Lights and Passenger Signs panel, beside the switch.
        AddLamp(v, "C680_EMER_LTS_ON", "SW_SOV_SAFETY_LIGHTS_ON", "Emergency Lights", "Off", "On");
        AddSwitch(v, "C680_CABIN_INTERNET", C680SwitchMirror.CabinInternet, "Cabin Internet");
        AddSimReadout(v, "C680_BATT_L_V", "ELECTRICAL BATTERY VOLTAGE:1", "Left Battery Volts", "volts", "F1");
        AddSimReadout(v, "C680_BATT_R_V", "ELECTRICAL BATTERY VOLTAGE:2", "Right Battery Volts", "volts", "F1");
        AddSimReadout(v, "C680_GEN_L_V", "ELECTRICAL GENERATOR VOLTAGE:1", "Left Generator Volts", "volts", "F1");
        AddSimReadout(v, "C680_GEN_R_V", "ELECTRICAL GENERATOR VOLTAGE:2", "Right Generator Volts", "volts", "F1");
        AddSimReadout(v, "C680_GEN_L_A", "ELECTRICAL GENERATOR AMPS:1", "Left Generator Amps", "amperes", "F0");
        AddSimReadout(v, "C680_GEN_R_A", "ELECTRICAL GENERATOR AMPS:2", "Right Generator Amps", "amperes", "F0");
        AddFlag(v, "C680_GEN_L_ON", "LINE CONNECTION ON:409", "Left Generator", "Off line", "On line", simvar: true);
        AddFlag(v, "C680_GEN_R_ON", "LINE CONNECTION ON:86", "Right Generator", "Off line", "On line", simvar: true);
        AddFlag(v, "C680_EXT_PWR_ON", "LINE CONNECTION ON:637", "External Power", "Disconnected", "Connected", simvar: true);
        AddReadout(v, "C680_EXT_PWR_V", "SW_SOV_EXT_POWER_VOLTS", "External Power Volts", "number", "F1");
        // The EXT PWR button's AVAIL legend: the plugin's flag (GPU placed, door and latch open, on the ground and
        // stopped) while external power is not connected, as the model lights it; the switch mirror copies it, because
        // on MSFS 2024 the raw flag stays 1 with the GPU on line ([C680-3], C680SwitchMirror.ExtAvail).
        AddLamp(v, "C680_EXT_PWR_AVAIL", C680SwitchMirror.ExtAvail, ExtPwr + " AVAIL" + LightSuffix, "Out", "Lit");
        // The EXT PWR button's ON legend, copied by the switch mirror from the running simulator's own flag
        // (C680ElectricalSources.ExtPowerConnectedLVar); the External Power row reads the bus line on 2024.
        AddLamp(v, "C680_EXT_PWR_LIGHT", C680SwitchMirror.ExtConnected, "External Power", "Disconnected", "Connected");
        AddFlag(v, "C680_BUS_TIE_CONN", "LINE CONNECTION ON:473", "Bus Tie", "Open", "Closed", simvar: true);
        AddFlag(v, "C680_AVN_POWER", "SW_SOV_AVIONICS_POWER_ACTIVE", "Avionics Power", "Off", "Active");
        AddLamp(v, "C680_STBY_LED_G", "STBY_PWR_LED_GREEN", "Standby Power Green LED", "Off", "On");
        AddLamp(v, "C680_STBY_LED_A", "STBY_PWR_LED_AMBER", "Standby Power Amber LED", "Off", "On");
        AddSimReadout(v, "C680_APU_V", "ELECTRICAL GENERATOR VOLTAGE:3", "APU Generator Volts", "volts", "F1");
        AddSimReadout(v, "C680_APU_A", "ELECTRICAL GENERATOR AMPS:3", "APU Generator Amps", "amperes", "F0");

        // ---- APU
        AddSelector(v, "C680_APU_KNOB", "XMLVAR_APU_StarterKnob_Pos", "APU Knob", new[] { "Off", "On", "Start" });
        AddSwitch(v, "C680_APU_BLEED", "SW_SOV_APU_BLEED", "APU BLEED AIR");
        AddSwitch(v, "C680_MAX_COOL", "SW_SOV_MAX_COOL", "MAX COOL");
        AddSimReadout(v, "C680_APU_RPM", "APU PCT RPM", "APU RPM Percent", "percent", "F0");
        AddFlag(v, "C680_APU_GEN_ON", "LINE CONNECTION ON:639", "APU Generator", "Off line", "On line", simvar: true);
        AddFlag(v, "C680_APU_FIRE", "SW_SOV_APU_FIRE_LIGHT", "APU FIRE Light", "Out", "Lit");
        // No APU bleed valve row: the valve's state is plugin-internal (a GSD pin the CAS reads for APU BLD VALVE OPEN /
        // CLOSED), and L:ELECTRICAL_APU_Bleed is only an enum entry in the plugin, never written (it read Closed with the
        // valve open, 2026-12-06). The CAS line is the valve's voice; the APU BLEED AIR push button shows the switch.

        // ---- Engine Start
        AddButton(v, "C680_STARTER_L", "Left ENGINE STARTER", "Cranks the left engine; at 9 percent N2 press the left RUN/STOP to Run. The starter drops out itself.");
        AddButton(v, "C680_STARTER_R", "Right ENGINE STARTER", "Cranks the right engine; at 9 percent N2 press the right RUN/STOP to Run. The starter drops out itself.");
        AddButton(v, "C680_STARTER_DISENG", "STARTER DISENG");
        // RUN/STOP is the plugin's run input (its getEngineSimVars 'run'), in both simulators. Never the mixture lever:
        // on MSFS 2024 a cold and dark load left it at 100 with the run input at 0, so a start that trusted it skipped
        // the RUN press and the engine cranked without lighting (measured 2026-12-23, package 1.0.7). MSFS 2020 reads
        // the same input on its own subscription (C680_RUN_L_FS2020, below).
        AddSelector(v, "C680_RUN_L", "SW_SOV_ENGINE_RUN:1", "Left RUN/STOP", new[] { "Stop", "Run" });
        AddSelector(v, "C680_RUN_R", "SW_SOV_ENGINE_RUN:2", "Right RUN/STOP", new[] { "Stop", "Run" });
        AddButton(v, "C680_FADEC_RESET_L", "Left FADEC RESET");
        AddButton(v, "C680_FADEC_RESET_R", "Right FADEC RESET");
        // The FADEC RESET fault lights (SOV_Logic.xml FADEC_RESET_L/R SEQ1 emissive), which the plugin sets when a
        // FADEC fails; the CAS has no FADEC message, so these speak.
        AddLamp(v, "C680_FADEC_RESET_L_LIGHT", "FADEC_EXT_RESET_L", "Left FADEC RESET Light", "Out", "Lit");
        AddLamp(v, "C680_FADEC_RESET_R_LIGHT", "FADEC_EXT_RESET_R", "Right FADEC RESET Light", "Out", "Lit");
        AddSwitch(v, "C680_TR_STOW_L", "SW_SOV_TR_EMER_STOW_L", "Left T/R EMER STOW");
        AddSwitch(v, "C680_TR_STOW_R", "SW_SOV_TR_EMER_STOW_R", "Right T/R EMER STOW");
        // Each STARTER button's light is its engine's starter (SOV_Subtemplates.xml,
        // SW_SOV_ENGINE_Push_Starter_Template), and STARTER DISENG lights while either runs (SOV_Logic.xml,
        // SW_ENGINE_Push_Starter_Disengage_1_SEQ1). These two speak, which says the DISENG light too.
        AddLamp(v, "C680_STARTER_L_ON", "GENERAL ENG STARTER:1", "Left Starter", "Off", "Cranking", simvar: true);
        AddLamp(v, "C680_STARTER_R_ON", "GENERAL ENG STARTER:2", "Right Starter", "Off", "Cranking", simvar: true);
        AddFlag(v, "C680_COMB_L", "GENERAL ENG COMBUSTION:1", "Left Engine", "Not running", "Running", simvar: true);
        AddFlag(v, "C680_COMB_R", "GENERAL ENG COMBUSTION:2", "Right Engine", "Not running", "Running", simvar: true);
        // N1, N2 and ITT as the MFD engine strip draws them: its gauges take the EIS bus topics n1_n, n2_n and itt_n,
        // which the G3000's EISPublisher (msfssdk.js) publishes from the CORRECTED N1 and N2 and from TURB ENG ITT.
        // The uncorrected N1 read 92 at FL430 while the strip showed 101.0 (2026-12-16).
        AddSimReadout(v, "C680_N1_L", DisplayedN1(1), "Left N1", "percent", "F1");
        AddSimReadout(v, "C680_N1_R", DisplayedN1(2), "Right N1", "percent", "F1");
        AddSimReadout(v, "C680_N2_L", DisplayedN2(1), "Left N2", "percent", "F1");
        AddSimReadout(v, "C680_N2_R", DisplayedN2(2), "Right N2", "percent", "F1");
        AddSimReadout(v, "C680_ITT_L", DisplayedItt(1), "Left ITT", "celsius", "F0");
        AddSimReadout(v, "C680_ITT_R", DisplayedItt(2), "Right ITT", "celsius", "F0");
        AddSimReadout(v, "C680_FF_L", "TURB ENG FUEL FLOW PPH:1", "Left Fuel Flow", "pounds per hour", "F0");
        AddSimReadout(v, "C680_FF_R", "TURB ENG FUEL FLOW PPH:2", "Right Fuel Flow", "pounds per hour", "F0");
        AddSimReadout(v, "C680_OIL_P_L", "GENERAL ENG OIL PRESSURE:1", "Left Oil Pressure", "psi", "F0");
        AddSimReadout(v, "C680_OIL_P_R", "GENERAL ENG OIL PRESSURE:2", "Right Oil Pressure", "psi", "F0");
        AddSimReadout(v, "C680_OIL_T_L", "GENERAL ENG OIL TEMPERATURE:1", "Left Oil Temperature", "celsius", "F0");
        AddSimReadout(v, "C680_OIL_T_R", "GENERAL ENG OIL TEMPERATURE:2", "Right Oil Temperature", "celsius", "F0");
        AddReadout(v, "C680_FADEC_TGT_L", "FADEC_TGT_N1_1", "Left FADEC Target N1", "number", "F3");
        AddReadout(v, "C680_FADEC_TGT_R", "FADEC_TGT_N1_2", "Right FADEC Target N1", "number", "F3");
        AddReadout(v, "C680_FADEC_MAX_L", "FADEC_MAX_N1_1", "Left FADEC Max N1", "number", "F3");
        AddReadout(v, "C680_FADEC_MAX_R", "FADEC_MAX_N1_2", "Right FADEC Max N1", "number", "F3");
        AddFlag(v, "C680_ENG_RUN_L", "SW_SOV_ENGINE_RUN:1", "Left Engine Run Logic", "Stopped", "Run");
        AddFlag(v, "C680_ENG_RUN_R", "SW_SOV_ENGINE_RUN:2", "Right Engine Run Logic", "Stopped", "Run");

        // ---- Anti-Ice
        AddSwitch(v, "C680_PITOT_L", "SW_SOV_AI_PITOT_L", "Left PITOT/STATIC");
        AddSwitch(v, "C680_PITOT_R", "SW_SOV_AI_PITOT_R", "Right PITOT/STATIC");
        AddSwitch(v, "C680_AI_ENG_L", "SW_SOV_AI_ENG_STAB_L", "Left ENG/STAB Anti-Ice");
        AddSwitch(v, "C680_AI_ENG_R", "SW_SOV_AI_ENG_STAB_R", "Right ENG/STAB Anti-Ice");
        AddSwitch(v, "C680_AI_WING_L", "SW_SOV_AI_WING_L", "Left WING Anti-Ice");
        AddSwitch(v, "C680_AI_WING_R", "SW_SOV_AI_WING_R", "Right WING Anti-Ice");
        AddSwitch(v, "C680_WING_XFLOW", "SW_SOV_WING_XFLOW", "WING XFLOW");
        AddSwitch(v, "C680_WS_FAN", "SW_SOV_AI_WS_FAN", "Windshield Fan");
        AddFlag(v, "C680_PITOT_HEAT_L", "PITOT HEAT SWITCH:1", "Left Pitot Heat", "Off", "On", simvar: true);
        AddFlag(v, "C680_PITOT_HEAT_R", "PITOT HEAT SWITCH:2", "Right Pitot Heat", "Off", "On", simvar: true);
        AddFlag(v, "C680_ENG_AI_L", "ENG ANTI ICE:1", "Left Engine Anti-Ice", "Off", "On", simvar: true);
        AddFlag(v, "C680_ENG_AI_R", "ENG ANTI ICE:2", "Right Engine Anti-Ice", "Off", "On", simvar: true);
        AddFlag(v, "C680_STRUCT_AI", "STRUCTURAL DEICE SWITCH", "Wing Anti-Ice System", "Off", "On", simvar: true);
        AddFlag(v, "C680_AI_BOOST_L", "SW_SOV_AI_N1_BOOST_1", "Left Anti-Ice N1 Boost", "Off", "On");
        AddFlag(v, "C680_AI_BOOST_R", "SW_SOV_AI_N1_BOOST_2", "Right Anti-Ice N1 Boost", "Off", "On");
        AddSimReadout(v, "C680_OAT", "AMBIENT TEMPERATURE", "Outside Air Temperature", "celsius", "F0");

        // ---- Exterior Lights
        AddSwitch(v, "C680_LDG_L", "SW_SOV_LIGHTS_LANDING_1", "Left LDG Light");
        AddSwitch(v, "C680_LDG_R", "SW_SOV_LIGHTS_LANDING_2", "Right LDG Light");
        AddSwitch(v, "C680_TAXI", "SW_SOV_LIGHTS_TAXI", "TAXI Light");
        AddSwitch(v, "C680_RECOG", "SW_SOV_LIGHTS_RECOG", "RECOG Light");
        AddSwitch(v, "C680_PULSE", "SW_SOV_LIGHTS_PULSE", "PULSE Light");
        AddSwitch(v, "C680_ANTI_COLL", "SW_SOV_LIGHTS_STROBE", "ANTI COLL Light");
        AddSwitch(v, "C680_WING_LT", "SW_SOV_LIGHTS_WING", "WING Inspection Light");
        // The plugin names SW_SOV_LIGHTS_LOGO tail_flood_sw; SW_SOV_LIGHTS_FLOOD_ON holds no write.
        AddSwitch(v, "C680_TAIL_FLOOD", "SW_SOV_LIGHTS_LOGO", "TAIL FLOOD Light");
        // No cockpit switch: navigation and beacon lights are set on the MFD touchscreen's Exterior Lights page.
        AddFlag(v, "C680_NAV_LT", "LIGHT NAV", "Navigation Lights", "Off", "On", simvar: true);
        AddFlag(v, "C680_BEACON", "LIGHT BEACON", "Beacon", "Off", "On", simvar: true);
        // The landing-light FIXTURES, which the C680 lights for three things (SovereignMfdPlugins.js landingFixtureMode):
        // Landing with either LDG switch on, else Recog with RECOG (both at 25 %), else Pulse with PULSE; so LIGHT LANDING
        // reads On with RECOG alone (checked 2026-12-06), and the row is named for what it reads, not the LDG switches.
        AddFlag(v, "C680_LDG_STATE", "LIGHT LANDING", "Landing Light Fixtures", "Off", "On", simvar: true);
        AddFlag(v, "C680_TAXI_STATE", "LIGHT TAXI", "Taxi Light", "Off", "On", simvar: true);
        AddFlag(v, "C680_STROBE_STATE", "LIGHT STROBE", "Anti-Collision Lights", "Off", "On", simvar: true);

        // ---- Interior Lighting (knobs 0-100; the WT backlights are what the screens read)
        AddKnob(v, "C680_KNOB_PANEL", "LIGHTING_Knob_Panel_raw", "Panel Backlight");
        AddKnob(v, "C680_KNOB_FLOOD", "LIGHTING_Knob_Flood", "Flood Light");
        AddKnob(v, "C680_KNOB_AUX", "LIGHTING_Knob_Aux_raw", "Auxiliary Backlight");
        AddKnob(v, "C680_KNOB_MAP_L", "LIGHTING_Knob_Map_1", "Left Map Light");
        AddKnob(v, "C680_KNOB_MAP_R", "LIGHTING_Knob_Map_2", "Right Map Light");
        AddKnob(v, "C680_KNOB_CKPT_L", "Cockpit_Light_L", "Left Cockpit Light");
        AddKnob(v, "C680_KNOB_CKPT_R", "Cockpit_Light_R", "Right Cockpit Light");
        AddKnob(v, "C680_KNOB_PFD_L", "WTG3000_Pfd_Backlight:1", "Left PFD Backlight");
        AddKnob(v, "C680_KNOB_PFD_R", "WTG3000_Pfd_Backlight:2", "Right PFD Backlight");
        AddKnob(v, "C680_KNOB_MFD", "WTG3000_Mfd_Backlight:1", "MFD Backlight");
        AddKnob(v, "C680_KNOB_GTC_L", "WTG3000_Gtc_Backlight:1", "Left PFD Touchscreen Backlight");
        AddKnob(v, "C680_KNOB_GTC_MFD", "WTG3000_Gtc_Backlight:2", "MFD Touchscreens Backlight");
        AddKnob(v, "C680_KNOB_GTC_R", "WTG3000_Gtc_Backlight:4", "Right PFD Touchscreen Backlight");
        AddSwitch(v, "C680_LIGHT_ENTRY", "SW_SOV_LIGHT_ENTRY", "Entry Light");

        // The APU's speed where it comes to rest (100 at the end of a start, 0 after a shutdown) ([C680-45]).
        Settle(v, "C680_APU_RPM");
        // MSFS 2024's generators on line speak (on 2020 the GEN controls already show and speak the line). The stock
        // LINE CONNECTION ON is unknown to 2020, so each streams on its own subscription ([C680-38]).
        foreach (var k in new[] { "C680_GEN_L_ON", "C680_GEN_R_ON", "C680_APU_GEN_ON" })
        {
            Speak(v, k);
            v[k].ExcludeFromBatch = true;
        }

        foreach (var k in new[] { "C680_EXT_PWR_ON", "C680_COMB_L", "C680_COMB_R",
            "C680_N1_L", "C680_N1_R", "C680_N2_L", "C680_N2_R", "C680_ITT_L", "C680_ITT_R", "C680_FF_L", "C680_FF_R",
            "C680_OIL_P_L", "C680_OIL_P_R", "C680_OIL_T_L", "C680_OIL_T_R", "C680_AVN_POWER" })
            Cache(v, k);

        // MSFS 2020 does not know LINE CONNECTION ON (NAME_UNRECOGNIZED, measured 2026-12-03 on the
        // 2020 package 1.0.7): in the shared batch the sim drops it and every later batched value
        // reads its neighbour's (this row read the max gross weight, SIM ON GROUND read 0 at a gate).
        // Its own subscription fails alone and shifts nothing.
        v["C680_EXT_PWR_ON"].ExcludeFromBatch = true;

        // Presses another row's change confirms ([C680-25]); BUS TIE reads its own light (StateVariable).
        ConfirmedBy(v, "C680_EXT_PWR", "C680_EXT_PWR_LIGHT");
        ConfirmedBy(v, "C680_STARTER_L", "C680_STARTER_L_ON");
        ConfirmedBy(v, "C680_STARTER_R", "C680_STARTER_R_ON");
        // A running starter's light goes out: the right one's while it cranks, else the left one's (with neither
        // cranking nothing moves, and the press says "pressed" once its wait is over).
        ConfirmedBy(v, "C680_STARTER_DISENG", "C680_STARTER_L_ON", "C680_STARTER_R_ON", "C680_STARTER_R_ON");

        // Buttons whose cockpit logic gives them a light show it in their label ("Left ENGINE STARTER: Cranking"):
        // EXT PWR its connected legend (SOV_Logic.xml ELECTRICAL_Switch_ExternalPower_1 SEQ1, SW_SOV_EXT_GEN_CONN), each
        // STARTER its engine's starter and STARTER DISENG either (the sources above), FADEC RESET its fault light.
        ShowsState(v, "C680_EXT_PWR", "C680_EXT_PWR_LIGHT");
        ShowsState(v, "C680_STARTER_L", "C680_STARTER_L_ON");
        ShowsState(v, "C680_STARTER_R", "C680_STARTER_R_ON");
        ShowsState(v, "C680_STARTER_DISENG", new[] { "C680_STARTER_L_ON", "C680_STARTER_R_ON" }, x => LightWords(x[0] >= 0.5 || x[1] >= 0.5));
        ShowsState(v, "C680_FADEC_RESET_L", "C680_FADEC_RESET_L_LIGHT");
        ShowsState(v, "C680_FADEC_RESET_R", "C680_FADEC_RESET_R_LIGHT");

        // The presses whose new label says what their light would say next: the light is marked for the press (CORE-7,
        // ReaderReadsPress). EXT PWR connects or disconnects; a STARTER cranks from Off (pressed while cranking, the
        // result is not known); a FADEC RESET puts its lit fault light out when the reset takes. STARTER DISENG is not:
        // its label is both starters, its read-back each starter's own line.
        ReaderReadsPress(v, "C680_EXT_PWR", on => on >= 0.5 ? 0 : 1);
        ReaderReadsPress(v, "C680_STARTER_L", cranking => cranking >= 0.5 ? null : 1);
        ReaderReadsPress(v, "C680_STARTER_R", cranking => cranking >= 0.5 ? null : 1);
        ReaderReadsPress(v, "C680_FADEC_RESET_L", lit => lit >= 0.5 ? 0 : null);
        ReaderReadsPress(v, "C680_FADEC_RESET_R", lit => lit >= 0.5 ? 0 : null);

        AddFs2020ElectricalVariables(v);
        return v;
    }

    /// <summary>
    /// The MSFS 2020 sources of the electrical rows (which row shows where: <see cref="C680ElectricalSources"/>).
    /// MEASURED 2026-12-03 on MSFS 2020, package 1.0.7, at the gate on batteries and the APU generator,
    /// engines off: each name registered alone and read once. The APU generator read 28.49 V and
    /// 119 A (alternator 3, rated 28.49 V in systems.cfg) and its connection 1; both engine generators
    /// 0 V, 0 A and connection 0; external power (no GPU) connection 0; the bus tie 1; the six buses below
    /// 28.49 V each, the unfed L and R GEN buses (8, 9) 0 V. These are the sources the vendor's MFD reads on 2020 (SovereignMfdPlugins.js), and
    /// the connections are its SOV_Logic.xml mirrors of BUS CONNECTION ON. All are on-request readouts,
    /// so none sits in the shared batch.
    /// </summary>
    private static void AddFs2020ElectricalVariables(Dictionary<string, SimVarDefinition> v)
    {
        static string K(string key) => C680ElectricalSources.Fs2020Key(key);
        AddSimReadout(v, K("C680_GEN_L_V"), "ELECTRICAL GENALT BUS VOLTAGE:1", "Left Generator Volts", "volts", "F1");
        AddSimReadout(v, K("C680_GEN_R_V"), "ELECTRICAL GENALT BUS VOLTAGE:2", "Right Generator Volts", "volts", "F1");
        AddSimReadout(v, K("C680_GEN_L_A"), "ELECTRICAL GENALT BUS AMPS:1", "Left Generator Amps", "amperes", "F0");
        AddSimReadout(v, K("C680_GEN_R_A"), "ELECTRICAL GENALT BUS AMPS:2", "Right Generator Amps", "amperes", "F0");
        AddSimReadout(v, K("C680_APU_V"), "ELECTRICAL GENALT BUS VOLTAGE:3", "APU Generator Volts", "volts", "F1");
        AddSimReadout(v, K("C680_APU_A"), "ELECTRICAL GENALT BUS AMPS:3", "APU Generator Amps", "amperes", "F0");
        // Each generator's bus to the bus it feeds: L GEN 8 → L ELEC 6, R GEN 9 → R ELEC 7, APU 22 → L EMER 12,
        // EXT 18 → R EMER 13; the bus tie is R EMER 13 → L EMER 12.
        AddFlag(v, K("C680_GEN_L_ON"), "SW_SOV_L_ELEC_BUS_TO_GEN", "Left Generator", "Off line", "On line");
        AddFlag(v, K("C680_GEN_R_ON"), "SW_SOV_R_ELEC_BUS_TO_R_GEN_CONN", "Right Generator", "Off line", "On line");
        AddFlag(v, K("C680_APU_GEN_ON"), "SW_SOV_APU_GEN_CONN", "APU Generator", "Off line", "On line");
        AddFlag(v, K("C680_EXT_PWR_ON"), "SW_SOV_EXT_GEN_CONN", "External Power", "Disconnected", "Connected");
        AddFlag(v, K("C680_BUS_TIE_CONN"), "SW_SOV_BUS_TIE_CONN", "Bus Tie", "Open", "Closed");
        // The MFD's battery volts: the battery's bus while it is connected (28.49 V with the APU generator on line, measured
        // 2026-12-14), where the stock ELECTRICAL BATTERY VOLTAGE:n read the cell curve (20.4 / 21.4 V, capped at 25).
        AddReadout(v, K("C680_BATT_L_V"), "SW_SOV_ELECTRICAL_BATT_L_VOLTS", "Left Battery Volts", "number", "F1");
        AddReadout(v, K("C680_BATT_R_V"), "SW_SOV_ELECTRICAL_BATT_R_VOLTS", "Right Battery Volts", "number", "F1");
        // The MFD's battery amps (positive charging); the stock ELECTRICAL BATTERY LOAD:n read one shared -126.94 A for batteries 1, 2 and 4.
        AddReadout(v, "C680_BATT_L_A_FS2020", "SW_SOV_ELECTRICAL_BATT_L_AMPS", "Left Battery Amps", "number", "F0");
        AddReadout(v, "C680_BATT_R_A_FS2020", "SW_SOV_ELECTRICAL_BATT_R_AMPS", "Right Battery Amps", "number", "F0");
        // Bus numbers are systems.cfg's [ELECTRICAL] bus.n (its #Name comments).
        AddSimReadout(v, "C680_BUS_L_ELEC_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:6", "Left ELEC Bus Volts", "volts", "F1");
        AddSimReadout(v, "C680_BUS_R_ELEC_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:7", "Right ELEC Bus Volts", "volts", "F1");
        AddSimReadout(v, "C680_BUS_L_EMER_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:12", "Left EMER Bus Volts", "volts", "F1");
        AddSimReadout(v, "C680_BUS_R_EMER_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:13", "Right EMER Bus Volts", "volts", "F1");
        AddSimReadout(v, "C680_BUS_L_AVN_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:1", "Left AVN Bus Volts", "volts", "F1");
        AddSimReadout(v, "C680_BUS_R_AVN_V_FS2020", "ELECTRICAL MAIN BUS VOLTAGE:4", "Right AVN Bus Volts", "volts", "F1");
        // What STBY PWR switches (Asobo's STBY battery template, ID 3; measured 2026-12-05): On closes battery 3, Off and Test open it.
        AddFlag(v, "C680_STBY_BATT_FS2020", "ELECTRICAL MASTER BATTERY:3", "Standby Battery", "Off", "On", simvar: true);

        // The 2020 controls of C680ElectricalSources.Switches (measured 2026-12-05). Each streams on its own
        // subscription, off the shared batch ([C680-38]); the other simulator's one stays hidden and silent.
        // RUN/STOP: the plugin's run input, which the ignition set drives; the mixture stays 100 at Stop on 2020.
        // Named apart from the 2024 row ([VAR-1] holds over a panel's whole list, hidden rows included).
        AddSelector(v, K("C680_RUN_L"), "SW_SOV_ENGINE_RUN:1", "Left RUN/STOP", new[] { "Stop", "Run" });
        AddSelector(v, K("C680_RUN_R"), "SW_SOV_ENGINE_RUN:2", "Right RUN/STOP", new[] { "Stop", "Run" });
        // GEN and APU GEN: no switch position is readable on 2020, so the control shows the line and says so.
        // A pick switches the generator on or off; the aircraft decides whether it goes on line.
        AddSelector(v, K("C680_GEN_L"), "SW_SOV_L_ELEC_BUS_TO_GEN", "Left GEN Switch, line state", LineWords);
        AddSelector(v, K("C680_GEN_R"), "SW_SOV_R_ELEC_BUS_TO_R_GEN_CONN", "Right GEN Switch, line state", LineWords);
        AddSelector(v, K("C680_APU_GEN"), "SW_SOV_APU_GEN_CONN", "APU GEN Switch, line state", LineWords);
        foreach (var row in C680ElectricalSources.Switches) v[row.Fs2020!].ExcludeFromBatch = true;
    }

    private static readonly string[] LineWords = { "Off line", "On line" };

    // A push button and its light are named from one constant ([VAR-1]'s pair rule). Every push, momentary or latching,
    // is a WinForms button, whose role the screen reader says, so its name is the constant alone.
    private const string LightSuffix = " Light";
    private const string ElecLeft = "Left ELEC";
    private const string ElecRight = "Right ELEC";
    private const string BusTie = "BUS TIE";
    private const string ExtPwr = "EXT PWR";
    private const string Interior = "INTERIOR";

    // The Electrical and APU status rows differ by simulator: C680ElectricalSources.Electrical / .Apu.

    // The panel's writes, the plain switches' among them (C680Commands.PlainLVarKeys), are built in C680Commands ([C680-1]).

}
