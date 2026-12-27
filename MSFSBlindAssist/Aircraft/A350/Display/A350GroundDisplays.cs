using System.Globalization;
using System.Text.RegularExpressions;
namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The ND, FCU, RMP and standby displays read by name (pure), from live draws on the stand (2026-10-27). Scale
/// and tape labels are not read as text; what is not named reads as drawn, with its colour. The ND map's own
/// symbols (route, waypoints, traffic) are read in flight.
/// </summary>
public static class A350GroundDisplays
{
    /// <summary>Draws repeat a text in place (the ND's "PPOS" twice): one of each.</summary>
    private static List<DrawnText> Distinct(IEnumerable<DrawnText> texts) =>
        texts.Where(t => !string.IsNullOrWhiteSpace(t.Text))
            .GroupBy(t => (t.Text.Trim(), (int)MathF.Round(t.X), (int)MathF.Round(t.Y))).Select(g => g.First()).ToList();

    internal static List<DrawnCell> Cells(IEnumerable<DrawnText> texts) => A350DrawLayout.Rows(Distinct(texts)).SelectMany(r => r).ToList();

    private static string Speak(IEnumerable<DrawnCell> cells) => A350DrawLayout.Speak(cells.OrderBy(c => c.X).ToList());

    private static IEnumerable<string> Rest(IEnumerable<DrawnCell> cells, HashSet<DrawnCell> used) =>
        cells.Where(c => !used.Contains(c)).GroupBy(c => (int)MathF.Floor(c.Y / 12 + 0.5f)).OrderBy(g => g.Key).Select(g => Speak(g));

    private static bool Number(DrawnCell c) => IsNumber(c.Text);

