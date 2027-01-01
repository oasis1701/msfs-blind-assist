using System;
using System.Collections.Generic;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.C680;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// "Auto-manage flaps" on the Sovereign+ ([FOC-11]): the aircraft's own speeds, limits and V2, and nothing without them.
/// </summary>
public class C680FlapScheduleTests
{
    private static readonly Dictionary<double, string> Positions = new() { [0] = "Up", [1] = "1", [2] = "2", [3] = "Full" };

    private const string Reply = "{\"ok\":true,\"unit\":\"kilograms\",\"groups\":["
        + "{\"type\":\"Takeoff\",\"speeds\":[{\"name\":\"2\",\"label\":\"V2\",\"def\":121,\"user\":-1,\"fms\":V2}]},"
        + "{\"type\":\"Configuration\",\"speeds\":[{\"name\":\"f1\",\"def\":250,\"user\":-1,\"fms\":-1},{\"name\":\"gr\",\"def\":210,\"user\":-1,\"fms\":-1},"
        + "{\"name\":\"f2\",\"def\":200,\"user\":-1,\"fms\":-1},{\"name\":\"ff\",\"def\":175,\"user\":-1,\"fms\":-1}]}],"
        + "\"flaps\":[{\"name\":\"Flaps 1\",\"value\":190},{\"name\":\"Flaps 2\",\"value\":160},{\"name\":\"Flaps Full\",\"value\":120}]}";

    private static C680FlapNumbers Numbers(int v2 = 114)
        => C680FlapNumbers.From(C680SpeedsReading.Parse(Reply.Replace("V2}", v2 + "}")), Positions)!;

    /// <summary>One flight: a clock that steps 1 s a sample, and flaps that follow what the schedule selects.</summary>
    private sealed class Flight
    {
        private readonly C680FlapSchedule _schedule = new();
        private DateTime _now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
        public C680FlapNumbers? Numbers = C680FlapScheduleTests.Numbers();
        public double Flaps, Msl, Field = 500;
        public bool Gear, On = true;

        public C680FlapSchedule Schedule => _schedule;

        public int? Fly(double agl, double fpm, double ias, int seconds = 1)
        {
            int? moved = null;
            for (int i = 0; i < seconds; i++)
            {
                _now = _now.AddSeconds(1);
                Msl = Field + agl;
                var m = _schedule.Feed(new C680FlapSchedule.Sample(_now, false, Msl, agl, fpm, ias, Flaps, Gear, Numbers), On);
                if (m is { } p) { Flaps = p; moved ??= p; }
            }
            return moved;
        }

        public void Ground() { _now = _now.AddSeconds(1); Assert.Null(_schedule.Feed(new(_now, true, Field, 0, 0, 0, Flaps, true, Numbers), On)); }

        /// <summary>Airborne with the flaps up, then 300 feet down into the approach.</summary>
        public static Flight OnApproach()
        {
            var f = new Flight();
            f.Ground();
            Assert.Null(f.Fly(4000, 0, 230));
            Assert.Null(f.Fly(3600, -700, 230));
            return f;
        }
    }

    [Fact]
    public void The_numbers_are_the_aircrafts_own_by_selector_position()
    {
        var n = Numbers();
        Assert.Equal(new C680FlapStep(190, 250), n.For(1));
        Assert.Equal(new C680FlapStep(160, 200), n.For(2));
        Assert.Equal(new C680FlapStep(120, 175), n.For(3));
        Assert.Equal((3, 114d), (n.Last, n.V2Kts));
        Assert.Null(n.For(0));
        Assert.Null(Numbers(v2: -1).V2Kts);   // the panel's default V2 is not a set one
    }

    [Fact]
    public void A_reply_without_the_flap_speeds_gives_no_step()
    {
        var n = C680FlapNumbers.From(C680SpeedsReading.Parse("{\"ok\":true,\"groups\":[]}"), Positions)!;
        Assert.Null(n.For(1));
        Assert.Null(n.GearKts);
        Assert.Null(C680FlapNumbers.From(null, Positions));
    }

    [Fact]
    public void The_gear_limit_is_the_avionics_own_and_the_published_one_until_it_is_read()
    {
        Assert.Equal(210, Numbers().GearKts);
        Assert.Equal(C680Speeds.Vlo, new SkywardC680Definition().GearDownMaxIasKts);
    }

    [Fact]
    public void On_the_approach_each_setting_waits_for_its_own_speed_and_full_for_the_gear()
    {
        var f = Flight.OnApproach();
        Assert.Null(f.Fly(3400, -700, 200, 6));
        Assert.Equal(1, f.Fly(3300, -700, 190, 6));
        Assert.Null(f.Fly(3000, -700, 175, 6));
        Assert.Equal(2, f.Fly(2700, -700, 162, 6));   // a held 160 hunts
        Assert.Null(f.Fly(2400, -700, 140, 6));
        Assert.Null(f.Fly(2200, -700, 119, 6));       // slow enough, gear not down
        f.Gear = true;
        Assert.Equal(3, f.Fly(2000, -700, 119, 6));
        Assert.Null(f.Fly(1000, -700, 111, 6));
    }

