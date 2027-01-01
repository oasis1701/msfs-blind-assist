using System.Globalization;
namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The localizer and glideslope deviation the PFD draws with LS on (plan v2-04 Task F5), read from the PFD's own capture: each scale's diamond against the scale's dots, said
/// where the AIRCRAFT is, as the FBW A380's PFD reading says it ("Glideslope: 1.4 dots above glideslope"), without that reading's
/// label in front since 2026-12-21 ("1.4 dots above glideslope"; the standby display's two lines keep theirs, "Localizer: more than 2 dots right of localizer").
/// <para>Measured on 2.0.0 (EDDB 06R: at the threshold on and 15 m left of the centerline; at the far end on it, 8 m and 22 m left
/// and right of it; on the centerline 56 to 125 m past the threshold, about the glideslope; the final approach in LOC and G/S), in
/// the PFD's own coordinates. The reader says dots as drawn, the diamond's distance from the center over 70 px, never degrees:</para>
/// <list type="bullet">
/// <item>Both scales' dots are one white stroke path whose box is x 210.21 to 571.79, y 234.21 to 626.79 on every capture that draws it:
/// the localizer row's left outer dot and its bottom edge, the glideslope column's top outer dot and its right edge. Each edge is
/// 7.79 px from its dot's middle (the dot's radius and half its stroke, the same on all four), so the outer dots' middles are at
/// x 218.0 (the localizer's left) and y 242.0 (the glideslope's top), the row at y 619.0 and the column at x 564.0.</item>
/// <item>The localizer's center and its dot, from the simulator's truth: on five captures the whole diamond's middle against NAV RADIAL
/// ERROR (+0.0237 degrees at x 359.66, +0.2170 at 373.16, -0.1450 at 347.83, +0.7502 at 410.51, -1.0770 at 282.61) lies on one line,
/// x = 358.0 + 70.0 per degree, every point within 0.03 px, up to 1.08 degrees; between 1.08 and 2.35 degrees nothing is known. So
/// the center is x 358.0 and a dot 70 px; the outer dot's middle, 218.0, is two such dots left of it, and the half diamonds lie
/// 148.73 px either side of 358.0 (middles 506.73 and 209.27). The yellow center mark's edge had suggested 358.5: the truths win.</item>
/// <item>The glideslope's center, from two truths of its own: at NAV GLIDE SLOPE ERROR +0.0019 degrees (84 m past the threshold) the
/// diamond's middle is y 382.34; the two half diamonds, at the top under the beam (y 233.27) and at the bottom above it (530.73, at
/// +1.2487 degrees), are symmetric about 382.00. So y 382.0, 148.73 px to each end as on the localizer.</item>
/// <item>On the glideslope the drawn distance is not proportional to the error. Measured pairs: +0.0019 degrees, 0.34 px; +0.3916,
/// 68.53 px; -0.4991, 81.56 px; +0.5935, 92.58 px; -1.126 and +1.2487, the half diamonds. The two smallest give 175 px a degree,
/// the larger ones fewer. So the reader says dots as drawn and never turns them into degrees.</item>
/// <item>A diamond is one magenta stroke, 42.3 x 28.2 on the localizer's row, 28.2 x 42.3 on the glideslope's column. Beyond its scale
/// the aircraft draws half a diamond at the scale's end, 148.73 px from the center: the localizer's 20.4 wide and 27.4 high (22 m
/// left and right of the centerline at the far end, about 2.3 and 2.7 degrees off), the glideslope's 27.4 wide and 20.4 high.</item>
/// <item>The diamond shows where the BEAM is: 8 m left of the centerline the localizer's diamond stands right of the center, 22 m left
/// its half diamond at the right end; on the ground at the threshold, under the glideslope (the simulator's -1.126 degrees), the
/// glideslope's half diamond is at the top; above the glideslope (positive error) its diamond is below the center, and beyond the
/// scale its half diamond at the bottom end.</item>
/// </list>
/// A scale is read only while its dots are drawn and exactly one magenta stroke of a diamond's size (whole or half, either way
/// turned) sits on its axis; else it says nothing (with LS on and no diamond the aircraft draws something not captured yet).
/// </summary>
public static class A350PfdDeviation
{
    /// <summary>The dots path's box (see the class's summary), and how far a drawn box may lie from it.</summary>
    private const float DotsX0 = 210.21f, DotsY0 = 234.21f, DotsX1 = 571.79f, DotsY1 = 626.79f, DotsWindow = 0.5f;

    /// <summary>How far a dots box's edge lies from its outer dot's middle.</summary>
    private const float DotEdge = 7.79f;

