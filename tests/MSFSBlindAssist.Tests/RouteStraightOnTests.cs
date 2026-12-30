using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using static MSFSBlindAssist.Tests.OthhL9JunctionFixture;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [RTE-49]: a cleared route does not open by turning the aircraft round when going on ahead reaches the same cleared taxiway.
/// OTHH 2026-12-24 14:17: stopped on L9, heading 349, K 177 m ahead and 140 m behind, cleared north to L11; the gate is in the
/// south, so the router took the K junction behind.
/// </summary>
public class RouteStraightOnTests
{
    private static readonly TaxiGraph Graph = Build();

    private static int Node((double Lat, double Lon) p) => KbosHcJunctionFixture.Node(Graph, p);

    private static TaxiRoute Route(RouteAircraft? aircraft, params string[] clearance)
        => new TaxiRouter(Graph) { Aircraft = aircraft }.FindConstrainedPath(Node(Ahead), Node(KSouth), clearance.ToList())!;

    private static bool Passes(TaxiRoute route, (double Lat, double Lon) p) => route.Segments.Any(s => s.ToNode.NodeId == Node(p));

    [Fact]
    public void On_the_exit_the_route_goes_on_to_the_junction_ahead_not_back_to_the_one_behind()
    {
        // Without the aircraft the router took the junction behind (as it was said live), unless it measures a junction by the
        // rest of the clearance; that it turns round then is pinned below, with the exit left out.
        string[] clearance = { "L9", "K", "L11", "J", "L10", "K" };
        var withoutAircraft = Route(null, clearance);

        var route = Route(OnL9, clearance);
        Assert.False(RouteStraightOn.TurnsRoundAtStart(route, OnL9.HeadingTrue));
        Assert.Null(route.ConstrainedFallbackReason);
        Assert.True(route.TotalDistanceMeters <= withoutAircraft.TotalDistanceMeters);
        Assert.Equal(new[] { "L9", "K", "L11", "J", "L10", "K" }, Names(route));
        // K is joined at the junction ahead: L9 all the way to it.
        Assert.Equal(Node(JunctionAhead), route.Segments.Last(s => s.TaxiwayName == "L9").ToNode.NodeId);
        Assert.Equal(Node(KSouth), route.Segments[^1].ToNode.NodeId);
    }

    [Fact]
    public void With_the_exit_left_out_of_the_clearance_the_way_to_the_first_taxiway_goes_on_ahead_too()
    {
        string[] clearance = { "K", "L11", "J", "L10", "K" };
        Assert.True(RouteStraightOn.TurnsRoundAtStart(Route(null, clearance), OnL9.HeadingTrue));

        var route = Route(OnL9, clearance);
        Assert.False(RouteStraightOn.TurnsRoundAtStart(route, OnL9.HeadingTrue));
        Assert.Equal(new[] { "L9", "K", "L11", "J", "L10", "K" }, Names(route));
    }

    [Fact]
    public void Facing_the_junction_the_router_took_nothing_changes()
    {
        string[] clearance = { "L9", "K", "L11", "J", "L10", "K" };
        var facingBack = OnL9 with { HeadingTrue = 168.88 };
        Assert.Equal(Route(null, clearance).TotalDistanceMeters, Route(facingBack, clearance).TotalDistanceMeters, 3);
    }

    [Fact]
    public void Nothing_ahead_that_meets_the_next_taxiway_leaves_the_route_as_it_was()
    {
        // South along K from between L10 and L11: L11 lies behind only, and K ahead never meets it.
        var south = new RouteAircraft(25.286510, 51.593697, 158.0);
        var router = new TaxiRouter(Graph) { Aircraft = south };
        int start = Node((25.286510, 51.593697));
        var route = router.FindConstrainedPath(start, Node((25.286940, 51.594578)), new List<string> { "K", "L11", "J" })!;
        Assert.True(RouteStraightOn.TurnsRoundAtStart(route, south.HeadingTrue));
    }

