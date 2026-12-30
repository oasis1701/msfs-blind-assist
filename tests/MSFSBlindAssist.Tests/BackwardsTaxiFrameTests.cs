using System.Reflection;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.Tests;

/// <summary><see cref="SimClock.Override"/> and <see cref="TaxiSteeringTone.Headless"/> are process-global.</summary>
[CollectionDefinition("TaxiFrameClock", DisableParallelization = true)]
public class TaxiFrameClockCollection
{
}

/// <summary>
/// A tail-first roll through the real <see cref="TaxiGuidanceManager.UpdatePosition"/>, 30 frames a second [RTE-45]: the tone and the
/// turn calls are quiet and off-route is not judged, but the route's stops and the runway guard work as they do nose first.
/// </summary>
[Collection("TaxiFrameClock")]
public sealed class BackwardsTaxiFrameTests : IDisposable
{
    private const double MetresPerDegree = 111132.0;
    private const double FrameSec = 1.0 / 30.0;

    private readonly SpeechCapture _speech = new();
    private readonly TaxiGuidanceManager _manager;
    private DateTime _now = new(2026, 12, 26, 11, 16, 44, DateTimeKind.Utc);

    public BackwardsTaxiFrameTests()
    {
        SimClock.Override = () => _now;
        TaxiSteeringTone.Headless = true;
        _manager = new TaxiGuidanceManager(_speech);
    }

    public void Dispose()
    {
        _manager.StopGuidance();
        _manager.Dispose();
        SimClock.Override = null;
        TaxiSteeringTone.Headless = false;
    }

    private static TaxiPath T(string name, double x1, double y1, double x2, double y2, string endType = "N") => new()
    {
        Name = name, Type = "T", StartType = "N", EndType = endType, Width = 98,
        StartLat = y1 / MetresPerDegree, StartLon = x1 / MetresPerDegree, EndLat = y2 / MetresPerDegree, EndLon = x2 / MetresPerDegree,
    };

    private void Start(List<TaxiPath> paths, (double X, double Y) at, double heading, (double X, double Y) destination,
        string[] via, params KeyValuePair<int, string>[] holdShorts)
    {
        var graph = TaxiGraph.Build(paths, new List<ParkingSpot>(), new List<StartPosition>());
        Assert.Null(_manager.LoadRoute(new NoAirport(), "TEST", at.Y / MetresPerDegree, at.X / MetresPerDegree, heading,
            graph.FindNearestNode(destination.Y / MetresPerDegree, destination.X / MetresPerDegree)!.NodeId, "Stand 1", via.ToList(),
            prebuiltGraph: graph, userTaxiwayHoldShorts: holdShorts));
        _manager.StartGuidance(new UserSettings(), announceStart: false);
        _speech.All.Clear();
    }

    private void Frame(double x, double y, double heading, double knots)
    {
        _now = _now.AddSeconds(FrameSec);
        _manager.UpdatePosition(y / MetresPerDegree, x / MetresPerDegree, heading, 0, knots);
    }

