using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The variables of the GMC 7200 autopilot controller, the master warning / caution and fire
/// pushes, and the GH-3900 standby instrument's menu (each control's panel is in the .Panels.cs partial). Measured 2026-09-10 (docs/citation680-variables.md):
/// the autopilot is the stock G3000 autopilot on stock K: events; the vendor plugin INTERCEPTS
/// AUTOPILOT_OFF and the AUTO_THROTTLE_* keys and owns the yoke AP DISC buttons through their
/// _Pressed L:vars; VNAV is the Working Title H:AS1000_VNAV_TOGGLE; the autothrottle status is
/// the plugin's own L:SW_SOV_Autothrottle_Status (0 Off, 1 Disconnected, 2 Armed, 3 On).
/// Not exposed, and why: the bank limit (neither AP_MAX_BANK_SET nor _INC moved the stock bank
/// id and the GMC lamp is not published). The IAS/Mach units ARE (Speed Units, as the Fenix's
/// SPD/MACH): AP_MANAGED_SPEED_IN_MACH_ON / _OFF took in flight and on the ground (2026-12-10); a press
/// that does not take says so.
/// </summary>
public partial class SkywardC680Definition
{
    private static Dictionary<string, SimVarDefinition> BuildGlareshieldVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---- Autopilot and Flight Director (GMC 7200)
        // Every GMC button is a push (C680Pushes): these rows are the state its panel button shows, and what the First
        // Officer, the hotkeys and Ctrl+M use. "On" as the owner words it (2026-12-15: "AP: on").
        AddSimSwitch(v, "C680_AP_MASTER", "AUTOPILOT MASTER", "AP");
        AddSimSwitch(v, "C680_AP_YD", "AUTOPILOT YAW DAMPER", "YD");
        AddSimSwitch(v, "C680_AP_FD_L", "AUTOPILOT FLIGHT DIRECTOR ACTIVE:1", "Left FD");
        AddSimSwitch(v, "C680_AP_FD_R", "AUTOPILOT FLIGHT DIRECTOR ACTIVE:2", "Right FD");
        // The mode buttons read what the WT G3000 autopilot itself writes (WT G3000 1.2.3 source, 2026-12-05): its
        // directors set HEADING LOCK (HDG, also TRK), BACKCOURSE HOLD (BC armed or active), ALTITUDE LOCK (ALT hold AND
        // the ALTS/ALTV capture), VERTICAL HOLD (VS, FPA) and FLIGHT LEVEL CHANGE (FLC); the Garmin layer writes the NAV
        // and APR buttons' own meaning, mode on whether armed or active (L:WTAP_Garmin_Nav_Mode_On / _Approach_Mode_On);
        // NAV1 LOCK is also on for an approach's LOC, and APPROACH HOLD / APPROACH ARM are never written. Armed versus
        // active, and every mode by its PFD name, is the FMA's (C680FmaMonitor).
        AddSimSwitch(v, "C680_AP_HDG", "AUTOPILOT HEADING LOCK", "HDG");
        AddSwitch(v, "C680_AP_NAV", "WTAP_Garmin_Nav_Mode_On", "NAV");
        AddSwitch(v, "C680_AP_APR", "WTAP_Garmin_Approach_Mode_On", "APR");
        AddSimSwitch(v, "C680_AP_BC", "AUTOPILOT BACKCOURSE HOLD", "BC");
        AddSimSwitch(v, "C680_AP_ALT", "AUTOPILOT ALTITUDE LOCK", "ALT", "Off", "Holding or capturing");
        AddSimSwitch(v, "C680_AP_VS", "AUTOPILOT VERTICAL HOLD", "VS");
        AddSimSwitch(v, "C680_AP_FLC", "AUTOPILOT FLIGHT LEVEL CHANGE", "FLC");
        AddButton(v, "C680_AP_VNAV", "VNAV", "Turns VNAV on or off; the armed vertical mode reads on the PFD flight mode annunciator.");
        // The VNAV manager's own state (VNavState): Disabled, Enabled_Inactive (VNAV off, as after power-up), Enabled_Active (on).
        AddStateReadout(v, "C680_AP_VNAV_STATE", "WTAP_VNav_State", "VNAV",
            new Dictionary<double, string> { [0] = "Disabled", [1] = "Off", [2] = "On" });
        Speak(v, "C680_AP_VNAV_STATE");
        foreach (var mode in new[] { "C680_AP_HDG", "C680_AP_NAV", "C680_AP_APR", "C680_AP_BC", "C680_AP_ALT", "C680_AP_VS", "C680_AP_FLC", "C680_AP_VNAV_STATE" })
            FmaModeRow(v, mode);   // the FMA line speaks these modes while it reads ([C680-20], CORE-7)
        AddButton(v, "C680_AT_ARM", "AT", "Arms the autothrottle, or disconnects it when it is armed or on.");
        AddButton(v, "C680_AT_DISC", "AT Disconnect (throttle)");
        AddSwitch(v, "C680_XFR", "XMLVAR_PushXFR", "XFR", "Left side", "Right side");
        AddButton(v, "C680_CRS1_DEC", "Left COURSE Knob, one degree left");
        AddButton(v, "C680_CRS1_INC", "Left COURSE Knob, one degree right");
        AddButton(v, "C680_CRS1_SYNC", "Left COURSE Knob Push (sync)");
        AddButton(v, "C680_CRS2_DEC", "Right COURSE Knob, one degree left");
        AddButton(v, "C680_CRS2_INC", "Right COURSE Knob, one degree right");
        AddButton(v, "C680_CRS2_SYNC", "Right COURSE Knob Push (sync)");
        AddReadout(v, "C680_CRS1", C680SwitchMirror.Course1, "Left PFD Course", "number", "000");
        AddReadout(v, "C680_CRS2", C680SwitchMirror.Course2, "Right PFD Course", "number", "000");
        // The course speaks once it settles, whoever moved it (the knob, SYNC, the G3000 for a LOC approach) ([C680-45]).
        Settle(v, "C680_CRS1");
        Settle(v, "C680_CRS2");
        AddTyped(v, "C680_AP_ALT_SET", "Altitude Preselect", "feet", currentKey: "C680_AP_ALT_SEL");
        AddTyped(v, "C680_AP_HDG_SET", "Heading Bug", "degrees", currentKey: "C680_AP_HDG_BUG");
        AddTyped(v, "C680_AP_VS_SET", "Vertical Speed Target", "feet per minute", currentKey: "C680_AP_VS_TGT");
        AddTyped(v, "C680_AP_SPD_SET", "Speed Target", "knots or Mach", currentKey: "C680_AP_SPD_TGT");
        AddButton(v, "C680_TOGA", "TO/GA");
        AddButton(v, "C680_AP_DISC", "AP Disconnect (yoke)");
        AddSwitch(v, "C680_CWS", "SW_SOV_AUTOPILOT_CVS", "CWS (yoke)", "Off", "On");
        AddSimReadout(v, "C680_AP_ALT_SEL", "AUTOPILOT ALTITUDE LOCK VAR", "Altitude Preselect", "feet", "F0");
        AddSimReadout(v, "C680_AP_HDG_BUG", "AUTOPILOT HEADING LOCK DIR", "Heading Bug", "degrees", "000");
        AddSimReadout(v, "C680_AP_VS_TGT", "AUTOPILOT VERTICAL HOLD VAR", "Vertical Speed Target", "feet per minute", "F0");
        AddSimReadout(v, "C680_AP_SPD_TGT", "AUTOPILOT AIRSPEED HOLD VAR", "Speed Target", "knots", "F0");
        AddSimReadout(v, "C680_AP_MACH_TGT", "AUTOPILOT MACH HOLD VAR", "Mach Target", "number", "F2");
        AddFlag(v, SpeedUnitsRowKey, "AUTOPILOT MANAGED SPEED IN MACH", "Speed Units", "Knots", "Mach", simvar: true);
        AddSwitch(v, "C680_AP_SPD_MANUAL", "XMLVAR_SpeedIsManuallySet", "Speed Source", "FMS", "Manual");
        AddButton(v, SpeedUnitsKey, "Speed Units (knots or Mach)",
            "Changes the speed units between knots and Mach, on the ground or in flight. The Speed Units row says the change.");
        // The vendor's own autothrottle state (STATUS_SIMVAR_ENUM_MAP in SovereignMfdPlugins.js); it SPEAKS, so the
        // autothrottle going on and off is heard. Its modes are the FMA's.
        AddStateReadout(v, "C680_AT_STATUS", "SW_SOV_Autothrottle_Status", "Autothrottle",
            new Dictionary<double, string> { [0] = "Off", [1] = "Disconnected", [2] = "Armed", [3] = "On" });
        Speak(v, "C680_AT_STATUS");
        // The GS and GP directors write both (msfssdk APGSDirector / APGPDirector): armed, then active once captured.
        AddFlag(v, "C680_AP_GS_ARMED", "AUTOPILOT GLIDESLOPE ARM", "Glideslope or Glidepath", "Not armed", "Armed", simvar: true);
        AddFlag(v, "C680_AP_GS", "AUTOPILOT GLIDESLOPE ACTIVE", "Glideslope or Glidepath Capture", "Not captured", "Captured", simvar: true);
        // They speak as the other mode rows do: silent while the FMA line says them, announced when it is muted or unread.
        Speak(v, "C680_AP_GS_ARMED");
        Speak(v, "C680_AP_GS");
        FmaModeRow(v, "C680_AP_GS_ARMED");
        FmaModeRow(v, "C680_AP_GS");

