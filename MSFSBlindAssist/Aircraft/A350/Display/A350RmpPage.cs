namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>A line of an RMP's screen and what presses it.</summary>
/// <param name="Key">The key a press on this line presses (A350Rmp's name: LSKn the right-hand key of row n, ADKn the left-hand one), or null.</param>
/// <param name="Typed">The line takes a typed entry: its key, then the digits (the LS and VOR pages' frequencies and courses).</param>
/// <param name="IsFrequency">A typed line's entry is a frequency, else a course.</param>
/// <param name="EntryUnderWay">A radio's standby shows digits typed and not loaded: what the pilot reads, never what the radio holds.</param>
public sealed record RmpLine(string Spoken, string? Key = null, bool Typed = false, bool IsFrequency = false, bool EntryUnderWay = false);

/// <summary>
/// An RMP's screen, page by page, read from where each page draws its texts (live 2026-10-30): the radio pages' active and standby, the
/// NAV page and its LS and VOR pages (a frequency left under FREQ, a course right under CRS, each entry taken once its digits are
/// complete), the squawk, the MENU and the datalink router's pages. The screen has three rows of side keys: y about 160, 340 and 516;
/// a right-hand item draws its ">" at x 1037, a left-hand one its "&lt;" at x 40. The SQUAWK line is at the foot of most pages. Pure.
/// </summary>
public static class A350RmpPage
{
    private const float LeftColumn = 400, RightColumn = 600;

    /// <summary>The row of side keys a text stands on, 1 to 3.</summary>
    private static int Row(float y) => y < 250 ? 1 : y < 430 ? 2 : 3;

    private static string Words(IEnumerable<DrawnCell> cells) => string.Join(" ", cells.OrderBy(c => c.X).Select(c => c.Text));

    public static IReadOnlyList<RmpLine> Read(A350DrawCapture capture)
    {
        var cells = A350GroundDisplays.Cells(capture.Texts);
        var squawk = cells.Where(c => c.Text.StartsWith("SQUAWK", StringComparison.Ordinal)).ToList();
        var page = cells.Except(squawk).ToList();
        var lines = new List<RmpLine>();
        if (page.Any(c => c.Text == "FREQ")) TuningPage(page, lines);
        else if (page.Any(c => c.Text == "STBY RAD NAV")) NavPage(page, lines);
        else if (page.Any(c => c.Text == "DATALINK COM STATUS")) ComStatus(page, lines);
        else if (page.Any(c => c.Text is "DATALINK INIT" or "VHF DATALINK PROVIDER")) LabelledPage(page, lines);
        else if (page.Any(c => c.Text == "SQWK")) SquawkPage(page, lines);
        else if (page.Any(c => c.Text is "MENU" or "DATALINK ROUTER" && c.Y < 120)) KeyList(page, lines);
        else RadioPage(page, lines, capture.Shapes ?? Array.Empty<DrawnShape>());
        // What no rule read still reads: a sighted pilot sees it. A page's own headings are said in its lines' words.
        foreach (var rest in page.Where(c => c.Text is not ("_" or "." or "FREQ" or "CRS" or "STBY" or "EQPT STATUS" or "DTLNK COM STATUS") && !c.Text.Contains('!')
                     && !lines.Any(l => l.Spoken.Contains(c.Text, StringComparison.Ordinal))).OrderBy(c => c.Y).ThenBy(c => c.X))
            lines.Add(new RmpLine(A350DrawLayout.Speak(new[] { rest })));
        lines.AddRange(squawk.Select(c => new RmpLine(A350DrawLayout.Speak(new[] { c }))));
        return lines;
    }

