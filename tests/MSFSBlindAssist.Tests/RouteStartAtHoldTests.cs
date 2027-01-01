using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Calculate pressed while the aircraft stands at the hold line of the runway it is routed to. OTHH 34L on L, 2026-12-27: the route
/// started ON that line's node, so the line was behind its first segment and could not stop it. The stop came at the next place the
/// route offered: another taxiway's hold after a way round, or, on a drawn-out entry as here, 53 m from the runway's centreline.
/// </summary>
public class RouteStartAtHoldTests
{
    private static TaxiPath T(string name, double e1, double n1, double e2, double n2, string startType = "N", string endType = "N") => new()
    {
        Name = name, Type = "T", StartType = startType, EndType = endType, Width = 98,
        StartLat = RunwayFixture.Lat(n1), StartLon = RunwayFixture.Lon(e1), EndLat = RunwayFixture.Lat(n2), EndLon = RunwayFixture.Lon(e2),
    };

    /// <summary>Runway 09 from the origin east; L comes down to it from the north, its hold line at 121 m, then bends onto the runway.</summary>
    private static TaxiGraph Field(string line = "HSND") => Field(new List<TaxiPath>
    {
        T("L", 15, 400, 15, 145), T("L", 15, 145, 15, 121, endType: line), T("L", 15, 121, 17, 104, startType: line),
        T("L", 17, 104, 25, 78), T("L", 25, 78, 39, 53), T("L", 39, 53, 57, 33), T("L", 57, 33, 80, 17), T("L", 80, 17, 102, 6),
    });

    private static TaxiGraph Field(List<TaxiPath> paths) => TaxiGraph.Build(paths, new List<ParkingSpot>(),
    new List<StartPosition>
    {
        new() { RunwayName = "09", Latitude = RunwayFixture.Lat(0), Longitude = RunwayFixture.Lon(0), Heading = 90 },
        new() { RunwayName = "27", Latitude = RunwayFixture.Lat(0), Longitude = RunwayFixture.Lon(3000), Heading = 270 },
    },
    new List<Runway>
    {
        new()
        {
            RunwayID = "09", StartLat = RunwayFixture.Lat(0), StartLon = RunwayFixture.Lon(0),
            EndLat = RunwayFixture.Lat(0), EndLon = RunwayFixture.Lon(3000), Heading = 90, Width = 197, Length = 3000 / 0.3048,
        },
    });

    private static TaxiRoute Load(double north, double heading = 180, bool cleared = true)
        => LoadInto(north, heading, cleared).CurrentRoute!;