        // ---- Warning and Fire (stock master lamps; the vendor's fire panel L:vars)
        AddButton(v, "C680_MASTER_WARN_ACK", "MASTER WARNING Acknowledge");
        AddButton(v, "C680_MASTER_CAUT_ACK", "MASTER CAUTION Acknowledge");
        // The lamp is lit while active AND unacknowledged; C680SwitchMirror composes it from the two stock flags.
        AddAnnounced(v, "C680_MASTER_WARN", C680SwitchMirror.MasterWarn, "Master Warning", "Master warning out", "Master warning");
        AddAnnounced(v, "C680_MASTER_CAUT", C680SwitchMirror.MasterCaut, "Master Caution", "Master caution out", "Master caution");
        AddSwitch(v, "C680_FIRE_L_COVER", "SAFETY_Push_Extinguisher_1_Cover", "Left ENG FIRE Cover", "Closed", "Open");
        AddSwitch(v, "C680_FIRE_L", "SAFETY_Push_Extinguisher_1", "Left ENG FIRE", "Normal", "Pushed");
        AddButton(v, "C680_BOTTLE_L", "Left BOTTLE ARMED (discharge)");
        AddSwitch(v, "C680_FIRE_R_COVER", "SAFETY_Push_Extinguisher_2_Cover", "Right ENG FIRE Cover", "Closed", "Open");
        AddSwitch(v, "C680_FIRE_R", "SAFETY_Push_Extinguisher_2", "Right ENG FIRE", "Normal", "Pushed");
        AddButton(v, "C680_BOTTLE_R", "Right BOTTLE ARMED (discharge)");
        AddSwitch(v, "C680_FIRE_APU_COVER", "SAFETY_Push_Extinguisher_APU_Cover", "APU FIRE Cover", "Closed", "Open");
        AddButton(v, "C680_FIRE_APU", "APU FIRE");
        AddSwitch(v, "C680_BAG_FIRE_COVER", "SAFETY_Push_Baggage_Fire_Cover", "BAGGAGE FIRE Cover", "Closed", "Open");
        AddButton(v, "C680_BAG_FIRE", "BAGGAGE FIRE");
        AddSwitch(v, "C680_BAG_BOTTLE_COVER", "SAFETY_Push_Sec_Bag_Bottle_Cover", "Second Bag Bottle Cover", "Closed", "Open");
        AddButton(v, "C680_BAG_BOTTLE", "Second Bag Bottle");
        // The fire panel's lights. The 1.0.7 CAS posts its own fire warnings (SovereignMfdPlugins.js registers
        // ENGINE FIRE L and R, APU FIRE and BAGGAGE FIRE; checked 2026-12-06, the 2026-12-04 note that it had none
        // was wrong), so a fire light whose fire the CAS says stays readable and leaves the fire to the CAS line,
        // what the pilot sees on the PFD; with the CAS unread, its call-outs off or Warnings muted, the light
        // speaks ([C680-47]). The bottle lights have no CAS message and always speak. The APU panel's own APU FIRE
        // light (C680_APU_FIRE) stays readable only: it lights for the same fire as this panel's APU FIRE light.
        AddLamp(v, "C680_FIRE_L_LIT", "SAFETY_Push_Extinguisher_1_LIT", "Left ENG FIRE Light", "Out", "Lit");
        AddLamp(v, "C680_FIRE_R_LIT", "SAFETY_Push_Extinguisher_2_LIT", "Right ENG FIRE Light", "Out", "Lit");
        AddLamp(v, "C680_BOTTLE_L_LIT", "SAFETY_Push_Extinguisher_Arm_1_LIT", "Left Bottle Armed Light", "Out", "Lit");
        AddLamp(v, "C680_BOTTLE_R_LIT", "SAFETY_Push_Extinguisher_Arm_2_LIT", "Right Bottle Armed Light", "Out", "Lit");
        AddLamp(v, "C680_FIRE_APU_LIT", "SAFETY_Push_Extinguisher_APU_LIT", "APU Fire Light", "Out", "Lit");
        AddLamp(v, "C680_BAG_FIRE_LIT", "SAFETY_Push_Baggage_Fire_LIT", "Baggage Fire Light", "Out", "Lit");
        AddLamp(v, "C680_BAG_BOTTLE_LIT", "SAFETY_Push_Sec_Bag_Bottle_LIT", "Second Bag Bottle Light", "Out", "Lit");
        // Each with its message as SovereignMfdPlugins.js registers it (tools/c680-gen/enumerate-cas.js lists them).
        SaidByCas(v, "C680_FIRE_L_LIT", "ENGINE FIRE", "L");
        SaidByCas(v, "C680_FIRE_R_LIT", "ENGINE FIRE", "R");
        SaidByCas(v, "C680_FIRE_APU_LIT", "APU FIRE");
        SaidByCas(v, "C680_BAG_FIRE_LIT", "BAGGAGE FIRE");
        // The plugin binds SEC BAG BOTTLE to baggage fire detection, and the light came and went with it (live check
        // 2026-12-06, 21c: said twice): the same rule, the CAS line the one voice.
        SaidByCas(v, "C680_BAG_BOTTLE_LIT", "SEC BAG BOTTLE");
        // The touchscreen System Tests annunciator test's OUTPUT (SovereignMfdPlugins.js writes it from its testResult; the
        // model only reads it, to light every lamp): no cockpit control writes it, so it is a read-only row, and a silent
        // one, since the touchscreen window already says the test ("Annunciator In Progress").
        AddFlag(v, "C680_TEST_ANNUN", "SW_SOV_TEST_ANNUNCIATOR", "Annunciator Test", "Off", "Testing");

