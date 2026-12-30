using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// A plain route (no taxiways named) from a stand starts at that stand. Found at OTHH C8 on 2026-12-26: the aircraft stood 4 m from
/// the stand's own point, the search for a start AHEAD skips every point within 5 m, and the next one within 90 degrees of the nose
/// was C6, the stand next door, 68 m to the right. The route to A1 began on C6's lead-in, and the route to C6 could not be built at
/// all. Metres on the equator, north then east, as in <see cref="OrphanParkingIslandBridgeTests"/>; the places are C8's and C6's.
/// </summary>
public class RouteStartOnStandTests
{
    private const double M = 1.0 / 111132.0;
    private const double NoseIn = 68;

    private static TaxiPath Path(string type, string end, double n1, double e1, double n2, double e2, string name = "") => new()
    {
        Name = name, Type = type, Width = 60, StartType = "N", EndType = end,
        StartLat = n1 * M, StartLon = e1 * M, EndLat = n2 * M, EndLon = e2 * M,
    };

    private static readonly TaxiGraph Graph = TaxiGraph.Build(new List<TaxiPath>
    {
        Path("P", "P", -12, -40, 4, 0), Path("PT", "N", -33, -92, -12, -40),       // C8
        Path("P", "P", -80, -14, -63, 27), Path("PT", "N", -100, -65, -80, -14),   // C6
        Path("PT", "N", -33, -92, -56, -83, "W1"), Path("PT", "N", -56, -83, -100, -65, "W1"),
    }, new List<ParkingSpot>(), new List<StartPosition>(), null);

    private static (int North, int East) StartFrom(double north, double east, double heading)
    {
        var node = Graph.FindNearestNodeInDirection(north * M, east * M, heading, excludeBridgeOnlyStandStubs: true)!;
        return ((int)Math.Round(node.Latitude / M), (int)Math.Round(node.Longitude / M));
    }

    /// <summary>Along the stand's own line: on its point, as it stood at C8, and 8, 15 and 25 m either side of it (another
    /// aircraft's stop is further in or out than the point).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(-8)]
    [InlineData(-25)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(15)]
    [InlineData(25)]
    public void Parked_nose_in_the_route_starts_at_the_stand_itself(double furtherIn)
    {
        double a = NoseIn * Math.PI / 180;
        Assert.Equal((4, 0), StartFrom(4 + furtherIn * Math.Cos(a), furtherIn * Math.Sin(a), NoseIn));
    }

    [Fact]
    public void Parked_nose_out_on_the_point_it_starts_at_the_stand_too()
        => Assert.Equal((4, 0), StartFrom(4, 0, NoseIn + 180));

    /// <summary>Out of the stand, on the way past it, ahead still counts: here the stand's point is the nearest one, 14 m to the left
    /// and a little behind, and its lead-in lies across the nose, not behind the tail.</summary>
    [Fact]
    public void Passing_a_stand_it_starts_ahead_as_before()
        => Assert.Equal((-63, 27), StartFrom(-5, 11, NoseIn + 90));

    /// <summary>More than 30 m past its point the aircraft is not on that stand any more, though the point is still the nearest.</summary>
    [Theory]
    [InlineData(28, 500)]
    [InlineData(32, 600)]
    public void Far_past_the_point_it_is_not_parked_there(double furtherIn, int expectedNorth)
    {
        var g = TaxiGraph.Build(new List<TaxiPath>
        {
            Path("P", "P", 460, 0, 500, 0), Path("PT", "N", 460, 0, 460, 200, "S"),
            Path("PT", "N", 460, 200, 600, 200, "E"), Path("PT", "N", 600, 200, 600, 0, "N"),
        }, new List<ParkingSpot>(), new List<StartPosition>(), null);

        var node = g.FindNearestNodeInDirection((500 + furtherIn) * M, 0, 0, excludeBridgeOnlyStandStubs: true)!;
        Assert.Equal(expectedNorth, (int)Math.Round(node.Latitude / M));
    }

