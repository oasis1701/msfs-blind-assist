using System.Text.Json;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The A350's airport map (ANF) on the ND, at a zoom range. Its names draw as text once the aircraft's PLANE LATITUDE/LONGITUDE are
// answered: taxiways grey, runway idents white, buildings and stands cyan, the aircraft's position box yellow, the airport's name top
// right, the zoom range cyan. Fixtures (plan v2-04 Task 5, 2.0.0, each ND read from its own capture): the captain's ND on the stand at
// EDHI, ARC at the 1 NM zoom (v2_nd_cpt_arc_anf_1) and PLAN at the 0.1 NM zoom (v2_nd_cpt_plan_zoom_airport).
public class A350NdMapTests
{
    private static A350DrawCapture Nd(string name) => A350Fixtures.OwnOf(name + ".json", "ND")!;

    private static string Line(IReadOnlyList<string> lines, string label) => Assert.Single(lines, l => l.StartsWith(label + ": "));

    [Fact]
    public void At_the_stand_the_map_reads_by_kind()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_arc_anf_1"));
        Assert.Equal("Airport: FINKENWERDER EDHI XFW", Line(lines, "Airport"));
        Assert.Equal("Map range: 1 NM, cyan", Line(lines, "Map range"));
        Assert.Equal("Runways: 05, 23, white", Line(lines, "Runways"));
        Assert.Equal("Taxiways: D North, B, yellow", Line(lines, "Taxiways"));   // D North drawn twice along the taxiway: named once
    }

    // 2.0.0 after the landing on OTHH 34L (2026-12-24), almost stopped.
    [Fact]
    public void Stopped_on_a_runway_the_map_reads_by_kind()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_unit_inner_left_flight1_203"));
        Assert.Equal("Airport: HAMAD INTL OTHH DOH", Line(lines, "Airport"));
        Assert.Equal("Position: 16R-34L, yellow", Line(lines, "Position"));
        Assert.Equal("Map range: 2 NM, cyan", Line(lines, "Map range"));
        Assert.Equal("Runways: 16R, 16L, 34L, white", Line(lines, "Runways"));   // 34R is drawn below the screen
        var taxiways = Line(lines, "Taxiways");
        Assert.EndsWith(", yellow", taxiways);
        Assert.Single(Regex.Matches(taxiways, @"\bM11\b"));   // drawn several times along the taxiway: named once
    }

    // Nearest first: on the stand at EDHI, taxiway D North (825 m) before B (925 m); runway 05-23's name (890 m) before ident 23 (1.3 km).
    [Fact]
    public void Names_are_nearest_the_aircraft_first()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_arc_anf_1"));
        var taxiways = Line(lines, "Taxiways");
        Assert.True(taxiways.IndexOf("D North", StringComparison.Ordinal) < taxiways.IndexOf("B,", StringComparison.Ordinal), taxiways);
        var map = A350NdPage.Read(Nd("v2_nd_cpt_arc_anf_1")).Where(l => l.Kind == "map").Select(l => l.Spoken).ToList();
        Assert.True(map.FindIndex(l => l.StartsWith("Runway 05-23,", StringComparison.Ordinal)) < map.FindIndex(l => l.StartsWith("Runway 23,", StringComparison.Ordinal)));
    }

    // OTHH, 2026-12-26: the map centered on the flight plan's departure runway, whose end stands in green in the name along the runway
    // ("16L", "-" white, "34R" green), at 1252,408: beside the aircraft symbol's place, where "34R" read as a cross-track error of 34 NM.
    [Fact]
    public void A_runway_name_with_a_green_end_is_the_runways_and_no_cross_track_error()
    {
        var nd = Nd("v2_nd_plan_rwy_center");
        var lines = A350GroundDisplays.ReadNd(nd);
        Assert.DoesNotContain(lines, l => l.StartsWith("Cross track error", StringComparison.Ordinal));
        Assert.Equal("Runway names: 16L-34R, white, 34R green", Line(lines, "Runway names"));
        Assert.DoesNotContain(lines, l => l is "-, white" or "16L, white");
        var window = A350NdPage.Read(nd).Select(l => l.Spoken).ToList();
        Assert.StartsWith("Runway 16L-34R, white, 34R green: ", Assert.Single(window, l => l.StartsWith("Runway 16L-34R", StringComparison.Ordinal)));
        Assert.DoesNotContain(window, l => l.StartsWith("Cross track error", StringComparison.Ordinal) || l is "-, white" or "16L, white");
    }

    // Review 2026-10-29: the ND is 1024 px tall, and the ND puts names below it too (the screen clips them): the map listed 12L
    // (y 1299) and 12R (1055). On 2.0.0 at ARC 20 NM the ETP's "(ETP)" is drawn at y 78572: never read.
    [Fact]
    public void Names_drawn_below_the_screen_are_not_read()
    {
        var nd = Nd("v2_nd_cpt_arc_20");
        Assert.Contains(nd.Texts, t => t.Text.Contains("ETP", StringComparison.Ordinal) && t.Y > 1024);
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(nd), l => l.Contains("ETP", StringComparison.Ordinal));
        Assert.DoesNotContain(A350NdPage.Read(nd), l => l.Spoken.Contains("ETP", StringComparison.Ordinal));
    }

    // 2.0.0, off the plan (2026-12-24): DB586 and DB570, 54 NM behind, drawn below the screen and not clipped.
    [Fact]
    public void A_routes_names_drawn_below_the_screen_are_not_read()
    {
        var nd = Nd("v2_pfd_cpt_doh_paused");
        Assert.Contains(nd.Texts, t => t.Text.Trim() == "DB586" && t.Y > 1024 && !t.Clipped);
        var climb = A350GroundDisplays.ReadNd(nd);
        Assert.DoesNotContain(climb, l => l is "DB586, white" or "DB570, green");
        Assert.DoesNotContain(A350NdPage.Read(nd), l => l.Kind == "map" && l.Spoken.StartsWith("DB5", StringComparison.Ordinal));
        Assert.Single(climb, l => l.StartsWith("To waypoint: DB586, white", StringComparison.Ordinal));
    }

    // The compass labels around the aircraft are a scale, never text; the messages under the map still read.
    [Theory]
    [InlineData("v2_nd_cpt_arc_anf_1")]
    [InlineData("v2_nd_cpt_arc_20")]
    [InlineData("v2_nd_cpt_nav_10")]
    public void The_compass_labels_are_not_read_as_text(string fixture)
    {
        var lines = A350GroundDisplays.ReadNd(Nd(fixture));
        Assert.DoesNotContain(lines, l => Regex.IsMatch(l, @"^(\d+(, white)?\s*)+$") || l.StartsWith("7 8 9") || l.Contains("10 11 12"));
        Assert.Contains("NAV ACCUR DOWNGRADED, amber", lines);
    }

    // At the PLAN zoom on the stand (0.1 NM): the stands about the aircraft, cyan, and the map's range.
    [Fact]
    public void At_the_stand_the_map_reads_the_stands()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_nd_cpt_plan_zoom_airport"));
        Assert.Equal("Stands and buildings: 120, 121, 122, cyan", Line(lines, "Stands and buildings"));
        Assert.Equal("Map range: 0.1 NM, cyan", Line(lines, "Map range"));
        Assert.Contains("Ground speed: 0, green", lines);
    }

    [Fact]
    public void At_the_stand_the_first_officer_reads_the_stand_and_the_buildings()
    {
        var lines = A350GroundDisplays.ReadNd(Nd("v2_nd_fo_arc_anf_1"));
        Assert.Equal("Position: B1, yellow", Line(lines, "Position"));
        Assert.StartsWith("Stands and buildings: CONCOURSE C, TERMINAL 1, CARGO MEGA TERMINAL, CONCOURSE D", Line(lines, "Stands and buildings"));
        Assert.Equal("Map range: 1 NM, cyan", Line(lines, "Map range"));
    }

    // Without the map (no airport map names drawn), the ND reads as before: no map lines.
    [Theory]
    [InlineData("v2_nd_cpt_arc_20")]
    [InlineData("v2_nd_fo_arc_20")]
    [InlineData("v2_nd_cpt_ls_10")]
    public void Without_the_map_there_are_no_map_lines(string fixture)
    {
        var lines = A350GroundDisplays.ReadNd(Nd(fixture));
        Assert.DoesNotContain(lines, l => l.StartsWith("Airport: ") || l.StartsWith("Taxiways: ") || l.StartsWith("Map range: "));
    }
}
