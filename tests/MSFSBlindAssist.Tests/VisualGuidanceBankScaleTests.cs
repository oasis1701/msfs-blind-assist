using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// How much bank a degree of heading error asks: the square root of (ground speed ÷ 140 kt), the ground
/// speed taken as at least 80 kt. The 140 is a fixed scale, the same for every aircraft, so
/// <see cref="VisualGuidanceManager.BankScale"/> takes the ground speed and nothing else: the speed being
/// flown, a light aircraft's 65 kt or today's Vref, comes in through the live ground speed.
///
/// Until 2026-11-09 the 140 was a per-aircraft setting named like a Vref (<c>ReferenceVrefKnots</c>), and
/// aircraft were given their own Vref there (the PMDG 777 its FMC's). That cancels the adjustment between
/// aircraft: each then gets a degree of bank for a degree of error at its own approach speed, though a
/// slow aircraft needs less bank for the same turn than a fast one. The owner chose one fixed number.
/// </summary>
public class VisualGuidanceBankScaleTests
{
    [Theory]
    [InlineData(140, 1.0000)]
    [InlineData(180, 1.1339)]
    [InlineData(230, 1.2817)]
    [InlineData(100, 0.8452)]
    public void A_degree_of_heading_error_asks_more_bank_the_faster_the_aircraft_flies(double groundSpeedKt, double expected)
        => Assert.Equal(expected, VisualGuidanceManager.BankScale(groundSpeedKt), 4);

    [Theory]
    [InlineData(79.9)]
    [InlineData(65)]
    [InlineData(0)]
    public void Under_80_knots_the_scale_is_the_one_for_80_knots(double groundSpeedKt)
    {
        Assert.Equal(0.7559, VisualGuidanceManager.BankScale(80), 4);
        Assert.Equal(VisualGuidanceManager.BankScale(80), VisualGuidanceManager.BankScale(groundSpeedKt), 10);
    }

    // The manager applies it: on final, on the centreline, the track 3° left of the course asks 3° of
    // right bank at 140 kt and 3.4° at 180 kt.
    [Theory]
    [InlineData(140, 3.00)]
    [InlineData(180, 3.40)]
    public void On_the_centreline_three_degrees_off_course_asks_three_degrees_times_the_scale(double groundSpeedKt, double expectedBank)
    {
        var rig = new VisualGuidanceTestRig();
        rig.Place(6.0, 0, 0, gsKt: groundSpeedKt);
        rig.UpdateAt(0);
        rig.FlyFor(10, 30, _ => rig.Place(6.0, 0, 0, gsKt: groundSpeedKt));
        Assert.Equal("Final", rig.Phase);

        rig.FlyFor(5, 30, _ => rig.Place(6.0, 0, -3, gsKt: groundSpeedKt));
        Assert.Equal(expectedBank, rig.Bank, 2);
    }
}