    /// <summary>A stand one taxis through, with a way out ahead and one behind (467 of the 7,629 stands measured, PHNL P 172 for one):
    /// it is left forwards, so the route starts ahead as it always did, whichever way the aircraft faces.</summary>
    [Theory]
    [InlineData(500, 0, 540)]
    [InlineData(500, 180, 460)]
    [InlineData(503, 0, 540)]
    [InlineData(512, 0, 540)]
    [InlineData(488, 180, 460)]
    [InlineData(515, 10, 540)]
    public void A_stand_with_a_way_out_ahead_is_left_forwards(double north, double heading, int expectedNorth)
    {
        var through = TaxiGraph.Build(new List<TaxiPath>
        {
            Path("P", "P", 460, 0, 500, 0), Path("P", "P", 540, 0, 500, 0),
            Path("PT", "N", 460, 0, 460, 200, "S"), Path("PT", "N", 540, 0, 540, 200, "N"),
            Path("PT", "N", 460, 200, 540, 200, "E"),
        }, new List<ParkingSpot>(), new List<StartPosition>(), null);

        var node = through.FindNearestNodeInDirection(north * M, 0, heading, excludeBridgeOnlyStandStubs: true)!;
        Assert.Equal(expectedNorth, (int)Math.Round(node.Latitude / M));
    }

    /// <summary>The caller's component reaches the stand search too: a stand on an island is no start for a route on the network.</summary>
    [Fact]
    public void A_stand_off_the_destinations_network_is_no_start()
    {
        var g = TaxiGraph.Build(new List<TaxiPath>
        {
            Path("P", "P", -40, 0, 0, 0),
            Path("PT", "N", 300, 0, 300, 100, "A"), Path("PT", "N", 300, 100, 300, 200, "A"), Path("PT", "N", 300, 200, 300, 300, "A"),
        }, new List<ParkingSpot>(), new List<StartPosition>(), null);
        var network = g.FindNearestNode(300 * M, 100 * M)!;
        var stand = g.FindNearestNode(0, 0)!;
        Assert.NotEqual(network.ComponentId, stand.ComponentId);

        Assert.Equal(stand.NodeId, g.FindNearestNodeInDirection(0, 0, 0)!.NodeId);
        Assert.Equal(network.ComponentId, g.FindNearestNodeInDirection(0, 0, 0, requiredComponentId: network.ComponentId)!.ComponentId);
    }

    /// <summary>The route's first leg is the stand's own lead-in, so an aircraft at the stand is on its line from the start. It has not
    /// joined it by that while it stands on that leg nose in, or off-route detection would run from the first metre of the pushback. The
    /// leg ends 25 m before its end node (the segment advance): from there the latch sets as it does for any route.</summary>
    [Theory]
    [InlineData(TaxiNodeType.Parking, 0, 68, false)]    // at the stand, nose in, and back along the lead-in
    [InlineData(TaxiNodeType.Parking, 0, 140, false)]   // not yet round
    [InlineData(TaxiNodeType.Parking, 0, 170, true)]    // round far enough to taxi off
    [InlineData(TaxiNodeType.Parking, 0, 248, true)]    // nose out
    [InlineData(TaxiNodeType.Parking, 1, 68, true)]     // past the lead-in: as before
    [InlineData(TaxiNodeType.Normal, 0, 68, true)]      // a route that starts on a taxiway: as before
    public void Nose_in_at_its_first_stand_the_aircraft_has_not_joined_the_route(TaxiNodeType from, int index, double heading, bool joins)
    {
        var leadIn = new TaxiRouteSegment
        {
            FromNode = new TaxiNode { NodeId = 1, Type = from, Latitude = 4 * M, Longitude = 0 },
            ToNode = new TaxiNode { NodeId = 2, Latitude = -12 * M, Longitude = -40 * M },
        };
        Assert.Equal(joins, !TaxiGuidanceManager.IsStillToBePushedBack(leadIn, index, heading));
    }

