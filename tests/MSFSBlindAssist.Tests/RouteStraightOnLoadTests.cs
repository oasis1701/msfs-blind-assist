using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [RTE-49] with [RTE-39] in <see cref="TaxiGuidanceManager.LoadRoute"/>: which leading taxiways are left out is judged on the
/// route the pilot gets. Where the way straight on makes too long a lead-in and the route that turns round is taken after all, the
/// taxiway only the way straight on drove is left out and said.
/// </summary>
public class RouteStraightOnLoadTests
{
    private const double MetresPerDegree = 111132.0;

    private static TaxiPath T(string name, double x1, double y1, double x2, double y2) => new()
    {
        Name = name, Type = "T", StartType = "N", EndType = "N", Width = 98,
        StartLat = y1 / MetresPerDegree, StartLon = x1 / MetresPerDegree, EndLat = y2 / MetresPerDegree, EndLon = x2 / MetresPerDegree,
    };

    /// <summary>
    /// The aircraft at the origin, heading north. Behind it X leads down to B, whose west end is the junction with A: cleared "A, B, C"
    /// the route goes out to it and straight back. Ahead Y goes round to A's far end (<paramref name="yNorth"/> sets how far round).
    /// </summary>
    private static TaxiGraph Field(double yNorth, List<ParkingSpot>? stands = null) => TaxiGraph.Build(new List<TaxiPath>
    {
        T("X", 0, 10, 0, -100), T("B", -80, -100, 0, -100), T("B", 0, -100, 400, -100), T("C", 400, -100, 400, -500),
        T("Y", 0, 10, 0, yNorth), T("Y", 0, yNorth, -350, yNorth), T("Y", -350, yNorth, -350, -100), T("A", -350, -100, -80, -100),
    }, stands ?? new List<ParkingSpot>(), new List<StartPosition>());

    private static string Load(double yNorth)
    {
        var graph = Field(yNorth);
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        string? error = manager.LoadRoute(new NoAirport(), "TEST", 0, 0, 0,
            graph.FindNearestNode(-500 / MetresPerDegree, 400 / MetresPerDegree)!.NodeId, "Stand 1", new List<string> { "A", "B", "C" }, prebuiltGraph: graph);
        Assert.Null(error);
        return manager.LastRouteSummary ?? "";
    }

    [Fact]
    public void The_route_that_turns_round_after_all_leaves_out_the_taxiway_it_only_turns_back_at()
    {
        string summary = Load(yNorth: 200);   // 840 m of Y to A, 128 m away: too long a lead-in
        Assert.Contains("Taxiway A is not on the way from here and was left out.", summary);
        Assert.DoesNotContain("turns back the way it came", summary);
    }

    [Fact]
    public void The_way_straight_on_keeps_the_taxiway_it_drives()
    {
        string summary = Load(yNorth: 60);    // 560 m of Y
        Assert.DoesNotContain("left out", summary);
        Assert.Contains("First taxi via Y to reach A.", summary);
    }

