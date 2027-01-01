using System.Globalization;
namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// What the A350's PFD says with a drawn symbol alone, no text beside it (<see cref="A350Pfd"/> reads the rest): on the speed tape the
/// limits' strips, the managed targets, the margins and the trend; round the attitude the flight director, the slip index, the sidestick
/// order, the yaw bar and the tail strike limit; on the heading scale the track and the LS course; at the bottom the gear and the take-off
/// trim. Pure: from the PFD's own capture, in its own coordinates. Every place and size is measured on 2.0.0, over the whole flight
/// OMDB to OTHH of 2026-12-24 (one draw every minute or so) and the captures in flight; the names are 1.2.8's, which had them
/// from the manual. A symbol outside the part of its scale that shows is not on the screen and is not read.
/// </summary>
internal static class A350PfdSymbols
{
    /// <summary>The attitude's centre, and how far off it a symbol may stand and still be centered.</summary>
    private const float CentreX = 358.7f, CentreY = 381.85f, CentredPixels = 4;

    /// <summary>The flight director: the middles of its two bars when centered (x 358.5, y 382.4), and the least that is a command.</summary>
    private const float FdRollCentreX = 358.5f, FdPitchCentreY = 382.4f, FdCentredPixels = 1.5f, PitchPxPerDegree = 8.8f;

    /// <summary>How far right of its place on the heading scale the middle of the track diamond's box stands, and the LS course pin's (parked, the
    /// track is the heading, 356 the index and 358.0 the diamond's middle).</summary>
    private const float HeadingSymbolOffset = 2.0f;

    /// <summary>The trend line's length from which it is drawn no longer (226).</summary>
    private const float TrendMost = 225;

    private static IEnumerable<DrawnShape> Shapes(A350DrawCapture capture) => capture.Shapes ?? Array.Empty<DrawnShape>();

    private static bool Is(DrawnShape s, string kind, string colour, float x0, float w, float h, float slack = 1.5f) =>
        IsAcross(s, kind, colour, x0, w) && Math.Abs(s.Y1 - s.Y0 - h) <= slack;

    /// <summary>A shape of one kind and colour at a fixed place and width, whatever its height.</summary>
    private static bool IsAcross(DrawnShape s, string kind, string colour, float x0, float w) =>
        s.Kind == kind && s.Image == 0 && Math.Abs(s.X0 - x0) <= 1.5f && Math.Abs(s.X1 - s.X0 - w) <= 1 && A350Rgba.NameOf(s.Colour) == colour;

    private static float MiddleX(DrawnShape s) => (s.X0 + s.X1) / 2;
    private static float MiddleY(DrawnShape s) => (s.Y0 + s.Y1) / 2;

    /// <summary>The attitude's yellow (0.94, 0.86, 0.34), which is nearer another name than yellow by its distance alone.</summary>
    private static bool Yellow(DrawnShape s) => s.Colour is { } c && c.R > 0.85f && c.G > 0.8f && c.B < 0.6f;