    private static TaxiGuidanceManager LoadInto(double north, double heading = 180, bool cleared = true)
    {
        var graph = Field();
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", RunwayFixture.Lat(north), RunwayFixture.Lon(15), heading,
            graph.FindNearestNode(RunwayFixture.Lat(6), RunwayFixture.Lon(102))!.NodeId, "Runway 09",
            cleared ? new List<string> { "L" } : null,
            destinationHeading: 90, destinationThresholdLat: RunwayFixture.Lat(0), destinationThresholdLon: RunwayFixture.Lon(60),
            destinationHeadingTrue: 90, isRunwayDestination: true, prebuiltGraph: graph));
        return manager;
    }

    // The same day, live: the line lay 3 m behind, and "Sharp turn right onto taxiway L." came right before "Stop. Hold short of ...".
    [Theory]
    [InlineData(126)]
    [InlineData(121)]
    [InlineData(117)]
    [InlineData(113)]
    public void No_turn_is_called_to_a_line_already_reached(double north)
        => Assert.Null(LoadInto(north).LastRouteInitialTurnCue);

    [Fact]
    public void Short_of_the_line_and_facing_the_other_way_the_turn_is_called()
        => Assert.NotNull(LoadInto(300, heading: 0).LastRouteInitialTurnCue);

    private static double North(TaxiNode node) => Math.Round((node.Latitude - RunwayFixture.BaseLat) * RunwayFixture.M);

    [Theory]
    [InlineData(300, true)]     // on the way there
    [InlineData(135, true)]     // short of the line: the node nearest to it, and the one ahead, is the line's own
    [InlineData(125, true)]
    [InlineData(121, true)]     // on it
    [InlineData(117, true)]     // stopped a few metres past it
    [InlineData(121, false)]    // and without a clearance, where the shortest way is taken
    [InlineData(117, false)]
    public void The_route_stops_at_the_line_the_aircraft_stands_at(double north, bool cleared)
    {
        var last = Load(north, cleared: cleared).Segments[^1];
        Assert.Equal(121.0, North(last.ToNode));
        Assert.True(last.IsHoldShortPoint);
    }

    // Past the line by more than the 10 m every other hold allows, the aircraft is on its way in: nothing sends it back.
    [Fact]
    public void An_aircraft_well_past_the_line_is_not_taken_back_to_it()
        => Assert.True(North(Load(108).Segments[0].FromNode) <= 121.0);

    // Pushed back there tail first, or just off the runway and going back: it has to turn round, and it is told so. The line still stops it.
    [Theory]
    [InlineData(125)]
    [InlineData(130)]
    public void An_aircraft_facing_away_from_the_runway_turns_round_and_holds_at_the_line(double north)
    {
        foreach (bool cleared in new[] { true, false })
        {
            var manager = LoadInto(north, heading: 0, cleared);
            Assert.Equal(121.0, North(manager.CurrentRoute!.Segments[^1].ToNode));
            Assert.True(manager.CurrentRoute!.Segments[^1].IsHoldShortPoint);
            Assert.NotNull(manager.LastRouteInitialTurnCue);
        }
    }

    // On an apron 200 m beside L, with the line's node the nearest one ahead: the route holds at the line, and the pilot hears how far off it begins.
    [Theory]
    [InlineData(100)]
    [InlineData(85)]
    public void From_an_apron_beside_it_the_line_stops_the_route_and_the_far_start_is_said(double heading)
    {
        var graph = Field(new List<TaxiPath>
        {
            T("L", 15, 700, 15, 121, endType: "HSND"), T("L", 15, 121, 15, 60, startType: "HSND"), T("L", 15, 60, 15, 6),
        });
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", RunwayFixture.Lat(125), RunwayFixture.Lon(-185), heading,
            At(graph, 15, 6).NodeId, "Runway 09", null,
            destinationHeading: 90, destinationThresholdLat: RunwayFixture.Lat(0), destinationThresholdLon: RunwayFixture.Lon(60),
            destinationHeadingTrue: 90, isRunwayDestination: true, prebuiltGraph: graph));
        Assert.Equal(121.0, North(manager.CurrentRoute!.Segments[^1].ToNode));
        Assert.Contains("the route begins", manager.LastRouteStartWarning);
    }

    private static TaxiNode At(TaxiGraph graph, double east, double north)
        => graph.FindNearestNode(RunwayFixture.Lat(north), RunwayFixture.Lon(east))!;

    /// <summary>How far north the start is moved to, for an aircraft at the point whose nearest node is the start.</summary>
    private static double StartNorth(TaxiGraph graph, double east, double north, double heading, TaxiNode entry,
        TaxiNode? picked = null, string? cleared = "L")
        => North(RouteStartAtHold.Find(graph, At(graph, east, north), "09", entry, picked?.NodeId ?? 0, cleared,
            RunwayFixture.Lat(north), RunwayFixture.Lon(east), heading));

    // A field whose scenery draws no line: the stop is the last node at least 60 m from the entry, here at 53 m north.
    [Fact]
    public void Without_a_line_the_route_stops_at_the_same_place_again()
    {
        var graph = Field(line: "N");
        TaxiRoute From(double east, double north, double heading)
        {
            var manager = new TaxiGuidanceManager(new SpeechCapture());
            Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", RunwayFixture.Lat(north), RunwayFixture.Lon(east), heading,
                At(graph, 102, 6).NodeId, "Runway 09", null,
                destinationHeading: 90, destinationThresholdLat: RunwayFixture.Lat(0), destinationThresholdLon: RunwayFixture.Lon(60),
                destinationHeadingTrue: 90, isRunwayDestination: true, prebuiltGraph: graph));
            return manager.CurrentRoute!;
        }

        Assert.Equal(53.0, North(From(15, 300, 180).Segments[^1].ToNode));
        var again = From(39, 53, 150);
        Assert.Equal(53.0, North(again.Segments[^1].ToNode));
        Assert.True(again.Segments[^1].IsHoldShortPoint);
    }

    // Where L has a line, a node nearer the runway is no stop: an aircraft there is on its way in.
    [Fact]
    public void Past_the_scenerys_line_no_other_stop_is_made_up()
    {
        var graph = Field();
        Assert.Equal(53.0, StartNorth(graph, 39, 53, 150, At(graph, 102, 6)));
    }

    // EGKK A1: the holding point the pilot picked is a plain node of the taxiway, and it is the stop.
    [Fact]
    public void The_picked_holding_point_counts_as_the_stop()
    {
        var graph = Field(line: "N");
        Assert.Equal(104.0, StartNorth(graph, 17, 104, 175, At(graph, 102, 6)));
        Assert.Equal(121.0, StartNorth(graph, 17, 104, 175, At(graph, 102, 6), picked: At(graph, 17, 104)));
    }

    // Nodes a few metres apart: the start can lie two nodes past the line, with the line still within the 10 m.
    [Fact]
    public void The_line_is_found_across_closely_spaced_nodes()
    {
        var graph = Field(new List<TaxiPath>
        {
            T("L", 15, 400, 15, 121, endType: "HSND"), T("L", 15, 121, 15, 116, startType: "HSND"), T("L", 15, 116, 15, 111),
            T("L", 15, 111, 15, 60), T("L", 15, 60, 15, 6),
        });
        Assert.Equal(400.0, StartNorth(graph, 15, 112, 180, At(graph, 15, 6)));
    }

    // An entry along the runway's own line: every node is level with the runway, and only the distance to its end tells them apart.
    [Fact]
    public void An_entry_in_line_with_the_runway_is_recognised()
    {
        var graph = Field(new List<TaxiPath>
        {
            T("L", -400, 0, -120, 0, endType: "HSND"), T("L", -120, 0, -60, 0, startType: "HSND"), T("L", -60, 0, 5, 0),
        });
        var line = At(graph, -120, 0);
        var start = RouteStartAtHold.Find(graph, line, "09", At(graph, 5, 0), 0, "L", line.Latitude, line.Longitude, 90);
        Assert.Equal(At(graph, -400, 0).NodeId, start.NodeId);
    }

    // Two taxiways side by side: cleared for L, the line of the other one is not the stop.
    [Fact]
    public void The_line_of_a_taxiway_not_cleared_is_left_alone()
    {
        var graph = Field(new List<TaxiPath>
        {
            T("L", 15, 400, 15, 110), T("L", 15, 110, 15, 60), T("L", 15, 60, 15, 6),
            T("M", 40, 400, 35, 121, endType: "HSND"), T("M", 35, 121, 15, 110, startType: "HSND"),
        });
        Assert.Equal(110.0, StartNorth(graph, 15, 112, 180, At(graph, 15, 6)));
        Assert.Equal(400.0, StartNorth(graph, 15, 112, 180, At(graph, 15, 6), cleared: null));
    }

    // The node behind the line can lie far back on a long straight. The aircraft stands on that segment: nothing to warn of.
    [Fact]
    public void A_far_node_behind_the_line_is_no_far_start()
    {
        var graph = Field(new List<TaxiPath>
        {
            T("L", 15, 400, 15, 121, endType: "HSND"), T("L", 15, 121, 15, 60, startType: "HSND"), T("L", 15, 60, 15, 6),
        });
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", RunwayFixture.Lat(121), RunwayFixture.Lon(15), 180,
            At(graph, 15, 6).NodeId, "Runway 09", null,
            destinationHeading: 90, destinationThresholdLat: RunwayFixture.Lat(0), destinationThresholdLon: RunwayFixture.Lon(60),
            destinationHeadingTrue: 90, isRunwayDestination: true, prebuiltGraph: graph));
        Assert.Equal(400.0, North(manager.CurrentRoute!.Segments[0].FromNode));
        Assert.DoesNotContain("the route begins", manager.LastRouteStartWarning ?? "");
    }

    internal sealed class NoAirport : IAirportDataProvider
    {
        public bool DatabaseExists => true;
        public string DatabaseType => "Fake";
        public string DatabasePath => "";
        public Airport? GetAirport(string icao) => new() { ICAO = icao };
        public List<Runway> GetRunways(string icao) => new();
        public ILSData? GetILSForRunway(string icao, string runwayName) => null;
        public List<ParkingSpot> GetParkingSpots(string icao) => new();
        public bool AirportExists(string icao) => true;
        public int GetAirportCount() => 1;
        public int GetRunwayCount() => 0;
        public int GetParkingSpotCount() => 0;
        public HashSet<string> GetAllAirportICAOs() => new() { "TEST" };
        public List<string> GetNearbyAirportICAOs(double latitude, double longitude, double radiusNm) => new();
        public List<StartPosition> GetRunwayStarts(string icao) => new();
        public List<TaxiPath> GetTaxiPaths(string icao) => new();
    }
}
