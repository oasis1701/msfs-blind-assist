using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>One cockpit light a panel shows: the lamp node it is, what a pilot calls it, its rule and its bus.</summary>
public sealed class A350Lamp
{
    private readonly IReadOnlyDictionary<string, string> _keyOf;

    internal A350Lamp(string node, string name, string panel, A350LampRule rule, A350LightPower power, string? controlId = null,
        bool annunciatorTest = true)
    {
        ControlId = controlId;
        Node = node;
        Name = name;
        Panel = panel;
        Rule = rule;
        Power = power;
        AnnunciatorTest = annunciatorTest;
        _keyOf = rule.Inputs.Select((input, i) => (input, key: i == 0 ? Key : A350PanelLamps.InputKey(input)))
            .ToDictionary(p => p.input, p => p.key, StringComparer.Ordinal);
        var keys = rule.Inputs.Select(KeyFor).ToList();
        if (A350PanelLamps.PowerKeyFor(power) is string powerKey)
            keys.Add(powerKey);
        if (annunciatorTest)
            keys.Add(A350PanelLamps.AnnLtKey);
        InputKeys = keys;
    }

    /// <summary>Whether ANN LT TEST lights it: every lamp of the map (the cockpit's rule is state OR test, times its bus's
    /// light power; the map keeps the state); not a mechanical indicator.</summary>
    public bool AnnunciatorTest { get; }

    /// <summary>The lamp's node in the generated map, e.g. <c>ELEC_BAT_1_SEQ1_LIGHT</c>.</summary>
    public string Node { get; }

    /// <summary>The map control whose button this lamp is on, or null for an indicator of its own.</summary>
    public string? ControlId { get; }

    /// <summary>The variable the cockpit's integral lighting (the panel backlight) is: a lamp that reads only it (the six display
    /// power keys' only light, the display brightness keys') is a backlight, lit whenever the panel lighting is up, never offered
    /// as a light.</summary>
    public const string IntegralLightingVar = "INI_CKPT_LT_INTEG";

    public string Name { get; }
    public string Panel { get; }
    public A350LampRule Rule { get; }
    public A350LightPower Power { get; }

    /// <summary>Its MSFSBA variable key, which streams the rule's first variable and carries its status line.</summary>
    public string Key => "A350_LT_" + Node;

    /// <summary>The key a variable of its rule arrives under: the first under the lamp's own key, the others under
    /// shared <see cref="A350PanelLamps.InputKey"/> keys.</summary>
    public string KeyFor(string input) => _keyOf[input];

    /// <summary>Every key the lamp is made of: its rule's inputs, then its bus's light power.</summary>
    public IReadOnlyList<string> InputKeys { get; }

    /// <summary>Whether the cockpit shows the lamp lit, its rule (or ANN LT at TEST, position 0) AND its bus's light power,
    /// from values read by key; null while an input of its rule or its power is unread.</summary>
    public bool? IsLit(Func<string, double?> read)
    {
        if (Rule.IsLit(input => read(KeyFor(input))) is not bool state)
            return null;
        if (AnnunciatorTest && read(A350PanelLamps.AnnLtKey) is double annLt && annLt < 0.5)
            state = true;
        if (A350PanelLamps.PowerKeyFor(Power) is not string powerKey)
            return state;
        return read(powerKey) is double powered ? state && powered >= 0.5 : null;
    }
}

/// <summary>
/// The cockpit lights each curated panel shows, generated from the map's lamps (the aircraft's own emissive rules):
/// a lamp belongs to the placed row whose control id is the longest prefix of its node (<c>ELEC_BAT_1_SEQ1_LIGHT</c>
/// → BAT 1), and is named after it plus its legend. A legend that reads nothing but its own switch's position is
/// left out: the row already says it. A lamp lights as the cockpit shows it, its rule AND its bus's light power
/// (<c>INI_AC_LIGHTS_FAILURE</c>, <c>INI_DC_LIGHTS_FAILURE</c>, 1 = powered, as on the A300).
/// </summary>
public static class A350PanelLamps
{
    public const string AcPowerKey = "A350_LIGHTS_AC_POWER";
    public const string AcPowerVar = "INI_AC_LIGHTS_FAILURE";
    public const string DcPowerKey = "A350_LIGHTS_DC_POWER";
    public const string DcPowerVar = "INI_DC_LIGHTS_FAILURE";
    public const string AnnLtVar = "INI_ANNLT_SWITCH";
    public const string AnnLtKey = "A350_IN_" + AnnLtVar;

