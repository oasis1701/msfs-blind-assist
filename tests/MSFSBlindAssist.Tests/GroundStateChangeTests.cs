using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>[SIM-22]: the state a flight begins with is no landing, and guidance left over from the flight before follows it
/// all the same (the pause menu's Restart).</summary>
public class GroundStateChangeTests
{
    [Fact]
    public void A_landing_and_a_take_off()
    {
        var landing = new GroundStateChange(OnGround: true, WasOnGround: false, FlightBegins: false);
        Assert.True(landing.NowOnGround && landing.TouchedDown);
        Assert.False(landing.NowAirborne || landing.ChecksExitGuidance);

        var takeoff = new GroundStateChange(OnGround: false, WasOnGround: true, FlightBegins: false);
        Assert.True(takeoff.NowAirborne && takeoff.ChecksExitGuidance);
        Assert.False(takeoff.NowOnGround || takeoff.TouchedDown);
    }

    [Fact]
    public void Landed_then_restarted_in_the_air_exit_guidance_ends()
    {
        var begins = new GroundStateChange(OnGround: false, WasOnGround: true, FlightBegins: true);
        Assert.True(begins.ChecksExitGuidance && begins.NowAirborne);
        // Left just after a touch-and-go, before its check: in the air both times.
        Assert.True(new GroundStateChange(OnGround: false, WasOnGround: false, FlightBegins: true).ChecksExitGuidance);
    }

    [Fact]
    public void On_the_approach_then_restarted_on_the_ground_visual_guidance_ends_and_nothing_landed()
    {
        var begins = new GroundStateChange(OnGround: true, WasOnGround: false, FlightBegins: true);
        Assert.True(begins.NowOnGround);
        Assert.False(begins.TouchedDown);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_the_ground_as_before_nothing_ends(bool flightBegins)   // visual guidance tried on the stand, then a pause
    {
        var same = new GroundStateChange(OnGround: true, WasOnGround: true, flightBegins);
        Assert.False(same.NowOnGround || same.NowAirborne || same.TouchedDown || same.ChecksExitGuidance);
    }
}