    [Fact]
    public void A_start_away_from_the_aircraft_is_not_judged_by_its_heading()
    {
        var far = OnL9 with { Latitude = OnL9.Latitude + 0.002 };
        Assert.True(RouteStraightOn.TurnsRoundAtStart(Route(far, "K", "L11", "J", "L10", "K"), OnL9.HeadingTrue));
    }

    // ---- Fields of straight taxiways, in metres on the equator ----

    private const double MetresPerDegree = 111132.0;

    private static TaxiPath T(string name, double x1, double y1, double x2, double y2) => new()
    {
        Name = name, Type = "T", StartType = "N", EndType = "N", Width = 98,
        StartLat = y1 / MetresPerDegree, StartLon = x1 / MetresPerDegree, EndLat = y2 / MetresPerDegree, EndLon = x2 / MetresPerDegree,
    };

    private static int At(TaxiGraph graph, double x, double y) => graph.FindNearestNode(y / MetresPerDegree, x / MetresPerDegree)!.NodeId;

    /// <summary>
    /// The aircraft on C at the origin, heading north. Behind it C meets B, which leads to F and over F to runway 09 at (200, -300).
    /// Ahead C goes on to D, whose far end E comes down onto B at that same junction with F.
    /// </summary>
    private static TaxiGraph RunwayBehind()
    {
        var starts = new List<StartPosition>
        {
            new() { RunwayName = "09", Latitude = -300 / MetresPerDegree, Longitude = 200 / MetresPerDegree, Heading = 90 },
            new() { RunwayName = "27", Latitude = -300 / MetresPerDegree, Longitude = 3200 / MetresPerDegree, Heading = 270 },
        };
        var runway = new Runway
        {
            RunwayID = "09", StartLat = starts[0].Latitude, StartLon = starts[0].Longitude, EndLat = starts[1].Latitude, EndLon = starts[1].Longitude,
            Heading = 90, Width = 150, Length = 3000 / 0.3048,
        };
        return TaxiGraph.Build(new List<TaxiPath>
        {
            T("C", 0, -100, 0, 0), T("C", 0, 0, 0, 100), T("D", 0, 100, 200, 100), T("E", 200, 100, 200, -100),
            T("B", -400, -100, 0, -100), T("B", 0, -100, 200, -100), T("B", 200, -100, 400, -100), T("B", 400, -100, 600, -100),
            T("B", 600, -100, 900, -100), T("F", 200, -100, 200, -240), T("F", 200, -240, 200, -300),
        }, new List<ParkingSpot>(), starts, new List<Runway> { runway });
    }

    // Joined at the junction with F, B has no leg left towards the runway: the router then ends the route at B's far end ([RTE-17]),
    // 700 m from the runway it was cleared to. The route that turns round gets there (review of 2026-12-24).
    [Fact]
    public void A_way_on_that_ends_short_of_the_runway_the_turning_route_reaches_is_refused()
    {
        var graph = RunwayBehind();
        int runway = At(graph, 200, -300);
        var north = new RouteAircraft(0, 0, 0);

        TaxiRoute Cleared(RouteAircraft? aircraft) => new TaxiRouter(graph) { Aircraft = aircraft }
            .FindConstrainedPath(At(graph, 0, 0), runway, new List<string> { "B" }, destinationIsRunway: true)!;

        var turning = Cleared(null);
        Assert.True(RouteStraightOn.TurnsRoundAtStart(turning, north.HeadingTrue));
        Assert.Equal(runway, turning.Segments[^1].ToNode.NodeId);
        Assert.Equal(runway, Cleared(north).Segments[^1].ToNode.NodeId);
    }

    private static string[] Names(TaxiRoute route)
    {
        var names = new List<string>();
        foreach (var s in route.Segments)
            if (s.TaxiwayName.Length > 0 && (names.Count == 0 || names[^1] != s.TaxiwayName)) names.Add(s.TaxiwayName);
        return names.ToArray();
    }
}