    private static string Whole(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    // ---- the speed tape

    /// <summary>The speeds the tape's strips end at, each only where its end shows on the tape: VMAX, the foot of the red barber pole at the
    /// top (its border line is drawn to the pixel, its stripes in steps of 12: 340 kt clean); VLS, the top of the thin amber strip; V alpha prot, the
    /// top of the amber and black barber pole under it; V alpha max, the top of the solid red strip under that.</summary>
    public static (double? Vmax, double? Vls, double? AlphaProt, double? AlphaMax) Limits(A350DrawCapture capture, Func<float, double> knots)
    {
        double? At(DrawnShape? s, Func<DrawnShape, float> end) =>
            s is not null && end(s) is var y && y > A350Pfd.SpeedTapeTop + 2 && y < A350Pfd.SpeedTapeBottom ? knots(y) : null;
        var shapes = Shapes(capture).Where(s => s.Y1 - s.Y0 > 2).ToList();
        return (At(shapes.FirstOrDefault(s => IsAcross(s, "stroke", "red", 137.9f, 2.2f)), s => s.Y1 - 0.5f),
            At(shapes.FirstOrDefault(s => IsAcross(s, "stroke", "amber", 125.5f, 10.5f)), s => s.Y0 + 0.5f),
            At(shapes.FirstOrDefault(s => IsAcross(s, "stroke", "amber", 137.5f, 3)), s => s.Y0 + 0.5f),
            At(shapes.FirstOrDefault(s => IsAcross(s, "fill", "red", 126, 15)), s => s.Y0));
    }

    /// <summary>The speed tape's drawn-only symbols. <paramref name="knots"/> gives the speed at a symbol's height.</summary>
    public static IEnumerable<string> SpeedTape(A350DrawCapture capture, Func<float, double> knots)
    {
        static bool Shows(float y) => y >= A350Pfd.SpeedTapeTop && y < A350Pfd.SpeedTapeBottom;
        var shapes = Shapes(capture).ToList();

        var (vmax, vls, prot, max) = Limits(capture, knots);
        if (vmax is { } a) yield return $"VMAX: {Whole(a)}, red";
        if (vls is { } b) yield return $"VLS: {Whole(b)}, amber";
        if (prot is { } c) yield return $"V alpha prot: {Whole(c)}, amber";
        if (max is { } d) yield return $"V alpha max: {Whole(d)}, red";
        // The green "=" above VMAX (350 kt with VMAX 340): where the overspeed protection starts.
        if (shapes.FirstOrDefault(s => Is(s, "stroke", "green", 100, 15, 8)) is { } over && Shows(MiddleY(over)))
            yield return $"Overspeed protection: {Whole(knots(MiddleY(over)))}, green";
        // With flaps 1+F only, a green mark from 210 to 220 kt, the flaps' limit: read as it is drawn, its name not known.
        if (shapes.FirstOrDefault(s => Is(s, "stroke", "green", 126.5f, 9, 50)) is { } mark && (Shows(mark.Y0) || Shows(mark.Y1)))
            yield return $"Speed mark: {Whole(knots(mark.Y1 - 0.5f))} to {Whole(knots(mark.Y0 + 0.5f))}, green";

        // The managed target's triangle (the selected one's shape in magenta). Off the scale the aircraft writes its number, which is a text.
        if (shapes.FirstOrDefault(s => Is(s, "stroke", "magenta", 126.5f, 29, 32.5f)) is { } managed && Shows(MiddleY(managed)))
            yield return $"Speed target: {Whole(knots(MiddleY(managed)))}, magenta";
        // While a speed is selected: the speed the FMS would fly, a dot; half of it at the tape's end while beyond it.
        if (shapes.FirstOrDefault(s => Is(s, "fill", "magenta", 120, 12, 12)) is { } dot && Shows(MiddleY(dot)))
            yield return $"Short-term managed speed: {Whole(knots(MiddleY(dot)))}, magenta";
        else if (shapes.FirstOrDefault(s => Is(s, "fill", "magenta", 117, 18, 9)) is { } half)
            yield return $"Short-term managed speed: {(MiddleY(half) < CentreY ? "above" : "below")} the scale, magenta";
        // The managed descent's margins round the target: a double magenta bar at each end.
        var bars = shapes.Where(s => Is(s, "fill", "magenta", 127, 30, 4)).Select(MiddleY).OrderBy(y => y).ToList();
        var ends = bars.Zip(bars.Skip(1)).Where(p => p.Second - p.First < 10).Select(p => (p.First + p.Second) / 2).Where(Shows).ToList();
        if (ends.Count == 2) yield return $"Speed margins: {Whole(knots(ends[1]))} to {Whole(knots(ends[0]))}, magenta";
        else if (ends.Count == 1) yield return $"Speed margin: {Whole(knots(ends[0]))}, magenta";

        // The trend: a yellow line from the index to the speed in ten seconds, 226 px (47 kt) at most; the tape has no speed under 30.
        if (shapes.FirstOrDefault(s => s.Kind == "stroke" && Yellow(s) && Math.Abs(s.X0 - 106) <= 1.5f && Math.Abs(s.X1 - s.X0 - 4) <= 1 && s.Y1 - s.Y0 > 3) is { } trend)
        {
            bool up = Math.Abs(trend.Y1 - A350Pfd.SpeedSymbolIndexY) < Math.Abs(trend.Y0 - A350Pfd.SpeedSymbolIndexY);
            double to = knots(up ? trend.Y0 + 0.5f : trend.Y1 - 0.5f);
            string beyond = trend.Y1 - trend.Y0 < TrendMost ? "" : up ? " or more" : " or less";
            yield return $"Speed trend: {(up ? "increasing" : "decreasing")} to {(to < 30 ? "less than 30 knots" : Whole(to) + " knots" + beyond)}, yellow";
        }
    }

    // ---- the altitude tape

    /// <summary>The linear deviation on the scale: a whole green dot, 16 px, at the profile's altitude on the tape, whose index is y 382 (the
    /// dot's middle in the managed descent of the flight to OTHH, on the profile). Off the scale it is half a dot with a figure.</summary>
    public static string? LinearDeviation(A350DrawCapture capture, float pxPerFoot) =>
        Shapes(capture).FirstOrDefault(s => Is(s, "fill", "green", 586, 16, 16, 1)) is { } dot ? DeviationWords((MiddleY(dot) - A350Pfd.SpeedSymbolIndexY) / pxPerFoot) : null;

    /// <summary>How far above its descent profile the aircraft is, by the tens of feet a dot can be read to.</summary>
    public static string DeviationWords(double feetAbove)
    {
        double tens = Math.Round(Math.Abs(feetAbove) / 10, MidpointRounding.AwayFromZero) * 10;
        return tens < 20 ? "Linear deviation: on the profile, green" : $"Linear deviation: {Whole(tens)} feet {(feetAbove > 0 ? "above" : "below")} the profile, green";
    }

    /// <summary>The same off the scale, from the figure beside the half dot: hundreds of feet, 99 at most.</summary>
    public static string DeviationFigure(string hundreds, string side) =>
        $"Linear deviation: {int.Parse(hundreds, CultureInfo.InvariantCulture) * 100} feet{(hundreds == "99" ? " or more" : "")}{(side.Length > 0 ? $" {side} the profile" : "")}, green";

    // ---- round the attitude

    /// <summary>The flight director, the slip index, the sidestick order, the yaw bar and the tail strike limit, each while drawn.</summary>
    public static IEnumerable<string> Attitude(A350DrawCapture capture)
    {
        var shapes = Shapes(capture).ToList();
        var green = shapes.Where(s => s.Kind == "fill" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == "green").ToList();

        // Two green bars across the attitude, a bar off its center the command.
        var roll = green.FirstOrDefault(s => s.X1 - s.X0 is > 3 and < 7 && s.Y1 - s.Y0 > 150 && Math.Abs(MiddleX(s) - FdRollCentreX) < 120);
        var pitch = green.FirstOrDefault(s => s.Y1 - s.Y0 is > 3 and < 7 && s.X1 - s.X0 is > 150 and < 220 && Math.Abs(MiddleY(s) - FdPitchCentreY) < 150);
        if (roll is not null || pitch is not null)
        {
            var parts = new List<string>();
            if (pitch is not null && MiddleY(pitch) - FdPitchCentreY is var down && Math.Abs(down) > FdCentredPixels)
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"pitch {Math.Abs(down) / PitchPxPerDegree:0.0} degrees {(down > 0 ? "down" : "up")}"));
            if (roll is not null && MiddleX(roll) - FdRollCentreX is var right && Math.Abs(right) > FdCentredPixels)
                parts.Add(right > 0 ? "roll right" : "roll left");
            yield return $"Flight director: {(parts.Count == 0 ? "centered" : string.Join(", ", parts))}, green";
        }