    private static readonly Regex NodeTail = new(@"(_SEQ\d+)?(_PANEL)?_LIGHT$", RegexOptions.CultureInvariant);

    /// <summary>A legend named from the suffix of the variable it reads, first match wins.</summary>
    private static readonly (string Suffix, string Legend)[] Legends =
    {
        ("_FAULT", "fault"), ("_FAILURE", "fault"), ("_OVHT", "overheat"), ("_SMOKE", "smoke"),
        ("_DISCH", "discharged"), ("_SQUIB", "squib"), ("_AVAILABLE", "available"), ("_AVAIL", "available"),
        ("_OPEN", "open"), ("_ISOL", "isolated"), ("_CALL", "call"), ("_END", "end"), ("_ON", "on"),
        // The OIS transfer keys' legends, a side's suffix last (INI_DU_OIS_ON_CENTER_INOP_L, _ON_L, INI_DU_DISPLAY_CYCLE_AVAIL_L),
        // measured live 2026-12-18: ON and AVAIL as "on" and "available" like every other legend of the table, INOP as INOP.
        ("_INOP_L", "INOP"), ("_INOP_R", "INOP"), ("_ON_L", "on"), ("_ON_R", "on"), ("_AVAIL_L", "available"), ("_AVAIL_R", "available"),
    };

    /// <summary>The variables that gate a whole side's lights, multiplied or ANDed into every rule of it (the EFIS panel's
    /// availability, first in the rule of each of its key lights): a gate says whether the side's lights can show at all, never
    /// which legend this one is, so it never names a light (<see cref="LegendOf"/>).</summary>
    private static readonly HashSet<string> Gates = new(StringComparer.Ordinal) { "INI_EFIS_L_AVAIL", "INI_EFIS_R_AVAIL" };

