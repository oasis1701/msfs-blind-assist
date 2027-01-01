namespace MSFSBlindAssist.Aircraft.A350;

public static partial class A350PanelLayout
{
    /// <summary>iniBuilds' group name → the panel the pilot sees; two groups naming one panel merge. One app panel per cockpit
    /// panel (the owner, 2026-12-21, reversing the 2026-10-27 split by side): a panel both pilots' controls sit on holds both,
    /// each row named for its pilot and the rows standing shared first, then the captain's, then the first officer's
    /// (<see cref="SideRank"/>). Only the oxygen masks are split by seat (<see cref="SidePanels"/>). Panels are ordered as the
    /// First Officer's flows first touch them (<see cref="PanelOrder"/>).</summary>
    private static readonly Dictionary<string, string> PanelNames = new(StringComparer.Ordinal)
    {
        // Cockpit's seats and tables (A350Levers.Comfort)
        ["SEAT_CPT"] = "Captain Seat",
        ["SEAT_FO"] = "First Officer Seat",
        ["SEAT_OBSERVER"] = "Observer Seat",
        ["TABLE_CPT"] = "Tables",
        ["TABLE_FO"] = "Tables",
        // Exterior (A350Levers.Exterior)
        ["EXT_SERVICES"] = "Ground Services",
        ["EXT_HATCHES"] = "Service Hatches",
        ["EXT_GEAR"] = "Gear Bays",
        ["EXT_ENGINES"] = "Engine Cowlings and Covers",
        // The refuel panel under the fuselage (area A350_REFUEL_PANEL): iniBuilds files each control as a group of its own.
        ["L"] = "Refuel", ["R"] = "Refuel", ["CTR"] = "Refuel", ["FUEL_PANEL_MODE_SELECT"] = "Refuel", ["FUEL_PANEL_PRESELECT"] = "Refuel",
        ["FUEL_PANEL_POWER_SUPPLY"] = "Refuel", ["FUEL_PANEL_POWER_SUPPLY_GUARD"] = "Refuel",
        ["FUEL_PANEL_SHUTOFF_TEST"] = "Refuel", ["FUEL_PANEL_SHUTOFF_TEST_GUARD"] = "Refuel",
        ["FUEL_PANEL_APU_EMER"] = "Refuel", ["FUEL_PANEL_APU_EMER_GUARD"] = "Refuel",
        // Overhead
        ["ELEC"] = "ELEC",
        ["EMER_ELEC"] = "ELEC",
        ["APU"] = "APU",
        ["FUEL"] = "Fuel",
        ["HYD"] = "Hydraulics",
        ["GND_HYD"] = "Hydraulics",
        ["AIR"] = "Air",   // the cockpit's AIR panel: the bleeds, the packs, hot air and the temperature selectors
        ["CABIN_PRESS"] = "Pressurization",
        ["VENT"] = "Ventilation",
        ["CARGO_AIR_COND"] = "Cargo Air",
        ["ANTI_ICE"] = "Anti Ice",
        ["FIRE"] = "Fire",
        ["CARGO_SMOKE"] = "Cargo and Cabin Smoke",
        ["CAB_SMOKE"] = "Cargo and Cabin Smoke",
        ["OXYGEN"] = "Oxygen",
        ["CALLS"] = "Calls",
        ["EVAC"] = "Evacuation",
        ["SIGNS"] = "Signs",
        ["WIPERS"] = "Wipers",
        ["IRS"] = "ADIRS",
        ["FCTL"] = "Flight Control Computers",
        ["ENG_MAN_START"] = "Engine FADEC and Manual Start",
        ["RCD"] = "Recorder and ELT",
        ["CVR"] = "Recorder and ELT",
        ["ELT"] = "Recorder and ELT",
        ["SURV"] = "Surveillance",
        ["CABIN"] = "Cabin",
        ["OIS"] = "OIS",
        ["MAINTENANCE"] = "Maintenance",
        ["LIGHT_INT"] = "Interior Lighting",
        ["LIGHTS_EXT"] = "Exterior Lighting",
        // Glareshield
        ["FCU"] = "FCU",
        ["EFIS_CPT"] = "EFIS Captain",
        ["EFIS_FO"] = "EFIS First Officer",
        // Instrument panel (main instrument panel and its side consoles)
        ["LDG_PANEL"] = "Autobrake",
        // The two ISIS units: the ISIS proper (the standby flight display) and the standby navigation display, the OIS
        // option STANDBY NAV DISPLAY (iniBuilds' INI_OPTION_FO_ISIS); the manual's cockpit layout items 22 and 25.
        ["ISIS_1"] = "ISIS",
        ["ISIS_2"] = "SND",
        ["ADIRS_FMS"] = "Source Switching",
        ["DISPLAY_OIS_LEFT_PWR"] = "Display Power", ["DISPLAY_OIS_RIGHT_PWR"] = "Display Power",
        ["DISPLAY_EFIS_LEFT_PWR"] = "Display Power", ["DISPLAY_EFIS_RIGHT_PWR"] = "Display Power",
        ["DISPLAY_PFDND_MFD_PWR"] = "Display Power", ["DISPLAY_SD_PWR"] = "Display Power",
        ["MIP_SIDE_PANEL_LEFT"] = "Captain Side Panel",
        ["MIP_INDIVIDUAL_PANEL_LEFT"] = "Captain Individual Panel",
        ["MIP_INDIVIDUAL_PANEL_RIGHT"] = "First Officer Individual Panel",
        ["MIP_SIDE_PANEL_RIGHT"] = "First Officer Side Panel",
        // Pedestal: the A380's panels (Engines, Thrust Levers, Flaps and Brakes, Speed Brake, ECAM Control Panel, Weather
        // Radar, Transponder); the A350's emergency descent, trims, display transfer keys and cockpit lighting have their own.
        ["ENG_PANEL"] = "Engines",
        ["THROTTLE"] = "Thrust Levers",
        ["EMER_DESCENT"] = "Emergency Descent",
        ["FCTL_FLAPS_LEVER"] = "Flaps and Brakes", ["PARK_BRK_PANEL"] = "Flaps and Brakes",
        ["SPOILER_LEVER"] = "Speed Brake",
        ["PITCH_TRIM"] = "Trim", ["RUDDER_TRIM"] = "Trim",
        ["ECAM_BUTTONS"] = "ECAM Control Panel",
        ["SURV_PANEL"] = "Transponder",
        ["CKPT_LT"] = "Cockpit Lighting", ["OIS_DISPLAY_TRANSFER"] = "Display Transfer",
        // Cockpit section (iniBuilds' MISC area); the pedestal's door switch (no row, NoFunctionControls) and its printer with theirs.
        ["CKPT_DOOR"] = "Doors and Hatches",
        ["COCKPIT_DOOR"] = "Doors and Hatches", ["JUMP_SEAT_HATCH_LOCK"] = "Doors and Hatches",
        ["VISORS"] = "Sun Shades",
        ["OXYGEN_TEST"] = "Oxygen Masks",
        // Each HUD's cover and combiner handle sit with its glareshield keys: one HUD panel.
        ["A350_INTERIOR_SWITCH"] = "HUD",
        ["SIDE_STICK_DISCO_CPT"] = "Sidesticks and Tillers", ["SIDE_STICK_DISCO_FO"] = "Sidesticks and Tillers",
        ["CPT_TILLER_DISCO"] = "Sidesticks and Tillers", ["FO_TILLER_DISCO"] = "Sidesticks and Tillers",
        ["LIGHTS_DOME_OVERRIDE"] = "Cockpit Lighting",
        ["PRINTER"] = "Printer and Pen", ["PRINTER_PAPER_SIDE_SWITCH"] = "Printer and Pen", ["SPECIAL_FEATURE"] = "Printer and Pen",
    };