    /// <summary>On the stand's own lead-in the stand is the node ahead, so the route's start was its destination and none could be
    /// built: EDDM 155 from 60 m before it, 2026-12-27, "Could not calculate a route to the destination.", and so no docking either.
    /// The route starts where the lead-in does. Of two ways in it is the one the aircraft is on; ahead of the stand there is none.</summary>
    [Fact]
    public void On_the_lead_in_the_route_starts_where_the_lead_in_does()
    {
        double a = NoseIn * Math.PI / 180, lat = (4 - 30 * Math.Cos(a)) * M, lon = -30 * Math.Sin(a) * M;
        var c8 = Graph.FindNearestNode(4 * M, 0)!;
        Assert.Equal(c8.NodeId, Graph.FindNearestNodeInDirection(lat, lon, NoseIn)!.NodeId);
        var start = Graph.StandLeadInStart(c8.NodeId, lat, lon)!;
        Assert.Equal((-12, -40), ((int)Math.Round(start.Latitude / M), (int)Math.Round(start.Longitude / M)));
        Assert.Single(new TaxiRouter(Graph).FindShortestPath(start.NodeId, c8.NodeId)!.Segments);

        Assert.Null(Graph.StandLeadInStart(c8.NodeId, (4 + 30 * Math.Cos(a)) * M, 30 * Math.Sin(a) * M));
        Assert.Null(Graph.StandLeadInStart(start.NodeId, lat, lon));   // no stand
        // A deice pad's node is a taxiway point (EFHK and LSZH F1, 2026-12-28): the way back along the taxiway the aircraft came by.
        double back = NavigationCalculator.CalculateBearing(start.Latitude, start.Longitude, c8.Latitude, c8.Longitude) * Math.PI / 180;
        Assert.Equal(c8.NodeId, Graph.StandLeadInStart(start.NodeId,
            start.Latitude + 20 * Math.Cos(back) * M, start.Longitude + 20 * Math.Sin(back) * M, toPad: true)!.NodeId);

        var through = TaxiGraph.Build(new List<TaxiPath>
        {
            Path("P", "P", 460, 0, 500, 0), Path("P", "P", 540, 0, 500, 0),
            Path("PT", "N", 460, 0, 460, 200, "S"), Path("PT", "N", 540, 0, 540, 200, "N"),
        }, new List<ParkingSpot>(), new List<StartPosition>(), null);
        int stand = through.FindNearestNode(500 * M, 0)!.NodeId;
        Assert.Equal(540, (int)Math.Round(through.StandLeadInStart(stand, 525 * M, 0)!.Latitude / M));
        Assert.Equal(460, (int)Math.Round(through.StandLeadInStart(stand, 475 * M, 0)!.Latitude / M));
    }

    /// <summary>The route's spoken length is what is left of it from the aircraft: at EFHK pad 601, 40 m before the pad on a lead-in of
    /// 168 m, "170 metres" was said just before docking's "40 metres to stop." (2026-12-28).</summary>
    [Theory]
    [InlineData(30, 0, 30)]
    [InlineData(30, 10, 30)]
    [InlineData(30, 60, 43)]       // beside the lead-in, not on it: the whole route
    [InlineData(60, 0, 43)]        // before its start
    [InlineData(-10, 0, 0)]        // past its end
    public void The_length_said_is_what_is_left_from_the_aircraft(double before, double beside, double left)
    {
        var c8 = Graph.FindNearestNode(4 * M, 0)!;
        var start = Graph.FindNearestNode(-12 * M, -40 * M)!;
        var route = new TaxiRouter(Graph).FindShortestPath(start.NodeId, c8.NodeId)!;
        double way = NavigationCalculator.CalculateBearing(start.Latitude, start.Longitude, c8.Latitude, c8.Longitude) * Math.PI / 180;
        double lat = c8.Latitude + (-before * Math.Cos(way) - beside * Math.Sin(way)) * M,
               lon = c8.Longitude + (-before * Math.Sin(way) + beside * Math.Cos(way)) * M;
        Assert.InRange(TaxiGuidanceManager.MetresLeft(route, lat, lon), left - 0.7, left + 0.7);

        // A pad's mark 12 m before the taxiway point the route ends at.
        var mark = (c8.Latitude - 12 * Math.Cos(way) * M, c8.Longitude - 12 * Math.Sin(way) * M);
        Assert.InRange(TaxiGuidanceManager.MetresLeft(route, lat, lon, mark), Math.Max(left - 12, 0) - 0.7, Math.Max(left - 12, 0) + 0.7);
    }

