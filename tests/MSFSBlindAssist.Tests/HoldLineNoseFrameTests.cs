using System.Reflection;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// A hold line stops the aircraft's nose, not its datum [HLD-30]. LROP H, 2026-12-29: the A350-1000's nose stood 8 m past the line at
/// "Stop. Hold short of ...", because the datum was still 25 m before it. Real <see cref="TaxiGuidanceManager.UpdatePosition"/>, 30 frames a second.
/// </summary>
[Collection("TaxiFrameClock")]
public sealed class HoldLineNoseFrameTests : IDisposable
{
    private const double FrameSec = 1.0 / 30.0;
    private const double LineNorth = 121, East = 15;
    private const double A350Nosewheel = 27.7;   // A350-1000, its flight_model.cfg
    private const double A320Nosewheel = 11.6;

    private readonly SpeechCapture _speech = new();
    private readonly TaxiGuidanceManager _manager;
    private DateTime _now = new(2026, 12, 30, 8, 0, 0, DateTimeKind.Utc);

    public HoldLineNoseFrameTests()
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

    private static TaxiPath T(string name, double e1, double n1, double e2, double n2, string startType = "N", string endType = "N") => new()
    {
        Name = name, Type = "T", StartType = startType, EndType = endType, Width = 75,
        StartLat = RunwayFixture.Lat(n1), StartLon = RunwayFixture.Lon(e1), EndLat = RunwayFixture.Lat(n2), EndLon = RunwayFixture.Lon(e2),
    };

    /// <summary>Runway 09 along the equator of the field; L comes down to it from the north, its line at 121 m, and goes on across it.
    /// The piece before the line is <paramref name="lastPiece"/> metres long, as navdata cuts them. With <paramref name="aside"/> L comes
    /// from the north-east instead, 45 degrees off that piece, from that far aside.</summary>
    private static TaxiGraph Field(double lastPiece = 200, double aside = 0) => TaxiGraph.Build(new List<TaxiPath>
    {
        aside > 0 ? T("L", East + 2 * aside, LineNorth + lastPiece + 2 * aside, East + aside, LineNorth + lastPiece + aside) : T("L", East, 900, East, 490),
        aside > 0 ? T("L", East + aside, LineNorth + lastPiece + aside, East, LineNorth + lastPiece) : T("L", East, 490, East, LineNorth + lastPiece),
        T("L", East, LineNorth + lastPiece, East, LineNorth, endType: "HSND"),
        T("L", East, LineNorth, East, 0, startType: "HSND"), T("L", East, 0, East, -LineNorth, endType: "HSND"),
        T("L", East, -LineNorth, East, -400, startType: "HSND"), T("M", East, -400, 400, -400),
    }, new List<ParkingSpot>(), new List<StartPosition>
    {
        new() { RunwayName = "09", Latitude = RunwayFixture.Lat(0), Longitude = RunwayFixture.Lon(0), Heading = 90 },
        new() { RunwayName = "27", Latitude = RunwayFixture.Lat(0), Longitude = RunwayFixture.Lon(3000), Heading = 270 },
    }, new List<Runway>
    {
        new()
        {
            RunwayID = "09", StartLat = RunwayFixture.Lat(0), StartLon = RunwayFixture.Lon(0),
            EndLat = RunwayFixture.Lat(0), EndLon = RunwayFixture.Lon(3000), Heading = 90, Width = 197, Length = 3000 / 0.3048,
        },
    });