    /// <summary>Controls that serve no function in the sim, so they have no row (the owner, 2026-12-21: "controls that do exist in the
    /// panel definitions, but don't actually serve any function in the sim"). Measured on 2.0.0 for each: the variables its input event
    /// writes are read by nothing else in the package: not by the aircraft's systems, by no other package file but the switch's own
    /// click in sound.xml (the two OIS switches'), by no other cockpit code than its own lamp or animation (rule A350-45). The
    /// weather radar knobs' push and
    /// pull (auto, manual) write <c>INI_WXR_*_PUSH/_PULL</c>, which nothing reads; their turns stay. The flows work the cockpit door by
    /// its handle and lock, never by the pedestal switch. A control whose purpose is the cockpit object it moves is not one of these
    /// and keeps its row (seats, tables, sun shades, hatches, the HUD's cover and visor, the tablets, the pen, the printer's paper).
    /// Their names and position words stay in the tables below: a row comes back by taking its id out of this set. The refuel panel's
    /// APU EMERGENCY SHUTDOWN button (2026-12-24) writes only <c>INI_APU_EMER_SHUTDOWN_COMMAND</c>, a name no file of the package but
    /// the panel's own behavior file holds, the module included; its guard moves only itself.</summary>
    internal static readonly HashSet<string> NoFunctionControls = new(StringComparer.Ordinal)
    {
        "AIR_WINDSHIELD_DEFOG",
        "WIPER_RAIN_RPLNT_LEFT", "WIPER_RAIN_RPLNT_RIGHT",
        "CALLS_EMER",
        "RCD_ACMS_TRIGGER", "RCD_DFDR_EVENT", "CVR_TEST", "CVR_ERASE",
        "MAINT_APU_ECON_MODE", "MAINT_COM_GND_CONNECTION", "MAINT_GROUND_HF_DATALINK", "MAINT_OXYGEN_RESET", "MAINT_SVCE_INT_OVRD",
        "WXR_ELEV_LEFT_PUSH", "WXR_ELEV_LEFT_PULL", "WXR_ELEV_RIGHT_PUSH", "WXR_ELEV_RIGHT_PULL",
        "WXR_GAIN_LEFT_PUSH", "WXR_GAIN_LEFT_PULL", "WXR_GAIN_RIGHT_PUSH", "WXR_GAIN_RIGHT_PULL",
        "WXR_VD_AZIM_LEFT_PUSH", "WXR_VD_AZIM_LEFT_PULL", "WXR_VD_AZIM_RIGHT_PUSH", "WXR_VD_AZIM_RIGHT_PULL",
        "CKPT_DOOR",
        "OIS_AVNCS_OIS_LEFT", "OIS_AVNCS_OIS_RIGHT",
        "INDIV_LAT_VENT_DEFOG_LEFT", "INDIV_FOOT_VENT_LEFT", "INDIV_HEATER_LEFT",
        "INDIV_LAT_VENT_DEFOG_RIGHT", "INDIV_FOOT_VENT_RIGHT", "INDIV_HEATER_RIGHT",
        "OXY_CPT_N", "OXY_FO_N", "OXY_1_N", "OXY_2_N",
        "FUEL_PANEL_APU_EMER", "FUEL_PANEL_APU_EMER_GUARD",
    };

    /// <summary>Clickspots that repeat another row exactly: the cockpit door's cabin-side handle (the same INI_COCKPIT_DOOR
    /// as the cockpit-side one); seven of the eight printer paper spots (each hides the same paper,
    /// INI_PRINTER_SIDE_PAPER_VIS 0); the cockpit's seat, table, footrest and jump seat click spots, each the twin of a
    /// row <see cref="A350Levers"/> defines on the same variable (the harness, the armrests, the seat nudges, the sliding
    /// table lever, the keyboard cover, the footrest, the jump seat), which keep their own names and position words; and
    /// the two check list click spots, which write the variables of the ECAM clear and checklist keys.</summary>
    internal static readonly HashSet<string> HiddenControls = new(StringComparer.Ordinal)
    {
        "COCKPIT_DOOR_HANDLE_OUTTER_CS",
        "PRINTER_PAPER_SIDE_2_CS", "PRINTER_PAPER_SIDE_3_CS", "PRINTER_PAPER_SIDE_4_CS", "PRINTER_PAPER_SIDE_5_CS",
        "PRINTER_PAPER_SIDE_6_CS", "PRINTER_PAPER_SIDE_7_CS", "PRINTER_PAPER_SIDE_8_CS",
        "A350_INT_SEAT_CPT_ARMREST_L_BASE", "A350_INT_SEAT_CPT_ARMREST_R_BASE", "A350_INT_SEAT_FO_ARMREST_L_BASE",
        "A350_INT_SEAT_FO_ARMREST_R_BASE", "A350_INT_SEAT_FE_ARMREST_L_BASE",
        "A350_INT_SEAT_CPT_LEVER_DISCO", "A350_INT_SEAT_FO_LEVER_DISCO",
        "A350_INT_SEAT_CPT_TOGGLE_BKFWD", "A350_INT_SEAT_CPT_TOGGLE_UPDOWN",
        "A350_INT_SEAT_FO_TOGGLE_BKFWD", "A350_INT_SEAT_FO_TOGGLE_UPDOWN",
        "SEAT_JS_UPDOWN",
        "CPT_TRAY_COVER", "FO_TRAY_COVER", "CPT_TRAY_DUMMY", "FO_TRAY_DUMMY",
        "TABLE_CLICKSPOT_CPT_PEDAL_01", "TABLE_CLICKSPOT_CPT_PEDAL_02", "TABLE_CLICKSPOT_FO_PEDAL_01", "TABLE_CLICKSPOT_FO_PEDAL_02",
        "BUTTON_CHECK_LIST", "BUTTON_CHECK_LIST_TICK",
    };

    /// <summary>Groups not placed on a panel: the two KCCU wheels (all iniBuilds files under FMGS_1 and FMGS_2). The MFD
    /// window pages a list and scrolls a page with the KCCU's own keys instead.</summary>
    internal static readonly HashSet<string> DeferredPanels = new(StringComparer.Ordinal) { "FMGS_1", "FMGS_2" };

    /// <summary>A control iniBuilds files under another group, sent to the panel the A380 puts it on.</summary>
    internal static readonly Dictionary<string, string> ControlPanels = new(StringComparer.Ordinal)
    {
        // The pilots' tablets (2.0.0): both sides' visibility and charging cable on one panel, after the tables.
        ["EFB_HIDE_L"] = "EFB", ["INT_USB_L"] = "EFB",
        ["EFB_HIDE_R"] = "EFB", ["INT_USB_R"] = "EFB",
        // The HUD's visor beside its cover and handle.
        ["HUD_VISOR_CPT_HIDE"] = "HUD", ["HUD_VISOR_FO_HIDE"] = "HUD",
        ["JETTISON_ARM"] = "Fuel",
        ["JETTISON_ACTIVE"] = "Fuel",
        ["EMER_ELEC_RAT"] = "ELEC",
        // The occupants' lights and the coat stowage light are lights, not signs.
        ["3RD_OCCPT_CONSOLE_BRT"] = "Interior Lighting", ["3RD_OCCPT_READING_BRT"] = "Interior Lighting",
        ["4RD_OCCPT_READING_BRT"] = "Interior Lighting", ["LIGHTS_INT_COAT_STWG"] = "Interior Lighting",
        ["LIGHTS_INT_ANN_LT"] = "Interior Lighting", ["LIGHTS_INT_STBY_COMPASS"] = "Interior Lighting",
        // The FADEC ground power buttons sit with the engine start, as the A380's "Engine FADEC and Manual Start".
        ["MAINT_ENG_FADEC_GND_POWER_1"] = "Engine FADEC and Manual Start",
        ["MAINT_ENG_FADEC_GND_POWER_2"] = "Engine FADEC and Manual Start",
        // Glareshield: the warning lights and chronos as the A380's Warnings; the HUD and the side controls apart.
        ["FCU_MASTER_CAUTION_LEFT"] = "Warnings", ["FCU_MASTER_CAUTION_RIGHT"] = "Warnings",
        ["FCU_MASTER_WARNING_LEFT"] = "Warnings", ["FCU_MASTER_WARNING_RIGHT"] = "Warnings",
        ["FCU_AUTO_LAND_LEFT"] = "Warnings", ["FCU_AUTO_LAND_RIGHT"] = "Warnings",
        ["FCU_ATC_MSG_LEFT"] = "Warnings", ["FCU_ATC_MSG_RIGHT"] = "Warnings",
        ["FCU_CHRONO_LEFT"] = "Warnings", ["FCU_CHRONO_RIGHT"] = "Warnings",
        ["FCU_HUD_BRIGHTNESS_LEFT"] = "HUD", ["FCU_HUD_BRIGHTNESS_RIGHT"] = "HUD",
        ["FCU_HUD_XWIND_LEFT"] = "HUD", ["FCU_HUD_XWIND_RIGHT"] = "HUD",
        ["INSTRUMENT_FCU_HUD_DECLUTTER_LEFT_IE_ID"] = "HUD", ["INSTRUMENT_FCU_HUD_DECLUTTER_RIGHT_IE_ID"] = "HUD",
        ["FCU_LOUD_SPEAKER_LEFT"] = "Loudspeakers and Table Lights", ["FCU_LOUD_SPEAKER_RIGHT"] = "Loudspeakers and Table Lights",
        ["FCU_SLIDING_TABLE_BRT_LEFT"] = "Loudspeakers and Table Lights",
        ["FCU_SLIDING_TABLE_BRT_RIGHT"] = "Loudspeakers and Table Lights",
        // Instrument: the gear lever, anti-skid and brake fans as the A380's Gear panel; the rest is Autobrake.
        ["LDG_LEVER"] = "Gear", ["LDG_ANTI_SKID"] = "Gear", ["LDG_BRK_HOT"] = "Gear",
        // Pedestal: the surveillance panel splits as the A380's Weather Radar and Transponder.
        ["WXR_ELEV_LEFT"] = "Weather Radar", ["WXR_ELEV_LEFT_PUSH"] = "Weather Radar", ["WXR_ELEV_LEFT_PULL"] = "Weather Radar",
        ["WXR_ELEV_RIGHT"] = "Weather Radar", ["WXR_ELEV_RIGHT_PUSH"] = "Weather Radar", ["WXR_ELEV_RIGHT_PULL"] = "Weather Radar",
        ["WXR_GAIN_LEFT"] = "Weather Radar", ["WXR_GAIN_LEFT_PUSH"] = "Weather Radar", ["WXR_GAIN_LEFT_PULL"] = "Weather Radar",
        ["WXR_GAIN_RIGHT"] = "Weather Radar", ["WXR_GAIN_RIGHT_PUSH"] = "Weather Radar", ["WXR_GAIN_RIGHT_PULL"] = "Weather Radar",
        ["WXR_VD_AZIM_LEFT"] = "Weather Radar", ["WXR_VD_AZIM_LEFT_PUSH"] = "Weather Radar", ["WXR_VD_AZIM_LEFT_PULL"] = "Weather Radar",
        ["WXR_VD_AZIM_RIGHT"] = "Weather Radar", ["WXR_VD_AZIM_RIGHT_PUSH"] = "Weather Radar", ["WXR_VD_AZIM_RIGHT_PULL"] = "Weather Radar",
        ["WXR_SYS_1"] = "Weather Radar", ["WXR_SYS_2"] = "Weather Radar",
    };

