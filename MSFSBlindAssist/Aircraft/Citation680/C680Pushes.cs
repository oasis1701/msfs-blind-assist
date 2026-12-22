namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// One cockpit PUSH button that latches a state: the panel button (<see cref="Key"/>) a press of which does what one push
/// does in the cockpit, the state row it reads and its label shows (<see cref="StateKey"/>, the row the First Officer,
/// the hotkeys, the checklists and Ctrl+M keep using), and the model's node and template it was read from.
/// </summary>
public sealed record C680Push(string Key, string StateKey, string VendorNode, string VendorTemplate);

/// <summary>
/// The Sovereign+'s latching push buttons, each read from the package's model (SOV_Logic.xml, SOV_Subtemplates.xml,
/// 1.0.7): every one is an Asobo or vendor PUSH template (ASOBO_GT_Push_Button_Airliner / _Held, the vendor's
/// SW_SOV_ELECTRICAL_Push_LVAR / _Push_Circuit, the autopilot's ASOBO_AUTOPILOT_* pushes, SOVEREIGN_Engine_Bleed_Button
/// with INTERACTION_TYPE Push, the RunStop and Dump push templates). The owner's decision (2026-12-15): "if a button, a
/// button; if a switch, a switch": each is a button on the panel, named as the checklist names it, whose label shows the
/// state ("Left BATT: On", "APR: LOC, GS armed"), and whose press sends the cockpit click's own code
/// (<see cref="C680Commands.For"/>, [C680-1]). A real switch (a Switch_ template, a knob, a multi-state selector) stays a
/// combo box. Pure data: C680PushesTests pins each key against its node.
/// </summary>
public static class C680Pushes
{
    /// <summary>The suffix that makes a push button's key from its state row's.</summary>
    public const string Suffix = "_PUSH";

    private static C680Push P(string state, string node, string template) => new(state + Suffix, state, node, template);

    private const string PushLVar = "SW_SOV_ELECTRICAL_Push_LVAR_Template", PushCircuit = "SW_SOV_ELECTRICAL_Push_Circuit_Template",
        Airliner = "ASOBO_GT_Push_Button_Airliner", Held = "ASOBO_GT_Push_Button_Held", Composite = "ASOBO_AUTOPILOT_Composite_Template",
        RunStop = "SW_SOV_FUEL_Push_RunStop_Template";