    /// <summary>A lamp's name where the generated one is vague: its legend, as printed on the button.</summary>
    private static readonly Dictionary<string, string> NameOverrides = new(StringComparer.Ordinal)
    {
        ["EVAC_COMMAND_SEQ1_LIGHT"] = "EVAC light",
        ["CALLS_EMER_SEQ1_LIGHT"] = "EMER call light",   // its row is "EMER call", its legend CALL
        // Instrument panel: the BRAKES HOT legend on the fan button; OIS VIEW OFFSIDE's INOP (the other side views this
        // side's OIS) and its own ON.
        ["LDG_BRK_HOT_SEQ1_LIGHT"] = "Brakes hot light",
        ["LDG_AUTO_BRK_SEQ1_LIGHT"] = "A/BRK light",
        ["OIS_VIEW_OFFSIDE_LEFT_SEQ1_LIGHT"] = "Captain OIS view offside INOP light",
        ["OIS_VIEW_OFFSIDE_LEFT_SEQ2_LIGHT"] = "Captain OIS view offside on light",
        ["OIS_VIEW_OFFSIDE_RIGHT_SEQ1_LIGHT"] = "First officer OIS view offside INOP light",
        ["OIS_VIEW_OFFSIDE_RIGHT_SEQ2_LIGHT"] = "First officer OIS view offside on light",
        // ADIRS: each IR and ADR button's OFF legend, lit while it is off and its ADIRS runs.
        ["IRS_IR_1_SEQ2_LIGHT"] = "IR 1 off light", ["IRS_IR_2_SEQ2_LIGHT"] = "IR 2 off light", ["IRS_IR_3_SEQ2_LIGHT"] = "IR 3 off light",
        ["APU_START_SEQ2_LIGHT"] = "APU start on light",   // ON while starting, until AVAIL
        // FCU: the mode buttons' lit bar; the master lights' two halves; one light per test button.
        ["FCU_AP_1_SEQ1_LIGHT"] = "AP 1 light", ["FCU_AP_2_SEQ1_LIGHT"] = "AP 2 light", ["FCU_ATHR_SEQ1_LIGHT"] = "A/THR light",
        ["FCU_LOC_SEQ1_LIGHT"] = "LOC light", ["FCU_APPR_SEQ1_LIGHT"] = "APPR light", ["FCU_ALT_SEQ1_LIGHT"] = "ALT light",
        ["FCU_MASTER_CAUTION_LEFT_SEQ1_LIGHT"] = "Captain master caution light",
        ["FCU_MASTER_CAUTION_LEFT_SEQ2_LIGHT"] = "Captain master caution lower light",
        ["FCU_MASTER_CAUTION_RIGHT_SEQ1_LIGHT"] = "First officer master caution light",
        ["FCU_MASTER_CAUTION_RIGHT_SEQ2_LIGHT"] = "First officer master caution lower light",
        ["FCU_MASTER_WARNING_LEFT_SEQ1_LIGHT"] = "Captain master warning light",
        ["FCU_MASTER_WARNING_RIGHT_SEQ1_LIGHT"] = "First officer master warning light",
        ["FCU_AUTO_LAND_LEFT_SEQ1_LIGHT"] = "Captain autoland light", ["FCU_AUTO_LAND_RIGHT_SEQ1_LIGHT"] = "First officer autoland light",
        ["FCU_ATC_MSG_LEFT_SEQ1_LIGHT"] = "Captain ATC message light", ["FCU_ATC_MSG_RIGHT_SEQ1_LIGHT"] = "First officer ATC message light",
        // Each cargo isolation valve's upper legend: lit while the valve and its button disagree.
        ["CARGO_AIR_COND_AFT_ISOL_VALVE_SEQ1_LIGHT"] = "Aft isolation valves fault light",
        ["CARGO_AIR_COND_FWD_ISOL_VALVE_SEQ1_LIGHT"] = "Forward isolation valves fault light",
        ["CARGO_AIR_COND_BULK_ISOL_VALVE_SEQ1_LIGHT"] = "Bulk isolation valves fault light",
        ["GND_HYD_GREEN_ELEC_PUMP_AUTO_SEQ2_LIGHT"] = "Green electric pump override on light",
        ["GND_HYD_YELLOW_ELEC_PUMP_AUTO_SEQ2_LIGHT"] = "Yellow electric pump override on light",
        ["ELEC_EXT_1_SEQ2_LIGHT"] = "EXT 1 on light", ["ELEC_EXT_2_SEQ2_LIGHT"] = "EXT 2 on light",
        // The DRIVE buttons' lower legend: the IDG disconnected.
        ["ELEC_IDG_1A_SEQ2_LIGHT"] = "DRIVE 1A off light", ["ELEC_IDG_1B_SEQ2_LIGHT"] = "DRIVE 1B off light",
        ["ELEC_IDG_2A_SEQ2_LIGHT"] = "DRIVE 2A off light", ["ELEC_IDG_2B_SEQ2_LIGHT"] = "DRIVE 2B off light",
        ["IRS_ADR_1_SEQ2_LIGHT"] = "ADR 1 off light", ["IRS_ADR_2_SEQ2_LIGHT"] = "ADR 2 off light", ["IRS_ADR_3_SEQ2_LIGHT"] = "ADR 3 off light",
        // Pedestal: each engine master's upper legend is its FIRE light (INI_ENG_n_FIRE).
        ["ENG_MASTER_1_SEQ1_LIGHT"] = "ENG 1 master fire light", ["ENG_MASTER_2_SEQ1_LIGHT"] = "ENG 2 master fire light",
        // EMER DESCENT's ARMED (INI_EMER_DES_ARMED_LIGHT). (The OIS transfer keys' INOP, ON and AVAIL are named by their variables'
        // suffixes, Legends; the cockpit door's OPEN and FAULT are Indicators.)
        ["EMER_DESCENT_SEQ2_LIGHT"] = "Emergency descent armed light",
    };

