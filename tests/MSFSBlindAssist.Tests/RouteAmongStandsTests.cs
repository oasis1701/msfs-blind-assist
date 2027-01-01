using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [RTE-51]: where the router is free to choose, a line drawn through a row of stands is not the way past them while a taxilane leads
/// round. LOWW 2026-12-28: the unnamed line through E 41 to E 47 was the shorter way to F 23, and an A350-1000's wing met the lamp mast
/// between two of those stands. The drawn airport here is that place turned east: the taxilane, the line 50 m south of it, and the
/// stands 26 m south of the line, 50 m apart, each led into from the line.
/// </summary>
public class RouteAmongStandsTests
{
    private const double LaneY = 50, LineY = 0, StandY = -26, StandRadiusFeet = 72;
    private const double MetersPerDegree = 111195.0;

    private static TaxiPath P((double X, double Y) a, (double X, double Y) b, string name = "", string type = "T") => new()
    {
        StartLat = a.Y / MetersPerDegree, StartLon = a.X / MetersPerDegree, EndLat = b.Y / MetersPerDegree, EndLon = b.X / MetersPerDegree,
        Name = name, Type = type, StartType = "N", EndType = type == "P" ? "P" : "N", Width = 98,
    };

    private static ParkingSpot Stand(int number, double x, double radius) => new()
    {
        Name = "E", Number = number, Latitude = StandY / MetersPerDegree, Longitude = x / MetersPerDegree, Radius = radius,
    };

    /// <param name="lane">Whether the taxilane beside the line is drawn.</param>
    /// <param name="laneIsRunway">Whether it is runway 09/27.</param>
    /// <param name="holdLines">Whether a runway's holding lines are drawn at both ends of the taxilane.</param>
    /// <param name="more">Further taxiways.</param>
    private static TaxiGraph Graph(bool lane = true, double radius = StandRadiusFeet, bool laneIsRunway = false, bool holdLines = false,
        IEnumerable<TaxiPath>? more = null)
    {
        var paths = new List<TaxiPath> { P((-100, LineY), (0, LineY)), P((400, LineY), (500, LineY)) };
        for (int x = 0; x < 400; x += 50) paths.Add(P((x, LineY), (x + 50, LineY)));
        for (int x = 50; x <= 350; x += 50) paths.Add(P((x, LineY), (x, StandY), type: "P"));
        if (lane)
        {
            paths.Add(P((0, LineY), (0, LaneY)));
            var along = P((0, LaneY), (400, LaneY));
            if (holdLines) along.StartType = along.EndType = "HS";
            paths.Add(along);
            paths.Add(P((400, LaneY), (400, LineY)));
        }
        paths.AddRange(more ?? []);
        var stands = Enumerable.Range(1, 7).Select(i => Stand(40 + i, i * 50, radius)).ToList();
        if (!laneIsRunway) return TaxiGraph.Build(paths, stands, new List<StartPosition>());
        double lat = LaneY / MetersPerDegree, west = -300 / MetersPerDegree, east = 700 / MetersPerDegree;
        return TaxiGraph.Build(paths, stands, new List<StartPosition>
        {
            new() { RunwayName = "09", Type = "R", Heading = 90, Latitude = lat, Longitude = west },
            new() { RunwayName = "27", Type = "R", Heading = 270, Latitude = lat, Longitude = east },
        }, new List<Runway>
        {
            new() { RunwayID = "09", Heading = 90, StartLat = lat, StartLon = west, EndLat = lat, EndLon = east, Length = 1000 / 0.3048, Width = 98 },
            new() { RunwayID = "27", Heading = 270, StartLat = lat, StartLon = east, EndLat = lat, EndLon = west, Length = 1000 / 0.3048, Width = 98 },
        });
    }

    private static int NodeAt(TaxiGraph graph, double x, double y) => graph.FindNearestNode(y / MetersPerDegree, x / MetersPerDegree)!.NodeId;

    private static TaxiRoute Route(TaxiGraph graph, (double X, double Y) to) =>
        new TaxiRouter(graph).FindShortestPath(NodeAt(graph, -100, LineY), NodeAt(graph, to.X, to.Y))!;

    private static bool Drives(TaxiGraph graph, TaxiRoute route, double x, double y) => route.Segments.Any(s => s.ToNode.NodeId == NodeAt(graph, x, y));

