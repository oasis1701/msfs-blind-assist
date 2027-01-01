using System.Globalization;
namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// What the A350's HUD says with a drawn symbol alone, no text beside it (<see cref="A350GroundDisplays.ReadHud"/> reads the rest), in the
/// PFD's words (<see cref="A350PfdSymbols"/>): the speed tape's marks and trend, the energy chevrons and the speed error bar beside the flight
/// path vector, the slip index and the ILS's two scales. Each is a piece of HudElements.png (2048 x 2048), known by where in the picture it
/// starts. The marks' offsets are measured against the PFD recorded in the same seconds, about a hundred pairs of the flights of 2026-12-24
/// to 27: within a knot. A mark off the tape is parked at its end (y 370 or 908) and is not read; the vertical dashes of the chevrons
/// were never drawn and are left out.
/// </summary>
internal static class A350HudSymbols
{
    /// <summary>The speed tape's ends, between which a mark shows.</summary>
    private const float TapeTop = 375, TapeBottom = 900;

    /// <summary>Where the tape's symbols stand: the linear deviation on the altitude tape is the short-term managed speed's dot.</summary>
    private const float SpeedTapeRight = 400;

    /// <summary>The part of a mark that is its speed.</summary>
    private enum At { Middle, Top, Bottom }

    /// <summary>The marks with the knots each stands over its labels' line.</summary>
    private static readonly (string Name, float AtlasX, float AtlasY, At Part, double Offset)[] Marks =
    {
        ("Speed target", 284, 10, At.Middle, 1.9), ("Speed target", 427, 307, At.Middle, 2.0), ("Selected speed", 427, 360, At.Middle, 2.0),
        ("Short-term managed speed", 1316, 70, At.Middle, 2.1), ("Green dot", 339, 21, At.Middle, 2.0),
        ("S speed", 421, 226, At.Middle, 2.1), ("F speed", 421, 264, At.Middle, 2.0), ("VFE next", 121, 28, At.Middle, 1.3),
        ("VMAX", 1938, 316, At.Bottom, 1.7), ("VLS", 1962, 315, At.Top, 1.6), ("V alpha prot", 1983, 316, At.Top, 1.9), ("V alpha max", 2014, 316, At.Top, 1.8),
    };

    /// <summary>The long "=": left of the tape's edge the overspeed protection, right of it, one at each end, the managed descent's margins.</summary>
    private static readonly (float X, float Y) DoubleBar = (78, 29);
    private const float OverspeedX = 188, MarginX = 220;
    private const double OverspeedOffset = 1.3, MarginOffset = 1.9;

    /// <summary>The trend arrow's heads and its zero, the tape's index; longer than this it has reached its end (236 px, 44 kt).</summary>
    private static readonly (float X, float Y) TrendDown = (152, 9), TrendUp = (-168, -25);
    private const float TrendIndexY = 638, TrendMost = 235;
    private const double TrendOffset = 1.85;

    /// <summary>The left chevron. At a steady speed it stands 5 px under the flight path vector's middle, 8 px either way (346 draws).</summary>
    private static readonly (float X, float Y) Chevron = (568, 7);
    private const float ChevronLevel = 5, ChevronSlack = 8;

    /// <summary>The speed error bar's first line, left of the flight path vector's middle: 5.4 px a knot, 102 px at most and 5 at least, which
    /// it keeps on the target.</summary>
    private const float ErrorBarX = -70.8f, ErrorBarPxPerKnot = 5.4f, ErrorBarMost = 101, ErrorBarLeast = 5.4f;

    private static readonly (float X, float Y) RollPointer = (225, 6), Slip = (216, 37);

