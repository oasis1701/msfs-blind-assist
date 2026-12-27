using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

// The ND's VOR and localizer bars and its bearing pointers (the stand at OMDB, 2026-12-25, against the cockpit's own ND). The draw holds only
// the box round each, so they are read from the simulator's values the aircraft draws them from.
public class A350NdBeamsTests
{
    private const string Vor = "v2_nd_gate_rose_vor_165", Ls = "v2_nd_gate_rose_ls", Adf = "v2_nd_gate_rose_vor_adf1";

    private static A350DrawCapture Nd(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "ND")!;

    /// <summary>The values as MSFSBA streams them at gate B1: radio 1's and 2's VOR, the LS on radio 3, and where the aircraft is.</summary>
    private static Dictionary<string, double> Streamed(double error1 = 3.177, double relative1 = 139.057, double has1 = 1, double errorLs = 36.695, double hasLs = 1) => new()
    {
        ["A350_AVAR_NAV_HAS_NAV_1"] = has1, ["A350_AVAR_NAV_RADIAL_ERROR_1"] = error1, ["A350_AVAR_NAV_RELATIVE_BEARING_TO_STATION_1"] = relative1,
        ["A350_AVAR_NAV_HAS_NAV_2"] = 1, ["A350_AVAR_NAV_RADIAL_ERROR_2"] = -7.5, ["A350_AVAR_NAV_RELATIVE_BEARING_TO_STATION_2"] = -29.3,
        ["A350_AVAR_NAV_HAS_LOCALIZER_3"] = hasLs, ["A350_AVAR_NAV_RADIAL_ERROR_3"] = errorLs,
        ["A350_AVAR_PLANE_LATITUDE_0"] = 25.2541, ["A350_AVAR_PLANE_LONGITUDE_0"] = 55.3502,
        ["A350_AVAR_PLANE_HEADING_DEGREES_MAGNETIC_0"] = 29.1206, ["A350_AVAR_MAGVAR_0"] = 2.23447,
    };

    /// <summary>ADF 1 on LEN, ADF 2 on ABM, as the simulator gives their places.</summary>
    private static readonly A350AdfStations Tuned = A350AdfStations.Of(26.530695, 54.833332, 25.878, 55.022804);

    private static A350NdBeams Beams(Dictionary<string, double> values, A350AdfStations? adf = null) =>
        new(k => values.TryGetValue(k, out var v) ? v : null, adf);

    // Each error as the simulator had it with that course set; the cockpit's bar stood on the other side than the aircraft is on, as seen
    // along the course.
    [Theory]
    [InlineData(3.177, "0.6 dots left of course")]              // course 165
    [InlineData(-1.823, "0.4 dots right of course")]            // course 170
    [InlineData(48.177, "More than 2 dots left of course")]     // course 120
    [InlineData(178.177, "0.4 dots left of course")]            // course 350: the bearing's other end, the same side
    [InlineData(-178.177, "0.4 dots right of course")]
    [InlineData(0.1, "On course")]
    public void The_vor_bar_is_said_in_dots_as_the_pfd_says_a_beam(double error, string said) =>
        Assert.Equal(said, Beams(Streamed(error1: error)).BarLine("VOR1"));

    [Fact]
    public void Each_receiver_has_its_own_bar()
    {
        var beams = Beams(Streamed(errorLs: -0.42));
        Assert.Equal("1.5 dots right of course", beams.BarLine("VOR2"));
        Assert.Equal("0.4 dots right of localizer", beams.BarLine("ILS1"));
        Assert.Equal("0.4 dots right of localizer", beams.BarLine("ILS2"));
        Assert.Equal("On the localizer", Beams(Streamed(errorLs: 0.02)).BarLine("ILS2"));
        Assert.Null(beams.BarLine("ADF1"));
    }

    [Fact]
    public void A_radio_that_receives_nothing_or_is_unread_has_no_bar_and_no_pointer()
    {
        var none = Beams(Streamed(has1: 0, hasLs: 0));
        Assert.Null(none.BarLine("VOR1"));
        Assert.Null(none.PointerWords("VOR1"));
        Assert.Null(none.BarLine("ILS2"));
        Assert.Null(none.PointerWords("ADF1"));
        var unread = Beams(new(), Tuned);
        Assert.Null(unread.BarLine("VOR1"));
        Assert.Null(unread.PointerWords("VOR2"));
        Assert.Null(unread.PointerWords("ADF1"));
        Assert.Null(Beams(Streamed()).PointerWords("ADF1"));   // not asked yet
        Assert.Equal("no station", Beams(Streamed(), A350AdfStations.Of(0, 0, 0, 0)).PointerWords("ADF1"));
    }

    [Theory]
    [InlineData(139.057, "pointer at 168 on the compass")]
    [InlineData(-29.3, "pointer at 360 on the compass")]
    [InlineData(-53.425, "pointer at 336 on the compass")]
    [InlineData(-24.0, "pointer at 005 on the compass")]
    public void A_pointer_is_said_where_its_head_stands(double relative, string said) =>
        Assert.Equal(said, Beams(Streamed(relative1: relative)).PointerWords("VOR1"));

    // The cockpit's needles stood 51 and 57 degrees left of heading 029.
    [Fact]
    public void An_adf_points_at_its_beacon()
    {
        Assert.Equal("pointer at 338 on the compass", Beams(Streamed(), Tuned).PointerWords("ADF1"));
        Assert.Equal("pointer at 333 on the compass", Beams(Streamed(), Tuned).PointerWords("ADF2"));
    }

