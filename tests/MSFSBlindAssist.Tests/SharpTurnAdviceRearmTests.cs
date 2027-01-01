using System.Reflection;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// "Slow for sharp turn." through <see cref="TaxiGuidanceManager.UpdatePosition"/>: once for a junction, and once more for a pilot who
/// has slowed right down or stopped and speeds up again before it.
/// </summary>
[Collection("TaxiFrameClock")]
public sealed class SharpTurnAdviceRearmTests : IDisposable
{
    private const double MetresPerDegree = 111132.0;
    private const string Advice = "Slow for sharp turn.";

    private readonly List<TaxiGuidanceManager> _managers = new();

    // Guidance that starts opens a sound device for its tone, unless told not to.
    public SharpTurnAdviceRearmTests() => TaxiSteeringTone.Headless = true;

    public void Dispose()
    {
        foreach (var manager in _managers)
        {
            manager.StopGuidance();
            manager.Dispose();
        }
        TaxiSteeringTone.Headless = false;
    }

    private TaxiGuidanceManager NewManager(SpeechCapture speech)
    {
        var manager = new TaxiGuidanceManager(speech);
        _managers.Add(manager);
        return manager;
    }

    private static TaxiPath T(string name, double x1, double y1, double x2, double y2) => new()
    {
        Name = name, Type = "T", StartType = "N", EndType = "N", Width = 98,
        StartLat = y1 / MetresPerDegree, StartLon = x1 / MetresPerDegree, EndLat = y2 / MetresPerDegree, EndLon = x2 / MetresPerDegree,
    };

    /// <summary>
    /// A 400 m east, then B square to the right. How often the advice is said at <paramref name="knots"/> 45 m before the turn, then
    /// after <paramref name="slowest"/> knots, more than the 8 s cooldown later, at the same speed again 38 m before it.
    /// </summary>
    private int Said(double knots, double slowest)
    {
        var graph = TaxiGraph.Build(new List<TaxiPath> { T("A", 0, 0, 400, 0), T("B", 400, 0, 400, -400) },
            new List<ParkingSpot>(), new List<StartPosition>());
        var speech = new SpeechCapture();
        var manager = NewManager(speech);
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", 0, 0, 90,
            graph.FindNearestNode(-400 / MetresPerDegree, 400 / MetresPerDegree)!.NodeId, "Stand 1", new List<string> { "A", "B" },
            prebuiltGraph: graph));
        manager.StartGuidance(new UserSettings(), announceStart: false);

        void Frame(double x, double kts) => manager.UpdatePosition(0, x / MetresPerDegree, 90, 0, kts);
        Frame(355, knots);
        Assert.Single(speech.All, line => line.Contains(Advice, StringComparison.Ordinal));
        Frame(360, slowest);
        typeof(TaxiGuidanceManager).GetField("_lastSpeedWarningTime", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(manager, DateTime.UtcNow.AddSeconds(-9));
        Frame(362, knots);
        return speech.All.Count(line => line.Contains(Advice, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(10.0, 0.0)]
    [InlineData(10.0, 4.0)]
    [InlineData(12.0, 0.0)]
    public void A_pilot_who_slowed_right_down_and_speeds_up_again_hears_it_again(double knots, double slowest)
        => Assert.Equal(2, Said(knots, slowest));

    [Theory]
    [InlineData(10.0, 9.0)]
    [InlineData(12.0, 6.0)]
    public void A_pilot_still_taxiing_hears_it_once(double knots, double slowest)
        => Assert.Equal(1, Said(knots, slowest));

    // ---- The first advice for a junction does not wait out the cooldown of another speed warning ----

    /// <summary>A 400 m east, B 60 m south, C east again: a sharp right and, 60 m on, a sharp left.</summary>
    private (TaxiGuidanceManager Manager, SpeechCapture Speech, Action<double, double, double, double> Frame) SBend()
    {
        var graph = TaxiGraph.Build(new List<TaxiPath> { T("A", 0, 0, 400, 0), T("B", 400, 0, 400, -60), T("C", 400, -60, 800, -60) },
            new List<ParkingSpot>(), new List<StartPosition>());
        var speech = new SpeechCapture();
        var manager = NewManager(speech);
        Assert.Null(manager.LoadRoute(new NoAirport(), "TEST", 0, 0, 90,
            graph.FindNearestNode(-60 / MetresPerDegree, 800 / MetresPerDegree)!.NodeId, "Stand 1", new List<string> { "A", "B", "C" },
            prebuiltGraph: graph));
        manager.StartGuidance(new UserSettings(), announceStart: false);
        return (manager, speech, (x, y, heading, kts) => manager.UpdatePosition(y / MetresPerDegree, x / MetresPerDegree, heading, 0, kts));
    }

    private static int Advices(SpeechCapture speech) => speech.All.Count(line => line.Contains(Advice, StringComparison.Ordinal));

    [Fact]
    public void Braking_from_a_taxi_speed_warning_the_advice_comes_at_once()
    {
        var (_, speech, frame) = SBend();
        frame(170, 0, 90, 32);   // far enough out for the advice not to join the turn's notice
        Assert.Contains(speech.All, line => line.Contains("Taxi speed, 32 knots.", StringComparison.Ordinal));
        frame(270, 0, 90, 28);
        Assert.Equal(1, Advices(speech));
    }

    [Fact]
    public void The_second_turn_of_an_S_bend_gets_its_own_advice_but_never_over_the_first_ones_now()
    {
        var (manager, speech, frame) = SBend();
        frame(355, 0, 90, 10);
        Assert.Equal(1, Advices(speech));
        frame(378, 0, 90, 10);
        Assert.Contains(speech.All, line => line.Contains("Sharp right now", StringComparison.Ordinal));
        frame(400, -14, 180, 10);
        frame(400, -15, 180, 10);
        Assert.Equal(1, Advices(speech));   // "Sharp right now, taxiway B." is still being said

        typeof(TaxiGuidanceManager).GetField("_turnNowSaidTime", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(manager, DateTime.UtcNow.AddSeconds(-4));
        frame(400, -16, 180, 10);
        Assert.Equal(2, Advices(speech));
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