    /// <summary>Lamps read with a steadier variable beside their emissive rule. MASTER WARN flashes, 0.5 s lit and 0.5 s
    /// dark, and the 1 Hz delivery caught only its dark phase for a whole fire test, twice in three (live 2026-10-28);
    /// INI_MASTER_WARNING_ACTIVE holds 1 for the whole warning until the pilot's press puts it out. An autopilot disconnect
    /// warning (AUTO FLT AP OFF) leaves it at 0: INI_AUTOPILOT_DISCONNECT_LIGHT holds 1 instead, until the same press (live
    /// 2026-10-30; read only from its legends it was said four times in 21 s). Its legends still count (anything lighting
    /// one without a warning), and both legends of a side read one rule: one light per side.</summary>
    private static readonly Dictionary<string, string> SteadyRules = new(StringComparer.Ordinal)
    {
        ["FCU_MASTER_WARNING_LEFT_SEQ1_LIGHT"] = MasterWarning("CAPT"),
        ["FCU_MASTER_WARNING_LEFT_SEQ2_LIGHT"] = MasterWarning("CAPT"),
        ["FCU_MASTER_WARNING_RIGHT_SEQ1_LIGHT"] = MasterWarning("FO"),
        ["FCU_MASTER_WARNING_RIGHT_SEQ2_LIGHT"] = MasterWarning("FO"),
    };

    private static string MasterWarning(string side) =>
        $"(L:INI_MASTER_WARNING_{side}_TOP) (L:INI_MASTER_WARNING_{side}_BOTTOM) or (L:INI_MASTER_WARNING_ACTIVE) or (L:INI_AUTOPILOT_DISCONNECT_LIGHT) or";

    /// <summary>Indicator lamps with no control of their own: node → the panel they sit on and their name, shown after
    /// the panel's button lights.</summary>
    private static readonly (string Node, string Panel, string Name)[] Indicators =
    {
        ("CARGO_SMOKE_BOTTLE_1_DISCH_LIGHT", "Cargo and Cabin Smoke", "Bottle 1 discharged light"),
        ("CARGO_SMOKE_BOTTLE_2_DISCH_LIGHT", "Cargo and Cabin Smoke", "Bottle 2 discharged light"),
        ("CARGO_SMOKE_BOTTLE_3_DISCH_LIGHT", "Cargo and Cabin Smoke", "Bottle 3 discharged light"),
        ("VENT_AVNCS_SMOKE_SEQ1_LIGHT", "Ventilation", "Avionics smoke light"),
        ("MLG_BAY_LIGHT_SEQ1_LIGHT", "Fire", "MLG bay fire light"),
        ("IRS_ON_BAT_LIGHT", "ADIRS", "IRS on battery light"),
        ("CABIN_LAVATORY_SEQ1_LIGHT", "Cabin", "Lavatory occupied light"),
        // The pedestal door panel's OPEN and FAULT lights: OPEN reads the door itself (INI_COCKPIT_DOOR), so it stays beside the door's
        // rows though the panel's switch has no row (A350PanelLayout.NoFunctionControls, 2026-12-21).
        ("CKPT_DOOR_LT_SEQ1_LIGHT", "Doors and Hatches", "Cockpit door open light"),
        ("CKPT_DOOR_LT_SEQ2_LIGHT", "Doors and Hatches", "Cockpit door fault light"),
        // Found 2026-10-28 by scanning every emissive material's variables against what MSFSBA reads. The glareshield's
        // sidestick priority lights: the upper legend the green CAPT or F/O, the lower the red arrow toward the side with
        // priority (the A320 family's layout); the gear lever's red arrow (gear not down in landing configuration).
        ("FCU_SIDESTICK_PRIORITY_LEFT_SEQ1_LIGHT", "Warnings", "Captain priority light"),
        ("FCU_SIDESTICK_PRIORITY_LEFT_SEQ2_LIGHT", "Warnings", "Captain priority arrow light"),
        ("FCU_SIDESTICK_PRIORITY_RIGHT_SEQ1_LIGHT", "Warnings", "First officer priority light"),
        ("FCU_SIDESTICK_PRIORITY_RIGHT_SEQ2_LIGHT", "Warnings", "First officer priority arrow light"),
        ("LDG_ARROW_SEQ1_LIGHT", "Gear", "Gear lever red arrow light"),
        // The ECAM control panel's SD knob light (no placed control's name prefixes the node): 1 while a system page the pilot chose
        // is shown, 0 on the automatic page and with the status page alone (live 2026-12-19). It follows the page selection, which
        // the "System display page" line speaks, so it never speaks (IniBuildsA350Definition.IsEcho).
        ("ECAM_SD_SEQ1_LIGHT", "ECAM Control Panel", "SD knob light"),
        // Each RMP's LOAD key light, on its tuning panel: the key is the RMP window's, no row (A350PanelLayout.IsRmpScreenKey).
        ("RMP_LOAD_1_SEQ1_LIGHT", "Captain RMP", "Captain load light"),
        ("RMP_LOAD_2_SEQ1_LIGHT", "First Officer RMP", "First officer load light"),
        ("RMP_LOAD_3_SEQ1_LIGHT", "RMP 3", "RMP 3 load light"),
        // Each RMP's light beside its BRT/OFF knob: its first state lit with the knob at 0 (live 2026-10-28), its second, red, with the RMP
        // failed (live 2026-12-25, all three failed on the tablet).
        ("RMP_1_OFF_LIGHT_SEQ1_LIGHT", "Captain RMP", "Captain RMP off light"),
        ("RMP_1_OFF_LIGHT_SEQ2_LIGHT", "Captain RMP", "Captain RMP fault light"),
        ("RMP_2_OFF_LIGHT_SEQ1_LIGHT", "First Officer RMP", "First officer RMP off light"),
        ("RMP_2_OFF_LIGHT_SEQ2_LIGHT", "First Officer RMP", "First officer RMP fault light"),
        ("RMP_3_OFF_LIGHT_SEQ1_LIGHT", "RMP 3", "RMP 3 off light"),
        ("RMP_3_OFF_LIGHT_SEQ2_LIGHT", "RMP 3", "RMP 3 fault light"),
    };

