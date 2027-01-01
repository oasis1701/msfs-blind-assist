namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The panel tree: which section and panel each control and status row sits on. Sections are the cockpit's
/// areas in the order a pilot's eye takes them (overhead, glareshield, instrument panel, both tilt panels as one
/// section with the handles below them, the pedestal forward to aft; the yoke sits with the instrument panel and the
/// side consoles' oxygen with pressurization), then the breakers on the sidewalls, then the cockpit's movable items,
/// the cabin and the options (the EFB's aircraft options, BA's Crew Seat). Within a panel, rows follow
/// the cockpit from left to right, then forward to aft. Each control's place was measured on the model
/// (C680-FINDINGS/panel-layout-2026-12-14.md, approved 2026-12-14). The partials build the variables; this file
/// only places them.
/// </summary>
public partial class SkywardC680Definition
{
    // Not panels: what a touchscreen or the vendor EFB owns (radios, FMS, doors, ground equipment,
    // fuel and payload, water) - the touchscreen windows and the EFB window do those.
    // The breakers' section lists the bus panels with a breaker the running simulator shows: none on MSFS 2020, whose
    // package has no breakers (C680ElectricalSources.Fs2024OnlyControls), so the section is left out there.
    // MainForm rebuilds its section list once the simulator is known (RefreshSectionsForSimulator).
    public override Dictionary<string, List<string>> GetPanelStructure()
    {
        var structure = new Dictionary<string, List<string>>
        {
            ["Overhead"] = new() { ExteriorLightsPanel, CockpitLightingPanel, SignsPanel },
            ["Glareshield"] = new() { AutopilotPanel, EngineFirePanel, MasterWarningPanel },
            // The yoke's controls with the instrument panel, as the MD-11 places its Yokes panel.
            ["Instrument Panel"] = new() { StandbyPanel, YokePanel },
            // Both tilt panels in one section, so the left and right audio controls (COM 1 and COM 2 121.5) share a panel.
            ["Tilt Panels"] = new() { ElectricalPanel, AudioPanel, GearPanel, AntiIcePanel },
            // Oxygen (the side consoles' OXY TEST buttons and masks) beside pressurization.
            ["Pedestal"] = new() { FuelPanel, PitchTrimPanel, ThrustPanel, FlapsPanel, HydraulicsPanel, StartPanel, ApuPanel,
                ApuBaggageFirePanel, PressPanel, OxygenPanel, CvrPanel, TemperaturePanel, AftPedestalPanel },
        };
        // The bus panels in the model's own order, which is the left sidewall's buses, then the right's (STBY EQUIP, which
        // names no side, is on the left panel); C680PanelStructureTests pins it.
        var breakerPanels = C680BreakerBuses.Panels().Where(p => p.Keys.Any(k => C680ElectricalSources.IsShownIn(k, Sim))).Select(p => p.Title).ToList();
        if (breakerPanels.Count > 0) structure[BreakersSection] = breakerPanels;
        structure[CabinOptionsSection] = new() { FurniturePanel, CabinPanel, OptionsPanel, SeatPanel };
        return structure;
    }

    private const string BreakersSection = "Circuit Breakers", CabinOptionsSection = "Cabin and Options";

    private const string ExteriorLightsPanel = "Exterior Lights", CockpitLightingPanel = "Cockpit Lighting",
        SignsPanel = "Emergency Lights and Passenger Signs",
        AutopilotPanel = "Autopilot and Flight Director", EngineFirePanel = "Engine Fire", MasterWarningPanel = "Master Warning and Caution",
        StandbyPanel = "Standby Instrument",
        ElectricalPanel = "Electrical", AudioPanel = "Audio and Dimming",
        GearPanel = "Landing Gear", AntiIcePanel = "Anti-Ice",
        FuelPanel = "Fuel", PitchTrimPanel = "Pitch Trim and Rudder Bias", ThrustPanel = "Thrust and Autothrottle",
        FlapsPanel = "Flaps and Speedbrake", HydraulicsPanel = "Hydraulics", StartPanel = "Engine Start", ApuPanel = "APU",
        ApuBaggageFirePanel = "APU and Baggage Fire", PressPanel = "Pressurization and Bleed", CvrPanel = "Cockpit Voice Recorder",
        TemperaturePanel = "Temperature", AftPedestalPanel = "Control Lock and Trim",
        YokePanel = "Yoke", OxygenPanel = "Oxygen", CabinPanel = "Cabin Lights and Music",
        FurniturePanel = "Cockpit Furniture", SeatPanel = "Crew Seat", OptionsPanel = "Aircraft Options";