        // ---- Standby Instrument (GH-3900; the EFB Settings page writes the same L:vars)
        AddSwitch(v, "C680_SAI_MENU", "LW_SAI_MOD_MENU_OPEN", "Standby MENU", "Menu closed", "Menu open");
        // The knob sends what the cockpit knob sends (SOV_Logic.xml SW_SOV_LW_SAI, its SET_STATE_EXTERNAL). With the menu
        // open, C680_SAI.js moves its menu cursor in its own script variable and publishes it nowhere (it only resets
        // L:LW_SAI_MOD_SELECTION), so BA cannot say which item is selected: the turn and push say "pressed", and the
        // help text says so. L:LW_SAI_MOD_MENU_INDEX is read by the push code but written by nothing (always 0).
        AddButton(v, "C680_SAI_KNOB_DEC", "Standby Knob, one step left", "Moves the standby baro with the menu closed. With the menu open it moves the menu cursor, which BA cannot read.");
        AddButton(v, "C680_SAI_KNOB_INC", "Standby Knob, one step right", "Moves the standby baro with the menu closed. With the menu open it moves the menu cursor, which BA cannot read.");
        AddButton(v, "C680_SAI_KNOB_PUSH", "Standby Knob Push", "Toggles standard pressure, or confirms the menu selection while the menu is open.");
        AddTyped(v, "C680_SAI_BARO_SET", "Standby Baro", "millibars or inHg", currentKey: "C680_SAI_BARO", currentFormat: "0.##");
        AddSimReadout(v, "C680_SAI_BARO", "KOHLSMAN SETTING MB:3", "Standby Baro", "millibars", "F0");
        AddFlag(v, "C680_SAI_STD", "KOHLSMAN SETTING STD:3", "Standby Standard Pressure", "Off", "STD", simvar: true);
        // The unit the standby shows its baro in (C680_SAI.js updateBaroPressure: 0 whole hPa, 1 inHg to hundredths),
        // set in the standby's own menu or the EFB; the Standby Baro row speaks in it ([C680-45]).
        AddFlag(v, StandbyBaroUnitsKey, "SW_SOV_GH3900_QNH", "Standby Baro Units", "hPa", "inHg");
        Settle(v, "C680_SAI_BARO");
        Speak(v, "C680_SAI_STD");
        Speak(v, StandbyBaroUnitsKey);

