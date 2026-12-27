namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The A350's airport map (ANF) as the ND draws it at a zoom range (pure; live at OMDB 2026-10-28). Its names come as
/// texts once the component's ask for the aircraft's position is answered (<see cref="A350AVars"/>):
/// <list type="bullet">
/// <item>through the map's transform: taxiways dark yellow (on old draws grey) and buildings cyan (local origin 0,0), runway idents white (local 0,5);</item>
/// <item>untransformed: the aircraft's position box yellow under the map, the airport's name top right, the zoom range
/// a cyan number left.</item>
/// </list>
/// Each name reads once, nearest the aircraft first. The compass labels (white, drawn at local -3,-517 through a
/// rotation) lie on a circle about the aircraft symbol, which is the reference; with no compass drawn, the ND's centre.
/// The compass labels are a scale, never read as text.
/// </summary>
public static class A350NdMap
{
    private const float NdCentreX = 418, NdCentreY = 512;

    /// <summary>PLAN's compass letters, at their own local places whichever way the function panel moves them: the map's
    /// centre is 11 px right of N and S, halfway between them (live 2026-10-30, panel closed 404,516.5, open 404,396.5). On 2.0.0 the
    /// range map's PLAN draws them untransformed at N 393,173, E 615,390, S 393,606, W 173,390 (v2_nd_cpt_plan_10); the airport map
    /// still at the local places above (v2_nd_cpt_plan_zoom_airport).</summary>
    internal static bool IsPlanLetter(DrawnText t) => t.ColourName == "white" && t.Text.Trim() is "N" or "E" or "S" or "W"
        && (AtLocal(t, 393, 300) || AtLocal(t, 393, 733) || AtLocal(t, 173, 517) || AtLocal(t, 615, 517)
            || AtLocal(t, 393, 173) || AtLocal(t, 393, 606) || AtLocal(t, 173, 390) || AtLocal(t, 615, 390));

    private static readonly System.Text.RegularExpressions.Regex PointerName = new(@"^(VOR|ADF)[12]$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A bearing pointer's name at the map's bottom corner: "VOR1" white at 52,703 (v2_nd_cpt_arc_20_vor1_pointer), "ADF1" green there
    /// (v2_nd_gate_rose_vor_adf1).</summary>
    internal static bool IsPointerName(string text, float y, string? colour) => colour is "white" or "green" && y is >= 690 and < 720 && PointerName.IsMatch(text.Trim());

    /// <summary>Whether a text at <paramref name="x"/>, <paramref name="y"/> is in the block under a pointer's name: its frequency
    /// (y + 27) and its distance (y + 55, "---" and "NM" up to 54 px right).</summary>
    internal static bool InPointerBlock(float nameX, float nameY, float x, float y) =>
        Math.Abs(x - nameX) <= 80 && y - nameY is > 10 and <= 65;

    /// <summary>A compass label of ARC (local -3,-517) or ROSE (local -3,-272), white: a scale, never read as text.</summary>
    internal static bool IsCompassLabel(DrawnText t) => t.ColourName == "white" && (AtLocal(t, -3, -517) || AtLocal(t, -3, -272));

    private const float PlanLetterToCentre = 11;

    /// <summary>Pixels per metre at each zoom step, the same in every mode, from a runway's idents against its length (VCBI
    /// 04/22, 3341 m, live 2026-10-30): the label says 0.2, 0.5, 1, 2, 5 in ARC and half that (0.1, 0.25, 0.5, 1, 2.5) in
    /// ROSE and PLAN, where its mark is half as far out.</summary>
    private static readonly IReadOnlyDictionary<string, float> PixelsPerMetre = new Dictionary<string, float>(StringComparer.Ordinal)
    {
        ["0.2"] = 1.3235f, ["0.5"] = 0.5402f, ["1"] = 0.2791f, ["2"] = 0.1485f, ["5"] = 0.0702f,
    };

    /// <summary>The ARC label of a ROSE or PLAN label (its mark is half as far out).</summary>
    private static readonly IReadOnlyDictionary<string, string> HalfMark = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["0.1"] = "0.2", ["0.25"] = "0.5", ["0.5"] = "1", ["1"] = "2", ["2.5"] = "5",
    };

    /// <summary>One name on the map, where it is drawn (its nearest to the reference, the ND's coordinates), and in words
    /// where it lies: from the aircraft on a heading-up map, from the map's center on a north-up one.</summary>
    public sealed record NdMapItem(string Kind, string Name, string Colour, float X, float Y, string? Where)
    {
        /// <summary>Where it lies along the landing runway, a taxiway on it (<see cref="AlongRunway"/>).</summary>
        public string? OnRunway { get; init; }

        /// <summary>The BTV exit set: the drawing of its name on the runway turns cyan.</summary>
        public bool IsBtvExit { get; init; }

        /// <summary>What it is, in words: "Taxiway M9", "Runway end".</summary>
        public string Said => SaidOf(Kind, Name);
    }

    private static string SaidOf(string kind, string name) =>
        kind.Equals(RunwayEnd, StringComparison.OrdinalIgnoreCase) ? kind : $"{kind} {name}";

    /// <summary>What "END" on the map is: no taxiway, but the exit line that ends with the runway (<see cref="A350LandingExits.RunwayEnd"/>),
    /// drawn as a taxiway's name is and, like one, to be picked as the BTV exit.</summary>
    public const string RunwayEnd = "Runway end";