    [Fact]
    public void The_taxilane_is_taken_not_the_line_through_the_stands()
    {
        var graph = Graph();
        var route = Route(graph, (500, LineY));
        Assert.True(Drives(graph, route, 400, LaneY));
        Assert.False(Drives(graph, route, 200, LineY));
        // The length a pilot hears stays the length driven.
        Assert.Equal(700, route.TotalDistanceMeters, 0);
    }

    [Fact]
    public void A_stand_in_the_row_is_reached_over_the_line_from_its_nearer_end()
    {
        var graph = Graph();
        var near = Route(graph, (50, StandY));
        Assert.Equal(NodeAt(graph, 50, StandY), near.Segments[^1].ToNode.NodeId);
        Assert.False(Drives(graph, near, 0, LaneY));
        Assert.True(Drives(graph, Route(graph, (350, StandY)), 400, LaneY));
    }

    [Fact]
    public void With_no_taxilane_the_line_is_the_way()
    {
        var graph = Graph(lane: false);
        Assert.Equal(600, Route(graph, (500, LineY)).TotalDistanceMeters, 0);
    }

    [Fact]
    public void A_line_clear_of_the_stands_costs_nothing()
    {
        // A radius of 30 ft with the 15 m beside it ends 2 m short of the line.
        var graph = Graph(radius: 30);
        Assert.All(graph.Adjacency.Values.SelectMany(e => e).Where(e => e.PathType != "P"), e => Assert.Equal(0, e.AmongStandsMeters));
        Assert.Equal(600, Route(graph, (500, LineY)).TotalDistanceMeters, 0);
    }

    // KATL runway 27L to stand 7 (the pavement); RPLL (Manila) West 9 to runway 31 (the holding lines: 990 m beside runway 06/24).
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_runway_and_the_ground_inside_its_holding_lines_are_never_the_way_round_the_stands(bool laneIsRunway, bool holdLines)
    {
        var graph = Graph(laneIsRunway: laneIsRunway, holdLines: holdLines);
        var route = Route(graph, (500, LineY));
        Assert.True(Drives(graph, route, 200, LineY));
        Assert.Equal(600, route.TotalDistanceMeters, 0);
    }

    // Cleared on A with the short way to it behind: the way straight on is searched too, and went through the stands.
    [Fact]
    public void Going_straight_on_to_the_first_cleared_taxiway_goes_round_the_stands_too()
    {
        var graph = Graph(more: new[]
        {
            P((-100, LineY), (-200, LineY)), P((-200, LineY), (-200, 150)),
            P((500, LineY), (500, 150), "A"), P((500, 150), (200, 150), "A"), P((200, 150), (-200, 150), "A"), P((200, 150), (200, 250)),
        });
        TaxiRoute Cleared(double heading) => new TaxiRouter(graph) { Aircraft = new RouteAircraft(LineY, -100 / MetersPerDegree, heading) }
            .FindConstrainedPath(NodeAt(graph, -100, LineY), NodeAt(graph, 200, 250), new List<string> { "A" })!;
        Assert.True(Drives(graph, Cleared(270), -200, LineY));

        var ahead = Cleared(90);
        Assert.True(Drives(graph, ahead, 500, LineY));
        Assert.True(Drives(graph, ahead, 400, LaneY));
        Assert.False(Drives(graph, ahead, 200, LineY));
    }

    // The line and the taxilane are one loop from A, and A is straight behind: the free search's way there is that one edge, back past
    // the aircraft, and the way straight on, among the stands, was given up with it.
    [Fact]
    public void Where_the_way_round_the_stands_turns_the_aircraft_round_it_goes_straight_on_past_them()
    {
        var graph = Graph(more: new[] { P((0, -300), (0, LineY), "A") });
        TaxiRoute Cleared(double? heading) => new TaxiRouter(graph)
        {
            Aircraft = heading is { } h ? new RouteAircraft(LineY, 50 / MetersPerDegree, h) : null,
        }.FindConstrainedPath(NodeAt(graph, 50, LineY), NodeAt(graph, 0, -300), new List<string> { "A" })!;
        Assert.Equal(350, Cleared(null).TotalDistanceMeters, 0);

        var ahead = Cleared(90);
        Assert.Equal(1150, ahead.TotalDistanceMeters, 0);
        Assert.Equal(90, ahead.Segments[0].BearingDegrees, 0);
    }

