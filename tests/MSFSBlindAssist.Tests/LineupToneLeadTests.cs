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
}
