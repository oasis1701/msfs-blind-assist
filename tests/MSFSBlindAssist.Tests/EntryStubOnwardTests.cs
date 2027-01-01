// Tests for EntryStubOnward: the way on from a runway-destination hold to the runway, for a
// route that ends AT the hold (or whose cut-off tail stops short of the runway).
//
// Regression pinned: OTHH 34R via A (2026-12-26). The route's destination node, the one nearest the
// lineup point, is a node of A 7 m beside the pavement, 88 m past the hold. The tail cut off there
// "never reached" the runway, so no entry stub was kept, and after Continue the lineup tone cut
// 50 degrees left across the grass instead of following A round onto the runway.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class EntryStubOnwardTests
{
    private const double M_PER_DEG = 111132.0;

    // --- OTHH, from the fs2024 navdata ------------------------------------------------------

    internal static readonly (double Lat, double Lon)[] TaxiwayA =
    {
        (25.254846572875977, 51.624568939208984),
        (25.255149841308594, 51.62541198730469),
        (25.2552433013916, 51.62567138671875),       // the hold line (HSND)
        (25.255420684814453, 51.625972747802734),
        (25.255617141723633, 51.62616729736328),
        (25.25579833984375, 51.626285552978516),
        (25.256040573120117, 51.626373291015625),    // the first node on the runway's pavement
        (25.256282806396484, 51.626399993896484),
        (25.256561279296875, 51.62635040283203),
        (25.256996154785156, 51.626163482666016),
        (25.25718879699707, 51.62609100341797),
    };

    internal static TaxiGraph Othh34R()
    {
        var paths = new List<TaxiPath>();
        for (int i = 1; i < TaxiwayA.Length; i++)
            paths.Add(Line(TaxiwayA[i - 1], TaxiwayA[i], "A", i == 2 ? "HSND" : "N", startType: i == 3 ? "HSND" : "N"));
        var runway = new Runway
        {
            RunwayID = "34R", Heading = 338.1714782714844,
            StartLat = 25.25551986694336, StartLon = 51.626800537109375,
            EndLat = 25.296022415161133, EndLon = 51.608856201171875,
            Length = 15908, Width = 192,
        };
        return TaxiGraph.Build(paths, new List<ParkingSpot>(), new List<StartPosition>
        {
            new() { RunwayName = "16L", Latitude = 25.295822143554688, Longitude = 51.608951568603516, Heading = 158.1714630126953 },
            new() { RunwayName = "34R", Latitude = 25.255720138549805, Longitude = 51.626712799072266, Heading = 338.1714782714844 },
        }, new List<Runway> { runway });
    }

    [Fact]
    public void Othh_34R_the_taxiway_is_followed_from_the_hold_onto_the_runway()
    {
        var graph = Othh34R();
        var shape = RunwayShape.For(graph.RunwayCenterlines.Single());

        // As the route is built: past the hold line, to the node nearest the lineup point.
        var route = Route(graph, TaxiwayA[..6]);
        var end = route.Segments[^1].ToNode;
        Assert.False(shape.Contains(end.Latitude, end.Longitude, 0.0));
        Assert.Equal(TaxiNodeType.HoldShort, route.Segments[1].ToNode.Type);
        var onward = EntryStubOnward.Find(graph, route, 1, "34R", 338.1714782714844, end);
        Assert.NotNull(onward);
        AssertPath(onward!, TaxiwayA[6]);
        Assert.True(shape.Contains(onward![^1].Lat, onward[^1].Lon, 0.0));

        // And from the hold line itself, had the route ended there.
        var held = Route(graph, TaxiwayA[..3]);
        AssertPath(EntryStubOnward.Find(graph, held, 1, "34R", 338.1714782714844, held.Segments[^1].ToNode)!,
            TaxiwayA[3], TaxiwayA[4], TaxiwayA[5], TaxiwayA[6]);
    }

    // --- Synthetic field --------------------------------------------------------------------
    // Runway 36 on longitude 0, 3 km long and 45 m wide; metres east of the centreline, metres north.

    private static (double Lat, double Lon) At(double east, double north) => (north / M_PER_DEG, east / M_PER_DEG);

    private static readonly (double, double) Before = At(200, 100), Hold = At(100, 100);

    [Fact]
    public void Straight_across_is_taken_and_ends_on_the_pavement()
    {
        var graph = Field(Line(Hold, At(50, 100), "A"), Line(At(50, 100), At(0, 100), "A"), Line(At(0, 100), At(-100, 100), "A"));
        AssertPath(Find(graph)!, At(50, 100), At(0, 100));
    }

    [Fact]
    public void An_edge_that_passes_over_the_runway_with_no_node_on_it_reaches_it()
    {
        var graph = Field(Line(Hold, At(-100, 100), "A"));
        AssertPath(Find(graph)!, At(-100, 100));
    }

    [Fact]
    public void A_taxiway_of_another_name_is_not_followed()
    {
        var graph = Field(Line(Hold, At(0, 100), "B"));
        Assert.Null(Find(graph));
    }

    [Fact]
    public void An_unnamed_piece_of_the_entry_is_followed()
    {
        var graph = Field(Line(Hold, At(50, 100), ""), Line(At(50, 100), At(0, 100), "A"));
        AssertPath(Find(graph)!, At(50, 100), At(0, 100));
    }

    [Fact]
    public void Of_several_ways_on_the_shortest_to_the_pavement_is_taken()
    {
        var graph = Field(
            Line(Hold, At(60, 100), "A"),
            Line(At(60, 100), At(60, 200), "A"), Line(At(60, 200), At(0, 200), "A"),
            Line(At(60, 100), At(0, 130), "A"));
        AssertPath(Find(graph)!, At(60, 100), At(0, 130));
    }

    // EGLL 09R via NB10's shape: one curve bends onto the runway against the takeoff heading, one with it.
    [Fact]
    public void A_curve_that_arrives_facing_back_is_taken_only_when_there_is_no_other()
    {
        TaxiPath toFork = Line(Hold, At(60, 100), "A"), back = Line(At(60, 100), At(10, 0), "A");
        var both = Field(toFork, back, Line(At(60, 100), At(40, 180), "A"), Line(At(40, 180), At(5, 240), "A"));
        AssertPath(Find(both)!, At(60, 100), At(40, 180), At(5, 240));
        AssertPath(Find(Field(toFork, back))!, At(60, 100), At(10, 0));
    }

    // Lining up far down the runway from the entry the route was given gives away runway without a word.
    [Theory]
    [InlineData(230, true)]
    [InlineData(270, false)]
    public void A_way_on_far_down_the_runway_from_the_route_s_entry_is_refused(double north, bool taken)
    {
        var graph = Field(Line(Hold, At(60, 100), "A"), Line(At(60, 100), At(60, north), "A"), Line(At(60, north), At(0, north), "A"));
        var route = Route(graph, Before, Hold);
        Assert.Equal(taken, EntryStubOnward.Find(graph, route, 0, "36", 0.0, route.Segments[^1].ToNode) != null);
        // Seen from the other end that way on gives the pilot more runway.
        Assert.NotNull(EntryStubOnward.Find(graph, route, 0, "18", 180.0, route.Segments[^1].ToNode));
    }

    // Second review 2026-12-26: the limit was measured from the destination node also for a route that never came to it. A clearance
    // ending on N2, 600 m down the runway, ends there because the pilot asked for it, and its way on was refused.
    [Fact]
    public void A_route_ended_on_a_taxiway_far_down_the_runway_is_measured_from_its_own_end()
    {
        var graph = Field(Line(At(100, 700), At(60, 700), "A"), Line(At(60, 700), At(0, 700), "A"));
        var route = Route(graph, At(100, 700), At(60, 700));
        AssertPath(EntryStubOnward.Find(graph, route, 0, "36", 0.0, NodeAt(graph, Hold))!, At(0, 700));
    }

    // And a tail that touches the runway far down it settled, just by being there, that the route reached its runway: the warning
    // about the node 450 m aside was no longer spoken.
    [Theory]
    [InlineData(100, true)]
    [InlineData(240, true)]
    [InlineData(260, false)]
    public void Only_a_stub_that_meets_the_runway_near_the_entry_settles_that_it_is_reached(double north, bool near)
    {
        var graph = Field(Line(Hold, At(0, 100), "A"));
        var entry = NodeAt(graph, Hold);
        var stub = new[] { At(100, north), At(60, north), At(0, north) };
        Assert.Equal(near, EntryStubOnward.MeetsRunwayNearEntry(graph, stub, "36", 0.0, entry));
        Assert.True(EntryStubOnward.MeetsRunwayNearEntry(graph, stub, "18", 180.0, entry));
        Assert.False(EntryStubOnward.MeetsRunwayNearEntry(graph, null, "36", 0.0, entry));
    }

    // The lineup tone hands over 8 m before the stub's end, which must not be before the pavement's edge.
    [Theory]
    [InlineData(21)]
    [InlineData(14)]
    [InlineData(5)]
    public void The_way_on_ends_well_inside_the_edge(double east)
    {
        var path = Find(Field(Line(Hold, At(east, 100), "A")))!;
        double endEast = path[^1].Lon * M_PER_DEG;
        Assert.InRange(endEast, -1.0, 22.5 - 8.0);
        Assert.Equal(100.0, path[^1].Lat * M_PER_DEG, 1);
    }

    [Fact]
    public void It_never_goes_back_over_a_node_of_the_route()
    {
        // Past the hold the taxiway loops round, by turns of 90 degrees, to a node behind the hold and leaves for the runway there.
        (double, double) mid = At(150, 100);
        var graph = Field(new[] { Before, mid }, Line(mid, Hold, "A", "HSND"),
            Line(Hold, At(100, 180), "A", startType: "HSND"), Line(At(100, 180), At(150, 180), "A"), Line(At(150, 180), mid, "A"),
            Line(mid, At(60, 20), "A"), Line(At(60, 20), At(0, 20), "A"));
        Assert.Null(EntryStubOnward.Find(graph, Route(graph, Before, mid, Hold), 1, "36", 0.0, null));
        // The loop itself is one it would take: from a route that did not come over that node it is found.
        Assert.NotNull(EntryStubOnward.Find(graph, Route(graph, At(50, 100), Hold), 0, "36", 0.0, null));
    }

    [Fact]
    public void It_never_turns_back_on_itself()
    {
        // Past the hold the taxiway doubles back (about 170 degrees) before it goes to the runway.
        var graph = Field(Line(Hold, At(60, 100), "A"), Line(At(60, 100), At(160, 118), "A"), Line(At(160, 118), At(0, 200), "A"));
        Assert.Null(Find(graph));
    }

    [Fact]
    public void A_runway_farther_than_the_limit_is_not_reached()
    {
        // KVPS 12: the route "reaches" the runway at a node 900 m to its side.
        var graph = Field(new[] { At(1000, 100), At(900, 100) }, Line(At(900, 100), At(0, 100), "A"));
        Assert.Null(EntryStubOnward.Find(graph, Route(graph, At(1000, 100), At(900, 100)), 0, "36", 0.0, null));
    }

    [Fact]
    public void What_the_cut_tail_already_used_counts_toward_the_limit()
    {
        // 450 m from the first node to the runway: too far from a hold there, near enough from a hold 100 m on.
        var graph = Field(new[] { At(550, 100), At(450, 100) }, Line(At(450, 100), At(350, 100), "A"), Line(At(350, 100), At(0, 100), "A"));
        var route = Route(graph, At(550, 100), At(450, 100), At(350, 100));
        Assert.NotNull(EntryStubOnward.Find(graph, route, 1, "36", 0.0, null));
        Assert.Null(EntryStubOnward.Find(graph, route, 0, "36", 0.0, null));
    }

    // The tail behind the hold is part of the stub: a runway it crosses would be crossed after the one stop too.
    [Theory]
    [InlineData(30)]   // off the other runway again at the tail's end
    [InlineData(60)]   // still on it there
    public void Another_runway_crossed_on_the_cut_tail_is_refused(double tailEnd)
    {
        var graph = Field(new[] { At(200, 100), At(120, 100) }, 60, Line(At(120, 100), At(tailEnd, 100), "A"), Line(At(tailEnd, 100), At(0, 100), "A"));
        Assert.Null(EntryStubOnward.Find(graph, Route(graph, At(200, 100), At(120, 100), At(tailEnd, 100)), 0, "36", 0.0, null));
    }

    [Fact]
    public void Another_runway_crossed_and_left_on_the_way_is_refused()
    {
        // Runway 17/35, 60 m east of 18/36, lies between the hold and 36: crossed whole, so no stub.
        var graph = Field(new[] { At(200, 100), At(120, 100) }, 60, Line(At(120, 100), At(0, 100), "A"));
        Assert.Null(EntryStubOnward.Find(graph, Route(graph, At(200, 100), At(120, 100)), 0, "36", 0.0, null));
    }

    [Fact]
    public void Another_runway_that_runs_into_the_destination_s_pavement_is_rolled_over()
    {
        // The pavements overlap, as intersecting runways at a threshold do; the caller names it at the hold.
        var graph = Field(new[] { At(200, 100), At(120, 100) }, 30, Line(At(120, 100), At(0, 100), "A"));
        AssertPath(EntryStubOnward.Find(graph, Route(graph, At(200, 100), At(120, 100)), 0, "36", 0.0, null)!, At(0, 100));
    }

    [Fact]
    public void Another_runway_s_hold_line_on_the_way_is_never_passed()
    {
        var graph = Field(Line(Hold, At(60, 100), "A", "HSND"), Line(At(60, 100), At(0, 100), "A", startType: "HSND"));
        var line = NodeAt(graph, At(60, 100));
        line.HoldShortName = "runway 09 at A";
        Assert.Null(Find(graph));
        line.HoldShortName = "runway 18 at A";   // the same runway, named for its other end
        Assert.NotNull(Find(graph));
    }

    [Fact]
    public void A_stand_lead_in_is_never_followed()
    {
        var lead = Line(Hold, At(0, 100), "");
        lead.Type = "P";
        Assert.Null(Find(Field(lead)));
    }

    // --- helpers ----------------------------------------------------------------------------

    private static TaxiGraph Field(params TaxiPath[] beyondHold) => Field(new[] { Before, Hold }, null, beyondHold);
    private static TaxiGraph Field((double, double)[] approach, params TaxiPath[] beyondHold) => Field(approach, null, beyondHold);

    private static TaxiGraph Field((double, double)[] approach, double? secondRunwayEast, params TaxiPath[] beyondHold)
    {
        var paths = new List<TaxiPath> { Line(approach[0], approach[1], "A", "HSND") };
        paths.AddRange(beyondHold);
        var starts = new List<StartPosition> { Start("36", At(0, 0), 0), Start("18", At(0, 3000), 180) };
        var runways = new List<Runway> { Rwy("36", 0) };
        if (secondRunwayEast is { } east)
        {
            starts.Add(Start("35", At(east, 0), 0));
            starts.Add(Start("17", At(east, 3000), 180));
            runways.Add(Rwy("35", east));
        }
        return TaxiGraph.Build(paths, new List<ParkingSpot>(), starts, runways);
    }

    private static Runway Rwy(string id, double east) => new()
    {
        RunwayID = id, Heading = 0,
        StartLat = At(east, 0).Lat, StartLon = At(east, 0).Lon,
        EndLat = At(east, 3000).Lat, EndLon = At(east, 3000).Lon,
        Length = 3000 / 0.3048, Width = 45 / 0.3048,
    };

    private static StartPosition Start(string name, (double Lat, double Lon) p, double heading)
        => new() { RunwayName = name, Latitude = p.Lat, Longitude = p.Lon, Heading = heading };

    private static TaxiPath Line((double Lat, double Lon) a, (double Lat, double Lon) b, string name,
        string endType = "N", string startType = "N")
        => new()
        {
            StartLat = a.Lat, StartLon = a.Lon, EndLat = b.Lat, EndLon = b.Lon,
            Name = name, Type = "PT", StartType = startType, EndType = endType, Width = 75,
        };

    private static IReadOnlyList<(double Lat, double Lon)>? Find(TaxiGraph graph)
        => EntryStubOnward.Find(graph, Route(graph, Before, Hold), 0, "36", 0.0, null);

    private static TaxiNode NodeAt(TaxiGraph graph, (double Lat, double Lon) p)
        => graph.Nodes.Values.MinBy(n => TaxiGraph.FastDistanceMeters(p.Lat, p.Lon, n.Latitude, n.Longitude))!;

    private static TaxiRoute Route(TaxiGraph graph, params (double Lat, double Lon)[] points)
    {
        var route = new TaxiRoute();
        for (int i = 1; i < points.Length; i++)
        {
            var from = NodeAt(graph, points[i - 1]);
            var to = NodeAt(graph, points[i]);
            route.Segments.Add(new TaxiRouteSegment
            {
                FromNode = from, ToNode = to, TaxiwayName = "A",
                DistanceMeters = TaxiGraph.FastDistanceMeters(from.Latitude, from.Longitude, to.Latitude, to.Longitude),
            });
        }
        return route;
    }

    /// <summary>The way on goes over these points, and at most <see cref="EntryStubOnward.InsideEdgeMeters"/> on from the last.</summary>
    private static void AssertPath(IReadOnlyList<(double Lat, double Lon)> path, params (double Lat, double Lon)[] expected)
    {
        Assert.InRange(path.Count, expected.Length, expected.Length + 1);
        for (int i = 0; i < expected.Length; i++)
            Assert.True(TaxiGraph.FastDistanceMeters(expected[i].Lat, expected[i].Lon, path[i].Lat, path[i].Lon) < 2.0,
                $"point {i} is at {path[i].Lat:F6},{path[i].Lon:F6}");
        Assert.True(TaxiGraph.FastDistanceMeters(expected[^1].Lat, expected[^1].Lon, path[^1].Lat, path[^1].Lon) < EntryStubOnward.InsideEdgeMeters + 2.0);
    }
}