    /// <summary>The localizer's row and the glideslope's column, from the dots' box.</summary>
    private const float LocalizerRowY = DotsY1 - DotEdge, GlideslopeColumnX = DotsX1 - DotEdge;

    /// <summary>The scales' centers, each from the simulator's truths: the localizer's fit, the glideslope's zero-error diamond and its
    /// two half diamonds.</summary>
    private const float LocalizerCenterX = 358.0f, GlideslopeCenterY = 382.0f;

    /// <summary>One dot, 70 px on both scales: the outer dots' 140 px out, over two (the localizer's left: 358.0 - 218.0; the
    /// glideslope's top: 382.0 - 242.0). A count of drawn dots, not of degrees.</summary>
    private const float DotPx = (LocalizerCenterX - (DotsX0 + DotEdge)) / 2;

    /// <summary>A mark: its size along and across its scale, whole and as the half at the scale's end, and where the half's middle lies from
    /// the scale's center.</summary>
    private sealed record Mark(float WholeAlong, float WholeAcross, float HalfAlong, float HalfAcross, float HalfOut);

    /// <summary>An ILS's diamond, on both scales alike (its half 148.73 px out on both of the localizer's sides and the glideslope's top).</summary>
    private static readonly Mark Diamond = new(42.3f, 28.2f, 20.4f, 27.4f, 148.73f);

    /// <summary>The marks each scale can carry. An FLS draws a double diamond on the same scales, its half cut a little further out on the
    /// localizer's than on the glideslope's (54 draws of the approach RNAV 34R at OTHH, 2026-12-27: the halves at x 510.7 and 205.3, y 230.4
    /// and 533.6; on the beam the whole one within 0.5 px of the diamond's center).</summary>
    private static readonly Mark[] LocalizerMarks = { Diamond, new(58.1f, 40.3f, 28.4f, 39.4f, 152.7f) },
        GlideslopeMarks = { Diamond, new(58.1f, 40.3f, 26.3f, 39.3f, 151.6f) };

    /// <summary>How far a mark's size, and the place of its half, may be off.</summary>
    private const float SizeWindow = 1.0f, HalfWindow = 1.0f;

    /// <summary>How far a diamond's middle may lie off its scale's axis (measured 0.00 on every capture).</summary>
    private const float AxisWindow = 1.0f;

    /// <summary>The PFD's localizer and glideslope lines, in that order: none for a scale whose reading the draw does not prove.</summary>
    public static IEnumerable<string> Lines(A350DrawCapture capture)
    {
        var shapes = capture.Shapes ?? Array.Empty<DrawnShape>();
        if (!shapes.Any(IsDotsPath))
            yield break;
        if (Read(shapes, localizer: true) is { } localizer)
            yield return Capital(localizer);
        if (Read(shapes, localizer: false) is { } glideslope)
            yield return Capital(glideslope);
    }

    /// <summary>Whether the receiver an ND names is an LS's: "ILS1", "ILS2".</summary>
    internal static bool IsLsReceiver(string name) => name.StartsWith("ILS", StringComparison.Ordinal);

    /// <summary>Whether it is the FLS, the beam the FMS makes of an approach without one: "FLS" on the PFD and the HUD, "FLS1" and "FLS2" on an
    /// ND. No radio receives it, and where an ILS's block has the frequency it has its slope.</summary>
    internal static bool IsFls(string name) => name.StartsWith("FLS", StringComparison.Ordinal);

    /// <summary>A text of a landing system's block, an FLS's slope with its unit: "3.0 degrees".</summary>
    internal static string BlockText(string system, string text) =>
        IsFls(system) && text.Length == 3 && text[1] == '.' && char.IsDigit(text[0]) && char.IsDigit(text[2]) ? text + " degrees" : text;

    /// <summary>The column of the ND's glideslope scale on ROSE LS. Its diamond is the PFD's, whole or half, at the PFD's heights: 254.5 on
    /// both in v2_pfd_cpt_doh_loc_flaps_2, 381.4 on both in v2_nd_mora_over_top.</summary>
    private const float NdGlideslopeColumnX = 764.0f;

    /// <summary>The glideslope as an ND on ROSE LS draws it (its own capture), in the PFD's words; null with no diamond there.</summary>
    internal static string? NdGlideslope(A350DrawCapture nd) =>
        Read(nd.Shapes ?? Array.Empty<DrawnShape>(), localizer: false, NdGlideslopeColumnX) is { } reading ? Capital(reading) : null;

