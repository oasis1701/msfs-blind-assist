using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

/// <summary>What the aircraft's nose takes off the distance to a hold line [HLD-30].</summary>
public class HoldLineNoseTests
{
    // The nose in front of its wheel: 0.35 of the distance, never under 1 m or over 5 m. An unknown distance changes nothing.
    [Theory]
    [InlineData(null, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(-3.0, 0.0)]
    [InlineData(1.5, 2.5)]
    [InlineData(10.0, 13.5)]
    [InlineData(27.7, 32.7)]
    public void The_nose_is_a_little_ahead_of_its_wheel(double? wheel, double ahead)
        => Assert.Equal(ahead, HoldLineNose.AheadMetres(wheel), 6);

    [Theory]
    [InlineData("runway 09 at L", 30.0)]
    [InlineData("holding point L2", 30.0)]
    [InlineData(null, 30.0)]
    [InlineData("taxiway B", 0.0)]
    [InlineData(" Taxiway B", 0.0)]
    public void A_taxiway_stop_is_set_back_already(string? label, double nose)
        => Assert.Equal(nose, HoldLineNose.AtStop(30.0, label));

    // Coming off the runway to a line beyond it, the aircraft goes on to the line itself: a nose before it its tail is on the runway.
    [Theory]
    [InlineData(null, 30.0)]
    [InlineData(40.0, 30.0)]
    [InlineData(0.0, 30.0)]
    [InlineData(-0.1, 0.0)]
    [InlineData(-90.0, 0.0)]
    public void A_line_come_to_from_its_runway_is_the_positions(double? behindLine, double nose)
        => Assert.Equal(nose, HoldLineNose.AtStop(30.0, "runway 11 at B", behindLine));

    [Theory]
    [InlineData(0.0, 25.0, 25.0, 25.0)]
    [InlineData(2.5, 25.0, 25.0, 25.0)]
    [InlineData(32.7, 25.0, 40.7, 52.7)]
    [InlineData(32.7, 12.0, 40.7, 52.7)]
    [InlineData(2.5, 12.0, 12.0, 22.5)]
    public void The_hold_only_ever_comes_earlier(double nose, double datum, double rolling, double standing)
    {
        Assert.Equal(rolling, HoldLineNose.CaptureMetres(nose, datum), 6);
        Assert.Equal(standing, HoldLineNose.StandstillCaptureMetres(nose, datum), 6);
    }

    [Theory]
    [InlineData(10, 0, 0, true)]
    [InlineData(10, 15, 30, true)]
    [InlineData(10, -15, -30, true)]
    [InlineData(10, 15.1, 0, false)]
    [InlineData(10, 0, 30.1, false)]
    [InlineData(-0.1, 0, 0, false)]
    public void Only_an_aircraft_pointing_at_the_line_is_held_by_its_nose(double along, double cross, double heading, bool points)
        => Assert.Equal(points, HoldLineNose.PointsAtTheLine(along, cross, heading));
}
