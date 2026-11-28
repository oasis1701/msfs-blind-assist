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
    public void The_lineup_lead_is_full_from_three_degrees_per_second()
        => Assert.Equal(3.0, Full);

    [Fact]
    public void In_lineup_the_lead_fades_in_between_one_and_three_degrees_per_second()
    {
        Assert.Equal(12.0, GuidanceGeometry.LeadToneError(12.0, 1.0, 1.3, 45.0, Full), 9);    // nothing yet at the gate
        Assert.Equal(10.7, GuidanceGeometry.LeadToneError(12.0, 2.0, 1.3, 45.0, Full), 9);    // half: 2 x 0.5 x 1.3
        Assert.Equal(8.1, GuidanceGeometry.LeadToneError(12.0, 3.0, 1.3, 45.0, Full), 9);     // all of it: 3 x 1.3
        Assert.Equal(-10.7, GuidanceGeometry.LeadToneError(-12.0, -2.0, 1.3, 45.0, Full), 9); // a left turn mirrors it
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
        Assert.Equal(GuidanceGeometry.LeadToneError(6.5, 5.0, 1.3, 45.0),
                     GuidanceGeometry.LeadToneError(6.5, 5.0, 1.3, 45.0, Full), 9);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    public void In_lineup_too_a_yaw_below_the_gate_or_unknown_leaves_the_error_alone(double yawRate)
        => Assert.Equal(12.0, GuidanceGeometry.LeadToneError(12.0, yawRate, 1.7, 45.0, Full));
}
