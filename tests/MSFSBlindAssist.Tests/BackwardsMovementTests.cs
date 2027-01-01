using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.Gsx.Remote;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The aircraft rolling tail-first under taxi guidance. OTHH, 2026-12-26: the simulator's own tug, still attached after GSX's pushback,
/// pulled an A350 back at 2.3 kt; the steering tone, judged from the nose, turned it from 338 to 058 degrees and nothing was said.
/// </summary>
public class BackwardsMovementTests
{
    private static readonly DateTime T0 = new(2026, 12, 26, 11, 16, 44, DateTimeKind.Utc);
    private const double Lat0 = 25.2631125, Lon0 = 51.6105368;

    private readonly BackwardsMovement _movement = new();
    private double _lat = Lat0, _lon = Lon0, _t;

    /// <summary>Rolls for <paramref name="seconds"/> at 30 frames a second along <paramref name="track"/>; the times it is to be said.</summary>
    private List<double> Roll(double seconds, double heading, double track, double kts)
    {
        var said = new List<double>();
        const double dt = 1.0 / 30.0;
        for (double end = _t + seconds; _t < end; _t += dt)
        {
            double m = kts * 0.514444 * dt;
            _lat += m * Math.Cos(track * Math.PI / 180) / 111_200;
            _lon += m * Math.Sin(track * Math.PI / 180) / (111_320 * Math.Cos(Lat0 * Math.PI / 180));
            if (_movement.Step(_lat, _lon, heading, kts, T0.AddSeconds(_t), () => _gsxPushes)) said.Add(_t);
        }
        return said;
    }

    private bool _gsxPushes;

    // The simulator's own tug pulling on after GSX has ended its pushback, without a stop between: GSX's part is silent, the rest is said.
    [Fact]
    public void A_roll_that_outlasts_the_gsx_pushback_is_said_once_gsx_has_ended()
    {
        _gsxPushes = true;
        Assert.Empty(Roll(60, 338, 158, 2.3));
        Assert.True(_movement.IsBackwards);
        _gsxPushes = false;
        double ended = _t;
        Assert.InRange(Assert.Single(Roll(30, 338, 158, 2.3)) - ended, 1.0, 3.0);
    }

    // GSX taking over a roll already said is no new roll.
    [Fact]
    public void A_roll_already_said_is_not_said_again_after_gsx_pushed()
    {
        Assert.Single(Roll(10, 338, 158, 2.3));
        _gsxPushes = true;
        Assert.Empty(Roll(10, 338, 158, 2.3));
        _gsxPushes = false;
        Assert.Empty(Roll(10, 338, 158, 2.3));
    }

    [Fact]
    public void A_roll_backwards_is_said_once_within_a_few_seconds()
    {
        var said = Roll(30, 338, 158, 2.3);
        double at = Assert.Single(said);
        Assert.InRange(at, 1.5, 4.0);
        Assert.True(_movement.IsBackwards);
    }

    [Theory]
    [InlineData(338, 338, 2.3)]
    [InlineData(338, 338, 15)]
    [InlineData(10, 350, 8)]    // a turn: the track lags the nose
    [InlineData(338, 338, 0)]
    public void Rolling_forwards_or_standing_says_nothing(double heading, double track, double kts)
    {
        Assert.Empty(Roll(30, heading, track, kts));
        Assert.False(_movement.IsBackwards);
    }

    // An aircraft that rocks back as the brakes let go moves less than the metre the track is measured over, or for less than the time.
    [Fact]
    public void A_short_rock_back_says_nothing()
    {
        Assert.Empty(Roll(0.8, 338, 158, 1.5));
        Assert.Empty(Roll(20, 338, 338, 5));
    }

    [Fact]
    public void It_ends_as_the_aircraft_rolls_forwards_and_is_said_again_the_next_time()
    {
        Assert.Single(Roll(10, 338, 158, 2.3));
        Assert.Empty(Roll(10, 338, 338, 5));
        Assert.False(_movement.IsBackwards);
        Assert.Single(Roll(10, 338, 158, 2.3));
    }

    // The brake taken for a moment and let go again is the same roll backwards.
    [Fact]
    public void A_short_stop_does_not_say_it_twice()
    {
        Assert.Single(Roll(10, 338, 158, 2.3));
        Assert.Empty(Roll(2, 338, 338, 0));
        Assert.False(_movement.IsBackwards);
        Assert.Empty(Roll(8, 338, 158, 2.3));
    }

    // A tug swinging the nose round moves the aircraft sideways, and forwards for some metres, between two stretches tail first.
    [Fact]
    public void A_pushback_is_over_only_once_the_aircraft_has_rolled_ahead()
    {
        Assert.False(_movement.IsPushed);
        Roll(10, 338, 338, 5);
        Assert.False(_movement.IsPushed);
        Roll(10, 338, 158, 4);
        Assert.True(_movement.IsPushed);
        Roll(6, 60, 70, 4);          // 12 m, the way the nose points
        Roll(10, 90, 180, 4);        // 20 m sideways
        Assert.True(_movement.IsPushed);
        Assert.False(_movement.IsBackwards);
        Roll(5, 120, 300, 4);        // tail first again: counted afresh
        Roll(8, 120, 120, 4);        // 16 m
        Assert.True(_movement.IsPushed);
        Roll(4, 120, 120, 4);        // 24 m
        Assert.False(_movement.IsPushed);
    }

    // Frames that stopped (a pause, a hold short) leave no track behind: the aircraft put elsewhere meanwhile has not rolled there.
    [Fact]
    public void A_gap_in_the_frames_leaves_no_track()
    {
        Roll(3, 338, 338, 5);
        _t += 60;
        _lat -= 0.001;
        Assert.Empty(Roll(1, 338, 338, 0));
        Assert.False(_movement.IsBackwards);
    }

    [Theory]
    [InlineData("Departure", "performing", true)]
    [InlineData("Departure", "available", false)]
    [InlineData("Departure", "completed", false)]
    [InlineData("Refueling", "performing", false)]
    public void Gsx_pushes_only_while_its_departure_service_performs(string id, string state, bool pushing) =>
        Assert.Equal(pushing, BackwardsMovement.IsGsxPushback(new[] { new GsxServiceState { Id = id, State = state } }));

    [Fact]
    public void Without_gsx_nothing_pushes() => Assert.False(BackwardsMovement.IsGsxPushback(null));

    // What a tail-first frame does is BackwardsTaxiFrameTests' matter; that GSX is asked is MainForm's wiring, read from the source.
    [Fact]
    public void The_taxi_guidance_is_told_of_a_gsx_pushback()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) dir = dir.Parent;
        Assert.Contains("GsxPushbackProvider = () => BackwardsMovement.IsGsxPushback(_gsxService?.Services);",
            File.ReadAllText(Path.Combine(dir!.FullName, "MSFSBlindAssist", "MainForm.cs")));
    }
}
