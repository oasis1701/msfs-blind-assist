using System.Globalization;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>What to do after a closed-loop STBY PWR write has settled.</summary>
public enum C680StandbyStep { Done, Resend, GiveUp }

/// <summary>
/// STBY PWR On and Off, closed-loop in both simulators. Asobo's 3-position template keeps its own idea of the
/// position and writes it back: after a held TEST, the next ON was undone in 3 of 5 tries (measured on MSFS 2020,
/// 2026-12-05 with a 20 ms trace: battery 3 toggled on, the position var stayed OFF, then the template
/// toggled the battery back off); a second ON then stuck. On MSFS 2024 the first ON after a TEST was undone in
/// 4 of 4 tries and the second stuck (2026-12-23). So the definition sends, waits
/// <see cref="SettleMs"/>, reads the position var and battery 3 back, and resends up to
/// <see cref="MaxSends"/> writes in all. Pure, so the decision is pinned by tests.
/// </summary>
public static class C680StandbyPower
{
    public const int SettleMs = 1000;
    public const int MaxSends = 4;

    /// <summary>ON (0) has the switch at 0 and battery 3 closed; OFF (1) the switch at 1 and battery 3 open.</summary>
    public static bool Took(int position, double? switchState, double? battery3)
        => position is 0 or 1 && switchState is { } s && Math.Round(s) == position
           && battery3 is { } b && (b > 0.5) == (position == 0);

    public static C680StandbyStep After(int position, double? switchState, double? battery3, int sends)
        => Took(position, switchState, battery3) ? C680StandbyStep.Done
           : sends >= MaxSends ? C680StandbyStep.GiveUp : C680StandbyStep.Resend;
}

/// <summary>
/// One calculator write, sent <paramref name="AfterMs"/> after the control was set (0: at once, in list order; a
/// held push's release, a momentary knob's return). The definition sends every one through
/// ExecuteCalculatorCodeUnique ([C680-24]): MobiFlight drops a write byte-identical to the one before it ([VAR-4]),
/// and any C680 write can repeat so (a valueless press, a conditional toggle, the same pick after the switch was
/// moved in the cockpit).
/// </summary>
public readonly record struct C680Command(string Code, int AfterMs = 0);

/// <summary>Reads of the commands <see cref="C680Commands"/> builds. Pure.</summary>
public static class C680CommandTiming
{
    /// <summary>
    /// When the last delayed write to <paramref name="lvar"/> goes out (a momentary knob's return: the APU knob's Start
    /// back to On), or null when none is delayed. The row then holds the position BA picked while the aircraft is back
    /// at its rest: the 1 Hz batch delivers only changes and rarely samples a 1 s Start, so nothing corrects it (live
    /// check 2026-12-06, the APU Knob row stale after a start), and the row is re-read after this.
    /// </summary>
    public static int? SpringBackMs(IEnumerable<C680Command> commands, string? lvar)
    {
        if (string.IsNullOrEmpty(lvar)) return null;
        int? last = null;
        foreach (var c in commands)
            if (c.AfterMs > 0 && c.Code.Contains($"(>L:{lvar})", StringComparison.Ordinal))
                last = Math.Max(last ?? 0, c.AfterMs);
        return last;
    }
}

/// <summary>
/// The calculator strings a C680 control runs, built from the cockpit's own click code (model
/// XML) and verified live on the Sovereign+ (2026-09-27). Pure, so every write is pinned by a test
/// (<c>C680CommandListingTests</c>); the definition only executes what this returns ([C680-1]). Every
/// C680 write is built here: the panel controls, the breakers and the hotkeys (<see cref="ForHotkey"/>).
/// An unknown key returns an empty list.
///
/// Per simulator: on MSFS 2020 a <c>B:</c> input event sent from MobiFlight's calculator does nothing
/// (each tried once, 2026-12-05, package 1.0.7: STBY PWR, starters, RUN/STOP, GEN, APU GEN, STARTER
/// DISENG), because input events act only inside the model's own behaviour context. There
/// <see cref="Fs2020"/> sends what each input event's own code runs (its K: events and L:vars), measured
/// to act; MSFS 2024 keeps the <c>B:</c> forms measured there. <see cref="Fs2020"/> is the one table of 2020 forms:
/// every key it does not name sends its 2024 form on both. DUMP and ELT send their templates' K: code on 2020 too
/// (the 2020 sweep, 2026-12-06); the DUMP cover, Cabin Internet and the breakers do not exist in the 2020 package and
/// write nothing there (<see cref="C680ElectricalSources.Fs2024OnlyControls"/>).
/// </summary>
public static class C680Commands
{
    /// <summary>
    /// The reverse detents as THROTTLEn_SET positions. The plugin's lever range runs -30 % (full
    /// reverse) to +100 %; a negative THROTTLEn_SET deploys the nozzle (measured: -2000 gave a -20 %
    /// lever and a deploying nozzle). THROTTLEn_DECR is FORWARD thrust — it moved the lever to +22 %.
    /// </summary>
    public const int IdleReverseSet = -1638;   // -10 %
    public const int MaxReverseSet = -4915;    // -30 %, the lever's lower limit

    /// <summary>How long the yoke disconnect is held: past the 500 ms the vendor plugin holds its own press on
    /// AUTOPILOT_OFF (SovereignMfdPlugins.js setApDiscSubject). Released at 300 ms, 2 presses in 15 did nothing.</summary>
    public const int ApDiscHoldMs = 600;

    /// <summary>
    /// The writes for a control set to <paramref name="value"/> on <paramref name="sim"/>. <paramref name="lvarOf"/>
    /// names a plain switch's L:var (<see cref="PlainLVarKeys"/>): the definition's own row name, never a copy here;
    /// without it a plain key returns nothing.
    /// </summary>
    public static IReadOnlyList<C680Command> For(string key, double value, C680Sim sim, Func<string, string?>? lvarOf = null)
    {
        // A control the 2020 package does not have (the DUMP cover, Cabin Internet, the breakers) is hidden there and
        // writes nothing: the 2020 cockpit cannot do it either (C680ElectricalSources.Fs2024OnlyControls).
        if (sim == C680Sim.Fs2020 && C680ElectricalSources.LacksFs2020Control(key)) return Array.Empty<C680Command>();
        // A latching push button: one push, the cockpit click's own code (C680Pushes).
        if (C680Pushes.ByKey(key) is { } push) return value < 0.5 ? Array.Empty<C680Command>() : Push(push, sim, lvarOf);
        // The 2020-only controls (C680ElectricalSources.Switches) exist for 2020 alone.
        if ((sim == C680Sim.Fs2020 || key.EndsWith(C680ElectricalSources.Fs2020Suffix, StringComparison.Ordinal))
            && Fs2020(key, value) is { } fs2020)
            return fs2020;
        if (Common(key, value, sim) is { } common) return common;
        if (BreakerByKey.TryGetValue(key, out var breaker))
            return One($"(L:{breaker.LVar}, bool) {(value > 0.5 ? 0 : 1)} == if{{ {Num(value)} (>L:{breaker.LVar}) '{breaker.Line}'_n (>K:ELECTRICAL_LINE_BREAKER_TOGGLE) }}");
        if (WindowHandles.TryGetValue(key, out var handles) && lvarOf?.Invoke(key) is { Length: > 0 } window)
            return One($"(A:SIM ON GROUND, Bool) {string.Join(" ", handles.Select(h => $"(L:{lvarOf(h)}, Bool) and"))} if{{ {OnOff(value)} (>L:{window}) }}");
        if (PlainLVarKeys.Contains(key) && lvarOf?.Invoke(key) is { Length: > 0 } lvar)
            return One($"{Num(value)} (>L:{lvar})");
        return Array.Empty<C680Command>();
    }

