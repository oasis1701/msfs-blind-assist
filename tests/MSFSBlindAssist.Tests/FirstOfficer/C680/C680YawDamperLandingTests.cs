using System.Collections.Generic;
using System.Linq;
using MSFSBlindAssist.FirstOfficer.C680;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// "Manage yaw damper" on a landing: off once the pilot has disengaged the autopilot on the approach, off at
/// touchdown as the backstop, and never in the air under an engaged or unread autopilot.
/// </summary>
public class C680YawDamperLandingTests
{
    private static C680YawDamperLanding Airborne()
    {
        var yd = new C680YawDamperLanding();
        Assert.False(yd.Feed(onGround: false, 5000, -800, gearHandleDown: false, yawDamperOn: true, autopilotOn: true));
        return yd;
    }

    [Fact]
    public void On_the_approach_it_acts_once_the_autopilot_reads_off_and_only_once()
    {
        var yd = Airborne();
        Assert.False(yd.Feed(false, 1200, -700, true, true, true));    // autopilot still flying
        Assert.False(yd.Feed(false, 300, -700, true, true, true));     // however low it is flown
        Assert.True(yd.Feed(false, 250, -700, true, true, false));     // disengaged: off now
        Assert.False(yd.Feed(false, 200, -700, true, true, false));    // switched on again by the pilot: not fought
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public void It_never_acts_in_the_air_under_an_engaged_or_unread_autopilot(bool? autopilot)
    {
        var yd = Airborne();
        Assert.False(yd.Feed(false, 500, -700, true, true, autopilot));
    }

    [Fact]
    public void It_waits_for_a_real_approach_gear_down_descending_below_the_gate()
    {
        var yd = Airborne();
        Assert.False(yd.Feed(false, C680YawDamperLanding.ApproachBelowAglFt + 100, -700, true, true, false));   // above the gate
        Assert.False(yd.Feed(false, 1000, -700, false, true, false));   // gear up: a low level segment, a departure
        Assert.False(yd.Feed(false, 1000, 500, true, true, false));     // climbing: a go-around
        Assert.True(yd.Feed(false, 1000, -500, true, true, false));
    }

    [Fact]
    public void An_unread_or_off_yaw_damper_is_never_written()
    {
        var yd = Airborne();
        Assert.False(yd.Feed(false, 500, -700, true, null, false));
        Assert.False(yd.Feed(false, 500, -700, true, false, false));
        Assert.False(yd.Feed(true, 0, 0, true, null, false));   // touchdown, unread
    }

    [Fact]
    public void Touchdown_is_the_backstop_autopilot_or_not_and_a_ground_roll_is_left_to_the_flows()
    {
        var yd = Airborne();
        Assert.False(yd.Feed(false, 50, -400, true, true, true));
        Assert.True(yd.Feed(true, 0, -200, true, true, true));     // the wheels touch with it still on
        Assert.False(yd.Feed(true, 0, 0, true, true, false));      // rolling: not again
    }

    [Fact]
    public void A_go_around_above_the_gate_arms_the_next_approach()
    {
        var yd = Airborne();
        Assert.True(yd.Feed(false, 400, -700, true, true, false));
        Assert.False(yd.Feed(false, 2000, 1500, false, true, true));   // climbed away, autopilot back on
        Assert.False(yd.Feed(false, 1000, -700, true, true, true));
        Assert.True(yd.Feed(false, 900, -700, true, true, false));
    }

    // Measured 2026-12-11 at FL430: the yaw damper off with the autopilot on drops the autopilot too ([FOC-5]).
    // The flows' four yaw damper steps are left alone unless the autopilot reads definitely off.
    [Theory]
    [InlineData(1.0, true)]          // engaged: left alone
    [InlineData(double.NaN, true)]   // unread: left alone
    [InlineData(0.0, false)]         // off: the step may write
    public void A_flows_yaw_damper_step_never_switches_it_off_under_an_engaged_or_unread_autopilot(double ap, bool leftAlone)
    {
        var state = new C680FoStateEvaluator();
        var seed = new List<(string, double)> { ("C680_AP_YD", 1) };
        if (!double.IsNaN(ap)) seed.Add(("C680_AP_MASTER", ap));
        state.SetSimConnect(SeededSimConnectCache.With(seed.ToArray()));
        var steps = C680FoTestData.Phases(manageYawDamper: true).SelectMany(p => p.Steps)
            .Where(s => s.EventName == "C680_AP_YD").ToList();
        Assert.Equal(4, steps.Count);
        Assert.All(steps, s => Assert.Equal((int?)0, s.TargetValue));
        Assert.All(steps, s => Assert.Equal(leftAlone, s.LeaveAloneWhen!(state)));
    }

    [Fact]
    public void A_window_opened_on_the_ground_does_not_take_the_parked_aircraft_for_a_touchdown()
    {
        var yd = new C680YawDamperLanding();
        Assert.False(yd.Feed(true, 0, 0, true, true, false));
    }
}