    /// <summary>Indicators the map has no lamp node for, read from their own variable, shown after the map's: each oxygen
    /// mask's flow blinker, yellow while oxygen flows (its PRESS TO TEST held, live 2026-10-28), mechanical, so no bus;
    /// each beside its mask. 1.2.8 renamed their variables (INI_OXY_BLINKER_&lt;seat&gt;, the observers 1 and 2); the lights keep
    /// their 1.2.7 nodes, and so their keys.</summary>
    private static readonly (string Node, string Panel, string Name, string State)[] OwnIndicators =
    {
        // The refuel panel (2.0.0). HI LVL by its placard; the aircraft lights each while its tank receives fuel (the module's
        // IsTankRecievingFuel, live 2026-12-24) and all with the shutoff test, and the model only behind the open door, on AC light power.
        ("REFUEL_PANEL_L", "Refuel", "Left wing HI LVL light", "(L:INI_REFUEL_PANEL_L_LT) (L:INI_Refuel_Door) and"),
        ("REFUEL_PANEL_CTR", "Refuel", "Center HI LVL light", "(L:INI_REFUEL_PANEL_CTR_LT) (L:INI_Refuel_Door) and"),
        ("REFUEL_PANEL_R", "Refuel", "Right wing HI LVL light", "(L:INI_REFUEL_PANEL_R_LT) (L:INI_Refuel_Door) and"),
        // OVERFLOW and FAULT light with the shutoff test alone; no model file reads them, so they have the module's variable only.
        ("REFUEL_PANEL_OVERFLOW", "Refuel", "Refuel overflow light", "(L:INI_REFUEL_PANEL_OVERFLOW_LT) 0.5 >"),
        ("REFUEL_PANEL_FAULT", "Refuel", "Refuel fault light", "(L:INI_REFUEL_PANEL_FAULT_LT) 0.5 >"),
        ("OXYTEST_BLINKER_CPT", "Captain Oxygen Mask", "Captain oxygen flow blinker", "(L:INI_OXY_BLINKER_CPT) 0.5 >"),
        ("OXYTEST_BLINKER_FO", "First Officer Oxygen Mask", "First officer oxygen flow blinker", "(L:INI_OXY_BLINKER_FO) 0.5 >"),
        ("OXYTEST_BLINKER_TO", "Observer Oxygen Masks", "Third occupant oxygen flow blinker", "(L:INI_OXY_BLINKER_1) 0.5 >"),
        ("OXYTEST_BLINKER_4TH", "Observer Oxygen Masks", "Fourth occupant oxygen flow blinker", "(L:INI_OXY_BLINKER_2) 0.5 >"),
    };