    /// <summary>A stand's name: a letter or two and a number ("A6", "GA5"), where a building has words.</summary>
    private static readonly System.Text.RegularExpressions.Regex StandName = new(@"^[A-Z]{0,3}\d+[A-Z]?$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>What the map is reading against: the reference point, whether it is north-up (PLAN), and its scale if read.</summary>
    public readonly record struct NdMapFrame(float X, float Y, bool NorthUp, float? PixelsPerMetre);

    /// <summary>A name through the map's transform: a runway's ident at local 0,5, white or, the landing runway's, cyan (live
    /// 2026-10-30, 12L in the flight plan), everything else at local 0,0.</summary>
    private static bool IsMapName(DrawnText t) => !string.IsNullOrWhiteSpace(t.Text) && (AtLocal(t, 0, 5) || AtLocal(t, 0, 0) && !IsPlanRunwayLabel(t));

    /// <summary>A path symbol drawn on a side's ND map, at its middle in the ND's own coordinates.</summary>
    public sealed record PathSymbol(string Name, string Colour, float X, float Y);

    /// <summary>The flight path's symbols with no name of their own on an ND's map (x 0 to 836, y 100 to 760 of its own coordinates: one drawn
    /// beyond is under the ND's edge), in the draw's order. 2.0.0 draws them in plain strokes and fills of their colour, measured on the flight
    /// to OTHH (2026-12-24), each against the phase it was drawn in, and they are named as the FlyByWire A32NX's guide names them: the level-off
    /// in climb, a curve up into a line with its arrow head; the top of descent, a line into a curve down with its own; the speed change, a dot
    /// 16 px across; the decelerate point, a circle of 33 px round a D. Across the path stands a bar 37 px long with a 14 px tick at each end, as
    /// far along it as the vertical display's range reaches: 40 NM with its labels to 40, 10 NM with them to 10. The level-off in descent and the
    /// intercept point are not recorded yet.</summary>
    public static IReadOnlyList<PathSymbol> PathSymbolsOf(IReadOnlyList<DrawnShape>? drawn)
    {
        var shapes = drawn ?? Array.Empty<DrawnShape>();
        var o = new List<PathSymbol>();
        static bool Size(DrawnShape s, string kind, float w, float h) => s.Kind == kind && s.Image == 0
            && Math.Abs(s.X1 - s.X0 - w) <= 0.6f && Math.Abs(s.Y1 - s.Y0 - h) <= 0.6f;
        var seen = new HashSet<(string, int, int)>();   // a path drawn twice says its symbols once
        for (int i = 0; i < shapes.Count; i++)
        {
            var s = shapes[i];
            var next = i + 1 < shapes.Count ? shapes[i + 1] : null;
            string colour = A350Rgba.NameOf(s.Colour);
            bool Joined(float dx, float dy) => next != null && A350Rgba.NameOf(next.Colour) == colour
                && Math.Abs(next.X0 - s.X0 - dx) <= 1 && Math.Abs(next.Y0 - s.Y0 - dy) <= 1;
            string? name = null;
            if (Size(s, "stroke", 20.8f, 19.9f) && next != null && Size(next, "fill", 20, 2) && Joined(19.4f, 0.4f)) name = "Level off in climb";
            else if (Size(s, "fill", 24, 3) && next != null && Size(next, "stroke", 17.9f, 20.7f) && Joined(22.6f, -1.3f)) name = "Top of descent";
            else if (colour == "magenta" && Size(s, "fill", 16, 16)) name = "Speed change";
            else if (colour == "magenta" && Size(s, "stroke", 33, 33)) name = "Decelerate point";
            else if (colour == "cyan" && i > 0 && next != null && IsTurnedBar(s, 37, 3.5f) && IsTick(shapes[i - 1], next)) name = "End of the vertical display's range";
            if (name == null) continue;
            bool joined = name is "Level off in climb" or "Top of descent";
            float x = (s.X0 + (joined ? next!.X1 : s.X1)) / 2, y = (s.Y0 + s.Y1) / 2;
            if (x is < 0 or >= 836 || y is < 100 or >= 760 || !seen.Add((name, (int)MathF.Round(x), (int)MathF.Round(y)))) continue;
            o.Add(new PathSymbol(name, colour, x, y));
        }
        return o;

        static bool IsTick(DrawnShape a, DrawnShape b) => a.Kind == "fill" && b.Kind == "fill" && A350Rgba.NameOf(a.Colour) == "cyan"
            && A350Rgba.NameOf(b.Colour) == "cyan" && IsTurnedBar(a, 14, 3.5f) && Math.Abs(a.X1 - a.X0 - (b.X1 - b.X0)) <= 0.5f;
    }

    /// <summary>The path symbols the vertical display draws with no name: the speed change's dot and the decelerate point's circle, the map's
    /// own (the flight to OTHH, 2026-12-24), at their middles.</summary>
    internal static IEnumerable<PathSymbol> VerticalDisplaySymbolsOf(IReadOnlyList<DrawnShape>? shapes, float top, float bottom) =>
        (shapes ?? Array.Empty<DrawnShape>()).Where(s => s.Image == 0 && A350Rgba.NameOf(s.Colour) == "magenta"
                && (s.Kind == "fill" && Square(s, 16) || s.Kind == "stroke" && Square(s, 33)))
            .Select(s => new PathSymbol(s.Kind == "fill" ? "Speed change" : "Decelerate point", "magenta", (s.X0 + s.X1) / 2, (s.Y0 + s.Y1) / 2))
            .Where(p => p.Y >= top && p.Y < bottom).DistinctBy(p => (p.Name, MathF.Round(p.X), MathF.Round(p.Y)));

    private static bool Square(DrawnShape s, float side) => Math.Abs(s.X1 - s.X0 - side) <= 0.6f && Math.Abs(s.Y1 - s.Y0 - side) <= 0.6f;

    /// <summary>Whether a letter stands in a circle of its colour, the decelerate point's D, whose middle is 1 px right of and 8.5 px above it.</summary>
    internal static bool IsInCircle(float x, float y, string colour, IReadOnlyList<DrawnShape>? shapes) =>
        (shapes ?? Array.Empty<DrawnShape>()).Any(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == colour && Square(s, 33)
            && Math.Abs((s.X0 + s.X1) / 2 - x) <= 3 && Math.Abs((s.Y0 + s.Y1) / 2 - y + 8) <= 3);

    /// <summary>Whether a fill's box is the one of a bar <paramref name="length"/> by <paramref name="thickness"/> px turned to any angle.</summary>
    private static bool IsTurnedBar(DrawnShape s, float length, float thickness)
    {
        if (s.Kind != "fill" || s.Image != 0) return false;
        float w = s.X1 - s.X0, h = s.Y1 - s.Y0, square = length * length - thickness * thickness;
        float cos = (length * w - thickness * h) / square, sin = (length * h - thickness * w) / square;
        return cos >= -0.03f && sin >= -0.03f && Math.Abs(cos * cos + sin * sin - 1) <= 0.08f;
    }

    /// <summary>Where a flight plan point's symbol stands from its label, the symbol's middle left of and above the label's anchor: on the
    /// map 13 px and 15 px, in the vertical display 7 px and 16 px. Measured on 2.0.0, each to within 0.05 px: on the map in both
    /// v2_nd_cpt_*_plan_point_1150 captures (EDDB 06R's departure, 2026-12-19: 1150 white as the TO waypoint, 1150 green once sequenced,
    /// TEBGO and DB552 green) and 47 labels of the ND fixtures in all; in the vertical display 16 labels of the second flight's
    /// v2_pfd_cpt_flight2_* captures (TEBGO and DB552 to DB556 on the approach, the departure's point "500" on the runway).</summary>
    private static readonly (float Left, float Above) MapSymbolPlace = (13, 15), VerticalDisplaySymbolPlace = (7, 16);

    /// <summary>How far a symbol's middle may lie from its place: the measured places agree to within 0.05 px, and a pseudo waypoint's
    /// figure beside another point's symbol lies more than a pixel off (the flap 2 point's "2" by TEBGO in
    /// v2_pfd_cpt_flight2_mach_selected, 1.2 px across).</summary>
    private const float SymbolPlaceWindow = 0.5f;

    /// <summary>Whether a flight plan point's symbol is drawn beside a label at <paramref name="x"/>, <paramref name="y"/> (the ND's own
    /// coordinates): an untextured stroke of the label's colour, 20.2 px square, its middle at its place (its black outline, 23.1 px, is
    /// another colour). The place is the one of the part of the ND the label lies in, which the caller knows: the vertical display's
    /// (<paramref name="inVerticalDisplay"/>) or the map's (<see cref="MapSymbolPlace"/>), never the other. A figure with no such symbol
    /// beside it is no plan point's label.</summary>
    public static bool HasWaypointSymbol(float x, float y, string colour, IReadOnlyList<DrawnShape>? shapes, bool inVerticalDisplay)
    {
        var (left, above) = inVerticalDisplay ? VerticalDisplaySymbolPlace : MapSymbolPlace;
        return (shapes ?? Array.Empty<DrawnShape>()).Any(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == colour
            && s.X1 - s.X0 is >= 19f and <= 21.5f && s.Y1 - s.Y0 is >= 19f and <= 21.5f
            && Math.Abs((s.X0 + s.X1) / 2 - (x - left)) <= SymbolPlaceWindow && Math.Abs((s.Y0 + s.Y1) / 2 - (y - above)) <= SymbolPlaceWindow);
    }

    /// <summary>Where a circled figure's circle stands from the figure's anchor: its middle 1.0 px right of and 8.0 px above it. Measured
    /// on 2.0.0 on all eight figures the ND fixtures draw in a circle (v2_pfd_cpt_flight2_approach_flaps1: "1" and "2" on the map and
    /// in the vertical display; final_full_158kt: "2" in each; mach_selected: "1" and "2" on the map), to within 0.01 px, in both
    /// parts of the ND; the circle is an untextured stroke 33.02 px square in the figure's colour (white on the map, the vertical
    /// display's grey).</summary>
    private static readonly (float Right, float Above) CircleOfFigure = (1, 8);

    /// <summary>How far a circle's middle may lie from its place (the measured ones agree to within 0.01 px).</summary>
    private const float CirclePlaceWindow = 0.5f;

    /// <summary>Whether the figure at <paramref name="x"/>, <paramref name="y"/> (the ND's own coordinates) is drawn in a circle: an
    /// untextured stroke of its colour, 32.5 to 33.5 px square, its middle at <see cref="CircleOfFigure"/> from the figure.</summary>
    public static bool IsCircledFigure(float x, float y, string colour, IReadOnlyList<DrawnShape>? shapes) =>
        (shapes ?? Array.Empty<DrawnShape>()).Any(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == colour
            && s.X1 - s.X0 is >= 32.5f and <= 33.5f && s.Y1 - s.Y0 is >= 32.5f and <= 33.5f
            && Math.Abs((s.X0 + s.X1) / 2 - (x + CircleOfFigure.Right)) <= CirclePlaceWindow
            && Math.Abs((s.Y0 + s.Y1) / 2 - (y - CircleOfFigure.Above)) <= CirclePlaceWindow);

    /// <summary>What a circled figure is: the point where the flaps are to go to that lever position. The F-PLN page lists the same points by name:
    /// at OMDB's stand on 2026-12-25 it had (FLAP1) at 3500 ft 3 NM after MUXED and (FLAP2) at 3180 ft beside PASID, where the vertical display drew
    /// the circled 1 and 2. Another figure says what is drawn.</summary>
    internal static string CircledName(string figure) => figure is "1" or "2" or "3" ? $"Flaps {figure} point" : $"Circled {figure}";

    /// <summary>The circled figures on the map itself, each at its circle's middle, and the decelerate point while its D is white.</summary>
    internal static IEnumerable<PathSymbol> CircledOnMap(IEnumerable<DrawnText> texts, IReadOnlyList<DrawnShape>? shapes) =>
        texts.Where(t => t.X is >= 0 and < 836 && t.Y is >= 100 and < 745 && t.Text.Trim() is { Length: > 0 } f
                && (f.All(char.IsDigit) && IsCircledFigure(t.X, t.Y, t.ColourName, shapes)
                    || f == "D" && t.ColourName != "magenta" && IsInCircle(t.X, t.Y, t.ColourName, shapes)))
            .Select(t => new PathSymbol(t.Text.Trim() == "D" ? "Decelerate point" : CircledName(t.Text.Trim()), t.ColourName, t.X + CircleOfFigure.Right, t.Y - CircleOfFigure.Above)).Distinct();

    /// <summary>Whether an ident is a radio navaid's: its symbol, an untextured circle 16.08 px across in the ident's colour with a tick on
    /// each side, stands with its middle 12.5 px left of and 13.5 px above it. Measured on 2.0.0 on 475 labels of the recordings and
    /// fixtures, to within 0.1 px: DOH, RAV, ALF, DHE, SIR, ABM and others, stations all, and MIN, which stands where they do with the
    /// same symbol and is in no navigation data here (13 to 16 NM from Dubai). No other text has it.</summary>
    public static bool IsNavaid(string text, float x, float y, string colour, IReadOnlyList<DrawnShape>? shapes) =>
        text.Any(char.IsLetter)
        && (shapes ?? Array.Empty<DrawnShape>()).Any(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == colour
            && s.X1 - s.X0 is >= 15.6f and <= 16.6f && s.Y1 - s.Y0 is >= 15.6f and <= 16.6f
            && Math.Abs((s.X0 + s.X1) / 2 - (x - 12.5f)) <= CirclePlaceWindow && Math.Abs((s.Y0 + s.Y1) / 2 - (y - 13.5f)) <= CirclePlaceWindow);

    /// <summary>Whether a text stands at whole pixels: the ND draws its fixed blocks (GS at 31,35, the TO box's name at 654,36, its NM at
    /// 751,69) there, and its map's labels where the map's projection puts them (the navaid ALF at 626.54,39.96 on ROSE NAV, 2.0.0).</summary>
    internal static bool AtWholePixels(float x, float y) => Math.Abs(x - MathF.Round(x)) < 0.01f && Math.Abs(y - MathF.Round(y)) < 0.01f;

    /// <summary>The compass as drawn: ARC's round the aircraft symbol, its figures 517 px out, ROSE's round 404,379, 272 px out. Each figure is
    /// tens of degrees, its angle from the top its middle's: the anchor stands 3 px left of it.</summary>
    private sealed record Compass(float Y, float Radius, IReadOnlyList<(int Degrees, double Angle)> Figures)
    {
        private const float X = 404;

        public static Compass? Of(IReadOnlyList<DrawnText> texts) => At(texts, 629, 517) ?? At(texts, 379, 272);

        private static Compass? At(IReadOnlyList<DrawnText> texts, float y, float radius)
        {
            var figures = texts.Where(t => t.ColourName == "white" && AtLocal(t, -3, -radius) && int.TryParse(t.Text.Trim(), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out _))
                .Select(t => (Degrees: int.Parse(t.Text.Trim(), System.Globalization.CultureInfo.InvariantCulture) * 10,
                    Angle: Turn(Math.Atan2(t.X - X, y - t.Y) * 180 / Math.PI + Math.Atan2(3, radius) * 180 / Math.PI)))
                .OrderBy(f => f.Angle).ToList();
            return figures.Count >= 2 ? new Compass(y, radius, figures) : null;
        }

        /// <summary>An angle from 0 up to 360.</summary>
        private static double Turn(double degrees) => (degrees % 360 + 360) % 360;

        /// <summary>How far from the figures' circle a shape's middle lies, inwards negative.</summary>
        public double Off(DrawnShape s) => Math.Sqrt(Math.Pow((s.X0 + s.X1) / 2 - X, 2) + Math.Pow((s.Y0 + s.Y1) / 2 - Y, 2)) - Radius;

        /// <summary>The heading a shape's middle points at, between the figures either side of it; null past ARC's last figure.</summary>
        public string? HeadingOf(DrawnShape s)
        {
            double at = Turn(Math.Atan2((s.X0 + s.X1) / 2 - X, Y - (s.Y0 + s.Y1) / 2) * 180 / Math.PI);
            for (int i = 0; i < Figures.Count; i++)
            {
                var (a, b) = (Figures[i], Figures[(i + 1) % Figures.Count]);
                double gap = Turn(b.Angle - a.Angle), into = Turn(at - a.Angle);
                if (gap is < 1 or > 45 || into > gap) continue;
                double heading = a.Degrees + into / gap * (((b.Degrees - a.Degrees) % 360 + 360) % 360);
                int shown = (int)Turn(Math.Round(heading, MidpointRounding.AwayFromZero));
                return shown.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
            }
            return null;
        }
    }

    /// <summary>The selected heading bug on ARC's compass, 2.0.0: an untextured cyan stroke about 37 by 32 px (35 to 38 by 31 to 40 as it
    /// turns), its middle 509 to 513 px from the aircraft symbol, inside the compass's figures (528 px out). Measured in every in-flight
    /// capture in HDG (v2_pfd_cpt_flight_hdg_mode: own 385 to 423, 104 to 136, on the lubber line at 284; op_climb, level_10000, turn_left,
    /// trk_fpa), none in RWY TRK (level_8000) or on the stand; the ND's other cyan strokes are a navaid's 16 px square and the vertical
    /// display's 20 by 43 px mark. ROSE's is the same, 15 px inside its figures (the approach to OTHH, 2026-12-24).</summary>
    private static bool IsHeadingBug(DrawnShape s, Compass compass)
    {
        if (s.Kind != "stroke" || s.Image != 0 || A350Rgba.NameOf(s.Colour) != "cyan") return false;
        float w = s.X1 - s.X0, h = s.Y1 - s.Y0;
        if (w is < 30 or > 45 || h is < 28 or > 45) return false;
        return compass.Off(s) is >= -22 and <= 8;
    }

    /// <summary>The selected heading figure ARC draws at the scale's right end while the selected heading lies beyond it, cyan ("320" at
    /// 750.34,203.57 of the ND, local 748,210, v2_pfd_cpt_flight_turn_right and the first officer's alike, 245 flown). Its local place is
    /// its own: the airport map's cyan stand numbers are drawn at local 0,0 wherever the map puts them (fix round 2), so one landing here
    /// is never taken. The left end's place is not captured yet: a figure there is not taken.</summary>
    internal static bool IsSelectedHeadingFigure(DrawnText t) => t.ColourName == "cyan" && t.Text.Trim() is { Length: 3 } s && s.All(char.IsDigit)
        && (AtLocal(t, 748, 210) && Math.Abs(t.X - 750.3f) <= 6 || AtLocal(t, 30, 210) && Math.Abs(t.X - 27.7f) <= 6) && Math.Abs(t.Y - 203.6f) <= 6;

    /// <summary>"LS course: 336, magenta" from the pointer on the compass's rim, a magenta bar 47 by 5 px at its figures' circle turned to the
    /// course, with a short bar across it: 299 (30R at OMDB) before the departure, 336 from the climb on (34L at OTHH).</summary>
    internal static string? LsCourseLine(A350DrawCapture capture, IReadOnlyList<DrawnText> texts) =>
        Compass.Of(texts) is { } compass
        && (capture.Shapes ?? Array.Empty<DrawnShape>()).FirstOrDefault(s => A350Rgba.NameOf(s.Colour) == "magenta" && IsTurnedBar(s, 47, 5)
            && Math.Abs(compass.Off(s)) <= 8) is { } pointer
        && compass.HeadingOf(pointer) is { } course ? $"LS course: {course}, magenta" : null;

    /// <summary>"Selected heading: 284, cyan" from what ARC or ROSE draws (an ND's own capture): the bug's place between the compass's own figures
    /// either side of it (each figure tens of degrees, drawn at local -3,-517 turned to its place; the degrees per pixel are theirs), or
    /// the cyan figure at the scale's end; null with neither (managed lateral modes, PLAN not captured with a bug yet). In TRACK
    /// the same bug is the selected track, but nothing on the ND tells the two apart (v2_pfd_cpt_flight_trk_fpa): <paramref name="track"/>,
    /// the FCU's own TRK/FPA selection (L:INI_TRACK_FPA_STATE) as the caller read it, names it "Selected track" (the owner, 2026-12-20,
    /// check 25); false, or the selection unread, "Selected heading".</summary>
    internal static string? SelectedHeadingLine(A350DrawCapture capture, IReadOnlyList<DrawnText> texts, bool track = false)
    {
        string name = track ? "Selected track" : "Selected heading";
        if (texts.FirstOrDefault(IsSelectedHeadingFigure) is { } figure)
            return $"{name}: {figure.Text.Trim()}, cyan";
        if (Compass.Of(texts) is not { } compass) return null;
        var bug = (capture.Shapes ?? Array.Empty<DrawnShape>()).FirstOrDefault(s => IsHeadingBug(s, compass));
        return bug != null && compass.HeadingOf(bug) is { } heading ? $"{name}: {heading}, cyan" : null;
    }

    /// <summary>The cross-track error the ND draws beside the aircraft symbol, green: NM off the path and the side ("0.6R" in the turn to
    /// PBD18, plan 24's flight of 2026-11-03, 44 px right of ARC's symbol at 404,629 and 11 px under it). ROSE's symbol on 2.0.0 is the
    /// same yellow stroke drawn 243 px higher (its box 343.4 to 426.6 in v2_nd_cpt_nav_10, ARC's 586.4 to 669.6 in v2_nd_cpt_arc_10), so its
    /// point is at 404,386: 7 px under the range rings' and compass's centre (404,379), which is not where the symbol is drawn; the 40 px
    /// reach holds either way. PLAN, whose aircraft symbol moves over the map, draws it in a place of its own, 25,690 (OMDB, 2026-12-25).</summary>
    private static readonly System.Text.RegularExpressions.Regex CrossTrack = new(@"^(\d+(?:\.\d+)?)([LR])$", System.Text.RegularExpressions.RegexOptions.Compiled);
    private const float SymbolX = 404, ArcSymbolY = 629, RoseSymbolY = 386, CrossTrackBesideX = 100, CrossTrackBesideY = 40;

    /// <summary>A green text beside the aircraft symbol shaped as a cross-track error (a runway's ident there, "12L" on the runway, is white).</summary>
    internal static bool IsCrossTrack(string text, string colour, float x, float y) => colour == "green" && CrossTrack.IsMatch(text.Trim())
        && Math.Abs(x - SymbolX) <= CrossTrackBesideX && (Math.Abs(y - ArcSymbolY) <= CrossTrackBesideY || Math.Abs(y - RoseSymbolY) <= CrossTrackBesideY)
        || colour == "green" && CrossTrack.IsMatch(text.Trim()) && Math.Abs(x - 25) <= 1 && Math.Abs(y - 690) <= 1;

    /// <summary>"0.6R" as said: "Cross track error: 0.6 NM right, green".</summary>
    internal static string CrossTrackLine(string drawn, string colour)
    {
        var m = CrossTrack.Match(drawn.Trim());
        return $"Cross track error: {m.Groups[1].Value} NM {(m.Groups[2].Value == "R" ? "right" : "left")}, {colour}";
    }

    /// <summary>The arrow right of a traffic figure: ", climbing", ", descending", or nothing with none. 2.0.0 strokes it in the figure's colour,
    /// 13.5 by 21.8 px, 20 px right: its head up or down moves its top, 21.3 px over a "+" figure climbing and 18.5 descending, a pixel less over
    /// a "-" (over ten recordings on the stand A6-HVS went from +25 to +12 with the second, A6-UEW from +14 to +23 with the first).</summary>
    internal static string TrafficTendency(IReadOnlyList<DrawnShape>? shapes, DrawnText figure)
    {
        const float Width = 13.5f, Height = 21.8f, RightOfFigure = 20.2f, ClimbingTop = 21.3f, DescendingTop = 18.5f;
        foreach (var s in shapes ?? Array.Empty<DrawnShape>())
        {
            if (s.Kind != "stroke" || s.Image != 0 || A350Rgba.NameOf(s.Colour) != figure.ColourName || Math.Abs(s.X1 - s.X0 - Width) > 0.5f
                || Math.Abs(s.Y1 - s.Y0 - Height) > 0.5f || Math.Abs(s.X0 - figure.X - RightOfFigure) > 1) continue;
            float top = figure.Y - s.Y0 + (figure.Text.Trim()[0] == '-' ? 1 : 0);
            if (Math.Abs(top - ClimbingTop) <= 0.7f) return ", climbing";
            if (Math.Abs(top - DescendingTop) <= 0.7f) return ", descending";
        }
        return "";
    }

    /// <summary>A target's line without its place: "IVAO, 1200 feet above, descending" and what follows the place: ", speed 337, wake M".</summary>
    internal static (string Head, string Tail) TrafficWords(TrafficIdent ident, IReadOnlyList<DrawnShape>? shapes, DrawnText figure) => (
        (ident.FlightId is { } id ? id + ", " : "") + TrafficAltitude(figure.Text.Trim()) + TrafficTendency(shapes, figure),
        (ident.Speed is { } speed ? $", speed {speed}" : "") + (ident.Wake is { } wake ? $", wake {wake}" : ""));

    /// <summary>What FLT ID DISPLAY ON ND adds to a target (SURV TRAFFIC), the texts that drew it among them.</summary>
    internal readonly record struct TrafficIdent(string? FlightId, string? Speed, string? Wake, IReadOnlyList<DrawnText> Texts);

    /// <summary>A target's flight ID and, under it, its speed and wake category, left of the figure and on
    /// the other side of the symbol from it (live 2026-10-30: figure "+13" at y 470, "IVAO" at 491, "340" and "M" at 510; "-05" at 626,
    /// "IVAO" at 590, "348" and "M" at 609). The ID stands exactly over its speed, which tells it from a map label beside it; the flight
    /// plan's runway label is none ("30R", 1.5 px off KNE205's column, was taken for its ID, 2026-12-24).</summary>
    internal static TrafficIdent TrafficIdentOf(IEnumerable<DrawnText> nd, DrawnText figure)
    {
        const float LeftOfFigure = 26, Tolerance = 5, RowPixels = 19, IdBelowFigure = 21, IdAboveFigure = 36;
        float idY = figure.Y + (figure.Text.Trim()[0] == '+' ? IdBelowFigure : -IdAboveFigure), x = figure.X - LeftOfFigure;
        var near = nd.Where(t => !string.IsNullOrWhiteSpace(t.Text) && Math.Abs(t.X - x) <= Tolerance && !IsPlanRunwayLabel(t)).ToList();
        var row = near.Where(t => Math.Abs(t.Y - idY - RowPixels) <= Tolerance && t.ColourName == figure.ColourName).ToList();
        var speed = row.FirstOrDefault(t => t.Text.Trim().All(char.IsDigit));
        var wake = row.FirstOrDefault(t => t.Text.Trim().All(char.IsLetter));
        var id = near.Where(t => Math.Abs(t.Y - idY) <= Tolerance && t.Text.Trim().Any(char.IsLetter) && t.ColourName == figure.ColourName)
            .OrderBy(t => Math.Abs(t.X - (speed ?? figure).X)).FirstOrDefault();
        // With no speed under it, a name that happens to lie there is no flight ID (a waypoint's, with FLT ID off).
        if (id == null || speed == null)
            return new TrafficIdent(null, null, null, Array.Empty<DrawnText>());
        // Beyond the screen's edge they still tell the ID, but are not said (FDB550's speed at y 1036.8, 2026-12-25).
        static string? Shown(DrawnText? t) => t != null && A350DrawLayout.NdScreen.Contains(t.X, t.Y) ? t.Text.Trim() : null;
        return new TrafficIdent(id.Text.Trim(), Shown(speed), Shown(wake), row.Append(id).ToList());
    }

    /// <summary>The targets whose altitude lies beyond the screen's edge while their flight ID or their speed is still on it: KAC675 and its
    /// 229 at the foot of ARC, "-71" at y 1025.7 (the emergency descent of 2026-12-25). Without the altitude the two read as a name on the map
    /// and a bare figure. The line is null for one the vertical display was drawn over (<see cref="A350GroundDisplays.TrafficHidden"/>), as
    /// KAC675 was: its texts are then no line at all.</summary>
    internal static IEnumerable<(string? Line, IReadOnlyList<DrawnText> Texts)> TrafficAtEdge(IReadOnlyList<DrawnText> drawn)
    {
        static bool OnScreen(DrawnText t) => A350DrawLayout.NdScreen.Contains(t.X, t.Y);
        foreach (var figure in drawn.Where(t => TrafficText.IsMatch(t.Text.Trim()) && !OnScreen(t)))
        {
            var ident = TrafficIdentOf(drawn, figure);
            if (ident.FlightId is { } id && ident.Texts.Any(OnScreen))
                yield return (A350GroundDisplays.TrafficHidden(drawn, figure) ? null : $"Traffic {id}, its altitude off the screen{(ident.Speed is { } speed ? $", speed {speed}" : "")}{(ident.Wake is { } wake ? $", wake {wake}" : "")}, {figure.ColourName}", ident.Texts);
        }
    }

    /// <summary>A time marker's label on the path: "(20:45)" (live 2026-10-30, POSITION/TIME).</summary>
    internal static readonly System.Text.RegularExpressions.Regex TimeMarker = new(@"^\((\d{2}:\d{2})\)$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>The radar's mode beside the map ("WX+T", live at FL300 2026-10-30): no name on it. No fix or navaid has a plus in its name.</summary>
    internal static bool IsRadarMode(string text) => text.Trim() is "WX" or "TERR" || text.Contains('+') && text.Trim().StartsWith("WX", StringComparison.Ordinal);

    /// <summary>The plan's runway on a range map: the airport's name over the runway's ("OMDB", "12L"), white (a temporary
    /// plan's bright yellow), through a transform like the airport map's names, none of which is ever either (grey, dark yellow, cyan,
    /// green; every ND draw kept, 2026-10-30).</summary>
    internal static bool IsPlanRunwayLabel(DrawnText t) => (t.ColourName == "white" || t.ColourName == "yellow" && t.Colour is { R: > 0.9f }) && AtLocal(t, 0, 0) && !string.IsNullOrWhiteSpace(t.Text);

    /// <summary>A runway's name along its centre: "04", "-", "22", white, each through the map's transform at a small x of its
    /// own at local y 0 (8.5, -7.5, -39.5 at VCBI; live 2026-10-30). An end can stand in a colour of its own: the flight plan's
    /// departure runway green ("34R" at OTHH, 2026-12-26), and cyan as the landing runway's ident is.</summary>
    private static bool IsRunwayNamePart(DrawnText t) => t.ColourName is "white" or "green" or "cyan" && Math.Abs(t.LocalY) < 0.5f && Math.Abs(t.LocalX) is > 0.5f and < 200
        && Math.Abs(t.X - t.LocalX) > 0.5f && t.Text.Trim() is { Length: > 0 and <= 3 } part && (part == "-" || part.Any(char.IsDigit));

    /// <summary>The runway names drawn along their centres, in the draw's order: each ident, a dash, the other ident.</summary>
    private static IReadOnlyList<(string Name, DrawnText First, IReadOnlyList<DrawnText> Parts)> RunwayNames(IReadOnlyList<DrawnText> texts)
    {
        var o = new List<(string, DrawnText, IReadOnlyList<DrawnText>)>();
        var parts = texts.Where(IsRunwayNamePart).ToList();
        for (int i = 0; i + 2 < parts.Count; i++)
            if (parts[i + 1].Text.Trim() == "-" && parts[i].Text.Trim() != "-" && parts[i + 2].Text.Trim() != "-")
            {
                o.Add(($"{parts[i].Text.Trim()}-{parts[i + 2].Text.Trim()}", parts[i], new[] { parts[i], parts[i + 1], parts[i + 2] }));
                i += 2;
            }
        return o;
    }

    /// <summary>The colour of a runway's name, and of an end that has one of its own: "white", "white, 34R green".</summary>
    private static string RunwayNameColour(IReadOnlyList<DrawnText> parts) => parts[1].ColourName
        + string.Concat(new[] { parts[0], parts[2] }.Where(p => p.ColourName != parts[1].ColourName).Select(p => $", {p.Text.Trim()} {p.ColourName}"));

    /// <summary>The frame of a map's texts: heading-up about the compass's centre (ARC, ROSE: its labels at local -3,-517 or
    /// -3,-272), north-up about the N, E, S and W letters' centre (PLAN); the scale from the range label beside it.</summary>
    public static NdMapFrame? FrameOf(IReadOnlyList<DrawnText> texts)
    {
        var compass = texts.Where(t => !string.IsNullOrWhiteSpace(t.Text) && t.ColourName == "white"
            && (AtLocal(t, -3, -517) || AtLocal(t, -3, -272))).ToList();
        float? scale = null;
        foreach (var t in texts.Where(t => t.ColourName == "cyan" && Math.Abs(t.X - t.LocalX) < 0.5f && t.Y is >= 250 and < 760 && t.X < 300))
        {
            string label = t.Text.Trim();
            if (compass.Any(c => AtLocal(c, -3, -272)) || compass.Count == 0)
                label = HalfMark.TryGetValue(label, out var arc) ? arc : label;
            if (PixelsPerMetre.TryGetValue(label, out var s)) { scale = s; break; }
        }
        if (CircleCentre(compass) is { } centre) return new NdMapFrame(centre.X, centre.Y, false, scale);
        var north = texts.FirstOrDefault(t => IsPlanLetter(t) && t.Text.Trim() == "N");
        var south = texts.FirstOrDefault(t => IsPlanLetter(t) && t.Text.Trim() == "S");
        if (north != null && south != null) return new NdMapFrame(north.X + PlanLetterToCentre, (north.Y + south.Y) / 2, true, scale);
        return null;
    }

    /// <summary>A point's place on a range map, its frame's scale in pixels per NM: "1 o'clock, 190 NM", on PLAN "north west, 110 NM
    /// from the map's center". To the nearest 10 NM at most: a name is drawn beside its point.</summary>
    /// <summary>A traffic symbol's relative altitude as the ND draws it beside the symbol: a sign and hundreds of feet (live 2026-10-30).</summary>
    internal static readonly System.Text.RegularExpressions.Regex TrafficText = new(@"^[+-]\d\d$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>"+07" as said: "700 feet above".</summary>
    internal static string TrafficAltitude(string drawn)
    {
        int hundreds = int.Parse(drawn[1..], System.Globalization.CultureInfo.InvariantCulture);
        if (hundreds == 0) return "at the same level";
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{hundreds * 100} feet {(drawn[0] == '+' ? "above" : "below")}");
    }

    /// <summary>How far the symbol's middle is from its altitude's text: it is under a "+", over a "-".</summary>
    internal const float TrafficSymbolPixels = 22;

    /// <summary>The height of the symbol of the traffic whose altitude's text is <paramref name="figure"/>.</summary>
    internal static float TrafficSymbolY(DrawnText figure) =>
        figure.Y + (figure.Text.Trim()[0] == '+' ? TrafficSymbolPixels : -TrafficSymbolPixels);

    /// <summary>A point's place on a range map: its clock position and distance in NM (round on PLAN, from the map's center); "" when the
    /// frame has no scale.</summary>
    internal static string PlaceNm(NdMapFrame frame, float x, float y)
    {
        if (frame.PixelsPerMetre is not float pixelsPerNm) return "";
        double dx = x - frame.X, dy = y - frame.Y;
        double nm = Math.Sqrt(dx * dx + dy * dy) / pixelsPerNm;
        double rounded = nm >= 100 ? Math.Round(nm / 10) * 10 : nm >= 10 ? Math.Round(nm) : Math.Round(nm, 1);
        string far = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{rounded:0.#} NM");
        double degrees = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
        if (frame.NorthUp)
        {
            string[] points = { "north", "north east", "east", "south east", "south", "south west", "west", "north west" };
            return $"{points[(int)Math.Round(degrees / 45) % 8]}, {far} from the map's center";
        }
        int hour = (int)Math.Round(degrees / 30) % 12;
        return $"{(hour == 0 ? 12 : hour)} o'clock, {far}";
    }

    /// <summary>The ident of a runway's other end: 12L's is 30R, 04's is 22, 09C's is 27C.</summary>
    internal static string? OtherEnd(string ident)
    {
        var digits = new string(ident.TakeWhile(char.IsDigit).ToArray());
        if (digits.Length == 0 || !int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n)
            || n is < 1 or > 36) return null;
        int other = n > 18 ? n - 18 : n + 18;
        string side = ident[digits.Length..] switch { "L" => "R", "R" => "L", var s => s };
        return other.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + side;
    }

    /// <summary>How far a taxiway's name can lie from a runway's centreline and still be on it, in metres (the exits' names lie
    /// 3 to 55 m off it at OMDB, live 2026-10-30; the next taxiway along is further).</summary>
    private const float OnRunwayMetres = 60;

    /// <summary>How far a point lies from a runway's centreline, in metres; the most there is with no scale or no length.</summary>
    private static double LateralMetres(NdMapFrame frame, (float X, float Y) threshold, (float X, float Y) far, float x, float y)
    {
        double dx = far.X - threshold.X, dy = far.Y - threshold.Y, length = Math.Sqrt(dx * dx + dy * dy);
        return length < 1 || frame.PixelsPerMetre is not float scale ? double.MaxValue
            : Math.Abs((x - threshold.X) * dy - (y - threshold.Y) * dx) / length / scale;
    }

    /// <summary>Where a name lies along a runway, from one ident to the other: "on runway 12L, about 1930 m from its threshold", or
    /// null when it is off the runway. A name is drawn along its taxiway, so a fast exit's reads long (M9 2342 m, its exit 2087 m
    /// on the ND): "about", and the ND's EXIT line once set is the figure.</summary>
    internal static string? AlongRunway(NdMapFrame frame, string ident, (float X, float Y) threshold, (float X, float Y) far, float x, float y)
    {
        if (frame.PixelsPerMetre is not float scale) return null;
        double dx = far.X - threshold.X, dy = far.Y - threshold.Y, length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 1) return null;
        double along = ((x - threshold.X) * dx + (y - threshold.Y) * dy) / length / scale;
        double lateral = Math.Abs((x - threshold.X) * dy - (y - threshold.Y) * dx) / length / scale;
        if (lateral > OnRunwayMetres || along < 0 || along > length / scale) return null;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"on runway {ident}, about {Math.Round(along / 10) * 10:0} m from its threshold");
    }

    /// <summary>A point's place in words: "2 o'clock, 96 m" from the aircraft, "north east, 200 m from the map's center" on PLAN.</summary>
    internal static string? Place(NdMapFrame frame, float x, float y)
    {
        if (frame.PixelsPerMetre is not float scale) return null;
        double dx = x - frame.X, dy = y - frame.Y;
        double metres = Math.Sqrt(dx * dx + dy * dy) / scale;
        string far = metres >= 1000
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{metres / 1000:0.0} km")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Math.Round(metres / 5) * 5:0} m");
        double degrees = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
        if (frame.NorthUp)
        {
            string[] points = { "north", "north east", "east", "south east", "south", "south west", "west", "north west" };
            return $"{points[(int)Math.Round(degrees / 45) % 8]}, {far} from the map's center";
        }
        int hour = (int)Math.Round(degrees / 30) % 12;
        return $"{(hour == 0 ? 12 : hour)} o'clock, {far}";
    }