    /// <summary>The ILS's scales and their marks: a dot is 54 px on both. Off the scale a mark is half: the picture's left half (18 x 25)
    /// and lower half (24 x 18), and each turned round for the other end, its pattern then counting back from its far corner.</summary>
    private static readonly (float X, float Y) LocalizerScale = (1715, 20), LocalizerMark = (1757, 70), LocalizerLeftHalf = (1703, 70),
        LocalizerRightHalf = (-1721, -95), GlideslopeScale = (1996, 20), GlideslopeMark = (1972, 169), GlideslopeLowerHalf = (1972, 239),
        GlideslopeUpperHalf = (-1996, -257);

    /// <summary>The same for an FLS, whose marks are double diamonds: whole 51 x 38 and 37 x 51, the halves 26 x 37 and 37 x 26 (62 recordings
    /// of the approach RNAV 34R at OTHH, 2026-12-27).</summary>
    private static readonly (float X, float Y) FlsLocalizerMark = (1749, 102), FlsLocalizerLeftHalf = (1695, 103), FlsLocalizerRightHalf = (-1721, -140),
        FlsGlideslopeMark = (1922, 160.5f), FlsGlideslopeLowerHalf = (1922, 238.5f), FlsGlideslopeUpperHalf = (-1959, -265);
    private const float DotPx = 54;