    // At a stand "ahead" is the terminal, and the pushback turns the aircraft: the route is built as before.
    [Theory]
    [InlineData(false, 60)]
    [InlineData(true, -100)]
    public void An_aircraft_at_a_stand_is_not_sent_straight_on(bool atStand, double firstTurnNorth)
    {
        var stands = new List<ParkingSpot>();
        if (atStand) stands.Add(new ParkingSpot { Name = "Gate", Number = 1, Latitude = 10 / MetresPerDegree, Longitude = 0, Radius = 60 });
        var graph = Field(yNorth: 60, stands);
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", 10 / MetresPerDegree, 0, 0,
            graph.FindNearestNode(-500 / MetresPerDegree, 400 / MetresPerDegree)!.NodeId, "Stand 2", new List<string> { "A", "B", "C" }, prebuiltGraph: graph));
        Assert.Equal(firstTurnNorth, Math.Round(manager.CurrentRoute!.Segments[0].ToNode.Latitude * MetresPerDegree));
    }

    // Ahead there is only the line past two stands ([RTE-51]), and round by it the junction straight behind: 1,020 m, against 500 m
    // that open by turning the aircraft round.
    [Fact]
    public void Past_the_stands_is_taken_before_turning_round_where_that_is_the_only_way_ahead()
    {
        var graph = RouteAmongStandsTests.TwoStandsAhead(-200, 60, RouteAmongStandsTests.TaxiwayA(-200, -300, 0));
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", 0, 0, 90,
            graph.FindNearestNode(-300 / MetresPerDegree, -200 / MetresPerDegree)!.NodeId, "Stand 3", new List<string> { "A" }, prebuiltGraph: graph));
        Assert.Equal(90, manager.CurrentRoute!.Segments[0].BearingDegrees, 0);
        Assert.Equal(1020, manager.CurrentRoute.TotalDistanceMeters, 0);
    }

    // The stand is on an island across 200 m of uncharted apron, reached from B's south-east corner: A meets B 150 m behind the
    // aircraft and 170 m ahead. The way across has a router of its own, which knew no aircraft and opened by turning it round.
    [Fact]
    public void A_route_across_an_uncharted_gap_goes_on_ahead_too()
    {
        var graph = TaxiGraph.Build(new List<TaxiPath>
        {
            T("A", 0, -150, 0, 0), T("A", 0, 0, 0, 170), T("B", 0, -150, 150, -150), T("B", 0, 170, 150, 170), T("B", 150, 170, 150, -150),
            T("S", 350, -150, 500, -150),
        }, new List<ParkingSpot>(), new List<StartPosition>());
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", 0, 0, 0,
            graph.FindNearestNode(-150 / MetresPerDegree, 500 / MetresPerDegree)!.NodeId, "Stand 1", new List<string> { "A", "B", "S" }, prebuiltGraph: graph));
        var route = manager.CurrentRoute!;
        Assert.Contains(route.Segments, s => s.IsUncharted);
        Assert.Equal(170.0, Math.Round(route.Segments[0].ToNode.Latitude * MetresPerDegree));
    }

    // KNZY "B2, G" to a runway: one way to B2 leaves the runway just behind the aircraft, another 255 m ahead. On the pavement "ahead" is a
    // run along the runway, which the runway gate cannot see: a route that starts on the pavement has not entered it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_aircraft_on_a_runway_is_never_sent_on_along_it(bool runway)
    {
        const double Half = 1000.0 / MetresPerDegree;
        var ends = new List<StartPosition>
        {
            new() { RunwayName = "09", Latitude = 0, Longitude = -Half, Heading = 90 },
            new() { RunwayName = "27", Latitude = 0, Longitude = Half, Heading = 270 },
        };
        var strip = new Runway { RunwayID = "09", StartLat = 0, StartLon = -Half, EndLat = 0, EndLon = Half, Heading = 90, Width = 150, Length = 2000 / 0.3048 };
        var graph = TaxiGraph.Build(new List<TaxiPath>
        {
            T("", -60, 0, 0, 0), T("", 0, 0, 255, 0), T("", -60, 0, -60, -60), T("", 255, 0, 255, -60),
            T("B2", -60, -60, -60, -100), T("B2", 255, -60, 255, -100),
            T("G", -60, -100, 120, -100), T("G", 120, -100, 255, -100), T("G", 120, -100, 120, -400),
        }, new List<ParkingSpot>(), runway ? ends : new List<StartPosition>(), runway ? new List<Runway> { strip } : new List<Runway>());
        var manager = new TaxiGuidanceManager(new SpeechCapture());
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", 0, 0, 90,
            graph.FindNearestNode(-400 / MetresPerDegree, 120 / MetresPerDegree)!.NodeId, "Runway 36", new List<string> { "B2", "G" },
            isRunwayDestination: true, prebuiltGraph: graph));
        // With no runway there, it goes on ahead.
        Assert.Equal(runway ? -60.0 : 255.0,
            Math.Round(manager.CurrentRoute!.Segments.First(s => s.TaxiwayName == "B2").FromNode.Longitude * MetresPerDegree));
    }

    private sealed class NoAirport : IAirportDataProvider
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
