using MSFSBlindAssist.FirstOfficer.C680;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// The C680 First Officer's pure state judgements. The speedbrakes are judged from the Speedbrakes row alone
/// (SPOILERS HANDLE POSITION, the vendor plugin's output): the lever L:var holds 0 to 100 from the cockpit lever
/// and 0 to 1 from the plugin's handler for the simulator's spoiler keys (measured in cruise 2026-12-18: handle 98
/// with the lever at 0.98), so judged by the lever Line Up and Before Takeoff said "Already set: Speedbrakes: 0"
/// with them fully out.
/// </summary>
public class C680FoStateEvaluatorTests
{
    [Theory]
    [InlineData(0, 1)]       // in
    [InlineData(0.17, 1)]    // the last of a retraction, as read 2 s after a lever write of 0
    [InlineData(2, 1)]       // the stop's edge
    [InlineData(40, 0)]      // the lever set to 40
    [InlineData(98, 0)]      // the simulator's spoilers key in the air
    [InlineData(100, 0)]     // the same on the ground, as logged at 12:56:49
    public void The_speedbrakes_are_in_only_with_the_speedbrakes_row_at_its_stop(double speedbrakes, double expected)
        => Assert.Equal(expected, C680FoStateEvaluator.SpeedbrakesIn(speedbrakes));

    [Fact]
    public void An_unread_speedbrakes_row_is_unknown_never_in()
        => Assert.True(double.IsNaN(C680FoStateEvaluator.SpeedbrakesIn(double.NaN)));
}