    /// <summary>The button an own indicator answers, whose label says it: the refuel panel's shutoff test.</summary>
    private static readonly Dictionary<string, string> OwnControls = new(StringComparer.Ordinal)
    {
        ["REFUEL_PANEL_OVERFLOW"] = "AIRLINER_FUEL_PANEL_SHUTOFF_TEST", ["REFUEL_PANEL_FAULT"] = "AIRLINER_FUEL_PANEL_SHUTOFF_TEST",
    };

    /// <summary>An own indicator's light power: the refuel panel's HI LVL lights AC, the mechanical ones none.</summary>
    private static A350LightPower OwnPower(string node) =>
        node is "REFUEL_PANEL_L" or "REFUEL_PANEL_CTR" or "REFUEL_PANEL_R" ? A350LightPower.Ac : A350LightPower.None;

    public static string? PowerKeyFor(A350LightPower power) => power switch
    {
        A350LightPower.Ac => AcPowerKey,
        A350LightPower.Dc => DcPowerKey,
        _ => null,
    };

    /// <summary>The key a variable some lamp reads, other than as its first, arrives under: <c>A350_IN_</c> + its name.</summary>
    public static string InputKey(string input) => "A350_IN_" + input;

    /// <summary>The lights of the placed rows in <paramref name="sections"/>, panel by panel in row order.</summary>
    public static IReadOnlyList<A350Lamp> Resolve(A350ControlMap map, A350Placement placement, IEnumerable<string> sections)
    {
        var byControl = new Dictionary<string, List<A350MapLamp>>(StringComparer.Ordinal);
        // Each control's lamp prefix worked out once, in the ids' own order so a tie goes the same way (tools review
        // 2026-10-30: two strings for every lamp and control pair were about 35 MB per resolve).
        var owners = map.Controls.Select(c => c.Id).ToHashSet(StringComparer.Ordinal)
            .Where(id => id.StartsWith("AIRLINER_", StringComparison.Ordinal))
            .Select(id => (Id: id, Prefix: id["AIRLINER_".Length..], Under: id["AIRLINER_".Length..] + "_"))
            .ToList();
        foreach (var lamp in map.Lamps)
            if (OwnerOf(lamp.Node, owners) is string id)
            {
                if (!byControl.TryGetValue(id, out var list))
                    byControl[id] = list = new List<A350MapLamp>();
                list.Add(lamp);
            }

        var byNode = map.Lamps.GroupBy(l => l.Node).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var lamps = new List<A350Lamp>();
        foreach (var section in sections)
            foreach (var panel in placement.Structure[section])
            {
                foreach (var row in placement.RowsByPanel[panel])
                {
                    if (row.Control is not { } control || !byControl.TryGetValue(control.Id, out var own))
                        continue;
                    string? stateVar = control.StateVarName;
                    var rules = new HashSet<string>(StringComparer.Ordinal);
                    var rowLamps = new List<(A350MapLamp Lamp, A350LampRule Rule, string Legend)>();
                    foreach (var mapLamp in own.OrderBy(l => l.Node, StringComparer.Ordinal))
                    {
                        if ((control.Kind == A350Kinds.Selector || A350SteppedSelector.ForControl(control.Id) != null)
                            && mapLamp.Node.EndsWith("_PANEL_LIGHT", StringComparison.Ordinal))
                            continue;   // a selector position's marker (the ND knobs' too, 2.0.0 encoders): the row already says the position
                        string state = SteadyRules.GetValueOrDefault(mapLamp.Node, mapLamp.State);
                        if (!rules.Add(state))
                            continue;   // a second legend lit by the same rule (ATC MSG, AUTOLAND, MASTER WARN): one light
                        var rule = A350LampRule.Parse(state);
                        if (stateVar != null && rule.Inputs.All(i => i == stateVar))
                            continue;   // its switch's own position legend
                        if (IsBacklight(rule))
                            continue;   // a backlight: lit whenever the panel lighting is up, no annunciator of the key
                        rowLamps.Add((mapLamp, rule, LegendOf(mapLamp.Node, rule, stateVar)));
                    }
                    foreach (var (mapLamp, rule, legend) in rowLamps)
                    {
                        // A button's only light with no legend word of its own is just its light (CSTR, VOR 1).
                        bool alone = rowLamps.Count == 1 && legend is "upper legend" or "lower legend" or "";
                        string name = NameOverrides.TryGetValue(mapLamp.Node, out var given) ? given
                            : alone || legend.Length == 0 ? $"{row.Name} light" : $"{row.Name} {legend} light";
                        lamps.Add(new A350Lamp(mapLamp.Node, name, panel, rule, mapLamp.Power, control.Id));
                    }
                }
                foreach (var (node, onPanel, name) in Indicators)
                    if (onPanel == panel && byNode.TryGetValue(node, out var indicator))
                        lamps.Add(new A350Lamp(node, name, panel, A350LampRule.Parse(indicator.State), indicator.Power));
                foreach (var (node, onPanel, name, state) in OwnIndicators)
                    if (onPanel == panel)
                        lamps.Add(new A350Lamp(node, name, panel, A350LampRule.Parse(state), OwnPower(node),
                            OwnControls.GetValueOrDefault(node), annunciatorTest: false));
            }
        return lamps;
    }