    // No "Localizer: " or "Glideslope: " in front (the owner, 2026-12-21, after his approach to KJFK 22L: "so it's just 'More than 2
    // dots left of localizer'"): every reading already ends in its beam's name, and the label said it twice.
    private static string Capital(string reading) => char.ToUpperInvariant(reading[0]) + reading[1..];

    /// <summary>Whether a PFD line is the localizer's deviation: it ends as <see cref="Read"/> ends one.</summary>
    public static bool IsLocalizer(string line) => line.EndsWith(" of localizer", StringComparison.Ordinal)
        || line.Equals("On the localizer", StringComparison.Ordinal);

    /// <summary>Whether a PFD line is the glideslope's deviation.</summary>
    public static bool IsGlideslope(string line) => line.EndsWith(" above glideslope", StringComparison.Ordinal)
        || line.EndsWith(" below glideslope", StringComparison.Ordinal) || line.Equals("On the glideslope", StringComparison.Ordinal);

    private static bool IsDotsPath(DrawnShape s) => s.Kind == "stroke" && s.Image == 0 && Is(s.Colour, 0.776f, 0.851f, 0.859f)
        && Math.Abs(s.X0 - DotsX0) <= DotsWindow && Math.Abs(s.Y0 - DotsY0) <= DotsWindow
        && Math.Abs(s.X1 - DotsX1) <= DotsWindow && Math.Abs(s.Y1 - DotsY1) <= DotsWindow;

    private static bool Is(A350Rgba? c, float r, float g, float b) =>
        c is { } k && Math.Abs(k.R - r) < 0.03f && Math.Abs(k.G - g) < 0.03f && Math.Abs(k.B - b) < 0.03f;

    private static bool Sized(DrawnShape s, float w, float h) =>
        Math.Abs(s.X1 - s.X0 - w) <= SizeWindow && Math.Abs(s.Y1 - s.Y0 - h) <= SizeWindow;

    /// <summary>One scale's reading, or null: the diamond's offset from the center along the scale (right or down positive).</summary>
    private static string? Read(IReadOnlyList<DrawnShape> shapes, bool localizer, float glideslopeColumnX = GlideslopeColumnX)
    {
        var marks = localizer ? LocalizerMarks : GlideslopeMarks;
        // Every magenta stroke of a mark's size, whole or half, either way turned, whose middle sits on this scale's axis.
        var onAxis = shapes.Where(s => s.Kind == "stroke" && s.Image == 0 && Is(s.Colour, 1, 0.47f, 0.91f)
            && marks.Any(m => Sized(s, m.WholeAlong, m.WholeAcross) || Sized(s, m.WholeAcross, m.WholeAlong)
                || Sized(s, m.HalfAlong, m.HalfAcross) || Sized(s, m.HalfAcross, m.HalfAlong))
            && (localizer ? Math.Abs((s.Y0 + s.Y1) / 2 - LocalizerRowY) : Math.Abs((s.X0 + s.X1) / 2 - glideslopeColumnX)) <= AxisWindow).ToList();
        if (onAxis.Count != 1)
            return null;
        var d = onAxis[0];
        float offset = localizer ? (d.X0 + d.X1) / 2 - LocalizerCenterX : (d.Y0 + d.Y1) / 2 - GlideslopeCenterY;
        bool Lies(float along, float across) => localizer ? Sized(d, along, across) : Sized(d, across, along);
        if (marks.Any(m => Lies(m.HalfAlong, m.HalfAcross) && Math.Abs(Math.Abs(offset) - m.HalfOut) <= HalfWindow))
            return Words(localizer, offset, beyond: true);
        return !marks.Any(m => Lies(m.WholeAlong, m.WholeAcross)) || Math.Abs(offset) > 2 * DotPx + AxisWindow ? null
            : Words(localizer, offset / DotPx, beyond: false);
    }

    /// <summary>A line of the same words for a display that draws the scale its own way (the HUD): how many dots the diamond stands right of or
    /// under its scale's center, or, beyond the scale, on which side.</summary>
    internal static string Said(bool localizer, double dots, bool beyond) => Capital(Words(localizer, dots, beyond));

    /// <summary>The diamond is the beam: right of the center the aircraft is left of the localizer, below it the aircraft is above the glideslope.</summary>
    private static string Words(bool localizer, double dots, bool beyond)
    {
        string side = localizer ? (dots > 0 ? "left of localizer" : "right of localizer") : (dots > 0 ? "above glideslope" : "below glideslope");
        return beyond ? "more than 2 dots " + side
            : Math.Abs(dots) < 0.05 ? (localizer ? "on the localizer" : "on the glideslope")
            : $"{Math.Abs(dots).ToString("0.0", CultureInfo.InvariantCulture)} dots {side}";
    }
}