    /// <summary>The one panel split by seat: each oxygen mask is worked from its own seat, and the observers' two masks are
    /// eight rows of their own. A control goes to its side's panel by its name (<see cref="PanelFor"/>), the rest to the shared
    /// part, named by what it holds. Every other panel both pilots' controls sit on is one panel (the owner, 2026-12-21; until
    /// then twelve were split, owner 2026-10-27).</summary>
    private static readonly Dictionary<string, (string Shared, string Captain, string FirstOfficer)> SidePanels = new(StringComparer.Ordinal)
    {
        ["Oxygen Masks"] = ("Observer Oxygen Masks", "Captain Oxygen Mask", "First Officer Oxygen Mask"),
    };

    /// <summary>The order of each section's panels: as the First Officer's flows first touch them (A350FlowDefinitions: the cockpit
    /// preparation's electrics, ADIRS, oxygen, fire test, recorder, lights and signs, then anti ice, air, APU and fuel), then the
    /// panels no flow touches (the owner, 2026-12-21: "not in checklist order ... a lot of searching"); Interior Lighting stands beside
    /// Exterior Lighting. Wipers stands after Signs, never first, though the flow touches the wipers first (the owner, 2026-12-21:
    /// "that part of the FO flow is just a safety check"). A panel listed here belongs to that section whatever iniBuilds' area (the ISIS, filed under the pedestal, is the
    /// Instrument section's; the HUD's cover and combiner, filed under the cockpit, the Glareshield's; the pedestal's printer the
    /// Cockpit's). A panel not named here follows them in cockpit file order.</summary>
    private static readonly Dictionary<string, List<string>> PanelOrder = new(StringComparer.Ordinal)
    {
        ["Overhead"] = new()
        {
            "ELEC", "ADIRS", "Oxygen", "Fire", "Recorder and ELT", "Exterior Lighting", "Interior Lighting", "Signs", "Wipers",
            "Anti Ice", "Air", "APU", "Fuel", "Calls", "Pressurization", "Ventilation", "Cargo Air", "Hydraulics",
            "Flight Control Computers", "Engine FADEC and Manual Start", "Cargo and Cabin Smoke", "Evacuation", "Surveillance",
            "Cabin", "OIS", "Maintenance",
        },
        ["Glareshield"] = new() { "FCU", "EFIS Captain", "EFIS First Officer", "Warnings", "HUD", "Loudspeakers and Table Lights" },
        ["Instrument"] = new()
        {
            "Gear", "Autobrake", "ISIS", "SND", "Source Switching", "Display Power", A350DisplayLight.Panel, "Captain Side Panel",
            "First Officer Side Panel",
        },
        ["Pedestal"] = new()
        {
            // Each RMP its tuning panel, then its audio panel (A350RmpTuning).
            "Flaps and Brakes", "Speed Brake", "Engines", "Thrust Levers", "ECAM Control Panel", "Trim", "Weather Radar", "Transponder",
            "Captain RMP", "Captain RMP audio", "First Officer RMP", "First Officer RMP audio", "RMP 3", "RMP 3 audio",
            "Display Transfer", "Cockpit Lighting", "Emergency Descent",
        },
        ["Cockpit"] = new()
        {
            "Doors and Hatches", "Sun Shades", "Captain Oxygen Mask", "First Officer Oxygen Mask", "Observer Oxygen Masks",
            "Sidesticks and Tillers", "Captain Seat", "First Officer Seat", "Observer Seat", "Tables", "EFB", "Printer and Pen",
        },
        ["Exterior"] = new() { "Ground Services", "Service Hatches", "Gear Bays", "Engine Cowlings and Covers", "Refuel" },
    };

    /// <summary>A section's panels in order: <see cref="PanelOrder"/>.</summary>
    private static List<string> OrderOf(string section) => PanelOrder.TryGetValue(section, out var order) ? order : new List<string>();

    /// <summary>Where a row stands in its panel by whose it is: the rows both pilots share first, then the captain's, then the first
    /// officer's, each group in cockpit file order (the order the split panels stood in until 2026-12-21). By the row's name, as
    /// <see cref="PanelFor"/> reads a side.</summary>
    internal static int SideRank(string name) =>
        name.StartsWith("Captain ", StringComparison.Ordinal) ? 1
        : name.StartsWith("First officer ", StringComparison.Ordinal) ? 2
        : 0;

    /// <summary>The words of a temperature selector's eleven bands, by the knob's value (0, 10 ... 100): the aircraft's own tooltip's
    /// (A350_Interior.behavior.xml, 2.0.0: <c>(L:INI_TEMP_KNOB1) 0 &gt;= if{ '18 C' } ... 10 &gt;= if{ '19.2 C' }</c>), which is all the
    /// cockpit says of the knob's setting. A list, not a slider, whose bare 0 to 100 says no temperature (the owner, 2026-12-21).</summary>
    private static Dictionary<double, string> Bands(params string[] words) =>
        words.Select((word, i) => (Value: i * 10.0, word)).ToDictionary(b => b.Value, b => b.word);

    /// <summary>The temperature selectors (<see cref="Bands"/>), by short id: the cockpit's, the cabin's (its first position hands the
    /// cabin to the purser's panel, PURS SEL), the forward and bulk cargo holds'.</summary>
    internal static readonly Dictionary<string, Dictionary<double, string>> TemperatureSelectors = new(StringComparer.Ordinal)
    {
        ["AIR_TEMP_COCKPIT"] = Bands("18 C", "19.2 C", "20.4 C", "21.6 C", "22.8 C", "24 C", "25.2 C", "26.4 C", "27.6 C", "28.8 C", "30 C"),
        ["AIR_TEMP_CABIN"] = Bands("PURS SEL", "18 C", "19.3 C", "20.6 C", "21.9 C", "23.2 C", "24.5 C", "25.8 C", "27.1 C", "28.4 C", "30 C"),
        ["CARGO_AIR_COND_FWD_TEMP"] = Bands("5 C", "7 C", "9 C", "11 C", "13 C", "15 C", "17 C", "19 C", "21 C", "23 C", "25 C"),
        ["CARGO_AIR_COND_BULK_TEMP"] = Bands("5 C", "7 C", "9 C", "11 C", "13 C", "15 C", "17 C", "19 C", "21 C", "23 C", "25 C"),
    };

    /// <summary>A temperature selector's band for a knob value: the highest band at or under it, the tooltip's own rule
    /// (<c>value 30 &gt;=</c>), so a knob the mouse left at 35 reads its band's "21.6 C".</summary>
    public static double TemperatureBand(double knob) => Math.Clamp(Math.Floor((knob + 1e-6) / 10), 0, 10) * 10;

    /// <summary>The unit every slider row's panel label says: the aircraft's tooltips show each as a percentage ("45.0%"), the lights,
    /// the volumes and the two main sun shades alike. The row's name elsewhere stays without it.</summary>
    public const string SliderUnit = "percent";