    /// <summary>"You are already at C 8." is for an aircraft at the stand; short of it on the lead-in it still has to roll.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(25, true)]      // past the point, as far as it still counts as parked there
    [InlineData(-14, true)]     // a stop short of the point
    [InlineData(-20, false)]
    [InlineData(-40, false)]
    public void Only_at_the_stand_is_the_aircraft_already_there(double furtherIn, bool there)
    {
        double a = NoseIn * Math.PI / 180, lat = (4 + furtherIn * Math.Cos(a)) * M, lon = furtherIn * Math.Sin(a) * M;
        var c8 = Graph.FindNearestNode(4 * M, 0)!;
        Assert.Equal(there, Graph.IsAtThisStand(c8.NodeId, lat, lon, NoseIn));
        Assert.False(Graph.IsAtThisStand(Graph.FindNearestNode(-63 * M, 27 * M)!.NodeId, lat, lon, NoseIn));   // C6, next door
        Assert.False(Graph.IsAtThisStand(Graph.FindNearestNode(-12 * M, -40 * M)!.NodeId, -12 * M, -40 * M, NoseIn));   // no stand at all
    }

    /// <summary>A runway no taxiway reaches ends at the network's nearest node, and at BGBW, CYPH and CYVP that is the stand the aircraft
    /// is on: with the stand as its start too there is no route, and "You are already at Runway 24." was said 160 m away from it. The
    /// route starts ahead there, as it does off a stand.</summary>
    [Fact]
    public void Without_its_own_stand_the_search_answers_with_a_node_ahead()
    {
        int own = Graph.FindNearestNode(4 * M, 0)!.NodeId, nextDoor = Graph.FindNearestNode(-63 * M, 27 * M)!.NodeId;
        Assert.Equal(own, Graph.FindNearestNodeInDirection(4 * M, 0, NoseIn + 10)!.NodeId);
        Assert.Equal(nextDoor, Graph.FindNearestNodeInDirection(4 * M, 0, NoseIn + 10, ownStandCounts: false)!.NodeId);
    }

    /// <summary>Everything the guidance manager does with it, from the source text ([VP-1]: the manager has no harness).</summary>
    [Fact]
    public void The_guidance_manager_uses_both()
    {
        string manager = File.ReadAllText(System.IO.Path.Combine(RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.cs"));
        Assert.Contains("_hasJoinedRoute |= !IsStillToBePushedBack(currentSeg, _currentSegmentIndex, headingTrue);", manager);
        Assert.DoesNotContain("_hasJoinedRoute = true;", manager);

        string routing = File.ReadAllText(System.IO.Path.Combine(RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.Routing.cs"));
        foreach (string call in routing.Split("FindNearestNodeInDirection(").Skip(1))
            Assert.Contains("excludeBridgeOnlyStandStubs: true", call[..Math.Min(300, call.IndexOf(';'))]);
        // Asked before the refusal's rollback, which puts back the graph from before this call (none on the session's first route).
        // Never for a runway, whose end node can be the stand.
        int asked = routing.IndexOf("bool atStand = !isRunwayDestination && _graph.IsAtThisStand(destinationNodeId, aircraftLat, aircraftLon, aircraftHeading);", StringComparison.Ordinal);
        Assert.InRange(asked, 0, routing.IndexOf("no route ac=", StringComparison.Ordinal));
        int again = routing.IndexOf("if (isRunwayDestination && startNode?.NodeId == destinationNodeId)", StringComparison.Ordinal);
        Assert.InRange(routing.IndexOf("ownStandCounts: false", StringComparison.Ordinal), again, again + 400);
        // A heading without a runway is a stand's or a deice pad's; a place and a landing exit have none.
        int leadIn = routing.IndexOf("startNode = _graph.StandLeadInStart(destinationNodeId, aircraftLat, aircraftLon, toPad: destinationHeading.HasValue) ?? startNode;", StringComparison.Ordinal);
        Assert.InRange(leadIn, again, routing.IndexOf("routeStartNodeId = startNode.NodeId;", StringComparison.Ordinal));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(System.IO.Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }
}