    /// <summary>
    /// The aircraft at the origin of a line that runs east past two stands, heading east, with A's junction straight behind it and a
    /// loop from the line's end back to that junction. The stands are 56 m from the aircraft: it is not at one.
    /// </summary>
    internal static TaxiGraph TwoStandsAhead(double junctionX, double loopY, params TaxiPath[] more) => TaxiGraph.Build(new List<TaxiPath>
    {
        P((junctionX, 0), (0, 0)), P((0, 0), (50, 0)), P((50, 0), (100, 0)), P((100, 0), (150, 0)), P((150, 0), (200, 0)),
        P((50, 0), (50, StandY), type: "P"), P((100, 0), (100, StandY), type: "P"),
        P((200, 0), (200, loopY)), P((200, loopY), (junctionX, loopY)), P((junctionX, loopY), (junctionX, 0)),
    }.Concat(more).ToList(), new List<ParkingSpot> { Stand(1, 50, StandRadiusFeet), Stand(2, 100, StandRadiusFeet) }, new List<StartPosition>());

    internal static TaxiPath TaxiwayA(double x, double y1, double y2) => P((x, y1), (x, y2), "A");

    private static TaxiRoute HeadingEast(TaxiGraph graph, (double X, double Y) to) => new TaxiRouter(graph) { Aircraft = new RouteAircraft(0, 0, 90) }
        .FindConstrainedPath(NodeAt(graph, 0, 0), NodeAt(graph, to.X, to.Y), new List<string> { "A" })!;

    // The free search's way to a junction one edge straight behind is that edge: the lane beside the stands was never searched.
    [Fact]
    public void Round_to_a_junction_straight_behind_the_lane_ahead_is_taken_not_the_line_through_the_stands()
    {
        var graph = TwoStandsAhead(-200, 60, TaxiwayA(-200, -300, 0),
            P((0, 0), (0, 20)), P((0, 20), (150, 20)), P((150, 20), (150, 0)));
        var ahead = HeadingEast(graph, (-200, -300));
        Assert.True(Drives(graph, ahead, 150, 20));
        Assert.False(Drives(graph, ahead, 100, 0));
        Assert.Equal(1060, ahead.TotalDistanceMeters, 0);
    }

    // Straight behind, the way is among the stands only (1,500 m); A's next junction is reached clear of them (1,560 m).
    [Fact]
    public void A_way_clear_of_the_stands_to_another_junction_is_taken_before_one_among_them()
    {
        var graph = TwoStandsAhead(-400, -100, TaxiwayA(-400, 0, 150), TaxiwayA(-400, 150, 500),
            P((0, 0), (0, 480)), P((0, 480), (-200, 480)), P((-200, 480), (-200, 150)), P((-200, 150), (-400, 150)));
        var ahead = HeadingEast(graph, (-400, 500));
        Assert.True(Drives(graph, ahead, 0, 480));
        Assert.False(Drives(graph, ahead, 100, 0));
    }

    // A painted holding point can be put on the line after the graph is built; the halves lost their mark and the line cost less.
    [Fact]
    public void The_halves_of_a_split_edge_keep_their_share()
    {
        var graph = Graph();
        double Among() => graph.Adjacency.Values.SelectMany(e => e).Sum(e => e.AmongStandsMeters);
        double before = Among();
        Assert.NotNull(graph.InsertHoldingPointNodeOnEdge(LineY, 215 / MetersPerDegree, maxPerpMeters: 5));
        Assert.Equal(before, Among(), 0);
        Assert.All(graph.Adjacency.Values.SelectMany(e => e), e => Assert.InRange(e.AmongStandsMeters, 0, e.DistanceMeters));
    }

    // Two circles over one edge never count more than the edge itself; a stand with no radius counts nothing.
    [Fact]
    public void An_edge_counts_at_most_its_own_length()
    {
        var graph = Graph();
        Assert.All(graph.Adjacency.Values.SelectMany(e => e), e => Assert.InRange(e.AmongStandsMeters, 0, e.DistanceMeters));
        Assert.Contains(graph.Adjacency[NodeAt(graph, 200, LineY)], e => e.AmongStandsMeters == e.DistanceMeters);
        Assert.All(Graph(radius: 0).Adjacency.Values.SelectMany(e => e), e => Assert.Equal(0, e.AmongStandsMeters));
    }
}
