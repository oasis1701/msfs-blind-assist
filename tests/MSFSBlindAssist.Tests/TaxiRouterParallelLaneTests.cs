// Characterization tests for where TaxiRouter leaves the LAST cleared taxiway for a stand
// (LeaveBeforeTheParallelLane, [RTE-48]).
//
// Regression pinned: OEJN (Jeddah), flown 2026-12-24, clearance "... K5, KA" to stand B13. The online names call both
// apron lanes KA, so the KA node nearest the stand is on the inner lane. The route passed B13's own lead-in, turned onto
// B12L to reach that lane and came back along it: 230 m and an 80 and a 90 degree turn 55 m apart, for 106 m straight in.
//
// Fixture: the real node coordinates (fs2024 navdata), named as they were that night.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class TaxiRouterParallelLaneTests
{
    private static readonly (double Lat, double Lon)
        KaWest = (21.66889190673828, 39.16699981689453), KaB14 = (21.66874122619629, 39.16755676269531),
        KaBefore = (21.668569564819336, 39.16793441772461), KaB13 = (21.66849708557129, 39.16807556152344),
        KaAfter = (21.66843605041504, 39.16817092895508), KaB12 = (21.66817283630371, 39.16853332519531),
        InnerB12 = (21.66830062866211, 39.16868591308594), InnerMid = (21.66847038269043, 39.168479919433594),
        InnerEnd = (21.668598175048828, 39.16828918457031), B13Line = (21.668663024902344, 39.168182373046875),
        StandB13 = (21.66930389404297, 39.16861343383789);

    private static TaxiPath P((double Lat, double Lon) a, (double Lat, double Lon) b, string name)
        => new TaxiPath
        {
            StartLat = a.Lat, StartLon = a.Lon, EndLat = b.Lat, EndLon = b.Lon,
            Name = name, Type = "T", StartType = "N", EndType = "N", Width = 98.0,
        };

    /// <param name="link">The name of the 21 m link between the two lanes.</param>
    /// <param name="leadIn">Whether B13's lead-in meets the outer lane.</param>
    private static (TaxiGraph Graph, TaxiRouter Router) Build(string link = "B12L", bool leadIn = true)
    {
        var paths = new List<TaxiPath>
        {
            P(KaWest, KaB14, "KA"), P(KaB14, KaBefore, "KA"), P(KaBefore, KaB13, "KA"), P(KaB13, KaAfter, "KA"), P(KaAfter, KaB12, "KA"),
            P(KaB12, InnerB12, link),
            P(InnerB12, InnerMid, "KA"), P(InnerMid, InnerEnd, "KA"), P(InnerEnd, B13Line, ""),
            P(B13Line, StandB13, "B13"),
        };
        if (leadIn) paths.Add(P(KaB13, B13Line, "B13"));
        var graph = TaxiGraph.Build(paths, new List<ParkingSpot>(), new List<StartPosition>());
        return (graph, new TaxiRouter(graph));
    }

    private static int NodeAt(TaxiGraph graph, (double Lat, double Lon) at) => graph.FindNearestNode(at.Lat, at.Lon)!.NodeId;

    private static List<int> Route(TaxiGraph graph, TaxiRouter router, (double Lat, double Lon) from, (double Lat, double Lon) to, bool runway = false)
        => router.FindConstrainedPath(NodeAt(graph, from), NodeAt(graph, to), new List<string> { "KA" }, runway)!
            .Segments.Select(s => s.ToNode.NodeId).ToList();

    [Fact]
    public void The_last_taxiway_is_left_at_the_stands_own_lead_in_not_on_its_parallel_lane()
    {
        var (graph, router) = Build();
        var route = Route(graph, router, KaWest, StandB13);
        Assert.Equal(new[] { KaB14, KaBefore, KaB13, B13Line, StandB13 }.Select(n => NodeAt(graph, n)), route);
    }

    [Fact]
    public void The_parallel_lane_is_taken_where_it_is_the_way_to_the_stand()
    {
        var (graph, router) = Build(leadIn: false);
        var route = Route(graph, router, KaWest, StandB13);
        Assert.Contains(NodeAt(graph, KaB12), route);
        Assert.Contains(NodeAt(graph, InnerMid), route);
        Assert.Equal(NodeAt(graph, StandB13), route[^1]);
    }

    // An unnamed hop is a gap in one taxiway's names: the clearance goes on past it.
    [Fact]
    public void An_unnamed_link_is_the_taxiway_itself()
    {
        var (graph, router) = Build(link: "");
        Assert.Contains(NodeAt(graph, InnerB12), Route(graph, router, KaWest, StandB13));
    }

    // Joined right at the stand's lead-in, the taxiway would have no leg left: a cleared taxiway is never dropped whole.
    [Fact]
    public void A_cleared_taxiway_is_never_dropped_whole()
    {
        var (graph, router) = Build();
        var route = Route(graph, router, KaB13, StandB13);
        Assert.Equal(NodeAt(graph, KaAfter), route[0]);
        Assert.Equal(NodeAt(graph, StandB13), route[^1]);
    }

    // A leg that ends on the taxiway itself was asked for as far as that point.
    [Fact]
    public void A_destination_on_the_taxiways_other_lane_is_driven_to()
    {
        var (graph, router) = Build();
        var route = Route(graph, router, KaWest, InnerEnd);
        Assert.Contains(NodeAt(graph, InnerB12), route);
        Assert.Equal(NodeAt(graph, InnerEnd), route[^1]);
    }

    // ---- Taxiways that only change their name for a piece, and runways (metres on the equator) ----

    private const double MetresPerDegree = 111132.0;

    private static (double Lat, double Lon) M(double x, double y) => (y / MetresPerDegree, x / MetresPerDegree);

    /// <summary>"A" from (-200, 0) to a stand, past or over runway 09/27 between the two.</summary>
    private static List<string> LoneTaxiwayToStand(List<TaxiPath> paths, bool runway, double runwayY = 300, double standY = 660)
    {
        var ends = new List<StartPosition>();
        var runways = new List<Runway>();
        if (runway)
        {
            var (west, east) = (M(-600, runwayY), M(800, runwayY));
            ends.Add(new StartPosition { RunwayName = "09", Latitude = west.Lat, Longitude = west.Lon, Heading = 90 });
            ends.Add(new StartPosition { RunwayName = "27", Latitude = east.Lat, Longitude = east.Lon, Heading = 270 });
            runways.Add(new Runway
            {
                RunwayID = "09", StartLat = west.Lat, StartLon = west.Lon, EndLat = east.Lat, EndLon = east.Lon,
                Heading = 90, Width = 150, Length = 1400 / 0.3048,
            });
        }
        var graph = TaxiGraph.Build(paths, new List<ParkingSpot>(), ends, runways);
        return Points(graph, M(-200, 0), M(300, standY), "A");
    }

    private static List<string> Points(TaxiGraph graph, (double Lat, double Lon) from, (double Lat, double Lon) to, string taxiway)
    {
        var route = new TaxiRouter(graph).FindConstrainedPath(NodeAt(graph, from), NodeAt(graph, to), new List<string> { taxiway })!;
        Assert.Equal(NodeAt(graph, to), route.Segments[^1].ToNode.NodeId);
        return route.Segments.Select(s => $"{Math.Round(s.ToNode.Longitude * MetresPerDegree)},{Math.Round(s.ToNode.Latitude * MetresPerDegree)}").ToList();
    }

    /// <summary>C, straight over the runway from A at x = 300 to the stand.</summary>
    private static List<TaxiPath> CrossingC() => new()
    {
        P(M(300, 0), M(300, 240), "C"), P(M(300, 240), M(300, 360), "C"), P(M(300, 360), M(300, 600), "C"), P(M(300, 600), M(300, 660), ""),
    };

    // A goes round the runway's east end; the 20 m of it at the junction carry the crossing taxiway's name. That piece is A, not a way
    // to another lane: the route cut there crossed 09/27 on C, which the clearance goes round (review of 2026-12-24).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_junction_piece_named_after_the_crossing_taxiway_is_no_change_of_lanes(bool runway)
    {
        var paths = CrossingC();
        paths.AddRange(new[]
        {
            P(M(-200, 0), M(0, 0), "A"), P(M(0, 0), M(300, 0), "A"), P(M(300, 0), M(320, 0), "C"), P(M(320, 0), M(1000, 0), "A"),
            P(M(1000, 0), M(1000, 600), "A"), P(M(1000, 600), M(300, 600), "A"),
        });
        var route = LoneTaxiwayToStand(paths, runway);
        Assert.Contains("1000,600", route);
        Assert.DoesNotContain("300,240", route);
    }

    // The taxiway jogs 18 m to the side across the junction (as KDEN draws BN over H), whose curve lies beside its first piece beyond.
    [Fact]
    public void The_curve_of_a_junction_is_no_second_lane()
    {
        var paths = CrossingC();
        paths.AddRange(new[]
        {
            P(M(-200, 11), M(256, 11), "A"), P(M(256, 11), M(300, 11), "A"), P(M(300, 11), M(327, 22), "A"),
            P(M(327, 22), M(350, 40), "A"), P(M(300, 11), M(300, 0), "C"), P(M(300, 0), M(323, -7), "A"),
            P(M(323, -7), M(355, -7), "A"), P(M(355, -7), M(1000, -7), "A"),
            P(M(1000, -7), M(1000, 600), "A"), P(M(1000, 600), M(300, 600), "A"),
        });
        var route = LoneTaxiwayToStand(paths, runway: false);
        Assert.Contains("1000,600", route);
        Assert.DoesNotContain("300,240", route);
    }

    // Two real lanes 40 m apart, joined over L; the inner one goes on round the runway's end to the stand. Left at the unnamed way
    // over the runway it is far shorter, but over the runway. With no runway there it is left there.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_lanes_are_kept_where_leaving_before_them_would_cross_a_runway(bool runway)
    {
        var paths = Lanes(
            ("A", new[] { (-200.0, 0.0), (0, 0), (300, 0), (900, 0), (1100, 0) }), ("L", new[] { (900.0, 0.0), (900, 40) }),
            ("A", new[] { (700.0, 40.0), (900, 40), (1000, 40), (1000, 220), (300, 220) }),
            ("", new[] { (300.0, 0.0), (300, 80), (300, 180), (300, 220), (300, 260) }));
        var route = LoneTaxiwayToStand(paths, runway, runwayY: 130, standY: 260);
        Assert.Equal(runway, route.Contains("1000,220"));
        Assert.Equal(!runway, route.Contains("300,80"));
    }

    // ---- Two lanes that both go on: the taxiway the controller named is driven, not given up for others ----

    /// <summary>Each taxiway as the points it runs through.</summary>
    private static List<TaxiPath> Lanes(params (string Name, (double X, double Y)[] Points)[] taxiways)
        => taxiways.SelectMany(t => t.Points.Zip(t.Points.Skip(1), (a, b) => P(M(a.X, a.Y), M(b.X, b.Y), t.Name))).ToList();

    private static List<string> Drive(List<TaxiPath> paths, (double Lat, double Lon) from, string taxiway)
        => Points(TaxiGraph.Build(paths, new List<ParkingSpot>(), new List<StartPosition>()), from, M(0, 0), taxiway);

    // KDEN "D5, WB, BN" to C 52 (fs2024 navdata, metres from the stand): BN has two lanes, both of which run on to K. Cut before the
    // second one the route left BN after 170 m and drove H and CS, 968 m off the clearance instead of 199; 43 of 343 stands did.
    [Fact]
    public void Both_lanes_going_on_to_the_next_taxiway_the_named_one_is_driven_KDEN()
    {
        var route = Drive(Lanes(
            ("BN", new[] { (-1195.0, -239.0), (-1068, -239), (-1024, -235), (-997, -224), (-974, -207), (-936, -196), (116, -205), (339, -207), (389, -235), (415, -253), (434, -253) }),
            ("BN", new[] { (-1024.0, -246.0), (-1001, -253), (-389, -259), (376, -266), (415, -253) }),
            ("H", new[] { (-1024.0, -246.0), (-1024, -235), (-1024, -193), (-1024, -120) }),
            ("CS", new[] { (-1024.0, -120.0), (-825, -121), (-274, -126), (-248, -117), (-216, -76), (-193, -66) }),
            ("K", new[] { (434.0, -253.0), (419, -154), (419, -67) }),
            ("", new[] { (419.0, -67.0), (217, -67), (-2, -67), (-193, -66) }), ("", new[] { (-2.0, -67.0), (1, -23), (0, 0) })),
            M(-1195, -239), "BN");
        Assert.Contains("434,-253", route);
        Assert.DoesNotContain("-825,-121", route);
    }

    // KIAH "NE, WB, RA" to C 30: RA's other lane is reached over RB, and RA is driven to its end there.
    [Fact]
    public void Both_lanes_going_on_to_the_next_taxiway_the_named_one_is_driven_KIAH()
    {
        var route = Drive(Lanes(
            ("RA", new[] { (-993.0, -167.0), (-423, -165), (-348, -165), (-315, -170), (-300, -172) }),
            ("RB", new[] { (-432.0, -231.0), (-411, -225), (-329, -177), (-300, -172), (-255, -173), (-94, -173), (-41, -178) }),
            ("RA", new[] { (-432.0, -231.0), (-421, -233), (-344, -254), (-316, -258), (-290, -255), (-67, -255), (-57, -257) }),
            ("RB", new[] { (-57.0, -257.0), (-15, -250), (29, -229), (59, -229), (38, -220), (-3, -192) }),
            ("", new[] { (-3.0, -192.0), (-9, -180), (-10, -159), (-10, -67), (0, 0) }), ("", new[] { (-41.0, -178.0), (-24, -176), (-10, -159) })),
            M(-993, -167), "RA");
        Assert.Contains("-67,-255", route);
        Assert.DoesNotContain("-94,-173", route);
    }

    // The other lane passes the stand, and nothing but it and the short link to it is off the clearance. The shorter way is C's.
    [Fact]
    public void The_lanes_are_kept_where_the_shorter_way_is_more_on_a_taxiway_not_cleared()
    {
        var route = Drive(Lanes(
            ("A", new[] { (-400.0, -200.0), (0, -200), (300, -200), (400, -200) }), ("L", new[] { (300.0, -200.0), (300, -160) }),
            ("A", new[] { (400.0, -160.0), (300, -160), (100, -160), (100, 0) }), ("", new[] { (100.0, 0.0), (0, 0) }),
            ("C", new[] { (0.0, -200.0), (0, 0) })),
            M(-400, -200), "A");
        Assert.Contains("100,-160", route);
        Assert.Equal("100,0", route[^2]);
    }
}