        // The selected values speak once they settle ([C680-45]): the altitude and heading fields say nothing of their own,
        // so this is their confirmation; Ctrl+A, Ctrl+H, Ctrl+S and Ctrl+V, and the speed and V/S fields (in Ctrl+S's and
        // Ctrl+V's words, ApplySpeedTarget / ApplyVerticalSpeedTarget), speak theirs and mark it said. Only the speed target
        // in use speaks (knots or Mach); the units speak as they change.
        foreach (var k in new[] { "C680_AP_ALT_SEL", "C680_AP_HDG_BUG", "C680_AP_VS_TGT", "C680_AP_SPD_TGT", "C680_AP_MACH_TGT" })
            Settle(v, k);
        Speak(v, "C680_AP_SPD_IS_MACH");

        // Presses another row's change confirms ([C680-25]); every other button here says "<name> pressed".
        ConfirmedBy(v, "C680_AP_VNAV", "C680_AP_VNAV_STATE");
        ConfirmedBy(v, "C680_AT_ARM", "C680_AT_STATUS");
        ConfirmedBy(v, SpeedUnitsKey, SpeedUnitsRowKey);   // or, unchanged, SpeedUnitsUnchangedLine
        ConfirmedBy(v, "C680_AT_DISC", "C680_AT_STATUS");
        ConfirmedBy(v, "C680_TOGA", FmaMuteKey);   // the FMA line says the TO/GA modes
        ConfirmedBy(v, "C680_AP_DISC", "C680_AP_MASTER");
        ConfirmedBy(v, "C680_MASTER_WARN_ACK", "C680_MASTER_WARN");
        ConfirmedBy(v, "C680_MASTER_CAUT_ACK", "C680_MASTER_CAUT");
        foreach (var side in new[] { "1", "2" })
            foreach (var part in new[] { "_DEC", "_INC", "_SYNC" })
                ConfirmedBy(v, "C680_CRS" + side + part, "C680_CRS" + side);
        // The standby knob: the baro and STD with the menu closed. With it open no row shows the menu cursor, so the
        // turn and the push say "pressed". A turn whose baro step the standby's display does not show says "pressed"
        // too (AwaitPressConfirmation: about two clicks in three at whole hPa).
        ConfirmedBy(v, "C680_SAI_KNOB_DEC", "C680_SAI_BARO", "C680_SAI_MENU", null);
        ConfirmedBy(v, "C680_SAI_KNOB_INC", "C680_SAI_BARO", "C680_SAI_MENU", null);
        ConfirmedBy(v, "C680_SAI_KNOB_PUSH", "C680_SAI_STD", "C680_SAI_MENU", null);

