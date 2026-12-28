using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// What docking does after a bad ending ([DCK-46]), flown along a stand's axis. OTHH A7 on 2026-12-24: "Back up and try again."
/// stopped taxi guidance, that stopped the position stream, and the second roll-in was silent.
/// </summary>
[Collection("SettingsManagerGlobalState")]
public sealed class DockingRetryTests : IDisposable
{
    private const string Done = "Stop. Aligned with gate. Parking brake.";
    private const string GivenUp = "Docking guidance ended. To try again, calculate the route to the stand again.";
    private readonly bool _enabled = SettingsManager.Current.DockingGuidanceEnabled;
    private readonly double _tone = SettingsManager.Current.TaxiGuidanceToneVolume, _beep = SettingsManager.Current.DockingBeepVolume;
    private readonly SpeechCapture _speech = new();
    private readonly DockingGuidanceManager _docking;
    // Without a GSX stop position the aircraft stops on the parking position itself.
    private readonly ParkingSpot _gate = new() { Name = "A", Number = 7, Latitude = 25.26, Longitude = 51.61, Heading = 90 };
    private DateTime _now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private int _completed;
    private bool _paused;

    public DockingRetryTests()
    {
        SettingsManager.Current.DockingGuidanceEnabled = true;
        SettingsManager.Current.TaxiGuidanceToneVolume = 0;
        SettingsManager.Current.DockingBeepVolume = 0;
        _docking = new DockingGuidanceManager(_speech) { UtcNow = () => _now, Paused = () => _paused };
        _docking.DockingCompleted += () => _completed++;
        _docking.SetDestinationGate(_gate);
        _docking.SetEngageRangeMetres(25);
    }

    public void Dispose()
    {
        _docking.Dispose();
        SettingsManager.Current.DockingGuidanceEnabled = _enabled;
        SettingsManager.Current.TaxiGuidanceToneVolume = _tone;
        SettingsManager.Current.DockingBeepVolume = _beep;
    }

    /// <summary>One frame with <paramref name="toGo"/> metres to the stop, <paramref name="right"/> of the axis.</summary>
    private void Frame(double toGo, double right = 0, double headingOff = 0, double speed = 1.0)
    {
        DockingGeometry.ShiftStopMetres(_gate.Latitude, _gate.Longitude, _gate.Heading, -toGo, right, out double lat, out double lon);
        _docking.UpdatePosition(lat, lon, _gate.Heading + headingOff, 0, speed);
    }

    private void Roll(double from, double to, double right = 0, double headingOff = 0)
    {
        double step = to > from ? 0.25 : -0.25;
        for (double at = from; step > 0 ? at <= to : at >= to; at += step) Frame(at, right, headingOff);
    }

    /// <summary>Standing still <paramref name="toGo"/> metres out, a frame a second as the simulator sends them.</summary>
    private void Stand(double minutes, double toGo = 12)
    {
        for (int second = 0; second < minutes * 60; second++) { _now += TimeSpan.FromSeconds(1); Frame(toGo, speed: 0); }
    }

    private void Miss() { Roll(20, 7); Frame(5.8, right: 18); Assert.Contains("Too far right", _speech.All[^1]); }

    private List<string> SaidAfter(int count) => _speech.All.Skip(count).ToList();

    // Docking engaged 3 m into the back-up: opening call, tone and beeps in reverse, every distance marked as said, and
    // the roll-in that needed them had none.
    [Fact]
    public void Backing_up_is_silent_and_the_way_in_has_its_opening_call_and_its_distances()
    {
        // Past the stop on the line, with the good-park band skipped as a fast roll does.
        Roll(20, 0.5); Frame(-1.25);
        Assert.Equal("Stop. You have passed the stop position. Back up and try again.", _speech.All[^1]);
        int said = _speech.All.Count;

        Roll(-1.25, 15);
        Assert.Empty(SaidAfter(said));
        Assert.False(_docking.IsActive);

        Roll(15, 0);
        var way = SaidAfter(said);
        Assert.Equal(4, way.Count);
        Assert.StartsWith("Docking guidance.", way[0]);
        Assert.Equal(["10 metres to stop.", "5 metres to stop.", Done], way.Skip(1));
        Assert.Equal(2, _completed);
        Frame(0, speed: 0);
        Assert.False(_docking.NeedsPositionFeed);
    }