    // ==================================================================================
    // Panel controls. EVERY panel gets an entry even while empty — MainForm's panel build
    // returns early for a panel absent from GetPanelControls() and the panel then renders
    // completely blank (the HS787 Flight Data trap).
    // ==================================================================================

    protected override Dictionary<string, List<string>> BuildPanelControls()
    {
        var controls = new Dictionary<string, List<string>>();
        foreach (var panels in GetPanelStructure().Values)
            foreach (var panel in panels) controls[panel] = new List<string>();
        // A latching push's row is listed by its state key and shown as its push button (C680Pushes): "if a button, a
        // button" (the owner, 2026-12-15). Its row stays the state the First Officer, the hotkeys and Ctrl+M use.
        foreach (var (panel, keys) in PanelControlLists) controls[panel] = keys.Select(C680Pushes.PanelKey).Distinct().ToList();
        foreach (var bus in C680BreakerBuses.Panels()) controls[bus.Title] = new(bus.Keys);
        return controls;
    }

    // Each *_FS2020 control is its 2024 neighbour's MSFS 2020 form and sits right after it; the panel shows one of
    // the two (C680ElectricalSources.Switches, IsPanelControlVisible).
    private static readonly (string Panel, string[] Keys)[] PanelControlLists =
    {
        // ---- Overhead
        (ExteriorLightsPanel, new[] { "C680_LDG_L", "C680_LDG_R", "C680_TAXI", "C680_RECOG", "C680_PULSE", "C680_ANTI_COLL", "C680_WING_LT", "C680_TAIL_FLOOD" }),
        (CockpitLightingPanel, new[] { "C680_KNOB_CKPT_L", "C680_KNOB_PANEL", "C680_KNOB_FLOOD", "C680_KNOB_AUX", "C680_KNOB_CKPT_R" }),
        (SignsPanel, new[] { "C680_EMER_LTS", "C680_PAX_SAFETY", "C680_SEAT_BELTS" }),
        // ---- Glareshield
        (AutopilotPanel, new[] { "C680_XFR", "C680_CRS1_DEC", "C680_CRS1_INC", "C680_CRS1_SYNC", "C680_CRS2_DEC", "C680_CRS2_INC", "C680_CRS2_SYNC",
            "C680_AP_MASTER", "C680_AP_YD", "C680_AP_FD_L", "C680_AP_FD_R", "C680_AP_HDG", "C680_AP_NAV", "C680_AP_APR", "C680_AP_BC", "C680_AP_ALT",
            "C680_AP_VS", "C680_AP_FLC", "C680_AP_VNAV", "C680_AP_ALT_SET", "C680_AP_HDG_SET", "C680_AP_VS_SET", "C680_AP_SPD_SET", "C680_AP_SPD_MANUAL",
            SpeedUnitsKey }),
        (EngineFirePanel, new[] { "C680_FIRE_L_COVER", "C680_FIRE_L", "C680_BOTTLE_L", "C680_FIRE_R_COVER", "C680_FIRE_R", "C680_BOTTLE_R" }),
        (MasterWarningPanel, new[] { "C680_MASTER_WARN_ACK", "C680_MASTER_CAUT_ACK" }),
        // ---- Instrument Panel (Cabin Internet: right of the standby instrument, MSFS 2024 only)
        (StandbyPanel, new[] { "C680_SAI_MENU", "C680_SAI_KNOB_DEC", "C680_SAI_KNOB_INC", "C680_SAI_KNOB_PUSH", "C680_SAI_BARO_SET", "C680_CABIN_INTERNET" }),
        // ---- Tilt Panels: the left one's Electrical, both audio and dimming panels as one, then the right one's
        (ElectricalPanel, new[] { "C680_BATT_L", "C680_BATT_R", "C680_STBY_PWR", "C680_AVN_L", "C680_AVN_R", "C680_ELEC_L", "C680_ELEC_R",
            "C680_TRU_L", "C680_TRU_R", "C680_GEN_L", "C680_GEN_L_FS2020", "C680_GEN_R", "C680_GEN_R_FS2020", "C680_EXT_PWR",
            "C680_APU_GEN", "C680_APU_GEN_FS2020", "C680_BUS_TIE", "C680_INTERIOR" }),
        // The left side's (the pilot's display dimmers, then the centre ones: MFD and its touchscreens, on the forward pedestal,
        // with the other dimmers), then the right side's.
        (AudioPanel, new[] { "C680_PASS_OXY", "C680_COM1_121", "C680_MIC_L", "C680_KNOB_PFD_L", "C680_KNOB_GTC_L", "C680_KNOB_MAP_L",
            "C680_KNOB_MFD", "C680_KNOB_GTC_MFD",
            "C680_ELT", "C680_COM2_121", "C680_MIC_R", "C680_KNOB_PFD_R", "C680_KNOB_GTC_R", "C680_KNOB_MAP_R" }),
        // The gear handle; the emergency gear and brake handles below the tilt panels.
        (GearPanel, new[] { "C680_GEAR", "C680_GRAV_GEAR_NOSE", "C680_GRAV_GEAR_MAIN", "C680_GEAR_BLOWDOWN", "C680_EMER_BRAKE" }),
        (AntiIcePanel, new[] { "C680_PITOT_L", "C680_PITOT_R", "C680_AI_ENG_L", "C680_AI_ENG_R", "C680_AI_WING_L", "C680_AI_WING_R", "C680_WING_XFLOW", "C680_WS_FAN" }),
        // ---- Pedestal, forward to aft
        (FuelPanel, new[] { "C680_BOOST_L", "C680_BOOST_R", "C680_CROSSFEED" }),
        (PitchTrimPanel, new[] { "C680_TRIM_NU", "C680_TRIM_ND", "C680_TRIM_PITCH_SET", "C680_SEC_TRIM_COVER", "C680_SEC_TRIM", "C680_RUDDER_BIAS_COVER", "C680_RUDDER_BIAS" }),
        (ThrustPanel, new[] { "C680_THR_SET", "C680_THR_L_SET", "C680_THR_R_SET", "C680_REV_L", "C680_REV_R", "C680_AT_ARM", "C680_AT_DISC", "C680_TOGA" }),
        (FlapsPanel, new[] { "C680_SPEEDBRAKE", "C680_FLAPS", "C680_FLAPS_RESET" }),
        (HydraulicsPanel, new[] { "C680_HYD_AUX", "C680_HYD_SW_1_COVER", "C680_HYD_SW_1", "C680_HYD_SW_2_COVER", "C680_HYD_SW_2" }),
        // RUN/STOP: one push button in both simulators, reading the running simulator's row (C680Pushes.StateRowIn).
        (StartPanel, new[] { "C680_STARTER_L", "C680_RUN_L", "C680_STARTER_DISENG", "C680_STARTER_R", "C680_RUN_R",
            "C680_FADEC_RESET_L", "C680_FADEC_RESET_R", "C680_TR_STOW_L", "C680_TR_STOW_R" }),
        (ApuPanel, new[] { "C680_APU_KNOB", "C680_APU_BLEED", "C680_MAX_COOL" }),
        (ApuBaggageFirePanel, new[] { "C680_FIRE_APU_COVER", "C680_FIRE_APU", "C680_BAG_FIRE_COVER", "C680_BAG_FIRE", "C680_BAG_BOTTLE_COVER", "C680_BAG_BOTTLE", "C680_BAG_HEAT" }),
        (PressPanel, new[] { "C680_PRESS_SRC", "C680_BLEED_L", "C680_BLEED_R", "C680_PRESS_MODE", "C680_PRESS_DUMP_COVER", "C680_PRESS_DUMP", "C680_CABIN_ALT_SW", "C680_PRESS_RATE" }),
        (CvrPanel, new[] { "C680_CVR_HEADSET", "C680_CVR_TEST", "C680_CVR_ERASE" }),
        (AftPedestalPanel, new[] { "C680_CONTROL_LOCK", "C680_TRIM_AIL_L", "C680_TRIM_AIL_R", "C680_TRIM_AIL_SET", "C680_TRIM_RUD_L", "C680_TRIM_RUD_R", "C680_TRIM_RUD_SET",
            "C680_CSF_DISC", "C680_PARK_BRAKE" }),
        // ---- The yoke (Instrument Panel), oxygen (Pedestal), then Cabin and Options
        (YokePanel, new[] { "C680_AP_DISC", "C680_CWS", "C680_IDENT" }),
        (OxygenPanel, new[] { "C680_OXY_TEST_L", "C680_MASK_L", "C680_OXY_TEST_R", "C680_MASK_R" }),
        // The movable items: each window after the handles that free it, the visors, each seat with its armrests, then
        // the cabinets and the curtain behind the seats.
        (FurniturePanel, new[] { "C680_WINDOW_L_UPPER", "C680_WINDOW_L_LOWER", "C680_WINDOW_L", "C680_WINDOW_R_UPPER", "C680_WINDOW_R_LOWER", "C680_WINDOW_R",
            "C680_VISOR_L", "C680_VISOR_R", "C680_SEAT_L_POS", "C680_SEAT_L_ARM_L", "C680_SEAT_L_ARM_R", "C680_SEAT_R_POS", "C680_SEAT_R_ARM_L", "C680_SEAT_R_ARM_R",
            "C680_CABINET_L", "C680_CABINET_R", "C680_CURTAIN" }),
        // The cabin page's own (the touchscreen's cabin page sets the first four), then the vanity and baggage bay switches.
        (CabinPanel, new[] { "C680_CABIN_OVERHEAD", "C680_CABIN_OVERHEAD_BRT", "C680_LIGHT_ENTRY", "C680_MUSIC_VOL", "C680_LIGHT_VANITY", "C680_LIGHT_BAG" }),
        // ---- Crew Seat, and the EFB's aircraft options (no cockpit switch)
        (SeatPanel, new[] { "C680_SEAT" }),
        (OptionsPanel, new[] { "C680_AT_LOCK", "C680_TILLER", "C680_OXY_TWO", "C680_SOUND_ANC" }),
    };