    private static readonly System.Text.RegularExpressions.Regex VhfLine = new(
        @"^VHF(?<line>[1-3]): active (?<active>[^,]+), \w+; standby (?<standby>[^,]+), \w+(; [^;]+)?$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>What VHF <paramref name="line"/> holds in a slot by the screen, in Hz; null when the VHF page is not up or the slot holds
    /// no frequency (VHF 3 while it is the datalink radio shows DATA).</summary>
    public static double? VhfHz(IReadOnlyList<RmpLine> lines, int line, bool active) =>
        VhfShown(lines, line, active) is { } shown && double.TryParse(shown, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double mhz) ? Math.Round(mhz * 1_000_000) : null;

    /// <summary>What VHF <paramref name="line"/>'s slot shows, as drawn ("121.500", or "DATA" while VHF 3 is the datalink radio); null
    /// when the VHF page is not up, and for a standby whose digits are typed and not loaded yet: a tune is not confirmed by its own keys.</summary>
    public static string? VhfShown(IReadOnlyList<RmpLine> lines, int line, bool active)
    {
        string number = line.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var match = lines.Where(l => active || !l.EntryUnderWay).Select(l => VhfLine.Match(l.Spoken))
            .FirstOrDefault(m => m.Success && m.Groups["line"].Value == number);
        return match?.Groups[active ? "active" : "standby"].Value;
    }

    private static readonly System.Text.RegularExpressions.Regex RadioLine = new(
        @"^V?HF(?<line>[1-3]): (active|standby) ", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Whether the page has a radio on <paramref name="line"/> (VHF 1 to 3, HF 1 and 2), whose line select key takes a typed
    /// frequency; on any other page that key does something of the page's own.</summary>
    public static bool IsRadio(IReadOnlyList<RmpLine> lines, int line)
    {
        string number = line.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return lines.Select(l => RadioLine.Match(l.Spoken)).Any(m => m.Success && m.Groups["line"].Value == number);
    }

    /// <summary>The radio pages: each radio named in the middle column, active left, standby right (cyan: the one the knob tunes). The
    /// label STBY the RMP draws over the selected standby is no line: the cyan already tells it (over line 1 at the top; over line 2 or 3
    /// at y 460 with line 3 selected, sim check 2026-11-26).</summary>
    private static void RadioPage(List<DrawnCell> cells, List<RmpLine> lines, IReadOnlyList<DrawnShape> shapes)
    {
        bool OverSelectedStandby(DrawnCell label) => label.X >= RightColumn
            && cells.Any(c => c.X >= RightColumn && c.Colour == "cyan" && c.Y > label.Y && c.Y - label.Y <= 130);
        var used = new HashSet<DrawnCell>(cells.Where(c => c.Text == "STBY" && (c.Y < 120 || OverSelectedStandby(c))));
        foreach (var name in cells.Where(c => c.X is >= LeftColumn and < RightColumn && c.Y >= 120).OrderBy(c => c.Y).ToList())
        {
            var active = cells.FirstOrDefault(c => !used.Contains(c) && c.X < LeftColumn && Math.Abs(c.Y - name.Y) <= 12);
            var right = cells.Where(c => !used.Contains(c) && c.X >= RightColumn && Math.Abs(c.Y - name.Y) <= 12).ToList();
            var typed = right.Where(IsEntryCharacter).ToList();
            var standby = typed.Count > 0 ? Entered(typed) : right.FirstOrDefault();
            if (active == null && standby == null) continue;
            used.Add(name);
            var parts = new List<string>();
            if (active != null) { used.Add(active); parts.Add($"active {active.Text}, {active.Colour}"); }
            if (standby != null) { used.Add(standby); used.UnionWith(typed); parts.Add($"standby {standby.Text}, {standby.Colour}"); }
            // The radio this RMP transmits on is named in black in a green box; the others are white (OTHH, 2026-12-25: VHF 1 on the
            // captain's, VHF 2 on the first officer's, none on the third). It stands there all the time, not only while the key is
            // held; a box of another colour is said as drawn, not as this.
            if (name.Colour == "black" && BoxBehind(name, shapes) is { } box)
                parts.Add(box == "green" ? "selected to transmit, green" : "highlighted, " + box);
            lines.Add(new RmpLine($"{name.Text}: " + string.Join("; ", parts), EntryUnderWay: typed.Count > 0));
        }
        foreach (var rest in cells.Where(c => !used.Contains(c)).OrderBy(c => c.Y).ThenBy(c => c.X))
            lines.Add(new RmpLine(A350DrawLayout.Speak(new[] { rest }), rest.X >= RightColumn && rest.Y >= 430 ? A350Rmp.LineSelectKey(Row(rest.Y)) : null));
    }

    /// <summary>A character of an entry typed and not complete or loaded, drawn one by one 40 px apart ("1", "2", "8", ".", "2", "0", "0",
    /// 2026-12-24; "1", "1", "_", ".", "_", "_", 2026-12-26).</summary>
    private static bool IsEntryCharacter(DrawnCell c) => c.Text.Length == 1 && (char.IsDigit(c.Text[0]) || c.Text[0] is '.' or '_');

    /// <summary>An entry under way as one text: what is typed of it, the places still empty ("_") and a point with nothing after it left
    /// out; "blank" before its first digit.</summary>
    private static DrawnCell Entered(IEnumerable<DrawnCell> characters)
    {
        var typed = characters.OrderBy(c => c.X).ToList();
        string text = string.Concat(typed.Select(c => c.Text)).Replace("_", "", StringComparison.Ordinal).TrimEnd('.');
        return typed[0] with { Text = text.Length > 0 ? text : "blank" };
    }

    /// <summary>The colour of the smallest filled box a text stands in; null with none.</summary>
    private static string? BoxBehind(DrawnCell text, IReadOnlyList<DrawnShape> shapes) =>
        shapes.Where(s => s.Kind == "fill" && s.X0 - 2 <= text.X && text.X <= s.X1 + 2 && s.Y0 - 2 <= text.Y && text.Y <= s.Y1 + 2
                && A350Rgba.NameOf(s.Colour) != "black")
            .OrderBy(s => (s.X1 - s.X0) * (s.Y1 - s.Y0)).Select(s => A350Rgba.NameOf(s.Colour)).FirstOrDefault();

    /// <summary>The NAV page as drawn: its title, STBY RAD NAV, then its LS and VOR keys in the colour they show (grey until standby radio
    /// navigation is on). The title is no side key: the window's STBY RAD NAV button switches it (<see cref="A350Rmp.StbyRadNav"/>).</summary>
    private static void NavPage(List<DrawnCell> cells, List<RmpLine> lines)
    {
        var items = RightHandItems(cells);
        lines.Add(new RmpLine(A350DrawLayout.Speak(new[] { cells.First(c => c.Text == "STBY RAD NAV") })));
        lines.AddRange(items);
    }

    /// <summary>The LS and VOR pages: a frequency left under FREQ, a course right under CRS, per receiver.</summary>
    private static void TuningPage(List<DrawnCell> cells, List<RmpLine> lines)
    {
        // The RMP's messages stand under the last row, at y 656 ("VHF1 REVERTED TO PREV ENTRY", read as the LS's frequency, 2026-12-26).
        var values = cells.Where(c => c.Text is not ("FREQ" or "CRS") && c.Y is > 120 and < 600 && (c.X < LeftColumn || c.X is >= 800 and < 950)).ToList();
        foreach (int row in values.Select(v => Row(v.Y)).Distinct().OrderBy(r => r))
        {
            string name = cells.FirstOrDefault(c => c.X is >= LeftColumn and < RightColumn && c.Text.StartsWith("VOR", StringComparison.Ordinal) && Row(c.Y) == row)?.Text ?? "LS";
            foreach (var side in values.Where(v => Row(v.Y) == row).GroupBy(v => v.X < LeftColumn).OrderByDescending(g => g.Key))
            {
                bool frequency = side.Key;
                var value = side.All(IsEntryCharacter) ? Entered(side) : side.First();
                string shown = value.Text.Contains('!') ? "not set" : value.Text;
                lines.Add(new RmpLine($"{name} {(frequency ? "frequency" : "course")}: {shown}, {value.Colour}",
                    frequency ? A350Rmp.ActivationKey(row) : A350Rmp.LineSelectKey(row), Typed: true, IsFrequency: frequency));
            }
        }
        // The status in the middle (ILS over ACTIVE) reads as one line, and the page's own item (GLS).
        var status = cells.Where(c => c.X is >= LeftColumn and < RightColumn && !c.Text.StartsWith("VOR", StringComparison.Ordinal)).OrderBy(c => c.Y).ToList();
        if (status.Count > 0)
            lines.Add(new RmpLine($"{string.Join(" ", status.Select(c => c.Text))}, {status[0].Colour}"));
        lines.AddRange(RightHandItems(cells.Where(c => c.Text != "CRS" && !values.Contains(c)).ToList()));
    }

    private static void SquawkPage(List<DrawnCell> cells, List<RmpLine> lines)
    {
        var label = cells.First(c => c.Text == "SQWK");
        var code = cells.FirstOrDefault(c => c.Text.All(char.IsDigit) && c.Text.Length == 4);
        foreach (var c in cells.Where(c => c != label && c != code).OrderBy(c => c.Y))
        {
            // The mode over the label; the code under it; the ident key on the third row's left.
            if (code != null && c.Y > code.Y && lines.All(l => !l.Spoken.StartsWith("SQWK", StringComparison.Ordinal)))
                lines.Add(new RmpLine($"SQWK: {code.Text}, {code.Colour}"));
            lines.Add(new RmpLine(A350DrawLayout.Speak(new[] { c }), c.X < LeftColumn ? A350Rmp.ActivationKey(Row(c.Y)) : null));
        }
        if (code != null && lines.All(l => !l.Spoken.StartsWith("SQWK", StringComparison.Ordinal)))
            lines.Add(new RmpLine($"SQWK: {code.Text}, {code.Colour}"));
    }

    /// <summary>A page's title over its side keys: the MENU and the datalink router.</summary>
    private static void KeyList(List<DrawnCell> cells, List<RmpLine> lines)
    {
        lines.AddRange(cells.Where(c => c.Y < 120).Select(c => new RmpLine(A350DrawLayout.Speak(new[] { c }))));
        lines.AddRange(RightHandItems(cells));
        lines.AddRange(LeftHandItems(cells));
    }

    /// <summary>The right-hand items: a text beside the ">" on its row, its key that row's.</summary>
    private static IEnumerable<RmpLine> RightHandItems(List<DrawnCell> cells) =>
        cells.Where(c => c.Text == ">").OrderBy(c => c.Y).Select(arrow =>
        {
            var label = cells.FirstOrDefault(c => c.Text != ">" && c.X >= RightColumn && Math.Abs(c.Y - arrow.Y) <= 12);
            return new RmpLine($"{label?.Text} >, {arrow.Colour}".TrimStart(), A350Rmp.LineSelectKey(Row(arrow.Y)));
        });

    /// <summary>The left-hand items: "&lt;" and the text beside it, its key that row's.</summary>
    private static IEnumerable<RmpLine> LeftHandItems(List<DrawnCell> cells) =>
        cells.Where(c => c.Text == "<").OrderBy(c => c.Y).Select(arrow =>
        {
            var label = cells.FirstOrDefault(c => c.Text != "<" && c.X < LeftColumn && Math.Abs(c.Y - arrow.Y) <= 12);
            return new RmpLine($"< {label?.Text}, {arrow.Colour}", A350Rmp.ActivationKey(Row(arrow.Y)));
        });

    /// <summary>DATALINK INIT and VHF DATALINK PROVIDER: a title; each label over its value, on the left and on the right; a cyan key.</summary>
    private static void LabelledPage(List<DrawnCell> cells, List<RmpLine> lines)
    {
        lines.AddRange(cells.Where(c => c.Y < 120).Select(c => new RmpLine(A350DrawLayout.Speak(new[] { c }))));
        var body = cells.Where(c => c.Y >= 120 && c.Text != "<" && !LeftHandItems(cells).Any(l => l.Spoken.Contains(c.Text, StringComparison.Ordinal) && c.Y > 480)).ToList();
        var keys = body.Where(c => c.Colour == "cyan").OrderBy(c => c.Y).ToList();
        body = body.Except(keys).ToList();
        foreach (var column in new[] { body.Where(c => c.X < LeftColumn).ToList(), body.Where(c => c.X >= LeftColumn).ToList() })
        {
            var labels = column.Where(c => c.Colour == "white" && column.Any(v => v.Y > c.Y && v.Y - c.Y < 120)).OrderBy(c => c.Y).Take(1).ToList();
            foreach (var label in labels)
            {
                var values = column.Where(v => v.Y > label.Y && v.Y - label.Y < 120).ToList();
                lines.Add(new RmpLine($"{label.Text}: {Words(values)}, {values[0].Colour}"));
            }
        }
        if (keys.Count > 0)
            lines.Add(new RmpLine($"{string.Join(" ", keys.Select(c => c.Text))}, {keys[0].Colour}", A350Rmp.ActivationKey(Row(keys[^1].Y))));
        lines.AddRange(LeftHandItems(cells));
    }

    /// <summary>DATALINK COM STATUS: a table of the data radios (name, number, equipment status, data link status).</summary>
    private static void ComStatus(List<DrawnCell> cells, List<RmpLine> lines)
    {
        lines.AddRange(cells.Where(c => c.Y < 120).Select(c => new RmpLine(A350DrawLayout.Speak(new[] { c }))));
        foreach (var name in cells.Where(c => c.X < 100 && c.Y > 300).OrderBy(c => c.Y))
        {
            var row = cells.Where(c => c != name && Math.Abs(c.Y - name.Y) <= 12).OrderBy(c => c.X).ToList();
            string number = string.Concat(row.Where(c => c.X < 250).Select(c => c.Text));
            var equipment = row.FirstOrDefault(c => c.X is >= 250 and < 450);
            var link = row.FirstOrDefault(c => c.X >= 450);
            lines.Add(new RmpLine($"{name.Text}{(number.Length > 0 ? " " + number : "")}: EQPT STATUS {equipment?.Text}, DTLNK COM STATUS {link?.Text}, {(equipment ?? name).Colour}"));
        }
    }
}
