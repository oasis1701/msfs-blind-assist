// The error a steering tone is fed (GuidanceGeometry.LeadToneError): the smoothed heading error
// projected forward by the yaw rate while the aircraft is genuinely yawing, so the tone centers
// before the nose reaches the target. The Taxiing tone and the runway lineup tone both take it
// (docs/taxi-guidance.md, "Turn rollout anticipation"; STR-25).

using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class LineupToneLeadTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.99)]
    [InlineData(-0.99)]
    [InlineData(double.NaN)]
    public void Below_one_degree_per_second_the_tone_gets_the_smoothed_error(double yawRate)
        => Assert.Equal(12.0, GuidanceGeometry.LeadToneError(12.0, yawRate, 1.7, 45.0));

    [Fact]
    public void From_one_degree_per_second_the_lead_applies()
        => Assert.Equal(10.3, GuidanceGeometry.LeadToneError(12.0, 1.0, 1.7, 45.0), 9);

    [Fact]
    public void An_aircraft_with_no_lead_gets_the_smoothed_error()
        => Assert.Equal(12.0, GuidanceGeometry.LeadToneError(12.0, 20.0, 0.0, 45.0));

    [Fact]
    public void Fenix_lineup_turn_at_20_degrees_per_second_centers_34_degrees_early()
    {
        var fenix = new FenixA320Definition();
        double lead = fenix.TaxiSharpTurnLeadSeconds, max = fenix.TaxiTurnLeadMaxDegrees;
        Assert.Equal(0.0, GuidanceGeometry.LeadToneError(34.0, 20.0, lead, max), 9);    // centered
        Assert.Equal(15.0, GuidanceGeometry.LeadToneError(49.0, 20.0, lead, max), 9);   // the full-pan edge
        Assert.Equal(0.0, GuidanceGeometry.LeadToneError(-34.0, -20.0, lead, max), 9);  // a left turn mirrors it
    }

    [Fact]
    public void A_slow_correction_centers_about_six_degrees_early()
        => Assert.Equal(0.0, GuidanceGeometry.LeadToneError(6.5, 5.0, 1.3, 45.0), 9);

    [Fact]
    public void Yawing_away_from_the_target_grows_the_error_up_to_the_ceiling()
    {
        Assert.Equal(16.5, GuidanceGeometry.LeadToneError(10.0, -5.0, 1.3, 45.0), 9);
        Assert.Equal(40.0, GuidanceGeometry.LeadToneError(10.0, -40.0, 1.7, 30.0), 9);
    }

    // The runway lineup's thresholds are 0.5 and 1 degree. A lead that switched on at 1 deg/s
    // stepped the tone by lead x 1 deg/s (1.3 degrees on the Fenix), more than that whole band, and
    // the tone cut in and out through the last degrees (VirtualPilot, 2026-11-28: bursts starting
    // within 3 degrees of the target, 90th percentile 5 -> 16). So in lineup the lead fades in.
    private const double Full = GuidanceGeometry.LINEUP_FULL_LEAD_RATE_DEG_SEC;

    [Fact]
    public void The_lineup_lead_is_full_from_six_degrees_per_second()
        => Assert.Equal(6.0, Full);

    [Fact]
    public void In_lineup_the_lead_fades_in_between_one_and_six_degrees_per_second()
    {
        Assert.Equal(12.0, GuidanceGeometry.LeadToneError(12.0, 1.0, 1.3, 45.0, Full), 9);     // nothing yet at the gate
        Assert.Equal(10.44, GuidanceGeometry.LeadToneError(12.0, 3.0, 1.3, 45.0, Full), 9);    // two fifths: 3 x 0.4 x 1.3
        Assert.Equal(4.2, GuidanceGeometry.LeadToneError(12.0, 6.0, 1.3, 45.0, Full), 9);      // all of it: 6 x 1.3
        Assert.Equal(-10.44, GuidanceGeometry.LeadToneError(-12.0, -3.0, 1.3, 45.0, Full), 9); // a left turn mirrors it
    }

    // The pilot's second flight on the lead (KBOS 33L, an aircraft with a 1.7 s lead, 2026-11-29): a small
    // correction to the right, 4.1 degrees to go, the smoothed error 4.70, the turn rate just past
    // 3 deg/s. With the lead full from 3 deg/s the tone was fed -0.5: it sat on the far side for
    // 0.8 s, the pilot eased off and stopped 1.8 degrees short. The nose coasted 0.8 degrees.
    [Fact]
    public void A_small_correction_at_three_degrees_per_second_keeps_the_tone_on_the_targets_side()
    {
        double fed = GuidanceGeometry.LeadToneError(4.70, 3.08, 1.7, 30.0, Full);
        Assert.True(fed > 1.0, $"fed {fed}: the tone must still sound on the target's side");
        Assert.Equal(-0.54, GuidanceGeometry.LeadToneError(4.70, 3.08, 1.7, 30.0, 3.0), 2);   // as it first shipped
    }

    [Fact]
    public void The_lineup_fade_leaves_no_step_at_the_gate_where_the_taxi_tone_has_one()
    {
        double below = GuidanceGeometry.LeadToneError(12.0, 0.999, 1.7, 45.0, Full);
        double above = GuidanceGeometry.LeadToneError(12.0, 1.001, 1.7, 45.0, Full);
        Assert.True(Math.Abs(above - below) < 0.01, $"lineup steps by {above - below}");

        // The Taxiing tone, whose 3 and 6 degree thresholds hide it, keeps its measured step gate.
        double taxiAbove = GuidanceGeometry.LeadToneError(12.0, 1.001, 1.7, 45.0);
        Assert.Equal(-1.7, taxiAbove - 12.0, 2);
    }

    [Fact]
    public void A_real_lineup_turn_gets_the_same_lead_as_a_taxi_turn()
    {
        var fenix = new FenixA320Definition();
        double lead = fenix.TaxiSharpTurnLeadSeconds, max = fenix.TaxiTurnLeadMaxDegrees;
        Assert.Equal(0.0, GuidanceGeometry.LeadToneError(34.0, 20.0, lead, max, Full), 9);
        Assert.Equal(GuidanceGeometry.LeadToneError(10.4, 8.0, 1.3, 45.0),
                     GuidanceGeometry.LeadToneError(10.4, 8.0, 1.3, 45.0, Full), 9);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    public void In_lineup_too_a_yaw_below_the_gate_or_unknown_leaves_the_error_alone(double yawRate)
        => Assert.Equal(12.0, GuidanceGeometry.LeadToneError(12.0, yawRate, 1.7, 45.0, Full));

    // The yaw rate the lead reads comes from a tracker fed one position frame per sim frame. A
    // frame 10 ms or less after the last sample is too soon to measure a rate from: the tracker
    // leaves it out and KEEPS its baseline, so the next frame measures across it. Moving the
    // baseline on such a frame lost that heading change, and at 100 frames a second or more every
    // frame was too soon: the rate froze at its last value and the lineup tone sat to one side by
    // that stale rate times the lead.
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.004)]
    [InlineData(0.01)]
    public void A_frame_ten_milliseconds_or_less_after_the_yaw_sample_is_too_soon_and_keeps_the_baseline(double dtSec)
        => Assert.True(GuidanceGeometry.YawSampleTooSoon(dtSec));

    [Theory]
    [InlineData(0.0101)]       // 99 frames a second: measured
    [InlineData(0.033)]
    [InlineData(1.5)]          // a stale gap: the tracker resets and takes the new baseline
    [InlineData(-5.0)]         // the clock stepped back: the baseline moves to it, or it would wait 5 s
    [InlineData(double.NaN)]
    public void Any_other_frame_moves_the_yaw_baseline(double dtSec)
        => Assert.False(GuidanceGeometry.YawSampleTooSoon(dtSec));

    // "Lined up" waits for the nose (STR-8). A turn that swept through the runway heading on the
    // centerline met the under-1-degree, under-10-ft test for a few frames: "Lined up" was spoken,
    // Takeoff Assist armed, and the nose went on past. The pilot's takeoff_assist logs of
    // 2026-08-01 to 11-28: 163 armings on "Lined up", 113 with the nose turning at 3 deg/s or
    // more, 93 more than 2 degrees off within 4 s, the worst 21.8.
    [Fact]
    public void Lined_up_waits_for_a_turn_rate_under_three_degrees_per_second()
        => Assert.Equal(3.0, GuidanceGeometry.LINEUP_ALIGNED_MAX_YAW_DEG_SEC);

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.5)]          // still easing out of the turn: 4 of 33 such calls went past 2 degrees, none past 5
    [InlineData(-2.99)]
    [InlineData(double.NaN)]   // no sample yet reads as not turning, as it does for the lead
    public void A_nose_turning_slower_than_that_counts_as_settled(double yawRate)
        => Assert.True(GuidanceGeometry.LineupNoseSettled(yawRate));

    [Theory]
    [InlineData(3.0)]
    [InlineData(-6.0)]         // all 58 calls made at 6 deg/s or more went past 2 degrees
    [InlineData(21.0)]
    public void A_nose_still_swinging_is_not_settled(double yawRate)
        => Assert.False(GuidanceGeometry.LineupNoseSettled(yawRate));
}