    /// <summary>Names for controls whose tooltip title is wrong or shared: iniBuilds titles the engine bleeds
    /// "HOT AIR 1/2" (the hot-air buttons' own titles), engine 2's FADEC ground power "ENG 1", and gives both
    /// wipers, both rain repellents and the four engine fire agents one title per pair.</summary>
    internal static readonly Dictionary<string, string> NameOverrides = new(StringComparer.Ordinal)
    {
        // The pilots' tablets and the HUD's visor (2.0.0): the tooltips' titles say EFB in capitals or nothing at all.
        ["EFB_HIDE_L"] = "Captain EFB visibility", ["EFB_HIDE_R"] = "First officer EFB visibility",
        ["INT_USB_L"] = "Captain EFB charging cable", ["INT_USB_R"] = "First officer EFB charging cable",
        ["HUD_VISOR_CPT_HIDE"] = "Captain HUD visor", ["HUD_VISOR_FO_HIDE"] = "First officer HUD visor",
        // The refuel panel (2.0.0), its tooltips empty: named by its placards. "Refuel panel mode", as Ground Services has a "Refuel mode selector".
        ["FUEL_PANEL_POWER_SUPPLY_GUARD"] = "Refuel panel power supply guard", ["FUEL_PANEL_POWER_SUPPLY"] = "Refuel panel power supply",
        ["FUEL_PANEL_MODE_SELECT"] = "Refuel panel mode",
        ["FUEL_PANEL_L"] = "Left wing refuel valve", ["FUEL_PANEL_CTR"] = "Center refuel valve", ["FUEL_PANEL_R"] = "Right wing refuel valve",
        ["FUEL_PANEL_SHUTOFF_TEST_GUARD"] = "Refuel shutoff test guard", ["FUEL_PANEL_SHUTOFF_TEST"] = "Refuel shutoff test",
        ["FUEL_PANEL_APU_EMER_GUARD"] = "APU emergency shutdown guard", ["FUEL_PANEL_APU_EMER"] = "APU emergency shutdown",
        // Cockpit section: each seat's oxygen mask by seat; the sun shades by place; the HUD units as covers and units.
        ["COCKPIT_DOOR_LOCK"] = "Cockpit door lock",
        ["COCKPIT_DOOR_HANDLE_BASE_CS"] = "Cockpit door",
        ["AVBAY_HATCH_CS"] = "Avionics bay hatch",
        ["CPT_VISOR_MAIN"] = "Captain sun shade",
        ["CPT_VISOR_SIDE"] = "Captain side sun shade",
        ["CPT_VISOR_BACK"] = "Captain rear sun shade",
        ["FO_VISOR_MAIN"] = "First officer sun shade",
        ["FO_VISOR_SIDE"] = "First officer side sun shade",
        ["FO_VISOR_BACK"] = "First officer rear sun shade",
        ["CTR_VISOR_MAIN_HANDLE"] = "Center sun shade",
        ["HUD_LEFT"] = "Captain HUD cover",
        ["HUD_RIGHT"] = "First officer HUD cover",
        // The handle deploys the combiner (named so, not "Captain HUD", the glareshield's HUD key panel).
        ["HUD_HANDLE_LEFT"] = "Captain HUD combiner",
        ["HUD_HANDLE_RIGHT"] = "First officer HUD combiner",
        ["CPT_TILLER_DISCO"] = "Captain tiller",
        ["FO_TILLER_DISCO"] = "First officer tiller",
        ["LIGHTS_DOME_OVERRIDE"] = "Dome light override",
        ["PRINTER_PAPER_SIDE_1_CS"] = "Torn paper put away",
        ["A350_INT_INI_PEN"] = "Pen",
        // 1.2.8 renamed the masks' input events (OXY_<seat>_<part>; the observers 1 and 2): the stowage, N/100%, PRESS TO TEST
        // (MAIN), the emergency pressure selector (KNOB, NORMAL or EMERGENCY) and its push to test (KNOB_PUSH).
        ["OXY_CPT_HATCH"] = "Captain oxygen mask stowage",
        ["OXY_CPT_N"] = "Captain oxygen N/100%",
        ["OXY_CPT_MAIN"] = "Captain oxygen mask test",
        ["OXY_CPT_KNOB"] = "Captain oxygen emergency pressure",
        ["OXY_CPT_KNOB_PUSH"] = "Captain oxygen emergency pressure test",
        ["OXY_FO_HATCH"] = "First officer oxygen mask stowage",
        ["OXY_FO_N"] = "First officer oxygen N/100%",
        ["OXY_FO_MAIN"] = "First officer oxygen mask test",
        ["OXY_FO_KNOB"] = "First officer oxygen emergency pressure",
        ["OXY_FO_KNOB_PUSH"] = "First officer oxygen emergency pressure test",
        ["OXY_1_HATCH"] = "Third occupant oxygen mask stowage",
        ["OXY_1_N"] = "Third occupant oxygen N/100%",
        ["OXY_1_MAIN"] = "Third occupant oxygen mask test",
        ["OXY_1_KNOB"] = "Third occupant oxygen emergency pressure",
        ["OXY_1_KNOB_PUSH"] = "Third occupant oxygen emergency pressure test",
        ["OXY_2_HATCH"] = "Fourth occupant oxygen mask stowage",
        ["OXY_2_N"] = "Fourth occupant oxygen N/100%",
        ["OXY_2_MAIN"] = "Fourth occupant oxygen mask test",
        ["OXY_2_KNOB"] = "Fourth occupant oxygen emergency pressure",
        ["OXY_2_KNOB_PUSH"] = "Fourth occupant oxygen emergency pressure test",
        // Pedestal: the A380's ECAM and lever words; the cockpit's own legends elsewhere; each weather radar knob's push
        // (AUTO MODE) and pull (MANUAL MODE) by what they select.
        ["ENG_MASTER_MODE"] = "Engine mode selector",
        ["ENG_MASTER_1"] = "ENG 1 master",
        ["ENG_MASTER_2"] = "ENG 2 master",
        ["ENG_THROTTLE_ATHR_DISC_LEFT"] = "Left A/THR disconnect",
        ["ENG_THROTTLE_ATHR_DISC_RIGHT"] = "Right A/THR disconnect",
        ["EMER_DESCENT"] = "Emergency descent",
        ["PARK_BRK_ACCU_REINFLATE"] = "Brake accumulator reinflate",
        ["GRAVITY_GEAR_COVER"] = "Gravity gear extension cover",
        ["GRAVITY_GEAR_GUARD_1"] = "Gravity gear extension guard 1",
        ["GRAVITY_GEAR_GUARD_2"] = "Gravity gear extension guard 2",
        ["GRAVITY_GEAR_HANDLE"] = "Gravity gear extension",
        ["PITCH_TRIM_LEFT"] = "Left pitch trim",
        ["PITCH_TRIM_RIGHT"] = "Right pitch trim",
        ["ECAM_ENG"] = "ECAM ENG",
        ["ECAM_APU"] = "ECAM APU",
        ["ECAM_BLEED"] = "ECAM BLEED",
        ["ECAM_COND"] = "ECAM COND",
        ["ECAM_PRESS"] = "ECAM PRESS",
        ["ECAM_DOOR"] = "ECAM DOOR",
        ["ECAM_ELAC"] = "ECAM EL/AC",
        ["ECAM_ELDC"] = "ECAM EL/DC",
        ["ECAM_FUEL"] = "ECAM FUEL",
        ["ECAM_WHEEL"] = "ECAM WHEEL",
        ["ECAM_HYD"] = "ECAM HYD",
        ["ECAM_FCTL"] = "ECAM F/CTL",
        ["ECAM_ALL"] = "ECAM all",
        ["ECAM_STS"] = "ECAM status",
        ["ECAM_VIDEO"] = "ECAM video",
        ["ECAM_ABN"] = "ECAM abnormal proc",
        ["ECAM_DEFRD"] = "ECAM deferred proc",
        ["ECAM_DISPCH"] = "ECAM dispatch",
        ["ECAM_MORE"] = "ECAM more",
        ["ECAM_TO_CONFIG"] = "ECAM T.O config",
        ["ECAM_EMER_CANCEL"] = "ECAM emergency cancel",
        ["ECAM_EMER_CANCEL_GUARD"] = "ECAM emergency cancel guard",
        ["ECAM_CLEAR_LEFT"] = "Captain ECAM clear",
        ["ECAM_CLEAR_RIGHT"] = "First officer ECAM clear",
        ["ECAM_CHECKLIST_LEFT"] = "Captain ECAM checklist",
        ["ECAM_CHECKLIST_RIGHT"] = "First officer ECAM checklist",
        ["ECAM_RCL_LAST"] = "ECAM recall last",
        ["ECAM_RCL_ALL"] = "ECAM recall all",
        ["ECAM_SCROLL_L"] = "Captain ECAM wheel",
        ["ECAM_SCROLL_R"] = "First officer ECAM wheel",
        ["ECAM_SD_KNOB"] = "SD knob",
        ["ECAM_SD_KNOB_PUSH"] = "SD knob push",
        ["WXR_SYS_1"] = "Weather radar system 1",
        ["WXR_SYS_2"] = "Weather radar system 2",
        ["XPDR_SYS_1"] = "Transponder system 1",
        ["XPDR_SYS_2"] = "Transponder system 2",
        ["TCAS_ABV"] = "TCAS above",
        ["TCAS_BLW"] = "TCAS below",
        ["TCAS_TA_ONLY"] = "TCAS TA only",
        ["TAWS_GS_MODE_OFF"] = "TAWS G/S mode",
        ["CKPT_DOOR"] = "Cockpit door switch",
        ["CKPT_LT_DOME"] = "Dome light",
        ["CKPT_LT_FLOOD"] = "Flood light",
        ["CKPT_LT_INTEG"] = "Integral light",
        ["CKPT_LT_DU_MASTER_BRT"] = "DU master brightness",
        ["CKPT_LT_DU_MASTER_INHIBIT"] = "DU master",
        ["OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT"] = "Captain OIS on center",
        ["OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_RIGHT"] = "First officer OIS on center",
        ["OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT"] = "Captain display cycle",
        ["OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_RIGHT"] = "First officer display cycle",
        ["PRINTER_PAPER_PED"] = "Printer paper tear off",
        ["WXR_ELEV_LEFT"] = "Captain weather radar elevation",
        ["WXR_ELEV_LEFT_PUSH"] = "Captain weather radar elevation auto",
        ["WXR_ELEV_LEFT_PULL"] = "Captain weather radar elevation manual",
        ["WXR_ELEV_RIGHT"] = "First officer weather radar elevation",
        ["WXR_ELEV_RIGHT_PUSH"] = "First officer weather radar elevation auto",
        ["WXR_ELEV_RIGHT_PULL"] = "First officer weather radar elevation manual",
        ["WXR_GAIN_LEFT"] = "Captain weather radar gain",
        ["WXR_GAIN_LEFT_PUSH"] = "Captain weather radar gain auto",
        ["WXR_GAIN_LEFT_PULL"] = "Captain weather radar gain manual",
        ["WXR_GAIN_RIGHT"] = "First officer weather radar gain",
        ["WXR_GAIN_RIGHT_PUSH"] = "First officer weather radar gain auto",
        ["WXR_GAIN_RIGHT_PULL"] = "First officer weather radar gain manual",
        ["WXR_VD_AZIM_LEFT"] = "Captain weather radar VD azimuth",
        ["WXR_VD_AZIM_LEFT_PUSH"] = "Captain weather radar VD azimuth auto",
        ["WXR_VD_AZIM_LEFT_PULL"] = "Captain weather radar VD azimuth manual",
        ["WXR_VD_AZIM_RIGHT"] = "First officer weather radar VD azimuth",
        ["WXR_VD_AZIM_RIGHT_PUSH"] = "First officer weather radar VD azimuth auto",
        ["WXR_VD_AZIM_RIGHT_PULL"] = "First officer weather radar VD azimuth manual",
        ["AIR_ENG_BLEED_1"] = "ENG 1 bleed",
        ["AIR_ENG_BLEED_2"] = "ENG 2 bleed",
        ["MAINT_ENG_FADEC_GND_POWER_2"] = "ENG 2 FADEC GND PWR",
        ["WIPER_LEFT"] = "Captain wiper",
        ["WIPER_RIGHT"] = "First officer wiper",
        ["WIPER_RAIN_RPLNT_LEFT"] = "Captain rain repellent",
        ["WIPER_RAIN_RPLNT_RIGHT"] = "First officer rain repellent",
        ["FIRE_ENG_1_AGENT_1"] = "ENG 1 agent 1",
        ["FIRE_ENG_1_AGENT_2"] = "ENG 1 agent 2",
        ["FIRE_ENG_2_AGENT_1"] = "ENG 2 agent 1",
        ["FIRE_ENG_2_AGENT_2"] = "ENG 2 agent 2",
        ["FIRE_APU_AGENT"] = "APU agent",
        ["3RD_OCCPT_CONSOLE_BRT"] = "Third occupant console light",
        ["3RD_OCCPT_READING_BRT"] = "Third occupant reading light",
        ["4RD_OCCPT_READING_BRT"] = "Fourth occupant reading light",
        ["LIGHTS_INT_COAT_STWG"] = "Coat stowage light",
        // Calls and Evacuation: the rest-area calls named for whom they call (CCRC, FCRC), the EVAC rows by their panel.
        ["CALLS_CAB_REST"] = "Cabin crew rest",
        ["CALLS_FLT_REST"] = "Flight crew rest",
        // Ctrl+M and the announcements are one flat list: a row's name says its system without its panel (the A380's).
        ["CALLS_PURS"] = "Purser call", ["CALLS_AFT"] = "Aft call", ["CALLS_ALL"] = "All call", ["CALLS_EXIT"] = "Exit call",
        ["CALLS_FWD"] = "Fwd call", ["CALLS_MID"] = "Mid call", ["CALLS_EMER"] = "EMER call",
        ["EVAC_COMMAND"] = "EVAC command",
        ["EVAC_HORN_OFF"] = "EVAC horn off",
        ["EVAC_CAPT_PURS"] = "EVAC CAPT and PURS",
        // Recorder: the CVR's two buttons carry only "TEST" and "ERASE"; placard abbreviations kept as printed.
        ["RCD_RCDR_GND_CTRL"] = "RCDR GND CTL",
        ["CVR_TEST"] = "CVR test",
        ["CVR_ERASE"] = "CVR erase",
        // Emergency electrical power: iniBuilds titles the EMER GEN button after its FAULT light.
        ["EMER_ELEC_RAT"] = "RAT MAN ON",
        ["EMER_ELEC_GEN_FAULT"] = "EMER GEN",
        // Fuel jettison: the panel's two buttons are ARM and ACTIVE (iniBuilds: "ACTIVATE").
        ["JETTISON_ACTIVE"] = "Fuel jettison active",
        // Flight controls: the computers by their own names ("F/CTL PRIM 1" reads as a fraction).
        ["FCTL_PRIM_1"] = "PRIM 1", ["FCTL_PRIM_2"] = "PRIM 2", ["FCTL_PRIM_3"] = "PRIM 3",
        ["FCTL_SEC_1"] = "SEC 1", ["FCTL_SEC_2"] = "SEC 2", ["FCTL_SEC_3"] = "SEC 3",
        // ADIRS: iniBuilds titles the three mode selectors "ADR n MODE SELECTOR".
        ["IRS_MODE_1"] = "ADIRS 1", ["IRS_MODE_2"] = "ADIRS 2", ["IRS_MODE_3"] = "ADIRS 3",
        // Lights and signs: placard abbreviations spoken whole.
        ["LIGHTS_EXT_LANDING"] = "Landing lights", ["LIGHTS_EXT_BEACON"] = "Beacon light", ["LIGHTS_EXT_LOGO"] = "Logo lights",
        ["LIGHTS_EXT_NAV"] = "Nav lights", ["LIGHTS_EXT_NOSE"] = "Nose light", ["LIGHTS_EXT_STROBE"] = "Strobe lights",
        ["LIGHTS_EXT_WING"] = "Wing lights",
        ["APU_MASTER_SWITCH"] = "APU master switch", ["APU_START"] = "APU start",
        ["OXYGEN_CREW_SUPPLY"] = "Crew oxygen supply",
        ["CARGO_AIR_COND_HEATER"] = "Cargo heater",
        ["LIGHTS_INT_ANN_LT"] = "Annunciator light",
        ["LIGHTS_INT_STBY_COMPASS"] = "Standby compass light",
        ["SIGNS_EMER_EXIT"] = "EMER exit light",
        ["SIGNS_NO_SMOKING"] = "No smoking and no PED",
        ["ANTI_ICE_PROBE_WINDOW_HEAT"] = "Probe and window heat",
        // Cabin pressure: the manual targets, without "TRGT SEL".
        ["CABIN_PRESS_ALTITUDE_TARGET"] = "Cabin altitude target",
        ["CABIN_PRESS_VS_TARGET"] = "Cabin V/S target",
        ["CABIN_PRESS_ALTITUDE_MODE"] = "Cabin altitude mode",
        // Air conditioning: "XBLEED", "COCKPIT SEL", "CABIN SEL", "AIR FLOW SEL" spoken whole.
        ["AIR_X_BLEED"] = "Crossbleed",
        ["AIR_TEMP_COCKPIT"] = "Cockpit temperature",
        ["AIR_TEMP_CABIN"] = "Cabin temperature",
        ["AIR_FLOW"] = "Air flow",
        // Electrical: placard abbreviations kept in capitals so a reader spells them as printed.
        ["ELEC_EXT_1"] = "EXT 1", ["ELEC_EXT_2"] = "EXT 2",
        ["ELEC_GEN_1A"] = "GEN 1A", ["ELEC_GEN_1B"] = "GEN 1B", ["ELEC_GEN_2A"] = "GEN 2A", ["ELEC_GEN_2B"] = "GEN 2B",
        ["ELEC_GEN_APU"] = "APU GEN",
        ["ELEC_IDG_1A"] = "DRIVE 1A", ["ELEC_IDG_1B"] = "DRIVE 1B", ["ELEC_IDG_2A"] = "DRIVE 2A", ["ELEC_IDG_2B"] = "DRIVE 2B",
        ["ELEC_PAX_SYS"] = "PAX SYS",
        ["ELEC_SIDE_ISOL"] = "Side 1 and 2 isolation",
        // Fuel: each wing tank's main and standby pump, side first ([VAR-1]).
        ["FUEL_PUMP_LEFT_TANK_MAIN"] = "Left main pump", ["FUEL_PUMP_LEFT_TANK_STBY"] = "Left standby pump",
        ["FUEL_PUMP_RIGHT_TANK_MAIN"] = "Right main pump", ["FUEL_PUMP_RIGHT_TANK_STBY"] = "Right standby pump",
        ["FUEL_PUMP_CTR_TANK_LEFT"] = "Center left pump", ["FUEL_PUMP_CTR_TANK_RIGHT"] = "Center right pump",
        ["FUEL_TANK_TRANSFER_LEFT"] = "Left fuel transfer", ["FUEL_TANK_TRANSFER_RIGHT"] = "Right fuel transfer",
        ["FUEL_CTR_TANK_FEED"] = "Center tank feed",
        ["VENT_AVNCS_EXTRACT"] = "Avionics extract", ["VENT_CABIN_FANS"] = "Cabin fans", ["VENT_COOLING"] = "Avionics cooling",
        // FCU: placards as printed; each knob by what it sets, its push and pull apart; the two sides' twins by side.
        ["FCU_AP_1"] = "AP 1", ["FCU_AP_2"] = "AP 2", ["FCU_ATHR"] = "A/THR", ["FCU_FD"] = "FD", ["FCU_LOC"] = "LOC",
        ["FCU_APPR"] = "APPR", ["FCU_ALT"] = "ALT", ["FCU_SPD_MACH"] = "SPD/MACH", ["FCU_TRK_FPA"] = "HDG-V/S / TRK-FPA",
        ["FCU_METER"] = "Metric altitude", ["FCU_TRUE_MAG"] = "TRUE/MAG",
        ["FCU_SPD_KNOB_PUSH"] = "Speed knob push", ["FCU_SPD_KNOB_PULL"] = "Speed knob pull", ["FCU_SPD_KNOB"] = "Speed knob",
        ["FCU_HDG_KNOB_PUSH"] = "Heading knob push", ["FCU_HDG_KNOB_PULL"] = "Heading knob pull", ["FCU_HDG_KNOB"] = "Heading knob",
        ["FCU_ALT_KNOB_PUSH"] = "Altitude knob push", ["FCU_ALT_KNOB_PULL"] = "Altitude knob pull", ["FCU_ALT_KNOB"] = "Altitude knob",
        ["FCU_VS_KNOB_PUSH"] = "V/S knob push", ["FCU_VS_KNOB_PULL"] = "V/S knob pull", ["FCU_VS_KNOB"] = "V/S knob",
        ["FCU_ALT_SELECTOR"] = "Altitude 100/1000 selector",
        ["FCU_CHRONO_LEFT"] = "Captain chrono", ["FCU_CHRONO_RIGHT"] = "First officer chrono",
        ["FCU_LOUD_SPEAKER_LEFT"] = "Captain loudspeaker", ["FCU_LOUD_SPEAKER_RIGHT"] = "First officer loudspeaker",
        ["FCU_HUD_BRIGHTNESS_LEFT"] = "Captain HUD brightness", ["FCU_HUD_BRIGHTNESS_RIGHT"] = "First officer HUD brightness",
        ["FCU_HUD_XWIND_LEFT"] = "Captain HUD crosswind mode", ["FCU_HUD_XWIND_RIGHT"] = "First officer HUD crosswind mode",
        ["INSTRUMENT_FCU_HUD_DECLUTTER_LEFT_IE_ID"] = "Captain HUD declutter",
        ["INSTRUMENT_FCU_HUD_DECLUTTER_RIGHT_IE_ID"] = "First officer HUD declutter",
        ["FCU_MASTER_CAUTION_LEFT"] = "Captain master caution", ["FCU_MASTER_CAUTION_RIGHT"] = "First officer master caution",
        ["FCU_MASTER_WARNING_LEFT"] = "Captain master warning", ["FCU_MASTER_WARNING_RIGHT"] = "First officer master warning",
        ["FCU_AUTO_LAND_LEFT"] = "Captain autoland", ["FCU_AUTO_LAND_RIGHT"] = "First officer autoland",
        ["FCU_ATC_MSG_LEFT"] = "Captain ATC message", ["FCU_ATC_MSG_RIGHT"] = "First officer ATC message",
        ["FCU_SLIDING_TABLE_BRT_LEFT"] = "Captain sliding table light", ["FCU_SLIDING_TABLE_BRT_RIGHT"] = "First officer sliding table light",
        ["FCU_DISPLAY_BRT"] = "FCU display brightness", ["FCU_INTEG_BRT"] = "FCU integral lighting",
        // EFIS control panels: each side's twin by side; the filter buttons by their placard.
        ["EFIS_MODE_LEFT"] = "Captain ND mode", ["EFIS_RANGE_LEFT"] = "Captain ND range",
        // The baro knob's push and pull by what they do, iniBuilds' tooltips (PUSH "STD VALUE", PULL "SET QNH"): the
        // A320's opposite, so the name must say it (live 2026-10-28, a pull for STD set nothing).
        ["EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH"] = "Captain baro STD (push)", ["EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL"] = "Captain baro QNH (pull)",
        ["EFIS_QNH_PRESSURE_SELECTOR_LEFT"] = "Captain baro knob", ["EFIS_QNH_UNIT_SELECTOR_LEFT"] = "Captain baro unit",
        ["EFIS_TSK_1_LEFT"] = "Captain CSTR", ["EFIS_TSK_2_LEFT"] = "Captain WPT", ["EFIS_TSK_3_LEFT"] = "Captain VORD",
        ["EFIS_TSK_4_LEFT"] = "Captain NDB", ["EFIS_TSK_5_LEFT"] = "Captain ARPT",
        ["EFIS_BSK_1_LEFT"] = "Captain VOR 1", ["EFIS_BSK_2_LEFT"] = "Captain WX", ["EFIS_BSK_3_LEFT"] = "Captain TERR",
        ["EFIS_BSK_4_LEFT"] = "Captain TRAF", ["EFIS_BSK_5_LEFT"] = "Captain VOR 2",
        ["EFIS_LS_LEFT"] = "Captain LS", ["EFIS_TAXI_LEFT"] = "Captain taxi", ["EFIS_VV_LEFT"] = "Captain VV",
        ["EFIS_MODE_RIGHT"] = "First officer ND mode", ["EFIS_RANGE_RIGHT"] = "First officer ND range",
        ["EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PUSH"] = "First officer baro STD (push)",
        ["EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PULL"] = "First officer baro QNH (pull)",
        ["EFIS_QNH_PRESSURE_SELECTOR_RIGHT"] = "First officer baro knob", ["EFIS_QNH_UNIT_SELECTOR_RIGHT"] = "First officer baro unit",
        ["EFIS_TSK_1_RIGHT"] = "First officer CSTR", ["EFIS_TSK_2_RIGHT"] = "First officer WPT", ["EFIS_TSK_3_RIGHT"] = "First officer VORD",
        ["EFIS_TSK_4_RIGHT"] = "First officer NDB", ["EFIS_TSK_5_RIGHT"] = "First officer ARPT",
        ["EFIS_BSK_1_RIGHT"] = "First officer VOR 1", ["EFIS_BSK_2_RIGHT"] = "First officer WX", ["EFIS_BSK_3_RIGHT"] = "First officer TERR",
        ["EFIS_BSK_4_RIGHT"] = "First officer TRAF", ["EFIS_BSK_5_RIGHT"] = "First officer VOR 2",
        ["EFIS_LS_RIGHT"] = "First officer LS", ["EFIS_TAXI_RIGHT"] = "First officer taxi", ["EFIS_VV_RIGHT"] = "First officer VV",
        // Cargo, ground hydraulics, cabin, OIS, surveillance and maintenance: abbreviations spoken whole.
        ["CARGO_AIR_COND_AFT_ISOL_VALVE"] = "Aft isolation valves",
        ["CARGO_AIR_COND_FWD_ISOL_VALVE"] = "Forward isolation valves",
        ["CARGO_AIR_COND_BULK_ISOL_VALVE"] = "Bulk isolation valves",
        ["CARGO_AIR_COND_BULK_TEMP"] = "Bulk temperature", ["CARGO_AIR_COND_FWD_TEMP"] = "Forward temperature",
        ["CARGO_SMOKE_AGENT_TO_FWD"] = "Agent to forward", ["CARGO_SMOKE_AGENT_TO_AFT"] = "Agent to aft",
        ["GND_HYD_GREEN_ELEC_PUMP"] = "Green electric pump", ["GND_HYD_YELLOW_ELEC_PUMP"] = "Yellow electric pump",
        ["GND_HYD_GREEN_ELEC_PUMP_AUTO"] = "Green electric pump override",
        ["GND_HYD_YELLOW_ELEC_PUMP_AUTO"] = "Yellow electric pump override",
        ["CABIN_MOBILE_COM"] = "Mobile communication",
        ["OIS_CAB_DATA"] = "Cabin data to OIS", ["OIS_TO_ANVCS"] = "OIS data to avionics",
        ["SURV_TO_SURV"] = "Takeoff surveillance",
        ["MAINT_APU_ECON_MODE"] = "APU economy mode",
        ["MAINT_CKPT_DOOR_LOCKG_SYS"] = "Cockpit door locking system",
        ["MAINT_COM_GND_CONNECTION"] = "COM ground connection",
        ["MAINT_ELEC_REMOTE_CB_CTRL"] = "ELEC remote circuit breaker control",
        ["MAINT_GROUND_HF_DATALINK"] = "Ground HF datalink",
        ["MAINT_SVCE_INT_OVRD"] = "Service interphone override",
        ["MAINT_TOW_ON_BAT_POWER"] = "Towing on battery",
        // Instrument panel: the A380's names where it has the control (Gear lever, Anti-skid), the placards elsewhere.
        ["LDG_LEVER"] = "Gear lever", ["LDG_ANTI_SKID"] = "Anti-skid",
        ["LDG_RWY_COND_BRK_ACTION_SELECTOR_PUSH"] = "Runway condition knob push",
        ["LDG_RWY_COND_BRK_ACTION_SELECTOR_PULL"] = "Runway condition knob pull",
        ["LDG_RWY_COND_BRK_ACTION_MODE_SELECTOR"] = "Runway condition or braking action",
        ["LDG_AUTO_BRK"] = "A/BRK",
        ["ADIRS_FMS_FMS_SELECTOR"] = "FMS source", ["ADIRS_FMS_AIR_DATA_SELECTOR"] = "Air data source",
        // Display power: each key by the display unit its own code powers (2.0.0: INI_DU_OUTER_L_PWR, INI_DU_INNER_L_PWR,
        // INI_DU_CENTER_UPPER_PWR, INI_DU_CENTER_LOWER_PWR, INI_DU_INNER_R_PWR, INI_DU_OUTER_R_PWR), not by what the unit
        // shows, which a display cycle or OIS on center changes; every key's tooltip is "ON/OFF".
        ["DISPLAY_OIS_LEFT_PWR"] = "Captain outer display", ["DISPLAY_OIS_RIGHT_PWR"] = "First officer outer display",
        ["DISPLAY_EFIS_LEFT_PWR"] = "Captain inner display", ["DISPLAY_EFIS_RIGHT_PWR"] = "First officer inner display",
        ["DISPLAY_PFDND_MFD_PWR"] = "Center lower display", ["DISPLAY_SD_PWR"] = "Center upper display",
        // Side and individual panels: each side's name carries its side, as the glareshield's twins do (Ctrl+M lists both).
        ["MIP_PEDAL_LT_LEFT"] = "Captain pedal light", ["MIP_PEDAL_LT_RIGHT"] = "First officer pedal light",
        ["OIS_AVNCS_OIS_LEFT"] = "Captain OIS switch", ["OIS_AVNCS_OIS_RIGHT"] = "First officer OIS switch",
        ["OIS_VIEW_OFFSIDE_LEFT"] = "Captain OIS view offside", ["OIS_VIEW_OFFSIDE_RIGHT"] = "First officer OIS view offside",
        ["MIP_CONSOLE_BRT_LEFT"] = "Captain console light", ["MIP_CONSOLE_BRT_RIGHT"] = "First officer console light",
        ["MIP_MAP_BRT_LEFT"] = "Captain map light", ["MIP_MAP_BRT_RIGHT"] = "First officer map light",
        ["INDIV_LAT_VENT_DEFOG_LEFT"] = "Captain lateral vent and defog", ["INDIV_LAT_VENT_DEFOG_RIGHT"] = "First officer lateral vent and defog",
        ["INDIV_FOOT_VENT_LEFT"] = "Captain foot vent", ["INDIV_FOOT_VENT_RIGHT"] = "First officer foot vent",
        ["INDIV_HEATER_LEFT"] = "Captain heater", ["INDIV_HEATER_RIGHT"] = "First officer heater",
        // The ISIS units' keys by their unit (the ISIS proper and the SND, both pilots' standby instruments, no side's):
        // the same keys on each, named as their placards read.
        ["ISIS_KNOB_BUTTON_1"] = "ISIS STD/CHANGE", ["ISIS_LS_1"] = "ISIS LS/DIR TO", ["ISIS_MENU_1"] = "ISIS menu",
        ["ISIS_MINUS_1"] = "ISIS minus", ["ISIS_MODE_1"] = "ISIS mode", ["ISIS_PLUS_1"] = "ISIS plus",
        ["ISIS_KNOB_1"] = "ISIS set/sel knob",
        ["ISIS_KNOB_BUTTON_2"] = "SND STD/CHANGE", ["ISIS_LS_2"] = "SND LS/DIR TO", ["ISIS_MENU_2"] = "SND menu",
        ["ISIS_MINUS_2"] = "SND minus", ["ISIS_MODE_2"] = "SND mode", ["ISIS_PLUS_2"] = "SND plus",
        ["ISIS_KNOB_2"] = "SND set/sel knob",
    };