    /// <summary>Whether a rule reads nothing but the integral panel lighting (<see cref="A350Lamp.IntegralLightingVar"/>).</summary>
    internal static bool IsBacklight(A350LampRule rule) => rule.Inputs.Count > 0 && rule.Inputs.All(i => i == A350Lamp.IntegralLightingVar);

    /// <summary>The control id (<c>AIRLINER_</c> + prefix) a lamp node belongs to: the longest one its base starts with.</summary>
    private static string? OwnerOf(string node, List<(string Id, string Prefix, string Under)> owners)
    {
        string baseName = NodeTail.Replace(node, "");
        string? best = null;
        foreach (var (id, prefix, under) in owners)
            if ((baseName == prefix || baseName.StartsWith(under, StringComparison.Ordinal))
                && (best == null || id.Length > best.Length))
                best = id;
        return best;
    }

    /// <summary>The legend from the first variable the rule reads other than its switch's own; failing a known suffix,
    /// which legend it is on the button.</summary>
    private static string LegendOf(string node, A350LampRule rule, string? stateVar)
    {
        // A side's gate is never a legend, and a light the gate is multiplied into is the key's own light (CSTR, WX, LS: its one
        // light, whatever its other variables are called: INI_WXR_ON is the weather radar being on, not an ON legend).
        if (rule.Inputs.Any(Gates.Contains))
            return "";
        string? other = rule.Inputs.FirstOrDefault(i => i != stateVar);
        if (other != null)
            foreach (var (suffix, legend) in Legends)
                if (other.EndsWith(suffix, StringComparison.Ordinal))
                    return legend;
        // An engine's hydraulic SUPPLY button: its lower legend is SHUT, lit while its fire shut-off valve is shut.
        if (node.StartsWith("HYD_SUPPLY_ENG_", StringComparison.Ordinal) && node.Contains("_SEQ2_", StringComparison.Ordinal))
            return "shut";
        return node.Contains("_SEQ1_", StringComparison.Ordinal) ? "upper legend"
            : node.Contains("_SEQ2_", StringComparison.Ordinal) ? "lower legend"
            : "";
    }
}
