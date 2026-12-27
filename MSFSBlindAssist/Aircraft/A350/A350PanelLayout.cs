using System.Globalization;
using System.Text;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>What a panel row does when the pilot operates it.</summary>
public enum A350RowAction { Set, Press, Increase, Decrease, Custom, Typed }

/// <summary>A row after placement: the variable key MSFSBA registers, and what it drives.</summary>
/// <param name="Positions">State value → spoken word, for a Set row's combo; empty for the rest.</param>
public sealed record A350PlacedRow(string Key, string Name, A350RowAction Action, A350Control? Control,
    IReadOnlyDictionary<double, string> Positions);

public sealed class A350Placement
{
    /// <summary>Section → panel names, in cockpit order.</summary>
    public Dictionary<string, List<string>> Structure { get; } = new();
    /// <summary>Panel name → placed rows, in cockpit order.</summary>
    public Dictionary<string, List<A350PlacedRow>> RowsByPanel { get; } = new();
}

/// <summary>
/// The A350's panels. The section and panel a control belongs to come from the component tree iniBuilds grouped
/// the cockpit by (A350_INTERIOR / OVERHEAD, EFIS, MIP, PEDESTAL, MISC / group), so an iniBuilds update is picked up
/// by regenerating the map. A section's panels stand as the First Officer's flows first touch them (<see cref="PanelOrder"/>);
/// a control iniBuilds files under another group goes to its own panel through
/// <see cref="ControlPanels"/> (the jettison buttons sit in FUEL, the RAT button in ELEC). Rows keep the cockpit
/// file's order, in a panel both pilots' controls sit on the shared rows first, then each pilot's (<see cref="SideRank"/>).
/// Guard covers are not rows (they move only the 3D model: their Set code writes O: variables alone),
/// nor are controls the map cannot drive (the levers, which are hand-written), nor controls that serve no function in the
/// sim (<see cref="NoFunctionControls"/>).
/// </summary>
public static partial class A350PanelLayout
{
    public static readonly IReadOnlyList<string> SectionOrder = new[]
    {
        "Overhead", "Glareshield", "Instrument", "Pedestal", "Cockpit", "Exterior",
    };

    private static readonly Dictionary<string, string> AreaSections = new(StringComparer.Ordinal)
    {
        ["OVERHEAD"] = "Overhead",
        ["EFIS"] = "Glareshield",
        ["MIP"] = "Instrument",
        ["PEDESTAL"] = "Pedestal",
        ["MISC"] = "Cockpit",
        ["EXTERIOR"] = "Exterior",
    };

    /// <summary>Whether a map control is placed on a panel at all: not an RMP's keypad or page key, which the RMP window
    /// presses (<see cref="IsRmpScreenKey"/>), nor a twin of another row (<see cref="HiddenControls"/>), nor a control that
    /// does nothing in the sim (<see cref="NoFunctionControls"/>).</summary>
    public static bool IsPlaced(A350Control control) =>
        control.Kind is not (A350Kinds.Cover or A350Kinds.None) && !DeferredPanels.Contains(control.Panel)
        && !HiddenControls.Contains(Short(control.Id))
        && !NoFunctionControls.Contains(Short(control.Id))
        && !(control.Panel == RmpGroup && IsRmpScreenKey(Short(control.Id)));

    /// <summary>The section a panel's order lists it in, else iniBuilds' area's.</summary>
    public static string SectionFor(A350Control control)
    {
        string panel = PanelFor(control);
        foreach (var section in PanelOrder.Keys)
            if (OrderOf(section).Contains(panel))
                return section;
        return AreaSections.TryGetValue(control.Area, out var byArea) ? byArea : "Cockpit";
    }

    /// <summary>The panel a control sits on: on the one panel split by seat (<see cref="SidePanels"/>, the oxygen masks), its
    /// side's own panel when its name says a side, as every side's twin's does ([VAR-1]: "Captain oxygen mask test"), else the
    /// shared part.</summary>
    public static string PanelFor(A350Control control)
    {
        string panel = SharedPanelFor(control);
        if (!SidePanels.TryGetValue(panel, out var split))
            return panel;
        string name = NameFor(control);
        return name.StartsWith("Captain ", StringComparison.Ordinal) ? split.Captain
            : name.StartsWith("First officer ", StringComparison.Ordinal) ? split.FirstOfficer
            : split.Shared;
    }