    /// <summary>The ND mode knob's positions (2.0.0: an encoder, <c>L:INI_MAP_MODE_*_SWITCH</c>, measured 0 LS to 4 PLAN; a pick steps the
    /// knob, <see cref="A350SteppedSelector"/>).</summary>
    internal static readonly Dictionary<double, string> NdModes = new()
    {
        [0] = "Rose LS", [1] = "Rose VOR", [2] = "Rose NAV", [3] = "Arc", [4] = "Plan",
    };

    /// <summary>The ND range knob's positions (2.0.0: an encoder, <c>L:INI_MAP_RANGE_*_SWITCH</c>, measured 0 to 11): five ZOOM positions
    /// (the manual: "from a maximum of 5nm down to a minimum of 0.2nm"; the middle three are inferred), then 10 to 640 NM.</summary>
    internal static readonly Dictionary<double, string> NdRanges = new()
    {
        [0] = "Zoom 0.2 NM", [1] = "Zoom 0.5 NM", [2] = "Zoom 1 NM", [3] = "Zoom 2 NM", [4] = "Zoom 5 NM", [5] = "10 NM",
        [6] = "20 NM", [7] = "40 NM", [8] = "80 NM", [9] = "160 NM", [10] = "320 NM", [11] = "640 NM",
    };

