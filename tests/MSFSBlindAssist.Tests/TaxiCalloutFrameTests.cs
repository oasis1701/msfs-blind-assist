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

    private double _noseAheadM = 10;

    /// <summary>On the line, the nose towards the point 10 m ahead, or along the arc once <see cref="DriveOnArcs"/> is asked for.</summary>
    private (double X, double Y, double Heading) Along(double along)
    {
        var (here, ahead) = (Point(along), Point(along + _noseAheadM));
        return (here.X, here.Y, (Math.Atan2(ahead.X - here.X, ahead.Y - here.Y) * 180 / Math.PI + 360) % 360);
    }

    /// <summary>The pilot turns every corner on a circle of <paramref name="radius"/> metres, as an aircraft does, not on the spot.</summary>
    private void DriveOnArcs(double radius)
    {
        var driven = new List<(double X, double Y)> { _points[0] };
        for (int i = 1; i + 1 < _points.Count; i++)
        {
            var (before, corner, after) = (_points[i - 1], _points[i], _points[i + 1]);
            double into = Math.Atan2(corner.X - before.X, corner.Y - before.Y), outOf = Math.Atan2(after.X - corner.X, after.Y - corner.Y);
            double turn = Math.IEEERemainder(outOf - into, 2 * Math.PI);
            double x = corner.X - radius * Math.Tan(Math.Abs(turn) / 2) * Math.Sin(into);
            double y = corner.Y - radius * Math.Tan(Math.Abs(turn) / 2) * Math.Cos(into);
            driven.Add((x, y));
            int pieces = (int)Math.Ceiling(Math.Abs(turn) * 180 / Math.PI);
            for (int k = 0; k < pieces; k++)
            {
                double heading = into + turn * (k + 0.5) / pieces, chord = 2 * radius * Math.Sin(Math.Abs(turn) / pieces / 2);
                driven.Add((x += chord * Math.Sin(heading), y += chord * Math.Cos(heading)));
            }
        }
        driven.Add(_points[^1]);
        (_points, _noseAheadM) = (driven, 0.5);
    }

    private void Frame(double x, double y, double heading, double knots)
    {
        _now = _now.AddSeconds(FrameSec);
        _manager.UpdatePosition(y / MetresPerDegree, x / MetresPerDegree, heading, 0, knots);
    }

    /// <summary>
    /// Taxis along the line at <paramref name="knots"/>. Told to hold, the pilot stops, stands three seconds, presses Continue and
    /// speeds up again. Told to slow, the pilot brakes to <paramref name="slowsTo"/> for five seconds, if one is given.
    /// </summary>
    private void Taxi(double startM, double endM, double knots, double? slowsTo = null)
    {
        double speed = knots, stoodSec = 0, slowSec = 0;
        int heard = _speech.All.Count;
        for (double along = startM; along < endM; along += speed * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
        {
            slowSec -= FrameSec;
            for (; heard < _speech.All.Count; heard++)
                if (_speech.All[heard].Contains("Slow for", StringComparison.Ordinal)) slowSec = 5;
            if (slowSec > 0 && speed > slowsTo) speed = Math.Max(slowsTo.Value, speed - 3 * FrameSec);
            else if (slowSec > 0 && slowsTo != null) { }
            else if (_manager.State == TaxiGuidanceState.HoldShort)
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

        // The notice would have been cut off by the "now" within the second.
        Assert.True(Count("slight left onto taxiway B.") == 0, Heard);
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
        Assert.True(Count("Slight right now, taxiway D.") == 1, Told(_speech.Spoken));
        Assert.True(after.All(line => !line.Interrupted || line.Text.Contains(" now") || line.Text == "Straighten."), Told(after));
        NothingCutOffAsItBegins(1000);
    }

    // The first turn's "Straighten." fell 0.4 s after "Sharp left now, taxiway C." and cut it off.
    [Theory]
    [InlineData(10, 35)]
    [InlineData(15, 40)]
    public void Straighten_does_not_cut_off_the_next_turns_now(double radius, double metres)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, metres, "B"), new(-90, 300, "C") }, 20);
        DriveOnArcs(radius);

        AfterTheFirstNow("Sharp right now, taxiway B.", knots: 10);

        Assert.True(Count("Sharp left now, taxiway C.") == 1, Told(_speech.Spoken));
        NothingCutOffAsItBegins(1000);
    }

    /// <summary>No notice and no "now" is followed by an interrupting line within <paramref name="milliseconds"/>.</summary>
    private void NothingCutOffAsItBegins(int milliseconds)
    {
        var told = _speech.Spoken;
        for (int i = 0; i + 1 < told.Count; i++)
            if (told[i].Text.StartsWith("In ", StringComparison.Ordinal) || told[i].Text.Contains(" now"))
                Assert.False(told.Skip(i + 1).Any(line => line.Interrupted && line.Second - told[i].Second < milliseconds), Told(told));
    }

    // Two sharp turns close together: the second one's notice, queued behind the first one's "now", was cut off as it began by the
    // "Slow for sharp turn." that had waited its 3 s, or that was due just after, and it is said only once.
    [Theory]
    [InlineData(10, 50)]
    [InlineData(15, 50)]
    [InlineData(10, 51)]
    [InlineData(10, 60)]
    [InlineData(15, 76)]
    public void The_next_turns_notice_is_not_cut_off_by_what_waited_with_it(double knots, double metres)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, metres, "B"), new(-90, 300, "C") }, 20);

        AfterTheFirstNow("Sharp right now, taxiway B.", knots);
        var told = _speech.Spoken;
        int notice = told.FindIndex(line => line.Text.Contains("onto taxiway C"));

        Assert.True(notice >= 0, Told(told));
        Assert.True(Count("Slow for sharp turn.") == 2, Told(told));
        Assert.True(told.Skip(notice + 1).All(line => !line.Interrupted || line.Text.Contains(" now") || line.Text == "Straighten."
            || line.Second - told[notice].Second > 2500), Told(told));
    }

    // The cursor is on the 50 m between the turns 25 m before the first one, while the aircraft still points along A, which is also
    // the way out of the second: its notice said "continue onto taxiway C", and from 20 kt on its "now" never came.
    [Theory]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(20)]
    [InlineData(28)]
    public void The_second_of_two_turns_close_together_is_named_as_the_route_makes_it(double knots)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, 50, "B"), new(-90, 300, "C") }, 20);

        Taxi(20, 450, knots);

        Assert.True(Count("sharp left onto taxiway C, 90 degrees.") == 1, Heard);
        Assert.True(Count("continue onto") == 0, Heard);
        Assert.True(Count("Sharp left now, taxiway C.") == 1, Heard);
    }

    // On an arc, and in a first turn of more than 90 degrees, the aircraft is nearer the second turn than the 50 m between the two are
    // long while it still has most of the first one to make.
    [Theory]
    [InlineData(90, -90, 25, 10)]
    [InlineData(90, -90, 25, 20)]
    [InlineData(90, -90, 15, 12)]
    [InlineData(100, -100, 0, 10)]
    [InlineData(100, -100, 0, 20)]
    public void The_second_turn_is_named_right_however_the_first_is_made(double first, double second, double radius, double knots)
    {
        Load(new Leg[] { new(0, 300, "A"), new(first, 50, "B"), new(second, 300, "C") }, 20);
        if (radius > 0) DriveOnArcs(radius);

        AfterTheFirstNow("Sharp right now, taxiway B.", knots);

        Assert.True(Count($"sharp left onto taxiway C, {-second} degrees.") == 1, Told(_speech.Spoken));
        Assert.True(Count("Sharp left now, taxiway C.") == 1, Told(_speech.Spoken));
        Assert.True(Count("continue onto") + Count("Slight ") + Count("slight ") == 0, Told(_speech.Spoken));
    }

    [Theory]
    [InlineData(15, 6)]
    [InlineData(20, 8)]
    [InlineData(25, 10)]
    [InlineData(30, 12)]
    public void A_slight_turn_back_after_a_square_one_is_never_said_to_the_other_side(double radius, double knots)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, 50, "B"), new(-30, 300, "C") }, 20);
        DriveOnArcs(radius);

        AfterTheFirstNow("Sharp right now, taxiway B.", knots);

        Assert.True(Count("slight left onto taxiway C.") == 1, Told(_speech.Spoken));
        Assert.True(Count("right onto taxiway C") + Count("right now, taxiway C") + Count("continue onto") == 0, Told(_speech.Spoken));
    }

    // Close to 180 degrees the way round is known only at the turn: the heading 80 m before it gave the notice one side and the "now" the other.
    [Theory]
    [InlineData(80, 178)]
    [InlineData(80, -178)]
    [InlineData(200, 176)]
    public void The_notice_of_a_turn_back_names_no_side(double metres, double back)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, metres, "B"), new(back, 300, "C") }, 20);

        Taxi(20, 350 + metres, knots: 15);

        Assert.True(Count("turn back onto taxiway C.") == 1, Heard);
        Assert.True(Count("left onto taxiway C") + Count("right onto taxiway C") == 0, Heard);
        Assert.True(Count("Sharp left now, taxiway C.") + Count("Sharp right now, taxiway C.") == 1, Heard);
    }

    // "Sharp left now, taxiway C." came 2 s after "Sharp right now, taxiway B.", the aircraft still 25 m before the first corner.
    [Theory]
    [InlineData(15)]
    [InlineData(22)]
    public void A_turn_back_is_not_called_until_the_turn_before_it_is_made(double knots)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, 30, "B"), new(176, 300, "C") }, 20);

        AfterTheFirstNow("Sharp right now, taxiway B.", knots);

        var told = _speech.Spoken;
        int secondNow = told.FindIndex(line => line.Text.Contains(" now, taxiway C."));
        Assert.True(secondNow >= 0, Told(told));
        double secondsFromTheTurn = (300 - 10 - 20) / (knots * StartWarningChatterGate.MetersPerSecondPerKnot);
        Assert.True(told[secondNow].Second / 1000.0 > secondsFromTheTurn, Told(told));
    }

    // WMKK, runway 15's exit Y1 to J 5: the notice of the turn onto Q waited for that turn's own "now", a second away; the pilot slowed as
    // told, which moved the "now" away again, until the junction was passed and neither had been said.
    [Fact]
    public void A_turn_is_called_although_the_pilot_slows_right_before_it()
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, 20, "B"), new(-45, 300, "C") }, 20);

        Taxi(20, 450, knots: 15, slowsTo: 10);

        Assert.True(Count("onto taxiway C") + Count(" now, taxiway C.") > 0, Heard);
    }

    // The advice's 8 s ran out, or the "now" of the turn before had been heard, right after the notice: said then, it cut the notice off.
    [Theory]
    [InlineData(30, -25, 10.5)]
    [InlineData(30, 174, 15)]
    public void Advice_due_right_after_a_notice_is_said_with_it(double metres, double second, double knots)
    {
        Load(new Leg[] { new(0, 300, "A"), new(90, metres, "B"), new(second, 300, "C") }, 20);

        AfterTheFirstNow("Sharp right now, taxiway B.", knots);

        var told = _speech.Spoken;
        int notice = told.FindIndex(line => line.Text.Contains("onto taxiway C"));
        Assert.True(notice >= 0 && told[notice].Text.Contains("Slow for"), Told(told));
        NothingCutOffAsItBegins(1500);
    }

    // LFPG, runway 09R's exit D6 to stand D 8: out along a taxiway and back. The route's two directions are opposite, and their difference
    // gave the notice either side: it names none, and the "now" has the heading's, as the tone does.
    [Theory]
    [InlineData(56, 179.5)]
    [InlineData(56, -179.5)]
    [InlineData(-56, 179.5)]
    [InlineData(-56, -179.5)]
    public void Where_the_route_turns_back_on_itself_only_the_now_names_the_side(double onto, double back)
    {
        Load(new Leg[] { new(0, 300, "D"), new(onto, 45, "A") }, 20);
        DriveOnArcs(40);
        // Back to the very node it came from.
        var route = (TaxiRoute)Private("_route");
        AppendToTheRoute(new Leg(back, 45, "A"));
        route.Segments[^1].ToNode = route.Segments[0].ToNode;
        AppendToTheRoute(new Leg(onto, 300, "G"));

        Taxi(20, 330, knots: 10);

        string side = onto > 0 ? "left" : "right";
        Assert.True(Count("turn back.") == 1, Heard);
        Assert.True(Count("degrees.") == 0, Heard);
        Assert.True(Count($"Sharp {side} now.") == 1, Heard);
    }

    /// <summary>Pieces after the end of the loaded route, which the router would never go out and back on.</summary>
    private void AppendToTheRoute(params Leg[] legs)
    {
        var route = (TaxiRoute)Private("_route");
        foreach (var leg in legs)
        {
            var last = route.Segments[^1];
            double bearing = last.BearingDegrees + leg.Turn, rad = bearing * Math.PI / 180;
            _points.Add((_points[^1].X + leg.Metres * Math.Sin(rad), _points[^1].Y + leg.Metres * Math.Cos(rad)));
            route.Segments.Add(new TaxiRouteSegment
            {
                FromNode = last.ToNode,
                ToNode = new TaxiNode
                {
                    NodeId = 1000 + route.Segments.Count,
                    Latitude = _points[^1].Y / MetresPerDegree, Longitude = _points[^1].X / MetresPerDegree,
                },
                DistanceMeters = leg.Metres, TaxiwayName = leg.Name, PathWidth = last.PathWidth,
                BearingDegrees = (bearing + 360) % 360, TurnAngleDegrees = leg.Turn,
                TurnDirection = Math.Abs(leg.Turn) < 20 ? "straight" : leg.Turn < 0 ? "left" : "right",
            });
        }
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