    /// <summary>The BTV exit's name in the ND's block at the top left ("EXIT M10 2636 M"), or null. Set, the name on the map turns cyan as a
    /// stand's is; at OTHH it was M10's only drawing there (live 2026-12-25), so its colour tells nothing.</summary>
    private static string? BtvExitName(IReadOnlyList<DrawnText> texts) =>
        texts.FirstOrDefault(t => t.Text.Trim() == "EXIT" && Untransformed(t) && Math.Abs(t.Y - 89) <= 8 && t.X < 100) is { } label
        && texts.Where(t => Untransformed(t) && t.X > label.X && t.X < 200 && Math.Abs(t.Y - label.Y) <= 4).MinBy(t => t.X) is { } name
        && !name.Text.Trim().All(char.IsDigit) ? name.Text.Trim() : null;

    /// <summary>Each name on the map once, nearest first, by kind, at its nearest drawing; a taxiway on the landing runway at the
    /// drawing on the runway, the one a click takes for the exit (live 2026-10-30: a click on M9's others says no SET BTV EXIT).
    /// What is drawn off the ND still reads: the ND's far runway ident says where the runway is.</summary>
    /// <param name="landing">The landing runway's ident (the ND's BTV block), or null.</param>
    public static IReadOnlyList<NdMapItem> Items(IReadOnlyList<DrawnText> texts, string? landing = null)
    {
        var names = texts.Where(IsMapName).ToList();
        if (names.Count == 0) return Array.Empty<NdMapItem>();
        var frame = FrameOf(texts) ?? new NdMapFrame(NdCentreX, NdCentreY, false, null);
        // A name drawn in both a taxiway's colour and cyan is the BTV exit: never a stand.
        var taxiwayNames = names.Where(t => AtLocal(t, 0, 0) && t.ColourName is not ("cyan" or "green")).Select(t => t.Text.Trim()).ToHashSet(StringComparer.Ordinal);
        if (BtvExitName(texts) is { } exit) taxiwayNames.Add(exit);
        string KindOf(DrawnText t) => AtLocal(t, 0, 5) ? "Runway"
            : taxiwayNames.Contains(t.Text.Trim()) ? t.Text.Trim() == A350LandingExits.RunwayEnd ? RunwayEnd : "Taxiway"
            : t.ColourName == "cyan" ? (StandName.IsMatch(t.Text.Trim()) ? "Stand" : "Building")
            : t.ColourName == "green" ? "Landmark"
            : t.Text.Trim() == A350LandingExits.RunwayEnd ? RunwayEnd : "Taxiway";
        var threshold = landing == null ? null : names.FirstOrDefault(t => AtLocal(t, 0, 5) && t.Text.Trim() == landing);
        string? otherEnd = landing == null ? null : OtherEnd(landing);
        var far = otherEnd == null ? null : names.FirstOrDefault(t => AtLocal(t, 0, 5) && t.Text.Trim() == otherEnd);
        var items = names.GroupBy(t => (Kind: KindOf(t), Name: t.Text.Trim()))
            .Select(g =>
            {
                var at = g.OrderBy(t => (t.X - frame.X) * (t.X - frame.X) + (t.Y - frame.Y) * (t.Y - frame.Y)).First();
                string? onRunway = null;
                bool isExit = g.Key.Kind is "Taxiway" or RunwayEnd;
                if (isExit && threshold != null && far != null)
                {
                    // The drawing nearest the centreline, when one is on the runway.
                    var nearest = g.OrderBy(t => LateralMetres(frame, (threshold.X, threshold.Y), (far.X, far.Y), t.X, t.Y)).First();
                    if ((onRunway = AlongRunway(frame, landing!, (threshold.X, threshold.Y), (far.X, far.Y), nearest.X, nearest.Y)) != null)
                        at = nearest;
                }
                return new NdMapItem(g.Key.Kind, g.Key.Name, at.ColourName, at.X, at.Y, Place(frame, at.X, at.Y))
                    { OnRunway = onRunway, IsBtvExit = isExit && g.Any(t => t.ColourName == "cyan") };
            }).ToList();
        foreach (var (name, first, parts) in RunwayNames(texts))
            if (items.All(i => i.Name != name))
                items.Add(new NdMapItem("Runway", name, RunwayNameColour(parts), first.X, first.Y, Place(frame, first.X, first.Y)));
        return items.OrderBy(i => (i.X - frame.X) * (i.X - frame.X) + (i.Y - frame.Y) * (i.Y - frame.Y)).ToList();
    }

