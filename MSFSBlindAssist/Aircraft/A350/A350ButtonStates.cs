namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>A button with no light of its own whose state the cockpit shows elsewhere: the variables it reads (all read
/// before it says anything), and the word for their values. <paramref name="Lamp"/> is a light of the button (its map node),
/// read as every lamp is (its bus power and ANN LT TEST included): <paramref name="Words"/> gets it as one more value after
/// the variables', 1 lit and 0 dark.</summary>
internal sealed record A350ButtonState(IReadOnlyList<string> Vars, Func<IReadOnlyList<double>, string> Words, string? Lamp = null)
{
    public A350ButtonState(string var, Func<double, string> word) : this(new[] { var }, v => word(v[0])) { }
}

/// <summary>
/// What a button row reads on its label (the owner's rule, 2026-10-27: a button shows its state where the cockpit shows
/// one). A button with lights reads its lit legends (<see cref="LegendState"/>); the ones below read the state they
/// switch, as the FCU and EFIS windows show it: the speed in knots or Mach, HDG-V/S or TRK-FPA, each side's baro unit
/// and STD or QNH. Each FCU knob's push and pull has the managed or selected mode it changes (measured in flight
/// 2026-10-26: `INI_ROLL_MODE` NAV 1, HDG 2, TRK 11; `INI_PITCH_MODE` V/S 8, FPA 11), which the mode call-out says and
/// no label shows (<see cref="KnobRows"/>). Momentary buttons with nothing to
/// show (calls, chronos, tests, the ISIS keys) read nothing. Pure.
/// </summary>
internal static class A350ButtonStates
{
    private static readonly A350ButtonState Speed = new("INI_MANAGED_SPEED", v => v >= 0.5 ? "Managed" : "Selected");
    // Managed while NAV is engaged (a heading preset in a NAV turn shows a number, dot 0) or armed: on the ground before
    // takeoff the FCU shows dashes and the managed dot (INI_FCU_HDG_DOT) while no lateral mode is engaged (live 2026-10-28).
    private static readonly A350ButtonState Heading = new(new[] { "INI_ROLL_MODE", "INI_FCU_HDG_DOT" },
        v => Math.Abs(v[0] - A350TypedEntry.NavRollMode) < 0.5 || v[1] >= 0.5 ? "Managed" : "Selected");
    private static readonly A350ButtonState Altitude = new("INI_FCU_ALT_DOT", v => v >= 0.5 ? "Managed" : "Selected");
    private static readonly A350ButtonState Vertical = new("INI_PITCH_MODE",
        v => Math.Abs(v - A350TypedEntry.VsPitchMode) < 0.5 || Math.Abs(v - A350TypedEntry.FpaPitchMode) < 0.5 ? "Engaged" : "Not engaged");

    // 2.0.0: an ADR and an IR key is a momentary key (a press writes 1 to L:INI_ADR<n>_PB_CMD / L:INI_IR<n>_PB_CMD, which the aircraft
    // takes on a later frame, within about a second). The aircraft keeps the latched state in INI_ADR<n>_BUTTON and INI_IR<n>_STATE
    // (1 on), the variables the key's OFF light reads; with the ADIRS mode selector OFF a press changes nothing, and the OFF light is
    // dark whatever the key's state. So On and Off come from the variable, and only Fault from the key's FAULT light.
    private static A350ButtonState Adirs(string stateVar, string faultLamp) =>
        new(new[] { stateVar }, v => AdirsState(v[0] >= 0.5, v[1] >= 0.5), faultLamp);

    /// <summary>An ADR or IR key's state: "On", "Off", "Fault" (the FAULT light lit, the key on) or "Fault and off" (two lit
    /// legends joined with "and", as <see cref="LegendState"/> joins them).</summary>
    public static string AdirsState(bool on, bool fault) => fault ? (on ? "Fault" : "Fault and off") : (on ? "On" : "Off");

    private static A350ButtonState BaroMode(int side) => new($"XMLVAR_Baro{side}_Mode", v => Math.Abs(v - 3) < 0.5 ? "STD" : "QNH");
    // 2.0.0, measured: the unit selector's position 1 is hectopascals and 0 inches of mercury; the aircraft makes
    // XMLVAR_Baro_Selector_HPA_<side> equal to the position, and the FCU's baro windows, call-outs and entries read that variable.
    private static A350ButtonState BaroUnit(int side) => new($"XMLVAR_Baro_Selector_HPA_{side}", v => v >= 0.5 ? "Hectopascals" : "Inches");

    // The display units' brightness and contrast keys read the level they move ("95 percent"). Declared before ByRow, which reads it.
    private static readonly IEnumerable<KeyValuePair<string, A350ButtonState>> DisplayLight =
        A350DisplayLight.Keys.Select(k => KeyValuePair.Create(k.RowKey, new A350ButtonState(k.Level, A350DisplayLight.Percent)));

    public static readonly IReadOnlyDictionary<string, A350ButtonState> ByRow = new Dictionary<string, A350ButtonState>(DisplayLight, StringComparer.Ordinal)
    {
        ["A350_FCU_SPD_MACH"] = new("INI_AIRSPEED_IS_MACH", v => v >= 0.5 ? "Mach" : "Knots"),
        ["A350_FCU_TRK_FPA"] = new("INI_TRACK_FPA_STATE", v => v >= 0.5 ? "TRK-FPA" : "HDG-V/S"),
        // The press only sends INI_FCU_ALTITUDE_MODE_COMMAND; the aircraft's state is INI_ALTITUDE_STATE (live 2026-10-28:
        // with 1 one knob click took 100 to 1000, with 0 it took 1000 to 1100).
        ["A350_FCU_ALT_SELECTOR"] = new("INI_ALTITUDE_STATE", v => v >= 0.5 ? "1000 feet" : "100 feet"),
        ["A350_FCU_SPD_KNOB_PUSH"] = Speed, ["A350_FCU_SPD_KNOB_PULL"] = Speed,
        ["A350_FCU_HDG_KNOB_PUSH"] = Heading, ["A350_FCU_HDG_KNOB_PULL"] = Heading,
        ["A350_FCU_ALT_KNOB_PUSH"] = Altitude, ["A350_FCU_ALT_KNOB_PULL"] = Altitude,
        ["A350_FCU_VS_KNOB_PUSH"] = Vertical, ["A350_FCU_VS_KNOB_PULL"] = Vertical,
        ["A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH"] = BaroMode(1), ["A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL"] = BaroMode(1),
        ["A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PUSH"] = BaroMode(2), ["A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PULL"] = BaroMode(2),
        ["A350_EFIS_QNH_UNIT_SELECTOR_LEFT"] = BaroUnit(1), ["A350_EFIS_QNH_UNIT_SELECTOR_RIGHT"] = BaroUnit(2),
    };

    /// <summary>The FCU knobs' push and pull rows: their mode is the mode call-out's to say ("Speed Mode: Managed"), never their
    /// label's (the owner, 2026-11-25: "Altitude knob push: selected" suggests the push selects; the output-mode keys say the mode).</summary>
    public static readonly IReadOnlySet<string> KnobRows = new HashSet<string>(StringComparer.Ordinal)
    {
        "A350_FCU_SPD_KNOB_PUSH", "A350_FCU_SPD_KNOB_PULL", "A350_FCU_HDG_KNOB_PUSH", "A350_FCU_HDG_KNOB_PULL",
        "A350_FCU_ALT_KNOB_PUSH", "A350_FCU_ALT_KNOB_PULL", "A350_FCU_VS_KNOB_PUSH", "A350_FCU_VS_KNOB_PULL",
    };

    // A navaid key lights for VOR and ADF alike (the cockpit XML's one legend): live 2026-10-30 the captain's VOR 1 key went
    // Off, VOR, ADF (the light still on), Off, the ADF option fitted (INI_OPTION_ADF; without it the ADF step never comes).
    private static A350ButtonState Navaid(string side, int n) => new(new[] { $"INI_{side}_VOR{n}_ACTIVE", $"INI_{side}_ADF{n}_ACTIVE" },
        v => v[0] >= 0.5 ? "VOR" : v[1] >= 0.5 ? "ADF" : "Off");

    // A press lets a FIRE button out, and no other press takes it back. While it stands out the APU does not start and the agents
    // are armed, and no light of its own says so (live 2026-12-25: the APU's button left out after a fire, its light off, START
    // doing nothing). The cockpit shows it standing out: the button's animation reads this variable.
    private static A350ButtonState Fire(string id) =>
        new(new[] { $"INI_FIRE_{id}_FIRE_PB" }, v => FireState(v[0] >= 0.5, v[1] >= 0.5), $"FIRE_{id}_LIGHT");

    /// <summary>A FIRE button's state: its light, and that it stands out once pressed ("On", "Off, released").</summary>
    public static string FireState(bool released, bool light) => (light ? "On" : "Off") + (released ? ", released" : "");

    /// <summary>Buttons whose light says less than the state they switch, or lights at other times (the ADIRS keys' OFF light is
    /// dark while the mode selector is OFF): their label reads the state, not the light.</summary>
    public static readonly IReadOnlyDictionary<string, A350ButtonState> OverLamps = new Dictionary<string, A350ButtonState>(StringComparer.Ordinal)
    {
        ["A350_EFIS_BSK_1_LEFT"] = Navaid("CPT", 1), ["A350_EFIS_BSK_5_LEFT"] = Navaid("CPT", 2),
        ["A350_EFIS_BSK_1_RIGHT"] = Navaid("FO", 1), ["A350_EFIS_BSK_5_RIGHT"] = Navaid("FO", 2),
        ["A350_IRS_ADR_1"] = Adirs("INI_ADR1_BUTTON", "IRS_ADR_1_SEQ1_LIGHT"), ["A350_IRS_ADR_2"] = Adirs("INI_ADR2_BUTTON", "IRS_ADR_2_SEQ1_LIGHT"),
        ["A350_IRS_ADR_3"] = Adirs("INI_ADR3_BUTTON", "IRS_ADR_3_SEQ1_LIGHT"),
        ["A350_IRS_IR_1"] = Adirs("INI_IR1_STATE", "IRS_IR_1_SEQ1_LIGHT"), ["A350_IRS_IR_2"] = Adirs("INI_IR2_STATE", "IRS_IR_2_SEQ1_LIGHT"),
        ["A350_IRS_IR_3"] = Adirs("INI_IR3_STATE", "IRS_IR_3_SEQ1_LIGHT"),
        ["A350_FIRE_ENG_1"] = Fire("ENG_1"), ["A350_FIRE_ENG_2"] = Fire("ENG_2"), ["A350_FIRE_APU"] = Fire("APU"),
    };

    /// <summary>
    /// A button's lights read together: one light reads On or Off; several read their lit legends ("Available",
    /// "Squib and discharged"), a legend with no word of its own (a master light's lower half) reading On, and Off when
    /// none is lit. A legend is the light's name after the button's name, without "light".
    /// </summary>
    public static string LegendState(string rowName, IReadOnlyList<(string LampName, bool Lit)> lamps)
    {
        if (lamps.Count == 1)
            return lamps[0].Lit ? "On" : "Off";
        var words = lamps.Where(l => l.Lit).Select(l => Legend(rowName, l.LampName)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (words.Count == 0)
            return "Off";
        string text = string.Join(" and ", words);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>A display power key's state: its unit's, as the units were last read ("On", "Off", "Starting", "Failed"); null for a row
    /// that is no power key and before the units were ever read, never a guess.</summary>
    public static string? PowerKeyState(string rowKey, Display.A350UnitStates units) =>
        Display.A350UnitStates.PowerKeys.TryGetValue(rowKey, out var unit) ? units.StateOf(unit) switch
        {
            Display.A350UnitState.On => "On",
            Display.A350UnitState.Off => "Off",
            Display.A350UnitState.Starting => "Starting",
            Display.A350UnitState.Failed => "Failed",
            _ => null,
        } : null;

    /// <summary>A button the pilot presses and holds: whether the cockpit has it held down, then its lights as
    /// <see cref="LegendState"/> reads them, if it has any ("Pressed, light on").</summary>
    public static string HeldState(bool held, string? lights)
    {
        string state = held ? "Pressed" : "Not pressed";
        return lights switch
        {
            null => state,
            "On" or "Off" => $"{state}, light {lights.ToLowerInvariant()}",
            _ => $"{state}, {lights}",
        };
    }

    private static string Legend(string rowName, string lampName)
    {
        string legend = lampName.StartsWith(rowName, StringComparison.OrdinalIgnoreCase) ? lampName[rowName.Length..] : lampName;
        legend = legend.Trim();
        if (legend.EndsWith("light", StringComparison.OrdinalIgnoreCase))
            legend = legend[..^"light".Length].Trim();
        return legend.Length == 0 || legend.Equals("lower", StringComparison.OrdinalIgnoreCase) ? "on" : legend;
    }
}
