using System.Globalization;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-04, Task F5: the localizer and glideslope deviation on the PFD (<see cref="A350PfdDeviation"/>), read from the
/// diamonds against the scales' dots. The captures: on the ground at the EDDB 06R threshold with LS on and the ILS 109.70 tuned, on the
/// centerline (<c>v2_pfd_cpt_ils_threshold_centerline</c>: the localizer's diamond 1.66 px right of the scale's center, the
/// glideslope's half diamond at the top, the aircraft under the beam) and 15 m left of it (<c>v2_pfd_cpt_ils_threshold_15m_left</c> and
/// the first officer's <c>v2_pfd_fo_ils_threshold_15m_left</c>: the diamond 15.16 px right); at the far end on the centerline, 8 m and
/// 22 m left and right of it (<c>v2_pfd_cpt_ils_far_end_*</c>, the first officer's <c>v2_pfd_fo_ils_far_end_22m_right</c>; no glideslope
/// signal there); in flight on the final approach in LOC and G/S (<c>v2_pfd_cpt_flight2_final_gs_loc</c>: both diamonds within 2.6 px
/// of their centers).</summary>
public class A350PfdDeviationTests
{
    private const string Centerline = "v2_pfd_cpt_ils_threshold_centerline", Left15m = "v2_pfd_cpt_ils_threshold_15m_left",
        FoLeft15m = "v2_pfd_fo_ils_threshold_15m_left", FinalGsLoc = "v2_pfd_cpt_flight2_final_gs_loc";

    private static A350DrawCapture Own(string name) => A350Fixtures.OwnOf(name + ".json", "PFD")!;

    private static IReadOnlyList<string> Read(string name) => A350Pfd.Read(Own(name));

    // The lines carry no "Localizer: " or "Glideslope: " in front (the owner, 2026-12-21, on his approach to KJFK: "so it's just
    // 'More than 2 dots left of localizer'"): each already ends in its beam's name, which is how a line is found.
    private static string? Line(IReadOnlyList<string> lines, bool localizer) =>
        lines.SingleOrDefault(l => localizer ? A350PfdDeviation.IsLocalizer(l) : A350PfdDeviation.IsGlideslope(l));

    [Fact]
    public void The_localizer_reads_on_the_beam_and_left_of_it()
    {
        Assert.Equal("On the localizer", Line(Read(Centerline), localizer: true));
        Assert.Equal("0.2 dots left of localizer", Line(Read(Left15m), localizer: true));
        // The first officer's PFD draws the same diamonds at the same places: it reads the same.
        var captain = Read(Left15m);
        var firstOfficer = Read(FoLeft15m);
        Assert.Equal(Line(captain, localizer: true), Line(firstOfficer, localizer: true));
        Assert.Equal(Line(captain, localizer: false), Line(firstOfficer, localizer: false));
        // In flight in LOC, the diamond 0.94 px left of the center.
        Assert.Equal("On the localizer", Line(Read(FinalGsLoc), localizer: true));
    }

    [Fact]
    public void The_glideslope_reads_on_the_beam_and_off_its_scale()
    {
        Assert.Equal("On the glideslope", Line(Read(FinalGsLoc), localizer: false));
        // On the ground at the threshold the aircraft is under the beam: the half diamond at the scale's top.
        Assert.Equal("More than 2 dots below glideslope", Line(Read(Centerline), localizer: false));
        Assert.Equal("More than 2 dots below glideslope", Line(Read(Left15m), localizer: false));
    }

    // The satellite approach RNAV 34R at OTHH, 2026-12-27: with an FLS the marks are double diamonds, whole or half, on the same scales.
    [Theory]
    [InlineData("intercept", "More than 2 dots left of localizer", "1.3 dots below glideslope")]          // half at 152.7 px, whole at -89.2
    [InlineData("turning_on", "1.4 dots left of localizer", "More than 2 dots below glideslope")]         // whole at 97.9 px, half at -151.6
    [InlineData("go_around", "More than 2 dots right of localizer", "More than 2 dots above glideslope")]  // both halves
    public void A_satellite_approachs_double_diamonds_read_as_the_diamonds_do(string moment, string localizer, string glideslope)
    {
        var lines = Read("v2_unit_inner_left_fls_" + moment);
        Assert.Equal(localizer, Line(lines, localizer: true));
        Assert.Equal(glideslope, Line(lines, localizer: false));
    }