    private static string SharedPanelFor(A350Control control)
    {
        if (control.Panel == RmpGroup)
            return RmpPanel(Short(control.Id));
        if (A350DisplayLight.IsKey(control.Id))
            return A350DisplayLight.Panel;
        if (ControlPanels.TryGetValue(Short(control.Id), out var own))
            return own;
        return PanelNames.TryGetValue(control.Panel, out var panel) ? panel : SpokenWord(control.Panel.Replace('_', ' '));
    }

    /// <summary>The input event id without its <c>AIRLINER_</c> prefix.</summary>
    public static string Short(string id) =>
        id.StartsWith("AIRLINER_", StringComparison.OrdinalIgnoreCase) ? id.Substring("AIRLINER_".Length) : id;

    /// <summary>The spoken name of a placed control.</summary>
    public static string NameFor(A350Control control)
    {
        string id = Short(control.Id);
        if (control.Panel == RmpGroup)
            return RmpName(id, control.Title);
        if (NameOverrides.TryGetValue(id, out var name))
            return name;
        return SpokenWord(string.IsNullOrWhiteSpace(control.Title) ? id.Replace('_', ' ') : control.Title);
    }

    /// <summary>State value → spoken word for a Set row: the layout's override where there is one, else iniBuilds'
    /// word in sentence case, else "Position n".</summary>
    public static IReadOnlyDictionary<double, string> PositionWords(A350Control control)
    {
        // A lever's words are already spoken (the A380's and A320's, A350Levers).
        IReadOnlyDictionary<double, string>? overrides =
            PositionOverrides.TryGetValue(Short(control.Id), out var own) ? own : RmpPositions(Short(control.Id)) ?? A350Levers.WordsFor(control.Id);
        // A knob that steps (2.0.0: the ND mode and range encoders) has no positions in the map: its words are the override's.
        if (control.Kind == A350Kinds.Encoder && A350SteppedSelector.ForControl(control.Id) != null && overrides != null)
            return new Dictionary<double, string>(overrides);
        var words = new Dictionary<double, string>();
        foreach (var (position, label) in control.OrderedPositions())
        {
            string word = overrides != null && overrides.TryGetValue(position, out var o) ? o
                : string.IsNullOrWhiteSpace(label) ? $"Position {position.ToString(CultureInfo.InvariantCulture)}"
                : SpokenWord(label);
            words[control.StateForPosition(position)] = word;
        }
        return words;
    }

    /// <summary>Abbreviations pilots say as letters, kept in capitals by <see cref="SpokenWord"/>.</summary>
    private static readonly HashSet<string> SpokenAsLetters = new(StringComparer.OrdinalIgnoreCase)
    {
        "AC", "ACMS", "ADIRS", "ADR", "APU", "ATC", "AVNCS", "BAT", "CAB", "CKPT", "CTR", "CVR", "DC", "DFDR", "ELEC",
        "ELM", "ELT", "EMER", "ENG", "EVAC", "FADEC", "GND", "HF", "HP", "IDG", "IFEC", "IR", "IRS", "ISOL", "LP", "LT", "OIS",
        "PAX", "PRIM", "PURS", "PWR", "RAT", "RCDR", "ROP", "ROW", "SEC", "STBY", "SVCE", "SW", "TK", "VHF", "XBLEED",
        "XFR",
    };

    /// <summary>
    /// Spoken form of one of iniBuilds' upper-case tooltip words: sentence case ("SEAT BELTS" → "Seat belts"),
    /// except that a single letter, a token with a digit ("1A", "N1") and an abbreviation said as letters
    /// ("BAT 1", "APU GEN") keep their capitals. Tokens are separated by spaces, '/', '-', '(', ')' and '&amp;',
    /// which are kept as they were.
    /// </summary>
    public static string SpokenWord(string word)
    {
        if (string.IsNullOrWhiteSpace(word))
            return word;
        string trimmed = word.Trim();
        var spoken = new StringBuilder(trimmed.Length);
        bool first = true;
        int i = 0;
        while (i < trimmed.Length)
        {
            if (IsWordSeparator(trimmed[i]))
            {
                spoken.Append(trimmed[i++]);
                continue;
            }
            int start = i;
            while (i < trimmed.Length && !IsWordSeparator(trimmed[i]))
                i++;
            spoken.Append(SpokenToken(trimmed.Substring(start, i - start), first));
            first = false;
        }
        return spoken.ToString();
    }

    private static bool IsWordSeparator(char c) => c is ' ' or '/' or '-' or '(' or ')' or '&';