    /// <summary>Toggles the cockpit returns by itself within a second (light tests): a row presses them, once.
    /// Live 2026-10-26: AUTOLAND's INI_AUTOLAND_LIGHT_TEST goes back to 0 on its own. Live 2026-10-30: the printer's paper, whose
    /// INI_PRINTER_TRIGGER_PAPER_TRANSFER the aircraft takes at once, tearing the paper off to beside the seat.</summary>
    internal static readonly HashSet<string> MomentaryToggles = new(StringComparer.Ordinal)
    {
        "FCU_AUTO_LAND_LEFT", "FCU_AUTO_LAND_RIGHT", "PRINTER_PAPER_PED",
    };

    /// <summary>The shorter label a row carries inside <paramref name="panel"/> when that panel already names the side its
    /// name starts with: "ND mode" for "Captain ND mode" on "EFIS Captain". A panel names "Captain" when it starts with
    /// "Captain " or ends with " Captain", "First officer" when it starts with "First Officer " or ends with
    /// " First Officer", "RMP 3" when it starts with "RMP 3"; a name that starts with that side (in any case) and a space is the rest,
    /// its first letter in upper case. A panel named for one unit drops that unit's word instead (<see cref="PanelWords"/>).
    /// Null for any other shared panel or a name that does not carry the panel's side or word, so the row keeps its full name.
    /// The full name stays everywhere else: Ctrl+M is one flat list and a background announcement must say whose switch moved
    /// ([VAR-1]).</summary>
    public static string? PanelLabelFor(string panel, string name)
    {
        string? side =
            panel.StartsWith("Captain ", StringComparison.Ordinal) || panel.EndsWith(" Captain", StringComparison.Ordinal) ? "Captain"
            : panel.StartsWith("First Officer ", StringComparison.Ordinal) || panel.EndsWith(" First Officer", StringComparison.Ordinal) ? "First officer"
            : panel.StartsWith("RMP 3", StringComparison.Ordinal) ? "RMP 3"
            : null;
        if (side is null)
            return PanelWords.TryGetValue(panel, out var word) ? WithoutPanelWord(name, word) : null;
        // Ignoring case: the display lines are named after their panels, "First Officer PFD" (final review M3).
        if (!name.StartsWith(side + " ", StringComparison.OrdinalIgnoreCase)) return null;
        string rest = name.Substring(side.Length + 1);
        if (rest.Length == 0) return null;
        return char.ToUpperInvariant(rest[0]) + rest.Substring(1);
    }

