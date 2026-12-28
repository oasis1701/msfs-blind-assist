using System.Reflection;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// What a pilot hears on whole taxis through the real <see cref="TaxiGuidanceManager.UpdatePosition"/>, 30 frames a second: a bend's
/// notice [RTE-41], two hold lines of one name [HLD-14], and a wide turn the way the tone points [RTE-50].
/// </summary>
[Collection("TaxiFrameClock")]
public sealed class TaxiCalloutFrameTests : IDisposable
{
    private const double MetresPerDegree = 111132.0;
    private const double FrameSec = 1.0 / 30.0;

    private readonly SpeechCapture _speech = new();
    private readonly TaxiGuidanceManager _manager;
    private DateTime _now = new(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);

    public TaxiCalloutFrameTests()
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

    /// <summary>A piece of taxiway: how far it turns from the one before (left negative, the first runs east) and its length.</summary>
    private sealed record Leg(double Turn, double Metres, string Name, string EndType = "N");

    private List<(double X, double Y)> _points = new();

    /// <param name="crossedAtFirst">The taxiway that crosses at the end of the first leg.</param>
    private void Load(Leg[] legs, double startM, string? holdShortOf = null, bool warningToFollow = false, string? crossedAtFirst = null)
    {
        _points = new() { (0, 0) };
        var paths = new List<TaxiPath>();
        double heading = 90;
        foreach (var leg in legs)
        {
            heading += leg.Turn;
            var from = _points[^1];
            var to = (X: from.X + leg.Metres * Math.Sin(heading * Math.PI / 180), Y: from.Y + leg.Metres * Math.Cos(heading * Math.PI / 180));
            paths.Add(new TaxiPath
            {
                Name = leg.Name, Type = "T", StartType = "N", EndType = leg.EndType, Width = 98,
                StartLat = from.Y / MetresPerDegree, StartLon = from.X / MetresPerDegree,
                EndLat = to.Y / MetresPerDegree, EndLon = to.X / MetresPerDegree,
            });
            _points.Add(to);
        }
        if (crossedAtFirst != null)
            foreach (int side in new[] { -1, 1 })
                paths.Add(new TaxiPath
                {
                    Name = crossedAtFirst, Type = "T", StartType = "N", EndType = "N", Width = 98,
                    StartLat = _points[1].Y / MetresPerDegree, StartLon = _points[1].X / MetresPerDegree,
                    EndLat = (_points[1].Y + side * 200) / MetresPerDegree, EndLon = (_points[1].X - 60) / MetresPerDegree,
                });
        var graph = TaxiGraph.Build(paths, new List<ParkingSpot>(), new List<StartPosition>());
        var start = Along(startM);
        var end = _points[^1];
        Assert.Null(_manager.LoadRoute(new NoAirport(), "TEST", start.Y / MetresPerDegree, start.X / MetresPerDegree, start.Heading,
            graph.FindNearestNode(end.Y / MetresPerDegree, end.X / MetresPerDegree)!.NodeId, "Stand 1",
            legs.Select(l => l.Name).Distinct().ToList(), prebuiltGraph: graph,
            userTaxiwayHoldShorts: holdShortOf == null ? null : new[]
            {
                new KeyValuePair<int, string>(legs.Select(l => l.Name).Distinct().ToList().IndexOf(holdShortOf) - 1, holdShortOf),
            }));
        _manager.StartGuidance(new UserSettings(), announceStart: false, warningToFollow: warningToFollow);
        _speech.All.Clear();
    }

    private (double X, double Y) Point(double along)
    {
        for (int i = 0; ; i++)
        {
            var (a, b) = (_points[i], _points[i + 1]);
            double length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            if (along <= length || i + 2 == _points.Count)
                return (a.X + (b.X - a.X) * along / length, a.Y + (b.Y - a.Y) * along / length);
            along -= length;
        }
    }

    /// <summary>On the line, the nose towards the point 10 m ahead.</summary>
    private (double X, double Y, double Heading) Along(double along)
    {
        var (here, ahead) = (Point(along), Point(along + 10));
        return (here.X, here.Y, (Math.Atan2(ahead.X - here.X, ahead.Y - here.Y) * 180 / Math.PI + 360) % 360);
    }

    private void Frame(double x, double y, double heading, double knots)
    {
        _now = _now.AddSeconds(FrameSec);
        _manager.UpdatePosition(y / MetresPerDegree, x / MetresPerDegree, heading, 0, knots);
    }

