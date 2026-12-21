// Pins RouteStartAnchorLaw: when a cleared route is measured and led in from a node AHEAD of the
// aircraft instead of the nearest node. KBOS 2026-11-28: stopped on K facing south-east, the
// nearest node was the previous leg's stop 20 m BEHIND on A, and "Left onto B" opened by turning
// round up A and along E. The manager also keeps the nearest node at a stand (a parking node within
// StandRadiusMetres), which these pure checks do not cover.

using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class RouteStartAnchorLawTests
{
    [Fact]
    public void The_kbos_stop_twenty_metres_behind_is_behind()
        => Assert.True(RouteStartAnchorLaw.NearestIsBehind(20.0, 165.0));

    [Theory]
    [InlineData(20.0, 90.0)]    // abeam is not behind
    [InlineData(20.0, 30.0)]    // ahead
    [InlineData(4.0, 180.0)]    // under the aircraft, whatever its bearing
    public void A_node_ahead_abeam_or_underneath_is_not_behind(double metres, double offNose)
        => Assert.False(RouteStartAnchorLaw.NearestIsBehind(metres, offNose));

    [Theory]
    [InlineData(20.0, 54.0, true)]    // KBOS: the B/K junction ahead
    [InlineData(20.0, 80.0, true)]    // the bound itself
    [InlineData(20.0, 81.0, false)]   // further than that: the node behind stays
    public void A_node_ahead_wins_only_when_nearly_as_close(double nearest, double ahead, bool prefer)
        => Assert.Equal(prefer, RouteStartAnchorLaw.Prefer(nearest, ahead));
}