    /// <summary>The unit a panel is named for, whose word each of its rows would say again ("ECAM BLEED" on "ECAM Control
    /// Panel", "Captain weather radar gain increase" on "Weather Radar"): on that panel a row's, a light's and a status line's
    /// label leaves the word out (the owner, 2026-12-21, [A350-47]). A panel is listed only when every label still says what
    /// its row is without the word and no two read alike: "ADIRS 1" would be "1", "Captain wiper" would be "Captain".</summary>
    internal static readonly Dictionary<string, string> PanelWords = new(StringComparer.Ordinal)
    {
        ["ECAM Control Panel"] = "ECAM", ["Weather Radar"] = "Weather radar", ["HUD"] = "HUD", ["SND"] = "SND", ["ISIS"] = "ISIS",
        ["EFB"] = "EFB", ["Evacuation"] = "EVAC",
    };

    /// <summary>What is left of a name that says nothing alone, so the name stays whole: "EVAC light", never "Light"; "HUD
    /// option", never "Option".</summary>
    private static readonly HashSet<string> BareRests = new(StringComparer.OrdinalIgnoreCase) { "light", "option" };

    /// <summary><paramref name="name"/> without the panel's <paramref name="word"/>, which stands first or right after the row's
    /// pilot: "ECAM BLEED" is "BLEED", "SND menu" is "Menu" (its first letter in upper case), "Captain ECAM clear" is "Captain
    /// clear" (the panel holds both pilots' rows, so the pilot stays). Null for a name without the word there, or one the word
    /// would leave bare (<see cref="BareRests"/>).</summary>
    private static string? WithoutPanelWord(string name, string word)
    {
        string pilot = SideRank(name) switch { 1 => "Captain ", 2 => "First officer ", _ => "" };
        if (string.Compare(name, pilot.Length, word + " ", 0, word.Length + 1, StringComparison.OrdinalIgnoreCase) != 0) return null;
        string rest = name.Substring(pilot.Length + word.Length + 1);
        if (rest.Length == 0 || BareRests.Contains(rest)) return null;
        return pilot.Length > 0 ? pilot + rest : char.ToUpperInvariant(rest[0]) + rest.Substring(1);
    }

    /// <summary>Whether a toggle is pressed rather than set (<see cref="MomentaryToggles"/>).</summary>
    public static bool IsMomentary(A350Control control) => MomentaryToggles.Contains(Short(control.Id));

    /// <summary>The OIS switch's markings; declared before <see cref="PositionOverrides"/>, which reads it as it is built.</summary>
    internal static readonly Dictionary<double, string> OisSwitch = new() { [0] = "EFB", [1] = "Neutral", [2] = "AVNCS" };