    [Fact]
    public void A_jerk_forward_during_the_back_up_does_not_use_up_the_way_in()
    {
        Miss();
        Roll(5.8, 12); Roll(12, 11);                // the tug eases forward a metre
        Assert.True(_docking.IsActive);
        Roll(11, 30);
        Assert.False(_docking.IsActive);
        int said = _speech.All.Count;
        Roll(30, 0);
        var way = SaidAfter(said);
        Assert.StartsWith("Docking guidance.", way[0]);
        Assert.Contains("10 metres to stop.", way);
        Assert.Equal(Done, way[^1]);
    }

    [Fact]
    public void A_miss_from_beside_the_line_is_guided_again_from_further_out()
    {
        Miss();
        Assert.True(_docking.NeedsPositionFeed);
        Roll(5.8, 90);                              // backed up onto the lead-in line, past the 75 m that disengage
        Assert.True(_docking.NeedsPositionFeed);
        int said = _speech.All.Count;
        Roll(60, 0);
        Assert.StartsWith("Docking guidance.", _speech.All[said]);
        Assert.Contains("50 metres", _speech.All[said]);    // the standard range, not the stand's 25 m
        Assert.Equal(Done, _speech.All[^1]);
    }

    [Theory]
    [InlineData(-1.25, 0)]   // rolled through the stop
    [InlineData(0, 12)]      // crooked at the stop
    public void Every_bad_ending_asks_for_the_feed(double toGo, double headingOff)
    {
        Roll(20, 1.5, headingOff: headingOff);
        Frame(toGo, headingOff: headingOff);
        Assert.StartsWith("Stop.", _speech.All[^1]);
        Assert.True(_docking.NeedsPositionFeed);
    }

    [Fact]
    public void A_good_park_ends_the_feed_once_the_aircraft_stands()
    {
        Roll(20, -1.5);                             // the metre or two it takes to stop after the words
        Assert.Equal(Done, _speech.All[^1]);
        Assert.True(_docking.NeedsPositionFeed);
        Frame(-1.5, speed: 0);
        Assert.False(_docking.NeedsPositionFeed);
        Assert.Equal("Parked at the stop. Guidance complete.", _docking.GetStatusAnnouncement());
        Assert.Equal(Done, _speech.All[^1]);
        Assert.Equal(1, _completed);
    }

    // OTHH A7, 2026-12-28: "docking complete" at the stop, the aircraft rolled on, and 6 m past it Output Y still said
    // "Parked at the stop. Guidance complete."
    [Fact]
    public void Rolling_on_past_the_stop_after_the_closing_words_is_a_bad_ending()
    {
        Roll(20, -2.75);
        Assert.Equal(Done, _speech.All[^1]);
        Roll(-3, -6);
        Assert.Equal("Stop. You have passed the stop position. Back up and try again.", _speech.All[^1]);
        Assert.Equal("Docking not finished. You have passed the stop position. Back up and try again.", _docking.GetStatusAnnouncement());
        Assert.Equal(1, _completed);                // taxi guidance has been stopped already

        int said = _speech.All.Count;
        Frame(-6, speed: 0);
        Assert.True(_docking.NeedsPositionFeed);
        Roll(-6, 15); Roll(15, 0);
        Assert.StartsWith("Docking guidance.", _speech.All[said]);
        Assert.Equal(Done, _speech.All[^1]);
    }