    /// <summary>The ND's chronometer in words: "21 seconds", "28 minutes 23 seconds", and past the hour, when the aircraft draws hours and
    /// minutes with an H (01H 30', 2026-12-25), "1 hour 30 minutes". Null when it is not drawn whole.</summary>
    private static string? ChronoWords(IReadOnlyList<DrawnCell> drawn)
    {
        var figures = Regex.Matches(string.Join(" ", drawn.Select(c => c.Text)), @"\d+");
        if (figures.Count != 2 || !int.TryParse(figures[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int first)
            || !int.TryParse(figures[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int second)) return null;
        static string Of(int n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")}";
        return drawn.Any(c => c.Text.Contains('H')) ? $"{Of(first, "hour")} {Of(second, "minute")}"
            : first > 0 ? $"{Of(first, "minute")} {Of(second, "second")}" : Of(second, "second");
    }

    private static bool IsNumber(string text) => text.Length > 0 && text.All(ch => char.IsDigit(ch) || ch == '.');

    /// <summary>One of the vertical display's range labels (cyan figures at y 775 to 800): <see cref="ReadNd"/>'s "Vertical display
    /// range", and while two are drawn <see cref="NdMessages"/> leaves the display's plot alone.</summary>
    private static bool IsVerticalRangeLabel(string text, string colour, float y) => y is >= 775 and < 800 && colour == "cyan" && IsNumber(text);

    /// <summary>The TO waypoint's name as an ND draws it (its own capture; <see cref="ReadNd"/>'s "To waypoint" line, without its colour
    /// and the rest of its block), or null when it draws none (the ROSE LS receiver's corner is no waypoint).</summary>
    public static string? ToWaypointName(A350DrawCapture capture) => ToWaypointNameOf(ToWaypointLine(capture));

    /// <summary>An ND's whole "To waypoint" line (its own capture, <see cref="ReadNd"/>), or null when it draws none.</summary>
    public static string? ToWaypointLine(A350DrawCapture capture) =>
        ReadNd(capture).FirstOrDefault(l => l.StartsWith(ToWaypointPrefix, StringComparison.Ordinal));

    /// <summary>The name in a "To waypoint" line, without its colour and the rest of its block.</summary>
    public static string? ToWaypointNameOf(string? line)
    {
        if (line == null) return null;
        string name = line[ToWaypointPrefix.Length..].Split("; ")[0];
        int colour = name.LastIndexOf(", ", StringComparison.Ordinal);
        return colour > 0 ? name[..colour] : name;
    }

    private const string ToWaypointPrefix = "To waypoint: ";

    /// <summary>Whether an ND draws any text on its screen, from its own capture. A powered ND starting up draws none for about 45 s
    /// (live 2026-11-26); a lit ND draws at least its range or mode labels.</summary>
    public static bool NdDrawsText(A350DrawCapture capture) => NdTexts(capture).Count > 0;

    /// <summary>The texts an ND's own capture draws on its screen (<see cref="A350DrawLayout.NdScreen"/>), not blank, in the draw's order:
    /// the draw puts some far off it ("(ETP)" at 4446, 78572 at 20 NM) and names below it, which the screen clips.</summary>
    private static List<DrawnText> NdTexts(A350DrawCapture capture) =>
        capture.Texts.Where(t => !string.IsNullOrWhiteSpace(t.Text) && A350DrawLayout.NdScreen.Contains(t.X, t.Y)).ToList();

    /// <summary>The ND's messages an ND draws (its own capture; plan 28, D13), top down, each its text as drawn and its color: a text drawn red
    /// or amber (HDG and MAP NOT AVAIL red while the IRS aligns; TCAS, TCAS STBY, NAV PRIMARY LOST, NAV ACCUR DOWNGRADED, WXR INOP
    /// amber: every red and amber text of 431 recorded displays, 2026-11-24), unless it is a UI element's own (the DIR TO
    /// panel's amber ERASE, INSERT, TMPY and their star), a traffic figure or its ident as <see cref="ReadNd"/> reads them, a text
    /// with no letter, inside the vertical display's plot while the display is drawn, hidden by the clip, or MODE CHANGE or RANGE
    /// CHANGE. With the vertical display off the messages move down into its place (TCAS at y 914): the plot is the display's only
    /// while its range labels are drawn.</summary>
    public static IReadOnlyList<(string Text, string Colour)> NdMessages(A350DrawCapture capture)
    {
        var drawn = capture.Texts;
        static bool OnNd(DrawnText t) => A350DrawLayout.NdScreen.Contains(t.X, t.Y);
        // A UI element's own texts are those drawn between it and the next element, inside its box (A350NdPage's rule).
        var owned = new HashSet<int>();
        for (int e = 0; e < capture.Elements.Count; e++)
        {
            var el = capture.Elements[e];
            if (el.RectW <= 0 || el.RectH <= 0) continue;
            int end = e + 1 < capture.Elements.Count ? capture.Elements[e + 1].TextStart : drawn.Count;
            for (int i = Math.Max(0, el.TextStart); i < end && i < drawn.Count; i++)
                if (drawn[i].X >= el.X && drawn[i].X <= el.X + el.RectW && drawn[i].Y >= el.Y && drawn[i].Y <= el.Y + el.RectH)
                    owned.Add(i);
        }
        var traffic = new HashSet<DrawnText>(ReferenceEqualityComparer.Instance);
        foreach (var figure in drawn.Where(t => OnNd(t) && A350NdMap.TrafficText.IsMatch(t.Text.Trim())))
        {
            traffic.Add(figure);
            foreach (var part in A350NdMap.TrafficIdentOf(drawn, figure).Texts) traffic.Add(part);
        }
        // The vertical display is drawn while its cyan range labels are (ReadNd's "Vertical display range").
        bool verticalDisplay = drawn.Count(t => OnNd(t) && IsVerticalRangeLabel(t.Text.Trim(), t.ColourName, t.Y)) >= 2;
        var o = new List<(string Text, string Colour, float X, float Y)>();
        for (int i = 0; i < drawn.Count; i++)
        {
            var t = drawn[i];
            string text = t.Text.Trim(), colour = t.ColourName;
            if (colour is not ("red" or "amber") || text.Length == 0 || t.Clipped || !OnNd(t) || owned.Contains(i) || traffic.Contains(t)) continue;
            // A figure with no letter (a terrain elevation, say) is no message (final review M2). The cross-track error needs no
            // test here: it is drawn green.
            if (!text.Any(char.IsLetter) || text is "MODE CHANGE" or "RANGE CHANGE") continue;
            float x = t.X;
            if (verticalDisplay && t.Y is >= VerticalScales.PlotTop and < VerticalScales.PlotBottom) continue;
            // Draws repeat a text in place (the ND's "PPOS" twice): one of each.
            if (o.Any(m => m.Text == text && Math.Abs(m.X - x) < 1 && Math.Abs(m.Y - t.Y) < 1)) continue;
            o.Add((text, colour, x, t.Y));
        }
        return o.OrderBy(m => m.Y).ThenBy(m => m.X).Select(m => (m.Text, m.Colour)).ToList();
    }

    /// <summary>An ND, from its own capture (plan v2-04 Task 5: its display's records in its own coordinates, the same on both sides
    /// and whichever unit shows it); only what lies on its screen is read.</summary>
    /// <param name="skip">Texts another reader has taken (the ND's controls, <see cref="A350NdPage"/>).</param>
    /// <param name="trackSelected">The FCU in TRK/FPA (L:INI_TRACK_FPA_STATE, which the draw cannot show): the selected mark reads
    /// "Selected track" (<see cref="A350NdMap.SelectedHeadingLine"/>).</param>
    /// <param name="beams">Where the bars and bearing pointers stand (<see cref="A350NdBeams"/>); null leaves them out.</param>
    public static IReadOnlyList<string> ReadNd(A350DrawCapture capture, Func<DrawnText, bool>? skip = null, bool trackSelected = false, A350NdBeams? beams = null)
    {
        var texts = NdTexts(capture).Where(t => skip?.Invoke(t) != true).ToList();
        // The airport map at a zoom range (A350NdMap): read by kind, before the rows; its texts are not read again.
        var mapUsed = new HashSet<DrawnText>();
        var map = A350NdMap.Read(texts, mapUsed);
        // The compass's labels and PLAN's letters are a scale, on a range map too (2.0.0 draws them as the airport map does); the
        // range rings' labels are said once, as drawn, the smaller first (v2_nd_cpt_arc_10: "Range rings: 5, 7.5, cyan").
        mapUsed.UnionWith(texts.Where(t => A350NdMap.IsCompassLabel(t) || A350NdMap.IsPlanLetter(t)));
        var rings = A350NdPage.RangeRingLabels(texts).Where(t => !mapUsed.Contains(t)).ToList();
        mapUsed.UnionWith(rings);
        var cells = Cells(texts.Where(t => !mapUsed.Contains(t)));
        var used = new HashSet<DrawnCell>();
        var o = new List<string>();
        var trafficLines = new List<string>();
        void Field(string label, Func<DrawnCell, bool> where)
        {
            var hit = cells.Where(c => !used.Contains(c) && where(c)).ToList();
            if (hit.Count == 0) return;
            used.UnionWith(hit);
            o.Add($"{label}: {Speak(hit)}");
        }
        // GS and TAS, green; with the airport map (zoom range, live 2026-10-28) their white labels are drawn too and GS's
        // value moves left to x 64 (else x 122). The labels are not read.
        used.UnionWith(cells.Where(c => c.Colour == "white" && c.Text is "GS" or "TAS" && Math.Abs(c.Y - 35) <= 8));
        var drawn = capture.Texts;
        foreach (var traffic in cells.Where(c => A350NdMap.TrafficText.IsMatch(c.Text)).ToList())
        {
            used.Add(traffic);
            // Where it was drawn, for what lies beside it.
            var figure = drawn.FirstOrDefault(t => t.Text.Trim() == traffic.Text && Math.Abs(t.X - traffic.X) <= 2 && Math.Abs(t.Y - traffic.Y) <= 12);
            if (figure == null)
            {
                trafficLines.Add($"Traffic {A350NdMap.TrafficAltitude(traffic.Text)}, {traffic.Colour}");
                continue;
            }
            var ident = A350NdMap.TrafficIdentOf(drawn, figure);
            foreach (var part in ident.Texts)
                used.UnionWith(cells.Where(c => c.Text == part.Text.Trim() && Math.Abs(c.X - part.X) <= 2 && Math.Abs(c.Y - part.Y) <= 12));
            if (TrafficHidden(drawn, figure)) continue;
            var (head, tail) = A350NdMap.TrafficWords(ident, capture.Shapes, figure);
            trafficLines.Add($"Traffic {head}{tail}, {traffic.Colour}");
        }
        foreach (var (line, parts) in A350NdMap.TrafficAtEdge(drawn))
        {
            var hers = cells.Where(c => !used.Contains(c) && parts.Any(p => c.Text == p.Text.Trim() && Math.Abs(c.X - p.X) <= 0.5f && Math.Abs(c.Y - p.Y) <= 0.5f)).ToList();
            if (hers.Count == 0) continue;   // the ND window's, which says it itself
            used.UnionWith(hers);
            if (line != null) trafficLines.Add(line);
        }
        // The figures at the top are drawn at whole pixels in their places; a waypoint's label passing there is not (MOBUL at 66.5, 33.4 stood in
        // the ground speed on the take-off run, 2026-12-24), as with the TO waypoint's block below.
        static bool Fixed(DrawnCell c) => A350NdMap.AtWholePixels(c.X, c.Y);
        Field("Ground speed", c => Fixed(c) && c.Colour == "green" && Math.Abs(c.Y - 35) <= 8 && (Math.Abs(c.X - 122) <= 12 || Math.Abs(c.X - 64) <= 12));
        // The BTV block at the top left (live 2026-10-30), where the wind is drawn without it.
        foreach (var (name, y) in new[] { ("RWY", 64f), ("EXIT", 89f), ("ROT", 112f), ("TURNAROUND", 136f) })
        {
            var row = cells.Where(c => !used.Contains(c) && Math.Abs(c.Y - y) <= 8 && c.X < 400).OrderBy(c => c.X).ToList();
            // 2.0.0 draws the EXIT row over its prompt "FOR BTV:SELECT EXIT" (TJSJ, 2026-12-22: the prompt first, then the row at
            // the same place on a black backing shorter than the prompt, whose tail stays on the screen). A text at the row's own
            // label's place is one the row was drawn over: not the row's, and not read (the owner that day: "Yes, leave it out").
            if (row.FirstOrDefault(c => c.Text == name) is { } label)
            {
                var under = row.Where(c => c != label && Math.Abs(c.X - label.X) <= DrawnOverReach).ToList();
                used.UnionWith(under);
                row.RemoveAll(under.Contains);
            }
            if (row.Count == 0 || row[0].Text.Trim() != name) continue;
            used.UnionWith(row);
            string colour = row.Skip(1).FirstOrDefault(c => c.Colour is not ("white" or "cyan"))?.Colour ?? row[0].Colour;
            o.Add(BtvRow(name, row.SelectMany(c => c.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList(), colour));
        }
        Field("True airspeed", c => Fixed(c) && c.Colour == "green" && Math.Abs(c.X - 175) <= 12 && Math.Abs(c.Y - 35) <= 8);
        // The wind: its direction and speed (green) either side of a white "/" on 2.0.0 ("203", "/", "23" in flight, "---", "/", "---"
        // on the stand, v2_nd_cpt_arc_10): one figure as the pilot reads it, "203/23".
        var wind = cells.Where(c => !used.Contains(c) && Fixed(c) && c.X is >= 60 and < 130 && Math.Abs(c.Y - 63) <= 8).OrderBy(c => c.X).ToList();
        if (wind.Count > 0)
        {
            used.UnionWith(wind);
            var parts = wind.Where(c => c.Text != "/").SelectMany(c => c.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
            var value = wind.FirstOrDefault(c => c.Text != "/");
            // The slash alone, its figures blank (the IRs failed, 2026-12-25): no wind to say.
            if (value != null)
                o.Add(wind.Any(c => c.Text == "/") && parts.Count == 2
                    ? $"Wind: {parts[0]}/{parts[1]}, {value.Colour}" : $"Wind: {Speak(wind)}");
        }
        // The procedure at the top (x 270: the SID on the stand, live 2026-10-30) and the chronometer
        // at the bottom left (x 57 and 114: minutes and seconds, hours and minutes past the hour), 207 px lower on an airport map with
        // neither the vertical display nor a panel under it, where it read as the altitude scale's labels (v2_nd_plan_zoom2_chrono).
        Field("Procedure", c => Fixed(c) && c.X is >= 200 and < 420 && Math.Abs(c.Y - 35) <= 8);
        List<DrawnCell> ChronoAt(float y) => cells.Where(c => !used.Contains(c) && c.Colour == "green" && c.X is >= 40 and < 130 && Math.Abs(c.Y - y) <= 10
            && c.Text.All(ch => char.IsDigit(ch) || ch is 'H' or ' ')).OrderBy(c => c.X).ToList();
        var chrono = ChronoAt(660);
        if (chrono.Count == 0 && ChronoAt(867) is var low && ChronoWords(low) != null) chrono = low;
        if (chrono.Count > 0)
        {
            used.UnionWith(chrono);
            o.Add($"Chrono: {(ChronoWords(chrono) is { } time ? time + ", green" : Speak(chrono))}");   // (one figure alone: as drawn)
        }
        Field("Radar mode", c => A350NdMap.IsRadarMode(c.Text));
        // TERR's two figures under its name (v2_nd_cpt_arc_20_terr: "3" amber at 766,648 over "0" grey at 766,673): the terrain's
        // highest and lowest elevation, each in its colour, as drawn. In an alert the name is "TERRAIN", amber, at the same place
        // (v2_pfd_cpt_flight_alt_star_2000), an ND message, and the figures are the same.
        if (cells.FirstOrDefault(c => c.Text is "TERR" or "TERRAIN" && c.Y >= 560 && c.X >= 700) is { } terrain)
        {
            var figures = cells.Where(c => !used.Contains(c) && Number(c) && Math.Abs(c.X - terrain.X) <= 40 && c.Y - terrain.Y is > 10 and <= 70)
                .OrderBy(c => c.Y).ToList();
            if (figures.Count == 2)
            {
                used.UnionWith(figures);
                o.Add($"Terrain: highest {figures[0].Text}, {figures[0].Colour}; lowest {figures[1].Text}, {figures[1].Colour}");
            }
        }
        // A bearing pointer's block at the map's bottom corner (VOR 1's at the left, v2_nd_cpt_arc_20_vor1_pointer): its name, its
        // frequency under it, the distance under that ("---" green, "NM" cyan). One line, under the name the ND draws.
        // An ADF's is green, and has no distance.
        foreach (var pointer in cells.Where(c => !used.Contains(c) && A350NdMap.IsPointerName(c.Text, c.Y, c.Colour)).ToList())
        {
            var block = cells.Where(c => !used.Contains(c) && c != pointer && A350NdMap.InPointerBlock(pointer.X, pointer.Y, c.X, c.Y))
                .OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
            used.Add(pointer);
            used.UnionWith(block);
            var rows = block.GroupBy(c => (int)MathF.Round(c.Y / 8)).Select(g => string.Join(" ", g.Select(c => c.Text)));
            if (beams?.PointerWords(pointer.Text) is { } needle) rows = rows.Append(needle);
            string said = string.Join(", ", rows);   // empty: an ADF with no station has its name alone
            o.Add($"{pointer.Text}{(said.Length > 0 ? ": " + said : "")}, {pointer.Colour}");
        }
        // The ANF's two-line flag at the top: the airport shown is not in the flight plan (PLAN).
        var notInPlan = cells.Where(c => c.Text is "ARPT NOT IN" or "ACTIVE F-PLN").OrderBy(c => c.Y).ToList();
        if (notInPlan.Count == 2)
        {
            used.UnionWith(notInPlan);
            o.Add($"ARPT NOT IN ACTIVE F-PLN, {notInPlan[0].Colour}");
        }
        o.AddRange(map);
        if (rings.Count > 0)
            o.Add("Range rings: " + string.Join(", ", rings.Select(t => t.Text.Trim()).Distinct(StringComparer.Ordinal)
                .OrderBy(s => MSFSBlindAssist.Utils.NumberParsing.TryParseExternal(s, out double v) ? v : double.MaxValue)) + ", " + rings[0].ColourName);
        // The same corner on ROSE LS (live on the arrival to OMDB, 2026-10-30): the receiver (white), its frequency ("110", ".",
        // "10"), the course under it ("CRS" and its value), the ident under that.
        if (cells.FirstOrDefault(c => !used.Contains(c) && c.Text == "CRS" && c.X >= 560 && Math.Abs(c.Y - 69) <= 8) is { } courseName)
        {
            used.Add(courseName);
            List<DrawnCell> Row(float y) => cells.Where(c => !used.Contains(c) && c.X >= 560 && Math.Abs(c.Y - y) <= 8).OrderBy(c => c.X).ToList();
            List<DrawnCell> top = Row(36), course = Row(69), ident = Row(100);
            used.UnionWith(top.Concat(course).Concat(ident));
            var value = top.Where(c => c.Colour != "white").ToList();
            var said = new List<string>();
            // The receiver's name (white), then its frequency as one figure, whatever its colour: magenta tuned ("108", ".", "10"), white
            // with none ("0", ".", "00" on ROSE VOR, v2_nd_cpt_vor_10).
            var receiver = top.FirstOrDefault(c => c.Colour == "white" && c.Text.Any(char.IsLetter));
            if (receiver != null) said.Add(receiver.Text);
            var frequency = top.Where(c => c != receiver).ToList();
            if (frequency.Count > 0) said.Add(A350PfdDeviation.BlockText(receiver?.Text ?? "", string.Concat(frequency.Select(c => c.Text))));
            if (course.Count > 0) said.Add($"course {string.Concat(course.Select(c => c.Text))}");
            said.AddRange(ident.Select(c => c.Text));
            o.Add($"Receiver: {string.Join(", ", said)}, {value.Concat(course).Concat(ident).FirstOrDefault()?.Colour ?? courseName.Colour}");
            // The bar belongs to the course pointer, which stands only with a course ("---" draws none).
            if (receiver != null && course.Any(c => c.Text.Any(char.IsDigit)) && beams?.BarLine(receiver.Text) is { } bar) o.Add(bar);
            if (receiver != null && (A350PfdDeviation.IsLsReceiver(receiver.Text) || A350PfdDeviation.IsFls(receiver.Text))
                && A350PfdDeviation.NdGlideslope(capture) is { } glideslope) o.Add(glideslope);
        }
        // The TO waypoint block, top right (1.2.8's climb: the name "BI614" white at 654,36, the track to it "296" green at 759,36, the
        // distance a line under, "6." and a smaller "2" green then "NM" cyan at 732 to 751,69, the ETA "07:20" green at 780,100). One line,
        // as a pilot reads it. The box is drawn at whole pixels in its fixed places; a map label crossing them is not (fix round 1: with
        // no flight plan on ROSE NAV, the navaid ALF's cyan label at 626.54,39.96 read as the TO waypoint and would have been called
        // out). So the block is read only with its own NM, cyan at whole pixels at 751,69, and only its texts at whole pixels.
        bool InBox(DrawnCell c, float y) => !used.Contains(c) && Math.Abs(c.Y - y) <= 0.5f && A350NdMap.AtWholePixels(c.X, c.Y);
        var boxNm = cells.FirstOrDefault(c => InBox(c, 69) && c.Text == "NM" && c.Colour == "cyan" && Math.Abs(c.X - 751) <= 1);
        var toName = boxNm == null ? new List<DrawnCell>() : cells.Where(c => InBox(c, 36) && c.X is >= 560 and < 740).ToList();
        if (toName.Count > 0)
        {
            used.UnionWith(toName);
            var parts = new List<string> { Speak(toName) };
            var track = cells.Where(c => InBox(c, 36) && c.X >= 740).OrderBy(c => c.X).ToList();
            if (track.Count > 0)
            {
                used.UnionWith(track);
                parts.Add($"track {string.Concat(track.Select(c => c.Text))}°, {track[0].Colour}");
            }
            var distance = cells.Where(c => InBox(c, 69) && c.X >= 680).OrderBy(c => c.X).ToList();
            var digits = distance.Where(c => c.Text != "NM").ToList();
            if (digits.Count > 0)
            {
                used.UnionWith(distance);
                parts.Add($"{string.Concat(digits.Select(c => c.Text))} NM, {digits[0].Colour}");
            }
            var eta = cells.Where(c => InBox(c, 100) && c.X >= 700).OrderBy(c => c.X).ToList();
            if (eta.Count > 0)
            {
                used.UnionWith(eta);
                parts.Add($"ETA {string.Concat(eta.Select(c => c.Text))}, {eta[0].Colour}");
            }
            o.Add("To waypoint: " + string.Join("; ", parts));
        }
        // The cross-track error beside the aircraft symbol (A350NdMap.IsCrossTrack): how far off its path the aircraft flies.
        foreach (var xtk in cells.Where(c => !used.Contains(c) && A350NdMap.IsCrossTrack(c.Text, c.Colour, c.X, c.Y)).ToList())
        {
            used.Add(xtk);
            o.Add(A350NdMap.CrossTrackLine(xtk.Text, xtk.Colour));
        }
        // A map name drawn behind the vertical display goes through the map's transform (VCBI's "04" at local 0,0, plan 24's flight);
        // the display's own labels never do.
        bool Untransformed(DrawnCell c) => texts.Any(t => t.Text.Trim() == c.Text && Math.Abs(t.X - c.X) < 0.5f && Math.Abs(t.Y - c.Y) < 0.5f
            && Math.Abs(t.X - t.LocalX) < 0.5f && Math.Abs(t.Y - t.LocalY) < 0.5f);
        // The selected altitude beyond the vertical display's altitude range: a cyan value at its top left (y 786) or bottom
        // left (y 1010), "FL 400" in STD (live 2026-10-28); it is neither a range nor an altitude label.
        Field("Vertical display selected altitude", c => c.Colour == "cyan" && Math.Abs(c.X - 105) <= 12 && c.Text[^1] is >= '0' and <= '9' && Untransformed(c)
            && (Math.Abs(c.Y - 786) <= 8 || Math.Abs(c.Y - 1010) <= 8));
        var distances = cells.Where(c => !used.Contains(c) && IsVerticalRangeLabel(c.Text, c.Colour, c.Y)).OrderBy(c => c.X).ToList();
        Field("Vertical display range", c => IsVerticalRangeLabel(c.Text, c.Colour, c.Y));
        // The labels run up to the range line and past it (the top one at y 799 on the stand at VCBI, 2026-10-28; y 773 at FL300, 2026-10-30).
        // Low down the scale goes below sea level: "-1000" under "0" (OTHH's approach, 2026-12-24).
        var altitudes = cells.Where(c => !used.Contains(c) && c.X is >= 90 and < 150 && (c.Y >= 810 || c.Y >= 770 && c.Colour == "white")
            && (Number(c) || VerticalScales.BelowSeaLevel.IsMatch(c.Text)) && Untransformed(c)).OrderBy(c => c.Y).ToList();
        if (altitudes.Count > 0)
        {
            used.UnionWith(altitudes);
            // In flight levels the scale says so with a white "FL" left of its labels.
            var unit = cells.FirstOrDefault(c => !used.Contains(c) && c.Text == "FL" && c.Colour == "white" && c.X < 90 && c.Y >= 810);
            if (unit != null) used.Add(unit);
            o.Add("Vertical display altitudes: " + (unit != null ? "FL " : "") + string.Join(" ", altitudes.Select(c => c.Text)) + ", " + altitudes[0].Colour);
        }
        // The vertical display's caption, white under its plot ("VIEW ALONG ACFT TRK" at 440,960, v2_nd_cpt_arc_10): its own block's,
        // as drawn, never a map text, nor a runway's ident under its airport's (06R at 338.32,943.5 under EDDB on the final approach,
        // v2_pfd_cpt_flight2_final_gs_loc), which the display's runway line below takes.
        // (Without the display, as on an airport map, the ND's own message boxes stand down there: NAV PRIMARY at 942, OTHH's map, 2026-12-25.)
        Field("Vertical display", c => distances.Count > 0 && c.Colour == "white" && c.Y >= 940 && c.X is >= 300 and < 600 && c.Text.Any(char.IsLetter)
            && c.Text is not ("MSA" or "MORA" or "FL") && !cells.Any(a => IsRunwayUnderAirport(a, c, VerticalScales.IdentUnderName)));
        var scales = VerticalScales.Of(distances, altitudes, cells.Any(c => c.Text == "FL" && c.Colour == "white" && c.X < 90 && c.Y >= 810));
        // The safe altitude (MSA or MORA): in the display a line of its colour at its height, its name about 8.5 px over it wherever it
        // lies (y 792 on the stand at VCBI, 874 at OMDB, 905 on the arrival, live 2026-10-30), never a waypoint's; under the display, with
        // no line, its figure in its colour just above its name ("3" and "8"), or just under it low down. The line comes first and the
        // figure keeps to the name's colour: a runway's ident by the name ("22", white) or a constraint ("500", green) is no figure of its.
        // Above the display's range the name stands over its top edge, at whole pixels (y 768), its figure 51 px under it ("2" and "5",
        // the approach to OTHH, 2026-12-24).
        bool OverTop(DrawnCell c) => c.Y is >= 760 and < 770 && Untransformed(c);
        foreach (var name in cells.Where(c => !used.Contains(c) && c.Text is "MSA" or "MORA" && (c.Y >= 770 || OverTop(c))).ToList())
        {
            float under = OverTop(name) ? 55 : 40;
            used.Add(name);
            var line = scales == null ? null : (capture.Shapes ?? Array.Empty<DrawnShape>()).FirstOrDefault(s => s.Kind == "stroke" && s.X1 - s.X0 >= VerticalScales.MinLinePixels
                && s.Y1 - s.Y0 <= VerticalScales.MaxLineHeight && s.X0 <= name.X && s.X1 >= name.X && Math.Abs((s.Y0 + s.Y1) / 2 - name.Y) <= 20
                && A350Rgba.NameOf(s.Colour) == name.Colour);
            if (line != null)
            {
                o.Add($"{name.Text}: about {scales!.FeetAt((line.Y0 + line.Y1) / 2)} feet, {name.Colour}");
                continue;
            }
            var value = cells.Where(c => !used.Contains(c) && c.Colour == name.Colour && c.Text.Length > 0 && c.Text.All(char.IsDigit)
                && c.Y != name.Y && c.Y - name.Y >= -40 && c.Y - name.Y <= under && Math.Abs(c.X - name.X) <= 50).OrderBy(c => c.X).ToList();
            used.UnionWith(value);
            // The figure is in hundreds of feet: OMDB's MSA "38" under a 4500 to 6000 ft scale, "about 3800 feet" from its line on the
            // ground; VCBI's MORA "16" drawn as no line on a 15000 to 30000 ft one (plan 24's flight, 2026-11-03).
            o.Add(value.Count > 0 && int.TryParse(string.Concat(value.Select(c => c.Text)), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int hundreds)
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name.Text}: {hundreds * 100} feet, {value[0].Colour}")
                : $"{name.Text}, {name.Colour}");
        }
        // The same figure at its place under the display (y 990, from x 190) with no name drawn: seen in ROSE LS on the ILS 29 at Vienna
        // ("4" and "9", 2026-12-28; the screen shows "49" alone). It is said without naming which of the two altitudes it is.
        var bare = cells.Where(c => !used.Contains(c) && distances.Count > 0 && c.Colour == "magenta" && c.Text.Length == 1 && char.IsAsciiDigit(c.Text[0])
            && Math.Abs(c.Y - 990) <= 2 && c.X is >= 170 and <= 230 && Untransformed(c)).OrderBy(c => c.X).ToList();
        if (bare.Count is 2 or 3)
        {
            used.UnionWith(bare);
            int hundreds = int.Parse(string.Concat(bare.Select(c => c.Text)), System.Globalization.CultureInfo.InvariantCulture);
            o.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"MSA or MORA: {hundreds * 100} feet, {bare[0].Colour}"));
        }
        // A cell keeps neither its place in the draw order nor whether the clip hid it, so each is found again where it was drawn.
        int DrawnAt(DrawnCell c)
        {
            for (int i = 0; i < drawn.Count; i++)
                if (Math.Abs(drawn[i].X - c.X) < 0.5f && Math.Abs(drawn[i].Y - c.Y) < 0.5f && drawn[i].Text.Trim() == c.Text) return i;
            return -1;
        }
        // The vertical display's waypoints, each name beside its symbol, on the two scales. Its own texts are drawn after its range
        // labels: the range map's names drawn behind it, under the map, come before them (MCT and BASUR at FL300, MIN on the arrival, live
        // 2026-10-30). A text the clip hides is off the display (ODLAL past 40 NM on the arrival).
        int labels = distances.Select(DrawnAt).Where(i => i >= 0).DefaultIfEmpty(int.MaxValue).Min();
        if (scales != null)
        {
            bool Own(DrawnCell c) => DrawnAt(c) > labels;
            bool OnDisplay(DrawnCell c) => DrawnAt(c) is var i && i > labels && !drawn[i].Clipped;
            // A point named by digits alone ("460", the departure's first leg) is one by the symbol beside it.
            bool Point(DrawnCell c) => scales.HoldsName(c)
                || scales.InPlot(c) && c.Text.All(char.IsDigit) && A350NdMap.HasWaypointSymbol(c.X, c.Y, c.Colour, capture.Shapes, true);
            var points = new List<(float X, string Line)>();
            // The path's symbols with no name: the speed change, the decelerate point (its D is its symbol's) and the circled figures.
            foreach (var p in A350NdMap.VerticalDisplaySymbolsOf(capture.Shapes, VerticalScales.PlotTop, VerticalScales.PlotBottom)
                         .Where(p => p.X >= scales.StartX && p.X <= scales.EndX))
            {
                used.UnionWith(cells.Where(c => c.Text == "D" && c.Colour == p.Colour && Own(c) && Math.Abs(c.X - p.X) <= 3 && Math.Abs(c.Y - p.Y - 8) <= 3));
                points.Add((p.X, $"Vertical display: {p.Name}, {p.Colour}: {scales.NmAt(p.X)}, {scales.FeetAt(p.Y)} feet"));
            }
            foreach (var c in cells.Where(c => !used.Contains(c) && c.Text.Length > 0 && c.Text.All(char.IsDigit) && scales.InPlot(c) && OnDisplay(c)
                         && A350NdMap.IsCircledFigure(c.X, c.Y, c.Colour, capture.Shapes)).ToList())
            {
                used.Add(c);
                points.Add((c.X, $"Vertical display: {A350NdMap.CircledName(c.Text)}, {c.Colour}: {scales.NmAt(c.X + 1)}, {scales.FeetAt(c.Y - 8)} feet"));
            }
            var limits = scales.LimitsOf(capture.Shapes);
            foreach (var name in cells.Where(c => !used.Contains(c) && Point(c) && OnDisplay(c)).OrderBy(c => c.X).ToList())
            {
                used.Add(name);
                // The runway: the airport's name over the runway's ident at one x (VCBI over 22 on the stand), above its two white lines;
                // the ident named as the map's is (IsRunwayUnderAirport).
                if (name.Colour == "white" && cells.FirstOrDefault(c => !used.Contains(c) && c.Colour == "white"
                        && IsRunwayUnderAirport(name, c, VerticalScales.IdentUnderName) && Own(c)) is { } ident)
                {
                    used.Add(ident);
                    points.Add((name.X, $"Vertical display: {name.Text} runway {ident.Text}, {name.Colour}"
                        + (VerticalScales.RunwayAt(name, ident, capture.Shapes) is { } at ? $": {scales.NmAt(at.X)}, {scales.FeetAt(at.Y)} feet" : "")));
                    continue;
                }
                string shown = A350NdMap.TimeMarker.Match(name.Text) is { Success: true } marker ? "Time marker " + marker.Groups[1].Value : name.Text;
                points.Add((name.X, $"Vertical display: {shown}, {name.Colour}: {scales.NmAt(name.X - VerticalScales.NameRightOfSymbol)}, {scales.FeetAt(name.Y - VerticalScales.NameUnderSymbol)} feet"
                    + (limits.Remove(limits.Keys.FirstOrDefault(x => Math.Abs(x - name.X + VerticalScales.NameRightOfSymbol) <= 1, float.NaN), out var limit) ? "; " + limit : "")));
            }
            points.AddRange(limits.Select(l => (l.Key, $"Vertical display: constraint {l.Value}: {scales.NmAt(l.Key)}")));
            o.AddRange(points.OrderBy(p => p.X).Select(p => p.Line));
        }
        // The range map's names behind the vertical display, or behind the DIR TO panel in its place, are not on the screen (NameHidden).
        int cover = CoverOf(drawn);
        used.UnionWith(cells.Where(c => !used.Contains(c) && DrawnAt(c) is var i and >= 0 && NameHidden(drawn[i], i, cover)));
        // What the clip hides in the vertical display is not on the screen, so it is not spoken, as on the PFD; the map's own drawing of a
        // name still reads (ODLAL on the arrival, the plan's OMDB 12L).
        // The display's own names run on under its foot and its altitude labels over its top (MUXED at y 1004 and "20000" at 755 in the flight
        // to OTHH, "30000" at 744 in its emergency descent): those are the clipped ones drawn after its range labels.
        used.UnionWith(cells.Where(c => !used.Contains(c) && DrawnAt(c) is var i and >= 0 && drawn[i].Clipped
            && (c.Y is >= VerticalScales.PlotTop and < VerticalScales.PlotBottom || i > labels)));
        // The flight path's symbols with no name of their own (plan 24): what each is; the ND window says where.
        var path = A350NdMap.PathSymbolsOf(capture.Shapes);
        o.AddRange(path.Select(p => $"{p.Name}, {p.Colour}"));
        // The decelerate point's letter is its symbol's; its circle is white while the speed is selected.
        foreach (var d in cells.Where(c => c.Text == "D" && !used.Contains(c)).ToList())
        {
            if (path.Any(p => p.Name == "Decelerate point" && Math.Abs(p.X - d.X) <= 3 && Math.Abs(p.Y - d.Y + 8) <= 3)) used.Add(d);
            else if (A350NdMap.IsInCircle(d.X, d.Y, d.Colour, capture.Shapes))
            {
                used.Add(d);
                o.Add($"Decelerate point, {d.Colour}");
            }
        }
        // The selected heading, always with its name (fix round 1): the bug on ARC's compass, or the figure at the scale's end, taken here.
        if (A350NdMap.SelectedHeadingLine(capture, texts, trackSelected) is { } selected)
        {
            o.Add(selected);
            used.UnionWith(cells.Where(c => texts.Any(t => A350NdMap.IsSelectedHeadingFigure(t) && t.Text.Trim() == c.Text
                && Math.Abs(t.X - c.X) < 0.5f && Math.Abs(t.Y - c.Y) < 0.5f)));
        }
        if (!o.Any(l => l.StartsWith("LS course", StringComparison.Ordinal)) && A350NdMap.LsCourseLine(capture, texts) is { } lsCourse) o.Add(lsCourse);
        o.AddRange(trafficLines);
        // A flight plan point named by digits (the departure's leg ending at 1150 ft, "1150", EDDB 06R; plan v2-04 Tasks F3 and F3b): alone
        // its label reads as a bare value. The waypoint symbol drawn beside it (A350NdMap.HasWaypointSymbol) proves what it is, TO
        // waypoint or not, and it reads where it lies with its kind: "Waypoint 1150, green". The symbol is looked for at the place of the
        // part of the ND the label lies in: the vertical display's inside its plot while the display is drawn (scales read), else the
        // map's. A figure with no symbol there (a constraint, a ring's number, a pseudo waypoint's figure) reads as drawn, even when its
        // digits are a plan point's name; a name with a letter already says what it is. A runway's ident under its airport's on the map
        // reads with its kind too: "Runway 05" after "EDHI" (IsRunwayUnderAirport). A figure drawn in a circle of its colour (the
        // approach's small figures beside the flight path, on the map and in the vertical display; A350NdMap.IsCircledFigure) reads as
        // the flaps' point it is (A350NdMap.CircledName), on a line of its own: two of them in one row ("1" and "2" in the vertical
        // display) are two figures, never "1 2". A navaid's ident, its symbol beside it (A350NdMap.IsNavaid), says so and stands
        // alone too: a bare "MIN" (a station near Dubai) reads as a label, or as part of the name beside it.
        var alone = new HashSet<DrawnCell>();
        DrawnCell Named(DrawnCell c)
        {
            if (used.Contains(c)) return c;
            // The message boxes' lines, centered at whole pixels (x 404), the lower one at y 729 or, on the airport map, 942: a map name at the same height
            // is no part of them ("DB587, green; TCAS STBY, white", 2026-12-25).
            if (Math.Abs(c.X - 404.5f) <= 1 && A350NdMap.AtWholePixels(c.X, c.Y) && c.Text.Any(char.IsLetter) && c.Y is >= 640 and <= 731 or >= 860 and <= 943) alone.Add(c);
            if (VerticalScales.RunwayIdent.IsMatch(c.Text) && cells.Any(a => IsRunwayUnderAirport(a, c, MapIdentUnderAirport)))
                return c with { Text = "Runway " + c.Text };
            if (c.Text.Length > 0 && c.Text.All(char.IsDigit) && A350NdMap.IsCircledFigure(c.X, c.Y, c.Colour, capture.Shapes))
            {
                var named = c with { Text = A350NdMap.CircledName(c.Text) };
                alone.Add(named);
                return named;
            }
            // The map's cyan names are its navaids'. About one recording in twelve holds the ND's shapes away from its texts, so the symbol
            // proves nothing there: the ident then reads bare, but still alone. A lone letter with no symbol is a unit (the LDG block's M,
            // at 626.17,69.9 in v2_pfd_cpt_flight2_mach_selected) and stays beside its figure.
            bool station = A350NdMap.IsNavaid(c.Text, c.X, c.Y, c.Colour, capture.Shapes);
            if (c.Colour == "cyan" && !A350NdMap.AtWholePixels(c.X, c.Y) && (station || c.Text.Length >= 2 && c.Text.Any(char.IsLetter)))
            {
                var named = station ? c with { Text = "Navaid " + c.Text } : c;
                alone.Add(named);
                return named;
            }
            bool inVerticalDisplay = scales != null && c.Y is >= VerticalScales.PlotTop and < VerticalScales.PlotBottom;
            if (!c.Text.Any(char.IsDigit) || c.Text.Any(char.IsLetter)
                || !A350NdMap.HasWaypointSymbol(c.X, c.Y, c.Colour, capture.Shapes, inVerticalDisplay)) return c;
            var point = c with { Text = "Waypoint " + c.Text };   // alone too: it read "OMDB Waypoint 460" beside its runway, 2026-12-25
            alone.Add(point);
            return point;
        }
        var rest = cells.Select(Named).Where(c => !used.Contains(c)).ToList();
        // Rest's rows (12 px), a circled figure or a navaid alone in its own, beside its row's other texts in the order of their x.
        o.AddRange(rest.GroupBy(c => (Row: (int)MathF.Floor(c.Y / 12 + 0.5f), Alone: alone.Contains(c) ? c : null))
            .OrderBy(g => g.Key.Row).ThenBy(g => g.Min(c => c.X)).Select(g => Speak(g)));
        return o;
    }

    /// <summary>An airport's ident as the ND draws it over its runway's: four letters (EDDB, EDHI).</summary>
    private static readonly System.Text.RegularExpressions.Regex AirportIdent = new(@"^[A-Z]{4}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>How far under its airport's ident the map draws a runway's ident (EDDB over 06R, EDHI over 05: 13 pairs in the ND
    /// fixtures, each 0.0 px across and 18.0 px down); the vertical display draws it <see cref="VerticalScales.IdentUnderName"/> under
    /// (5 pairs, 0.0 and 20.0).</summary>
    private const float MapIdentUnderAirport = 18;

    /// <summary>Whether <paramref name="ident"/> is a runway's ident drawn exactly <paramref name="under"/> px under the airport's ident
    /// <paramref name="airport"/>, at its x: the one proof, on the map and in the vertical display, that a figure such as "05" names a
    /// runway. Within half a pixel: the measured pairs agree to within 0.01.</summary>
    private static bool IsRunwayUnderAirport(DrawnCell airport, DrawnCell ident, float under) =>
        AirportIdent.IsMatch(airport.Text) && VerticalScales.RunwayIdent.IsMatch(ident.Text)
        && Math.Abs(ident.X - airport.X) <= 0.5f && Math.Abs(ident.Y - airport.Y - under) <= 0.5f;

    /// <summary>Where the vertical display, or the DIR TO panel in its place, starts to cover the range map: under the messages' box (y 729 the
    /// last line). In the cockpit at OMDB, 2026-12-25, MIN (y 756), DB410 (795) and LOPAP (865) were not to be seen on ARC with either there; on
    /// ROSE, higher up, all three were.</summary>
    private const float CoveredTop = 745;

    /// <summary>The place in the draw's order of what covers the map's lower part: the vertical display's first range label or the DIR TO
    /// panel's; -1 with neither drawn.</summary>
    internal static int CoverOf(IReadOnlyList<DrawnText> drawn)
    {
        for (int i = 0; i < drawn.Count; i++)
            if (drawn[i].Text.Trim() == "DIRECT TO" || IsVerticalRangeLabel(drawn[i].Text.Trim(), drawn[i].ColourName, drawn[i].Y)) return i;
        return -1;
    }

    /// <summary>A name that is not on the screen because of what stands at <paramref name="cover"/>: a map's name drawn over by it (drawn
    /// before it, at fractional pixels as the map places its names, a flaps' point's figure too), or the vertical display's own name beyond
    /// its plot, drawn after it and cut away (OMDB, 2026-12-25: DB586, the point after the last one shown, at 808,646 on every range; it read
    /// as a place on the map).</summary>
    internal static bool NameHidden(DrawnText t, int at, int cover) => cover >= 0 && !A350NdMap.AtWholePixels(t.X, t.Y)
        && (t.Text.Any(char.IsLetter) || at < cover && t.Text.Trim() is { Length: 1 } figure && char.IsDigit(figure[0]))
        && (at < cover ? t.Y >= CoveredTop : t.Clipped);   // to the screen's foot: QTR829's name at y 1006 was not to be seen either

    /// <summary>A traffic of the range map that is not on the screen because the vertical display, or the DIR TO panel in its place, was drawn
    /// over it: its figure and its symbol both lie under <see cref="CoveredTop"/>. In the cockpit off Doha, 2026-12-26, QTR829 (its figure at
    /// 747,1045, 5 o'clock, 10 NM) was not to be seen on ARC; the traffic ahead of the aircraft was.</summary>
    internal static bool TrafficHidden(IReadOnlyList<DrawnText> drawn, DrawnText figure)
    {
        int cover = CoverOf(drawn);
        if (cover < 0 || Math.Min(figure.Y, A350NdMap.TrafficSymbolY(figure)) < CoveredTop) return false;
        for (int i = 0; i < cover; i++) if (ReferenceEquals(drawn[i], figure)) return true;
        return false;
    }

    /// <summary>The vertical display's two scales, read from their labels (live 2026-10-30, 40 NM: "0" to "40" at x 175 to 707; "0" to "15000" at y 971
    /// to 784, the tick about 10 px above its label's y). <see cref="StartX"/> and <see cref="EndX"/> are the first and last range labels'. In PLAN
    /// the display's middle is the waypoint the map is centered on and its scale runs both ways, "80 40 0 40 80", the plan before that waypoint
    /// on the left (OTHH's arrival from the stand at OMDB, 2026-12-25).</summary>
    private sealed record VerticalScales(float ZeroX, float PixelsPerNm, float ZeroTickY, float PixelsPerFoot, float StartX, float EndX)
    {
        /// <summary>The plan's altitude constraints by the x of their triangles, 18.9 px square strokes: one pointing up has its tip at the
        /// altitude to be at or above, one pointing down at the altitude to be at or below, 3.35 px inside the stroke's box, to within 0.01 px
        /// (OTHH's arrival, 2026-12-25: 6000 at MISOX, 2500 and 3500 at MUXED, both tips on 2500 at HH811). A box does not say which way its
        /// triangle points, but only its tip lies on a round altitude: hundreds of feet, or tens ("460").</summary>
        public Dictionary<float, string> LimitsOf(IReadOnlyList<DrawnShape>? shapes)
        {
            const float TipInside = 3.354f;
            var found = new List<(float X, bool Above, int Feet, string Colour)>();
            foreach (var s in shapes ?? Array.Empty<DrawnShape>())
            {
                float x = (s.X0 + s.X1) / 2;
                if (s.Kind != "stroke" || s.Image != 0 || Math.Abs(s.X1 - s.X0 - 18.85f) > 0.15f || Math.Abs(s.Y1 - s.Y0 - 18.85f) > 0.15f
                    || x < StartX || x > EndX || s.Y0 < PlotTop - 30) continue;
                double up = Feet(s.Y0 + TipInside), down = Feet(s.Y1 - TipInside);
                double near = Math.Max(2, 0.02 / PixelsPerFoot);
                bool On(double feet, int step) => feet > 0 && Math.Abs(feet - Math.Round(feet / step) * step) <= near;
                bool? above = On(up, 100) != On(down, 100) ? On(up, 100) : On(up, 100) || On(up, 10) == On(down, 10) ? null : On(up, 10);
                if (above is not { } points || (points ? s.Y0 + TipInside : s.Y1 - TipInside) > PlotBottom) continue;   // a tip under the display's foot is not on the screen
                found.Add((x, points, (int)Math.Round((points ? up : down) / 10) * 10, A350Rgba.NameOf(s.Colour)));
            }
            static string N(int feet) => feet.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return found.Distinct().GroupBy(l => MathF.Round(l.X)).ToDictionary(g => g.First().X, g =>
            {
                var low = g.Where(l => l.Above).ToList();
                var high = g.Where(l => !l.Above).ToList();
                if (low.Count == 1 && high.Count == 1 && low[0].Colour == high[0].Colour)
                    return (low[0].Feet == high[0].Feet ? $"at {N(low[0].Feet)}" : $"between {N(low[0].Feet)} and {N(high[0].Feet)}") + $" feet, {low[0].Colour}";
                return string.Join("; ", g.Select(l => $"at or {(l.Above ? "above" : "below")} {N(l.Feet)} feet, {l.Colour}"));
            });
        }

        private double Feet(float y) => (ZeroTickY - y) / PixelsPerFoot;

        internal const float NameRightOfSymbol = 7, NameUnderSymbol = 16, MinLinePixels = 100, IdentUnderName = 20;

        /// <summary>A line is a level stroke: every MSA line drawn is 4 px tall, and a step drawn as one path is no level.</summary>
        internal const float MaxLineHeight = 6;
        internal const float PlotTop = 800, PlotBottom = 1000;
        private const float TickOverLabel = 10;

        /// <summary>A runway's ident under the airport's name: "22", "12L".</summary>
        internal static readonly System.Text.RegularExpressions.Regex RunwayIdent = new(@"^\d{2}[LCR]?$", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>An altitude label under sea level: "-1000". A traffic's "-02" has two digits.</summary>
        internal static readonly System.Text.RegularExpressions.Regex BelowSeaLevel = new(@"^-\d{3,}$", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>The runway under its label: the left end of its two white lines and their middle, the field's height (live on the
        /// stand at VCBI, 2026-10-28: the name 10.5 px right of their left end, the ident 8.5 px over the upper line, the lines 10 px
        /// apart; the same over OMDB 12L on the arrival); null without both lines (no shapes recorded): one alone, or one stroked twice
        /// as the draw strokes some lines, lies 5 px off the field's height, about 400 ft at 40 NM.</summary>
        public static (float X, float Y)? RunwayAt(DrawnCell name, DrawnCell ident, IReadOnlyList<DrawnShape>? shapes)
        {
            const float LeftOfName = 10.5f, LinesApart = 10;
            var lines = (shapes ?? Array.Empty<DrawnShape>()).Where(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "white" && s.Y1 - s.Y0 <= 4
                && Math.Abs(name.X - s.X0 - LeftOfName) <= 3 && s.Y0 - ident.Y is >= 4 and <= 24).ToList();
            if (lines.Count < 2 || Math.Abs(lines.Max(s => s.Y0) - lines.Min(s => s.Y0) - LinesApart) > 3) return null;
            return (lines.Min(s => s.X0), (lines.Min(s => s.Y0) + lines.Max(s => s.Y1)) / 2);
        }

        /// <summary>A scale label as a number another program wrote (CORE-17): the A350 draws "2.5" and "7.5" whatever the PC's culture.</summary>
        private static double? Value(DrawnCell c, double scale) =>
            MSFSBlindAssist.Utils.NumberParsing.TryParseExternal(c.Text, out double v) ? v * scale : null;

        public static VerticalScales? Of(IReadOnlyList<DrawnCell> distances, IReadOnlyList<DrawnCell> altitudes, bool flightLevels)
        {
            if (distances.Count < 2 || altitudes.Count < 2) return null;
            // PLAN's scale, both ways from the "0" in its middle: measured from there on.
            var middle = distances.FirstOrDefault(d => d.Text == "0");
            var (d0, d1) = (middle != null && middle != distances[^1] ? middle : distances[0], distances[^1]);
            var (a1, a0) = (altitudes[0], altitudes[^1]);   // top down: the highest first
            double feet = flightLevels ? 100 : 1;
            if (Value(d0, 1) is not { } nm0 || Value(d1, 1) is not { } nm1 || Value(a0, feet) is not { } ft0 || Value(a1, feet) is not { } ft1 || nm1 <= nm0 || ft1 <= ft0)
                return null;
            // The plot runs from x 175 to 705 with a label at each quarter, 440 its middle (the map's own center waypoint in PLAN); the
            // labels stand 0 to 3 px right of their places (175, 309, 442, 575, 707).
            static float Place(float x)
            {
                float quarter = 175 + 132.5f * MathF.Round((x - 175) / 132.5f);
                return Math.Abs(x - quarter) <= 3 ? quarter : x;
            }
            float left = Place(distances[0].X), right = Place(d1.X), zeroAt = Place(d0.X);
            float perNm = (float)((right - zeroAt) / (nm1 - nm0)), perFoot = (float)((a0.Y - a1.Y) / (ft1 - ft0));
            return new VerticalScales(zeroAt - (float)(nm0 * perNm), perNm, a0.Y - TickOverLabel + (float)(ft0 * perFoot), perFoot, left, right);
        }

        /// <summary>A waypoint's or a pseudo waypoint's name inside the plot, its symbol within the range. A lone letter is a mark of its
        /// own, as on the range map (a magenta D in its circle on the arrival's path); a runway's ident reads with the airport's name over
        /// it; red and amber are the ND's flags.</summary>
        public bool HoldsName(DrawnCell c) => InPlot(c) && c.Colour is not ("red" or "amber") && !c.Text.Contains(' ') && !RunwayIdent.IsMatch(c.Text)
            && (c.Text.Length > 1 && c.Text.Any(char.IsLetter) || A350NdMap.TimeMarker.IsMatch(c.Text));

        /// <summary>Whether a text's symbol lies inside the plot and the range.</summary>
        public bool InPlot(DrawnCell c) => c.Y is >= PlotTop and < PlotBottom && c.X >= StartX && c.X - NameRightOfSymbol <= EndX;

        public string NmAt(float x)
        {
            double from = (x - ZeroX) / PixelsPerNm, nm = StartX < ZeroX ? Math.Abs(from) : Math.Max(0, from);
            string said = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(nm >= 10 ? Math.Round(nm) : Math.Round(nm, 1)):0.#} NM");
            return StartX >= ZeroX ? said : said == "0 NM" ? "at the map's center" : $"{said} {(from < 0 ? "before" : "after")} the map's center";
        }

        public string FeetAt(float y) =>
            ((int)(Math.Round((ZeroTickY - y) / PixelsPerFoot / 100) * 100)).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>How far, in pixels, a text may start from a BTV row's label and still be one the row was drawn over (the prompt and
    /// the EXIT row both start at the block's left edge, own x 31; a row's next word starts 65 px on).</summary>
    private const float DrawnOverReach = 2;

    /// <summary>A row of the ND's BTV block by name, from its words as drawn: "RWY 12L - 3900 M - WET-5", "EXIT M9 2087 M" (and
    /// "TOO SHORT" when the stop line is past it), "ROT 63 ''", "TURNAROUND 152 ' / 169 '" (minutes, after MAX and after IDLE
    /// reverse: the manual's page 66).</summary>
    internal static string BtvRow(string name, IReadOnlyList<string> words, string colour)
    {
        var w = words.Skip(1).Where(t => t != "-").ToList();
        return name switch
        {
            "RWY" when w.Count >= 4 => $"Landing runway: {w[0]}, {w[1]} {w[2]}, {string.Join(" ", w.Skip(3))}, {colour}",
            "EXIT" when w.Count >= 2 && w[0].All(char.IsDigit) => $"BTV exit: {w[0]} {w[1]}" + (w.Count > 2 ? $", {string.Join(" ", w.Skip(2))}" : "") + $", {colour}",
            "EXIT" when w.Count >= 3 => $"BTV exit: {w[0]}, {w[1]} {w[2]}" + (w.Count > 3 ? $", {string.Join(" ", w.Skip(3))}" : "") + $", {colour}",
            "ROT" when w.Count >= 1 => $"Runway occupancy: {w[0]} seconds, {colour}",
            "TURNAROUND" when w.Count >= 3 && w.Where(t => t.Any(char.IsDigit)).ToList() is { Count: 2 } t => $"Turnaround: {t[0]} minutes with max reverse, {t[1]} minutes with idle reverse, {colour}",
            _ => $"{string.Join(" ", words)}, {colour}",
        };
    }

    /// <summary>The FCU display (plan v2-04, 2.0.0's draw): its four windows, each found by the label the FCU draws over it, the two
    /// baros and both EFIS control panels' legends. <see cref="ReadFcu(A350DrawCapture, Func{string, string?}?)"/> with no key state.</summary>
    public static IReadOnlyList<string> ReadFcu(A350DrawCapture capture) => ReadFcu(capture, null);

    /// <summary>
    /// The FCU display as 2.0.0 draws it (captures of 2026-12-19, its own coordinates): the window labels on two rows (SPD or MACH,
    /// HDG or TRK with TRUE beside it; ALT, V/S or FPA), each window's value on the row under its labels; the two EFIS control panels'
    /// legends (the captain's two rows first: CSTR WPT VORD NDB ARPT, then the VOR 1 glyph, WX TERR TRAF and the VOR 2 glyph); under
    /// them each side's baro. A window is found by its label, not by a fixed place. The legends are drawn alike whatever a key's state
    /// (only the bearing pointer keys and TRAF change shape): a key's state comes from <paramref name="efisKeyState"/>, its panel row
    /// read from its variables (key "EFIS_TSK_1_LEFT"; null unread), never from the draw.
    /// </summary>
    public static IReadOnlyList<string> ReadFcu(A350DrawCapture capture, Func<string, string?>? efisKeyState)
    {
        var cells = Cells(capture.Texts);
        var used = new HashSet<DrawnCell>();
        var o = new List<string>();
        DrawnCell? Label(params string[] names)
        {
            var label = cells.FirstOrDefault(c => !used.Contains(c) && names.Contains(c.Text));
            if (label != null) used.Add(label);
            return label;
        }
        var speedLabel = Label("SPD", "MACH");
        var headingLabel = Label("HDG", "TRK");
        var trueLabel = Label("TRUE");
        var altitudeLabel = Label("ALT");
        var verticalLabel = Label("V/S", "FPA");
        var legendRows = FcuLegendRows(cells);
        float legendTop = legendRows.Count > 0 ? legendRows[0][0].Y : float.MaxValue;

        // The speed and heading windows: the row under SPD/HDG, split halfway between the two labels. The margin is thin: with MACH
        // (x 15) and HDG (x 258) the split falls at x 136.5, 8 px right of the speed figures' right edge (x 128); with SPD (x 83) at 170.5.
        // The heading value (x 349) is far to the right of either.
        if (speedLabel != null && headingLabel != null)
        {
            float top = Math.Max(speedLabel.Y, headingLabel.Y), bottom = altitudeLabel?.Y ?? verticalLabel?.Y ?? legendTop;
            float split = (speedLabel.X + headingLabel.X) / 2;
            var row = cells.Where(c => !used.Contains(c) && c.Y > top && c.Y < bottom).ToList();
            var speed = row.Where(c => c.X < split).ToList();
            var heading = row.Where(c => c.X >= split).ToList();
            used.UnionWith(row);
            if (speed.Count > 0)
                o.Add(speedLabel.Text == "MACH" ? $"Mach: {FcuMach(speed)}, {speed[0].Colour}" : $"Speed: {FcuSpeed(speed)}, {speed[0].Colour}");
            if (heading.Count > 0)
            {
                // A selected heading's degree sign is a small circle at the value's top right (plan 24: in every frame with HDG selected,
                // in none while dashed; 2.0.0 at x 347 to 357, y 46 to 56 beside the value's right edge at x 349).
                var value = heading.OrderBy(c => c.X).Last();
                bool degreeSign = capture.Shapes?.Any(s => s.Kind == "stroke" && s.Image == 0 && s.X0 >= value.X - 6 && s.X1 <= value.X + 16
                    && s.Y0 > headingLabel.Y && s.Y1 < value.Y && s.X1 - s.X0 is > 6 and < 18 && s.Y1 - s.Y0 is > 6 and < 18) == true;
                string shown = FcuWindow(heading);
                if (shown != "Dashes") shown += (degreeSign ? " degrees" : "") + (trueLabel != null ? " true" : "");
                o.Add($"{(headingLabel.Text == "TRK" ? "Track" : "Heading")}: {shown}, {heading[0].Colour}");
            }
        }
        // The altitude and vertical windows: the row under ALT and V/S (or FPA), above the legends. The altitude is its five digits.
        if (altitudeLabel != null)
        {
            float top = Math.Max(altitudeLabel.Y, verticalLabel?.Y ?? altitudeLabel.Y);
            var row = cells.Where(c => !used.Contains(c) && c.Y > top && c.Y < legendTop).ToList();
            var altitude = row.Where(c => c.Text.Length >= 4 && c.Text.All(char.IsDigit)).OrderBy(c => c.X).Take(1).ToList();
            var vertical = row.Except(altitude).ToList();
            used.UnionWith(row);
            if (altitude.Count > 0)
                o.Add($"Altitude: {FcuAltitude(altitude[0].Text)}, {altitude[0].Colour}");
            if (vertical.Count > 0)
                o.Add(verticalLabel?.Text == "FPA" ? $"Flight path angle: {FcuFlightPathAngle(vertical)}, {vertical[0].Colour}"
                    : $"Vertical speed: {(FcuWindow(vertical) is var vs && vs == "Dashes" ? vs : FcuVerticalSpeed(string.Concat(vertical.OrderBy(c => c.X).Select(c => c.Text))))}, {vertical[0].Colour}");
        }
        // Each side's baro under the legends (or under the windows with none drawn): the captain's left of x 200.
        float baroTop = legendRows.Count > 0 ? legendRows[^1][0].Y : cells.Where(used.Contains).Select(c => c.Y).DefaultIfEmpty(0).Max();
        foreach (var (label, left) in new[] { ("Captain baro", true), ("First officer baro", false) })
        {
            var baro = cells.Where(c => !used.Contains(c) && c.Y > baroTop && (c.X < FcuBaroSplitX) == left).OrderBy(c => c.Y).ToList();
            if (baro.Count == 0) continue;
            used.UnionWith(baro);
            o.Add(A350Pfd.UnansweredBaro(baro.Select(c => c.Text)) ? $"{label}: not available"
                : $"{label}: " + string.Join(" ", baro.Select(c => c.Text)) + ", " + baro[^1].Colour);
        }
        for (int side = 0; side * 2 + 1 < legendRows.Count && side < 2; side++)
        {
            var keys = new List<string>();
            for (int row = 0; row < 2; row++)
            {
                var legends = legendRows[side * 2 + row];
                used.UnionWith(legends);
                for (int i = 0; i < legends.Count; i++)
                {
                    int n = i + 1;
                    // A bearing pointer key off draws its pointer's symbol (a glyph string of the FCU's font, "abca", "adee"), on its
                    // navaid ("VOR1"); the TRAF key shows TRAF or ID. A symbol is named by its key, as the panel's rows name it ("VOR 1",
                    // the owner 2026-12-20, check 26: no "symbol" after it).
                    string name = legends[i].Text.All(char.IsLower) ? (n == 1 ? "VOR 1" : n == legends.Count ? "VOR 2" : $"key {n} symbol") : legends[i].Text;
                    string? state = efisKeyState?.Invoke($"EFIS_{(row == 0 ? "TSK" : "BSK")}_{n}_{(side == 0 ? "LEFT" : "RIGHT")}");
                    // A legend that already is its state (the pointer key on VOR drawing "VOR1", its row "VOR") is said once.
                    keys.Add(state == null || FcuLegendIsState(legends[i].Text, state) ? name : $"{name} {state}");
                }
            }
            o.Add($"{(side == 0 ? "Captain" : "First officer")} EFIS: {string.Join(", ", keys)}, {legendRows[side * 2][0].Colour}");
        }
        o.AddRange(Rest(cells, used));
        return o;
    }

    /// <summary>Whether a drawn legend says its key's state already: the state's word and the receiver's number ("VOR1" for "VOR").</summary>
    private static bool FcuLegendIsState(string legend, string state) =>
        state.Length > 0 && state.All(char.IsLetter) && legend.StartsWith(state, StringComparison.OrdinalIgnoreCase) && legend[state.Length..].All(char.IsDigit);

    /// <summary>Where the FCU display's two baros part: the captain's left of it (2.0.0's QNH at x 19 and 219).</summary>
    private const float FcuBaroSplitX = 200;

    /// <summary>The EFIS control panels' legend words on the FCU display.</summary>
    private static readonly HashSet<string> FcuLegendWords = new(StringComparer.Ordinal) { "CSTR", "WPT", "VORD", "NDB", "ARPT", "WX", "TERR", "TRAF" };

    /// <summary>The FCU display's legend rows, top to bottom, each left to right: a row holding a legend word, every text on it (the
    /// bearing pointer keys' symbols or navaids, TRAF's ID).</summary>
    private static List<List<DrawnCell>> FcuLegendRows(List<DrawnCell> cells)
    {
        var tops = new List<float>();
        foreach (var word in cells.Where(c => FcuLegendWords.Contains(c.Text)).OrderBy(c => c.Y))
            if (tops.Count == 0 || word.Y - tops[^1] > 4) tops.Add(word.Y);
        return tops.Select(y => cells.Where(c => Math.Abs(c.Y - y) <= 4).OrderBy(c => c.X).ToList()).ToList();
    }

    /// <summary>A window's texts as drawn, left to right, or "Dashes" for a dashed window: the drawn display shows no managed dot to
    /// read, so it keeps "Dashes", where the window lines say "Managed" (the owner, 2026-11-25).</summary>
    private static string FcuWindow(IEnumerable<DrawnCell> cells)
    {
        string drawn = string.Join(" ", cells.OrderBy(c => c.X).Select(c => c.Text));
        return drawn.Trim().Trim('-').Length == 0 ? "Dashes" : drawn;
    }

    /// <summary>The speed window: its figures, then "knots" for KT (drawn at the figures' own place), as the FCU window lines say it
    /// (A350FcuWindows).</summary>
    private static string FcuSpeed(List<DrawnCell> cells)
    {
        if (FcuWindow(cells) == "Dashes") return "Dashes";
        string figures = string.Join(" ", cells.Where(c => c.Text != "KT").OrderBy(c => c.X).Select(c => c.Text));
        return cells.Any(c => c.Text == "KT") ? figures + " knots" : figures;
    }

    /// <summary>The Mach window: three figures ("038") and its point drawn apart, after the first figure: "0.38".</summary>
    private static string FcuMach(List<DrawnCell> cells)
    {
        var figures = cells.FirstOrDefault(c => c.Text.Length > 1 && c.Text.All(char.IsDigit));
        if (figures == null) return FcuWindow(cells);
        return cells.Any(c => c.Text == ".") ? figures.Text[..1] + "." + figures.Text[1..] : figures.Text;
    }

    /// <summary>The FPA window: its figures and its point drawn apart, before the last figure ("-30" and "." for -3.0).</summary>
    private static string FcuFlightPathAngle(List<DrawnCell> cells)
    {
        var figures = cells.FirstOrDefault(c => c.Text.Any(char.IsDigit));
        if (figures == null) return FcuWindow(cells);
        return cells.Any(c => c.Text == ".") && figures.Text.Length > 1 ? figures.Text[..^1] + "." + figures.Text[^1] : figures.Text;
    }

    /// <summary>A gauge's draw holding its background alone, as 2.0.0 draws a dark gauge: no text, frame or element, and only
    /// whole-gauge fills that are black or clear (the HUD not fitted: one black fill; the ISIS after its MODE key: one clear fill).</summary>
    public static bool DrewBackgroundOnly(A350DrawCapture c) =>
        c.Texts.All(t => string.IsNullOrWhiteSpace(t.Text)) && c.Frames.Count == 0 && c.Elements.Count == 0 && c.Shapes is { Count: > 0 } shapes
        && shapes.All(s => s.Kind == "fill" && s.Image == 0 && s.X0 <= 0 && s.Y0 <= 0
            && s.Colour is { } colour && (colour.A == 0 || colour.R == 0 && colour.G == 0 && colour.B == 0));

    /// <summary>A gauge's draw closed by an opaque black overlay, as 2.0.0 dims and darkens a gauge: every gauge ends its draw with one
    /// fill over the whole gauge, black, its alpha 1 less the brightness (measured live 2026-12-19: RMP 1's BRT/OFF knob at 0 closes with
    /// alpha 1 over all its texts; the FCU display's knob at its 5 % stop with 0.95; lit, alpha 0). Dark is alpha <see cref="DarkOverlayAlpha"/>
    /// and above; a dimmer overlay is a dim screen that reads normally.</summary>
    /// <remarks>A closing fill needs something under it (more than one shape): a draw of one whole-gauge black fill alone is the
    /// background alone (<see cref="DrewBackgroundOnly"/>: the stowed HUD, the BAT display at position 2), dark by that rule.</remarks>
    public static bool DrewDarkOverlay(A350DrawCapture c) =>
        c.Shapes is { Count: > 1 } shapes && shapes[^1] is { Kind: "fill", Image: 0 } last && last.X0 <= 0 && last.Y0 <= 0
        && last.X1 >= shapes[0].X1 && last.Y1 >= shapes[0].Y1   // the whole gauge: as far as its opening background fill
        && last.Colour is { } colour && colour.R == 0 && colour.G == 0 && colour.B == 0 && colour.A >= DarkOverlayAlpha;

    /// <summary>The closing overlay's alpha from which a gauge is dark (1, less a rounding margin).</summary>
    public const float DarkOverlayAlpha = 0.995f;

    /// <summary>The FCU's altitude window as a number: it draws five digits ("00100").</summary>
    private static string FcuAltitude(string drawn) =>
        drawn.Length > 0 && drawn.All(char.IsDigit) ? (drawn.TrimStart('0') is { Length: > 0 } t ? t : "0") : drawn;

    /// <summary>The FCU's V/S window as a number, signed as the FCU windows say it: it draws the hundreds' zeros small, as
    /// "oo" ("+12oo" for +1200); dashes and an FPA read as drawn.</summary>
    private static string FcuVerticalSpeed(string drawn)
    {
        var t = drawn.EndsWith("oo", StringComparison.Ordinal) ? drawn[..^2] + "00" : drawn;
        return int.TryParse(t, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int fpm)
            ? fpm.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture) : drawn;
    }

    /// <summary>An RMP's screen, page by page (<see cref="A350RmpPage"/>).</summary>
    public static IReadOnlyList<string> ReadRmp(A350DrawCapture capture) => A350RmpPage.Read(capture).Select(l => l.Spoken).ToList();

    /// <summary>The HUD: the FMA's columns in its top rows, each scale's numbers the clip leaves, the values by name; the altitude drum's
    /// digits are no reading; the rest reads as rows. On 2.0.0 (plan v2-04, the combiner deployed on the stand, 2026-12-19) its speed,
    /// altitude, selected altitude, heading, bank, QNH, ground speed and FMA are proven against the sim; the symbols only flight draws (the
    /// flight path vector, the guidance cue, the tape's sprites, the approach's) keep their 1.2.8 places and are unproven until a flight's
    /// capture. Stowed (<c>INI_HUD_LEFT_STATE</c> 0) it draws one black fill, and its panel reads dark.</summary>
    public static IReadOnlyList<string> ReadHud(A350DrawCapture capture)
    {
        var cells = capture.Texts.Where(t => !t.Clipped && !string.IsNullOrWhiteSpace(t.Text)).Select(t => new DrawnCell(t.Text.Trim(), t.ColourName, t.X, t.Y)).ToList();
        if (cells.Count == 0) return new[] { "HUD: blank" };
        var o = new List<string>();
        var used = new HashSet<DrawnCell>();
        void Column(string name, float x0, float x1)
        {
            var column = cells.Where(c => !used.Contains(c) && c.Y < HudFmaBottom && c.X >= x0 && c.X < x1).OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
            if (column.Count == 0) return;
            used.UnionWith(column);
            // The font's small capitals are lowercase letters ("ap1" for AP1): read as capitals, as the PFD's.
            var rows = column.GroupBy(c => (int)Math.Round(c.Y / 10)).Select(g => string.Join(" ", g.Select(c => c.Text.ToUpperInvariant())));
            o.Add($"FMA {name}: {string.Join("; ", rows)}, {column[0].Colour}");
        }
        void Take(IEnumerable<DrawnText> labels) =>
            used.UnionWith(cells.Where(c => labels.Any(t => t.Text.Trim() == c.Text && t.X == c.X && t.Y == c.Y)));
        // What turns with the bank first, as it can fall in any column. The pitch ladder's labels, each drawn twice, either side of the
        // boresight, and one of a pair cut off by the clip: its scale, top to bottom, as drawn.
        var ladder = capture.Texts.Where(IsHudLadderLabel).ToList();
        Take(ladder);
        string? pitchScale = ladder.Count == 0 ? null
            : $"Pitch scale: {string.Join(", ", ladder.OrderBy(t => t.LocalY).Select(t => t.Text.Trim()).Distinct())}, {ladder[0].ColourName}";
        // The horizon's heading labels: unturned (their local place) they stand on one row, 640 px apart, one after the other. The heading
        // reads off that row at the boresight, the bank is the row's turn, or the ladder's where one label alone is left of the row.
        List<string>? horizonLines = null;
        double? bank = null;
        if (HudHorizon(capture.Texts, ladder) is { } horizon)
        {
            Take(horizon);
            var near = horizon.OrderBy(t => Math.Abs(t.LocalX - HudBoresightX)).First();
            int degrees = (int)Math.Round(HeadingLabel(near) * 10 + (HudBoresightX - near.LocalX) / HudHeadingPxPerDegree, MidpointRounding.AwayFromZero);
            var ends = horizon.Count > 1 ? (horizon[0], horizon[^1])
                : ladder.SelectMany(a => ladder.Where(b => b.LocalX > a.LocalX && Math.Abs(b.LocalY - a.LocalY) < 0.5f).Select(b => (a, b))).FirstOrDefault();
            horizonLines = new List<string> { string.Create(CultureInfo.InvariantCulture, $"Heading: {(degrees % 360 + 360) % 360:000}, {near.ColourName}") };
            // The FCU's heading or track, a figure over the labels' row while it is off the glass: it turns with the horizon, so on the
            // glass it can stand among the FMA's columns or beside the selected altitude. Named as the PFD names it, by the FMA.
            if (capture.Texts.FirstOrDefault(t => !t.Clipped && t.Text.Trim() is { Length: 3 } s && s.All(char.IsDigit)
                    && Math.Abs(t.LocalY - near.LocalY + HudTargetOverHeadingRow) <= 2) is { } target)
            {
                Take(new[] { target });
                string name = cells.Any(c => c.Y < HudFmaBottom && c.Text is "TRACK" or "FPA") ? "Selected track" : "Selected heading";
                horizonLines.Add($"{name}: {target.Text.Trim()}, {target.ColourName}");
            }
            if (ends is ({ } first, { } last))
            {
                double turn = Math.Atan2(last.Y - first.Y, last.X - first.X) - Math.Atan2(last.LocalY - first.LocalY, last.LocalX - first.LocalX);
                bank = turn * 180 / Math.PI;
                horizonLines.AddRange(A350Pfd.Attitude(0, turn * 180 / Math.PI).Where(l => l.StartsWith("Bank", StringComparison.Ordinal)));
            }
            horizonLines.Add($"Heading scale: {string.Join(", ", horizon.Select(t => t.Text.Trim()))}, {horizon[0].ColourName}");
        }
        // The minimum, on the FMA's third row: its reference (x 991) stands under the lateral column, its value (x 1177) under the engagement's.
        string? minimum = null;
        if (cells.FirstOrDefault(c => c.Y < HudFmaBottom && c.Text is "BARO" or "RADIO") is { } reference
            && cells.Where(c => Math.Abs(c.Y - reference.Y) <= 2 && c.X > reference.X && c.Text.All(char.IsDigit)).OrderBy(c => c.X).FirstOrDefault() is { } minimumValue)
        {
            used.Add(reference);
            used.Add(minimumValue);
            minimum = $"Minimum: {reference.Text} {minimumValue.Text}, {minimumValue.Colour}";
        }
        Column("autothrust", 0, 520);
        // (LAND, FLARE and ROLL OUT stand at 746, between the two columns' middles, 623 and 870: said as the PFD's own, lateral.)
        Column("vertical", 520, 740);
        Column("lateral", 740, 1000);
        Column("approach", 1000, 1150);   // APPR1, LAND3 over SINGLE (x 1082): the PFD's own column
        Column("engagement", 1150, float.MaxValue);
        if (minimum != null) o.Add(minimum);
        void Named(string name, Func<DrawnCell, bool> which, string separator = " ", bool once = false)
        {
            var found = cells.Where(c => !used.Contains(c) && which(c)).OrderBy(c => c.X).ToList();
            if (found.Count == 0) return;
            used.UnionWith(found);
            var words = found.Select(c => c.Text);
            o.Add($"{name}: {string.Join(separator, once ? words.Distinct() : words)}, {found[0].Colour}");
        }
        foreach (var gs in cells.Where(c => !used.Contains(c) && c.Text.StartsWith("GS ", StringComparison.Ordinal)).ToList())
        {
            used.Add(gs);
            o.Add($"Ground speed: {gs.Text[3..]}, {gs.Colour}");
        }
        bool Digits(DrawnCell c) => c.Text.Length > 0 && c.Text.All(char.IsDigit);
        // The speed tape's labels (x 189) read off at its window; on the stand it rests on its 30 kt floor, as the PFD's.
        var speedLabels = cells.Where(c => !used.Contains(c) && Math.Abs(c.X - HudSpeedLabelX) <= 2 && Digits(c) && c.Colour != "black").ToList();
        if (speedLabels.OrderBy(c => Math.Abs(c.Y - HudSpeedWindowY)).FirstOrDefault() is { } speed)
        {
            double knots = Math.Round(int.Parse(speed.Text, CultureInfo.InvariantCulture) + (speed.Y - HudSpeedWindowY) / HudSpeedPxPerKnot, MidpointRounding.AwayFromZero);
            o.Add(knots <= 30 ? $"Speed: 30 knots or less, {speed.Colour}" : string.Create(CultureInfo.InvariantCulture, $"Speed: {knots:0} knots, {speed.Colour}"));
        }
        // The speed target off the tape's scale: its number black on a filled box, said in the box's colour, above the tape (y 410) when
        // faster than the scale shows, under it (y 893) when slower (VAPP 123 at 210 kt on the approach, 2026-11-03). Black alone: a figure
        // of the scale, 4 px beside it and green, passes both places as it moves (62 of 258 recordings: "Speed target: 180" beside the 136).
        foreach (var target in cells.Where(c => !used.Contains(c) && c.Colour == "black" && Math.Abs(c.X - 193) <= 2
                     && (Math.Abs(c.Y - 410) <= 8 || Math.Abs(c.Y - 893) <= 8) && Digits(c)).ToList())
        {
            used.Add(target);
            var box = capture.Shapes?.LastOrDefault(s => s.Image == 0 && s.Kind == "fill" && s.X1 - s.X0 < 200
                && s.X0 <= target.X && s.X1 >= target.X && s.Y0 <= target.Y && s.Y1 >= target.Y);
            o.Add($"Speed target: {target.Text}, {(box != null ? A350Rgba.NameOf(box.Colour) : target.Colour)}");
        }
        // The tape's marks, drawn without a text.
        if (speedLabels.Count > 0)
            o.AddRange(A350HudSymbols.SpeedTape(capture, y => speedLabels.OrderBy(c => Math.Abs(c.Y - y)).First() is var near
                ? int.Parse(near.Text, CultureInfo.InvariantCulture) + (near.Y - y) / HudSpeedPxPerKnot : 0));
        Named("V1", c => Math.Abs(c.X - 220) <= 4 && Digits(c) && c.Text.Length >= 2);
        foreach (var mach in cells.Where(c => !used.Contains(c) && c.Text.Length > 1 && c.Text[0] == '.' && c.Text[1..].All(char.IsDigit)).ToList())
        {
            used.Add(mach);
            o.Add($"Mach: 0{mach.Text}, {mach.Colour}");
        }
        // The speed's source over "SPD", on two lines, as on the PFD: one text.
        if (cells.FirstOrDefault(c => !used.Contains(c) && c.Text is "ISIS" or "BKUP") is { } source
            && cells.FirstOrDefault(c => !used.Contains(c) && c.Text == "SPD" && Math.Abs(c.X - source.X) <= 6 && c.Y - source.Y is > 0 and <= 50) is { } sourced)
        {
            used.Add(source);
            used.Add(sourced);
            o.Add($"{source.Text} SPD, {source.Colour}");
        }
        // The altitude: the tape's hundreds (x 1303) and the drum's tens (x 1379), each nearest its window; the drum's other
        // digits are its own.
        var altTape = cells.Where(c => Math.Abs(c.X - 1303) <= 2 && c.Text.Length == 3 && Digits(c)).ToList();
        var altDrum = cells.Where(c => Math.Abs(c.X - 1379) <= 2 && c.Text.Length == 2 && Digits(c)).ToList();
        if (A350Pfd.Altitude(altTape, altDrum, HudAltitudeWindowY, HudTapePxPerFoot, HudDrumPxPerFoot) is { } feet)
            o.Add(string.Create(CultureInfo.InvariantCulture, $"Altitude: {feet} feet, {altDrum[0].Colour}"));
        // The V/S beside the altitude (x 1494), in hundreds of feet a minute, moving with its pointer.
        foreach (var vs in cells.Where(c => !used.Contains(c) && Math.Abs(c.X - 1494) <= 4 && int.TryParse(c.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)).ToList())
        {
            used.Add(vs);
            int fpm = int.Parse(vs.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) * 100;
            o.Add(string.Create(CultureInfo.InvariantCulture, $"Vertical speed: {Math.Abs(fpm)} feet per minute{(fpm > 0 ? " up" : fpm < 0 ? " down" : "")}, {vs.Colour}"));
        }
        // The linear deviation off the scale, its figure at the altitude tape's upper end (y 434: the profile above the scale) or its lower
        // one (y 858), in hundreds of feet as the PFD draws it: "99" above beside the PFD's own 99 and the MFD's VERT DEV -9999 FT, and
        // 13, 10, 08, 06 below on both displays down the approach to OTHH 34L.
        foreach (var c in cells.Where(c => !used.Contains(c) && Math.Abs(c.X - HudLinearDeviationX) <= 3 && Digits(c)
                     && (Math.Abs(c.Y - HudLinearDeviationTop) <= 3 || Math.Abs(c.Y - HudLinearDeviationBottom) <= 3)).Take(1).ToList())
        {
            used.Add(c);
            o.Add(A350PfdSymbols.DeviationFigure(c.Text, Math.Abs(c.Y - HudLinearDeviationTop) <= 3 ? "below" : "above"));
        }
        if (A350HudSymbols.LinearDeviation(capture, HudTapePxPerFoot) is { } deviation) o.Add(deviation);
        // The guidance cue, a ring 7 px under the flight path vector's box centre while the aircraft follows it.
        var vector = HudFlightPathVectors.Select(a => HudSprite(capture, a.X, a.Y, HudVectorWidth)).FirstOrDefault(v => v != null);
        if (vector != null && HudSprite(capture, HudCueAtlas.X, HudCueAtlas.Y) is { } cue)
        {
            float dx = (cue.X0 + cue.X1) / 2 - (vector.X0 + vector.X1) / 2, dy = (cue.Y0 + cue.Y1) / 2 - (vector.Y0 + vector.Y1) / 2 - HudCueUnderVector;
            var away = new[] { Math.Abs(dy) > 2 ? (dy < 0 ? "up" : "down") : null, Math.Abs(dx) > 2 ? (dx < 0 ? "left" : "right") : null }.Where(w => w != null).ToList();
            o.Add(away.Count == 0 ? "Guidance cue: centered on the flight path vector, green" : $"Guidance cue: {string.Join(" and ", away)} of the flight path vector, green");
        }
        // The flight path vector's sideways place, wings level, is the drift (plan 24's next flight, frozen at the top of descent: 81 px
        // right of the boresight, 1.5 degrees, the sim's 1.53). Its height is the HUD's own disagreement with the PFD, which iniBuilds
        // logged (by the boresight in level flight), and in a bank that height turns into the sideways place too: neither is said.
        if (vector != null && bank is double b && Math.Abs(b) < HudWingsLevelDegrees)
        {
            double drift = ((vector.X0 + vector.X1) / 2 - HudBoresightX) / HudHeadingPxPerDegree;
            o.Add(Math.Abs(drift) < 0.25 ? "Flight path vector: on the heading, green"
                : string.Create(CultureInfo.InvariantCulture, $"Flight path vector: {Math.Abs(drift):0.0} degrees {(drift > 0 ? "right" : "left")}, green"));
        }
        o.AddRange(A350HudSymbols.Attitude(capture, vector));
        // Low down the radio altitude, 70 px under the flight path vector at its x (every round of the approach of 2026-11-03).
        if (vector != null)
        {
            float vx = (vector.X0 + vector.X1) / 2, vy = (vector.Y0 + vector.Y1) / 2;
            foreach (var ra in cells.Where(c => !used.Contains(c) && Digits(c) && Math.Abs(c.X - vx) <= 4 && Math.Abs(c.Y - vy - HudRadioAltitudeUnderVector) <= 6).ToList())
            {
                used.Add(ra);
                o.Add($"Radio altitude: {ra.Text}, {ra.Colour}");
            }
        }
        // A marker beacon passed: "MM" over the middle marker on short final (x 1173, y 816, 2026-11-03).
        foreach (var marker in cells.Where(c => !used.Contains(c) && c.Text is "OM" or "MM" or "IM").ToList())
        {
            used.Add(marker);
            o.Add($"{marker.Text switch { "OM" => "Outer", "MM" => "Middle", _ => "Inner" }} marker, {marker.Colour}");
        }
        // On the approach a boxed slope, black on green, 231 px right of the vector at the line 3 degrees under the horizon: the approach's
        // path angle (the F-PLN's FPA -3.0 on the final legs, 2026-11-03), said in its box's colour.
        foreach (var slope in cells.Where(c => !used.Contains(c) && c.Colour == "black" && HudSlope.IsMatch(c.Text)).ToList())
        {
            var box = capture.Shapes?.LastOrDefault(s => s.Image == 0 && s.Kind == "fill" && s.X1 - s.X0 < 200
                && s.X0 <= slope.X && s.X1 >= slope.X && s.Y0 <= slope.Y && s.Y1 >= slope.Y);
            if (box == null) continue;
            used.Add(slope);
            o.Add($"Approach slope reference: {slope.Text} degrees, {A350Rgba.NameOf(box.Colour)}");
        }
        // METRIC ALT (the cruise at FL220, beside the PFD's own two lines): the altitude in meters under the tape, a figure (x 1405) and its
        // own "M" (x 1416); the selected one written as one text, "6710M" (x 1409).
        string? metricAltitude = null;
        if (cells.FirstOrDefault(c => !used.Contains(c) && c.Text == "M" && c.X >= 1300) is { } meters
            && cells.Where(c => !used.Contains(c) && Math.Abs(c.Y - meters.Y) <= 2 && meters.X - c.X is > 0 and <= 40
                && c.Text.TrimStart('-') is { Length: > 0 } m && m.All(char.IsDigit)).FirstOrDefault() is { } metric)
        {
            used.Add(meters);
            used.Add(metric);
            metricAltitude = $"Altitude in meters: {metric.Text}, {metric.Colour}";
        }
        // The selected altitude: on the tape at its height (x 1325), or parked above or below it when off the scale (x 1409); both at once
        // as it comes onto the scale, said once ("3000" twice on the approach to OTHH, 2026-12-25).
        Named("Selected altitude", c => (c.X >= 1400 && c.Text.Length >= 3 || Math.Abs(c.X - 1325) <= 2 && c.Text.Length >= 3) && Digits(c), once: true);
        foreach (var c in cells.Where(c => !used.Contains(c) && c.X >= 1300 && c.Text.Length > 1 && c.Text[^1] == 'M' && c.Text[..^1].All(char.IsDigit)).ToList())
        {
            used.Add(c);
            o.Add($"Selected altitude in meters: {c.Text[..^1]}, {c.Colour}");
        }
        if (metricAltitude != null) o.Add(metricAltitude);
        o.AddRange(A350HudSymbols.LandingSystem(capture));
        // The LS block (x 142): its source, ident, frequency and distance top to bottom; an ident not decoded shows the frequency again.
        var ls = cells.Where(c => !used.Contains(c) && Math.Abs(c.X - 142) <= 4 && c.Y is >= 980 and < 1130).OrderBy(c => c.Y).ToList();
        if (ls.Count > 0)
        {
            used.UnionWith(ls);
            var words = ls.Select(c => c.Text).Where((t, i) => i == 0 || t != ls[i - 1].Text).Select(t => A350PfdDeviation.BlockText(ls[0].Text, t)).ToList();
            o.Add($"LS: {string.Join(", ", words)}, {ls[0].Colour}");
        }
        // On the ground the runway or taxiway the aircraft is on, as in the ND's box (800,1205: "16R-34L", then "L7", OTHH, 2026-12-25).
        Named("Position", c => Math.Abs(c.X - 800) <= 1 && Math.Abs(c.Y - 1205) <= 1 && c.Text.Any(char.IsLetterOrDigit) && c.Text[0] != '-');
        if (cells.FirstOrDefault(c => c.Text == "QNH") is { } qnh)
        {
            used.Add(qnh);
            Named("QNH", c => c.Y == qnh.Y && c.X > qnh.X);
        }
        // The wind's three texts are at one height left of the speed scale's right edge (303, /, 8).
        var slash = cells.FirstOrDefault(c => c.Text == "/");
        if (slash != null)
            Named("Wind", c => Math.Abs(c.Y - slash.Y) <= 2 && c.X < 700);
        Named("Speed scale", c => Math.Abs(c.X - HudSpeedLabelX) <= 2 && Digits(c) && c.Colour != "black", ", ");
        Named("Altitude scale", c => Math.Abs(c.X - 1303) <= 2 && c.Text.Length == 3 && c.Text.All(char.IsDigit), ", ");
        // The pitch, off the ladder as it stands unturned: the PFD's own figure within 0.1 in eight moments of the flight to OTHH.
        if (ladder.FirstOrDefault(t => int.TryParse(t.Text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)) is { } rung)
        {
            double pitch = int.Parse(rung.Text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) + (rung.LocalY - HudPitchZeroY) / HudHeadingPxPerDegree;
            o.Add(A350Pfd.Attitude(pitch, 0).First());
        }
        if (horizonLines != null)
            o.AddRange(horizonLines);
        if (pitchScale != null)
            o.Add(pitchScale);
        // The altitude drum's digits: its column and the rolling tens beside it.
        used.UnionWith(cells.Where(c => c.X is >= 1300 and < 1400 && c.Y is >= 500 and < 800 && c.Text.TrimStart('-').All(char.IsDigit)));
        // What it does not name reads as drawn, a lone letter too (the N every flight frame draws at one place: no compass letter).
        o.AddRange(Rest(cells, used));
        return o;
    }

    private const float HudFmaBottom = 230;

    /// <summary>The HUD's scales on 2.0.0 (the combiner deployed on the stand, 2026-12-19, beside the sim: 0.5 kt, 28 ft on QNH 995,
    /// heading 011.1): the speed tape's labels at x 189, 5.4 px a knot (108 px per 20 kt, as on 1.2.8), its window at y 648 (its 30 kt
    /// floor; not measured above it); the altitude tape 0.388 px a foot (194 px per 500 ft) and the drum's tens 1.275 px a foot, their
    /// window at y 648.4 (the drum's 20 at y 658.4 reading the sim's 28; 1.2.8's 645 read 31); the horizon's heading labels 640 px per
    /// ten degrees, 64 px a degree (1.2.8's 53.1), the boresight at x 800, the middle of the 1600 px gauge.</summary>
    private const float HudSpeedLabelX = 189, HudSpeedWindowY = 648, HudSpeedPxPerKnot = 5.4f,
        HudAltitudeWindowY = 648.4f, HudTapePxPerFoot = 0.388f, HudDrumPxPerFoot = 1.275f, HudBoresightX = 800, HudHeadingPxPerDegree = 64;

    /// <summary>The horizon's heading labels: tens of degrees, 640 px apart.</summary>
    private const float HudHeadingLabelSpacing = 640;

    /// <summary>The height of the pitch ladder's zero, unturned, at a pitch of zero; a degree is as high as a heading degree is wide.</summary>
    private const float HudPitchZeroY = 423.7f;

    /// <summary>How far over the heading labels' row the selected heading's figure stands, unturned (local x 1570, the right edge, in all 38
    /// recordings of 2026-12-24 that draw it: 250 and 300 with the PFD's selected heading the same).</summary>
    private const float HudTargetOverHeadingRow = 42;

    /// <summary>Where the linear deviation's figure stands off its scale, on the altitude tape.</summary>
    private const float HudLinearDeviationX = 1280, HudLinearDeviationTop = 434, HudLinearDeviationBottom = 858;

    /// <summary>The flight path vector's sprites (its forms with and without the diamond) and the guidance cue's ring, which sits 7 px
    /// under the vector's box centre while the aircraft follows it.</summary>
    private static readonly (float X, float Y)[] HudFlightPathVectors = { (14, 166), (14, 304), (14, 369) };
    private static readonly (float X, float Y) HudCueAtlas = (311, 191);
    private const float HudCueUnderVector = 7;

    /// <summary>The flight path vector is 141 px across in every draw; a small sprite can start at the same place of the picture (42 px, once
    /// in 383 draws of the approach to OTHH, 2026-12-25: it read as a drift of 5.6 degrees, and the radio altitude lost its name).</summary>
    private const float HudVectorWidth = 120;

    /// <summary>The bank within which the flight path vector's sideways place is the drift alone.</summary>
    private const double HudWingsLevelDegrees = 3;

    /// <summary>How far under the flight path vector's box centre the radio altitude is drawn.</summary>
    private const float HudRadioAltitudeUnderVector = 70;

    /// <summary>The approach slope's boxed value: "-3.0".</summary>
    private static readonly System.Text.RegularExpressions.Regex HudSlope = new(@"^-\d+\.\d$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static DrawnShape? HudSprite(A350DrawCapture capture, float atlasX, float atlasY, float atLeast = 0) =>
        capture.Shapes?.FirstOrDefault(s => s.X1 - s.X0 >= atLeast && IsHudSprite(s, atlasX, atlasY));

    /// <summary>Whether a shape is the piece of HudElements.png that starts at this place of the picture.</summary>
    internal static bool IsHudSprite(DrawnShape s, float atlasX, float atlasY) =>
        s.Image > 1 && Math.Abs(s.PatternW - 2048) < 2 && Math.Abs(s.X0 - s.PatternX - atlasX) < 1.5f && Math.Abs(s.Y0 - s.PatternY - atlasY) < 1.5f;

    private static int HeadingLabel(DrawnText t) => int.Parse(t.Text.Trim(), CultureInfo.InvariantCulture);

    /// <summary>Whether a text is one of the pitch ladder's labels: five degrees a step, half transparent, unturned (its local place) at x
    /// 550 or 1052, whatever the bank turns them to. All 922 labels of the HUD's 200 recordings of 2026-12-24 and nothing else there.</summary>
    private static bool IsHudLadderLabel(DrawnText t) =>
        !t.Clipped && (Math.Abs(t.LocalX - 550) <= 0.5f || Math.Abs(t.LocalX - 1052) <= 0.5f) && t.Colour?.A is > 0.4f and < 0.6f
        && int.TryParse(t.Text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int degrees) && degrees % 5 == 0;

    /// <summary>The heading labels' row under the horizon, and the ladder's scale: 64 px a degree, so "-5" stands 320 px under the horizon.</summary>
    private const float HudHeadingRowUnderHorizon = 29;

    /// <summary>The horizon's heading labels: the longest run of two-digit numbers on one unturned row (local y within 2 px), each
    /// 640 px after the one before (local x) and the next ten degrees. One alone (the others off the glass) is a heading label where the
    /// ladder proves it, on the row 29 px under the horizon its labels give; else null.</summary>
    internal static List<DrawnText>? HudHorizon(IEnumerable<DrawnText> texts, IReadOnlyList<DrawnText> ladder)
    {
        var two = texts.Where(t => !t.Clipped && t.Text.Trim() is { Length: 2 } s && s.All(char.IsDigit)).ToList();
        List<DrawnText>? best = null;
        foreach (var seed in two)
        {
            var row = two.Where(t => Math.Abs(t.LocalY - seed.LocalY) <= 2).OrderBy(t => t.LocalX).ToList();
            var chain = new List<DrawnText> { seed };
            foreach (var t in row.Where(t => t.LocalX > seed.LocalX))
                if (Math.Abs(t.LocalX - chain[^1].LocalX - HudHeadingLabelSpacing) <= 15 && (HeadingLabel(t) - HeadingLabel(chain[^1]) + 36) % 36 == 1)
                    chain.Add(t);
            if (chain.Count >= 2 && (best == null || chain.Count > best.Count))
                best = chain;
        }
        if (best == null && ladder.FirstOrDefault() is { } step)
        {
            float row = step.LocalY + int.Parse(step.Text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) * HudHeadingPxPerDegree
                + HudHeadingRowUnderHorizon;
            if (two.Where(t => Math.Abs(t.LocalY - row) <= 2).ToList() is { Count: 1 } one) best = one;
        }
        return best;
    }

    /// <summary>The overhead BAT display (the battery the BAT selector picks): seven-segment digits, the decimal point drawn as its own
    /// text before the last digit (2.0.0: "280" and "." for 28.0 V; at the selector's positions 0, 1, 3 and 4 each battery's own voltage,
    /// 28.0, 28.4, 27.9 and 28.3 V on the stand of 2026-12-19). At position 2 it draws
    /// nothing to read: "blank", never "Dark" (<see cref="IniBuildsA350Definition.DrewDark"/>).</summary>
    public static IReadOnlyList<string> ReadBat(A350DrawCapture capture)
    {
        var cells = Cells(capture.Texts);
        var digits = cells.FirstOrDefault(c => c.Text.All(char.IsDigit));
        if (digits == null) return new[] { "Battery voltage display: blank" };
        var text = cells.Any(c => c.Text == ".") && digits.Text.Length > 1 ? digits.Text[..^1] + "." + digits.Text[^1] : digits.Text;
        return new[] { $"Battery voltage: {text} V, {digits.Colour}" };
    }

    private static void Position(List<DrawnCell> cells, HashSet<DrawnCell> used, List<string> o)
    {
        foreach (var p in cells.Where(c => c.Text.Contains('|') && c.Text.Contains('/')))
        {
            used.Add(p);
            o.Add($"Position: {p.Text.Replace('|', ' ').Replace('/', ' ')}, {p.Colour}");
        }
        foreach (var s in cells.Where(c => c.Text.StartsWith("GP", StringComparison.Ordinal) || c.Text == "IRS"))
        {
            used.Add(s);
            o.Add($"Position source: {s.Text}, {s.Colour}");
        }
    }

    /// <summary>The standby flight display's tapes, read as the PFD's (<see cref="A350Pfd.Altitude"/>): the window's text line at y 132.5 (its box 106 to 143, the digits' baseline 8 px under its
    /// middle; the speed tape on the stand at its 30 kt floor); speed labels every 20 kt, 44 px apart; the altitude tape's hundreds
    /// 70 px per 500 ft; the drum's tens 26 px per 20 ft, evenly spaced (no perspective, unlike the PFD's). 2.0.0 draws the SFD at the
    /// same places (plan v2-04: level at 8000 ft and 215 kt it reads 8001 and 215, the sim's 8001 and 215.2).</summary>
    private const float SfdWindowY = 132.5f, SfdSpeedPxPerKnot = 2.2f, SfdTapePxPerFoot = 0.14f, SfdDrumPxPerFoot = 1.3f;

    /// <summary>The SFD's pitch ladder, measured in plan 08's flight (2026-11-03) against the sim's attitude: labels every 10 degrees
    /// 49 px apart at local x 116, each drawn 8 px under its line; the horizon at y 125.0 at zero pitch; the heading scale's labels
    /// unturned on the row at y 239.</summary>
    private const float SfdPitchPxPerDegree = 4.9f, SfdPitchZeroY = 125.0f, SfdLadderX = 116, SfdLabelBelowLine = 8, SfdHeadingRowY = 239;

    /// <summary>The SFD's heading scale: 2.3 px a degree, its index the yellow mark centred at x 142 (in flight against the sim's
    /// heading, plan 08: the stand's 145 read every heading 1.3 degrees high).</summary>
    private const float SfdHeadingIndexX = 142, SfdHeadingPxPerDegree = 2.3f;

    /// <summary>The SFD's LS deviations (plan 24, the ILS 04 approach of 2026-11-03 against the PFD): the localizer's fill on the row at
    /// y 201.5, centred at x 145.5; the glideslope's in the column at x 197.5, centred at y 121.1; both parked 52 px out at full scale,
    /// two dots.</summary>
    private const float SfdLocY = 201.5f, SfdLocCentreX = 145.5f, SfdGsX = 197.5f, SfdGsCentreY = 121.1f, SfdDotPx = 26.25f, SfdFullScaleDots = 2;

    /// <summary>A heading scale label: drawn unturned on its row, where a ladder label passes only turned or off the row.</summary>
    private static bool OnSfdHeadingRow(DrawnText t) =>
        MathF.Abs(t.Y - SfdHeadingRowY) < 0.5f && MathF.Abs(t.LocalY - t.Y) < 0.5f && MathF.Abs(t.LocalX - t.X) < 0.5f;

    /// <summary>The SFD's pitch (up positive) and bank (left positive) from its ladder's labels. The draw turns the ladder by the bank
    /// after placing it by the pitch, so each label's local place gives the horizon (above it the values fall towards it, below they
    /// rise; the split taken is the one whose labels agree), and the line through the two labels farthest apart, before and after the
    /// turn, the bank. Null with fewer than two labels or no split that agrees within 2 px.</summary>
    internal static (double Pitch, double Bank)? SfdAttitude(IEnumerable<DrawnText> texts)
    {
        var labels = Distinct(texts)
            .Where(t => t.ColourName == "white" && MathF.Abs(t.LocalX - SfdLadderX) < 1 && !OnSfdHeadingRow(t)
                && t.Text.Trim() is { Length: 2 } s && s[0] is >= '1' and <= '9' && s[1] == '0')
            .OrderBy(t => t.LocalY).ToList();
        if (labels.Count < 2) return null;
        int Value(DrawnText t) => (t.Text.Trim()[0] - '0') * 10;
        double? horizon = null, spread = null;
        for (int split = 0; split <= labels.Count; split++)
        {
            var above = labels.Take(split).ToList();
            var below = labels.Skip(split).ToList();
            if (above.Zip(above.Skip(1)).Any(p => Value(p.First) <= Value(p.Second)) || below.Zip(below.Skip(1)).Any(p => Value(p.First) >= Value(p.Second)))
                continue;
            var lines = above.Select(t => t.LocalY - SfdLabelBelowLine + SfdPitchPxPerDegree * Value(t))
                .Concat(below.Select(t => t.LocalY - SfdLabelBelowLine - SfdPitchPxPerDegree * Value(t))).ToList();
            double s = lines.Max() - lines.Min();
            if (spread == null || s < spread) (spread, horizon) = (s, lines.Average());
        }
        if (horizon is not { } h || spread > 2) return null;
        var (first, last) = (labels[0], labels[^1]);
        double turn = Math.Atan2(last.X - first.X, last.Y - first.Y) - Math.Atan2(last.LocalX - first.LocalX, last.LocalY - first.LocalY);
        return ((h - SfdPitchZeroY) / SfdPitchPxPerDegree, -turn * 180 / Math.PI);
    }

    /// <summary>A standby display's flags, each black on a filled box in the flag's colour, said as "HDG flag, amber", and its
    /// alignment's countdown, INIT with its seconds in red ("INIT 66 s, red"), which both pictures draw.</summary>
    private static void StandbyFlags(A350DrawCapture capture, IReadOnlyList<DrawnCell> cells, HashSet<DrawnCell> used, List<string> o)
    {
        foreach (var flag in capture.Texts.Where(t => !t.Clipped && t.ColourName == "black" && t.Text.Trim().Length > 1 && t.Text.All(char.IsLetter))
            .OrderBy(t => t.Y).ThenBy(t => t.X))
        {
            var box = (capture.Shapes ?? Array.Empty<DrawnShape>()).Where(s => s.Kind == "fill" && A350Rgba.NameOf(s.Colour) is "red" or "amber"   // a menu marks its line in another color
                    && s.X0 - 2 <= flag.X && flag.X <= s.X1 + 2 && s.Y0 - 2 <= flag.Y && flag.Y <= s.Y1 + 2)
                .OrderBy(s => (s.X1 - s.X0) * (s.Y1 - s.Y0)).FirstOrDefault();
            if (box == null) continue;
            used.UnionWith(cells.Where(c => c.Text == flag.Text.Trim() && c.X == flag.X && c.Y == flag.Y));
            o.Add($"{flag.Text.Trim()} flag, {A350Rgba.NameOf(box.Colour)}");
        }
        if (cells.FirstOrDefault(c => c.Text == "INIT") is { } init)
        {
            var count = cells.Where(c => c.Colour == init.Colour && Math.Abs(c.Y - init.Y) <= 2 && c.X >= init.X).OrderBy(c => c.X).ToList();
            used.UnionWith(count);
            o.Add($"{string.Join(" ", count.Select(c => c.Text))}, {init.Colour}");
        }
    }

    /// <summary>The standby flight display: speed and altitude (its tapes), pitch and bank (its ladder), baro, heading (its scale,
    /// read at the index), position and its source; flags as drawn. With the unit's menu, and whichever picture it draws, by
    /// <see cref="A350StandbyDisplays"/>.</summary>
    public static IReadOnlyList<string> ReadSfd(A350DrawCapture capture) => A350StandbyDisplays.Read(capture);

    /// <summary>The flight picture alone, without the texts <see cref="A350StandbyDisplays"/> has read.</summary>
    internal static IReadOnlyList<string> SfdPicture(A350DrawCapture capture)
    {
        var cells = Cells(capture.Texts);
        var used = new HashSet<DrawnCell>();
        var o = new List<string>();
        // HDG with the IRs failed, ATT, SPD and ALT while it aligns (OTHH, 2026-12-25).
        StandbyFlags(capture, cells, used, o);
        // The speed tape's labels (x 42, white), the label nearest the window read off; on the ground the tape rests on its
        // 30 kt floor, as the PFD's (review 2026-10-29: the SFD read no speed or altitude at all).
        var speedLabels = cells.Where(c => c.X is >= 20 and < 60 && c.Colour == "white" && c.Text.Length is 2 or 3 && c.Text.All(char.IsDigit)).ToList();
        if (speedLabels.Count > 0)
        {
            var s = speedLabels.OrderBy(c => Math.Abs(c.Y - SfdWindowY)).First();
            double knots = Math.Round(int.Parse(s.Text) + (s.Y - SfdWindowY) / SfdSpeedPxPerKnot, MidpointRounding.AwayFromZero);
            o.Add(knots <= 30 ? "Speed: 30 knots or less" : $"Speed: {knots.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} knots");
        }
        // The altitude: the tape's hundreds (x 243, white, three digits) and the drum's tens (x 259), each nearest the window.
        var tape = cells.Where(c => c.X is >= 235 and < 252 && c.Colour == "white" && c.Text.Length == 3 && c.Text.All(char.IsDigit)).ToList();
        var drum = cells.Where(c => c.X is >= 252 and < 270 && c.Text.Length == 2 && c.Text.All(char.IsDigit)).ToList();
        if (A350Pfd.Altitude(tape, drum, SfdWindowY, SfdTapePxPerFoot, SfdDrumPxPerFoot) is { } feet)
            o.Add(string.Create(CultureInfo.InvariantCulture, $"Altitude: {feet} feet"));
        // The attitude, said as the PFD says it (plan 08, 2026-11-02: the SFD read no pitch or bank, its horizon being graphics).
        if (SfdAttitude(capture.Texts) is { } attitude) o.AddRange(A350Pfd.Attitude(attitude.Pitch, attitude.Bank));
        foreach (var b in cells.Where(c => c.Colour == "cyan" && Number(c)))
        {
            used.Add(b);
            o.Add(A350Pfd.UnansweredBaro(new[] { b.Text }) ? "Baro: not available" : $"Baro: {b.Text}, cyan");
        }
        // The heading scale's labels, unturned on their row: a ladder label crossing the row in a turn is none (plan 08's right turn).
        // From 000 to 080 a label is one digit; each is read off at the index.
        var scale = Distinct(capture.Texts).Where(t => t.ColourName == "white" && OnSfdHeadingRow(t) && t.Text.Trim() is { Length: 1 or 2 } s && s.All(char.IsDigit)).ToList();
        if (scale.Count > 0)
        {
            var nearest = scale.OrderBy(t => Math.Abs(t.X - SfdHeadingIndexX)).First();
            int heading = (int)Math.Round(int.Parse(nearest.Text.Trim(), CultureInfo.InvariantCulture) * 10 + (SfdHeadingIndexX - nearest.X) / SfdHeadingPxPerDegree);
            o.Add(string.Create(CultureInfo.InvariantCulture, $"Heading: {(heading % 360 + 360) % 360:000}"));
        }
        // The LS deviations, two small magenta fills (plan 24): the localizer's under the attitude, the glideslope's at its right,
        // parked at full scale (two dots) when off it; in the PFD's words.
        var diamonds = (capture.Shapes ?? Array.Empty<DrawnShape>()).Where(sh => sh.Kind == "fill" && sh.Image == 0 && A350Rgba.NameOf(sh.Colour) == "magenta"
            && (sh.X1 - sh.X0) * (sh.Y1 - sh.Y0) < 400).ToList();
        static string Dots(double dots, string more, string less, string beam) =>
            Math.Abs(dots) >= SfdFullScaleDots - 0.05 ? $"more than 2 dots {(dots > 0 ? more : less)} {beam}" : Math.Abs(dots) < 0.05 ? $"on the {beam}"
            : $"{Math.Abs(dots).ToString("0.0", CultureInfo.InvariantCulture)} dots {(dots > 0 ? more : less)} {beam}";
        var gs = diamonds.FirstOrDefault(sh => sh.Y1 - sh.Y0 > sh.X1 - sh.X0 && Math.Abs((sh.X0 + sh.X1) / 2 - SfdGsX) < 6);
        if (diamonds.FirstOrDefault(sh => sh.X1 - sh.X0 > sh.Y1 - sh.Y0 && Math.Abs((sh.Y0 + sh.Y1) / 2 - SfdLocY) < 6) is { } loc)
        {
            // With no localizer received the marker rests at the same end of its scale as with one far off (v2_isis_irs_failed and
            // _far_below_zero, whose PFDs draw no diamond): a side is said there only while a glideslope is received beside it.
            double dots = ((loc.X0 + loc.X1) / 2 - SfdLocCentreX) / SfdDotPx;
            o.Add("Localizer: " + (Math.Abs(dots) >= SfdFullScaleDots - 0.05 && gs == null ? "off scale or no signal" : Dots(dots, "left of", "right of", "localizer")));
        }
        if (gs != null)
            o.Add("Glideslope: " + Dots(((gs.Y0 + gs.Y1) / 2 - SfdGsCentreY) / SfdDotPx, "above", "below", "glideslope"));
        // The Mach number, green, bottom left, where the LS block stands on an approach.
        if (cells.FirstOrDefault(c => !used.Contains(c) && c.X < 40 && c.Y is >= 236 and < 275 && c.Text.Length > 1 && c.Text[0] == '.' && c.Text[1..].All(char.IsDigit)) is { } mach)
        {
            used.Add(mach);
            o.Add($"Mach: 0{mach.Text}, {mach.Colour}");
        }
        // The LS block bottom left (x 14: the source over the frequency, magenta) and the heading source written top to bottom at
        // x 68 ("I", "R", "3"), both read since plan 24 (a number and lone letters before).
        var ls = cells.Where(c => !used.Contains(c) && c.X < 40 && c.Y is >= 236 and < 275).OrderBy(c => c.Y).ToList();
        if (ls.Count > 0)
        {
            used.UnionWith(ls);
            o.Add($"LS: {string.Join(", ", ls.Select(c => c.Text))}, {ls[0].Colour}");
        }
        var source = cells.Where(c => !used.Contains(c) && Math.Abs(c.X - 68) <= 2 && c.Y is >= 228 and < 270 && c.Text.Length == 1).OrderBy(c => c.Y).ToList();
        if (source.Count > 1)
        {
            used.UnionWith(source);
            o.Add($"Heading source: {string.Concat(source.Select(c => c.Text))}, {source[0].Colour}");
        }
        Position(cells, used, o);
        // Tape, drum and scale numbers are not text to read.
        used.UnionWith(cells.Where(c => Number(c) || c.Text.Length == 1));
        o.AddRange(Rest(cells, used));
        return o;
    }

    /// <summary>The SND's rose (plan 24, the second flight of 2026-11-03): labels every 30 degrees at radius 70 about (150, 150), each
    /// drawn from (-2, -70) turned by its bearing less the heading, so the heading is each label's bearing less its turn; their
    /// mean, rounded, is read at the top.</summary>
    private const float SndRoseX = 150, SndRoseY = 150;

    private static string? SndHeading(IEnumerable<DrawnText> texts)
    {
        var labels = Distinct(texts).Where(t => !t.Clipped && MathF.Abs(t.LocalX + 2) < 1 && MathF.Abs(t.LocalY + 70) < 1
            && t.Text.Trim() is { Length: 1 or 2 } s && s.All(char.IsDigit)).ToList();
        if (labels.Count == 0) return null;
        double offset = Math.Atan2(-2, 70);
        double sin = 0, cos = 0;
        foreach (var t in labels)
        {
            double turn = Math.Atan2(t.X - SndRoseX, SndRoseY - t.Y) - offset;
            double heading = int.Parse(t.Text.Trim(), CultureInfo.InvariantCulture) * 10 * Math.PI / 180 - turn;
            sin += Math.Sin(heading); cos += Math.Cos(heading);
        }
        int degrees = (int)Math.Round(Math.Atan2(sin, cos) * 180 / Math.PI, MidpointRounding.AwayFromZero);
        return string.Create(CultureInfo.InvariantCulture, $"Heading: {(degrees % 360 + 360) % 360:000}, {labels[0].ColourName}");
    }

    /// <summary>The standby navigation display: ground speed, heading source, its heading off the rose, position and its source; with the
    /// unit's menu, and whichever picture it draws, by <see cref="A350StandbyDisplays"/>.</summary>
    public static IReadOnlyList<string> ReadSnd(A350DrawCapture capture) => A350StandbyDisplays.Read(capture);

    /// <summary>The navigation picture alone, without the texts <see cref="A350StandbyDisplays"/> has read.</summary>
    internal static IReadOnlyList<string> SndPicture(A350DrawCapture capture)
    {
        var cells = Cells(capture.Texts);
        var used = new HashSet<DrawnCell>();
        var o = new List<string>();
        StandbyFlags(capture, cells, used, o);   // HDG on amber until an IR gives a heading (OTHH, 2026-12-26)
        var gs = cells.FirstOrDefault(c => c.Text == "GS");
        var gsValue = gs == null ? null : cells.FirstOrDefault(c => c != gs && Math.Abs(c.Y - gs.Y) <= 6 && c.X > gs.X && c.X - gs.X < 60);
        if (gs != null && gsValue != null)
        {
            used.Add(gs); used.Add(gsValue);
            o.Add($"Ground speed: {gsValue.Text}, {gsValue.Colour}");
        }
        foreach (var s in cells.Where(c => c.Y < 60 && c.Text is "IR1" or "IR2" or "IR3"))
        {
            used.Add(s);
            o.Add($"Heading source: {s.Text}, {s.Colour}");
        }
        if (SndHeading(capture.Texts) is { } heading)
            o.Add(heading);
        Position(cells, used, o);
        used.UnionWith(cells.Where(Number));   // the compass rose's labels
        o.AddRange(Rest(cells, used));
        return o;
    }
}