    [Fact]
    public void Below_1500_feet_on_a_steady_descent_the_next_setting_waits_only_for_its_limit_and_the_gear()
    {
        var f = Flight.OnApproach();
        Assert.Equal(1, f.Fly(3000, -700, 190, 6));
        Assert.Null(f.Fly(2000, -700, 190, 10));      // the FMS holding 190 with flaps 1 out
        Assert.Equal(2, f.Fly(1400, -700, 190, 10));
        Assert.Null(f.Fly(1200, -700, 160, 10));
        f.Gear = true;
        Assert.Null(f.Fly(1100, -700, 171, 10));      // within 5 of the 175 limit
        Assert.Equal(3, f.Fly(1000, -700, 160, 10));
    }

    [Fact]
    public void A_level_circuit_height_does_not_open_the_low_gate()
    {
        var f = Flight.OnApproach();
        Assert.Null(f.Fly(1400, 0, 220, 20));
    }

    [Fact]
    public void After_takeoff_they_come_straight_up_at_v2_plus_10_above_400_feet()
    {
        var f = new Flight { Flaps = 2 };
        f.Ground();
        Assert.Null(f.Fly(300, 2000, 150));
        Assert.Null(f.Fly(450, 2000, 123));
        Assert.Equal(0, f.Fly(500, 2000, 124));
        f.Flaps = 1;                                  // put back out by the pilot
        Assert.Null(f.Fly(900, 2000, 180, 10));
    }

    [Fact]
    public void V2_dropped_by_the_avionics_after_the_ground_still_raises_them_but_never_on_the_next_flight()
    {
        // ESGG, 2026-12-26: V2 read 112 before the taxi and "not set" in the air.
        var f = new Flight { Flaps = 1 };
        f.Ground();
        f.Numbers = Numbers(v2: -1);
        f.Ground();
        Assert.Null(f.Fly(450, 2000, 123));
        Assert.Equal(0, f.Fly(500, 2000, 124));
        f.Ground();
        f.Flaps = 1;
        Assert.Null(f.Fly(1500, 2000, 200, 20));
    }

    [Fact]
    public void Without_v2_set_the_takeoff_flaps_stay_the_captains()
    {
        var f = new Flight { Flaps = 1, Numbers = Numbers(v2: -1) };
        f.Ground();
        Assert.Null(f.Fly(1500, 2000, 200, 20));
    }

    [Fact]
    public void A_go_around_is_the_captains_and_the_next_approach_starts_fresh()
    {
        var f = Flight.OnApproach();
        f.Gear = true;
        Assert.Equal(1, f.Fly(1400, -700, 150, 5));
        Assert.Equal(3, f.Fly(1000, -700, 118, 12) is null ? 0 : f.Flaps);
        Assert.Null(f.Fly(1300, 1500, 130, 3));
        Assert.Null(f.Fly(2500, 1500, 170, 20));      // the pilot's to raise
        f.Flaps = 0;
        Assert.Null(f.Fly(3000, 0, 170, 5));
        Assert.Equal(1, f.Fly(2650, -700, 170, 5));   // 350 feet down again
    }

    [Fact]
    public void A_setting_the_pilot_takes_back_is_not_put_out_again()
    {
        var f = Flight.OnApproach();
        Assert.Equal(1, f.Fly(3000, -700, 190, 6));
        f.Flaps = 0;
        Assert.Null(f.Fly(2500, -700, 180, 10));
    }

    [Fact]
    public void Unread_numbers_or_the_setting_off_move_nothing()
    {
        var f = Flight.OnApproach();
        f.Numbers = null;
        Assert.Null(f.Fly(2500, -700, 150, 10));
        f.Numbers = Numbers();
        f.On = false;
        Assert.Null(f.Fly(1200, -700, 150, 10));
    }

    [Fact]
    public void Switched_on_in_the_climb_it_does_not_raise_them()
    {
        var f = new Flight { Flaps = 1, On = false };
        f.Ground();
        Assert.Null(f.Fly(600, 2000, 160));
        f.Schedule.SwitchedOn();
        f.On = true;
        Assert.Null(f.Fly(1500, 2000, 180, 10));
    }

    [Fact]
    public void A_bounce_never_moves_them()
    {
        var f = Flight.OnApproach();
        f.Gear = true;
        f.Flaps = 3;
        f.Ground();
        Assert.Null(f.Fly(45, 400, 130, 5));
        Assert.Null(f.Fly(20, -300, 120, 5));
    }
}