    /// <summary>How far a cross or a flag can stand from the item it marks: half the cross's own width (at OTHH, 34L's cross stood 3 px
    /// from the runway's middle).</summary>
    private const double MarkReach = 11.5;

    /// <summary>The item a cross or a flag at a point marks: the name drawn there ("taxiway L2"), or the runway whose middle it is,
    /// where MAP DATA's ADD CROSS puts a runway's ("runway 16R/34L"); null with nothing of the map's there.</summary>
    internal static string? MarkedItem(IReadOnlyList<DrawnText> texts, float x, float y)
    {
        var kinds = Items(texts).GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.First().Kind, StringComparer.Ordinal);
        var names = texts.Where(IsMapName).ToList();
        var places = names.Where(t => kinds.ContainsKey(t.Text.Trim()))
            .Select(t => (Said: SaidOf(kinds[t.Text.Trim()].ToLowerInvariant(), t.Text.Trim()), t.X, t.Y)).ToList();
        var ends = names.Where(t => AtLocal(t, 0, 5)).ToList();
        foreach (var end in ends)
            if (OtherEnd(end.Text.Trim()) is { } other && string.CompareOrdinal(end.Text.Trim(), other) < 0
                && ends.FirstOrDefault(t => t.Text.Trim() == other) is { } far)
                places.Add(($"runway {end.Text.Trim()}/{other}", (end.X + far.X) / 2, (end.Y + far.Y) / 2));
        double Away((string Said, float X, float Y) p) => Math.Sqrt((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y));
        return places.Where(p => Away(p) <= MarkReach).OrderBy(Away).Select(p => p.Said).FirstOrDefault();
    }

    private static bool AtLocal(DrawnText t, float x, float y) => Math.Abs(t.LocalX - x) < 0.5f && Math.Abs(t.LocalY - y) < 0.5f;

    /// <summary>Drawn where its own coordinates say: no transform moved it.</summary>
    private static bool Untransformed(DrawnText t) => Math.Abs(t.X - t.LocalX) < 0.5f && Math.Abs(t.Y - t.LocalY) < 0.5f;

    /// <summary>Whether the airport map's title is drawn, the airport's name over its two codes at the top right ("HAMAD INTL" at 780,31,
    /// "DOH" at 780,54): it stands there before the map's own names do, and with the airport too far away for any of them to be on the
    /// screen (the arrival to OTHH, 2026-12-25, where the map's range and the runway under the aircraft then read as bare texts).</summary>
    internal static bool HasAirportTitle(IReadOnlyList<DrawnText> texts)
    {
        bool At(float y) => texts.Any(t => t.ColourName == "white" && Untransformed(t) && Math.Abs(t.X - 780) <= 2 && Math.Abs(t.Y - y) <= 2
            && t.Text.Any(char.IsLetter));
        return At(31) && At(54);
    }

    /// <summary>The map's lines from an ND's texts (in the ND's own coordinates), none while neither a map name nor its title is drawn;
    /// every text read here, and the compass labels, are added to <paramref name="used"/>.</summary>
    public static IReadOnlyList<string> Read(IReadOnlyList<DrawnText> texts, ISet<DrawnText> used)
    {
        var named = texts.Where(t => !string.IsNullOrWhiteSpace(t.Text)).ToList();
        var runways = named.Where(t => AtLocal(t, 0, 5)).ToList();
        // Dark yellow (0.71, 0.67, 0.28; grey on old draws): whatever is not a stand, a building or the tower.
        var taxiways = named.Where(t => t.ColourName is not ("cyan" or "green") && AtLocal(t, 0, 0) && !IsPlanRunwayLabel(t)).ToList();
        var cyanNames = named.Where(t => t.ColourName == "cyan" && AtLocal(t, 0, 0)).ToList();
        // A taxiway's name also drawn in cyan is the BTV exit, as in Items: a taxiway, never a building.
        var taxiwayNames = taxiways.Select(t => t.Text.Trim()).ToHashSet(StringComparer.Ordinal);
        if (BtvExitName(texts) is { } exitName && cyanNames.Where(t => t.Text.Trim() == exitName).ToList() is { Count: > 0 } drawn && taxiwayNames.Add(exitName))
            taxiways.AddRange(drawn);
        var buildings = cyanNames.Where(t => !taxiwayNames.Contains(t.Text.Trim())).ToList();
        var landmarks = named.Where(t => t.ColourName == "green" && AtLocal(t, 0, 0)).ToList();
        if (runways.Count + taxiways.Count + buildings.Count == 0 && !HasAirportTitle(named)) return Array.Empty<string>();
        foreach (var exit in cyanNames.Except(buildings)) used.Add(exit);

        var compass = named.Where(t => t.ColourName == "white" && (AtLocal(t, -3, -517) || AtLocal(t, -3, -272))).ToList();
        var (rx, ry) = CircleCentre(compass) ?? (NdCentreX, NdCentreY);
        foreach (var t in compass) used.Add(t);
        // PLAN's compass letters are a scale too.
        foreach (var t in named.Where(IsPlanLetter)) used.Add(t);
        var runwayNames = RunwayNames(named);
        foreach (var (_, _, parts) in runwayNames)
            foreach (var t in parts) used.Add(t);

        var o = new List<string>();
        var airport = named.Where(t => t.ColourName == "white" && Untransformed(t) && t.X >= 560 && t.Y < 70)
            .OrderBy(t => MathF.Round(t.Y / 12)).ThenBy(t => t.X).ToList();
        if (airport.Count > 0)
        {
            // An airport far from the aircraft has its distance under its title: "37" green, "NM" cyan (OTHH on the arrival, 2026-12-25).
            var unit = named.FirstOrDefault(t => t.Text.Trim() == "NM" && t.ColourName == "cyan" && Untransformed(t) && t.X >= 700 && Math.Abs(t.Y - 77) <= 3);
            var far = unit == null ? null : named.FirstOrDefault(t => t.ColourName == "green" && Untransformed(t) && t.X >= 660 && t.X < unit.X
                && Math.Abs(t.Y - unit.Y) <= 2 && t.Text.Trim().All(ch => char.IsDigit(ch) || ch == '.'));
            if (far != null) used.UnionWith(new[] { unit!, far });
            o.Add("Airport: " + string.Join(" ", airport.Select(t => t.Text.Trim())) + (far != null ? $", {far.Text.Trim()} NM" : ""));
        }
        // The box under the map: it moves up with the function panel open (y 757, else 969).
        var position = named.Where(t => t.ColourName == "yellow" && Untransformed(t) && t.Y >= 700).ToList();
        if (position.Count > 0)
            o.Add($"Position: {string.Join(" ", position.Select(t => t.Text.Trim()))}, yellow");
        // Left of the map, its y with the map's center (y 320 with the function panel open, else 537).
        // (Its y moves with the panel, its x never.)
        var range = named.Where(t => t.ColourName == "cyan" && Math.Abs(t.X - t.LocalX) < 0.5f && t.X < 300 && t.Y is >= 250 and < 760
            && t.Text.Trim().All(ch => char.IsDigit(ch) || ch == '.')).ToList();
        if (range.Count > 0)
            o.Add($"Map range: {range[0].Text.Trim()} NM, cyan");
        foreach (var t in airport.Concat(position).Concat(range)) used.Add(t);

        void Names(string label, List<DrawnText> kind, string colour)
        {
            if (kind.Count == 0) return;
            foreach (var t in kind) used.Add(t);
            var nearest = kind.GroupBy(t => t.Text.Trim())
                .Select(g => (Name: g.Key, Distance: g.Min(t => (t.X - rx) * (t.X - rx) + (t.Y - ry) * (t.Y - ry))))
                .OrderBy(n => n.Distance).Select(n => n.Name);
            o.Add(colour.Length > 0 ? $"{label}: {string.Join(", ", nearest)}, {colour}" : $"{label}: {string.Join(", ", nearest)}");
        }
        Names("Runways", runways, runways.Select(t => t.ColourName).Distinct().Count() == 1 ? runways.FirstOrDefault()?.ColourName ?? "" : "");
        var runwayEnds = taxiways.Where(t => t.Text.Trim() == A350LandingExits.RunwayEnd).ToList();
        taxiways = taxiways.Except(runwayEnds).ToList();
        Names("Taxiways", taxiways, taxiways.Select(t => t.ColourName).Distinct().Count() == 1 ? taxiways.FirstOrDefault()?.ColourName ?? "" : "");
        Names(RunwayEnd, runwayEnds, runwayEnds.FirstOrDefault()?.ColourName ?? "");
        Names("Stands and buildings", buildings, "cyan");
        Names("Landmarks", landmarks, "green");
        if (runwayNames.Count > 0)
            o.Add("Runway names: " + (runwayNames.All(r => RunwayNameColour(r.Parts) == "white")
                ? $"{string.Join(", ", runwayNames.Select(r => r.Name))}, white"
                : string.Join("; ", runwayNames.Select(r => $"{r.Name}, {RunwayNameColour(r.Parts)}"))));
        return o;
    }

    /// <summary>The centre of the circle the points lie on (least squares), or null with fewer than three.</summary>
    internal static (float X, float Y)? CircleCentre(IReadOnlyList<DrawnText> points)
    {
        if (points.Count < 3) return null;
        // x² + y² + D x + E y + F = 0, solved for D, E, F by the normal equations.
        double sxx = 0, sxy = 0, syy = 0, sx = 0, sy = 0, sz = 0, sxz = 0, syz = 0;
        int n = points.Count;
        foreach (var p in points)
        {
            double x = p.X, y = p.Y, z = -(x * x + y * y);
            sxx += x * x; sxy += x * y; syy += y * y; sx += x; sy += y; sz += z; sxz += x * z; syz += y * z;
        }
        double[,] a = { { sxx, sxy, sx }, { sxy, syy, sy }, { sx, sy, n } };
        double[] b = { sxz, syz, sz };
        if (Solve3(a, b) is not { } s) return null;
        return ((float)(-s[0] / 2), (float)(-s[1] / 2));
    }

    private static double[]? Solve3(double[,] a, double[] b)
    {
        double Det(double[,] m) =>
            m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0])
            + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
        double d = Det(a);
        if (Math.Abs(d) < 1e-9) return null;
        var r = new double[3];
        for (int c = 0; c < 3; c++)
        {
            var m = (double[,])a.Clone();
            for (int row = 0; row < 3; row++) m[row, c] = b[row];
            r[c] = Det(m) / d;
        }
        return r;
    }
}
