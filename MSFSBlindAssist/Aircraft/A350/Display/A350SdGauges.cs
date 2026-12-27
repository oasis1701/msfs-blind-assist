using System.Globalization;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The system pages' gears, doors, spoilers, rudder, brake pressure and accumulators: drawn as shapes alone, each read into one
/// line of its own (2026-12-25, measured on the flight of 2026-12-24 and at OTHH, with the scales the aircraft's own page draws).</summary>
public static partial class A350SdSymbols
{
    private const float JointMin = 10, JointMax = 14;

    /// <summary>A door's or an outlet valve's joint: the 12 px ring its leaf turns about.</summary>
    private static bool IsJoint(DrawnShape s, float x, float y) =>
        IsRing(s, JointMin, JointMax) && Math.Abs(A350ShapeReader.Centre(s).X - x) <= Tolerance && Math.Abs(A350ShapeReader.Centre(s).Y - y) <= Tolerance;

    /// <summary>A leaf turning about a joint: closed with its box centred at <paramref name="closed"/>, open with it anywhere else from
    /// the same joint. Null with no joint, no leaf or more than one.</summary>
    private static (bool Closed, string Colour)? Leaf(IReadOnlyList<DrawnShape> shapes, (float X, float Y) joint, (float X, float Y) closed)
    {
        const float Shortest = 30, Longest = 100, Reach = 6;
        var ring = shapes.FirstOrDefault(s => IsJoint(s, joint.X, joint.Y));
        if (ring == null) return null;
        var leaves = shapes.Where(s => s.Kind == "stroke" && ColourOf(s) == ColourOf(ring) && !IsRing(s, 0, JointMax)
            && MathF.Sqrt(A350ShapeReader.Width(s) * A350ShapeReader.Width(s) + A350ShapeReader.Height(s) * A350ShapeReader.Height(s)) is >= Shortest and <= Longest
            && Math.Min(Math.Abs(s.X0 - joint.X), Math.Abs(s.X1 - joint.X)) <= Reach
            && Math.Min(Math.Abs(s.Y0 - joint.Y), Math.Abs(s.Y1 - joint.Y)) <= Reach).ToList();
        if (leaves.Count != 1) return null;
        var (x, y) = A350ShapeReader.Centre(leaves[0]);
        return (Math.Abs(x - closed.X) <= Tolerance && Math.Abs(y - closed.Y) <= Tolerance, ColourOf(ring));
    }