    private void Start(bool toTheRunway, double? nosewheel, double lastPiece = 200, double aside = 0)
    {
        var graph = Field(lastPiece, aside);
        double lat = RunwayFixture.Lat(aside > 0 ? LineNorth + lastPiece + aside : 500), lon = RunwayFixture.Lon(East + aside);
        double heading = aside > 0 ? 225 : 180;
        _manager.SetNosewheelDistance(nosewheel);
        Assert.Null(toTheRunway
            ? _manager.LoadRoute(new RouteStartAtHoldTests.NoAirport(), "TEST", lat, lon, heading,
                graph.FindNearestNode(RunwayFixture.Lat(0), RunwayFixture.Lon(East))!.NodeId, "Runway 09", new List<string> { "L" },
                destinationHeading: 90, destinationThresholdLat: RunwayFixture.Lat(0), destinationThresholdLon: RunwayFixture.Lon(60),
                destinationHeadingTrue: 90, isRunwayDestination: true, prebuiltGraph: graph)
            : _manager.LoadRoute(new RouteStartAtHoldTests.NoAirport(), "TEST", lat, lon, heading,
                graph.FindNearestNode(RunwayFixture.Lat(-400), RunwayFixture.Lon(400))!.NodeId, "Stand 1", new List<string> { "L", "M" },
                prebuiltGraph: graph));
        _manager.StartGuidance(new UserSettings(), announceStart: false);
        _speech.All.Clear();
    }