    /// <summary>
    /// Taxis along the line at <paramref name="knots"/>. Told to hold, the pilot stops, stands three seconds, presses Continue and
    /// speeds up again.
    /// </summary>
    private void Taxi(double startM, double endM, double knots)
    {
        double speed = knots, stoodSec = 0;
        for (double along = startM; along < endM; along += speed * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
        {
            if (_manager.State == TaxiGuidanceState.HoldShort)
            {
                speed = Math.Max(0, speed - 2 * FrameSec);
                if (speed <= 0) stoodSec += FrameSec;
                if (stoodSec > 3)
                {
                    stoodSec = 0;
                    _speech.All.Clear();
                    _manager.ContinuePastHoldShort();
                    Assert.Equal(TaxiGuidanceState.Taxiing, _manager.State);
                }
            }
            else speed = Math.Min(knots, speed + 1.5 * FrameSec);
            var at = Along(along);
            Frame(at.X, at.Y, at.Heading, speed);
        }
    }

    private int Count(string words) => _speech.All.Count(line => line.Contains(words, StringComparison.Ordinal));

    private string Heard => string.Join(" | ", _speech.All);

    // Eight corners of 22 degrees, 20 m apart.
    [Fact]
    public void A_bend_has_one_notice()
    {
        Load(Enumerable.Range(0, 9).Select(i => new Leg(i == 0 ? 0 : -22, i == 0 ? 300 : i == 8 ? 250 : 20, "A")).ToArray(), 20);

        Taxi(20, 600, knots: 10);

        Assert.True(Count("left bend, 180 degrees.") == 1, Heard);
        Assert.Equal(1, _speech.All.Count(line => line.StartsWith("In ", StringComparison.Ordinal)));
        Assert.Equal(0, Count("Curving"));
    }

    // A bend of 55 degrees is said in a turn's ordinary words. Said in the same frame as the first corner's "now" they are left out of
    // it, so the second corner, onto the next taxiway, still needs its own.
    [Fact]
    public void After_a_stop_right_before_a_slight_bend_the_next_taxiway_is_still_said()
    {
        Load(new Leg[] { new(0, 300, "A"), new(-25, 30, "A"), new(-30, 300, "B") }, 20, holdShortOf: "B");

        Taxi(20, 500, knots: 10);

        Assert.True(Count("Slight left now.") == 1, Heard);
        Assert.True(Count("slight left onto taxiway B.") == 1, Heard);
    }

    [Fact]
    public void After_the_start_warning_a_slight_bend_close_by_is_said_corner_by_corner()
    {
        Load(new Leg[] { new(0, 170, "A"), new(0, 130, "A"), new(-25, 30, "A"), new(-30, 300, "B") }, 175, warningToFollow: true);

        Taxi(175, 450, knots: 15);

        Assert.True(Count("slight left onto taxiway B.") == 1, Heard);
        Assert.True(Count("Slight left now, taxiway B.") == 1, Heard);
    }

    // Approached with time to say it, the same bend has one notice.
    [Fact]
    public void A_slight_bend_said_in_time_is_not_said_again()
    {
        Load(new Leg[] { new(0, 300, "A"), new(-25, 30, "A"), new(-30, 300, "B") }, 20);

        Taxi(20, 500, knots: 15);

        Assert.True(Count("slight left onto taxiway B.") == 1, Heard);
        Assert.Equal(1, _speech.All.Count(line => line.StartsWith("In ", StringComparison.Ordinal)));
        Assert.True(Count("Slight left now") == 1, Heard);
    }

    // A taxiway crossed 12 m before a square turn comes within its 50 m just after the turn's "now" at 28 kt, long before it at 10 kt.
    [Theory]
    [InlineData(28, 0)]
    [InlineData(10, 1)]
    public void A_crossing_does_not_cut_off_a_turn(double knots, int times)
    {
        Load(new Leg[] { new(0, 300, "A"), new(0, 12, "A"), new(90, 300, "B") }, 20, crossedAtFirst: "X");

        Taxi(20, 400, knots);

        Assert.True(Count("Sharp right now, taxiway B.") == 1, Heard);
        Assert.True(Count("Crossing taxiway X.") == times, Heard);
    }

    // OMDB M10B onto M8: the scenery joins the taxiway twice, a few metres apart, and the route turns onto it at the second point.
    [Fact]
    public void The_taxiway_the_route_turns_onto_is_not_crossed()
    {
        Load(new Leg[] { new(0, 300, "A"), new(0, 12, "A"), new(90, 300, "B") }, 20, crossedAtFirst: "B");

        Taxi(20, 400, knots: 10);

        Assert.True(Count("sharp right onto taxiway B, 90 degrees.") == 1, Heard);
        Assert.True(Count("Crossing taxiway B.") == 0, Heard);
    }

    // OMDB off runway 12R at 28 kt: "Sharp left now." was cut off after 1.3 s by "In 20 metres, right bend onto taxiway K7, 60 degrees."
    [Fact]
    public void What_follows_a_turn_waits_until_its_now_was_heard()
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, 30, "B"), new(-60, 70, "C"), new(60, 300, "D") }, 20);

        var after = AfterTheFirstNow("now, taxiway C.", knots: 28);

        Assert.True(after.Any(line => line.Text == "Taxiway C."), Told(after));
        Assert.True(_speech.Spoken.Any(line => line.Text.Contains("onto taxiway D")), Told(_speech.Spoken));
        Assert.True(after.All(line => !line.Interrupted || line.Text.Contains(" now")), Told(after));
    }

    // Two square turns 50 m apart: the second one's notice, queued behind the first one's "now", was cut off as it began by the
    // "Slow for sharp turn." that had waited its 3 s, and it is said only once.
    [Theory]
    [InlineData(10)]
    [InlineData(15)]
    public void The_next_turns_notice_is_not_cut_off_by_what_waited_with_it(double knots)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, 50, "B"), new(-90, 300, "C") }, 20);

        AfterTheFirstNow("Sharp right now, taxiway B.", knots);
        var told = _speech.Spoken;
        int notice = told.FindIndex(line => line.Text.Contains("onto taxiway C"));

        Assert.True(notice >= 0, Told(told));
        Assert.True(told[notice].Text.Contains("Slow for sharp turn."), Told(told));
        Assert.True(told.Skip(notice + 1).All(line => !line.Interrupted || line.Text.Contains(" now")
            || line.Second - told[notice].Second > 2500), Told(told));
    }

    [Fact]
    public void A_hold_short_does_not_wait_for_a_turn()
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, 60, "B"), new(0, 20, "B"), new(0, 300, "C") }, 20, holdShortOf: "C");

        var after = AfterTheFirstNow("Sharp right now, taxiway B.", knots: 28);

        Assert.True(after.Any(line => line.Text.Contains("old short")), Told(after));
        Assert.True(after.All(line => line.Interrupted || !line.Text.Contains("old short")), Told(after));
    }

    private static string Told(IEnumerable<(int Second, string Text, bool Interrupted)> lines) =>
        string.Join(" | ", lines.Select(line => $"{line.Second} {(line.Interrupted ? "interrupting" : "queued")}: {line.Text}"));

    /// <summary>What is said in the three seconds after <paramref name="now"/>, stamped in milliseconds.</summary>
    private List<(int Second, string Text, bool Interrupted)> AfterTheFirstNow(string now, double knots)
    {
        DateTime start = _now;
        _speech.Spoken.Clear();
        _speech.Clock = () => (int)(_now - start).TotalMilliseconds;
        Taxi(20, 400, knots);
        int at = _speech.Spoken.FindIndex(line => line.Text.Contains(now));
        Assert.True(at >= 0, Told(_speech.Spoken));
        return _speech.Spoken.Skip(at + 1).TakeWhile(line => line.Second - _speech.Spoken[at].Second < 2900).ToList();
    }

    // Slowly enough that the first line's cooldown has ended before the second line.
    [Theory]
    [InlineData(40, 3, 1)]
    [InlineData(40, 12, 1)]
    [InlineData(150, 12, 2)]
    public void Two_lines_of_one_name_close_together_are_said_once(double apart, double knots, int times)
    {
        Load(new Leg[] { new(0, 200, "C", "HS"), new(0, apart, "C", "HS"), new(0, 400, "C") }, 120);

        Taxi(120, 260 + apart, knots);

        Assert.True(Count("Passing the C hold line.") == times, Heard);
    }

    // A square right turn made on a circle of 60 m, which takes the aircraft some 55 m outside the route: for a pilot who turns the way
    // the tone points no new route is looked for; for one who circles the other way one is.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_wide_turn_is_off_route_only_away_from_the_tone(bool followsTheTone)
    {
        const double radius = 60, knots = 10;
        Load(new Leg[] { new(0, 200, "A"), new(0, 200, "A"), new(90, 200, "B"), new(0, 400, "B") }, 250);
        Taxi(250, 395, knots);
        _speech.All.Clear();

        // Until the tone is within 30 degrees of the nose: there the turn counts as over, and where the aircraft is counts again.
        double x = 395, y = 0, heading = 90, outside = 0, step = knots * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec;
        for (double seconds = 0; seconds < 40; seconds += FrameSec)
        {
            float pan = ((TaxiSteeringTone)Private("_steeringTone")).ObservedPan;
            if (followsTheTone && heading > 150 && Math.Abs((double)Private("_smoothedHeadingError")) < 30) break;
            double side = !followsTheTone ? -1 : Math.Abs(pan) < 0.1 ? 0 : Math.Sign(pan);
            heading = (heading + side * step / radius * 180 / Math.PI + 360) % 360;
            x += step * Math.Sin(heading * Math.PI / 180);
            y += step * Math.Cos(heading * Math.PI / 180);
            outside = Math.Max(outside, x - 400);
            Frame(x, y, heading, knots);
        }

        bool newRouteLookedFor = (DateTime)Private("_lastRecalculationTime") > DateTime.MinValue;
        Assert.True(newRouteLookedFor != followsTheTone, $"{outside:F0} m outside, at {x:F0}, {y:F0}, heading {heading:F0}: {Heard}");
        if (!followsTheTone) return;
        Assert.InRange(outside, 45, 65);
    }

    private object Private(string field) =>
        typeof(TaxiGuidanceManager).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_manager)!;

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
