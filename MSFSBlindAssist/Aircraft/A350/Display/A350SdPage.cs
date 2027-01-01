using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>A value the SD draws at a fixed place: its name (the static label beside it, which is part of the
/// page's background texture, not drawn text), where its text is drawn (Width covers a value drawn as several
/// texts, "26 TO 27"), and the unit the texture prints for it. "{weight}" and "{flow}" stand for the unit the
/// page draws itself (LBS or KG, LBS/H or KG/H), which follows the aircraft's unit setting. Caption is a text the
/// page draws there as a name, not a value (a door's number in its symbol): drawn alone, it reads nothing. Join is the
/// word the background prints between a field's texts (CRUISE's cabin "20 TO 21"), said between them. Prefix is a word
/// drawn before the value that the label already says (an invalid THR gauge's "THR XX"), not said again.</summary>
public sealed record SdField(string Label, float X, float Y, string? Unit = null, float Width = 0, string? Caption = null,
    string? Join = null, string? Prefix = null);

/// <summary>A value a 2.0.0 system page draws at a fixed place, in its display's own coordinates (<see cref="A350SdPage"/>): the
/// 1.2.8 reader's name for it, where its text is drawn (Width covers a value drawn as several texts, "20 TO 20"; Reach is how far
/// from it a text still counts as its), and the unit to say when none is drawn beside it ("{weight}", "{flow}" and "{min}" stand for
/// the unit the page draws itself: LBS or KG, LBS/H or KG/H, LBS/MIN or KG/MIN). Caption is a text drawn there as a name, not a value
/// (a door's number in its symbol): drawn alone, it reads nothing. IsName: the text drawn there is an item's number whose colour is its
/// state (a pack's, an engine's "1"), read as the item's name with that colour ("Pack 1, amber"), but only when the text drawn is
/// Expect, the number the name stands for: anything else there (an amber "XX") reads as a value with its label and colour. Each: its
/// texts are items of their own, said "A and B" (ENG's two igniters).</summary>
public sealed record SdValue(string Label, float X, float Y, string? Unit = null, float Width = 0, string? Caption = null,
    bool IsName = false, float Reach = 10, string? Expect = null, bool Each = false);

/// <summary>A label or unit a system page draws that names one of its values: folded into that value's line, never read alone. Its text
/// as <see cref="A350SdText.Clean"/> reads it ("RAIN RPLNT"), and where it is drawn.</summary>
public sealed record SdLabel(string Text, float X, float Y)
{
    /// <summary>The places of the values it names, where it is folded only while one of them is drawn: with none under it, it is read as
    /// drawn (what a sighted pilot sees stays spoken: ENG's IGN with no igniter letter yet). Null: always folded.</summary>
    public (float X, float Y)[]? OnlyWith { get; init; }
}

/// <summary>One system page's table (<see cref="A350SdPage"/>): its layouts of values (a page drawn two ways, COND's cabin as a range or
/// as its zones; the layout the draw fills best is read), the drawn labels its values fold in, the rectangles of its gauges' scales (a
/// white number inside one is a scale mark, never a value), and the x at which its second column starts (DOOR's oxygen column).</summary>
public sealed record SdTable(SdValue[][] Layouts, SdLabel[] Folded, A350Rect[] Scales, float Split = float.MaxValue);

/// <summary>
/// One SD page read the way a sighted pilot reads it: each drawn value named as the 1.2.8 reader named it, with its unit
/// and colour ("BAT 1 voltage: 27 V, green"); everything else read as drawn, with its colour. On 2.0.0 the page draws its labels
/// itself: a label that names a value is folded into the value's line (its table's <see cref="SdTable.Folded"/>); a label naming an item
/// (a battery, a bus) is read as drawn, as 1.2.8 read it. A unit drawn right of a value is read with it; a unit drawn alone is a caption
/// the values already carry.
/// </summary>
public static class A350SdPage
{
    private const float Dx = 10, Dy = 8, UnitReach = 50;

    private static readonly Regex Unit = new(@"^(V|A|%|PSI|LBS|KG|LBS/H|KG/H|LBS/MIN|KG/MIN|°C|FT|FT/MIN|QT|HZ)$", RegexOptions.Compiled);

    private static bool IsUnit(DrawnCell c) => c.Colour == "cyan" && Unit.IsMatch(c.Text);

    /// <summary>The words said for a unit as 2.0.0 draws it: its degree Celsius is "dC" (the APU's EGT "dc"), drawn as "d" and "C" apart
    /// on some pages, said as 1.2.8 said it, "°C".</summary>
    private static readonly Regex PageUnitPattern = new(@"^(V|A|%|PSI|LBS|KG|LBS/H|KG/H|LBS/MIN|KG/MIN|dC|dc|FT|FT/MIN|QT|HZ)$", RegexOptions.Compiled);

    private static bool IsPageUnit(DrawnCell c) => c.Colour == "cyan" && PageUnitPattern.IsMatch(c.Text);

    private static string UnitWord(string drawn) => drawn is "dC" or "dc" ? "°C" : drawn;

    /// <summary>The page's lines as read: its values named by its table, the rest as drawn. A page with no table (one never
    /// seen, so nothing measured) is refused in words, as the MFD reader refuses a page it cannot read.</summary>
    public static IReadOnlyList<string> Read(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, int page) => Read(rows, page, null);

    /// <summary><see cref="Read(IReadOnlyList{IReadOnlyList{DrawnCell}}, int)"/> without the texts the page's symbols say
    /// (<paramref name="said"/>: <see cref="A350Symbol.Covers"/> of each symbol read from the same draw).</summary>
    public static IReadOnlyList<string> Read(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, int page, IReadOnlyList<A350Rect>? said)
    {
        if (!Tables.TryGetValue(page, out var table)) return new[] { A350MfdPage.NotReadableYet };
        bool known = true;
        if (page == WheelPage) (table, known) = WheelLayout(rows);
        var prepared = Prepare(rows, table, page, said);
        var lines = ReadValues(page == StatusPage ? PhaseColumns(prepared) : prepared, table, rows, page);
        if (page == StatusPage) lines = lines.Select(WithoutPromptColour).ToList();
        return page == WheelPage && !(known && BrakesAtTheirPlaces(prepared, table)) ? WithoutBrakes(lines) : lines;
    }

    /// <summary>STATUS's prompt to page on, drawn in black letters on a white box.</summary>
    private const string NextStatusPagePrompt = "PRESS STS FOR NEXT STATUS PAGE";

    /// <summary>STATUS's prompt read with no colour word, whatever colour it is drawn in (the owner, 2026-12-20, check 33: "black" is
    /// its letters' colour on their white box); every other line keeps its colour.</summary>
    private static string WithoutPromptColour(string line) =>
        line.StartsWith(NextStatusPagePrompt + ", ", StringComparison.Ordinal) ? NextStatusPagePrompt : line;

    private const int StatusPage = 14, WheelPage = 12;

    /// <summary>DOOR's and VIDEO's page numbers (<see cref="Titles"/>).</summary>
    internal const int DoorPage = 11, VideoPage = 16;

    /// <summary>VIDEO's picture (the camera's image), said once where the page draws it: no reader can tell what it shows.</summary>
    public const string Picture = "picture, not readable";

    /// <summary>VIDEO's picture: an image filled on the system page (own coordinates; the camera's, 629 by 458 px at own 26, 411 in every
    /// capture). Plan v2-05 Task 8.</summary>
    internal static bool DrawsPicture(A350DrawCapture? own) =>
        own?.Shapes?.Any(s => s.Kind == "fill" && s.Image != 0 && (s.Y0 + s.Y1) / 2 is > 300 and < 940) == true;

    /// <summary>DOOR's lines (Task 8): each door read from its symbol, in its table's cabin order, with its slide in its line ("Door 1L:
    /// closed, green; slide armed, white") where the page draws its white SLIDE (1.2.8's line "Door 1L slide: SLIDE, white" folded in);
    /// then the page's other lines as read. No slide mark drawn says nothing: an open door draws none either, so its absence is never
    /// proven "disarmed". A slide line whose door is not read (no door data: "Door 1L slide: XX, amber") stays as read.</summary>
    internal static IReadOnlyList<string> WithDoors(IReadOnlyList<string> lines, IReadOnlyList<A350Symbol> doors)
    {
        var rest = lines.ToList();
        var o = new List<string>();
        foreach (var door in doors)
        {
            var line = A350SdSymbols.Speak(door);
            string slide = $"{door.Name} slide: SLIDE, white";
            if (door.Kind == A350SymbolKind.Door && rest.Remove(slide)) line += "; slide armed, white";
            o.Add(line);
        }
        o.AddRange(rest);
        return o;
    }

    /// <summary>Said in place of WHEEL's brake lines when the draw holds neither variant's brake numbers (<see cref="WheelBrakes"/>),
    /// or a brake temperature where its variant's rows put none: no brake is numbered by guess.</summary>
    public const string UnknownWheelLayout = "Brake temperatures: not read, this wheel layout is not known";

    /// <summary>The brakes' area of WHEEL, left of the gauges and under the gears (own coordinates; the A350-1000's first row of
    /// temperatures at y 637, its last row of tire pressures at 908): a figure in a colour drawn here off every place of the table is a
    /// brake temperature the table does not know.</summary>
    private static readonly A350Rect BrakeArea = new(0, 600, 500, 930);

    private static bool BrakesAtTheirPlaces(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, SdTable table) =>
        !rows.SelectMany(r => r).Any(c => c.Colour != "white" && c.Colour != "cyan" && Number.IsMatch(c.Text.Trim())
            && c.X >= BrakeArea.X0 && c.X <= BrakeArea.X1 && c.Y >= BrakeArea.Y0 && c.Y <= BrakeArea.Y1
            && !table.Layouts[0].Any(v => On(c, v)));

    /// <summary>Where WHEEL draws the cyan PSI of its tire pressures, between the bogies, on both variants (with MORE: v2_sd_wheel_more,
    /// _engines_more, v2_sd_wheel_1000_hot_more).</summary>
    private const float TirePsiX = 253, TirePsiY = 801;

    /// <summary>How many brakes the WHEEL page drawn has, told by the white numbers it draws under them, every one of a variant's at its
    /// place (its table's <see cref="SdTable.Folded"/>): 8, the A350-900's two rows of four; 12, the A350-1000's three rows; null when
    /// the draw holds neither set whole. Both variants draw one page (by a variable of the aircraft's, INI_IS_1000), and the A350-1000's
    /// third row of temperatures stands where the A350-900 draws its second row of tire pressures (82, 858 against 82, 859), so the
    /// places alone never tell them apart, and the aircraft's title is never asked (rule A350-39).</summary>
    internal static int? WheelBrakes(IEnumerable<(string Text, string Colour, float X, float Y)> texts)
    {
        var numbers = texts.Where(t => t.Colour == "white").Select(t => (Text: A350SdText.Clean(t.Text).Trim(), t.X, t.Y)).ToList();
        bool Holds(SdTable table) => table.Folded.All(l => numbers.Any(n => n.Text == l.Text && Math.Abs(n.X - l.X) <= Dx && Math.Abs(n.Y - l.Y) <= Dy));
        return Holds(Tables[WheelPage]) ? 8 : Holds(Wheel1000) ? 12 : null;
    }

    /// <summary>WHEEL's table for a draw: its variant's (<see cref="WheelBrakes"/>), with the tire pressures only under the PSI the page
    /// draws with them, else the brakes alone, so a figure at a tire's place with no PSI there is never named a tire pressure. With
    /// neither variant's numbers drawn: the A350-900's brakes and false, and the brakes are refused (<see cref="UnknownWheelLayout"/>).</summary>
    private static (SdTable Table, bool Known) WheelLayout(IReadOnlyList<IReadOnlyList<DrawnCell>> rows)
    {
        var cells = rows.SelectMany(r => r).ToList();
        int? brakes = WheelBrakes(cells.Select(c => (c.Text, c.Colour, c.X, c.Y)));
        var table = brakes == 12 ? Wheel1000 : Tables[WheelPage];
        bool tires = brakes != null && cells.Any(c => c.Colour == "cyan" && c.Text.Trim() == "PSI"
            && Math.Abs(c.X - TirePsiX) <= Dx && Math.Abs(c.Y - TirePsiY) <= Dy);
        return (table with { Layouts = new[] { table.Layouts[tires ? 1 : 0] } }, brakes != null);
    }

    /// <summary>WHEEL's lines with its brake lines replaced, where the first stood, by <see cref="UnknownWheelLayout"/>.</summary>
    private static IReadOnlyList<string> WithoutBrakes(IReadOnlyList<string> lines)
    {
        int first = lines.ToList().FindIndex(l => l.StartsWith("Brake ", StringComparison.Ordinal));
        var kept = lines.Where(l => !l.StartsWith("Brake ", StringComparison.Ordinal)).ToList();
        kept.Insert(first < 0 ? kept.Count : first, UnknownWheelLayout);
        return kept;
    }

    /// <summary>The system page's rows from the center upper unit's left display (class EWD, its own capture): what it draws between
    /// the engine display above (to y 300) and the permanent data below (from y 940), on screen.</summary>
    public static IReadOnlyList<IReadOnlyList<DrawnCell>> PageRows(A350DrawCapture display) =>
        A350DrawLayout.Rows(A350DrawLayout.Region(display.Texts.Where(t => !t.Clipped), A350DrawLayout.SystemPage));

    /// <summary>The pages by their titles, drawn at the page's top left (own x about 31, y 307). The ECAM page's own class shows in no
    /// 2.0.0 capture (the display's own class draws the page), so the title names it (plan v2-05).</summary>
    private static readonly IReadOnlyDictionary<string, int> Titles = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["ENG"] = 1, ["HYD"] = 2, ["ELEC DC"] = 3, ["ELEC AC"] = 4, ["BLEED"] = 5, ["COND"] = 6, ["CAB PRESS"] = 7, ["FUEL"] = 8,
        ["APU"] = 9, ["F/CTL"] = 10, ["DOOR"] = 11, ["WHEEL"] = 12, ["CRUISE"] = 13, ["STATUS"] = 14, ["CB"] = 15, ["VIDEO"] = 16,
    };

    private const float TitleY = 307, TitleRight = 120;

    /// <summary>The title a page draws ("FUEL" for 8), the key of its symbol table (<see cref="A350SdSymbols"/>); null for a page with no
    /// title MSFSBA knows (the unreadable page <see cref="A350SdText.UnreadablePage"/>).</summary>
    public static string? TitleOfPage(int page) => Titles.Where(t => t.Value == page).Select(t => t.Key).FirstOrDefault();

    /// <summary>The page <paramref name="c"/> is the title of, else null.</summary>
    private static int? TitleOf(DrawnCell c) =>
        c.X < TitleRight && Math.Abs(c.Y - TitleY) <= Dy && Titles.TryGetValue(c.Text.Trim(), out int page) ? page : null;

    /// <summary>The page a draw of the SD shows, from the draw itself (plan 26's re-review: the A350's page variable reaches MSFSBA a
    /// moment after the draw shows a new page): the page its title names; null when it draws no title MSFSBA knows (the reader then
    /// takes the variable).</summary>
    public static int? PageOf(IReadOnlyList<IReadOnlyList<DrawnCell>> rows) =>
        rows.SelectMany(r => r).Select(TitleOf).FirstOrDefault(p => p != null);

    /// <summary>The title as drawn when the draw's title place holds a text that names no page MSFSBA has a table for (a
    /// page never seen): such a draw is refused in words whatever the page variable says, never read by another page's table (fix
    /// round 1, review finding 2). Null when the title is known or none is drawn.</summary>
    public static string? UnknownTitle(IReadOnlyList<IReadOnlyList<DrawnCell>> rows) =>
        rows.SelectMany(r => r).Where(c => c.X < TitleRight && Math.Abs(c.Y - TitleY) <= Dy)
            .Select(c => A350SdText.Clean(c.Text)).FirstOrDefault(t => t.Length > 0 && !Titles.ContainsKey(t));

    /// <summary>The page the STATUS key shows when it draws no STATUS (live 2026-11-02: CRUISE in cruise, the alert's WHEEL page on the
    /// ground with BRAKES PARK BRK ON), found as any draw's page is (<see cref="PageOf"/>, review M1: HYD's two fields name it here
    /// too); null while STATUS is drawn, or no page fits.</summary>
    public static int? StatusShowing(IReadOnlyList<IReadOnlyList<DrawnCell>> rows) =>
        PageOf(rows) is int page && page != StatusPage ? page : null;

    /// <summary>Whether <paramref name="c"/> is drawn where <paramref name="f"/>'s value is.</summary>
    private static bool On(DrawnCell c, SdField f) =>
        Math.Abs(c.Y - f.Y) <= Dy && c.X >= f.X - Dx && c.X <= f.X + f.Width + Dx;

    /// <summary>STATUS: under the ALL PHASES and APPR &amp; LDG headings two columns, read column by column, each item
    /// with its column's heading, down to the next centred heading (live 2026-10-28: INOP SYS read PART GALLEY, LS 2,
    /// FWD CARGO VENT, FLAP SYS 1 interleaved by row, no column said).</summary>
    private static IReadOnlyList<IReadOnlyList<DrawnCell>> PhaseColumns(IReadOnlyList<IReadOnlyList<DrawnCell>> rows)
    {
        var result = new List<IReadOnlyList<DrawnCell>>();
        for (int r = 0; r < rows.Count; r++)
        {
            var left = rows[r].FirstOrDefault(c => c.Text == "ALL PHASES");
            var right = rows[r].FirstOrDefault(c => c.Text == "APPR & LDG");
            if (left == null || right == null) { result.Add(rows[r]); continue; }
            float split = (left.X + right.X) / 2;
            // A column's items start at one x (live: 20 and 404); a line anywhere else (a centred heading, the multi-page
            // STATUS's "PRESS STS FOR NEXT STATUS PAGE", review 2026-10-28) ends the columns and reads as drawn.
            float? leftX = null, rightX = null;
            bool Heading(IReadOnlyList<DrawnCell> row) => row.Count == 1 && row[0].Colour == "white" && Math.Abs(row[0].X - split) <= 60;
            bool Aligned(IReadOnlyList<DrawnCell> row)
            {
                var l = row.Where(c => c.X < split).MinBy(c => c.X);
                var rr = row.Where(c => c.X >= split).MinBy(c => c.X);
                return (l != null || rr != null) && (l == null || Math.Abs(l.X - (leftX ??= l.X)) <= 30)
                    && (rr == null || Math.Abs(rr.X - (rightX ??= rr.X)) <= 30);
            }
            var lefts = new List<IReadOnlyList<DrawnCell>>();
            var rights = new List<IReadOnlyList<DrawnCell>>();
            int k = r + 1;
            // The prompt's x (375) is within a column's reach (395): it closed the APPR & LDG list as one more system (OTHH, 2026-12-25).
            for (; k < rows.Count && !Heading(rows[k]) && !rows[k].Any(c => c.Text == NextStatusPagePrompt) && Aligned(rows[k]); k++)
            {
                lefts.Add(Under(left.Text, rows[k].Where(c => c.X < split)));
                rights.Add(Under(right.Text, rows[k].Where(c => c.X >= split)));
            }
            result.AddRange(lefts.Concat(rights).Where(row => row.Count > 0));
            r = k - 1;
        }
        return result;

        static IReadOnlyList<DrawnCell> Under(string heading, IEnumerable<DrawnCell> cells)
        {
            var ordered = cells.OrderBy(c => c.X).ToList();
            if (ordered.Count > 0) ordered[0] = ordered[0] with { Text = heading + ": " + ordered[0].Text };
            return ordered;
        }
    }

    /// <summary>The SD's bottom line, under every page: TAT, SAT, flight time, UTC, GW, GWCG, FOB.</summary>
    public static IReadOnlyList<string> ReadPermanentData(IReadOnlyList<IReadOnlyList<DrawnCell>> rows) =>
        Read(rows, PermanentData, float.MaxValue);

    /// <summary>The E/WD's engine block above the warning display: the thrust limit, each engine's THR, N1 and EGT, in that order
    /// whatever rows their texts share (engines off, N1's XX sits 2 px above EGT's and shares its row). In the engine and warning
    /// display's own coordinates on 2.0.0 (plan v2-05 Task 3, every v2_ewd capture).</summary>
    public static IReadOnlyList<string> ReadEngineBlock(IReadOnlyList<IReadOnlyList<DrawnCell>> rows) =>
        Read(rows, EngineBlock, float.MaxValue, fieldOrder: true);

    private static readonly SdField[] EngineBlock =
    {
        // The thrust limit mode: TOGA at (345, 41) running, an amber XX at (350, 50) with the engines off.
        new("Thrust limit mode", 347, 45), new("Thrust limit", 438, 41, "%", 20), new("Flex temperature", 495, 41),
        new("Engine 1 THR", 347, 179, "%"), new("Engine 2 THR", 601, 179, "%"),
        // Engines off: a THR gauge with no data is "THR XX" at its top; N1's XX stands left of where a running engine's number
        // does (295 and 521 against 300 and 556), EGT's 50 px left of it (103 and 679 against 153 and 729): each field spans both.
        new("Engine 1 THR", 232, 87, Prefix: "THR"), new("Engine 2 THR", 486, 87, Prefix: "THR"),
        new("Engine 1 N1", 295, 235, "%", 10), new("Engine 2 N1", 521, 235, "%", 40),
        new("Engine 1 EGT", 103, 239, "°C", 55), new("Engine 2 EGT", 679, 239, "°C", 55),
        // 2.0.0 draws the labels as text: THR and N1 between the gauges, EGT beside each engine's, and the THR gauges' scale
        // numerals (5, 10, 0); captions the fields say, never read alone.
        new("", 408, 124), new("", 408, 209), new("", 55, 147), new("", 761, 147),
        new("", 261, 96), new("", 515, 96), new("", 307, 139), new("", 561, 139), new("", 237, 165), new("", 491, 165),
    };

    /// <summary>Rows read against a field table (any display's): a field with an empty label swallows what it
    /// matches (a caption the reading already names). <paramref name="fieldOrder"/>: the fields read in the table's order,
    /// a loose text right after the field read before it.</summary>
    internal static IReadOnlyList<string> Read(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, SdField[] fields, float split,
        bool fieldOrder = false)
    {
        var all = rows.SelectMany(r => r).ToList();
        string? PageUnit(params string[] options) => all.FirstOrDefault(c => IsUnit(c) && options.Contains(c.Text))?.Text;
        var weight = PageUnit("LBS", "KG");
        var flow = PageUnit("LBS/H", "KG/H");

        // A field gathers its texts across rows: UTC's colons are drawn a few pixels below its digits.
        var byField = new Dictionary<SdField, (int Row, List<DrawnCell> Cells)>();
        var units = new Dictionary<SdField, string>();
        var items = new List<(int Row, float X, string Text, int Field)>();
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r].Select(c => c with { Text = DegreeUnit(DegreeGlyph.Replace(c.Text.TrimStart('.').Trim(), " °C")) })
                .Where(c => c.Text.Length > 0).ToList();
            var loose = new List<DrawnCell>();
            foreach (var c in row)
            {
                if (IsUnit(c))
                {
                    // A unit reads with the field drawn just left of it; else with a loose value; alone it is a caption.
                    var owner = byField.Where(kv => kv.Value.Row == r && c.X - kv.Value.Cells[^1].X is >= 0 and <= UnitReach)
                        .OrderBy(kv => c.X - kv.Value.Cells[^1].X).Select(kv => kv.Key).FirstOrDefault();
                    if (owner != null) units[owner] = c.Text;
                    else if (loose.Count > 0 && c.X - loose[^1].X is >= 0 and <= UnitReach && !IsUnit(loose[^1])) loose.Add(c);
                    continue;
                }
                var f = fields.Where(f => On(c, f)).OrderBy(f => Math.Abs(c.X - f.X)).FirstOrDefault();
                if (f == null) { loose.Add(c); continue; }
                if (!byField.TryGetValue(f, out var entry)) byField[f] = entry = (r, new List<DrawnCell>());
                entry.Cells.Add(c);
            }
            foreach (var cluster in Clusters(loose))
                items.Add((r, cluster[0].X, A350DrawLayout.Speak(cluster), -1));
        }
        foreach (var (f, (row, cells)) in byField)
        {
            if (f.Label.Length == 0) continue;
            var ordered = cells.OrderBy(c => c.X).Select(c => f.Prefix != null && c.Text.StartsWith(f.Prefix + " ", StringComparison.Ordinal)
                ? c with { Text = c.Text[(f.Prefix.Length + 1)..] } : c).ToList();
            if (f.Caption != null && string.Concat(ordered.Select(c => c.Text)) == f.Caption) continue;
            if (f.Join == ":" && ordered.Any(c => c.Text != ":"))   // a time's colons are its Join, wherever they are drawn
                ordered = ordered.Where(c => c.Text != ":").ToList();
            if (f.Join != null && ordered.Count > 1)
                ordered = new List<DrawnCell> { ordered[0] with { Text = string.Join(f.Join, ordered.Select(c => c.Text)) } };
            var unit = units.GetValueOrDefault(f) ?? f.Unit?.Replace("{weight}", weight ?? "").Replace("{flow}", flow ?? "");
            var value = TimeColon.Replace(SpeakWithUnit(ordered, string.IsNullOrEmpty(unit) ? null : unit), ":");
            items.Add((row, ordered[0].X, f.Label + ": " + value, Array.IndexOf(fields, f)));
        }
        var reading = items.OrderBy(i => i.X >= split).ThenBy(i => i.Row).ThenBy(i => i.X).ToList();
        if (!fieldOrder)
            return reading.Select(i => i.Text).ToList();
        var keyed = new List<(double Key, int Seq, string Text)>();
        double lastField = -1;
        for (int k = 0; k < reading.Count; k++)
        {
            if (reading[k].Field >= 0) lastField = reading[k].Field;
            keyed.Add((reading[k].Field >= 0 ? reading[k].Field : lastField + 0.5, k, reading[k].Text));
        }
        return keyed.OrderBy(i => i.Key).ThenBy(i => i.Seq).Select(i => i.Text).ToList();
    }

    /// <summary>The E/WD font's degree sign is "!": the flex temperature is drawn "67!C" (live).</summary>
    private static readonly Regex DegreeGlyph = new(@"(?<=\d)!C$", RegexOptions.Compiled);

    /// <summary>2.0.0's E/WD draws the degree unit as "dC" (the engine display's EGT, the permanent data's TAT and SAT): "°C".</summary>
    private static string DegreeUnit(string text) => text == "dC" ? "°C" : text;

    /// <summary>A time drawn as separate texts ("16 : 31 : 57") reads as one ("16:31:57").</summary>
    private static readonly Regex TimeColon = new(@"(?<=\d) : (?=\d)", RegexOptions.Compiled);

    /// <summary>The value's colour runs, the unit after the last run's text ("19, green; TO, white; 20 °C, amber").</summary>
    private static string SpeakWithUnit(IReadOnlyList<DrawnCell> cells, string? unit)
    {
        if (unit == null) return A350DrawLayout.Speak(cells);
        var withUnit = cells.Take(cells.Count - 1).Append(cells[^1] with { Text = cells[^1].Text + " " + unit }).ToList();
        return A350DrawLayout.Speak(withUnit);
    }

    private static readonly Regex RangeFigure = new(@"^-?\d+(\.\d+)?$", RegexOptions.Compiled);
    private static readonly Regex RangeWord = new(@"^[A-Z]+$", RegexOptions.Compiled);

    /// <summary>A range a system page draws as three texts, a figure, a word and a figure (COND's and CRUISE's cabin temperature: a
    /// green "19", a white "TO", a green "21"), as one text in the figures' colour ("19 TO 21", green): the word between them joins
    /// them, and its own colour is no part of the value (the owner, check 16, 2026-12-20: "Yes, one range"; it was heard as "19 green
    /// to white 21 degrees"). Two figures of different colours stay as drawn, each with its own colour.</summary>
    private static IReadOnlyList<DrawnCell> AsOneRange(IReadOnlyList<DrawnCell> cells) =>
        cells.Count == 3 && cells[0].Colour == cells[2].Colour && RangeFigure.IsMatch(cells[0].Text) && RangeWord.IsMatch(cells[1].Text)
            && RangeFigure.IsMatch(cells[2].Text)
            ? new[] { cells[0] with { Text = cells[0].Text + " " + cells[1].Text + " " + cells[2].Text } }
            : cells;

    /// <summary>Loose texts on one row split where a gap shows they are separate labels ("BAT 1" | "BAT EMER 1").</summary>
    private static IEnumerable<List<DrawnCell>> Clusters(List<DrawnCell> cells)
    {
        const float CharWidth = 14, Gap = 35;
        List<DrawnCell>? cur = null;
        foreach (var c in cells.OrderBy(c => c.X))
        {
            if (cur != null && c.X - (cur[^1].X + cur[^1].Text.Length * CharWidth) <= Gap) { cur.Add(c); continue; }
            if (cur != null) yield return cur;
            cur = new List<DrawnCell> { c };
        }
        if (cur != null) yield return cur;
    }

    /// <summary>The permanent data line (EcamCommon.png): its labels left of each value. The flight time's "FLT" and
    /// the ISA deviation's "ISA" (shown once SAT is valid, under it) are drawn as text: captions the fields name.</summary>
    /// <remarks>2.0.0 (plan v2-05 Task 3) draws its other labels as text too, TAT and SAT at x 62, GW, GWCG and FOB at 543: captions
    /// as well; and UTC's digit groups out of order with its colons ("03" at 377, a colon at 373): its colons are left out and its groups
    /// joined by one.</remarks>
    private static readonly SdField[] PermanentData =
    {
        new("TAT", 180, 956, "°C"), new("SAT", 180, 987, "°C"), new("ISA", 180, 1015, "°C"), new("", 58, 1015, Width: 20),
        new("Flight time", 423, 958, Width: 9), new("", 327, 958, Width: 20), new("UTC", 377, 998, Width: 70, Join: ":"),
        new("Gross weight", 718, 956, "{weight}"), new("Gross weight CG", 718, 986, "%"),
        new("Fuel on board", 723, 1013, "{weight}"),
        new("", 62, 957), new("", 62, 986), new("", 543, 957), new("", 543, 986), new("", 543, 1015),
    };

    // ---- The 2.0.0 system pages (plan v2-05 Task 4) ----

    /// <summary>A number as drawn ("12", "-10", "0.0", "3.5").</summary>
    private static readonly Regex Number = new(@"^[-+]?\d+(\.\d*)?$", RegexOptions.Compiled);

    /// <summary>Whether <paramref name="c"/> is drawn where <paramref name="v"/>'s value is.</summary>
    private static bool On(DrawnCell c, SdValue v) =>
        Math.Abs(c.Y - v.Y) <= Dy && c.X >= v.X - v.Reach && c.X <= v.X + v.Width + v.Reach;

    /// <summary>A system page's cells as they are read, before any is named: each text cleaned (a label's "{" a space; the leading dots
    /// of "...MORE" dropped); a black text drawn under the same text in a colour, its outline, dropped; a cyan "d" with a "C" just right of
    /// it one unit, "dC"; then dropped: the page's title (its name, said first; STATUS's is read, as 1.2.8 read it), a label the table
    /// folds into a value's line, a white number inside one of its gauges' scales (a scale mark), and a text one of the page's symbols
    /// says (<paramref name="said"/>: an actuator's letter in its box, rule A350-38), its black outline with it.</summary>
    private static IReadOnlyList<IReadOnlyList<DrawnCell>> Prepare(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, SdTable table, int page,
        IReadOnlyList<A350Rect>? said = null)
    {
        var result = new List<IReadOnlyList<DrawnCell>>();
        var all = rows.SelectMany(r => r).Where(c => c.Colour != "black" && c.Text.Trim().Length > 0).ToList();
        var folded = table.Folded.Where(l => l.OnlyWith is not { } places
            || places.Any(p => all.Any(c => Math.Abs(c.X - p.X) <= 10 && Math.Abs(c.Y - p.Y) <= Dy))).ToList();
        foreach (var drawn in rows)
        {
            var row = JoinDecimals(drawn).Select(c => c with { Text = A350SdText.Clean(c.Text).TrimStart('.').Trim() }).Where(c => c.Text.Length > 0).ToList();
            row.RemoveAll(c => c.Colour == "black" && row.Any(o => o.Colour != "black" && Math.Abs(o.X - c.X) <= 3 && Math.Abs(o.Y - c.Y) <= 3
                && string.Equals(o.Text, c.Text, StringComparison.OrdinalIgnoreCase)));
            for (int i = 0; i < row.Count; i++)
                if (row[i] is { Text: "d", Colour: "cyan" } d && row.FirstOrDefault(c => c.Colour == "cyan" && c.Text is "C" or "c"
                        && c.X - d.X is > 0 and <= 14 && Math.Abs(c.Y - d.Y) <= 3) is { } degrees)
                {
                    row[i] = d with { Text = "d" + degrees.Text };
                    row.Remove(degrees);
                }
            row.RemoveAll(c => (page != StatusPage && TitleOf(c) != null)
                || folded.Any(l => c.Text == l.Text && Math.Abs(c.X - l.X) <= Dx && Math.Abs(c.Y - l.Y) <= Dy)
                || (c.Colour == "white" && Number.IsMatch(c.Text) && table.Scales.Any(s => s.Contains(c.X, c.Y)))
                || (said != null && said.Any(s => s.Contains(c.X, c.Y))));
            if (row.Count > 0) result.Add(row);
        }
        return result;
    }

    private static readonly Regex Digits = new(@"^\d+$", RegexOptions.Compiled);

    /// <summary>A figure the page draws as three texts, its whole part, a lone "." and its tenths (CRUISE's delta P, v2_sd_cruise_air:
    /// "7" at own 100, "." at 99, "0" at 114, each green), made one text "7.0" at the whole part's place. The dot stands within 4 px of
    /// the whole part and the tenths up to 20 px right of the dot, all three in one colour on one line; else nothing is joined (a lone
    /// "." is then dropped, as before, and the digits read apart).</summary>
    private static IReadOnlyList<DrawnCell> JoinDecimals(IReadOnlyList<DrawnCell> row)
    {
        if (!row.Any(c => c.Text.Trim() == ".")) return row;
        var cells = row.ToList();
        foreach (var dot in row.Where(c => c.Text.Trim() == "."))
        {
            bool Near(DrawnCell c) => c.Colour == dot.Colour && Math.Abs(c.Y - dot.Y) <= 3 && Digits.IsMatch(c.Text.Trim());
            var whole = cells.FirstOrDefault(c => Near(c) && Math.Abs(c.X - dot.X) <= 4);
            var tenths = cells.FirstOrDefault(c => Near(c) && !ReferenceEquals(c, whole) && c.X - dot.X is > 0 and <= 20);
            if (whole == null || tenths == null) continue;
            cells[cells.IndexOf(whole)] = whole with { Text = whole.Text.Trim() + "." + tenths.Text.Trim() };
            cells.Remove(dot);
            cells.Remove(tenths);
        }
        return cells;
    }

    /// <summary>A figure drawn alone, its unit attached or not ("40", "0.0", "40%"; never "1A", a generator's name).</summary>
    private static readonly Regex Figure = new(@"^[-+]?\d+(\.\d*)?(%|PSI|FT|QT|KG|LBS|HZ)?$", RegexOptions.Compiled);

    /// <summary>The figures no table names, each counted once by page and place (one debug line each: the SD window reads every second).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Page, int X, int Y), byte> Unnamed = new();

    private static readonly AsyncLocal<A350NotReadWatch?> Watching = new();

    /// <summary>Starts counting the figures left unread, no table naming them (plan v2-05 Task 6: a page drawn in a state no capture
    /// shows), by the reads of this flow only, each once as "page text colour x,y" (tests: the debug log's set is the process's).</summary>
    internal static A350NotReadWatch WatchUnnamed() => new(Watching);

    /// <summary>A run of loose texts without the figures it would say bare: a figure that starts the run or is drawn in another colour
    /// than the text before it (so said as a run of its own), with the units drawn right after it. A figure in the colour of the word
    /// before it is part of that word's name ("EXT 1").</summary>
    private static List<DrawnCell> Named(List<DrawnCell> cluster, int page)
    {
        var kept = new List<DrawnCell>(cluster.Count);
        bool dropping = false;
        for (int i = 0; i < cluster.Count; i++)
        {
            var c = cluster[i];
            if (dropping && IsPageUnit(c)) continue;
            dropping = Figure.IsMatch(c.Text) && (kept.Count == 0 || kept[^1].Colour != c.Colour || IsPageUnit(kept[^1]));
            if (dropping) NotNamed(page, c);
            else kept.Add(c);
        }
        return kept;
    }

    private static void NotNamed(int page, DrawnCell c)
    {
        Watching.Value?.Note(FormattableString.Invariant($"{page} {c.Text} {c.Colour} {c.X:0},{c.Y:0}"));
        if (Unnamed.TryAdd((page, (int)Math.Round(c.X), (int)Math.Round(c.Y)), 0))
            MSFSBlindAssist.Utils.Logging.Log.Debug("A350Display", FormattableString.Invariant(
                $"SD page {page}: a {c.Colour} figure at {c.X:0}, {c.Y:0} no table names, not read ({Unnamed.Count} so far)"));
    }

    /// <summary>A system page's prepared rows read against its table: each value named, with the unit drawn beside it or its table's;
    /// the rest as drawn, a run of close texts one line; read row by row, left to right, the second column (from the table's split)
    /// after the first. <paramref name="drawn"/>: the rows as drawn, whose units say the page's ("{weight}" is KG where the page draws
    /// KG anywhere). A figure no value of the table takes (a state no capture shows: a reverser, an engine fault) is never read as a bare
    /// number: it is left unread, with a unit drawn just right of it, and logged once (<see cref="WatchUnnamed"/>).</summary>
    private static IReadOnlyList<string> ReadValues(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, SdTable table,
        IReadOnlyList<IReadOnlyList<DrawnCell>> drawn, int page)
    {
        var all = drawn.SelectMany(r => r).Select(c => c with { Text = c.Text.Trim() }).ToList();
        string Drawn(params string[] options) => all.FirstOrDefault(c => IsPageUnit(c) && options.Contains(c.Text))?.Text ?? "";
        string? UnitOf(SdValue v) => v.Unit?.Replace("{weight}", Drawn("LBS", "KG")).Replace("{flow}", Drawn("LBS/H", "KG/H"))
            .Replace("{min}", Drawn("LBS/MIN", "KG/MIN"));

        // The layout most of the page's texts land on (COND's cabin, as a range or as its zones).
        var cells = rows.SelectMany(r => r).Where(c => !IsPageUnit(c)).ToList();
        var values = table.Layouts.Length == 0 ? Array.Empty<SdValue>()
            : table.Layouts.MaxBy(layout => cells.Count(c => layout.Any(v => On(c, v))))!;

        var byValue = new Dictionary<SdValue, (int Row, List<DrawnCell> Cells)>();
        var units = new Dictionary<SdValue, string>();
        var items = new List<(int Row, float X, string Text)>();
        for (int r = 0; r < rows.Count; r++)
        {
            var loose = new List<DrawnCell>();
            foreach (var c in rows[r])
            {
                if (IsPageUnit(c))
                {
                    // A unit reads with the value drawn just left of it; else with a loose text; alone it is a caption.
                    var owner = byValue.Where(kv => kv.Value.Row == r && c.X - kv.Value.Cells[^1].X is >= 0 and <= UnitReach)
                        .OrderBy(kv => c.X - kv.Value.Cells[^1].X).Select(kv => kv.Key).FirstOrDefault();
                    if (owner != null) units[owner] = UnitWord(c.Text);
                    else if (loose.Count > 0 && c.X - loose[^1].X is >= 0 and <= UnitReach && !IsPageUnit(loose[^1]))
                        loose.Add(c with { Text = UnitWord(c.Text) });
                    continue;
                }
                var v = values.Where(v => On(c, v)).OrderBy(v => Math.Abs(c.X - v.X)).FirstOrDefault();
                if (v == null) { loose.Add(c); continue; }
                if (!byValue.TryGetValue(v, out var entry)) byValue[v] = entry = (r, new List<DrawnCell>());
                entry.Cells.Add(c);
            }
            foreach (var cluster in Clusters(loose).Select(c => Named(c, page)).Where(c => c.Count > 0))
                items.Add((r, cluster[0].X, A350DrawLayout.Speak(cluster)));
        }
        foreach (var (v, (row, valueCells)) in byValue)
        {
            var ordered = valueCells.OrderBy(c => c.X).ToList();
            if (v.Caption != null && string.Concat(ordered.Select(c => c.Text)) == v.Caption) continue;
            if (v.IsName && ordered.Count == 1 && ordered[0].Text == v.Expect)
            {
                items.Add((row, ordered[0].X, A350DrawLayout.Speak(new[] { ordered[0] with { Text = v.Label } })));
                continue;
            }
            if (v.Each && ordered.All(c => c.Colour == ordered[0].Colour))
                ordered = new List<DrawnCell> { ordered[0] with { Text = string.Join(" and ", ordered.Select(c => c.Text)) } };
            var unit = units.GetValueOrDefault(v) ?? UnitOf(v);
            items.Add((row, ordered[0].X, v.Label + ": " + SpeakWithUnit(AsOneRange(ordered), string.IsNullOrEmpty(unit) ? null : unit)));
        }
        return items.OrderBy(i => i.X >= table.Split).ThenBy(i => i.Row).ThenBy(i => i.X).Select(i => i.Text).ToList();
    }

    private static SdValue[] Row(float y, string? unit, params (string Label, float X)[] values) =>
        values.Select(v => new SdValue(v.Label, v.X, y, unit)).ToArray();

    /// <summary>A value of each engine on ENG: engine 1's in the left column, engine 2's in the right, either side of the labels. A value
    /// is drawn up to 44 px right of where its amber XX stands (the XX at 177 or 182, engine 1's N2 at 220): each spans both.</summary>
    private static SdValue[] Eng(string what, float y, string? unit) =>
        new[] { new SdValue("Engine 1 " + what, 177, y, unit, 44), new SdValue("Engine 2 " + what, 597, y, unit, 44) };

    /// <summary>An item's number drawn coloured as the item ("Pack 1": "1"), read as its name with that colour.</summary>
    private static SdValue Name(string label, float x, float y) => new(label, x, y, IsName: true, Expect: label[(label.LastIndexOf(' ') + 1)..]);

    /// <summary>One of ELEC AC's bus bars: a bus draws two, always "115" over its name and "230" under it, coloured as the bus (green
    /// powered, amber not): no measurement, so each reads as the bus's name as drawn with its figure ("AC 2 B 115, amber").</summary>
    private static SdValue[] Bus(string drawn, float x) => new[]
    {
        new SdValue(drawn + " 115", x, drawn.Contains("EMER") ? 351 : 584, IsName: true, Expect: "115"),
        new SdValue(drawn + " 230", x, drawn.Contains("EMER") ? 411 : 645, IsName: true, Expect: "230"),
    };

    private static SdLabel[] Labels(params (string Text, float X, float Y)[] labels) => labels.Select(l => new SdLabel(l.Text, l.X, l.Y)).ToArray();

    private static SdTable Table(SdValue[] values, SdLabel[]? folded = null, A350Rect[]? scales = null, float split = float.MaxValue) =>
        new(new[] { values }, folded ?? Array.Empty<SdLabel>(), scales ?? Array.Empty<A350Rect>(), split);

    /// <summary>A pair of passenger doors on DOOR: each door's number drawn inside its symbol (a caption: the symbol's colour is its
    /// state, Task 5's; an amber "X" there means no data), each slide's text beside it (amber XX with no data, white SLIDE when armed).</summary>
    private static SdValue[] DoorRow(int n, float y) => new[]
    {
        new SdValue($"Door {n}L slide", 238, y), new SdValue($"Door {n}L", 262, y, Caption: n.ToString()),
        new SdValue($"Door {n}R", 335, y, Caption: n.ToString()), new SdValue($"Door {n}R slide", 369, y),
    };

    /// <summary>A row of WHEEL's brakes, left to right from <paramref name="first"/>: each value has an accumulator's name drawn 8 px right
    /// of it on some rows ("Y ACCU", green), which is no part of it.</summary>
    private static SdValue[] Brakes(float y, int first) => new[] { 82f, 181f, 357f, 456f }
        .Select((x, i) => new SdValue($"Brake {first + i} temperature", x, y, "°C", Reach: 4)).ToArray();

    /// <summary>WHEEL's tire pressures (drawn with MORE): the two nose wheels', then each main wheel's 50 px under its brake's
    /// temperature, a row at each of <paramref name="rows"/>, numbered as the brakes are.</summary>
    private static SdValue[] Tires(params float[] rows) =>
        new[] { new SdValue("Nose left tire pressure", 242, 547, "PSI", Reach: 4), new SdValue("Nose right tire pressure", 294, 547, "PSI", Reach: 4) }
            .Concat(rows.SelectMany((y, row) => new[] { 82f, 179f, 357f, 454f }
                .Select((x, i) => new SdValue($"Tire {row * 4 + i + 1} pressure", x, y, "PSI", Reach: 4)))).ToArray();

    /// <summary>An amber XX by each gear's doors, drawn for them while the gear's own control system gives no positions (the aircraft's own
    /// page's places, never recorded; the two at the left right-aligned at 309 and 162).</summary>
    private static SdValue[] GearDoors => new[]
    {
        new SdValue("Nose gear left door", 225, 428, Expect: "XX"), new SdValue("Nose gear right door", 281, 428, Width: 28, Expect: "XX"),
        new SdValue("Left main gear door", 134, 532, Width: 28, Expect: "XX"), new SdValue("Right main gear door", 379, 532, Expect: "XX"),
    };

    /// <summary>WHEEL as the A350-1000 draws it (v2_sd_wheel_1000_*, the owner's aircraft at KDEN on 2026-12-20 and the same page
    /// at pressure): three rows of four brakes 110 px apart, each brake's number white under its temperature, with
    /// MORE each tire's pressure 50 px under it; the nose wheels, the PSI between the bogies and the gauges where the A350-900 has them
    /// (its accumulator gauges' middle mark reads 1.8 for the A350-900's 1.6: a scale mark either way). Read only for a draw that holds
    /// its twelve numbers (<see cref="WheelBrakes"/>).</summary>
    private static readonly SdTable Wheel1000 = new(
        new[]
        {
            Brakes(637, 1).Concat(Brakes(747, 5)).Concat(Brakes(858, 9)).Concat(GearDoors).ToArray(),
            Brakes(637, 1).Concat(Brakes(747, 5)).Concat(Brakes(858, 9)).Concat(Tires(687, 797, 908)).Concat(GearDoors).ToArray(),
        },
        Labels(("1", 58, 659), ("2", 208, 659), ("3", 333, 659), ("4", 483, 659), ("5", 58, 770), ("6", 208, 770), ("7", 333, 770),
            ("8", 483, 770), ("9", 58, 880), ("10", 208, 880), ("11", 333, 880), ("12", 483, 880)),
        new[] { new A350Rect(500, 340, 760, 870) });

    /// <summary>The system pages by INI_ECAM_ACTIVE_PAGE's numbers (<see cref="A350Levers"/>'s SdPages), each measured on the 2.0.0
    /// captures of plan v2-05 Task 1 (v2_sd_*: the APU, switched and engines states, GEN 1A failed), in the left display's own
    /// coordinates. A value with no capture (EXT power, a pack 1 controller, an engine start, the spoilers' X) has no place here: its
    /// text reads as drawn. CRUISE (13) from its capture in the air (2026-12-20). A page without a table is refused in words
    /// (<see cref="Read"/>).</summary>
    private static readonly IReadOnlyDictionary<int, SdTable> Tables = new Dictionary<int, SdTable>
    {
        // ENG: labels and units in the middle column, engine 1's values left of them, engine 2's right. During a start (plan v2-05 Task 6,
        // v2_sd_eng_start_t00 to _t70) the ignition letter under IGN (engine 2's "A" at 609, 808 at t50; engine 1's "B" at 203, 808 in
        // v2_sd_eng_start1_t15 and _t35: each engine's A stands 14 px left of its B, both drawn in a relight in the air) and the start valves'
        // pressures under that (196 and 616, 911, PSI drawn once between them). IGN is folded only while a letter stands under it; drawn
        // alone (t00, t15, t35, t70) it reads as drawn (fix round 1).
        [1] = Table(
            new[]
            {
                Eng("fuel flow", 333, "{flow}"), Eng("N2", 395, "%"), Eng("N3", 430, "%"), Eng("oil quantity", 521, "QT"),
                Eng("oil temperature", 557, "°C"), Eng("oil pressure", 627, "PSI"),
                Eng("vibration N1", 696, null), Eng("vibration N2", 730, null), Eng("vibration N3", 765, null),
                Eng("igniter", 808, null).Select(v => v with { Each = true }).ToArray(), Eng("start air pressure", 911, "PSI"),
            }.SelectMany(e => e).ToArray(),
            Labels(("FF", 391, 333), ("N2", 371, 395), ("N3", 371, 430), ("OIL", 386, 490), ("VIB", 383, 675), ("N1", 391, 696),
                ("N2", 391, 730), ("N3", 391, 765)).Append(new SdLabel("IGN", 384, 806) { OnlyWith = new[] { (189f, 808f), (203f, 808f), (609f, 808f), (623f, 808f) } })
                .ToArray()),
        // HYD: the system's name (GREEN, YELLOW, amber at low pressure) is read as drawn, as 1.2.8 read it; each engine's number is
        // drawn coloured as the engine. In each engine pump's ring (plan v2-05 Task 7, v2_sd_hyd_apu): its LO, said by the pump's symbol
        // line ("Engine 1 green pump: LO, amber"), so a caption here; anything else drawn there (an amber XX, v2_sd_hyd_switched) reads
        // with the pump's name.
        [2] = Table(new[]
        {
            new SdValue("Green system pressure", 226, 354, "PSI"), new SdValue("Yellow system pressure", 695, 354, "PSI"),
            Name("Engine 1", 84, 478), Name("Engine 2", 593, 478),
            new SdValue("Engine 1 yellow pump", 183, 458, Caption: "LO"), new SdValue("Engine 2 yellow pump", 689, 458, Caption: "LO"),
            new SdValue("Engine 1 green pump", 87, 627, Caption: "LO"), new SdValue("Engine 2 green pump", 594, 627, Caption: "LO"),
            // An amber XX in a fire valve's ring (engine 2's yellow one in v2_sd_hyd_switched): the valve's state not known to the aircraft.
            new SdValue("Engine 1 yellow fire valve", 199, 520, Expect: "XX"), new SdValue("Engine 2 yellow fire valve", 705, 520, Expect: "XX"),
            new SdValue("Engine 1 green fire valve", 103, 688, Expect: "XX"), new SdValue("Engine 2 green fire valve", 610, 688, Expect: "XX"),
        }),
        // ELEC DC: each battery's and TR's name drawn over its values (read as drawn, as 1.2.8 read it), a voltage under it and a current
        // under that. A battery switched off draws "OFF" at its name's x between the two rows (measured for BAT 1; the others at theirs).
        // BAT 2's name stands 33 px right of BAT EMER 2's, close enough to run on as one text (plan v2-05 Task 7): it is named in its place.
        [3] = Table(new[]
        {
            new[] { new SdValue("BAT 2", 700, 391, IsName: true, Expect: "BAT 2") },
            Row(424, null, ("BAT 1 voltage", 129), ("BAT EMER 1 voltage", 303), ("BAT EMER 2 voltage", 535), ("BAT 2 voltage", 708)),
            // The static inverter's name, drawn in two lines while it runs on the batteries (v2_sd_eldc_batteries).
            new[] { new SdValue("STAT INV", 336, 502, IsName: true, Expect: "STAT") },
            Row(438, null, ("BAT 1", 121), ("BAT EMER 1", 295), ("BAT EMER 2", 527), ("BAT 2", 700)),
            Row(457, null, ("BAT 1 current", 129), ("BAT EMER 1 current", 303), ("BAT EMER 2 current", 535), ("BAT 2 current", 708)),
            Row(810, null, ("TR 1 voltage", 120), ("TR EMER 1 voltage", 303), ("TR EMER 2 voltage", 535), ("TR 2 voltage", 718)),
            Row(843, null, ("TR 1 current", 120), ("TR EMER 1 current", 303), ("TR EMER 2 current", 535), ("TR 2 current", 718)),
        }.SelectMany(r => r).ToArray(), Labels(("INV", 336, 522))),
        // ELEC AC: each bus's two bars either side of its name (Bus: named by the bus as drawn and the bar's figure, the name folded);
        // each generator's load and voltage under its GEN; the APU generator's load, voltage and frequency in the middle. A generator
        // switched off draws "OFF" between its rows (measured for GEN 1A, 24 px right of its GEN; the others at theirs).
        [4] = Table(new[]
        {
            Bus("AC EMER 1", 284), Bus("AC EMER 2", 484),
            Bus("AC 1 A", 82), Bus("AC 1 B", 232), Bus("AC 2 B", 534), Bus("AC 2 A", 686),
            Row(797, "%", ("APU generator load", 413)), Row(824, "V", ("APU generator voltage", 413)),
            Row(852, "HZ", ("APU generator frequency", 413)),
            // With the RAT out, its load and voltage under its name (v2_sd_elac_rat_out: deployed at the stand, nothing turns it).
            Row(508, null, ("RAT load", 423)), Row(535, null, ("RAT voltage", 423)),
            Row(814, null, ("Generator 1A load", 119), ("Generator 1B load", 272), ("Generator 2B load", 573), ("Generator 2A load", 726)),
            Row(829, null, ("Generator 1A", 79), ("Generator 1B", 232), ("Generator 2B", 533), ("Generator 2A", 686)),
            Row(841, null, ("Generator 1A voltage", 119), ("Generator 1B voltage", 272), ("Generator 2B voltage", 573), ("Generator 2A voltage", 726)),
            // With EXT 1 and EXT 2 on (v2_sd_elac_ext_on, plan v2-05 Task 7) each external power's box under its name: its voltage over
            // its frequency, the names drawn 58 px higher than without (still read as drawn).
            Row(462, null, ("EXT 1 voltage", 112), ("EXT 2 voltage", 719)), Row(489, null, ("EXT 1 frequency", 112), ("EXT 2 frequency", 719)),
        }.SelectMany(r => r).ToArray(),
            Labels(("AC EMER 1", 244, 382), ("AC EMER 2", 442, 382), ("AC 1 A", 68, 614), ("AC 1 B", 220, 614), ("AC 2 B", 517, 614),
                ("AC 2 A", 668, 614))),
        // BLEED: each pack's temperatures, its number (coloured as the pack) beside PACK, pack 2's controllers under CTL; each engine's
        // bleed pressure and temperature, its number under them.
        [5] = Table(new[]
        {
            new SdValue("Pack 1 outlet temperature", 209, 398, "°C"), new SdValue("Pack 2 outlet temperature", 619, 398, "°C"),
            Name("Pack 1", 297, 407), Name("Pack 2", 496, 407),
            new SdValue("Pack 2 controllers", 492, 455, Width: 25),
            new SdValue("Pack 1 compressor outlet temperature", 209, 474, "°C"), new SdValue("Pack 2 compressor outlet temperature", 619, 474, "°C"),
            new SdValue("Engine 1 bleed pressure", 203, 678, "PSI"), new SdValue("Engine 2 bleed pressure", 612, 678, "PSI"),
            new SdValue("Engine 1 bleed temperature", 203, 717, "°C"), new SdValue("Engine 2 bleed temperature", 612, 717, "°C"),
            Name("Engine 1", 173, 828), Name("Engine 2", 582, 828),
        }, Labels(("PACK", 377, 407), ("CTL", 507, 430), ("RAM", 734, 472), ("AIR", 734, 496))),
        // COND: the cabin as one range ("20 TO 20") or, with both hot air valves shut (the switched capture; the packs off at the stand,
        // _cond_stand), as seven zones each with its own temperature, numbered from the front (the nose is left); one valve open still
        // draws the range (_eng1_only, _eng2_only). The forward hold's value is right of its CRG, the bulk's under BULK; the aft hold's
        // CRG has none.
        [6] = new SdTable(new[] { CondValues(new SdValue("Cabin temperature", 380, 445, "°C", 120)), CondValues(CabinZones()) },
            Labels(("CKPT", 87, 420), ("AVNCS", 48, 520), ("CRG", 180, 536), ("BULK", 645, 536), ("PACK", 366, 914), ("RAM AIR", 560, 915)),
            Array.Empty<A350Rect>()),
        // CAB PRESS: three gauges, their values under them and their scale numerals white around them; the modes over CAB ALT and CAB V/S.
        [7] = Table(new[]
            {
                new SdValue("Landing elevation", 715, 307, "FT"),
                new SdValue("Cabin altitude mode", 353, 377), new SdValue("Cabin vertical speed mode", 603, 377),
                new SdValue("Cabin vertical speed", 760, 532, "FT/MIN"),
                new SdValue("Delta P", 234, 587, "PSI"), new SdValue("Cabin altitude", 503, 587, "FT"),
                new SdValue("Cabin altitude target", 503, 612, "FT"),
                new SdValue("Pressurization system", 435, 744), new SdValue("Pressurization system", 435, 794, Expect: "MAN"),
                Name("Pack 1", 127, 907), Name("Pack 2", 712, 907),
            },
            Labels(("LDG ELEVN", 525, 307), ("DELTA P", 107, 377), ("CAB ALT", 371, 377), ("CAB V/S", 625, 377), ("PACK", 60, 907),
                ("PACK", 646, 907)),
            new[] { new A350Rect(100, 455, 650, 600) }),
        // FUEL: the weights in the page's own unit (its KG drawn once under FU TOTAL).
        [8] = Table(new[]
            {
                new SdValue("FOB plus fuel used minus block", 722, 307, "{weight}"),
                new SdValue("Engine 1 fuel used", 205, 418, "{weight}"), new SdValue("Total fuel used", 458, 418, "{weight}"),
                new SdValue("Engine 2 fuel used", 712, 418, "{weight}"),
                Name("Engine 1", 127, 462), Name("Engine 2", 635, 462),
                new SdValue("Left tank", 195, 659, "{weight}"), new SdValue("Center tank", 456, 659, "{weight}"),
                new SdValue("Right tank", 702, 659, "{weight}"),
                new SdValue("Left tank temperature", 83, 691, "°C"), new SdValue("Right tank temperature", 761, 691, "°C"),
                new SdValue("All engines fuel flow", 47, 912, "{min}", 52),
            },
            Labels(("(FOB + FU) - BLOCK =", 308, 307), ("FU", 394, 368), ("FU", 141, 391), ("TOTAL", 372, 391), ("FU", 647, 391),
                ("ALL ENG FF", 30, 882))),
        // APU: the generator's box, the bleed pressure (y 459 with the generator on, 463 without), the fuel used, and the N and EGT dials
        // with their scale numerals.
        [9] = Table(new[]
            {
                new SdValue("APU generator load", 208, 403, "%"), new SdValue("APU generator voltage", 208, 431, "V"),
                new SdValue("APU generator frequency", 208, 459, "HZ"), new SdValue("APU bleed pressure", 635, 461, "PSI"),
                new SdValue("APU fuel used", 423, 538, "{weight}"), new SdValue("APU N", 245, 692, "%"), new SdValue("APU EGT", 266, 882, "°C"),
            },
            Labels(("APU GEN", 139, 373), ("BLEED", 605, 430), ("APU FU", 278, 538), ("N", 255, 655), ("EGT", 267, 844)),
            new[] { new A350Rect(140, 590, 240, 870) }),
        // F/CTL: the two trims as text, each drawn with a degree mark "d" (not said, as 1.2.8 said none); the surfaces are shapes (Task 5).
        // The computers' numbers, the actuators' letters and their groups' labels (PRIM, SEC, SLATS, FLAPS, INNER, OUTER) are said by
        // the page's symbols (A350SdSymbols, rule A350-38) and left out here; a group not read keeps its texts, read as drawn. (Until
        // 2026-12-19 slat system 1's number, top right, was named "Slats" here as if it were the slats' position.)
        [10] = Table(new[] { new SdValue("Rudder trim", 518, 354), new SdValue("Pitch trim", 479, 606, Width: 9),
            new SdValue("Pitch trim", 420, 606, IsName: false, Expect: "XX") },
            Labels(("RUDDER", 324, 345), ("TRIM", 337, 363), ("d", 518, 354), ("PITCH", 428, 540), ("TRIM", 435, 562), ("d", 476, 606))),
        // DOOR: the doors and slides, the other doors' X with their names drawn beside them (amber with no door data); the oxygen and
        // rain repellent column right of the aircraft, read after it.
        [11] = Table(new[]
            {
                DoorRow(1, 431), DoorRow(2, 534), DoorRow(3, 675), DoorRow(4, 846),
                new[]
                {
                    new SdValue("Avionics door", 282, 372), new SdValue("Escape hatch", 316, 393),
                    new SdValue("Forward cargo door", 331, 483), new SdValue("Aft cargo door", 331, 772), new SdValue("Bulk cargo door", 261, 809),
                    new SdValue("Captain oxygen pressure", 737, 374, "PSI"), new SdValue("First officer oxygen pressure", 737, 522, "PSI"),
                    // In flight only (v2_sd_door_air): the value ends at this place whatever its figures, as CRUISE's does.
                    new SdValue("Cabin vertical speed", 719, 713, "FT/MIN"),
                    new SdValue("Rain repellent level", 709, 888),
                },
            }.SelectMany(r => r).ToArray(),
            Labels(("AVIONICS -----", 253, 372), ("-- ESCAPE HATCH", 360, 393), ("----- FWD CARGO", 360, 483),
                ("----- AFT CARGO", 360, 772), ("BULK CARGO ---", 253, 809), ("CAB V/S", 622, 660), ("RAIN RPLNT", 606, 846),
                ("LEVEL", 614, 888)),
            split: 590),
        // WHEEL (the A350-900's: two rows of four brakes; the A350-1000's twelve are Wheel1000, picked by WheelLayout): each brake's
        // number drawn white under its temperature; the accumulator and brake pressure gauges at the right with their scale numerals.
        // Its second layout, read only under the tires' PSI (WheelLayout): with MORE each tire's pressure, the nose wheels' under the
        // nose gear and each main wheel's 50 px under its brake's temperature (v2_sd_wheel_more, _engines_more). The supplies' letters
        // and the pairs of brakes' accumulator names are said by the page's symbols (A350SdSymbols, rule A350-38).
        [12] = new SdTable(new[]
            {
                Brakes(666, 1).Concat(Brakes(809, 5)).Concat(GearDoors).ToArray(),
                Brakes(666, 1).Concat(Brakes(809, 5)).Concat(Tires(716, 859)).Concat(GearDoors).ToArray(),
            },
            Labels(("1", 58, 689), ("2", 208, 689), ("3", 333, 689), ("4", 483, 689), ("5", 58, 832), ("6", 208, 832), ("7", 333, 832),
                ("8", 483, 832)),
            new[] { new A350Rect(500, 340, 760, 870) }),
        // CRUISE (no ECP key: the SD shows it by itself in cruise; v2_sd_cruise_air, the owner's A350-1000 at FL340 on 2026-12-20): the
        // places 1.2.8 read from EcamCruiseStatic.png, its labels now drawn as text. FUEL: each engine's fuel flow and fuel used either
        // side of FF and FU (their units drawn once between them), then (FOB + FU) - BLOCK. CAB PRESS: the landing elevation, each mode
        // over its CAB ALT and CAB V/S, the three values under DELTA P, CAB ALT and CAB V/S (delta P drawn as three texts, "7" "." "0").
        // COND: the cabin's range ("20 TO 21", as COND reads it), the cockpit's and the two holds' temperatures, named as 1.2.8 named
        // them (the page's own names are in its texture). Its section titles FUEL, CAB PRESS and COND read as drawn.
        [13] = Table(new[]
            {
                new SdValue("Engine 1 fuel flow", 240, 366, "{flow}", 50), new SdValue("Engine 2 fuel flow", 600, 366, "{flow}", 50),
                new SdValue("Engine 1 fuel used", 240, 435, "{weight}", 50), new SdValue("Engine 2 fuel used", 600, 435, "{weight}", 50),
                new SdValue("FOB plus fuel used minus block", 590, 491, "{weight}", 40),
                new SdValue("Landing elevation", 700, 548, "FT", 45),
                new SdValue("Cabin altitude mode", 317, 588), new SdValue("Cabin vertical speed mode", 592, 588),
                new SdValue("Delta P", 85, 659, "PSI", 35), new SdValue("Cabin altitude", 340, 659, "FT", 45),
                new SdValue("Cabin vertical speed", 620, 659, "FT/MIN", 40),
                new SdValue("Cabin temperature", 405, 847, "°C", 110),
                new SdValue("Cockpit temperature", 245, 879, "°C", 30),
                new SdValue("Forward cargo temperature", 350, 891, "°C", 30), new SdValue("Aft cargo temperature", 570, 891, "°C", 30),
            },
            Labels(("FF", 437, 347), ("FU", 437, 416), ("(FOB + FU) - BLOCK =", 227, 490), ("LDG ELEVN", 488, 546), ("DELTA P", 79, 588),
                ("CAB ALT", 337, 588), ("CAB V/S", 615, 588))),
        // STATUS: read as drawn, its INOP SYS columns each item with its column (PhaseColumns).
        [14] = Table(Array.Empty<SdValue>()),
        // C/B, reached by the ALL key alone (live 2026-12-24): iniBuilds draws no breaker, only an amber "CB" at 404, 512, read as drawn.
        [15] = Table(Array.Empty<SdValue>()),
        // VIDEO: its texts as drawn.
        [16] = Table(Array.Empty<SdValue>()),
    };

    /// <summary>COND's values but the cabin's: the cockpit's, the avionics' ventilation, the forward and bulk holds', the packs' numbers.</summary>
    private static SdValue[] CondValues(params SdValue[] cabin) => new[]
    {
        new SdValue("Cockpit temperature", 77, 445, "°C"), new SdValue("Avionics", 61, 546),
        new SdValue("Forward cargo temperature", 267, 578, "°C"), new SdValue("Bulk cargo temperature", 662, 578, "°C"),
        Name("Pack 1", 326, 914), Name("Pack 2", 447, 914),
        // An amber "H" (hot air 1 off, the switched capture) over the cockpit's value and over the forward hold's, read with the name
        // of the temperature under it, the letter as drawn.
        new SdValue("Cockpit", 113, 393), new SdValue("Forward cargo", 290, 520),
        // SMOKE in red under the place it is in, the avionics bay's two sides each by its letter (v2_sd_cond_smoke_avionics, _smoke_cargo).
        new SdValue("Avionics bay", 61, 596), new SdValue("Forward cargo", 240, 596), new SdValue("Aft and bulk cargo", 606, 596),
        new SdValue("Avionics bay left", 69, 572, IsName: true, Expect: "L"), new SdValue("Avionics bay right", 97, 572, IsName: true, Expect: "R"),
    }.Concat(cabin).ToArray();

    /// <summary>COND's seven cabin zones, front to aft (hot air 1 off, the switched capture; the numbering is the coordinator's ruling,
    /// the page draws no zone names), each with its "H" 12 px right of its value, 52 px above it. (The x's are a local: Tables, declared
    /// above, is initialized before any later static field.)</summary>
    private static SdValue[] CabinZones()
    {
        float[] zoneX = { 190, 273, 357, 438, 523, 608, 698 };
        return zoneX.Select((x, i) => new SdValue($"Cabin zone {i + 1} temperature", x, 445, "°C"))
            .Concat(zoneX.Select((x, i) => new SdValue($"Cabin zone {i + 1}", x + 12, 393))).ToArray();
    }
}