    // The pushback, or a tug that moves the parked aircraft on, is not the end of the approach.
    [Fact]
    public void An_aircraft_that_has_stood_at_the_stop_is_not_watched_any_more()
    {
        Roll(20, 0); Frame(0, speed: 0);
        int said = _speech.All.Count;
        Roll(0, -10); Roll(-10, 40); Roll(40, 38);
        Assert.False(_docking.NeedsPositionFeed);
        Assert.DoesNotContain(SaidAfter(said), s => s.Contains("passed the stop"));
    }

    [Fact]
    public void A_lost_connection_while_the_aircraft_rolls_to_a_stop_ends_the_feed()
    {
        Roll(20, 0);
        _docking.ForgetRetry();
        Assert.False(_docking.NeedsPositionFeed);
    }

    [Fact]
    public void A_miss_called_early_waits_for_the_pilot_to_back_up()
    {
        // The miss is called up to 6 m out, already more than the 3 m that re-arms docking.
        Miss();
        Frame(5.7, right: 18, speed: 3);
        Assert.True(_docking.IsActive);
        Roll(5.8, 10, right: 18);
        Assert.False(_docking.IsActive);
    }

    // The pilot accepted the park: the stream must not run through the turnaround, and the next pushback, which moves
    // back and then forward near the stand, must not start docking.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ten_minutes_standing_still_give_the_stand_up(bool backedUp)
    {
        Miss();
        if (backedUp) Roll(5.8, 12);
        Stand(9);
        Assert.True(_docking.NeedsPositionFeed);
        int said = _speech.All.Count;
        Stand(1.1);
        Assert.False(_docking.NeedsPositionFeed);
        Assert.Equal([GivenUp], SaidAfter(said));   // said once: the pilot may still mean to back up
        said = _speech.All.Count;
        Assert.False(_docking.IsActive);
        Assert.Equal("", _docking.GetStatusAnnouncement());

        Roll(12, 40); Roll(40, 10);
        Assert.Empty(SaidAfter(said));
    }

    [Fact]
    public void Moving_starts_the_ten_minutes_again()
    {
        Miss();
        for (int i = 0; i < 3; i++)
        {
            Stand(6);
            Frame(12, speed: 1);
        }
        Assert.True(_docking.NeedsPositionFeed);
    }

    // A pause is not time the pilot stood there. It may keep the frames coming, with the aircraft held where it is
    // (the menu's, as active pause: SimStateTrackerTests), or send none.
    [Fact]
    public void A_pause_that_keeps_the_frames_coming_does_not_count_as_standing_still()
    {
        Miss();
        _paused = true;
        Stand(30);
        _paused = false;
        Assert.True(_docking.NeedsPositionFeed);
        Stand(9);
        Assert.True(_docking.NeedsPositionFeed);
        Stand(2);
        Assert.False(_docking.NeedsPositionFeed);
    }

    [Fact]
    public void A_pause_does_not_count_as_standing_still()
    {
        Miss();
        Stand(5);
        _now += TimeSpan.FromHours(2);
        Stand(4.5);
        Assert.True(_docking.NeedsPositionFeed);
        Stand(1);
        Assert.False(_docking.NeedsPositionFeed);
    }

    // The stream dies with the connection and nothing restarts it for docking: Output Y must not go on
    // telling the old distance. A first approach keeps its stand, taxi guidance goes on with it.
    [Fact]
    public void A_lost_connection_ends_the_retry_and_nothing_else()
    {
        Miss();
        Roll(5.8, 12);
        int said = _speech.All.Count;
        _docking.ForgetRetry();
        Assert.False(_docking.NeedsPositionFeed);
        Assert.False(_docking.IsActive);
        Assert.Equal("", _docking.GetStatusAnnouncement());
        Assert.Empty(SaidAfter(said));

        _docking.SetDestinationGate(_gate);
        _docking.ForgetRetry();
        Roll(20, 0);
        Assert.Equal(Done, _speech.All[^1]);
    }