    /// <summary>The status rows each panel shows; the Electrical and APU rows differ by simulator (C680ElectricalSources).</summary>
    public override Dictionary<string, List<string>> GetPanelDisplayVariables() => new()
    {
        [ExteriorLightsPanel] = new() { "C680_LDG_STATE", "C680_TAXI_STATE", "C680_STROBE_STATE", "C680_NAV_LT", "C680_BEACON" },
        [SignsPanel] = new() { "C680_EMER_LTS_ON" },
        [AutopilotPanel] = new() { FmaStateKey, "C680_CRS1", "C680_CRS2", "C680_AP_ALT_SEL", "C680_AP_HDG_BUG", "C680_AP_VS_TGT", "C680_AP_SPD_TGT",
            "C680_AP_MACH_TGT", "C680_AP_SPD_IS_MACH", "C680_AP_SPD_MANUAL", "C680_AP_VNAV_STATE", "C680_AT_STATUS", "C680_AP_GS_ARMED", "C680_AP_GS" },
        [EngineFirePanel] = new() { "C680_FIRE_L_LIT", "C680_BOTTLE_L_LIT", "C680_FIRE_R_LIT", "C680_BOTTLE_R_LIT" },
        [MasterWarningPanel] = new() { "C680_MASTER_WARN", "C680_MASTER_CAUT", "C680_TEST_ANNUN", "C680_OVERSPEED" },
        [StandbyPanel] = new() { "C680_SAI_BARO", "C680_SAI_STD", StandbyBaroUnitsKey },
        [ElectricalPanel] = C680ElectricalSources.Keys(C680ElectricalSources.Electrical, Sim),
        [GearPanel] = new() { GearStateKey, "C680_GEAR_C", "C680_GEAR_LOCK_C", "C680_GEAR_L", "C680_GEAR_LOCK_L", "C680_GEAR_R", "C680_GEAR_LOCK_R",
            "C680_GEAR_POWER", "C680_GEAR_SOLENOID", "C680_ANTISKID", "SIM_ON_GROUND" },
        [AntiIcePanel] = new() { "C680_PITOT_HEAT_L", "C680_PITOT_HEAT_R", "C680_ENG_AI_L", "C680_ENG_AI_R", "C680_STRUCT_AI", "C680_AI_BOOST_L", "C680_AI_BOOST_R", "C680_OAT" },
        [FuelPanel] = new() { "C680_FUEL_L_LB", "C680_FUEL_R_LB", "C680_FUEL_TOTAL_LB", "C680_FUEL_LOW", "C680_FUEL_IMBAL", "C680_BOOST_L_ON", "C680_BOOST_R_ON",
            "C680_FUEL_USED_L", "C680_FUEL_USED_R" },
        [PitchTrimPanel] = new() { ElevatorTrimKey, "C680_RB_POWERED" },
        [ThrustPanel] = new() { "C680_THR_L", "C680_THR_R", "C680_REV_L_DOOR", "C680_REV_R_DOOR", "C680_N1_TGT_L", "C680_N1_TGT_R", "C680_AT_STATUS" },
        [FlapsPanel] = new() { "C680_FLAP_DEG", "C680_SPOILER" },
        [HydraulicsPanel] = new() { "C680_HYD_PSI", "C680_HYD_QTY", "C680_HYD_PUMP_L", "C680_HYD_PUMP_R", "C680_HYD_AUX_ON" },
        // The engines' rows, the start lights among them.
        [StartPanel] = new()
        {
            "C680_COMB_L", "C680_STARTER_L_ON", "C680_N1_L", "C680_N2_L", "C680_ITT_L", "C680_FF_L", "C680_OIL_P_L", "C680_OIL_T_L", "C680_FADEC_TGT_L", "C680_FADEC_MAX_L", "C680_FADEC_RESET_L_LIGHT", "C680_ENG_RUN_L",
            "C680_COMB_R", "C680_STARTER_R_ON", "C680_N1_R", "C680_N2_R", "C680_ITT_R", "C680_FF_R", "C680_OIL_P_R", "C680_OIL_T_R", "C680_FADEC_TGT_R", "C680_FADEC_MAX_R", "C680_FADEC_RESET_R_LIGHT", "C680_ENG_RUN_R"
        },
        [ApuPanel] = C680ElectricalSources.Keys(C680ElectricalSources.Apu, Sim),
        [ApuBaggageFirePanel] = new() { "C680_FIRE_APU_LIT", "C680_BAG_FIRE_LIT", "C680_BAG_BOTTLE_LIT" },
        [PressPanel] = new() { "C680_CABIN_ALT", "C680_CABIN_RATE", "C680_CABIN_DIFF", "C680_LDG_ELEV", "C680_PRESS_EMER", "C680_DUCT_CKPT", "C680_DUCT_CABIN",
            "C680_BLEED_ENG_L", "C680_BLEED_ENG_R", "C680_ECS_ACTIVE" },
        [CvrPanel] = new() { "C680_CVR_IND" },
        [TemperaturePanel] = new() { "C680_CKPT_TMP_SEL", "C680_CKPT_TMP", "C680_CABIN_TMP_SEL", "C680_CABIN_TMP", "C680_CKPT_FAN", "C680_AVN_FAN" },
        [AftPedestalPanel] = new() { "C680_TRIM_AIL", "C680_TRIM_RUD", "C680_AIL_DISC", "C680_ELEV_DISC", "C680_PARK_BRAKE_STATE" },
        [YokePanel] = new() { "C680_WHO_FLIES", "C680_SHAKER_L", "C680_SHAKER_R" },
        // The passenger oxygen flow is the PASS OXY knob's, on the Audio and Dimming panel beside it.
        [AudioPanel] = new() { "C680_OXY_FLOW" },
        [OxygenPanel] = new() { "C680_OXY_L_PSI", "C680_OXY_R_PSI" },
    };
}