        // Buttons whose cockpit logic gives them a state show it in their label ("AT: Armed"). AT and AT Disconnect: the
        // vendor's autothrottle state their template reads (SOV_Subtemplates.xml SW_Sovereign_Autothrottle_*_Button_Template,
        // GET_STATE_EXTERNAL; the plugin writes it as SW_SOV_Autothrottle_Status). VNAV and Speed Units: the state the
        // Ctrl+P window's buttons show (C680ModeButtons). The master and fire pushes: their own lights (the master lamps'
        // IS_STATE_ACTIVE, SOV_Subtemplates.xml SW_SOV_SAFETY_Push_Warning/Caution_Template; the fire and bottle pushes'
        // emissive *_LIT, SOV_Logic.xml). TO/GA, AP Disconnect, the COURSE knobs and the standby knob have none.
        ShowsState(v, "C680_AT_ARM", "C680_AT_STATUS");
        ShowsState(v, "C680_AT_DISC", "C680_AT_STATUS");
        ShowsState(v, "C680_AP_VNAV", "C680_AP_VNAV_STATE");
        ShowsState(v, SpeedUnitsKey, SpeedUnitsRowKey);
        ShowsState(v, "C680_MASTER_WARN_ACK", "C680_MASTER_WARN", x => LightWords(x >= 0.5));
        ShowsState(v, "C680_MASTER_CAUT_ACK", "C680_MASTER_CAUT", x => LightWords(x >= 0.5));
        foreach (var (button, light) in new[] { ("C680_BOTTLE_L", "C680_BOTTLE_L_LIT"), ("C680_BOTTLE_R", "C680_BOTTLE_R_LIT"),
                     ("C680_FIRE_APU", "C680_FIRE_APU_LIT"), ("C680_BAG_FIRE", "C680_BAG_FIRE_LIT"), ("C680_BAG_BOTTLE", "C680_BAG_BOTTLE_LIT") })
            ShowsState(v, button, light);