    // Its block is green and without a distance; it read as two places on the map, "ADF1, green: 8 o'clock, 81 NM" and "LEN, green".
    [Fact]
    public void An_adfs_block_reads_as_one_line()
    {
        var lines = A350NdPage.Read(Nd(Adf), 1, 8, beams: Beams(Streamed(), Tuned)).Select(l => l.Spoken).ToList();
        Assert.Contains("ADF1: LEN, pointer at 338 on the compass, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("ADF1, ", StringComparison.Ordinal) || l.StartsWith("LEN, ", StringComparison.Ordinal));
        Assert.Contains("ADF1: LEN, green", A350GroundDisplays.ReadNd(Nd(Adf)));
        // 512.0 typed, where nothing sends (live 2026-12-25): the ident goes, and the line read "ADF1: , green".
        var none = Nd(Adf) with { Texts = Nd(Adf).Texts.Where(t => t.Text != "LEN").ToList() };
        Assert.Contains("ADF1, green", A350GroundDisplays.ReadNd(none));
        Assert.Contains("ADF1: no station, green", A350GroundDisplays.ReadNd(none, beams: Beams(Streamed(), A350AdfStations.Of(0, 0, 0, 0))));
    }

    // ROSE LS draws the PFD's glideslope diamond at its own scale (the arrival to OTHH, almost on it).
    [Fact]
    public void Rose_ls_reads_its_glideslope()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_nd_mora_over_top")).ToList();
        int receiver = lines.FindIndex(l => l.StartsWith("Receiver: ILS1, 111.90, course 336", StringComparison.Ordinal));
        Assert.True(receiver >= 0, string.Join("\n", lines));
        Assert.Equal("On the glideslope", lines[receiver + 1]);
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(Nd(Ls)), l => l.Contains("glideslope", StringComparison.Ordinal));   // none received at the gate
    }

    // The same with a satellite approach as the receiver, "FLS2" (RNAV 34R at OTHH, 2026-12-27): the PFD's double diamond, 116 px under it.
    [Fact]
    public void Rose_ls_reads_a_satellite_approachs_glideslope()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_unit_inner_left_fls_nd_rose_ls")).ToList();
        int receiver = lines.FindIndex(l => l.StartsWith("Receiver: FLS2, 3.0 degrees, course 335, OTHH34R, magenta", StringComparison.Ordinal));
        Assert.True(receiver >= 0, string.Join("\n", lines));
        Assert.Equal("1.2 dots above glideslope", lines[receiver + 1]);
    }

    [Fact]
    public void Rose_vor_reads_its_frequency_its_bar_and_its_needle()
    {
        var lines = A350NdPage.Read(Nd(Vor), 1, 7, beams: Beams(Streamed())).Select(l => l.Spoken).ToList();
        int receiver = lines.IndexOf("Receiver: VOR1, 115.20, course 165, MIN, cyan");
        Assert.True(receiver >= 0, string.Join("\n", lines));
        Assert.Equal("0.6 dots left of course", lines[receiver + 1]);
        Assert.Contains("VOR1: MIN, 13.8 NM, pointer at 168 on the compass, white", lines);
        // The status display and the hotkey read the same.
        Assert.Contains("0.6 dots left of course", A350NdPage.Panel(Nd(Vor), beams: Beams(Streamed())));
    }

    [Fact]
    public void Rose_ls_reads_its_localizer_bar()
    {
        var lines = A350NdPage.Read(Nd(Ls), 0, 6, beams: Beams(Streamed())).Select(l => l.Spoken).ToList();
        int receiver = lines.IndexOf("Receiver: ILS2, 110.90, course 299, IDBR, magenta");
        Assert.True(receiver >= 0, string.Join("\n", lines));
        Assert.Equal("More than 2 dots left of localizer", lines[receiver + 1]);
    }

    // No course set ("---"): the ND draws no course pointer, so there is no bar, whatever the radio receives.
    [Fact]
    public void Without_a_course_there_is_no_bar() =>
        Assert.DoesNotContain(A350NdPage.Read(Nd("v2_nd_cpt_vor_10"), 1, 5, beams: Beams(Streamed())), l => l.Spoken.Contains(" course", StringComparison.Ordinal) && !l.Spoken.StartsWith("Receiver", StringComparison.Ordinal));

    // The vertical display's own next point, beyond its plot and cut away: DB586 at 808,646 on every range, never in the cockpit's picture.
    [Theory]
    [InlineData(Vor, 1)]
    [InlineData(Ls, 0)]
    public void The_vertical_displays_point_beyond_its_plot_is_no_name_on_the_map(string fixture, int mode)
    {
        Assert.Contains(Nd(fixture).Texts, t => t.Text.Trim() == "DB586" && t.Clipped);
        Assert.DoesNotContain(A350NdPage.Read(Nd(fixture), mode, 6), l => l.Spoken.Contains("DB586", StringComparison.Ordinal));
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(Nd(fixture)), l => l.Contains("DB586", StringComparison.Ordinal));
    }

    [Fact]
    public void The_definition_reads_them_from_its_streamed_values()
    {
        var def = new IniBuildsA350Definition();
        var values = Streamed();
        foreach (string key in values.Keys) Assert.True(def.GetVariables().ContainsKey(key), key);
        def.Cached = (_, k) => values.TryGetValue(k, out var v) ? v : null;
        def.Attach(new SimConnectManager(IntPtr.Zero));
        Assert.Null(def.NdBeams(null));
        def.AdfStations = Tuned;
        Assert.Contains("ADF1: LEN, pointer at 338 on the compass, green", def.ReadDisplay(A350DarkTests.Panel("Captain ND"), Nd(Adf)));
        Assert.Contains("0.6 dots left of course", def.ReadDisplay(A350DarkTests.Panel("Captain ND"), Nd(Vor)));
    }
}