    private static string SpokenToken(string token, bool first)
    {
        if (token.Any(char.IsAsciiDigit))
            return token.ToUpperInvariant();
        if ((token.Length == 1 && char.IsLetter(token[0])) || SpokenAsLetters.Contains(token))
            return token.ToUpperInvariant();
        string lower = token.ToLowerInvariant();
        return first ? char.ToUpperInvariant(lower[0]) + lower.Substring(1) : lower;
    }

    /// <summary>A copy of a map control that reads its state from <paramref name="stateVar"/> (<see cref="StateVarOverrides"/>); the
    /// shared map itself is left as generated.</summary>
    private static A350Control WithStateVar(A350Control c, string stateVar) => new()
    {
        Id = c.Id, Key = c.Key, Area = c.Area, Panel = c.Panel, Title = c.Title, Kind = c.Kind, Event = c.Event,
        StateVar = stateVar, StateUnit = c.StateUnit, Scale = c.Scale, Positions = c.Positions, Values = c.Values, Press = c.Press,
        Rest = c.Rest, Note = c.Note, Checklist = c.Checklist, Action = c.Action,
    };

    /// <summary>Places every placed map control in map (cockpit file) order, panels in <see cref="PanelOrder"/>.
    /// An ND mode or range knob is one selector row (<see cref="A350SteppedSelector"/>); an encoder whose value the cockpit shows is one typed row (<see cref="A350TypedEntry"/>); any other becomes two
    /// rows ("… increase", "… decrease"). Each RMP's tuning panel holds rows of no map control (<see cref="A350RmpTuning"/>).</summary>
    public static A350Placement Place(A350ControlMap map)
    {
        var placement = new A350Placement();
        foreach (var section in SectionOrder)
            placement.Structure[section] = new List<string>();
        for (int rmp = 1; rmp <= 3; rmp++)
            RowsFor(placement, "Pedestal", A350RmpTuning.TuningPanel(rmp)).AddRange(A350RmpTuning.Rows(rmp));

        foreach (var mapControl in A350Levers.Merge(map.Controls))   // the levers are hand-written (A350Levers)
        {
            if (!IsPlaced(mapControl))
                continue;
            var control = StateVarOverrides.TryGetValue(Short(mapControl.Id), out var stateVar) ? WithStateVar(mapControl, stateVar) : mapControl;
            var rows = RowsFor(placement, SectionFor(control), PanelFor(control));
            string name = NameFor(control);
            switch (control.Kind)
            {
                case A350Kinds.Toggle when IsMomentary(control):
                case A350Kinds.Selector when IsMomentary(control):
                    rows.Add(new A350PlacedRow(control.Key, name, A350RowAction.Press, control, new Dictionary<double, string>()));
                    break;
                case A350Kinds.Toggle:
                case A350Kinds.Command:
                case A350Kinds.Selector:
                case A350Kinds.Spring:
                    rows.Add(new A350PlacedRow(control.Key, name, A350RowAction.Set, control, PositionWords(control)));
                    break;
                case A350Kinds.Knob:
                    // A slider, 0 to 100 percent; a temperature selector a list of its bands' words (TemperatureSelectors).
                    rows.Add(new A350PlacedRow(control.Key, name, A350RowAction.Set, control,
                        TemperatureSelectors.TryGetValue(Short(control.Id), out var bands)
                            ? new Dictionary<double, string>(bands) : new Dictionary<double, string>()));
                    break;
                case A350Kinds.Button:
                case A350Kinds.Hold:
                    rows.Add(new A350PlacedRow(control.Key, name, A350RowAction.Press, control, new Dictionary<double, string>()));
                    break;
                case A350Kinds.Encoder when control.Id == A350RunwayCondition.KnobId:
                    // The knob's turn as one combo, a click a step (A350RunwayConditionKnob): its positions are the codes a pick can
                    // carry, its items come from the knob's menu at run time.
                    rows.Add(new A350PlacedRow(A350RunwayCondition.Key, A350RunwayCondition.Name, A350RowAction.Custom, control,
                        A350RunwayCondition.Codes));
                    break;
                case A350Kinds.Encoder when A350SteppedSelector.ForControl(control.Id) != null:
                    // The ND mode and range knobs (2.0.0 encoders): one selector row, a pick steps the knob to the position.
                    rows.Add(new A350PlacedRow(control.Key, name, A350RowAction.Set, control, PositionWords(control)));
                    break;
                case A350Kinds.Encoder when A350TypedEntry.ForControl(control.Id) is { } typed:
                    // A value the cockpit shows is typed, as the released aircraft type theirs.
                    rows.Add(new A350PlacedRow(typed.Key, typed.Name, A350RowAction.Typed, control, new Dictionary<double, string>()));
                    // The ISIS's knob also works its menu, which no typed QNH does ([A350-62]): its steps too, as the SND's.
                    if (typed == A350TypedEntry.IsisQnh) AddSteps();
                    break;
                case A350Kinds.Encoder:
                    AddSteps();
                    break;
            }
            void AddSteps()
            {
                rows.Add(new A350PlacedRow(control.Key + "#INC", name + " increase", A350RowAction.Increase, control, new Dictionary<double, string>()));
                rows.Add(new A350PlacedRow(control.Key + "#DEC", name + " decrease", A350RowAction.Decrease, control, new Dictionary<double, string>()));
            }
        }

        // A panel both pilots' controls sit on: the shared rows, then the captain's, then the first officer's (OrderBy is stable, so
        // each group keeps the cockpit file's order; a panel of one side or of none is left as placed).
        foreach (var rows in placement.RowsByPanel.Values)
        {
            if (!rows.Any(r => SideRank(r.Name) == 1) || !rows.Any(r => SideRank(r.Name) == 2))
                continue;
            var bySide = rows.OrderBy(r => SideRank(r.Name)).ToList();
            rows.Clear();
            rows.AddRange(bySide);
        }

        StandAsWorked(placement, A350RunwayCondition.PullKey, A350RunwayCondition.Key, A350RunwayCondition.PushKey);
        // The Air panel's four bleeds together at its head: the map lists the crossbleed first and the others last.
        StandAsWorked(placement, "A350_AIR_APU_BLEED", "A350_AIR_ENG_BLEED_1", "A350_AIR_ENG_BLEED_2", "A350_AIR_X_BLEED");
        // The refuel panel: its power, the mode, the quantity, the valves, then its test (the map lists them by name).
        StandAsWorked(placement, "A350_FUEL_PANEL_POWER_SUPPLY_GUARD", "A350_FUEL_PANEL_POWER_SUPPLY", "A350_FUEL_PANEL_MODE_SELECT",
            "A350_REFUEL_PRESELECT_INCREASE", "A350_REFUEL_PRESELECT_DECREASE", "A350_FUEL_PANEL_L", "A350_FUEL_PANEL_CTR", "A350_FUEL_PANEL_R",
            "A350_FUEL_PANEL_SHUTOFF_TEST_GUARD", "A350_FUEL_PANEL_SHUTOFF_TEST");

        foreach (var (section, panels) in placement.Structure)
        {
            var order = OrderOf(section);
            var ordered = panels.OrderBy(p => order.IndexOf(p) is int at && at >= 0 ? at : int.MaxValue)
                .ToList();   // a panel the order does not name keeps its place after the named ones (OrderBy is stable)
            panels.Clear();
            panels.AddRange(ordered);
        }
        foreach (var section in placement.Structure.Where(s => s.Value.Count == 0).Select(s => s.Key).ToList())
            placement.Structure.Remove(section);
        return placement;
    }

    /// <summary>The rows of <paramref name="keys"/>, all in one panel, stand there in that order at the place of the first of them: the
    /// runway condition knob's pull, its condition and its push, as the knob is worked (the owner, 2026-12-20; the map lists the push
    /// first and the knob last); the Air panel's bleeds. A panel that lacks one of them is left as placed.</summary>
    private static void StandAsWorked(A350Placement placement, params string[] keys)
    {
        foreach (var rows in placement.RowsByPanel.Values)
        {
            var found = keys.Select(k => rows.Find(r => r.Key == k)).ToList();
            if (found.Any(r => r is null)) continue;
            int at = found.Min(r => rows.IndexOf(r!));
            rows.RemoveAll(r => keys.Contains(r.Key));
            rows.InsertRange(at, found!);
            return;
        }
    }

    private static List<A350PlacedRow> RowsFor(A350Placement placement, string section, string panel)
    {
        if (!placement.RowsByPanel.TryGetValue(panel, out var rows))
        {
            rows = new List<A350PlacedRow>();
            placement.RowsByPanel[panel] = rows;
            if (!placement.Structure.TryGetValue(section, out var panels))
                placement.Structure[section] = panels = new List<string>();
            panels.Add(panel);
        }
        return rows;
    }
}