    private static float MiddleX(DrawnShape s) => (s.X0 + s.X1) / 2;
    private static float MiddleY(DrawnShape s) => (s.Y0 + s.Y1) / 2;
    private static string Whole(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    private static IEnumerable<DrawnShape> Sprites(A350DrawCapture capture, float atlasX, float atlasY) =>
        (capture.Shapes ?? Array.Empty<DrawnShape>()).Where(s => A350GroundDisplays.IsHudSprite(s, atlasX, atlasY));

    private static DrawnShape? Sprite(A350DrawCapture capture, (float X, float Y) atlas) => Sprites(capture, atlas.X, atlas.Y).FirstOrDefault();

    /// <summary>The first of these pictures the draw holds.</summary>
    private static DrawnShape? First(A350DrawCapture capture, params (float X, float Y)[] atlas) =>
        atlas.Select(a => Sprite(capture, a)).FirstOrDefault(s => s != null);

    /// <summary>The speed tape's marks and trend. <paramref name="knots"/> gives the speed at a height by the labels nearest it.</summary>
    public static IEnumerable<string> SpeedTape(A350DrawCapture capture, Func<float, double> knots)
    {
        static bool Shows(float y) => y > TapeTop && y < TapeBottom;
        foreach (var (name, atlasX, atlasY, part, offset) in Marks)
            if (Sprites(capture, atlasX, atlasY).FirstOrDefault(s => s.X0 < SpeedTapeRight) is { } mark
                && (part switch { At.Top => mark.Y0, At.Bottom => mark.Y1, _ => MiddleY(mark) }) is var y && Shows(y))
                yield return $"{name}: {Whole(knots(y) - offset)}, green";

        var bars = Sprites(capture, DoubleBar.X, DoubleBar.Y).Where(s => Shows(MiddleY(s))).ToList();
        if (bars.FirstOrDefault(s => Math.Abs(s.X0 - OverspeedX) <= 3) is { } over)
            yield return $"Overspeed protection: {Whole(knots(MiddleY(over)) - OverspeedOffset)}, green";
        var ends = bars.Where(s => Math.Abs(s.X0 - MarginX) <= 3).Select(s => knots(MiddleY(s)) - MarginOffset).OrderBy(v => v).ToList();
        if (ends.Count == 2) yield return $"Speed margins: {Whole(ends[0])} to {Whole(ends[1])}, green";
        else if (ends.Count == 1) yield return $"Speed margin: {Whole(ends[0])}, green";

        var up = Sprite(capture, TrendUp);
        if ((up ?? Sprite(capture, TrendDown)) is { } head)
        {
            float tip = up != null ? head.Y0 : head.Y1;
            double to = knots(tip) - TrendOffset;
            string beyond = Math.Abs(tip - TrendIndexY) < TrendMost ? "" : up != null ? " or more" : " or less";
            yield return $"Speed trend: {(up != null ? "increasing" : "decreasing")} to {(to < 30 ? "less than 30 knots" : Whole(to) + " knots" + beyond)}, green";
        }
    }

    /// <summary>The linear deviation's whole dot on the altitude tape, the short-term managed speed's own picture.</summary>
    public static string? LinearDeviation(A350DrawCapture capture, float pxPerFoot) =>
        Sprites(capture, 1316, 70).FirstOrDefault(s => s.X0 > SpeedTapeRight) is { } dot
            ? A350PfdSymbols.DeviationWords((MiddleY(dot) - TrendIndexY) / pxPerFoot) : null;

    /// <summary>What stands beside the flight path vector, and the slip index under the roll pointer.</summary>
    public static IEnumerable<string> Attitude(A350DrawCapture capture, DrawnShape? vector)
    {
        if (vector != null)
        {
            if (Sprite(capture, Chevron) is { } chevron)
            {
                float under = MiddleY(chevron) - MiddleY(vector) - ChevronLevel;
                yield return $"Energy chevrons: {(Math.Abs(under) <= ChevronSlack ? "level with" : under < 0 ? "above" : "below")} the flight path vector, green";
            }
            // From just under the vector's middle down when slower than the target, up when faster.
            if (capture.Shapes?.FirstOrDefault(s => s.Kind == "stroke" && s.Image == 0 && Math.Abs(s.X0 - MiddleX(vector) - ErrorBarX) <= 1.5f
                    && s.X1 - s.X0 < 6 && Math.Abs(s.Y0 - MiddleY(vector)) < 110 && Math.Abs(s.Y1 - MiddleY(vector)) < 110) is { } bar)
            {
                float length = bar.Y1 - bar.Y0;
                string off = Whole(length / ErrorBarPxPerKnot);
                yield return length <= ErrorBarLeast ? "Speed error bar: on the target, green"
                    : $"Speed error bar: {off} {(off == "1" ? "knot" : "knots")}{(length >= ErrorBarMost ? " or more" : "")} {(MiddleY(bar) > MiddleY(vector) ? "below" : "above")} the target, green";
            }
        }
        // Wings level alone: turned with the bank the two are drawn from other corners of the picture.
        if (Sprite(capture, RollPointer) is { } pointer && Sprite(capture, Slip) is { } slip)
        {
            float across = MiddleX(slip) - MiddleX(pointer);
            yield return $"Slip index: {(Math.Abs(across) <= 2 ? "centered" : across > 0 ? "right of center" : "left of center")}, green";
        }
    }

    /// <summary>The localizer and the glideslope, in the PFD's words.</summary>
    public static IEnumerable<string> LandingSystem(A350DrawCapture capture)
    {
        if (Sprite(capture, LocalizerScale) is { } row)
        {
            if (First(capture, LocalizerMark, FlsLocalizerMark) is { } mark) yield return A350PfdDeviation.Said(true, (MiddleX(mark) - MiddleX(row)) / DotPx, false) + ", green";
            else if (First(capture, LocalizerLeftHalf, LocalizerRightHalf, FlsLocalizerLeftHalf, FlsLocalizerRightHalf) is { } half)
                yield return A350PfdDeviation.Said(true, MiddleX(half) - MiddleX(row), true) + ", green";
        }
        if (Sprite(capture, GlideslopeScale) is { } column)
        {
            if (First(capture, GlideslopeMark, FlsGlideslopeMark) is { } mark) yield return A350PfdDeviation.Said(false, (MiddleY(mark) - MiddleY(column)) / DotPx, false) + ", green";
            else if (First(capture, GlideslopeLowerHalf, GlideslopeUpperHalf, FlsGlideslopeLowerHalf, FlsGlideslopeUpperHalf) is { } half)
                yield return A350PfdDeviation.Said(false, MiddleY(half) - MiddleY(column), true) + ", green";
        }
    }
}
