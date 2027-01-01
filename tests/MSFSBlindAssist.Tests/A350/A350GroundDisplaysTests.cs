using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The other displays read by name, from live draws on the stand at VCBI (2026-10-27): engines and APU running,
// IRs aligned, no flight plan; heading 219, 12.8 ft indicated.
public class A350GroundDisplaysTests
{
    // The ND's own capture in a whole inner unit capture (plan v2-04 Task 5): its records in its own coordinates, on either side.
    private static A350DrawCapture NdOf(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "ND")!;

    // Plan v2-04 Task 5 (D1): the ND's 1.2.8 EFIS captures are gone. A test whose state no 2.0.0 capture holds yet (the MSA) is skipped,
    // its expected sentences kept, on the 2.0.0 capture it needs. The flight plan's states are the flight OMDB to OTHH's (2026-12-24).
    private const string Arrival = "v2_unit_inner_left_flight1_170";   // descending to EGNUG, 3500 selected

    // 00'21" and, past the hour, 01H 30' (2026-12-25): the two figures alone would read the same.
    [Theory]
    [InlineData("v2_nd_chrono_running", "Chrono: 21 seconds, green")]
    [InlineData("v2_nd_chrono_1h30", "Chrono: 1 hour 30 minutes, green")]
    [InlineData("v2_nd_plan_zoom2_chrono", "Chrono: 3 minutes 9 seconds, green")]   // no panel under the map: 207 px lower
    public void The_nd_says_its_chronometer_in_words(string fixture, string line)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.Contains(line, nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("00 ", StringComparison.Ordinal) || l.StartsWith("01", StringComparison.Ordinal) || l.StartsWith("H,", StringComparison.Ordinal)
            || fixture == "v2_nd_plan_zoom2_chrono" && l.StartsWith("Vertical display", StringComparison.Ordinal));
    }

    // OTHH's map from the stand at OMDB, 2026-12-25: no vertical display is drawn, and the ND's own message boxes stand where its caption would.
    [Fact]
    public void A_message_under_the_airport_map_is_not_the_vertical_displays()
    {
        var lines = A350GroundDisplays.ReadNd(NdOf("v2_nd_plan_zoom2_btv_short"));
        Assert.Contains("NAV PRIMARY, white", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Vertical display", StringComparison.Ordinal));
    }

    // Live 2026-10-30, on the arrival: the vertical display's waypoints read by rows of names, with nothing of where they lie. Each stands
    // beside its symbol on the two scales; the MSA is a line at its height with no figure.
    [Fact]
    public void The_vertical_displays_waypoints_say_where_they_lie_on_its_scales()
    {
        var lines = A350GroundDisplays.ReadNd(NdOf(Arrival));
        Assert.Contains("Vertical display: EGNUG, white: 6 NM, 8000 feet; between 8000 and 9000 feet, magenta", lines);
        Assert.Contains("Vertical display: SIDMU, green: 14 NM, 5800 feet", lines);
        Assert.Contains("Vertical display: LOVAN, green: 17 NM, 4900 feet; at or above 4000 feet, magenta", lines);
        Assert.DoesNotContain("SIDMU LOVAN, green", lines);
        // The cruise at FL220: every waypoint at the level flown.
        var cruise = A350GroundDisplays.ReadNd(NdOf("v2_pfd_cpt_doh_cruise_std"));
        Assert.Contains("Vertical display: TOSNA, white: 4.8 NM, 22000 feet; at or above 20000 feet, magenta", cruise);
        Assert.Contains("Vertical display: KUBAR, green: 28 NM, 22000 feet", cruise);
    }

    // Review 2026-10-31 (C1): a range map's name drawn under the map, behind the vertical display, read as one of its waypoints with a
    // made-up altitude: MCT, the Muscat VOR, at 24600 feet in the cruise at FL300; BASUR at 32200 beside the display's own TVM at 30000;
    // MIN at 13200 on the arrival. The map's names are drawn before the display's range labels, its own after them.
    // On 2.0.0, off the plan in the climb: DB586, DB587, DB410 and LOPAP lie behind the aircraft, their map names under the display.
    [Theory]
    [InlineData("v2_pfd_cpt_doh_climb_fl160", "MIN", "Vertical display: DB586, white: 5.5 NM, 17800 feet")]
    [InlineData("v2_nd_navaid_min", "MIN", "Vertical display: DB570, green: 5.6 NM, 4000 feet")]
    [InlineData("v2_nd_navaid_min", "LOPAP", "Vertical display: DB410, green: 25 NM, 13900 feet")]
    public void A_map_name_behind_the_vd_gets_no_vd_place(string fixture, string mapName, string own)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.DoesNotContain(nd, l => l.StartsWith($"Vertical display: {mapName},", StringComparison.Ordinal));
        Assert.Contains(own, nd);
    }

    [Theory]
    [InlineData("DB586", "Vertical display: DB586, white: 5.5 NM, 17800 feet")]
    [InlineData("DB410", "Vertical display: DB410, green: 20 NM, 21500 feet")]
    public void A_name_on_the_map_and_in_the_vd_gets_the_vds_own_place(string name, string own) =>
        Assert.Equal(own, Assert.Single(A350GroundDisplays.ReadNd(NdOf("v2_pfd_cpt_doh_climb_fl160")),
            l => l.StartsWith($"Vertical display: {name},", StringComparison.Ordinal)));

    // Review 2026-10-31 (C1): the display's runway label, the airport's name over the runway's ident (VCBI over 22, on the stand), read as
    // a waypoint's name beside its symbol, 1000 ft over a field near sea level. It stands over the left end of the runway's two white lines.
    [Fact]
    public void The_runway_label_is_not_placed_as_a_waypoint()
    {
        // Lined up on 30R at OMDB.
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_navaid_min"));
        Assert.Equal("Vertical display: OMDB runway 30R, white: 0.1 NM, 0 feet", Assert.Single(nd, l => l.StartsWith("Vertical display: OMDB", StringComparison.Ordinal)));
        Assert.DoesNotContain(nd, l => l.StartsWith("Vertical display: 30R", StringComparison.Ordinal));
        Assert.Contains("Vertical display: DB570, green: 5.6 NM, 4000 feet", nd);
        // OTHH over 34L on the arrival, clipped past 40 NM, as it reads 100 px nearer with its lines: a lettered ident is no waypoint either.
        var arrival = NdOf(Arrival);
        var nearer = arrival with
        {
            Texts = arrival.Texts.Select(t => t.Text.Trim() is "OTHH" or "34L" && t.Y > 900 ? t with { X = t.X - 100, Clipped = false } : t).ToList(),
            Shapes = arrival.Shapes!.Select(s => s.Kind == "stroke" && s.X0 > 700 && s.Y0 > 1020 ? s with { X0 = s.X0 - 100, X1 = s.X1 - 100 } : s).ToList(),
        };
        var lines = A350GroundDisplays.ReadNd(nearer);
        Assert.Contains("Vertical display: OTHH runway 34L, white: 32 NM, 100 feet", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Vertical display: 34L", StringComparison.Ordinal));
    }

    // Task 2A review (Minor 3): the runway's place took one of its two white lines as both, its middle then 5 px off the field's height:
    // VCBI read 100 feet with only the upper line, -100 with only the lower (about 400 ft off at 40 NM). A draw strokes some lines twice
    // (the path, in arc40 and on ROSE LS), so one line drawn twice is still one. Both lines, or no place.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void The_runways_place_needs_both_its_lines(bool keepUpper, bool drawnTwice)
    {
        var capture = NdOf("v2_nd_navaid_min");
        var both = capture.Shapes!.Where(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "white" && s.Y1 - s.Y0 <= 4 && Math.Abs(s.X0 - 176.8f) < 1)
            .OrderBy(s => s.Y0).ToList();
        Assert.Equal(2, both.Count);
        var (kept, gone) = keepUpper ? (both[0], both[1]) : (both[1], both[0]);
        var shapes = capture.Shapes!.Where(s => s != gone).ToList();
        if (drawnTwice) shapes.Add(kept);
        var nd = A350GroundDisplays.ReadNd(capture with { Shapes = shapes });
        Assert.Contains("Vertical display: OMDB runway 30R, white", nd);
    }

    // Review 2026-10-31 (M1): a name the clip hides, its symbol past the last range label, read with a place nobody sees: ODLAL at 42 NM on
    // the 40 NM display (the arrival), SOLIL past 10 NM on ROSE LS, OMDB and 12L at 42 NM. A capture from before the clip was tracked reads
    // each text unclipped: ODLAL still lies past 40 NM. And a name the clip hides inside the range, as one under the display's window.
    // Task 2A review (Minor 1): what the clip hides is not spoken at all, as on the PFD; it read as a row. ODLAL is said as often as the
    // map draws it, once (y 136); SOLIL, drawn only past the clip, never; OMDB and 12L once each, the range map's plan runway label.
    // 2.0.0 in the cruise: OXAGO, at 41 NM on the 40 NM display, is clipped at its right edge; the map draws it once.
    [Fact]
    public void A_clipped_or_out_of_range_vd_name_is_not_read()
    {
        static bool Vd(string line, string name) => line.StartsWith($"Vertical display: {name},", StringComparison.Ordinal);
        var cruise = NdOf("v2_pfd_cpt_doh_cruise_std");
        var nd = A350GroundDisplays.ReadNd(cruise);
        Assert.Contains(cruise.Texts, t => t.Text.Trim() == "OXAGO" && t.Y > 800 && t.Clipped);
        Assert.Equal("OXAGO, green", Assert.Single(nd, l => l.Contains("OXAGO", StringComparison.Ordinal)));
        var unclipped = cruise with { Texts = cruise.Texts.Select(t => t with { Clipped = false }).ToList() };
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(unclipped), l => Vd(l, "OXAGO"));
        Assert.Contains(nd, l => Vd(l, "DATAL"));
        var hidden = cruise with { Texts = cruise.Texts.Select(t => t.Text.Trim() == "DATAL" && t.Y > 800 ? t with { Clipped = true } : t).ToList() };
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(hidden), l => Vd(l, "DATAL"));
        // The arrival: the runway's label is clipped past 40 NM, and the range map draws it once.
        var arrival = A350GroundDisplays.ReadNd(NdOf(Arrival));
        Assert.DoesNotContain(arrival, l => l.StartsWith("Vertical display: OTHH", StringComparison.Ordinal) || Vd(l, "34L"));
        Assert.Single(arrival, l => l.Contains("OTHH", StringComparison.Ordinal));
    }

    // What the clip hides under the display's foot or over its top is not on the screen either: on the arrival MUXED, PASID and HH811
    // (y 1004 to 1017) stand on the map alone; in the climb the scale's next label comes from above (FL250 at y 776).
    [Theory]
    [InlineData(Arrival, "MUXED")]
    [InlineData(Arrival, "PASID")]
    [InlineData(Arrival, "HH811")]
    [InlineData(Arrival, "34L")]
    public void A_name_clipped_under_the_vds_foot_is_not_read(string fixture, string name) =>
        Assert.Single(A350GroundDisplays.ReadNd(NdOf(fixture)), l => l.Contains(name, StringComparison.Ordinal));

    // Review 2026-10-31 (M1): on the arrival a magenta D stands in a circle of its own on the path (likely the decel point), and read as a
    // name beside a symbol, 600 ft over its circle: "Vertical display: D, magenta: 32 NM, 3400 feet". A lone letter is a mark, no name, as on
    // the range map (A350NdPage); red and amber are the ND's flags.
    [Fact]
    public void A_mark_or_a_flag_in_the_vd_is_no_waypoint()
    {
        var arrival = NdOf(Arrival);
        Assert.Contains(arrival.Texts, t => t.Text.Trim() == "D" && t.ColourName == "magenta" && t.Y > 900);
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(arrival), l => l.StartsWith("Vertical display: D,", StringComparison.Ordinal));
        var amber = arrival with { Texts = arrival.Texts.Select(t => t.Text.Trim() == "SIDMU" && t.Y > 800 ? t with { Colour = A350Rgba.Of("amber") } : t).ToList() };
        var nd = A350GroundDisplays.ReadNd(amber);
        Assert.DoesNotContain(nd, l => l.StartsWith("Vertical display: SIDMU,", StringComparison.Ordinal));
        Assert.Contains("Vertical display: MISOX, green: 11 NM, 6600 feet; at or above 6000 feet, magenta", nd);
    }

    // Review 2026-10-31 (I2): the vertical display's figures keep their point in a comma-decimal culture: a distance with a tenth ("6.9 NM";
    // "5.9 NM" on the 10 NM range, labelled 0 2.5 5 7.5 10). CI runs under en-US, so nothing else would catch a culture leak.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_vd_reads_the_same_under_de_DE_and_sv_SE(string culture)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            var lines = A350GroundDisplays.ReadNd(NdOf(Arrival));
            Assert.Contains("Vertical display: EGNUG, white: 6 NM, 8000 feet; between 8000 and 9000 feet, magenta", lines);
            Assert.Contains("Vertical display: LOVAN, green: 17 NM, 4900 feet; at or above 4000 feet, magenta", lines);
            Assert.Contains("MORA: 2300 feet, magenta", lines);
            Assert.Contains("Vertical display: PASID, green: 7.2 NM, 2500 feet; at or above 2500 feet, white", A350GroundDisplays.ReadNd(NdOf("v2_unit_inner_right_flight1_170")));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    // Plan v2-04 Task 5: the 2.0.0 ND's own figures with a point (the range rings' "7.5", the vertical display's "2.5" and "7.5", ROSE LS's
    // frequency "108.10") and the range read from the rings keep their point in a comma-decimal culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_v2_nds_figures_read_the_same_under_de_DE_and_sv_SE(string culture)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            var arc = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_arc_10"));
            Assert.Contains("Range rings: 5, 7.5, cyan", arc);
            Assert.Contains("Vertical display range: 0 2.5 5 7.5 10, cyan", arc);
            Assert.Contains("Receiver: ILS2, 108.10, course 046, magenta", A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_ls_10")));
            Assert.Equal(5, A350NdPage.RangeOf(NdOf("v2_nd_cpt_arc_10")));
            Assert.Equal(1, A350NdPage.RangeOf(NdOf("v2_nd_cpt_arc_anf_0_5")));
            Assert.Contains("Navaid ALF, cyan: 1 o'clock, 8.3 NM", A350NdPage.Read(NdOf("v2_nd_cpt_arc_10")).Select(l => l.Spoken));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    // Final review (recommendation 2): the runway's line takes its place from its two white lines, not from a name beside a symbol, and its
    // distance on the stand at VCBI has a tenth too.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_vds_runway_line_reads_the_same_under_de_DE_and_sv_SE(string culture)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            Assert.Contains("Vertical display: OMDB runway 30R, white: 0.1 NM, 0 feet", A350GroundDisplays.ReadNd(NdOf("v2_nd_navaid_min")));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    // Task 2A review (Minor 2): the scale reads only its end labels, none of them a decimal in any capture, so nothing pinned how a label
    // parses (another program's number, CORE-17). With the 10 NM range's "10" gone, "7.5" is the last label: parsed in the PC's culture it
    // reads 75 under de-DE and nothing under sv-SE, and the scale is lost. On 2.0.0 the stand's ARC 10 (v2_nd_cpt_arc_10) draws the same
    // labels; the waypoint placed on the scale is the test below, on the first officer's 10 NM display before OTHH.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void A_decimal_last_range_label_reads_the_same_under_de_DE_and_sv_SE(string culture)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            var capture = NdOf("v2_nd_cpt_arc_10");
            var nd = A350GroundDisplays.ReadNd(capture with { Texts = capture.Texts.Where(t => !(t.Text.Trim() == "10" && Math.Abs(t.Y - 789) < 1)).ToList() });
            Assert.Contains("Vertical display range: 0 2.5 5 7.5, cyan", nd);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void A_decimal_last_range_label_still_places_a_waypoint(string culture)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            var capture = NdOf("v2_unit_inner_right_flight1_170");
            var nd = A350GroundDisplays.ReadNd(capture with { Texts = capture.Texts.Where(t => !(t.Text.Trim() == "10" && Math.Abs(t.Y - 789) < 1)).ToList() });
            Assert.Contains("Vertical display range: 0 2.5 5 7.5, cyan", nd);
            Assert.Contains("Vertical display: PASID, green: 7.2 NM, 2500 feet; at or above 2500 feet, white", nd);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    // Final review: the ND's status display got none of the traffic line: no way it moves, and with FLT ID on, orphan lines.
    [Fact]
    public void The_nds_status_display_says_who_a_target_is()
    {
        var lines = A350GroundDisplays.ReadNd(NdOf(Arrival));
        Assert.Contains("Traffic QTR1157, 2100 feet below, climbing, speed 177, white", lines);
        Assert.Contains("Traffic QTR269, 2600 feet below, descending, speed 194, white", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("QTR", StringComparison.Ordinal) || l.StartsWith("177", StringComparison.Ordinal) || l.StartsWith("194", StringComparison.Ordinal));
    }

    // Lined up at OMDB. 2.0.0 strokes the arrow (white, 13.5 by 21.8, 20 px right of the figure) where 1.2.8 filled a sprite. Its top stands
    // 18.5 px over a "+" figure (17.5 over a "-") pointing down and 21.3 (20.3) pointing up: over ten recordings on the stand A6-HVS went
    // from +25 to +12 with the first, A6-UEW from +14 to +23 with the second.
    [Fact]
    public void The_nds_status_display_says_what_a_target_is_doing()
    {
        var lines = A350GroundDisplays.ReadNd(A350NdPageTests.Uncovered(NdOf("v2_nd_navaid_min")));
        Assert.Contains("Traffic A6-HVS, 1200 feet above, descending, speed 81, white", lines);
        Assert.Contains("Traffic A6-UEW, 2300 feet above, climbing, speed 137, white", lines);
    }

    private static A350DrawCapture Fixture(string name) =>
        A350Fixtures.Capture("ground_" + name + ".json");

    // On the stand at EDHI (2.0.0, ROSE NAV 10 NM, v2_nd_cpt_nav_10): the corners, the messages and the vertical display; the wind is one
    // figure either side of its white "/". No flight plan, so no TO waypoint: the navaid ALF's label crosses the TO box's place and is the
    // map's (fix round 1). At ARC 20 NM the ETP's "(ETP)" is drawn at 4446, 78572: off the screen.
    [Fact]
    public void The_nd_reads_its_corners_messages_and_vertical_display()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_nav_10"));
        Assert.Contains("Ground speed: 0, green", nd);
        Assert.Contains("True airspeed: ---, green", nd);
        Assert.Contains("Wind: ---/---, green", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("To waypoint", StringComparison.Ordinal));
        Assert.Contains("Navaid ALF, cyan", nd);
        Assert.Contains("TA ONLY, white", nd);
        Assert.Contains("NAV ACCUR DOWNGRADED, amber", nd);
        Assert.Contains("Vertical display range: 0 1.25 2.5 3.75 5, cyan", nd);
        Assert.Contains("Vertical display altitudes: 1500 1000 500 0, white", nd);
        Assert.Contains("Wind: 203/23, green", A350GroundDisplays.ReadNd(NdOf("v2_pfd_cpt_flight_hdg_mode")));
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_arc_20")), l => l.Contains("ETP"));   // drawn off the screen
    }

    // A station's ident reads as a navaid, alone: before the departure from Dubai (2026-12-24) "MIN, cyan; LOPAP, green" was one line of the
    // ND, and a bare "MIN, cyan" stood in 280 recordings.
    [Fact]
    public void A_navaids_ident_says_what_it_is_and_stands_alone()
    {
        var own = NdOf("v2_nd_navaid_min_rose");
        var nd = A350GroundDisplays.ReadNd(own);
        Assert.Contains("Navaid MIN, cyan", nd);
        Assert.Contains("LOPAP, green", nd);
        Assert.DoesNotContain(nd, l => l.Contains("MIN,") && l != "Navaid MIN, cyan");
        // Without its symbol nothing proves it: the ident as drawn, still alone.
        var bare = A350GroundDisplays.ReadNd(own with { Shapes = Array.Empty<DrawnShape>() });
        Assert.Contains("MIN, cyan", bare);
        Assert.Contains("LOPAP, green", bare);
    }

    // A lone cyan letter is a unit, never a station's ident without its symbol: the M of the LDG block was a line of its own.
    [Theory]
    [InlineData("v2_pfd_cpt_flight2_mach_selected", "LDG 06R WET-5 2239, green; M, cyan")]
    [InlineData("v2_pfd_cpt_flight2_approach_flaps1", "LDG 06R WET-5 2239, green; M, cyan")]
    [InlineData("v2_pfd_cpt_flight2_final_full_158kt", "LDG 06R WET-5 2239, green; M, cyan")]
    [InlineData("v2_unit_inner_left_flight1_202", "LDG 34L WET-5 2637, green; M, cyan")]
    public void The_metres_unit_of_the_ldg_block_stays_beside_its_figure(string fixture, string ldg)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.Contains(nd, l => l.StartsWith(ldg, StringComparison.Ordinal));
        Assert.DoesNotContain("M, cyan", nd);
    }

    // The approach to OTHH (2026-12-24): MORA stands over the vertical display's top edge with its figure 51 px under it, and the scale goes
    // below sea level. It read "MORA, magenta; PASID, green", "2 5, magenta" and "-1000, white". PASID, the display's point beyond its plot,
    // is cut away: not on the screen.
    [Fact]
    public void A_safe_altitude_over_the_vertical_displays_top_reads_with_its_figure()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_mora_over_top"));
        Assert.Contains("MORA: 2500 feet, magenta", nd);
        Assert.DoesNotContain(nd, l => l.Contains("PASID", StringComparison.Ordinal));   // clipped over the top
        Assert.Contains("Vertical display altitudes: 2000 1000 0 -1000, white", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("MORA,", StringComparison.Ordinal) || l is "2 5, magenta" or "-1000, white");
    }

    // The ILS 29 at Vienna in ROSE LS (2026-12-28): the screen shows "49" under the vertical display and no name by it. It read "4 9, magenta".
    [Fact]
    public void A_safe_altitude_drawn_without_its_name_reads_as_an_altitude()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_ls_mora_no_name"));
        Assert.Contains("MSA or MORA: 4900 feet, magenta", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("4 9", StringComparison.Ordinal));
        // Drawn with its name it is said once, under that name.
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(NdOf("v2_nd_traffic_behind_vd")), l => l.StartsWith("MSA or", StringComparison.Ordinal));
    }

    // The vertical display at the ND's bottom is a block of its own (the ruling on plan v2-04 Task 5): its range labels at y 789, its
    // altitude labels at x 120, its caption "VIEW ALONG ACFT TRK" at 440,960, each as drawn; none of them a map text or a bare figure.
    [Fact]
    public void The_vertical_display_reads_as_its_own_block()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_arc_10"));
        Assert.Contains("Vertical display range: 0 2.5 5 7.5 10, cyan", nd);
        Assert.Contains("Vertical display altitudes: 3000 2000 1000 0, white", nd);
        Assert.Contains("Vertical display: VIEW ALONG ACFT TRK, white", nd);
        Assert.DoesNotContain(nd, l => l is "VIEW ALONG ACFT TRK, white" or "0, cyan" or "2.5, cyan" or "10, cyan" or "3000, white");
        Assert.DoesNotContain(A350NdPage.Read(NdOf("v2_nd_cpt_arc_10")), l => l.Kind == "map" && l.Spoken.StartsWith("VIEW", StringComparison.Ordinal));
    }

    // On the stand with the departure set (live 2026-10-30): the ND draws the procedure at the top (x 270, y
    // 35: the SID, BASU1D) and the chronometer at the bottom left (x 57 and 114, y 660: minutes and seconds,
    // hours and minutes past the hour); both read as left-over "BASU1D, green" and "28 23, green".
    [Fact]
    public void The_nd_names_its_procedure()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_navaid_min"));
        Assert.Contains("Procedure: NABI3F, green", nd);
        Assert.DoesNotContain("NABI3F, green", nd);
    }

    // Live in the climb on BASU1D (2026-10-28): the ND's TO waypoint block, top right, is the name (white), the track
    // to it (green, x 759), its distance a line under ("6." and a smaller "2", then a cyan NM) and the ETA under that.
    // The distance read as a line of its own split at its point ("6., green; 2, green; NM, cyan"), the ETA as another.
    [Fact]
    public void The_nd_reads_its_to_waypoint_block_as_one_line()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(Arrival));
        Assert.Contains("To waypoint: EGNUG, white; track 207°, green; 6.1 NM, green; ETA 13:13, green", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("6.", StringComparison.Ordinal) || l.StartsWith("13:13", StringComparison.Ordinal));
    }

    // Live on the arrival to OMDB (2026-10-30, ROSE LS): the same corner says which receiver feeds the ND ("ILS2", white), its
    // frequency ("110", ".", "10"), the course under it ("CRS", "119") and the ident under that. It read as a TO waypoint. On 2.0.0 at
    // EDHI (v2_nd_cpt_ls_10): ILS2 on 108.10, course 046, no ident; ROSE VOR's VOR1 with no frequency (white "0", ".", "00") and the
    // ident ALF under it, which is the receiver's, never a name on the map.
    [Fact]
    public void The_nd_reads_its_ls_block_by_name()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_ls_10"));
        Assert.Contains("Receiver: ILS2, 108.10, course 046, magenta", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("To waypoint", StringComparison.Ordinal) || l == "CRS, white");
        Assert.Contains("Receiver: VOR1, 0.00, course ---, ALF, cyan", A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_vor_10")));
        Assert.DoesNotContain(A350NdPage.Read(NdOf("v2_nd_cpt_vor_10")), l => l.Kind == "map" && l.Spoken.Contains("ALF,", StringComparison.Ordinal));
    }

    // A bearing pointer's block at the map's bottom corner (v2_nd_cpt_arc_20_vor1_pointer and _vor2_pointer): its name, frequency and
    // distance read as one line, none of them a name on the map.
    [Theory]
    [InlineData("v2_nd_cpt_arc_20_vor1_pointer", "VOR1: 115.80, --- NM, white")]
    [InlineData("v2_nd_cpt_arc_20_vor2_pointer", "VOR2: 115.80, --- NM, white")]
    public void A_bearing_pointers_block_reads_as_one_line(string fixture, string said)
    {
        var lines = A350NdPage.Read(NdOf(fixture)).Select(l => l.Spoken).ToList();
        Assert.Contains(said, lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("VOR1, ", StringComparison.Ordinal) || l.StartsWith("VOR2, ", StringComparison.Ordinal)
            || l.StartsWith("NM, ", StringComparison.Ordinal) || l.StartsWith("115.80, ", StringComparison.Ordinal));
    }

    // Live on the arrival to OMDB at 40 NM ARC (2026-10-30): the plan's runway on a range map is white at local 0,0 ("OMDB" over
    // "12L"), the airport map's own transform. It read as "Taxiways: OMDB, 12L, white", and the TO waypoint's name as the airport.
    // On 2.0.0 a range map also draws its compass as the airport map does (v2_nd_cpt_arc_20): still no airport map.
    [Fact]
    public void A_range_map_is_no_airport_map()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_arc_20"));
        Assert.DoesNotContain(nd, l => l.StartsWith("Taxiways:", StringComparison.Ordinal) || l.StartsWith("Airport:", StringComparison.Ordinal)
            || l.StartsWith("Map range:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_range_maps_plan_runway_is_no_airport_map()
    {
        var arrival = NdOf(Arrival);
        Assert.Contains(arrival.Texts, t => t.Text.Trim() == "34L" && t is { LocalX: 0, LocalY: 0 });
        var nd = A350GroundDisplays.ReadNd(arrival);
        Assert.DoesNotContain(nd, l => l.StartsWith("Taxiways:", StringComparison.Ordinal) || l.StartsWith("Airport:", StringComparison.Ordinal));
        Assert.Contains(nd, l => l.StartsWith("To waypoint: EGNUG, white; track", StringComparison.Ordinal));
    }

    // Live in the cruise at FL300 (2026-10-30): the radar's mode, top right of the map (x 781, y 622, "WX+T"), read as a name on the map,
    // and the vertical display's top label (y 773) as a line of its own, "40000, white".
    [Fact]
    public void The_nd_reads_its_radar_mode_and_the_vertical_displays_top_label()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_arc_20_wx"));
        Assert.Contains("Radar mode: WX+T, green", nd);
        Assert.Contains("Vertical display altitudes: 6000 4000 2000 0, white", nd);
        Assert.DoesNotContain("6000, white", nd);
    }

    // 2.0.0 clips a label over the display's top; the highest one it shows stands at y 787 to 798.
    [Theory]
    [InlineData("v2_pfd_cpt_doh_cruise_std", "Vertical display altitudes: FL 300 250 200 150, white", "300, white")]
    [InlineData(Arrival, "Vertical display altitudes: 20000 15000 10000 5000, white", "20000, white")]
    public void The_vertical_displays_top_label_is_an_altitude(string fixture, string altitudes, string bare)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.Contains(altitudes, nd);
        Assert.DoesNotContain(bare, nd);
    }

    // Terrain and weather (the EFIS WX and TERR buttons, v2_nd_cpt_arc_20_wx and _terr; a terrain alert on the arrival, v2_pfd_cpt_flight_alt_star_2000):
    // the radar's mode, TERR's highest and lowest elevation in their colours, and the alert's amber words, which are ND messages.
    [Fact]
    public void Terrain_and_weather_read_their_texts_and_messages()
    {
        Assert.Contains("Radar mode: WX+T, green", A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_arc_20_wx")));
        var terrain = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_arc_20_terr"));
        Assert.Contains("Radar mode: TERR, cyan", terrain);
        Assert.Contains("Terrain: highest 3, amber; lowest 0, green", terrain);
        Assert.DoesNotContain(terrain, l => l is "3, amber" or "0, green");
        var alert = NdOf("v2_pfd_cpt_flight_alt_star_2000");
        var lines = A350GroundDisplays.ReadNd(alert);
        Assert.Contains("Terrain: highest 0, green; lowest 0, green", lines);
        Assert.Contains("TERR AHEAD, amber", lines);
        Assert.Contains("TERRAIN, amber", lines);
        var messages = A350GroundDisplays.NdMessages(alert);
        Assert.Contains(("TERR AHEAD", "amber"), messages);
        Assert.Contains(("TERRAIN", "amber"), messages);
        Assert.DoesNotContain(messages, m => m.Text is "0" or "3");
    }

    // The vertical display (live 2026-10-28): the selected altitude beyond its altitude range is a cyan value at its top
    // left (x 105, y 786; "FL 400" in STD) or bottom left (y 1010). It read inside the range line ("40000 0 2.5 5 7.5 10")
    // or as the lowest altitude label, or bare; the scale's "FL" (white, x 58) read as a line of its own, and the safe
    // altitude (MSA or MORA, white, its value above it) as two.
    // On 2.0.0 (the flight of the v2_pfd_cpt_flight_ captures): 2000 selected below the 4000 to 7000 ft scale in OP DES, 6000 below
    // 9000 to 12000 in V/S.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_op_descent", "Vertical display selected altitude: 2000, cyan", "Vertical display range: 0 2.5 5 7.5 10, cyan", "Vertical display altitudes: 7000 6000 5000 4000, white")]
    [InlineData("v2_pfd_cpt_flight_vs_descent", "Vertical display selected altitude: 6000, cyan", "Vertical display range: 0 2.5 5 7.5 10, cyan", "Vertical display altitudes: 12000 11000 10000 9000, white")]
    public void The_vertical_display_reads_its_selected_altitude_apart(string fixture, string selected, string range, string altitudes)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.Contains(selected, nd);
        Assert.Contains(range, nd);
        Assert.Contains(altitudes, nd);
        Assert.DoesNotContain(nd, l => l is "FL, white" or "2000, cyan" or "6000, cyan");
    }

    // 2.0.0: 3000 held over the 2000 ft scale in the flare; in STD the scale and the 3500 selected for the descent as "FL 35".
    [Theory]
    [InlineData("v2_unit_inner_right_flight1_187", "Vertical display selected altitude: 3000, cyan", "Vertical display range: 0 2.5 5 7.5 10, cyan", "Vertical display altitudes: 2000 1000 0 -1000, white")]
    [InlineData("v2_pfd_cpt_doh_cruise_std", "Vertical display selected altitude: FL 35, cyan", "Vertical display range: 0 10 20 30 40, cyan", "Vertical display altitudes: FL 300 250 200 150, white")]
    public void The_vertical_display_reads_a_selected_altitude_above_it_and_in_flight_levels(string fixture, string selected, string range, string altitudes)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.Contains(selected, nd);
        Assert.Contains(range, nd);
        Assert.Contains(altitudes, nd);
        Assert.DoesNotContain(nd, l => l is "FL, white" or "FL 35, cyan" or "3000, cyan");
    }

    private const string NeedsMsa = "needs a 2.0.0 capture: the vertical display's MSA (every recording of 2026-12-24 draws a MORA)";

    // Live at OMDB on the ground (2026-10-30, ROSE LS): the name stood above its value and they read apart, "MSA, magenta", "3 8, magenta".
    // The figure is in hundreds of feet (plan 24's flight, 2026-11-03): OMDB's MSA read "38" under a 4500 to 6000 ft scale and "about
    // 3800 feet" from its line after landing; VCBI's MORA "16" at FL 150 to 300 is drawn as no line, so it is under the scale, never 16000.
    [Fact(Skip = NeedsMsa)]
    public void The_safe_altitude_reads_with_its_name_above_its_value()
    {
        var capture = NdOf("v2_nd_cpt_arrival_ls_ils2");
        var nd = A350GroundDisplays.ReadNd(capture with { Texts = capture.Texts.Select(t => t.Text.Trim() == "MSA" ? t with { Y = 962 } : t).ToList() });
        Assert.Contains("MSA: 3800 feet, magenta", nd);
    }

    // Review 2026-10-31 (I1): the MSA's name stands about 8.5 px over its line, and was taken for the MSA only low in the display (y 900
    // on). Higher up it read as a waypoint: on the ground at OMDB (the line at y 882 on a 0 to 6000 ft scale, the name at 874) "Vertical
    // display: MSA, magenta: 0 NM, 4800 feet"; on the stand at VCBI (the line at the display's top, the name at 792) "MSA, magenta".
    [Theory(Skip = NeedsMsa)]
    [InlineData("v2_nd_cpt_landed_msa", "MSA: about 3800 feet, magenta")]
    [InlineData("v2_nd_cpt_departure_set_chrono", "MSA: about 3500 feet, magenta")]
    public void The_msa_is_read_from_its_line_anywhere_in_the_vd(string fixture, string msa)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.Contains(msa, nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("Vertical display: MSA", StringComparison.Ordinal) || l == "MSA, magenta");
    }

    // Task 2A review (Important 1): the MSA's figure was any all-digit text within 40 px over or under its name and 50 px beside it, in
    // any colour, taken before its line and before the runway's pairing. On the stand at VCBI at 40 NM the MSA's name stands about 37 px
    // over the runway's ident "22", 6.6 px left of it (its line starts with the runway: metric_alt's from x 232.7, the name at 236.0), so
    // it read "MSA: 22, white", and VCBI, its ident gone, a waypoint's place 1000 ft up. Here on takeoff_ready's own 10 NM scale, the
    // name drawn among the display's own texts (after the ident, before the PFD's); `line` is a magenta stroke placed from the name, and
    // `figure` adds a figure in the name's colour where the corner's stands over its name ("3" and "8", 28 px up, 12 and 28 px right).
    // On 2.0.0 lined up at OMDB: 30R's ident, its scale 0 to 15000 ft, without the safe altitude's own unnamed line (y 931 to 935).
    private static A350DrawCapture StandWithMsaOverTheIdent(Func<DrawnText, DrawnShape>? line, bool shapesRecorded = true, bool figure = false)
    {
        var capture = NdOf("v2_nd_navaid_min");
        var ident = capture.Texts.First(t => t.Text.Trim() == "30R" && t.Y > 900);
        var name = ident with { Text = "MSA", X = ident.X - 6.6f, Y = ident.Y - 37, LocalX = ident.LocalX - 6.6f, LocalY = ident.LocalY - 37, Colour = A350Rgba.Of("magenta") };
        var texts = capture.Texts.ToList();
        var added = new List<DrawnText> { name };
        if (figure)
            added.AddRange(new[] { ("3", 12f), ("8", 28f) }.Select(d => name with { Text = d.Item1, X = name.X + d.Item2, Y = name.Y - 28, LocalX = name.LocalX + d.Item2, LocalY = name.LocalY - 28 }));
        texts.InsertRange(texts.IndexOf(ident) + 1, added);
        var shapes = capture.Shapes!.Where(s => !(s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "magenta" && s.Y1 - s.Y0 <= 6)).ToList();
        if (line != null) shapes.Add(line(name));
        return capture with { Texts = texts, Shapes = shapesRecorded ? shapes : null };
    }

    // Its line, level, 8 px under its name (its middle 3560 ft on this scale), wins over a figure by it, in its colour or not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_msa_takes_its_line_never_a_runway_ident(bool figureInItsColour)
    {
        var nd = A350GroundDisplays.ReadNd(StandWithMsaOverTheIdent(n => new DrawnShape("stroke", n.X - 3.3f, n.Y + 6, n.X + 400, n.Y + 10, 0, A350Rgba.Of("magenta")),
            figure: figureInItsColour));
        Assert.Contains("MSA: about 3600 feet, magenta", nd);
        Assert.Contains("Vertical display: OMDB runway 30R, white: 0.1 NM, 0 feet", nd);
    }

    [Fact]
    public void With_no_line_the_msa_takes_no_figure_in_another_colour()
    {
        var nd = A350GroundDisplays.ReadNd(StandWithMsaOverTheIdent(null, shapesRecorded: false));
        Assert.Contains("MSA, magenta", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("MSA: ", StringComparison.Ordinal));
        Assert.Contains("Vertical display: OMDB runway 30R, white", nd);
    }

    // Task 2A review (Minor 4): the MSA's line was any stroke whose box passed, so a magenta step drawn as one path (two levels and the
    // climb between them, 40 px tall) read as a line at its middle. Every MSA line drawn in the captures is a level stroke 4 px tall.
    [Fact]
    public void A_tall_magenta_stroke_by_the_msa_is_no_line_of_its()
    {
        var nd = A350GroundDisplays.ReadNd(StandWithMsaOverTheIdent(n => new DrawnShape("stroke", n.X - 3.3f, n.Y - 30, n.X + 400, n.Y + 10, 0, A350Rgba.Of("magenta"))));
        Assert.Contains("MSA, magenta", nd);
        Assert.DoesNotContain(nd, l => l.StartsWith("MSA: ", StringComparison.Ordinal));
    }

    // 2.0.0: the figure at the display's foot (x 190 and 207, y 990), its name under it.
    [Theory]
    [InlineData("v2_nd_cpt_downwind_msa", "MSA: 3800 feet, magenta", Skip = NeedsMsa)]
    [InlineData("v2_pfd_cpt_doh_climb_fl160", "MORA: 1600 feet, magenta")]
    [InlineData("v2_pfd_cpt_doh_paused", "MORA: 3800 feet, magenta")]
    [InlineData(Arrival, "MORA: 2300 feet, magenta")]
    public void The_vertical_displays_safe_altitude_reads_with_its_name(string fixture, string safe)
    {
        var nd = A350GroundDisplays.ReadNd(NdOf(fixture));
        Assert.Contains(safe, nd);
        Assert.DoesNotContain(nd, l => l is "MSA, magenta" or "MORA, magenta" or "3 8, magenta" or "1 6, magenta" or "2 3, magenta" or "MORA: 16, magenta");
    }

    // Plan 24's flight (2026-11-03, the climb out of VCBI, ARC 40): the runway's "04" by VCBI, a map name drawn through the map's
    // transform behind the vertical display, read among its scale's labels, "30000 04 25000 20000 15000". The scale's own are untransformed.
    [Fact(Skip = "needs a 2.0.0 capture: a runway's ident of figures alone (04) on the range map, behind the vertical display's altitude scale")]
    public void A_map_name_behind_the_vertical_display_is_no_altitude_label()
    {
        var nd = A350GroundDisplays.ReadNd(NdOf("v2_nd_cpt_climb_cross_track_mora"));
        Assert.Contains("Vertical display altitudes: 30000 25000 20000 15000, white", nd);
    }

    // The same climb, in the turn to PBD18: the cross-track error the ND draws beside the aircraft symbol ("0.6R", green, 44 px right of
    // ARC's symbol), how far the aircraft is off its path. It read as a map name at 4 o'clock.
    [Fact]
    public void The_cross_track_error_reads_as_what_it_is()
    {
        var capture = NdOf("v2_pfd_cpt_doh_climb_fl160");
        Assert.Contains("Cross track error: 2.7 NM right, green", A350GroundDisplays.ReadNd(capture));
        var page = A350NdPage.Read(capture).Select(l => l.Spoken).ToList();
        Assert.Contains("Cross track error: 2.7 NM right, green", page);
        Assert.DoesNotContain(page, l => l.StartsWith("2.7R", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("0.6R", "Cross track error: 0.6 NM right, green")]
    [InlineData("1.2L", "Cross track error: 1.2 NM left, green")]
    [InlineData("12L", "Cross track error: 12 NM left, green")]
    public void The_cross_track_error_says_its_side(string drawn, string said)
    {
        Assert.Equal(said, A350NdMap.CrossTrackLine(drawn, "green"));
    }

    // The TO waypoint's name the call-out follows (A350WaypointCallout), from the ND's own capture on either side. Fix round 1: no 2.0.0
    // capture has a flight plan yet, so none draws a TO box (ALF on ROSE NAV is the map's navaid label); ROSE LS's corner is the receiver's.
    [Fact]
    public void The_to_waypoint_name_reads()
    {
        Assert.Equal("460", A350GroundDisplays.ToWaypointName(NdOf("v2_nd_navaid_min")));
        Assert.Equal("1150", A350GroundDisplays.ToWaypointName(NdOf("v2_nd_cpt_departure_plan_point_1150")));
        Assert.Equal("To waypoint: 460, white; track 300°, green; 2.6 NM, green", A350GroundDisplays.ToWaypointLine(NdOf("v2_nd_navaid_min")));   // no time before the take-off
    }

    [Fact]
    public void The_receivers_corner_is_no_to_waypoint()
    {
        Assert.Null(A350GroundDisplays.ToWaypointName(NdOf("v2_nd_cpt_ls_10")));
        Assert.Null(A350GroundDisplays.ToWaypointName(NdOf("v2_nd_cpt_vor_10")));
    }

    [Fact]
    public void The_to_waypoint_name_reads_from_a_flight_plan()
    {
        Assert.Equal("DB586", A350GroundDisplays.ToWaypointName(NdOf("v2_pfd_cpt_doh_climb_fl160")));
        Assert.Equal("TOSNA", A350GroundDisplays.ToWaypointName(NdOf("v2_pfd_cpt_doh_cruise_std")));
        Assert.Equal("EGNUG", A350GroundDisplays.ToWaypointName(NdOf(Arrival)));
    }
}