    // Outlet valve, COND's (the avionics' two skin valves, each cargo hold's outlet), proven on v2_sd_cond_stand / _engines (the skin
    // valves, open on the stand and shut along the skin with an engine running) and v2_sd_cond_smoke_cargo (the holds', green and open,
    // amber and shut by the smoke).
    private static (string, string, string?) Outlet(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes) =>
        Leaf(shapes, (place.X, place.Y), place.Boxes![0]) is { } leaf ? (leaf.Closed ? "closed" : "open", leaf.Colour, null) : Unknown("no leaf at its joint");

    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) LabelledOutlet(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes,
        IReadOnlyList<DrawnText> texts)
    {
        var (state, colour, why) = Outlet(place, shapes);
        return why != null ? ("", Array.Empty<A350Rect>(), why) : ($"{state}, {colour}", LabelsSaid(place, texts, amberSaid: false).ToList(), null);
    }

    // Outflow valve, CAB PRESS's two: a leaf of 40 px about a joint, flat to the left while shut (v2_sd_press_ditching), upright fully
    // open (_apu, on the stand), between them while it holds the cabin (_air: nearly shut). The page draws its scale and no figure: the
    // part of its quarter turn is said, to 5 percent.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) Outflow(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes)
    {
        const float Length = 40, Stroke = 4;
        var none = Array.Empty<A350Rect>();
        var joint = shapes.FirstOrDefault(s => IsJoint(s, place.X, place.Y));
        if (joint == null) return ("", none, null);
        var leaves = shapes.Where(s => s.Kind == "stroke" && ColourOf(s) == ColourOf(joint) && !IsRing(s, 0, JointMax)
            && Math.Abs(s.X1 - place.X) <= 6 && Math.Abs(s.Y1 - place.Y) <= 6)
            .Select(s => (X: Math.Max(0, A350ShapeReader.Width(s) - Stroke), Y: Math.Max(0, A350ShapeReader.Height(s) - Stroke)))
            .Where(l => Math.Abs(MathF.Sqrt(l.X * l.X + l.Y * l.Y) - Length) <= 5).ToList();
        if (leaves.Count != 1) return ("", none, leaves.Count == 0 ? "no leaf at its joint" : "two leaves");
        // "Closed" and "fully open" only for a leaf that lies flat or upright: one that rounds there while it still regulates is "nearly".
        const float Flat = 0.5f;
        string said = Part(MathF.Atan2(leaves[0].Y, leaves[0].X) * 2 / MathF.PI, "closed") switch
        {
            "closed" => leaves[0].Y > Flat ? "nearly closed" : "closed",
            "full" => leaves[0].X > Flat ? "nearly fully open" : "fully open",
            var part => "open " + part,
        };
        return ($"{said}, {ColourOf(joint)}", none, null);
    }

    // Reservoir, HYD's: a glass 28 by 142 px with its level a fill from the foot, beside it the green normal range and the amber low one.
    // It has no figure: the part of the glass is said, to 5 percent, and the range the level stands beside.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) Reservoir(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes,
        IReadOnlyList<DrawnText> texts)
    {
        const float Width = 28, Height = 142, Edge = 1;
        var none = Array.Empty<A350Rect>();
        var glass = shapes.FirstOrDefault(s => s.Kind == "stroke" && ColourOf(s) == "white" && Near(s, place)
            && Math.Abs(A350ShapeReader.Width(s) - Width) <= 2 && Math.Abs(A350ShapeReader.Height(s) - Height) <= 2);
        if (glass == null) return ("", none, null);
        var fills = shapes.Where(s => s.Kind == "fill" && s.Y1 <= glass.Y1 + Edge && s.Y0 >= glass.Y0 - Edge).ToList();
        var levels = fills.Where(s => Math.Abs(s.X0 - glass.X0) <= 3 && Math.Abs(s.X1 - glass.X1) <= 3 && Math.Abs(s.Y1 - glass.Y1) <= 3).ToList();
        // A glass without a level is said, never left out: what an empty reservoir draws is not recorded, and it is the case that matters.
        if (levels.Count == 0) return ("no level drawn", LabelsSaid(place, texts, amberSaid: false).ToList(), null);
        if (levels.Count != 1) return ("", none, "two levels");
        string part = Part((levels[0].Y1 - levels[0].Y0) / (Height - 2 * Edge), "empty");
        string range = fills.FirstOrDefault(s => s.X0 > glass.X1 - 5 && s.X0 < glass.X1 && s.X1 > glass.X1 && s.Y0 <= levels[0].Y0 && levels[0].Y0 <= s.Y1) is { } beside
            ? $", in the {ColourOf(beside)} range" : "";
        return ($"{part}, {ColourOf(levels[0])}{range}", LabelsSaid(place, texts, amberSaid: false).ToList(), null);
    }

    // The cabin's vertical speed target, CAB PRESS's in MAN: a cyan ring on the scale's rim, 95 px about the place, 0 to its left and 44.8
    // degrees a thousand feet a minute, held at 2000 beyond the scale (measured at eight targets, OTHH 2026-12-25). It has no figure.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) SpeedTarget(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes)
    {
        const float Rim = 95, AtZero = 1.8f, DegreesPerThousand = 44.8f;
        var none = Array.Empty<A350Rect>();
        var rings = shapes.Where(s => ColourOf(s) == "cyan" && IsRing(s, JointMin, JointMax)).Select(s => A350ShapeReader.Centre(s))
            .Select(c => (X: place.X - c.X, Y: place.Y - c.Y)).Where(c => Math.Abs(MathF.Sqrt(c.X * c.X + c.Y * c.Y) - Rim) <= 4).ToList();
        if (rings.Count != 1) return ("", none, rings.Count == 0 ? null : "two marks on its scale");
        int target = (int)Math.Round((MathF.Atan2(rings[0].Y, rings[0].X) * 180 / MathF.PI - AtZero) / DegreesPerThousand * 20) * 50;
        string figure = target >= 2000 ? "2000 FT/MIN or more" : target <= -2000 ? "-2000 FT/MIN or less" : FormattableString.Invariant($"{target} FT/MIN");
        return ($"{figure}, cyan", none, null);
    }

    // Gear, WHEEL's: a triangle of three struts while the gear is down, nothing while it is not; its doors each a leaf from its joint
    // (v2_sd_wheel_gear_down, _gear_up, _gear_moving: the doors open and no triangle). The aircraft draws the triangle red or amber for a
    // gear not locked down or up (its own page's two faults, never recorded): "not locked", with the colour as drawn.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) Gear(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes)
    {
        const float Width = 68, Height = 29;
        var none = Array.Empty<A350Rect>();
        var joints = place.Boxes!;
        var doors = new List<(bool Closed, string Colour)>();
        for (int i = 0; i < joints.Count; i += 2)
            if (Leaf(shapes, joints[i], joints[i + 1]) is { } door) doors.Add(door);
        var struts = shapes.Where(s => s.Kind == "stroke" && Near(s, place) && Math.Abs(A350ShapeReader.Width(s) - Width) <= Tolerance
            && Math.Abs(A350ShapeReader.Height(s) - Height) <= Tolerance).ToList();
        if (struts.Count > 1) return ("", none, "two triangles");
        string? down = struts.Count == 0 ? null : ColourOf(struts[0]) is "green" ? "down, green" : "not locked, " + ColourOf(struts[0]);
        // Doors not drawn as known (an amber XX in their place when the gear system does not know them) take nothing from the gear itself.
        if (doors.Count * 2 < joints.Count)
            return down != null ? (doors.Count == 0 ? down : down + "; one door not read", none, null) : ("", none, doors.Count == 0 ? null : "a door not drawn as known");
        string gear = down ?? (doors.All(d => d.Closed) ? "up" : "in transit");
        string Of((bool Closed, string Colour) d) => $"{(d.Closed ? "closed" : "open")}, {d.Colour}";
        string door1 = doors.Count == 1 ? "door " + Of(doors[0])
            : doors[0] == doors[1] ? "doors " + Of(doors[0]) : $"left door {Of(doors[0])}, right door {Of(doors[1])}";
        return ($"{gear}; {door1}", none, null);
    }

    // Spoilers, F/CTL's and WHEEL's, seven a wing, 1 the innermost: each a grey scale with a fill rising from its foot, the fill's colour
    // the spoiler's (v2_sd_fctl_spoilers: half the lever with a roll to the left; v2_sd_wheel_landed: every one full; _fctl_apu: those with
    // no hydraulic pressure amber, all down). The scale's own height changes with the flight phase, so a fill is said as a part of it.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) Spoilers(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes)
    {
        const float Slack = 2;
        var none = Array.Empty<A350Rect>();
        var said = new List<(int First, int Last, string What)>();
        for (int i = 0; i < place.Boxes!.Count; i++)
        {
            var (x, y) = place.Boxes[i];
            bool OfItsWidth(DrawnShape s) => s.Kind == "fill" && Math.Abs(s.X0 - x) <= Slack && Math.Abs(A350ShapeReader.Width(s) - place.Width) <= Slack;
            var scale = shapes.FirstOrDefault(s => OfItsWidth(s) && ColourOf(s) == "grey" && Math.Abs(s.Y0 - y) <= Slack && A350ShapeReader.Height(s) >= 15);
            if (scale == null) return ("", none, i == 0 && said.Count == 0 ? null : $"spoiler {i + 1} has no scale");
            var fill = shapes.FirstOrDefault(s => OfItsWidth(s) && ColourOf(s) != "grey" && Math.Abs(s.Y1 - scale.Y1) <= Slack && s.Y0 >= scale.Y0 - Slack);
            if (fill == null) return ("", none, $"spoiler {i + 1} has no bar");
            string what = $"{Part(A350ShapeReader.Height(fill) / A350ShapeReader.Height(scale), "retracted")}, {ColourOf(fill)}";
            if (said.Count > 0 && said[^1].What == what) said[^1] = said[^1] with { Last = i + 1 };
            else said.Add((i + 1, i + 1, what));
        }
        if (said.Count == 1) return (said[0].What, none, null);
        // "7 at 10 percent": two figures never follow each other bare.
        return (string.Join("; ", said.Select(s => (s.First == s.Last ? $"{s.First}" : s.Last == s.First + 1 ? $"{s.First} and {s.Last}" : $"{s.First} to {s.Last}")
            + (char.IsAsciiDigit(s.What[0]) ? " at " : " ") + s.What)), none, null);
    }

    /// <summary>A part of a scale as said: <paramref name="zero"/>, "full", or the nearest five percent between.</summary>
    private static string Part(float part, string zero)
    {
        int percent = (int)Math.Round(part * 20) * 5;
        return percent <= 0 ? zero : percent >= 100 ? "full" : FormattableString.Invariant($"{percent} percent");
    }

    // Rudder, F/CTL's: the bar on its flat scale, 120 px wide about its middle mark, as a surface's upright one
    // (v2_sd_fctl_spoilers: to the left; v2_sd_fctl_airborne: to the right).
    private static (string, string, string?) Rudder(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes)
    {
        const float Half = 60, High = 20, Mark = 2;
        var bars = shapes.Where(s => s.Kind == "fill" && StateColours.Contains(ColourOf(s)) && Math.Abs(A350ShapeReader.Height(s) - High) <= MarkSlack
            && Math.Abs(A350ShapeReader.Centre(s).Y - place.Y) <= place.Tolerance && s.X0 >= place.X - Half - MarkSlack && s.X1 <= place.X + Half + MarkSlack).ToList();
        if (bars.Count != 1) return Unknown(bars.Count == 0 ? "no bar" : "two bars");
        return Off(place.X - bars[0].X0, bars[0].X1 - place.X, Half, Mark, "left", "right") is { } said
            ? (said, ColourOf(bars[0]), null) : Unknown("a bar not from the middle mark");
    }

    /// <summary>A bar from a scale's middle mark: "neutral" on it, else the way it runs and how far ("up 55 percent"); null for a bar that
    /// starts elsewhere. <paramref name="before"/> and <paramref name="after"/>: its reach either side of the mark.</summary>
    private static string? Off(float before, float after, float half, float mark, string one, string other)
    {
        float reach = Math.Max(before, after);
        if (Math.Abs(Math.Min(before, after) - mark) > MarkSlack) return null;
        string part = Part((reach - mark) / (half - mark), "neutral");
        string way = before > after ? one : other;
        return reach - mark <= MarkSlack || part == "neutral" ? "neutral" : part == "full" ? $"full {way}" : $"{way} {part}";
    }

    /// <summary>A gauge's marks, each a figure (thousand PSI) at its place on the scale, read between two of them.</summary>
    private static float Between((float At, float Figure)[] marks, float at)
    {
        for (int i = 1; i < marks.Length; i++)
            if (at <= marks[i].At || i == marks.Length - 1)
                return marks[i - 1].Figure + (Math.Clamp(at, marks[0].At, marks[^1].At) - marks[i - 1].At)
                    / (marks[i].At - marks[i - 1].At) * (marks[i].Figure - marks[i - 1].Figure);
        return marks[0].Figure;
    }

    private static string Psi(float thousands, int step) =>
        FormattableString.Invariant($"{(int)Math.Round(thousands * 1000 / step) * step} PSI");

    // Brake pressure, WHEEL's: two upright bars on a scale marked 0, 1, 2, 3 and 3.5 thousand PSI, its marks not evenly apart (own y 454,
    // 395, 381, 365, 356). The two bars are drawn as one fill, whose box is the taller's: with the pedals at 2200 and 1100 PSI (OTHH,
    // 2026-12-25) it ended at 2100, so this is the higher side's.
    private static readonly (float At, float Figure)[] BrakeMarks = { (0, 0), (59, 1), (73, 2), (89, 3), (98, 3.5f) };

    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) BrakePressure(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes,
        IReadOnlyList<DrawnText> texts)
    {
        const float Foot = 454, Left = 611, Width = 97;
        var none = Array.Empty<A350Rect>();
        if (!shapes.Any(s => s.Kind == "stroke" && Near(s, place))) return ("", none, null);
        var bars = shapes.Where(s => s.Kind == "fill" && Math.Abs(s.X0 - Left) <= 2 && Math.Abs(A350ShapeReader.Width(s) - Width) <= 2
            && Math.Abs(s.Y1 - Foot) <= 2).ToList();
        if (bars.Count != 1) return ("", none, "no bars on its scale");
        return ($"{Psi(Between(BrakeMarks, Foot - bars[0].Y0), 100)}, {ColourOf(bars[0])}", TextsSaid(texts, "BRAKES", "X 1000 PSI"), null);
    }

    // An accumulator's gauge, WHEEL's: a white needle on an arc of 81 px about the place, 0 at 206 degrees, the lower mark (its figure
    // drawn: 1.6, the A350-1000's 1.8) at 255, 3 at 298 and 3.5 at 334; amber from 0 to the lower mark, green from 3. Checked at OTHH on
    // 2026-12-25: the needle at 316 degrees with the accumulator at 0.929 of 3500 PSI.
    private static (string Said, IReadOnlyList<A350Rect> Covers, string? Unread) Accumulator(A350SymbolPlace place, IReadOnlyList<DrawnShape> shapes,
        IReadOnlyList<DrawnText> texts)
    {
        const float ArcRadius = 81, NeedleMax = 18;
        var none = Array.Empty<A350Rect>();
        string label = place.Name[..1] + " ACCU";
        if (!texts.Any(t => Drawn(t) && A350SdText.Clean(t.Text) == label && Math.Abs(t.X - place.X) <= 60 && Math.Abs(t.Y - place.Y) <= 60)) return ("", none, null);
        var needles = shapes.Where(s => s.Kind == "stroke" && ColourOf(s) == "white" && A350ShapeReader.Width(s) <= NeedleMax && A350ShapeReader.Height(s) <= NeedleMax)
            .Select(s => A350ShapeReader.Centre(s)).Select(c => (X: c.X - place.X, Y: c.Y - place.Y))
            .Where(c => MathF.Sqrt(c.X * c.X + c.Y * c.Y) is > ArcRadius - 8 and < ArcRadius + 8).ToList();
        if (needles.Count != 1) return ("", none, needles.Count == 0 ? "no needle" : "two needles");
        float angle = (MathF.Atan2(needles[0].Y, needles[0].X) * 180 / MathF.PI + 360) % 360;
        float low = texts.Where(t => Drawn(t) && Math.Abs(t.X - (place.X - 55)) <= 10 && Math.Abs(t.Y - (place.Y - 94)) <= 10)
            .Select(t => float.TryParse(A350SdText.Clean(t.Text), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0).FirstOrDefault(f => f > 0);
        if (low <= 0) return ("", none, "no figure at its lower mark");
        float turn = angle * MathF.PI / 180, x = place.X + ArcRadius * MathF.Cos(turn), y = place.Y + ArcRadius * MathF.Sin(turn);
        string zone = shapes.Where(s => s.Kind == "stroke" && ColourOf(s) is "green" or "amber" or "red" && s.X0 - 3 <= x && x <= s.X1 + 3 && s.Y0 - 3 <= y && y <= s.Y1 + 3)
            .Select(ColourOf).FirstOrDefault() is { } c2 ? ", " + c2 : "";
        return (Psi(Between(new[] { (206f, 0f), (255f, low), (298f, 3f), (334f, 3.5f) }, angle), 50) + zone,
            texts.Where(t => Drawn(t) && A350SdText.Clean(t.Text) == label && Math.Abs(t.X - place.X) <= 60 && Math.Abs(t.Y - place.Y) <= 60).Select(Around).ToList(), null);
    }

    private static IReadOnlyList<A350Rect> TextsSaid(IReadOnlyList<DrawnText> texts, params string[] said) =>
        texts.Where(t => Drawn(t) && said.Contains(A350SdText.Clean(t.Text))).Select(Around).ToList();

    private static A350SymbolPlace GearPlace(string name, float x, float y, params (float X, float Y)[] doors) =>
        new(A350SymbolKind.Gear, name, x, y) { Boxes = doors };

    /// <summary>WHEEL's shapes alike on both variants: the spoilers over the wing, each gear with its doors, the brakes' pressure and the
    /// accumulators.</summary>
    private static A350SymbolPlace[] WheelGauges => new[]
    {
        SpoilerPlace("Left spoilers", 13, (303, 290), (282, 290), (250, 284), (227, 284), (204, 284), (182, 284), (159, 284)),
        SpoilerPlace("Right spoilers", 13, (352, 290), (373, 290), (405, 284), (428, 284), (450, 284), (473, 284), (495, 284)),
        GearPlace("Nose gear", 270, 452, (219, 433), (247, 433), (320, 433), (293, 433)),
        GearPlace("Left main gear", 123, 556, (173, 537), (122, 537)), GearPlace("Right main gear", 417, 556, (367, 537), (418, 537)),
        new A350SymbolPlace(A350SymbolKind.BrakePressure, "Brake pressure", 659, 405),
        new A350SymbolPlace(A350SymbolKind.Accumulator, "Yellow accumulator", 646, 647),
        new A350SymbolPlace(A350SymbolKind.Accumulator, "Green accumulator", 646, 873),
    };

    /// <summary>A wing's spoilers by their scales' top left corners, 1 the innermost.</summary>
    private static A350SymbolPlace SpoilerPlace(string name, float width, params (float X, float Y)[] boxes) =>
        new(A350SymbolKind.Spoilers, name, boxes[0].X, boxes[0].Y) { Boxes = boxes, Width = width };

    /// <summary>A valve on a skin or a hold's wall (<see cref="Outlet"/>): its joint, and the centre of its leaf's box while shut.</summary>
    private static A350SymbolPlace OutletPlace(string name, float x, float y, float closedX, float closedY) =>
        new(A350SymbolKind.Outlet, name, x, y) { Boxes = new[] { (closedX, closedY) } };
}