    // Its block draws the units as texts of their own, cyan: the slope's degree sign is a "d", which read as "Selected speed: d, cyan".
    [Fact]
    public void A_satellite_approachs_block_reads_its_slope_in_degrees()
    {
        var lines = Read("v2_unit_inner_left_fls_turning_on");
        Assert.Contains("LS: FLS, OTHH34R 3.0 degrees, 12.5 NM, magenta", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Selected speed: d", StringComparison.Ordinal) || l is "d, cyan" or "nm, cyan");
    }

    // Fix round 1: at the far end of 06R, about 500 m from the localizer's antenna, each whole diamond against the simulator's NAV
    // RADIAL ERROR (on the localizer, on these captures, one dot measured one degree up to 1.08 degrees): its tenths and its side. The aircraft LEFT of the centerline reads "left of localizer".
    [Theory]
    [InlineData("v2_pfd_cpt_ils_far_end_centerline", "0.1 dots right of localizer")]   // -0.1450 degrees, x 347.83
    // x 410.51 is 0.011 px past the 0.75-dot rounding edge (52.5 px), and "0.8" agrees with its truth, +0.7502 degrees: not to be
    // "fixed" by a later constant change.
    [InlineData("v2_pfd_cpt_ils_far_end_8m_left", "0.8 dots left of localizer")]       // +0.7502 degrees, x 410.51
    [InlineData("v2_pfd_cpt_ils_far_end_8m_right", "1.1 dots right of localizer")]     // -1.0770 degrees, x 282.61
    [InlineData("v2_pfd_cpt_flight2_final_full_158kt", "0.2 dots left of localizer")]  // x 368.94: 0.156 dots
    public void A_whole_diamond_reads_its_tenths_and_its_side(string name, string line) =>
        Assert.Equal(line, Line(Read(name), localizer: true));

    // Beyond the scale (22 m off the centerline, about 2.3 and 2.7 degrees): the half diamond at the scale's end, on each side.
    [Theory]
    [InlineData("v2_pfd_cpt_ils_far_end_22m_left", "More than 2 dots left of localizer")]    // +2.3479 degrees, x 506.73
    [InlineData("v2_pfd_cpt_ils_far_end_22m_right", "More than 2 dots right of localizer")]  // -2.6744 degrees, x 209.27
    [InlineData("v2_pfd_fo_ils_far_end_22m_right", "More than 2 dots right of localizer")]
    public void Beyond_its_scale_the_localizer_reads_more_than_2_dots_and_its_side(string name, string line) =>
        Assert.Equal(line, Line(Read(name), localizer: true));

    [Fact]
    public void The_first_officers_side_reads_as_the_captains_beyond_the_scale()
    {
        var captain = Read("v2_pfd_cpt_ils_far_end_22m_right");
        var firstOfficer = Read("v2_pfd_fo_ils_far_end_22m_right");
        Assert.Equal(Line(captain, localizer: true), Line(firstOfficer, localizer: true));
        Assert.Equal(Line(captain, localizer: false), Line(firstOfficer, localizer: false));
    }

    // At the far end there is no glideslope signal (NAV HAS GLIDE SLOPE:3 is 0): the scale's dots are drawn, the localizer's diamond is,
    // the glideslope's is not. No glideslope line is said.
    [Theory]
    [InlineData("v2_pfd_cpt_ils_far_end_centerline")]
    [InlineData("v2_pfd_cpt_ils_far_end_8m_left")]
    [InlineData("v2_pfd_cpt_ils_far_end_22m_right")]
    public void A_glideslope_scale_with_no_diamond_gives_no_glideslope_line(string name)
    {
        var lines = Read(name);
        Assert.Contains(lines, l => A350PfdDeviation.IsLocalizer(l));
        Assert.DoesNotContain(lines, l => A350PfdDeviation.IsGlideslope(l));
    }

    // Fix round 2: on the 06R centerline 56 to 125 m past the threshold, about the glideslope, each glideslope diamond against the
    // simulator's NAV GLIDE SLOPE ERROR. The side is the truth's (negative: the aircraft below); the tenths are dots as drawn, the
    // diamond's distance over 70 px, never degrees (the scale is not linear in degrees).
    [Theory]
    [InlineData("v2_pfd_cpt_ils_rwy_56m", "1.2 dots below glideslope")]   // -0.4991 degrees, y 300.44: 81.56 px above the center
    [InlineData("v2_pfd_cpt_ils_rwy_84m", "On the glideslope")]           // +0.0019 degrees, y 382.34
    [InlineData("v2_pfd_cpt_ils_rwy_100m", "1.0 dots above glideslope")]  // +0.3916 degrees, y 450.53: 68.53 px below
    [InlineData("v2_pfd_cpt_ils_rwy_107m", "1.3 dots above glideslope")]  // +0.5935 degrees, y 474.58: 92.58 px below
    [InlineData("v2_pfd_cpt_ils_rwy_125m", "More than 2 dots above glideslope")]  // +1.2487 degrees, the half diamond at the bottom, y 530.73
    public void A_glideslope_diamond_reads_its_dots_and_the_aircrafts_side(string name, string line)
    {
        var lines = Read(name);
        Assert.Equal(line, Line(lines, localizer: false));
        // The localizer on these captures: +0.023 degrees, x 359.6.
        Assert.Equal("On the localizer", Line(lines, localizer: true));
    }

    [Theory]
    [InlineData("v2_pfd_cpt_ils_rwy_56m", "v2_pfd_fo_ils_rwy_56m")]
    [InlineData("v2_pfd_cpt_ils_rwy_125m", "v2_pfd_fo_ils_rwy_125m")]
    public void The_first_officers_glideslope_reads_as_the_captains(string captainName, string firstOfficerName)
    {
        var captain = Read(captainName);
        var firstOfficer = Read(firstOfficerName);
        Assert.NotNull(Line(captain, localizer: false));
        Assert.Equal(Line(captain, localizer: false), Line(firstOfficer, localizer: false));
        Assert.Equal(Line(captain, localizer: true), Line(firstOfficer, localizer: true));
    }

    // The bottom half diamond (125 m, above the glideslope) moved 10 px in proves nothing: no glideslope line.
    [Fact]
    public void A_half_diamond_off_the_glideslopes_bottom_end_gives_no_line()
    {
        var own = Own("v2_pfd_cpt_ils_rwy_125m");
        static bool Half(DrawnShape s) => s.Kind == "stroke" && Math.Abs(s.X1 - s.X0 - 27.4f) < 0.5f && Math.Abs(s.Y1 - s.Y0 - 20.4f) < 0.5f
            && Math.Abs((s.X0 + s.X1) / 2 - 564) < 0.5f;
        Assert.Single(own.Shapes!, Half);
        var moved = own with { Shapes = own.Shapes!.Select(s => Half(s) ? s with { Y0 = s.Y0 - 10, Y1 = s.Y1 - 10 } : s).ToList() };
        Assert.DoesNotContain(A350Pfd.Read(moved), l => A350PfdDeviation.IsGlideslope(l));
    }

    // A half diamond away from the scale's end (the 22 m left capture's, moved 10 px in) proves nothing: no line.
    [Fact]
    public void A_half_diamond_off_the_scales_end_gives_no_line()
    {
        var own = Own("v2_pfd_cpt_ils_far_end_22m_left");
        static bool Half(DrawnShape s) => s.Kind == "stroke" && Math.Abs(s.X1 - s.X0 - 20.4f) < 0.5f && Math.Abs(s.Y1 - s.Y0 - 27.4f) < 0.5f
            && Math.Abs((s.Y0 + s.Y1) / 2 - 619) < 0.5f;
        Assert.Single(own.Shapes!, Half);
        var moved = own with { Shapes = own.Shapes!.Select(s => Half(s) ? s with { X0 = s.X0 - 10, X1 = s.X1 - 10 } : s).ToList() };
        Assert.DoesNotContain(A350Pfd.Read(moved), l => A350PfdDeviation.IsLocalizer(l));
    }

    // LS off: the scales' dots are not drawn (the climb and the cruise of the flight to EDDB, the ground captures).
    [Theory]
    [InlineData("v2_pfd_cpt_flight2_mach_selected")]
    [InlineData("v2_pfd_cpt_flight2_lined_up_trim_set")]
    [InlineData("v2_pfd_cpt_ground")]
    [InlineData("v2_pfd_cpt_flight_level_2000")]
    public void A_scale_not_drawn_gives_no_deviation_line(string name)
    {
        var lines = Read(name);
        Assert.DoesNotContain(lines, l => A350PfdDeviation.IsLocalizer(l) || A350PfdDeviation.IsGlideslope(l));
    }

    // LS on, the scales drawn, no diamond on either (at 6000 ft in NAV and ALT CST, APPR1 shown, the ILS's DME not yet drawn; stopped on the
    // runway after the landing): what the aircraft draws there is not a deviation, and no line says one.
    [Theory]
    [InlineData("v2_pfd_cpt_flight2_approach_flaps1")]
    [InlineData("v2_pfd_cpt_flight2_stopped_on_runway")]
    public void A_drawn_scale_with_no_diamond_gives_no_line(string name)
    {
        var lines = Read(name);
        Assert.Contains(lines, l => l.StartsWith("LS: ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => A350PfdDeviation.IsLocalizer(l) || A350PfdDeviation.IsGlideslope(l));
    }

    // A second diamond on the localizer's row (the capture's own, moved 20 px right in memory): no reading is proven, so none is said; the
    // glideslope's own diamond still reads.
    [Fact]
    public void Two_diamonds_on_one_scale_give_no_line()
    {
        var own = Own(Left15m);
        static bool LocalizerDiamond(DrawnShape s) => s.Kind == "stroke" && Math.Abs(s.X1 - s.X0 - 42.3f) < 0.5f && Math.Abs(s.Y1 - s.Y0 - 28.2f) < 0.5f
            && Math.Abs((s.Y0 + s.Y1) / 2 - 619) < 0.5f;
        var diamond = Assert.Single(own.Shapes!, LocalizerDiamond);
        var twice = own with { Shapes = own.Shapes!.Append(diamond with { X0 = diamond.X0 + 20, X1 = diamond.X1 + 20 }).ToList() };
        var lines = A350Pfd.Read(twice);
        Assert.DoesNotContain(lines, l => A350PfdDeviation.IsLocalizer(l));
        Assert.Contains("More than 2 dots below glideslope", lines);
        // And with the dots path gone the scales are not proven drawn: neither line.
        var noDots = own with { Shapes = own.Shapes!.Where(s => !(s.Kind == "stroke" && s.X1 - s.X0 > 300 && s.Y1 - s.Y0 > 300
            && Math.Abs(s.X0 - 210.21f) < 0.5f)).ToList() };
        Assert.Equal(own.Shapes!.Count - 1, noDots.Shapes!.Count);
        Assert.DoesNotContain(A350Pfd.Read(noDots), l => A350PfdDeviation.IsLocalizer(l) || A350PfdDeviation.IsGlideslope(l));
    }

    // As 1.2.8 read them: the localizer, the glideslope, then the LS block.
    [Theory]
    [InlineData(Left15m)]
    [InlineData(FinalGsLoc)]
    public void The_deviation_reads_before_the_LS_block(string name)
    {
        var lines = Read(name).ToList();
        int localizer = lines.FindIndex(l => A350PfdDeviation.IsLocalizer(l));
        int glideslope = lines.FindIndex(l => A350PfdDeviation.IsGlideslope(l));
        int ls = lines.FindIndex(l => l.StartsWith("LS: ", StringComparison.Ordinal));
        Assert.True(localizer >= 0 && glideslope == localizer + 1 && ls == glideslope + 1, string.Join(" | ", lines));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_deviation_is_culture_invariant(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var lines = Read(Left15m);
            Assert.Contains("0.2 dots left of localizer", lines);
            Assert.Contains("More than 2 dots below glideslope", lines);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // Output N keeps the two deviation lines and the LS block's: with the deviation read, it says all three.
    [Fact]
    public void Output_n_says_the_deviation_and_the_ls_block() =>
        Assert.Equal("0.2 dots left of localizer. More than 2 dots below glideslope. LS: ILS, 109.70, 0.2 NM. LS course: 064",
            A350Hotkeys.LandingSystem(Read(Left15m)));

    // What a line is found by, now that no label stands in front: the five ways a deviation line ends, and nothing else the PFD says.
    [Theory]
    [InlineData("More than 2 dots left of localizer", true, false)]
    [InlineData("1.1 dots right of localizer", true, false)]
    [InlineData("On the localizer", true, false)]
    [InlineData("0.1 dots above glideslope", false, true)]
    [InlineData("More than 2 dots below glideslope", false, true)]
    [InlineData("On the glideslope", false, true)]
    [InlineData("LS: ILS, 110.90, 16.9 NM", false, false)]
    [InlineData("LS course: 224", false, false)]
    [InlineData("FMA lateral: LOC, green", false, false)]
    [InlineData("FMA vertical: G/S*, green", false, false)]
    public void A_deviation_line_is_known_by_how_it_ends(string line, bool localizer, bool glideslope)
    {
        Assert.Equal(localizer, A350PfdDeviation.IsLocalizer(line));
        Assert.Equal(glideslope, A350PfdDeviation.IsGlideslope(line));
    }
}