    /// <summary>Taxis south from <paramref name="north"/> until guidance holds; how far the datum then is before the line.</summary>
    private double TaxiToTheHold(double north = 500, double knots = 10)
    {
        double at = north;
        for (; at > 0 && _manager.State != TaxiGuidanceState.HoldShort; at -= knots * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
            Frame(at, knots);
        Assert.Equal(TaxiGuidanceState.HoldShort, _manager.State);
        return at - LineNorth;
    }

    private void Frame(double north, double knots, double heading = 180, double east = East)
    {
        _now = _now.AddSeconds(FrameSec);
        _manager.UpdatePosition(RunwayFixture.Lat(north), RunwayFixture.Lon(east), heading, 0, knots);
    }

    /// <summary>Down the 45 degree piece of <c>Field(30, 300)</c> to 80 m aside of its end, then straight at the line, 36 degrees off the
    /// last piece, until <paramref name="until"/>; where the datum is then.</summary>
    private (double East, double North) CutTheBend(double knots, Func<bool> until)
    {
        double step = knots * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec, e = East + 300, n = LineNorth + 330;
        for (; e > East + 80 && !until(); e -= step * Math.Sqrt(0.5), n -= step * Math.Sqrt(0.5)) Frame(n, knots, 225, e);
        double length = Math.Sqrt(80 * 80 + 110 * 110);
        for (; n > LineNorth && !until(); e -= step * 80 / length, n -= step * 110 / length) Frame(n, knots, 180 + Math.Atan2(80, 110) * 180 / Math.PI, e);
        Assert.True(until(), Heard);
        return (e, n);
    }

    // KPDX A2 to 10L, an A350-1000 cutting the bend before the line: "Stop." came, and the pilot who stopped there stood too far off
    // the last piece's direction to be held. Continue then did nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Stopping_where_stop_is_said_in_a_bend_holds(bool toTheRunway)
    {
        Start(toTheRunway, A350Nosewheel, lastPiece: 30, aside: 300);
        var (east, north) = CutTheBend(5, () => Heard.Contains(" Stop.", StringComparison.Ordinal));
        for (int i = 0; i < 30; i++) Frame(north, 0, 216, east);

        Assert.Equal(TaxiGuidanceState.HoldShort, _manager.State);
    }

    // KPHL E to E4: "in 10 metres. Stop.", then the aircraft came to a stop turned along the runway, its nose 15 m from the line and
    // 28 m of route left. Not held, Continue answered "No stop."
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Turned_along_the_runway_after_stop_it_still_holds(bool toTheRunway)
    {
        Start(toTheRunway, A350Nosewheel, lastPiece: 30, aside: 300);
        CutTheBend(5, () => Heard.Contains(" Stop.", StringComparison.Ordinal));
        for (int i = 0; i < 10; i++) Frame(LineNorth + 15, 0, 90, East + 24);

        Assert.Equal(TaxiGuidanceState.HoldShort, _manager.State);
    }

    // The one who rolls on is held with the nose short of the line, not over it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rolling_round_a_bend_the_nose_stops_before_the_line(bool toTheRunway)
    {
        Start(toTheRunway, A350Nosewheel, lastPiece: 30, aside: 300);
        var (east, north) = CutTheBend(8, () => _manager.State == TaxiGuidanceState.HoldShort);
        double toTheLine = Math.Sqrt((east - East) * (east - East) + (north - LineNorth) * (north - LineNorth));
        Assert.InRange(toTheLine - HoldLineNose.AheadMetres(A350Nosewheel), 4.0, 10.0);
    }

    // Let go there, the line straight ahead, the tone leads on to it, never back to the corner cut past (EGCC BD to 23R).
    [Fact]
    public void Lining_up_never_leads_back_to_a_corner_cut_past()
    {
        Start(toTheRunway: true, A350Nosewheel, lastPiece: 30, aside: 300);
        var (east, north) = CutTheBend(8, () => _manager.State == TaxiGuidanceState.HoldShort);
        _manager.ContinuePastHoldShort();
        double length = Math.Sqrt(80 * 80 + 110 * 110), step = 5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec;
        for (; north > LineNorth; east -= step * 80 / length, north -= step * 110 / length)
        {
            Frame(north, 5, 216, east);
            Assert.InRange(_manager.LineupDesiredHeadingForHarness!.Value, 175, 220);
        }
    }

    // The way to the runway in the status is the countdown's too, from the nose.
    [Fact]
    public void The_status_readout_to_the_runway_counts_from_the_nose()
    {
        Start(toTheRunway: true, A350Nosewheel);
        for (double at = 340; at > LineNorth + 132.7; at -= 0.2) Frame(at, 10);
        Assert.EndsWith("100 metres to Runway 09.", _manager.GetStatusAnnouncement(), StringComparison.Ordinal);
    }

    // EDDM A8 to 08L, KMIA M9 to 26L: beside the route by more than 15 m the nose still crosses the line, straight ahead.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Beside_the_route_the_nose_stops_before_the_line_it_heads_for(bool toTheRunway)
    {
        const double Aside = 22;
        Start(toTheRunway, A350Nosewheel, lastPiece: 30, aside: 300);
        double step = 8 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec, east = East + 300, north = LineNorth + 330;
        for (; east > East + Aside; east -= step * Math.Sqrt(0.5), north -= step * Math.Sqrt(0.5)) Frame(north, 8, 225, east);
        for (; north > 0 && _manager.State != TaxiGuidanceState.HoldShort; north -= step) Frame(north, 8, 180, east);

        Assert.InRange(north - LineNorth - HoldLineNose.AheadMetres(A350Nosewheel), 6.0, 10.0);
    }

    // A leg that ends at a runway's line: the countdown said "in 15 metres", the status in the same frame 50.
    [Theory]
    [InlineData(A350Nosewheel, 32.7)]
    [InlineData(null, 0.0)]
    public void The_status_at_the_end_of_a_leg_counts_from_the_nose(double? nosewheel, double nose)
    {
        var graph = Field();
        _manager.SetNosewheelDistance(nosewheel);
        Assert.Null(_manager.LoadRoute(new RouteStartAtHoldTests.NoAirport(), "TEST", RunwayFixture.Lat(500), RunwayFixture.Lon(East), 180,
            graph.FindNearestNode(RunwayFixture.Lat(LineNorth), RunwayFixture.Lon(East))!.NodeId, "hold short of runway 09",
            new List<string> { "L" }, prebuiltGraph: graph,
            progressiveTerminator: new ProgressiveTerminator(ProgressiveTerminatorType.HoldShortRunway, "09")));
        _manager.StartGuidance(new UserSettings(), announceStart: false);
        for (double at = 340; at > LineNorth + 100 + nose; at -= 0.2) Frame(at, 10);

        Assert.Contains("100 metres to hold short of runway 09", _manager.GetStatusAnnouncement(), StringComparison.Ordinal);
    }

    private string Heard => string.Join(" | ", _speech.All);

    // The A350-1000's nose is 32.7 m ahead of its datum: 8 m before the line is 40.7 m for the datum. With the last piece 2 m long the
    // cursor reaches the line's own segment 27 m before it, which was too late as well.
    [Theory]
    [InlineData(false, 200)]
    [InlineData(false, 2)]
    [InlineData(true, 200)]
    [InlineData(true, 2)]
    public void A_long_aircraft_is_stopped_with_its_nose_before_the_line(bool toTheRunway, double lastPiece)
    {
        Start(toTheRunway, A350Nosewheel, lastPiece);

        double datum = TaxiToTheHold();

        Assert.InRange(datum - HoldLineNose.AheadMetres(A350Nosewheel), 7.0, 8.5);
        Assert.Contains("Stop. Hold short of runway 09", Heard, StringComparison.OrdinalIgnoreCase);
    }

    // On the way across a runway an A320 was already stopped 25 m before the line, 9 m from its nose: that stays. At the runway it takes
    // off from it was 12 m, 4 m past the line for the nose.
    [Theory]
    [InlineData(false, A320Nosewheel, 25.0)]
    [InlineData(true, A320Nosewheel, 23.7)]
    [InlineData(false, null, 25.0)]
    [InlineData(true, null, 12.0)]
    [InlineData(false, 1.4, 25.0)]
    [InlineData(true, 1.4, 12.0)]
    public void A_short_or_unknown_nose_keeps_the_released_distance(bool toTheRunway, double? nosewheel, double expected)
    {
        Start(toTheRunway, nosewheel);
        Assert.InRange(TaxiToTheHold(), expected - 1.0, expected + 0.1);
    }

    // The countdown's figures are the nose's too: "Stop." comes with the nose at least 15 m from the line.
    [Theory]
    [InlineData(null, 0.0)]
    [InlineData(A350Nosewheel, 32.7)]
    public void The_countdown_counts_from_the_nose(double? nosewheel, double nose)
    {
        Start(toTheRunway: false, nosewheel);
        double at = 500;
        for (; at > LineNorth && !Heard.Contains("Stop.", StringComparison.Ordinal); at -= 5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
            Frame(at, 5);

        Assert.True(nosewheel == null ? at - LineNorth >= 15 : at - LineNorth - nose >= 14.5, $"{at - LineNorth:F1} m: {Heard}");
        Assert.Matches(@"Hold short runway 09[^|]* in \d+ (metres|feet)\. Slow down\.", Heard);
    }

    // Let go 40 m before the line, the aircraft stands behind the segment the route goes on with, farther than the 26 m that count as
    // off the route: rolling off slowly, the route was recalculated once that had lasted 3 s.
    [Fact]
    public void Continue_so_far_before_the_line_is_not_off_the_route()
    {
        Start(toTheRunway: false, A350Nosewheel);
        double at = TaxiToTheHold() + LineNorth;
        for (int i = 0; i < 30 * 20; i++) Frame(at, 0);
        _manager.ContinuePastHoldShort();
        _speech.All.Clear();

        var offRouteSince = typeof(TaxiGuidanceManager).GetField("_offRouteSince", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (int i = 0; i < 30 * 12; i++)
        {
            Frame(at -= 2.5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec, 2.5);
            Assert.True(DateTime.MinValue.Equals(offRouteSince.GetValue(_manager)), $"off the route {at - LineNorth:F1} m before the line");
        }

        Assert.Equal(TaxiGuidanceState.Taxiing, _manager.State);
    }

    // KPDX 21 at B, an A350-1000 coming round a bend to the line: near it with the cursor still on the piece before its last, the
    // incursion guard ticked the line off as the countdown's, in silence. Held there and let go, the crossing was never said.
    [Fact]
    public void The_crossing_is_said_after_a_hold_the_guard_had_ticked_off()
    {
        Start(toTheRunway: false, A350Nosewheel, lastPiece: 8);
        double at = 500;
        for (; at > LineNorth + 38; at -= 5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec) Frame(at, 5, 145);
        for (int i = 0; i < 30 * 2; i++) Frame(at, 3, 145);
        Assert.Equal(TaxiGuidanceState.Taxiing, _manager.State);
        at = TaxiToTheHold(at, 3) + LineNorth;
        for (int i = 0; i < 30 * 20; i++) Frame(at, 0);
        _speech.All.Clear();

        _manager.ContinuePastHoldShort();
        for (; at > 0; at -= 8 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec) Frame(at, 8);

        Assert.Contains("Crossing runway 09", Heard);
    }

    // Cleared onto the runway 40 m before its line, the aircraft first follows the taxiway: more than 25 m from the way on behind the
    // line, the tone turned it onto the runway heading where it stood.
    [Fact]
    public void Lining_up_follows_the_taxiway_from_where_the_aircraft_holds()
    {
        Start(toTheRunway: true, A350Nosewheel);
        double at = TaxiToTheHold() + LineNorth;
        Frame(at, 0);
        _speech.All.Clear();
        _manager.ContinuePastHoldShort();

        for (; at > 60; at -= 5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
        {
            Frame(at, 5);
            Assert.InRange(_manager.LineupDesiredHeadingForHarness!.Value, 175, 185);
        }
        Assert.Contains("Continue onto the runway, then turn left.", Heard);
    }

    // A full-length departure enters runway 27 at its far end and backtracks east. Let go before the line, the tone follows the taxiway
    // onto the runway: it turned the aircraft onto the backtrack heading, 90 degrees left, where it stood, 40 m before the line.
    [Theory]
    [InlineData(A350Nosewheel)]
    [InlineData(null)]
    public void A_backtrack_departure_follows_the_taxiway_onto_the_runway_first(double? nosewheel)
    {
        var graph = Field();
        _manager.SetNosewheelDistance(nosewheel);
        Assert.Null(_manager.LoadRoute(new RouteStartAtHoldTests.NoAirport(), "TEST", RunwayFixture.Lat(500), RunwayFixture.Lon(East), 180,
            graph.FindNearestNode(RunwayFixture.Lat(0), RunwayFixture.Lon(East))!.NodeId, "Runway 27", new List<string> { "L" },
            destinationHeading: 270, destinationThresholdLat: RunwayFixture.Lat(0), destinationThresholdLon: RunwayFixture.Lon(2940),
            destinationHeadingTrue: 270, isRunwayDestination: true, prebuiltGraph: graph, fullLengthBacktrack: true));
        _manager.StartGuidance(new UserSettings(), announceStart: false);
        double at = TaxiToTheHold() + LineNorth;
        Frame(at, 0);
        _manager.ContinuePastHoldShort();
        Assert.Equal(TaxiGuidanceState.BacktrackDeparture, _manager.State);

        var error = typeof(TaxiGuidanceManager).GetField("_smoothedHeadingError", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (; at > 32; at -= 5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
        {
            Frame(at, 5);
            Assert.InRange((double)error.GetValue(_manager)!, -5, 5);
        }
        for (; at > 5; at -= 5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec) Frame(at, 5);
        Assert.InRange((double)error.GetValue(_manager)!, -120, -60);
    }

    // Stopped where "Stop." is said, 15 m and more before the line, the pilot holds: at the runway they take off from and at one on
    // the way (an A320 too, whose "Stop." there is new), and is told to press continue.
    [Theory]
    [InlineData(true, A350Nosewheel)]
    [InlineData(false, A350Nosewheel)]
    [InlineData(false, A320Nosewheel)]
    public void Stopping_where_stop_is_said_holds(bool toTheRunway, double nosewheel)
    {
        Start(toTheRunway, nosewheel);
        double at = 500;
        for (; !Heard.Contains(" Stop.", StringComparison.Ordinal) && at > LineNorth; at -= 5 * StartWarningChatterGate.MetersPerSecondPerKnot * FrameSec)
            Frame(at, 5);
        for (int i = 0; i < 30; i++) Frame(at, 0);

        Assert.Equal(TaxiGuidanceState.HoldShort, _manager.State);
        Assert.Contains("Press continue when cleared", Heard);
    }

    // The status readout gives the distance the countdown gives.
    [Fact]
    public void The_status_readout_counts_from_the_nose_too()
    {
        Start(toTheRunway: false, A350Nosewheel);
        for (double at = 340; at > LineNorth + 132.7; at -= 0.2) Frame(at, 10);
        Assert.Contains("in 100 metres", _manager.GetStatusAnnouncement(), StringComparison.Ordinal);
    }
}