    /// <summary>A tablet's and the HUD visor's two positions, declared before <see cref="PositionOverrides"/>.</summary>
    private static readonly Dictionary<double, string> Visibility = new() { [0] = "Shown", [1] = "Hidden" };

    /// <summary>A REFUEL/DEFUEL VALVES switch's placards, declared before <see cref="PositionOverrides"/>.</summary>
    private static readonly Dictionary<double, string> RefuelValve = new() { [0] = "Shut", [1] = "Open" };

    /// <summary>The baro unit selector's positions as measured on 2.0.0: 1 is hectopascals (the FCU's own baro windows read "QNH 1013"
    /// at it), 0 inches of mercury. The package's tooltip words are the other way round.</summary>
    private static readonly Dictionary<double, string> BaroUnits = new() { [0] = "in Hg", [1] = "hPa" };

    /// <summary>A row's state read from another variable than the map's <c>state_var</c>, by short id. The baro unit selectors: the map's
    /// <c>INI_Baro_Selector_HPA_n_SOUND</c> is only what the side's own last set wrote; the unit the aircraft shows, which the other side's
    /// pick moves through the link and the set compares against, is <c>XMLVAR_Baro_Selector_HPA_n</c> (measured 2026-12-19: a captain's
    /// pick moved both sides' XMLVAR, while the first officer's _SOUND stayed). Its value is the
    /// position's (1 hPa, 0 in Hg), so the row plans, shows and reads back from it alone.</summary>
    internal static readonly IReadOnlyDictionary<string, string> StateVarOverrides = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["EFIS_QNH_UNIT_SELECTOR_LEFT"] = "L:XMLVAR_Baro_Selector_HPA_1",
        ["EFIS_QNH_UNIT_SELECTOR_RIGHT"] = "L:XMLVAR_Baro_Selector_HPA_2",
    };

    /// <summary>Position words where iniBuilds' tooltip is a sentence: the switch's own markings instead.</summary>
    internal static readonly Dictionary<string, Dictionary<double, string>> PositionOverrides = new(StringComparer.Ordinal)
    {
        ["LIGHTS_EXT_NAV"] = new() { [0] = "1", [1] = "2", [2] = "Off" },
        ["LIGHTS_EXT_NOSE"] = new() { [0] = "T.O", [1] = "Taxi", [2] = "Off" },
        ["LIGHTS_INT_STBY_COMPASS"] = new() { [0] = "Compass and eye reference", [1] = "Ice indicator", [2] = "Off" },
        ["SIGNS_EMER_EXIT"] = new() { [0] = "On", [1] = "Arm", [2] = "Off" },
        ["EVAC_CAPT_PURS"] = new() { [0] = "Captain only", [1] = "Captain and purser" },
        ["ELT_GUARD"] = new() { [0] = "Closed", [1] = "Open" },   // its tooltip words are the click's action
        // The same: EMER CANCEL's release writes 0 to its guard, which shuts it (review 2026-10-29: read "Open" shut).
        ["ECAM_EMER_CANCEL_GUARD"] = new() { [0] = "Closed", [1] = "Open" },
        // The refuel panel (2.0.0) has no tooltip words: these are its placards', each matched to where the model turns the switch at
        // that value (docs/inibuilds-a350.md, "The refuel panel").
        ["FUEL_PANEL_MODE_SELECT"] = new() { [0] = "XFR", [1] = "Defuel", [2] = "Manual refuel", [3] = "Off", [4] = "Auto refuel" },
        ["FUEL_PANEL_POWER_SUPPLY"] = new() { [0] = "Normal", [1] = "Battery" },
        ["FUEL_PANEL_L"] = RefuelValve, ["FUEL_PANEL_CTR"] = RefuelValve, ["FUEL_PANEL_R"] = RefuelValve,
        ["FUEL_PANEL_POWER_SUPPLY_GUARD"] = new() { [0] = "Closed", [1] = "Open" },
        ["FUEL_PANEL_SHUTOFF_TEST_GUARD"] = new() { [0] = "Closed", [1] = "Open" },
        ["FUEL_PANEL_APU_EMER_GUARD"] = new() { [0] = "Closed", [1] = "Open" },
        ["FCU_FD"] = new() { [0] = "Off", [1] = "On" },
        ["FCU_METER"] = new() { [0] = "Off", [1] = "On" },
        ["FCU_TRUE_MAG"] = new() { [0] = "Magnetic", [1] = "True" },
        ["EFIS_MODE_LEFT"] = NdModes, ["EFIS_MODE_RIGHT"] = NdModes,
        ["EFIS_RANGE_LEFT"] = NdRanges, ["EFIS_RANGE_RIGHT"] = NdRanges,
        ["EFIS_QNH_UNIT_SELECTOR_LEFT"] = BaroUnits, ["EFIS_QNH_UNIT_SELECTOR_RIGHT"] = BaroUnits,
        ["CABIN_PRESS_ALTITUDE_MODE"] = new() { [0] = "Auto", [1] = "Man" },   // the button's MAN legend
        ["CABIN_PRESS_VS_MODE"] = new() { [0] = "Auto", [1] = "Man" },
        ["LDG_RWY_COND_BRK_ACTION_MODE_SELECTOR"] = new() { [0] = "Runway condition", [1] = "Braking action" },
        ["ADIRS_FMS_AIR_DATA_SELECTOR"] = new() { [0] = "Captain on backup", [1] = "Auto", [2] = "First officer on backup" },
        ["OIS_AVNCS_OIS_LEFT"] = OisSwitch, ["OIS_AVNCS_OIS_RIGHT"] = OisSwitch,
        // The tablets (2.0.0): the event sets INI_EFB_HIDE_CLICKSPOT_<side> (0 shown, 1 hidden) and the cable's variable
        // (0 disconnected, 1 connected); the HUD's visor INI_HUD_VISOR_<side>_HIDDEN (0 shown, 1 hidden).
        ["EFB_HIDE_L"] = Visibility, ["EFB_HIDE_R"] = Visibility,
        ["INT_USB_L"] = new() { [0] = "Disconnected", [1] = "Connected" }, ["INT_USB_R"] = new() { [0] = "Disconnected", [1] = "Connected" },
        ["HUD_VISOR_CPT_HIDE"] = Visibility, ["HUD_VISOR_FO_HIDE"] = Visibility,
        // iniBuilds' master tooltips are swapped (the OFF key reads ON): both engines running read 1 (live 2026-10-27).
        ["ENG_MASTER_1"] = new() { [0] = "Off", [1] = "On" }, ["ENG_MASTER_2"] = new() { [0] = "Off", [1] = "On" },
        // The cover's tooltip words are the click's action. The handle's tooltip reads state n as key n+1 and iniBuilds has
        // no third key, so its words come from what it does: 2 is DOWN (taken only with the cover and both guards at 1),
        // and it rests at 1, OFF (live 2026-10-27).
        ["GRAVITY_GEAR_COVER"] = new() { [0] = "Closed", [1] = "Open" },
        ["GRAVITY_GEAR_GUARD_1"] = new() { [0] = "Closed", [1] = "Open" },
        ["GRAVITY_GEAR_GUARD_2"] = new() { [0] = "Closed", [1] = "Open" },
        ["GRAVITY_GEAR_HANDLE"] = new() { [0] = "Reset", [1] = "Off", [2] = "Down" },
        // The left switch's tooltip reads Off/On, the right's NORM/X-WIND: both read the right's.
        ["FCU_HUD_XWIND_LEFT"] = new() { [0] = "Norm", [1] = "X-wind" }, ["FCU_HUD_XWIND_RIGHT"] = new() { [0] = "Norm", [1] = "X-wind" },
        // Cockpit section: the mask stowages' tooltips name the click (they rest closed at 0); the HUD handle's too (1 drew
        // the HUD); both tiller disconnects flip one INI_TILLER_DISC; locking the door closes it (its set code).
        ["COCKPIT_DOOR_LOCK"] = new() { [0] = "Unlocked", [1] = "Locked" },
        ["COCKPIT_DOOR_HANDLE_BASE_CS"] = new() { [0] = "Closed", [1] = "Open" },
        ["AVBAY_HATCH_CS"] = new() { [0] = "Closed", [1] = "Open" },
        ["HUD_HANDLE_LEFT"] = new() { [0] = "Stowed", [1] = "Deployed" },
        ["HUD_HANDLE_RIGHT"] = new() { [0] = "Stowed", [1] = "Deployed" },
        ["CPT_TILLER_DISCO"] = new() { [0] = "Connected", [1] = "Disconnected" },
        ["FO_TILLER_DISCO"] = new() { [0] = "Connected", [1] = "Disconnected" },
        ["OXY_CPT_HATCH"] = new() { [0] = "Closed", [1] = "Open" },
        ["OXY_CPT_N"] = new() { [0] = "Normal", [1] = "100%" },
        ["OXY_FO_HATCH"] = new() { [0] = "Closed", [1] = "Open" },
        ["OXY_FO_N"] = new() { [0] = "Normal", [1] = "100%" },
        ["OXY_1_HATCH"] = new() { [0] = "Closed", [1] = "Open" },
        ["OXY_1_N"] = new() { [0] = "Normal", [1] = "100%" },
        ["OXY_2_HATCH"] = new() { [0] = "Closed", [1] = "Open" },
        ["OXY_2_N"] = new() { [0] = "Normal", [1] = "100%" },
    };
}