        // The slip index, the trapezoid under the roll pointer: both turn with the bank about the attitude's center (188 and 166 px from it), so
        // what is off is the angle between them.
        static double Distance(DrawnShape s) => Math.Sqrt(Math.Pow(MiddleX(s) - CentreX, 2) + Math.Pow(MiddleY(s) - CentreY, 2));
        static double Angle(DrawnShape s) => Math.Atan2(MiddleX(s) - CentreX, CentreY - MiddleY(s));
        var yellow = shapes.Where(s => s.Kind == "stroke" && Yellow(s) && s.X1 - s.X0 is > 15 and < 60 && s.Y1 - s.Y0 is > 15 and < 60).ToList();
        var pointer = yellow.FirstOrDefault(s => Distance(s) is > 176 and < 192);
        var slip = yellow.FirstOrDefault(s => Distance(s) is > 154 and < 170);
        if (pointer is not null && slip is not null)
        {
            double across = Distance(slip) * Math.Sin(Angle(slip) - Angle(pointer));
            yield return $"Slip index: {(Math.Abs(across) <= 1.5 ? "centered" : across > 0 ? "right of center" : "left of center")}, yellow";
        }

        // On the ground: the sidestick order's cross, white.
        if (shapes.FirstOrDefault(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == "white"
                && Math.Abs(s.X1 - s.X0 - 53) <= 1.5f && Math.Abs(s.Y1 - s.Y0 - 51) <= 1.5f && s.Y0 is >= 150 and < 560) is { } stick)
        {
            float dx = MiddleX(stick) - CentreX, dy = MiddleY(stick) - CentreY;
            var off = new[] { Math.Abs(dy) > CentredPixels ? dy < 0 ? "up" : "down" : null, Math.Abs(dx) > CentredPixels ? dx > 0 ? "right" : "left" : null }
                .OfType<string>().ToList();
            yield return $"Sidestick order: {(off.Count == 0 ? "centered" : string.Join(" and ", off))}, white";
        }
        // Take-off and landing roll: the yaw bar, two green uprights 10 px apart closed by a short line at their foot.
        if (green.FirstOrDefault(s => Math.Abs(s.X1 - s.X0 - 10) <= 0.5f && s.Y1 - s.Y0 is > 0.5f and < 1.5f && Math.Abs(MiddleX(s) - CentreX) < 150) is { } yaw
            && green.Count(s => s.X1 - s.X0 is > 1.5f and < 2.5f && Math.Abs(s.Y1 - s.Y0 - 69) <= 1.5f && Math.Abs(MiddleX(s) - MiddleX(yaw)) < 7) == 2)
        {
            float dx = MiddleX(yaw) - CentreX;
            yield return $"Yaw bar: {(Math.Abs(dx) <= CentredPixels ? "centered" : dx > 0 ? "right of center" : "left of center")}, green";
        }
        if (shapes.Any(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == "amber" && Math.Abs(s.X1 - s.X0 - 57.1f) <= 1.5f && Math.Abs(s.Y1 - s.Y0 - 31.1f) <= 1.5f))
            yield return "Tail strike pitch limit, amber";
    }

    // ---- the heading scale

    /// <summary>The track's green diamond. <paramref name="degrees"/> gives the heading at a place on the scale.</summary>
    public static double? Track(A350DrawCapture capture, Func<float, double> degrees) =>
        Shapes(capture).FirstOrDefault(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == "green" && Math.Abs(s.X1 - s.X0 - 15.6f) <= 1
            && Math.Abs(s.Y1 - s.Y0 - 20.5f) <= 1 && Math.Abs(s.Y0 - 697.75f) <= 3) is { } diamond ? degrees(MiddleX(diamond) - HeadingSymbolOffset) : null;

    /// <summary>The LS course's magenta pin.</summary>
    public static double? LsCourse(A350DrawCapture capture, Func<float, double> degrees) =>
        Shapes(capture).FirstOrDefault(s => s.Kind == "stroke" && s.Image == 0 && A350Rgba.NameOf(s.Colour) == "magenta" && Math.Abs(s.X1 - s.X0 - 27) <= 1.5f
            && Math.Abs(s.Y1 - s.Y0 - 48) <= 1.5f && Math.Abs(s.Y0 - 700.5f) <= 3) is { } pin ? degrees(MiddleX(pin) - HeadingSymbolOffset) : null;

    // ---- the lower part

    /// <summary>The gear's hatched triangle beside the flaps, and the take-off trim's pointer: green in its band, amber out of it, white (which
    /// says nothing) before the FMS gives a trim.</summary>
    public static IEnumerable<string> LowerPart(A350DrawCapture capture)
    {
        var shapes = Shapes(capture).ToList();
        if (shapes.Any(s => Is(s, "stroke", "green", 113.7f, 54.5f, 31.8f) && Math.Abs(s.Y0 - 977.5f) <= 3))
            yield return "Landing gear: down and locked, green";
        if (shapes.FirstOrDefault(s => s.Kind == "fill" && s.Image == 0 && Math.Abs(s.X0 - 602) <= 1.5f && Math.Abs(s.X1 - s.X0 - 21) <= 1
                && Math.Abs(s.Y1 - s.Y0 - 24) <= 1 && s.Y0 > 760) is { } trim && A350Rgba.NameOf(trim.Colour) is "green" or "amber")
            yield return A350Rgba.NameOf(trim.Colour) == "green"
                ? "Pitch trim: in the take-off range, green" : "Pitch trim: out of the take-off range, amber";
    }
}