    [Fact]
    public void Leaving_the_stand_a_new_destination_or_switching_docking_off_ends_the_retry()
    {
        Miss();
        Roll(5.8, 301);
        Assert.False(_docking.NeedsPositionFeed);
        Assert.Equal(GivenUp, _speech.All[^1]);

        _docking.SetDestinationGate(_gate);
        Miss();
        _docking.SetDestinationGate(null);
        Assert.False(_docking.NeedsPositionFeed);

        _docking.SetDestinationGate(_gate);
        Miss();
        SettingsManager.Current.DockingGuidanceEnabled = false;
        Frame(5);
        Assert.False(_docking.NeedsPositionFeed);
    }

    // A teleport: the pilot is at another place, where "Docking guidance ended" means nothing.
    [Theory]
    [InlineData(5000, 0)]
    [InlineData(150, 0)]
    [InlineData(5, 200)]
    public void An_aircraft_moved_elsewhere_ends_the_retry_without_a_word(double toGo, double right)
    {
        Miss();
        int said = _speech.All.Count;
        Frame(toGo, right);
        Stand(11, toGo);
        Assert.False(_docking.NeedsPositionFeed);
        Assert.Equal("", _docking.GetStatusAnnouncement());
        Assert.Empty(SaidAfter(said));
    }

    // "At the stop. Hold position." contradicted the callout, and a miss is called up to 6 m out.
    [Fact]
    public void Until_the_aircraft_has_backed_up_the_status_says_what_the_callout_said()
    {
        Miss();
        Assert.Equal("Docking not finished. Too far right of the gate centerline. Back up and try again.", _docking.GetStatusAnnouncement());
        Roll(5.8, 12);
        Assert.Equal("Docking not finished. 10 metres to stop.", _docking.GetStatusAnnouncement());
        Roll(12, 0.5); Frame(-1.25);
        Assert.Equal("Docking not finished. You have passed the stop position. Back up and try again.", _docking.GetStatusAnnouncement());
        Roll(-1.25, 15); Roll(15, 0, headingOff: 12);
        Assert.StartsWith("Stop. ", _speech.All[^1]);
        Assert.Equal("Docking not finished. " + _speech.All[^1]["Stop. ".Length..], _docking.GetStatusAnnouncement());
    }

    [Fact]
    public void The_status_names_the_distance_left_while_the_pilot_lines_up_again()
    {
        Miss();
        Frame(80);
        Assert.False(_docking.IsActive);
        Assert.Equal("Docking not finished. 80 metres to stop.", _docking.GetStatusAnnouncement());
    }

    // EFHK pad 602, 2026-12-28: 1.2 m short, "0 metres to stop. Continue forward."
    [Theory]
    [InlineData(38.0, "40 metres", "125 feet")]
    [InlineData(15.4, "15 metres", "50 feet")]
    [InlineData(12.0, "10 metres", "39 feet")]
    [InlineData(10.0, "10 metres", "33 feet")]  // feet never go up on the way in: 25 at 11.4 m, then 33 at 9.99 m
    [InlineData(9.99, "10 metres", "33 feet")]
    [InlineData(5.6, "6 metres", "18 feet")]
    [InlineData(1.2, "1 metre", "4 feet")]
    [InlineData(0.35, "1 metre", "1 foot")]     // not on the stop yet
    [InlineData(0.2, "0 metres", "0 feet")]
    [InlineData(-0.4, "0 metres", "0 feet")]
    public void The_last_metres_are_said_exactly(double toGo, string metres, string feet)
    {
        Func<DistanceUnit> unit = DistanceFormatter.UnitProvider;
        try
        {
            DistanceFormatter.UnitProvider = () => DistanceUnit.Metres;
            Assert.Equal(metres, DockingGuidanceManager.LeftToGo(toGo));
            DistanceFormatter.UnitProvider = () => DistanceUnit.Feet;
            Assert.Equal(feet, DockingGuidanceManager.LeftToGo(toGo));
        }
        finally { DistanceFormatter.UnitProvider = unit; }
        Frame(12); Frame(1.2);
        Assert.StartsWith("Docking. 1 metre to stop. ", _docking.GetStatusAnnouncement());
    }
}