    /// <summary>Every latching push, glareshield to right tilt panel.</summary>
    public static IReadOnlyList<C680Push> All { get; } = new[]
    {
        // ---- Glareshield: the GMC 7200 (Asobo's autopilot templates; the composite one declares AP, FD, HDG, NAV and FLC).
        // Node names as the interior model names them (C680_Int_LOD00.gltf).
        P("C680_AP_MASTER", "AUTOPILOT_Push_Autopilot", Composite),
        P("C680_AP_YD", "AUTOPILOT_Push_YawDamper1", "ASOBO_AUTOPILOT_Push_YawDamper_Template"),
        P("C680_AP_FD_L", "AUTOPILOT_Push_FlightDirector_1", Composite),
        P("C680_AP_FD_R", "AUTOPILOT_Push_FlightDirector_2", Composite),
        P("C680_AP_HDG", "AUTOPILOT_Push_Heading", Composite),
        P("C680_AP_NAV", "AUTOPILOT_Push_Navigation", Composite),
        P("C680_AP_APR", "AUTOPILOT_Push_Approach", "ASOBO_AUTOPILOT_Push_Approach_Template"),
        P("C680_AP_BC", "AUTOPILOT_Push_BackCourse", "ASOBO_AUTOPILOT_Push_BackCourse_Template"),
        P("C680_AP_ALT", "AUTOPILOT_Push_Altitude", "ASOBO_AUTOPILOT_Push_Altitude_Template"),
        P("C680_AP_VS", "AUTOPILOT_Push_VerticalSpeed", "ASOBO_AUTOPILOT_Push_VerticalSpeed_Template"),
        P("C680_AP_FLC", "AUTOPILOT_Push_FlightLevelChange", Composite),
        P("C680_XFR", "AUTOPILOT_Push_Transfer1", "SW_SOV_AUTOPILOT_Push_Transfer_Template"),
        P("C680_CWS", "AUTOPILOT_Push_CWS_1", Held),
        P("C680_FIRE_L", "SAFETY_Push_Extinguisher_1", Held),
        P("C680_FIRE_R", "SAFETY_Push_Extinguisher_2", Held),
        P("C680_SAI_MENU", "SAI_Btn_Main_Panel_B_26", Held),
        P("C680_CABIN_INTERNET", "ELECTRICAL_Switch_Cabin_Internet", PushCircuit),
        // ---- Left tilt panel
        P("C680_BATT_L", "ELECTRICAL_Switch_Battery_Master_1", PushLVar),
        P("C680_BATT_R", "ELECTRICAL_Switch_Battery_Master_2", PushLVar),
        P("C680_AVN_L", "ELECTRICAL_Switch_Connection_MAIN_1", PushLVar),
        P("C680_AVN_R", "ELECTRICAL_Switch_Connection_MAIN_2", PushLVar),
        P("C680_ELEC_L", "ELECTRICAL_Switch_Connection_ELEC_1", PushLVar),
        P("C680_ELEC_R", "ELECTRICAL_Switch_Connection_ELEC_2", PushLVar),
        P("C680_TRU_L", "ELECTRICAL_Switch_Alternator_4", PushLVar),
        P("C680_TRU_R", "ELECTRICAL_Switch_Alternator_5", PushLVar),
        P("C680_INTERIOR", "ELECTRICAL_Push_Cabin", Airliner),
        P("C680_APU_BLEED", "PRESSURIZATION_Push_Bleed_APU", PushLVar),
        P("C680_MAX_COOL", "Bleed_Push_Max_Cool", Airliner),
        // RUN/STOP: one push in both simulators, its label from the running simulator's row (StateRowIn).
        P("C680_RUN_L", "FUEL_Push_RunStop_1", RunStop),
        P("C680_RUN_R", "FUEL_Push_RunStop_2", RunStop),
        P("C680_TR_STOW_L", "L_TR_EMER_STOW", PushLVar),
        P("C680_TR_STOW_R", "R_TR_EMER_STOW", PushLVar),
        P("C680_PITOT_L", "DEICE_Push_Pitot_L", Airliner),
        P("C680_PITOT_R", "DEICE_Push_Pitot_R", Airliner),
        P("C680_AI_ENG_L", "DEICE_Push_Engine_1", PushLVar),
        P("C680_AI_ENG_R", "DEICE_Push_Engine_2", PushLVar),
        P("C680_AI_WING_L", "DEICE_Push_Wing_L", PushLVar),
        P("C680_AI_WING_R", "DEICE_Push_Wing_R", PushLVar),
        P("C680_WING_XFLOW", "DEICE_Push_WING_XFLOW", Airliner),
        P("C680_WS_FAN", "DEICE_Push_WS_FAN", PushLVar),
        // ---- Pedestal and overhead signs
        P("C680_MIC_L", "INSTRUMENT_Push_Microphone_1", Held),
        P("C680_MIC_R", "INSTRUMENT_Push_Microphone_2", Held),
        P("C680_SEAT_BELTS", "LIGHTING_Push_Light_SeatBelt", PushLVar),
        P("C680_PAX_SAFETY", "LIGHTING_Push_Light_Safety", PushLVar),
        // ---- Right tilt panel
        P("C680_PRESS_MODE", "PRESSURIZATION_Push_Pressure_Mode", "SOVEREIGN_Engine_Bleed_Button"),
        P("C680_PRESS_DUMP", "PRESSURIZATION_Push_Dump", "ASOBO_PRESSURIZATION_Push_Dump_Template"),
        P("C680_BAG_HEAT", "Bleed_Push_Bag_Heat", Airliner),
        P("C680_HYD_AUX", "HYDRAULICS_Switch_AUX", PushCircuit),
        P("C680_BOOST_L", "FUEL_Switch_Pump_1", Airliner),
        P("C680_BOOST_R", "FUEL_Switch_Pump_2", Airliner),
    };

    private static readonly Dictionary<string, C680Push> ByKeyMap = All.ToDictionary(p => p.Key, StringComparer.Ordinal);
    private static readonly Dictionary<string, C680Push> ByStateMap = All.ToDictionary(p => p.StateKey, StringComparer.Ordinal);

    /// <summary>The push a panel key is, or null for any other key.</summary>
    public static C680Push? ByKey(string key) => ByKeyMap.TryGetValue(key, out var p) ? p : null;

    /// <summary>The push that reads <paramref name="stateKey"/>, or null.</summary>
    public static C680Push? ByState(string stateKey) => ByStateMap.TryGetValue(stateKey, out var p) ? p : null;

    /// <summary>
    /// The row a push's state is read from in <paramref name="sim"/>: its state row, or that row's MSFS 2020 form where the
    /// state differs by simulator (RUN/STOP, <see cref="C680ElectricalSources.Switches"/>).
    /// </summary>
    public static string StateRowIn(C680Push push, C680Sim sim)
        => sim == C680Sim.Fs2020 && C680ElectricalSources.Switches.Any(r => r.Fs2024 == push.StateKey && r.Fs2020 != null)
            ? C680ElectricalSources.Fs2020Key(push.StateKey) : push.StateKey;

    /// <summary>Every row a push's state may be read from: its state row and, where it differs by simulator, the 2020 one.</summary>
    public static string[] StateRows(C680Push push)
        => C680ElectricalSources.Switches.Any(r => r.Fs2024 == push.StateKey && r.Fs2020 != null)
            ? new[] { push.StateKey, C680ElectricalSources.Fs2020Key(push.StateKey) } : new[] { push.StateKey };

    /// <summary>The panel key of the push for a state row, or the key itself when it is no push's row (a panel list's own key).</summary>
    public static string PanelKey(string key) => ByState(key)?.Key ?? key;
}