    /// <summary>Rolls from <paramref name="from"/> along <paramref name="track"/> until <paramref name="done"/>; how far it came.</summary>
    private double Roll((double X, double Y) from, double heading, double track, double knots, double metres, Func<bool> done)
    {
        double rolled = 0;
        for (; rolled < metres && !done(); rolled += knots * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
            Frame(from.X + rolled * Math.Sin(track * Math.PI / 180), from.Y + rolled * Math.Cos(track * Math.PI / 180), heading, knots);
        return rolled;
    }

    private float Pan => ((TaxiSteeringTone)typeof(TaxiGuidanceManager).GetField("_steeringTone", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(_manager)!).ObservedPan;

    private bool Said(string text) => _speech.All.Any(line => line.Contains(text, StringComparison.Ordinal));

    // A tug that is still attached can pull the aircraft the way the route goes: its hold short is counted down and stops it all the same.
    [Theory]
    [InlineData(90)]
    [InlineData(270)]
    public void A_hold_short_is_said_and_held_whichever_end_comes_first(double heading)
    {
        // A 400 m east, its hold short of B 35 m before the corner; the roll starts 70 m before the corner.
        Start(new() { T("A", 0, 0, 400, 0), T("B", 400, 0, 400, -400) }, (0, 0), 90, (400, -400), new[] { "A", "B" },
            new KeyValuePair<int, string>(0, "B"));

        double rolled = Roll((330, 0), heading, track: 90, knots: 3, metres: 100, () => _manager.State != TaxiGuidanceState.Taxiing);

        Assert.Equal(TaxiGuidanceState.HoldShort, _manager.State);
        Assert.InRange(rolled, 0, 35);
        Assert.True(Said("Stop. Hold short of taxiway B."), string.Join(" | ", _speech.All));
        Assert.Equal(heading == 270, Said("Moving backwards."));
    }

    // The guard warns of the line the aircraft moves towards, not of the one the nose points at.
    [Theory]
    [InlineData(0)]
    [InlineData(180)]
    public void A_line_off_the_route_is_warned_of_before_it_is_reached(double heading)
    {
        // The route goes east along A; the aircraft goes north up C, whose hold line is 60 m up.
        Start(new() { T("A", 0, 0, 300, 0), T("A", 300, 0, 600, 0), T("C", 300, 0, 300, 60, endType: "HS"), T("C", 300, 60, 300, 150) },
            (300, 2), heading, (600, 0), new[] { "A" });

        double rolled = Roll((300, 2), heading, track: 0, knots: 4, metres: 90, () => Said("Warning: approaching"));

        Assert.True(Said("Warning: approaching"), string.Join(" | ", _speech.All));
        Assert.InRange(rolled, 0, 30);
    }

    // Pulled away from the route, the pilot is not told of a new one, nor to turn: neither can be followed backwards.
    [Theory]
    [InlineData(0, true)]
    [InlineData(180, false)]
    public void Off_route_is_not_judged_backwards(double heading, bool judged)
    {
        // The route goes east along A; the aircraft goes north up C, from where B leads to the same place.
        var paths = Enumerable.Range(0, 11).Select(i => T("A", i * 100, 0, (i + 1) * 100, 0)).ToList();
        paths.Add(T("C", 300, 0, 300, 100));
        paths.Add(T("C", 300, 100, 300, 200));
        paths.AddRange(Enumerable.Range(3, 8).Select(i => T("B", i * 100, 200, (i + 1) * 100, 200)));
        paths.Add(T("B", 1100, 200, 1100, 0));
        Start(paths, (300, 0), 90, (1100, 0), new[] { "A" });

        Roll((300, 0), heading, track: 0, knots: 4, metres: 195, () => false);

        Assert.True(judged == (Said("Off route") || Said("Route changed")), string.Join(" | ", _speech.All));
        Assert.Equal(!judged, Said("Moving backwards."));
    }

    // A tug that swings the nose round moves the aircraft forwards for some metres in between: the push is not over by that, and
    // "Off route. Could not follow clearance." was said in it (VCBI, GSX, 2026-12-28). Taxiing on, off-route is judged again.
    [Fact]
    public void Off_route_is_not_judged_while_a_tug_swings_the_nose_round()
    {
        var paths = Enumerable.Range(0, 11).Select(i => T("A", i * 100, 0, (i + 1) * 100, 0)).ToList();
        paths.Add(T("C", 300, 0, 300, 100));
        paths.Add(T("C", 300, 100, 300, 200));
        paths.AddRange(Enumerable.Range(3, 8).Select(i => T("B", i * 100, 200, (i + 1) * 100, 200)));
        paths.Add(T("B", 1100, 200, 1100, 0));
        Start(paths, (300, 0), 90, (1100, 0), new[] { "A" });

        Roll((300, 0), 180, track: 0, knots: 4, metres: 60, () => false);
        Roll((300, 60), 0, track: 0, knots: 4, metres: 15, () => false);
        Roll((300, 75), 180, track: 0, knots: 4, metres: 20, () => false);
        Assert.False(Said("Off route") || Said("Route changed"), string.Join(" | ", _speech.All));

        Roll((300, 95), 0, track: 0, knots: 4, metres: 95, () => false);
        Assert.True(Said("Off route") || Said("Route changed"), string.Join(" | ", _speech.All));
    }

    // GSX's tug does not hand over in between, so the tone and the turn calls stay quiet too until it lets go.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tone_waits_for_gsx_to_end_its_pushback(bool gsxPushes)
    {
        Start(new() { T("A", 0, 0, 400, 0), T("A", 400, 0, 800, 0) }, (200, 0), 90, (800, 0), new[] { "A" });
        _manager.GsxPushbackProvider = () => gsxPushes;
        Roll((200, 0), 90, track: 270, knots: 4, metres: 40, () => false);
        Assert.Equal(0f, Pan);

        float loudest = 0;
        Roll((160, 0), 30, track: 30, knots: 4, metres: 10, () => { loudest = Math.Max(loudest, Math.Abs(Pan)); return false; });
        Assert.Equal(gsxPushes, loudest == 0f);

        gsxPushes = false;
        Roll((160, 0), 30, track: 30, knots: 4, metres: 3, () => { loudest = Math.Max(loudest, Math.Abs(Pan)); return false; });
        Assert.NotEqual(0f, loudest);
    }

    [Fact]
    public void Turns_are_not_called_and_the_tone_is_quiet_backwards()
    {
        Start(new() { T("A", 0, 0, 400, 0), T("B", 400, 0, 400, -400) }, (0, 0), 90, (400, -400), new[] { "A", "B" });
        Roll((290, 0), 270, track: 90, knots: 3, metres: 5, () => false);   // seen as tail-first by now
        _speech.All.Clear();

        float loudest = 0;
        Roll((295, 0), 270, track: 90, knots: 3, metres: 75, () => { loudest = Math.Max(loudest, Math.Abs(Pan)); return false; });

        Assert.Equal(0f, loudest);
        Assert.DoesNotContain(_speech.All, line => line.Contains("right", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Slow for", StringComparison.Ordinal) || line.Contains("Straighten", StringComparison.Ordinal));
    }

    // The tone starts again from where the nose is now, not from where it was before the roll.
    [Fact]
    public void After_the_roll_the_tone_judges_the_nose_as_it_is_now()
    {
        // 20 m south of the route, nose south; pulled back round a quarter circle until the aircraft is on the route, nose along it.
        const double radius = 20, knots = 2.5;
        double x = 200, y = -radius;
        Start(new() { T("A", 0, 0, 200, 0), T("A", 200, 0, 600, 0) }, (x, y), 180, (600, 0), new[] { "A" });
        for (int i = 0; i < 60; i++) Frame(x, y, 180, 0);
        Assert.True(Pan < -0.5f, $"nose south, route east: the tone is on the left, pan {Pan}");
        for (double turned = 0; turned < 90; turned += knots * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec / radius * 180 / Math.PI)
        {
            double heading = 180 - turned;
            Frame(x, y, heading, knots);
            x -= knots * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec * Math.Sin(heading * Math.PI / 180);
            y -= knots * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec * Math.Cos(heading * Math.PI / 180);
        }
        Roll((x, y), 90, track: 270, knots, metres: 10, () => false);
        Assert.Equal(0f, Pan);

        float loudest = 0;
        for (int i = 0; i < 90; i++)
        {
            Frame(x - 10, y, 90, 0);
            loudest = Math.Max(loudest, Math.Abs(Pan));
        }
        Assert.InRange(loudest, 0, 0.1);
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