    // The side-console breakers, generated from the package (C680BreakerTable): a pull flips the breaker's L:var and
    // toggles the line it guards, only when the pick differs from the live state (the model's own click code).
    private static readonly Dictionary<string, (string LVar, string Line)> BreakerByKey =
        C680BreakerTable.Rows.ToDictionary(r => r.Key, r => (r.LVar, r.Line), StringComparer.Ordinal);

    /// <summary>
    /// The vendor switches whose write is simply their row's L:var set to the pick (a value, never valueless), by
    /// calculator on the unique path like every other C680 write. The L:var name is the row's own (the
    /// <c>lvarOf</c> of <see cref="For"/>). Breakers are not here: each also toggles its electrical line.
    /// </summary>
    public static readonly IReadOnlySet<string> PlainLVarKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        // Left Tilt: Electrical, APU, Engine Start, Anti-Ice, Exterior Lights, Interior Lighting
        "C680_BATT_L", "C680_BATT_R", "C680_AVN_L", "C680_AVN_R", "C680_ELEC_L", "C680_ELEC_R", "C680_TRU_L", "C680_TRU_R",
        "C680_INTERIOR", "C680_EMER_LTS", "C680_APU_BLEED", "C680_MAX_COOL", "C680_TR_STOW_L", "C680_TR_STOW_R",
        "C680_PITOT_L", "C680_PITOT_R", "C680_AI_ENG_L", "C680_AI_ENG_R", "C680_AI_WING_L", "C680_AI_WING_R", "C680_WING_XFLOW", "C680_WS_FAN",
        "C680_LDG_L", "C680_LDG_R", "C680_TAXI", "C680_RECOG", "C680_PULSE", "C680_ANTI_COLL", "C680_WING_LT", "C680_TAIL_FLOOD",
        "C680_KNOB_PANEL", "C680_KNOB_FLOOD", "C680_KNOB_AUX", "C680_KNOB_MAP_L", "C680_KNOB_MAP_R", "C680_KNOB_CKPT_L", "C680_KNOB_CKPT_R",
        "C680_KNOB_PFD_L", "C680_KNOB_PFD_R", "C680_KNOB_MFD", "C680_KNOB_GTC_L", "C680_KNOB_GTC_R", "C680_LIGHT_ENTRY",
        // Right Tilt: Pressurization, Cabin Environment, Hydraulics covers, Fuel, Oxygen
        "C680_PRESS_SRC", "C680_BLEED_L", "C680_BLEED_R", "C680_PRESS_MODE", "C680_CABIN_ALT_SW", "C680_PRESS_RATE",
        "C680_BAG_HEAT", "C680_HYD_SW_1_COVER", "C680_HYD_SW_2_COVER", "C680_BOOST_L", "C680_BOOST_R", "C680_CROSSFEED",
        "C680_MASK_L", "C680_MASK_R", "C680_OXY_TWO", "C680_CVR_HEADSET",
        // Glareshield: autopilot latches, the fire covers, the standby menu (the annunciator test is the touchscreen's
        // output, a read-only row: no cockpit control writes it)
        "C680_CWS", "C680_XFR", "C680_AP_SPD_MANUAL", "C680_FIRE_L_COVER", "C680_FIRE_R_COVER", "C680_FIRE_APU_COVER",
        "C680_BAG_FIRE_COVER", "C680_BAG_BOTTLE_COVER", "C680_SAI_MENU",
        // Pedestal: thrust lock, speedbrake, trim, gear and brakes, flight controls, yoke, signs and cabin
        "C680_AT_LOCK", "C680_SPEEDBRAKE", "C680_SEC_TRIM_COVER", "C680_PARK_BRAKE",
        "C680_GRAV_GEAR_MAIN", "C680_GRAV_GEAR_NOSE", "C680_GEAR_BLOWDOWN", "C680_CONTROL_LOCK", "C680_RUDDER_BIAS_COVER",
        "C680_CSF_DISC", "C680_MIC_L", "C680_MIC_R", "C680_TILLER", "C680_SEAT_BELTS", "C680_PAX_SAFETY", "C680_CABIN_OVERHEAD",
        "C680_CABIN_OVERHEAD_BRT", "C680_LIGHT_VANITY", "C680_LIGHT_BAG", "C680_MUSIC_VOL",
        // Cabin and Options: the EFB's own settings
        "C680_SOUND_ANC",
        // Cabin and Options: the cockpit furniture (the side windows themselves are gated: WindowHandles)
        "C680_WINDOW_L_UPPER", "C680_WINDOW_L_LOWER", "C680_WINDOW_R_UPPER", "C680_WINDOW_R_LOWER", "C680_VISOR_L", "C680_VISOR_R",
        "C680_SEAT_L_POS", "C680_SEAT_L_ARM_L", "C680_SEAT_L_ARM_R", "C680_SEAT_R_POS", "C680_SEAT_R_ARM_L", "C680_SEAT_R_ARM_R",
        "C680_CABINET_L", "C680_CABINET_R", "C680_CURTAIN"
    };

    /// <summary>
    /// The side windows and the handles each needs unlocked: the model's click code (SOV_Animations.xml, Window_Frame_L
    /// and _R) moves a window, either way, only on the ground with both of its handles turned ([C680-28]).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> WindowHandles = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["C680_WINDOW_L"] = new[] { "C680_WINDOW_L_UPPER", "C680_WINDOW_L_LOWER" },
        ["C680_WINDOW_R"] = new[] { "C680_WINDOW_R_UPPER", "C680_WINDOW_R_LOWER" },
    };

    /// <summary>
    /// The hotkeys that write without a panel row of their own: a plain stock toggle each, as the house layout's other
    /// aircraft send them. A hotkey that sets a panel row's value (Ctrl+S, Ctrl+V, Ctrl+B) uses that row's key in
    /// <see cref="For"/>. Empty for any other action.
    /// </summary>
    public static IReadOnlyList<C680Command> ForHotkey(Hotkeys.HotkeyAction action) => action switch
    {
        Hotkeys.HotkeyAction.ToggleAutopilot1 => One("(>K:AP_MASTER)"),
        Hotkeys.HotkeyAction.ToggleApproachMode => One("(>K:AP_APR_HOLD)"),
        Hotkeys.HotkeyAction.ToggleLocalizer => One("(>K:AP_NAV1_HOLD)"),
        Hotkeys.HotkeyAction.ToggleAutothrust => One("(>K:AUTO_THROTTLE_ARM)"),
        _ => Array.Empty<C680Command>()
    };

    /// <summary>
    /// The MSFS 2024 writes, which serve 2020 too unless <see cref="Fs2020"/> has a form for the key; a per-simulator
    /// circuit comes from <see cref="C680ElectricalSources"/> ([C680-18]). Null for a key not here.
    /// </summary>
    private static IReadOnlyList<C680Command>? Common(string key, double value, C680Sim sim)
    {
        bool on = value > 0.5;
        switch (key)
        {
            // A repeat of the same pick is byte-identical text, and RUN/STOP can be moved in the cockpit between two picks.
            case "C680_RUN_L": return One(RunStop(1, value > 0.5));
            case "C680_RUN_R": return One(RunStop(2, value > 0.5));
            // Valueless: a second press in a row would be dropped without the unique path (VAR-4).
            case "C680_STARTER_L": return One("(>B:ENGINE_Starter_1_On)");
            case "C680_STARTER_R": return One("(>B:ENGINE_Starter_2_On)");
            // Invariant: a negative int under sv-SE formats with U+2212, which the RPN parser does not take.
            case "C680_REV_L": return One($"{ReverseSet(value).ToString(CultureInfo.InvariantCulture)} (>K:THROTTLE1_SET)");
            case "C680_REV_R": return One($"{ReverseSet(value).ToString(CultureInfo.InvariantCulture)} (>K:THROTTLE2_SET)");
            case "C680_THR_L_SET": return One($"{LeverSet(value)} (>K:THROTTLE1_SET)");
            case "C680_THR_R_SET": return One($"{LeverSet(value)} (>K:THROTTLE2_SET)");
            // STBY PWR: 0 ON / 1 OFF / 2 TEST (momentary — the definition holds TEST by repeating this write).
            case "C680_STBY_PWR": return One($"{Position(value)} (>B:ELECTRICAL_Battery_STBY_3_Set)");
            // GEN: 0 ON / 1 OFF / 2 RESET. The plugin's ALTERNATOR_SET intercept works but leaves this switch unsynced.
            case "C680_GEN_L": return One($"(>B:ELECTRICAL_Alternator_1_{GenWord(value)})");
            case "C680_GEN_R": return One($"(>B:ELECTRICAL_Alternator_2_{GenWord(value)})");
            case "C680_APU_GEN": return One($"{Position(value)} (>B:ELECTRICAL_APU_Generator_1_Set)");
            case "C680_CABIN_INTERNET":
                return One($"(A:CIRCUIT SWITCH ON:'{CabinInternetCircuit}'_n, Bool) {(value > 0.5 ? 0 : 1)} == if{{ '{CabinInternetCircuit}'_n (>K:ELECTRICAL_CIRCUIT_TOGGLE) }}");
            // AUX HYD PUMP: the cockpit click toggles the circuit; gate on its SWITCH, not CIRCUIT ON, which is
            // also 0 with the switch on and the bus dead (then a pick of On would switch it off).
            case "C680_HYD_AUX":
                int aux = C680ElectricalSources.AuxHydPumpCircuit(sim);
                // Unique: the switch can be moved in the cockpit between two identical picks.
                return One($"(A:CIRCUIT SWITCH ON:{aux}, Bool) {(value > 0.5 ? 0 : 1)} == if{{ {aux} (>K:ELECTRICAL_CIRCUIT_TOGGLE) }}");
            // The MFD touchscreens' knob drives both of them (the model's LVAR_NAME and LVAR_2_NAME).
            case "C680_KNOB_GTC_MFD":
                string bl = Math.Clamp(value, 0, 100).ToString("0.###", CultureInfo.InvariantCulture);
                return One($"{bl} (>L:WTG3000_Gtc_Backlight:2) {bl} (>L:WTG3000_Gtc_Backlight:3)");
            // PASS OXY knob: the model's SET_STATE also drives the flow (0/0, 1/0, 0/1).
            case "C680_PASS_OXY":
                int oxy = Position(value);
                return One($"{oxy} (>L:Mask_Selector_Position) {(oxy == 1 ? 1 : 0)} (>L:Oxy_Flow) {(oxy == 2 ? 1 : 0)} (>L:Oxy_Flow_Force)");
            // DUMP is guarded: the push acts only with its cover open (MSFS 2024; on 2020 the cover is out of reach and
            // hidden, and DUMP sends its own K: toggle, Fs2020).
            case "C680_PRESS_DUMP_COVER": return One($"{OnOff(value)} (>B:PRESSURIZATION_Dump_Cover_Set)");
            case "C680_PRESS_DUMP": return One($"(B:PRESSURIZATION_Dump_Cover) if{{ {OnOff(value)} (>B:PRESSURIZATION_Dump_Set) }}");
            // The hydraulic switches act only with their covers open (LEFT_SINGLE_CODE).
            case "C680_HYD_SW_1": return One($"(L:HYDRAULICS_Switch_1_Cover) 1 == if{{ {OnOff(value)} (>L:SW_SOV_HYDRAULICS_Switch_1) }}");
            case "C680_HYD_SW_2": return One($"(L:HYDRAULICS_Switch_2_Cover) 1 == if{{ {OnOff(value)} (>L:SW_SOV_HYDRAULICS_Switch_2) }}");
            // Course knobs (WT_G3000_Knob_Course_Template): one detent per press, push = sync.
            case "C680_CRS1_INC": return One("(>H:AS3000_PFD_1_CRS_INC)");
            case "C680_CRS1_DEC": return One("(>H:AS3000_PFD_1_CRS_DEC)");
            case "C680_CRS1_SYNC": return One("(>H:AS3000_PFD_1_CRS_PUSH)");
            case "C680_CRS2_INC": return One("(>H:AS3000_PFD_2_CRS_INC)");
            case "C680_CRS2_DEC": return One("(>H:AS3000_PFD_2_CRS_DEC)");
            case "C680_CRS2_SYNC": return One("(>H:AS3000_PFD_2_CRS_PUSH)");
            // Fire buttons: the engine ones latch, the rest are held pushes (ASOBO_GT_Push_Button_Held), released
            // HeldPushReleaseMs after the press; every covered one needs its cover open.
            case "C680_FIRE_L": return One(Covered("SAFETY_Push_Extinguisher_1", OnOff(value)));
            case "C680_FIRE_R": return One(Covered("SAFETY_Push_Extinguisher_2", OnOff(value)));
            case "C680_FIRE_APU": return HeldPush(Covered("SAFETY_Push_Extinguisher_APU", 1), "SAFETY_Push_Extinguisher_APU");
            case "C680_BAG_FIRE": return HeldPush(Covered("SAFETY_Push_Baggage_Fire", 1), "SAFETY_Push_Baggage_Fire");
            case "C680_BAG_BOTTLE": return HeldPush(Covered("SAFETY_Push_Sec_Bag_Bottle", 1), "SAFETY_Push_Sec_Bag_Bottle");
            case "C680_BOTTLE_L": return HeldPush("1 (>L:SAFETY_Push_Extinguisher_Arm_1)", "SAFETY_Push_Extinguisher_Arm_1");
            case "C680_BOTTLE_R": return HeldPush("1 (>L:SAFETY_Push_Extinguisher_Arm_2)", "SAFETY_Push_Extinguisher_Arm_2");
            // Standby instrument (GH3900): the baro knob turns the baro, or moves the menu selection while the menu is open.
            // A typed baro takes the standby out of standard first, as Ctrl+B does: in STD the standby shows STD and the
            // setting reads standard whatever is set under it (the 2026-12-11 flight: two sets of 1011 after the transition
            // altitude's STD, the standby still 1013.24). Hectopascals or inches, as every altimeter entry takes.
            case "C680_SAI_BARO_SET":
                return One($"{StandbyStdTo(false)} {StandbyAltimeter} {Num(Math.Round(ClampedHectopascals(value) * 16))} (>K:2:KOHLSMAN_SET)");
            case "C680_SAI_KNOB_INC": return One("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ 3 (>K:KOHLSMAN_INC) } els{ 1 (>L:LW_SAI_MOD_SELECTION) }");
            case "C680_SAI_KNOB_DEC": return One("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ 3 (>K:KOHLSMAN_DEC) } els{ -1 (>L:LW_SAI_MOD_SELECTION) }");
            case "C680_SAI_KNOB_PUSH":
                return One("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ (A:KOHLSMAN SETTING STD:3, Bool) ! (>A:KOHLSMAN SETTING STD:3, Bool) } els{ (L:LW_SAI_MOD_MENU_INDEX, number) 0 == if{ 1 (>L:LW_SAI_MOD_SELECTION_CONFIRM, Bool) } }");
            // Gear handle: the model lifts it only while the anti-retraction solenoid is energised.
            case "C680_GEAR":
                return One(value > 0.5 ? "1 (>L:SW_SOV_LANDING_GEAR_LEVER, Bool)"
                                        : "(L:SW_SOV_SOLENOID_ENERGIZED, Bool) 1 == if{ 0 (>L:SW_SOV_LANDING_GEAR_LEVER, Bool) }");
            // COM 121.5 pushes: the model's own code (swap to 121.5 and back to the frequency it saved).
            case "C680_COM1_121": return One(Com121(1, "COM_RADIO_SET_HZ"));
            case "C680_COM2_121": return One(Com121(2, "COM2_RADIO_SET_HZ"));
            case "C680_RUDDER_BIAS": return One($"(L:HANDLING_Push_RudderBias_Cover) 1 == if{{ {OnOff(value)} (>L:HANDLING_Push_RudderBias) }}");
            // The cover's L:var has no SW_SOV_ prefix, the switch's has (SOV_Logic.xml's own click code, package 1.0.7).
            case "C680_SEC_TRIM": return One($"(L:HANDLING_Push_ElevatorTrim_Secondary_Cover) 1 == if{{ {OnOff(value)} (>L:SW_SOV_HANDLING_Push_ElevatorTrim_Secondary) }}");
            // Pitch trim: the plugin re-issues a NON-ZERO ELEVATOR_TRIM_SET clamped to the trim stops
            // (1.2 nose down to 6.9 nose up); a zero is dropped, so 0 is sent as 1. The pilot types degrees, nose up
            // positive, as the EIS gauge reads them ([C680-49]).
            // The plugin keeps the set in a Subject (trimInput) that notifies only when its value CHANGES, and the trim
            // buttons and the autopilot move the trim without touching it: a set equal to the last one any source sent is
            // dropped (a second typed 0 never took, measured 2026-12-06). So a value one raw unit away (0.006 %, never
            // visible) goes first, then the target, in one string: stateless, and 3 of 3 took (C680-FINDINGS batch-typed-hotkeys 4).
            case "C680_TRIM_PITCH_SET":
                double units = Math.Round(ClampPitchTrimDegrees(value) * C680Trim.SetUnitsPerDegree);
                double target = units == 0 ? 1 : units;
                double neighbour = Math.Abs(target) == 1 ? 2 * target : target - Math.Sign(target);
                return One($"{neighbour.ToString("0", CultureInfo.InvariantCulture)} (>K:ELEVATOR_TRIM_SET) {target.ToString("0", CultureInfo.InvariantCulture)} (>K:ELEVATOR_TRIM_SET)");
            // Rudder and aileron trim sets take percent directly (-10 gave -10 %).
            case "C680_TRIM_RUD_SET": return One($"{Pct(value)} (>K:RUDDER_TRIM_SET)");
            case "C680_TRIM_AIL_SET": return One($"{Pct(value)} (>K:AILERON_TRIM_SET)");
            case "C680_STARTER_DISENG":
                return new[]
                {
                    new C680Command("(>B:ENGINE_Starter_Disengage_Push)"),
                    new C680Command("1 (>L:SW_SOV_STARTER_DISENGAGE, bool)")
                };

            // ---- Left Tilt
            case "C680_EXT_PWR": return One("(>H:SW_SOV_ELEC_EXT_PWR)");
            case "C680_BUS_TIE": return One("(>H:SW_SOV_ELEC_BUS_TIE)");
            // The APU knob is the stock ASOBO_ELECTRICAL_Switch_APU_Starter_Template (0 Off, 1 On, 2 Start, momentary).
            // Measured: knob 1, then 2 with K:APU_STARTER, back to 1 a second later; the APU accelerated 17 -> 63 -> 100
            // percent within 15 s.
            case "C680_APU_KNOB":
                int knob = (int)Math.Round(value);
                return knob switch
                {
                    2 => new[] { new C680Command($"2 (>L:{ApuKnob})"), new C680Command("(>K:APU_STARTER)"), new C680Command($"1 (>L:{ApuKnob})", ApuStartReturnMs) },
                    0 => new[] { new C680Command($"0 (>L:{ApuKnob})"), new C680Command("(>K:APU_OFF_SWITCH)") },
                    _ => One($"{knob} (>L:{ApuKnob})")
                };
            case "C680_FADEC_RESET_L": return Pulse("FADEC_RESET_L", 600);
            case "C680_FADEC_RESET_R": return Pulse("FADEC_RESET_R", 600);

            // ---- Right Tilt (ELT: the MSFS 2024 input event; 2020 sends the template's own code, Fs2020)
            case "C680_ELT": return One($"{Num(value)} (>B:SAFETY_ELT_1_Set)");
            case "C680_OXY_TEST_L": return Pulse("Oxygen_L_Test", 1500);
            case "C680_OXY_TEST_R": return Pulse("Oxygen_R_Test", 1500);
            // The CVR's held buttons (its test light lights after 3 s held); the definition says "<name> done" after the release.
            case "C680_CVR_TEST": return Pulse("SW_SOV_CVR_test_button", CvrTestHoldMs);
            case "C680_CVR_ERASE": return Pulse("SW_SOV_CVR_erase_button", CvrEraseHoldMs);

            // ---- Glareshield: the GMC 7200 buttons are conditional stock toggles, fired only when the state differs
            // from the pick (a repeat is byte-identical, so unique: the state may have changed in the cockpit between).
            case var _ when ApToggles.TryGetValue(key, out var ap):
                return One(ap.GateIsLVar ? ToggleToLVar(ap.Gate, on, ap.Event) : ToggleTo(ap.Gate, on, ap.Event, ap.Index));
            case "C680_AP_VNAV": return One("(>H:AS1000_VNAV_TOGGLE)");
            case "C680_AT_ARM": return One("(>K:AUTO_THROTTLE_ARM)");
            case "C680_AT_DISC": return One("(>K:AUTO_THROTTLE_DISCONNECT)");
            case "C680_AP_ALT_SET": return One($"{Num(Math.Round(value / 100) * 100)} (>K:AP_ALT_VAR_SET_ENGLISH)");
            case "C680_AP_HDG_SET": return One($"{Num(((value % 360) + 360) % 360)} (>K:HEADING_BUG_SET)");
            case "C680_AP_VS_SET": return One($"{Num(Math.Round(value / 100) * 100)} (>K:AP_VS_VAR_SET_ENGLISH)");
            // The FLC speed target. The G3000's FmsSpeedManager (mfd.js) INTERCEPTS AP_SPD_VAR_SET, AP_SPD_VAR_SET_EX1,
            // AP_MACH_VAR_SET and the DEC events and passes them through only while L:XMLVAR_SpeedIsManuallySet is 1: in
            // FMS speed mode every absolute set is silently swallowed (measured airborne 2026-09-10: 250 (>K:AP_SPD_VAR_SET)
            // left 80; with the flag set the same set landed 200). So a typed target switches to manual first, as pressing
            // the speed knob does on the real GTC ([C680-5]). Mach goes as hundredths.
            // Two writes, the set SpeedSetAfterManualMs after the flag: the manager reads the flag from a bus topic the
            // SimVar publisher polls on the instrument's update, so a set in the same string as the flag is judged before
            // the 1 arrives and swallowed (measured 2026-12-06 from FMS: one string kept the FMS speed in 2 of 7; the two
            // writes 300 ms apart took 6 of 6).
            case "C680_AP_SPD_SET":
                string speed = value < 1 ? $"{Num(Math.Round(value * 100))} (>K:AP_MACH_VAR_SET)" : $"{Num(Math.Round(value))} (>K:AP_SPD_VAR_SET)";
                return new[] { new C680Command("1 (>L:XMLVAR_SpeedIsManuallySet)"), new C680Command(speed, SpeedSetAfterManualMs) };
            // Speed Units: the stock knots/Mach flag the GTC's speed page sets, flipped by its own ON / OFF events from the
            // state it reads. AP_MANAGED_SPEED_IN_MACH_OFF took in flight (live 2026-12-10, FL370), and both took on the
            // ground (MSFS 2020 at ESSA, 2026-12-10, engines on and off, the PFD in the new units); the 2026-09 "inert on
            // the ground" reading was wrong. A press that does not take is said after it ([C680-15]).
            // In FMS speed mode the press changed nothing (live 2026-12-23, MSFS 2024, FL380: five presses, "did not
            // change", then it took once the pilot had switched to Manual), so it switches to Manual first, as the typed
            // target does ([C680-5]), in the same two writes.
            case "C680_AP_SPD_UNITS":
                return new[]
                {
                    new C680Command("1 (>L:XMLVAR_SpeedIsManuallySet)"),
                    new C680Command("(A:AUTOPILOT MANAGED SPEED IN MACH, Bool) if{ (>K:AP_MANAGED_SPEED_IN_MACH_OFF) } els{ (>K:AP_MANAGED_SPEED_IN_MACH_ON) }", SpeedSetAfterManualMs),
                };
            case "C680_TOGA": return One("(>K:AUTO_THROTTLE_TO_GA)");
            // [C680-27]: the vendor plugin owns the yoke disconnect through its _Pressed L:var; the stock AUTOPILOT_OFF too.
            case "C680_AP_DISC":
                return new[]
                {
                    new C680Command("1 (>L:SW_SOV_AUTOPILOT_Push_Disconnect_1_Pressed)"),
                    new C680Command("(>K:AUTOPILOT_OFF)"),
                    new C680Command("0 (>L:SW_SOV_AUTOPILOT_Push_Disconnect_1_Pressed)", ApDiscHoldMs)
                };
            case "C680_MASTER_WARN_ACK": return One("(>K:MASTER_WARNING_ACKNOWLEDGE)");
            case "C680_MASTER_CAUT_ACK": return One("(>K:MASTER_CAUTION_ACKNOWLEDGE)");

            // ---- Pedestal
            case "C680_THR_SET": return One($"{Num(Math.Clamp(value, 0, 100) * 163.84)} (>K:THROTTLE_SET)");
            case "C680_FLAPS":
                return One((int)Math.Round(value) switch { 0 => "(>K:FLAPS_UP)", 1 => "(>K:FLAPS_1)", 2 => "(>K:FLAPS_2)", _ => "(>K:FLAPS_DOWN)" });
            case "C680_FLAPS_RESET": return Pulse("SW_SOV_HANDLING_Push_FlapsReset", 1200);
            case "C680_TRIM_NU": return One("(>K:ELEV_TRIM_UP)");
            case "C680_TRIM_ND": return One("(>K:ELEV_TRIM_DN)");
            case "C680_TRIM_AIL_L": return One("(>K:AILERON_TRIM_LEFT)");
            case "C680_TRIM_AIL_R": return One("(>K:AILERON_TRIM_RIGHT)");
            case "C680_TRIM_RUD_L": return One("(>K:RUDDER_TRIM_LEFT)");
            case "C680_TRIM_RUD_R": return One("(>K:RUDDER_TRIM_RIGHT)");
            case "C680_EMER_BRAKE": return Pulse("SW_SOV_HANDLING_SW_SOV_EMER_BRAKE", 1500);
            case "C680_IDENT": return One("(>K:XPNDR_IDENT_TOGGLE)");

            // ---- Avionics: stock radio, transponder and baro events (the G5000 is the stock G3000 avionics)
            case "C680_COM1_STBY_SET": return One($"{Num(Math.Round(value * 1000) * 1000)} (>K:COM_STBY_RADIO_SET_HZ)");
            case "C680_COM2_STBY_SET": return One($"{Num(Math.Round(value * 1000) * 1000)} (>K:COM2_STBY_RADIO_SET_HZ)");
            case "C680_COM1_SWAP": return One("(>K:COM_STBY_RADIO_SWAP)");
            case "C680_COM2_SWAP": return One("(>K:COM2_RADIO_SWAP)");
            case "C680_NAV1_SET": return One($"{Num(Math.Round(value * 100) * 10000)} (>K:NAV1_RADIO_SET_HZ)");
            case "C680_NAV2_SET": return One($"{Num(Math.Round(value * 100) * 10000)} (>K:NAV2_RADIO_SET_HZ)");
            // A code with an 8 or a 9 in it is no squawk: refused before it gets here (SquawkRefusal), never sent.
            case "C680_XPDR_SET":
                if (SquawkRefusal(value) != null) return Array.Empty<C680Command>();
                int code = (int)value;
                uint bcd = Convert.ToUInt32(code.ToString("0000", CultureInfo.InvariantCulture), 16);
                return One($"{bcd.ToString(CultureInfo.InvariantCulture)} (>K:XPNDR_SET)");
            // The transponder mode as the stock SimVar (1 Standby, 4 Altitude): the G3000 follows it, and a mode other than
            // Altitude puts its traffic mode to Standby itself. XPNDR_STATE_SET did nothing; this write took (2026-12-09, 2020).
            case "C680_FO_XPDR_MODE": return One($"{Num(Math.Clamp(Math.Round(value), 0, 5))} (>A:TRANSPONDER STATE:1, number)");
            // NAV lights: the MFD plugin intercepts the stock event and switches its own setting (2026-12-09, 2020).
            case "C680_FO_NAV_LIGHTS": return One($"{(value > 0.5 ? "1" : "0")} (>K:NAV_LIGHTS_SET)");
            // Both PFDs: a typed setting takes them off standard and sets it; standard sets standard, never a toggle
            // (owner, 2026-12-10: "a number means a number, standard means standard"). The standby is Ctrl+B's.
            case "C680_BARO_SET": return One(PfdsSet(value));
            case "C680_BARO_STD": return One(PfdsStd());
            // Ctrl+B: every altimeter, the two PFDs and the standby (GH3900), from one entry or the Standard button.
            case AltimetersSetKey: return One(AltimetersSet(value));
            case AltimetersStdKey: return One(AltimetersStd());
            // The First Officer's descent through the transition level: standard off on all three, no setting typed, so
            // each shows the pressure it held before standard (the G3000 restores its preselect), as the cockpit pushes.
            case AltimetersOffStdKey: return One(AltimetersOffStd());
        }
        return null;
    }

    /// <summary>Ctrl+B's writes: a typed setting, and standard, on all three altimeters (not panel rows); and the
    /// First Officer's standard off on all three.</summary>
    public const string AltimetersSetKey = "C680_ALTIMETERS_SET", AltimetersStdKey = "C680_ALTIMETERS_STD",
        AltimetersOffStdKey = "C680_ALTIMETERS_OFF_STD";

    /// <summary>The stock altimeter indices: the two PFDs (the G3000's baro knobs) and the standby's own.</summary>
    public static readonly IReadOnlyList<int> PfdAltimeters = new[] { 1, 2 };
    public const int StandbyAltimeter = 3;

    /// <summary>A typed altimeter in hectopascals, held to the simulator's range (<see cref="AltimeterMinHpa"/>).</summary>
    public static double ClampedHectopascals(double typed) => Math.Clamp(Hectopascals(typed), AltimeterMinHpa, AltimeterMaxHpa);

    /// <summary>
    /// Standard on or off at one PFD: the G3000's baro push sends <c>BAROMETRIC_STD_PRESSURE</c>, which the WT
    /// G3000 intercepts and turns into a toggle of its own flag, <c>L:XMLVAR_Baro{n}_ForcedToSTD</c>
    /// (WTG3000 MFD.js, AltimeterBaroKeyEventHandler.toggleBaroStd). The stock <c>KOHLSMAN SETTING STD:n</c>
    /// never moves (read 0 in STD, 2026-12-07 and 12-09), so the toggle is gated on the G3000's flag: sent only
    /// when it differs from the pick (a repeat changes nothing).
    /// </summary>
    private static string PfdStdTo(int index, bool std)
        => $"(L:{PfdStdLVar(index)}, Bool) {(std ? 0 : 1)} == if{{ {index} (>K:BAROMETRIC_STD_PRESSURE) }}";

    /// <summary>The WT G3000's STD flag and its preselect (raw 1/16 hPa) for a PFD altimeter, its <c>stdSimVar</c> and <c>preselectSimVar</c>.</summary>
    internal static string PfdStdLVar(int index) => $"XMLVAR_Baro{index}_ForcedToSTD";
    private static string PfdPreselectLVar(int index) => $"XMLVAR_Baro{index}_SavedPressure";

    /// <summary>Standard on or off at the standby: the flag its knob push toggles, written to the pick (exact, idempotent).</summary>
    private static string StandbyStdTo(bool std) => $"{(std ? 1 : 0)} (>A:KOHLSMAN SETTING STD:{StandbyAltimeter}, Bool)";

    private static IEnumerable<int> AllAltimeters => PfdAltimeters.Append(StandbyAltimeter);

    /// <summary>
    /// Standard off everywhere, then the setting (hPa × 16) on each altimeter, so the typed value is what all three show.
    /// Leaving STD, the G3000 restores its preselect with a KOHLSMAN_SET of its own that may land after BA's, so the
    /// preselect is set to the typed value first: whichever lands last, the PFD shows what was typed.
    /// </summary>
    private static string AltimetersSet(double typed) => SetOn(typed, withStandby: true);

    private static string AltimetersStd()
        => string.Join(" ", PfdAltimeters.Select(i => PfdStdTo(i, true)).Append(StandbyStdTo(true)));

    private static string AltimetersOffStd()
        => string.Join(" ", PfdAltimeters.Select(i => PfdStdTo(i, false)).Append(StandbyStdTo(false)));

    /// <summary>The panel's "Both Baros": the PFDs only, as <see cref="AltimetersSet"/> does them.</summary>
    private static string PfdsSet(double typed) => SetOn(typed, withStandby: false);

    /// <summary>The panel's "Both Baros to Standard" and the First Officer's transition: the PFDs to standard, gated.</summary>
    private static string PfdsStd() => string.Join(" ", PfdAltimeters.Select(i => PfdStdTo(i, true)));

    private static string SetOn(double typed, bool withStandby)
    {
        string v16 = Num(Math.Round(ClampedHectopascals(typed) * 16));
        var offStd = PfdAltimeters.Select(i => PfdStdTo(i, false));
        if (withStandby) offStd = offStd.Append(StandbyStdTo(false));
        return string.Join(" ", PfdAltimeters.Select(i => $"{v16} (>L:{PfdPreselectLVar(i)}, Number)")
            .Concat(offStd)
            .Concat((withStandby ? AllAltimeters : PfdAltimeters).Select(i => $"{i} {v16} (>K:2:KOHLSMAN_SET)")));
    }

    /// <summary>
    /// The altimeter range the simulator holds, the limits of Ctrl+B and the standby baro field. Neither the WT G3000
    /// (its PFD baro knob fires the stock KOHLSMAN_INC/DEC/BAROMETRIC_STD_PRESSURE with no limit of its own,
    /// PFD.js handleBaroKnobInput) nor the Skyward plugin (its baro sync passes KOHLSMAN_SET through) clamps: the
    /// sim's own altimeter does. Measured on MSFS 2020, 2026-12-06 (C680-FINDINGS batch-typed-hotkeys.md), Ctrl+B's own
    /// <c>KOHLSMAN_SET</c> on both PFDs: 1090 held 1084, 1083 held 1083, 947 / 940 / 900 held 948.0625 (28.00 inHg in
    /// the sim's 1/16 hPa steps). The standby (index 3) takes the same stock event, not measured; MSFS 2024 is unmeasured.
    /// These limits cannot be read from the sim at runtime.
    /// </summary>
    public const double AltimeterMinHpa = 948, AltimeterMaxHpa = 1084, AltimeterMinInHg = 28.00, AltimeterMaxInHg = 32.01;

    /// <summary>A typed altimeter in hectopascals: an entry under 100 is inches (29.92 style).</summary>
    public static double Hectopascals(double typed) => typed < 100 ? typed * 33.8639 : typed;

    private const string ApuKnob = "XMLVAR_APU_StarterKnob_Pos";
    /// <summary>The APU knob's Start is momentary: it returns to On this long after the start pulse (measured, see C680_APU_KNOB).</summary>
    public const int ApuStartReturnMs = 1000;
    /// <summary>How long the CVR buttons are held (the test light lights after 3 s held, the vendor's CVR logic).</summary>
    public const int CvrTestHoldMs = 5500, CvrEraseHoldMs = 2500;
    /// <summary>
    /// How long after the Manual speed flag a typed speed target is sent: past the G3000 publisher's poll of the flag
    /// (300 ms measured enough, 6 of 6; this keeps a margin), so its FmsSpeedManager passes the set through ([C680-5]).
    /// </summary>
    public const int SpeedSetAfterManualMs = 500;
    /// <summary>When a held fire push (ASOBO_GT_Push_Button_Held) is released after its press.</summary>
    public const int HeldPushReleaseMs = 500;

    /// <summary>
    /// Press-and-release of an L:var button: 1 now, 0 after <paramref name="holdMs"/>. A press left at 1 is a button
    /// held down for the whole session. Both go on the unique path ([C680-24]): a second press repeats both strings.
    /// </summary>
    private static IReadOnlyList<C680Command> Pulse(string lvar, int holdMs)
        => new[] { new C680Command($"1 (>L:{lvar})"), new C680Command($"0 (>L:{lvar})", holdMs) };

    private static IReadOnlyList<C680Command> HeldPush(string press, string lvar)
        => new[] { new C680Command(press), new C680Command($"0 (>L:{lvar})", HeldPushReleaseMs) };

    /// <summary>Conditional stock toggle: fires the event only when the Bool SimVar disagrees with the pick.</summary>
    private static string ToggleTo(string simvar, bool on, string toggleEvent, int index = 1)
        => $"(A:{simvar}, Bool) {(on ? 0 : 1)} == if{{ {index} (>K:{toggleEvent}) }}";

    /// <summary>
    /// The GMC 7200's buttons: the stock toggle each push sends (with its index) and what its pick is gated on. NAV and APR
    /// are gated on the Garmin mode flag their rows read (NAV1 LOCK is on for an approach's LOC too, APPROACH HOLD is never
    /// written, so a pick keyed on either could be dropped or doubled). A pick sends the toggle only when the gate differs
    /// from it; a push of the panel button sends it as the cockpit push does (<see cref="Push"/>).
    /// </summary>
    private static readonly Dictionary<string, (string Gate, bool GateIsLVar, string Event, int Index)> ApToggles = new(StringComparer.Ordinal)
    {
        ["C680_AP_MASTER"] = ("AUTOPILOT MASTER", false, "AP_MASTER", 1),
        ["C680_AP_YD"] = ("AUTOPILOT YAW DAMPER", false, "YAW_DAMPER_TOGGLE", 1),
        ["C680_AP_FD_L"] = ("AUTOPILOT FLIGHT DIRECTOR ACTIVE:1", false, "TOGGLE_FLIGHT_DIRECTOR", 1),
        ["C680_AP_FD_R"] = ("AUTOPILOT FLIGHT DIRECTOR ACTIVE:2", false, "TOGGLE_FLIGHT_DIRECTOR", 2),
        ["C680_AP_HDG"] = ("AUTOPILOT HEADING LOCK", false, "AP_PANEL_HEADING_HOLD", 1),
        ["C680_AP_NAV"] = ("WTAP_Garmin_Nav_Mode_On", true, "AP_NAV1_HOLD", 1),
        ["C680_AP_APR"] = ("WTAP_Garmin_Approach_Mode_On", true, "AP_APR_HOLD", 1),
        ["C680_AP_BC"] = ("AUTOPILOT BACKCOURSE HOLD", false, "AP_BC_HOLD", 1),
        ["C680_AP_ALT"] = ("AUTOPILOT ALTITUDE LOCK", false, "AP_PANEL_ALTITUDE_HOLD", 1),
        ["C680_AP_VS"] = ("AUTOPILOT VERTICAL HOLD", false, "AP_PANEL_VS_HOLD", 1),
        ["C680_AP_FLC"] = ("AUTOPILOT FLIGHT LEVEL CHANGE", false, "FLIGHT_LEVEL_CHANGE", 1),
    };

    /// <summary>
    /// One push of a latching push button (<see cref="C680Pushes"/>), as the model's click code runs it: a vendor push
    /// flips its L:var (<c>(L:x) ! (&gt;L:x)</c>, SW_SOV_ELECTRICAL_Push_LVAR_Template and the Asobo pushes' LEFT_SINGLE_CODE),
    /// a covered one only with its cover open (the ENG FIRE pushes, [C680-28]), a circuit push toggles its circuit
    /// (SW_SOV_ELECTRICAL_Push_Circuit_Template), a GMC button sends its stock toggle. RUN/STOP and DUMP send per simulator
    /// what their pick sends, keyed on the state the row reads ([C680-21]). Every one goes on the unique path ([C680-24]):
    /// two pushes in a row are the same text.
    /// </summary>
    private static IReadOnlyList<C680Command> Push(C680Push push, C680Sim sim, Func<string, string?>? lvarOf)
    {
        string state = push.StateKey;
        if (ApToggles.TryGetValue(state, out var ap)) return One($"{ap.Index} (>K:{ap.Event})");
        switch (state)
        {
            case "C680_RUN_L" or "C680_RUN_R":
                int n = state == "C680_RUN_L" ? 1 : 2;
                if (sim == C680Sim.Fs2024) return One($"(>B:FUEL_RunStop_{n}_Toggle)");
                // MSFS 2020: the B: toggle does nothing from outside the model; the run input says where it is.
                return lvarOf?.Invoke(C680Pushes.StateRowIn(push, sim)) is { Length: > 0 } run
                    ? One($"(L:{run}, Bool) if{{ {RunStopFs2020(n, false)} }} els{{ {RunStopFs2020(n, true)} }}")
                    : Array.Empty<C680Command>();
            case "C680_PRESS_DUMP":
                return One(sim == C680Sim.Fs2020 ? "(>K:PRESSURIZATION_PRESSURE_DUMP_SWITCH)"
                    : "(B:PRESSURIZATION_Dump_Cover) if{ (A:PRESSURIZATION DUMP SWITCH, Bool) ! (>B:PRESSURIZATION_Dump_Set) }");
            case "C680_CABIN_INTERNET": return One($"'{CabinInternetCircuit}'_n (>K:ELECTRICAL_CIRCUIT_TOGGLE)");
            case "C680_HYD_AUX": return One($"{C680ElectricalSources.AuxHydPumpCircuit(sim)} (>K:ELECTRICAL_CIRCUIT_TOGGLE)");
        }
        if (lvarOf?.Invoke(state) is not { Length: > 0 } lvar) return Array.Empty<C680Command>();
        string flip = $"(L:{lvar}, Bool) ! (>L:{lvar}, Bool)";
        return One(state is "C680_FIRE_L" or "C680_FIRE_R" ? $"(L:{lvar}_Cover) 1 == if{{ {flip} }}" : flip);
    }

    /// <summary>As <see cref="ToggleTo"/>, keyed on an L:var 0/1.</summary>
    private static string ToggleToLVar(string lvar, bool on, string toggleEvent)
        => $"(L:{lvar}) 0 {(on ? "==" : "!=")} if{{ 1 (>K:{toggleEvent}) }}";

    /// <summary>Invariant fixed-point for RPN, never default interpolation (see architecture.md).</summary>
    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// The MSFS 2020 commands, each the code its input event runs (C680-FINDINGS sim2020-commands, 2026-12-05);
    /// null for a key whose 2024 form serves both. Every one is unique: a valueless one would be dropped on a
    /// repeat (VAR-4), STBY PWR TEST is held by repeating it, and each of the others can be moved in the cockpit
    /// between two identical picks.
    /// </summary>
    private static IReadOnlyList<C680Command>? Fs2020(string key, double value)
    {
        switch (key)
        {
            // Asobo's ASOBO_ELECTRICAL_Switch_Battery_STBY_Template (ID 3): battery 3 follows ON, OFF and TEST
            // through the plugin's passed-through TOGGLE_MASTER_BATTERY, and the position var is what the row reads.
            case "C680_STBY_PWR": return One(StandbyFs2020(Position(value)));
            // The generator switches' own SET_STATE (0 ON / 1 OFF / 2 RESET). RESET sends OFF's code, as the
            // cockpit does; the plugin models no reset. SET, never the cockpit's OFF TOGGLE: a toggle sent while
            // already off would turn it on.
            case "C680_GEN_L": return One(AlternatorFs2020(1, Position(value) == 0));
            case "C680_GEN_R": return One(AlternatorFs2020(2, Position(value) == 0));
            case "C680_APU_GEN": return One(ApuGeneratorFs2020(Position(value) == 0));
            // The 2020-only controls show the line (1 on line): a pick switches the generator on or off.
            case "C680_GEN_L_FS2020": return One(AlternatorFs2020(1, value > 0.5));
            case "C680_GEN_R_FS2020": return One(AlternatorFs2020(2, value > 0.5));
            case "C680_APU_GEN_FS2020": return One(ApuGeneratorFs2020(value > 0.5));
            // ENGINE_Starter_n's ON_STATE_CHANGED: toggle only while the starter is off.
            case "C680_STARTER_L": return One(StarterOnFs2020(1));
            case "C680_STARTER_R": return One(StarterOnFs2020(2));
            // The IGNITION_SET template's SET_STATE_ON/OFF; the plugin turns the ignition set into its run input.
            // SET-style events are absolute, so nothing gates them; Run keeps the mixture part (a Stop leaves it at 0).
            case "C680_RUN_L": case "C680_RUN_L_FS2020": return One(RunStopFs2020(1, value > 0.5));
            case "C680_RUN_R": case "C680_RUN_R_FS2020": return One(RunStopFs2020(2, value > 0.5));
            // The TWO_ENGINES DISENGAGE_STARTER code, then the click's own L:var.
            case "C680_STARTER_DISENG":
                return One("(A:GENERAL ENG STARTER:1, Bool) if{ (>K:TOGGLE_STARTER1) } (A:GENERAL ENG STARTER:2, Bool) if{ (>K:TOGGLE_STARTER2) } " +
                           "1 (>L:SW_SOV_STARTER_DISENGAGE, bool)");
            // DUMP: ASOBO_PRESSURIZATION_Dump_SubTemplate's SET_STATE_EXTERNAL (Pressurization_Subtemplates.xml:480/:511),
            // a toggle sent only when the switch differs from the pick. No cover check: on 2020 the cover's state cannot be
            // read from outside and its row is hidden; the K: event itself has none, the cover gates only the 3D click ([C680-28]).
            case "C680_PRESS_DUMP": return One(DumpFs2020(value > 0.5));
            case "C680_ELT": return One(EltFs2020(value > 0.5));
        }
        return null;
    }

    private static string DumpFs2020(bool dump)
        => $"(A:PRESSURIZATION DUMP SWITCH, Bool) {(dump ? 1 : 0)} != if{{ (>K:PRESSURIZATION_PRESSURE_DUMP_SWITCH) }}";

    /// <summary>
    /// The 2020 ELT switch (ASOBO_SAFETY_ELT_SubTemplate, TYPE ARM_ON, ID 1; Safety_Subtemplates.xml, package templates of
    /// MSFS 2020): the position's SET_STATE code, then the template's ON_STATE_CHANGED_EXTERNAL_CODE, which sends
    /// <c>K:ELT_ON</c> or <c>K:ELT_OFF</c> when <c>L:XMLVAR_ELT_STATE</c> and <c>A:ELT ACTIVATED</c> disagree. On (:416) sets
    /// the state to 2; Armed (:415-422) to 1, or to 3 (TEST/RESET) when picked within a second of a test while
    /// transmitting. Should ELT_ON/OFF be found not to act from MobiFlight, the fallbacks are <c>0|1 (&gt;K:ELT_SET)</c>,
    /// then a gated <c>(&gt;K:TOGGLE_ELT)</c> (C680-FINDINGS sweep2020-dump-elt.md, section 3): swap
    /// <see cref="EltFs2020Send"/> alone for either.
    /// </summary>
    private static string EltFs2020(bool on)
        => (on ? "2 (>L:XMLVAR_ELT_STATE) (E:SIMULATION TIME, second) (>L:XMLVAR_ELT_ACTIVATION_TIME)"
               : "(E:SIMULATION TIME, second) (L:XMLVAR_ELT_TEST_TIME) - 1 > (A:ELT ACTIVATED, Bool) and " +
                 "if{ 3 (>L:XMLVAR_ELT_STATE) (E:SIMULATION TIME, second) (>L:XMLVAR_ELT_TEST_TIME) } els{ 1 (>L:XMLVAR_ELT_STATE) }")
           + " " + EltFs2020Send;

    /// <summary>The ELT template's ON_STATE_CHANGED_EXTERNAL_CODE (ID 1): the K: event that moves <c>A:ELT ACTIVATED</c>.</summary>
    private const string EltFs2020Send = "(L:XMLVAR_ELT_STATE) 2 == (A:ELT ACTIVATED, Bool) s0 != if{ l0 if{ (>K:ELT_OFF) } els{ (>K:ELT_ON) } }";

    private static string StandbyFs2020(int position) => position switch
    {
        0 => "(A:ELECTRICAL MASTER BATTERY:3, bool) ! if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 0 (>L:XMLVAR_STBYBattery_Test) 0 (>L:XMLVAR_BatterySTBY_SwitchState)",
        1 => "(A:ELECTRICAL MASTER BATTERY:3, bool) if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 0 (>L:XMLVAR_STBYBattery_Test) 1 (>L:XMLVAR_BatterySTBY_SwitchState)",
        _ => "(A:ELECTRICAL MASTER BATTERY:3, bool) if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 1 (>L:XMLVAR_STBYBattery_Test) 2 (>L:XMLVAR_BatterySTBY_SwitchState)"
    };

    private static string AlternatorFs2020(int n, bool on) => $"{n} {(on ? 1 : 0)} (>K:2:ALTERNATOR_SET)";
    private static string ApuGeneratorFs2020(bool on) => $"3 {(on ? 1 : 0)} (>K:2:APU_GENERATOR_SWITCH_SET)";
    private static string StarterOnFs2020(int n) => $"(A:GENERAL ENG STARTER:{n}, Bool) ! if{{ (>K:TOGGLE_STARTER{n}) }}";
    private static string RunStopFs2020(int n, bool run)
        => run ? $"16384 (>K:MIXTURE{n}_SET) 1 (>K:TURBINE_IGNITION_SWITCH_SET{n})"
               : $"0 (>K:MIXTURE{n}_SET) 0 (>K:TURBINE_IGNITION_SWITCH_SET{n})";

    private static string Covered(string lvar, int value) => $"(L:{lvar}_Cover) 1 == if{{ {value} (>L:{lvar}) }}";

    /// <summary>A typed pitch trim (degrees, nose up positive) held to the trim stops.</summary>
    public static double ClampPitchTrimDegrees(double degrees) => Math.Clamp(degrees, -C680Trim.NoseDownStopDeg, C680Trim.NoseUpStopDeg);

    /// <summary>
    /// The line refusing a typed squawk a transponder cannot take: anything but a whole code of four octal digits
    /// (each 0 to 7, 0000 to 7777), so 1289 is refused, never sent as another code. Null for a valid code. Pure.
    /// </summary>
    public static string? SquawkRefusal(double typed)
    {
        const string refusal = "Squawk codes use the digits 0 to 7: enter 0000 to 7777";
        if (!double.IsFinite(typed) || typed < 0 || typed > 7777 || typed != Math.Floor(typed)) return refusal;
        return ((int)typed).ToString(CultureInfo.InvariantCulture).Any(c => c > '7') ? refusal : null;
    }

    /// <summary>
    /// What the pilot hears when the gear handle stays down: the model refuses the lift without the
    /// anti-retraction solenoid (weight on wheels). Null when the lift is allowed or not yet known.
    /// </summary>
    public static string? GearRefusal(double requested, double? solenoid)
        => requested < 0.5 && solenoid is < 0.5
            ? "Gear handle stays down. The anti-retraction solenoid is not energised."
            : null;

    /// <summary>The frequency the 121.5 pushes tune, in Hz, as the model's click code and its lights compare it (SOV_Logic.xml NAVCOM_Push_COM_n_Tune).</summary>
    public const int Com121Hz = 121_500_000;

    /// <summary>
    /// Whether COM n's active frequency (the MHz row) is the 121.5 push's frequency: the model lights the push's on
    /// legend (SEQ2) while <c>(A:COM ACTIVE FREQUENCY:n, Hz) 121500000 ==</c>, and its next press tunes the saved one back.
    /// </summary>
    public static bool IsOnCom121(double activeMHz) => Math.Round(activeMHz * 1000) == Com121Hz / 1000;

    private static string Com121(int n, string setEvent)
        => $"(A:COM ACTIVE FREQUENCY:{n}, Hz) {Com121Hz} != if{{ (A:COM ACTIVE FREQUENCY:{n}, Hz) (>L:SW_SOV_COM_{n}_Prev, HZ) {Com121Hz} (>K:{setEvent}) }} " +
           $"els{{ (L:SW_SOV_COM_{n}_Prev, HZ) 0 == if{{ 124850000 (>K:{setEvent}) }} els{{ (L:SW_SOV_COM_{n}_Prev, HZ) (>K:{setEvent}) }} }}";

    private static string Pct(double v) => Math.Round(Math.Clamp(v, -100, 100), 1).ToString("0.#", CultureInfo.InvariantCulture);

    public const string CabinInternetCircuit = "ATG_4000_BROADBAND_UT580";

    /// <summary>The ON/OFF/RESET switches whose RESET is spring-loaded back to OFF.</summary>
    public static bool SpringsFromResetToOff(string key)
        => key is "C680_GEN_L" or "C680_GEN_R" or "C680_APU_GEN";

    private static int OnOff(double v) => v > 0.5 ? 1 : 0;
    private static int Position(double v) => Math.Clamp((int)Math.Round(v), 0, 2);
    private static string GenWord(double v) => Position(v) switch { 0 => "On", 1 => "Off", _ => "Reset" };

    /// <summary>
    /// The reverser combo's position from the signed lever (GENERAL ENG THROTTLE LEVER POSITION,
    /// percent): at or above -5 % the reverser is stowed, down to -20 % it is at idle reverse,
    /// below that at maximum reverse.
    /// </summary>
    public static double ReverserKey(double leverPercent)
        => leverPercent > -5 ? 0 : leverPercent > -20 ? 1 : 2;

    /// <summary>
    /// MSFS 2024: RUN/STOP state is the plugin's run input <c>L:SW_SOV_ENGINE_RUN:n</c>, which the toggle flips.
    /// Never the mixture lever, which read 100 with the run input at 0 after a cold and dark load (2026-12-23), nor
    /// GENERAL ENG FUEL VALVE, which reads 1 at rest: gating on either made the Run press a no-op. MSFS 2020
    /// never gates (<see cref="RunStopFs2020"/>).
    /// </summary>
    private static string RunStop(int engine, bool run)
        => $"(L:SW_SOV_ENGINE_RUN:{engine}, Bool) {(run ? "! " : "")}if{{ (>B:FUEL_RunStop_{engine}_Toggle) }}";

    private static int ReverseSet(double detent) => (int)Math.Round(detent) switch
    {
        <= 0 => 0,
        1 => IdleReverseSet,
        _ => MaxReverseSet
    };

    private static string LeverSet(double percent)
        => Math.Round(Math.Clamp(percent, 0, 100) * 163.84).ToString("0", CultureInfo.InvariantCulture);

    private static IReadOnlyList<C680Command> One(string code) => new[] { new C680Command(code) };
}