        // The presses whose new label says what their row would say next (live check 2026-12-14: Speed Units heard
        // twice): the row is marked for the press, as the Ctrl+P window marks it (CORE-7). AT arms from Off or
        // Disconnected, else disconnects; AT Disconnect disconnects an armed or engaged autothrottle; Speed Units flips;
        // an acknowledge puts a lit master lamp out. VNAV's read-back is the FMA's armed mode, another fact: not marked.
        // The fire and bottle pushes are not: their lights follow the fire and the bottle, not the press.
        ReaderReadsPress(v, "C680_AT_ARM", at => at >= 2 ? 1 : 2);
        ReaderReadsPress(v, "C680_AT_DISC", at => at >= 2 ? 1 : null);
        ReaderReadsPress(v, SpeedUnitsKey, mach => mach >= 0.5 ? 0 : 1);
        ReaderReadsPress(v, "C680_MASTER_WARN_ACK", lit => lit >= 0.5 ? 0 : null);
        ReaderReadsPress(v, "C680_MASTER_CAUT_ACK", lit => lit >= 0.5 ? 0 : null);
        return v;
    }

    /// <summary>A read-only state row that speaks when it changes, with its own Ctrl+M row (as <see cref="AddLamp"/> does for a two-state light).</summary>
    private static void Speak(Dictionary<string, SimVarDefinition> v, string key)
    {
        v[key].UpdateFrequency = UpdateFrequency.Continuous;
        v[key].IsAnnounced = true;
    }

    // The panel's writes (the GMC 7200's conditional toggles, the typed targets, the speed target's switch to
    // Manual, AP DISC's pulse) are built in C680Commands ([C680-1]).
}
