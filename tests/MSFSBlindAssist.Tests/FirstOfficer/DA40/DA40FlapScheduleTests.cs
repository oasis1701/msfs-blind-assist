using System;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.FirstOfficer.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.DA40;

/// <summary>"Auto-manage flaps" on the DA40 (FOD-8), fed the way the window feeds it: one sample a second.</summary>
public class DA40FlapScheduleTests
{
    private const double Field = 5300;

    private sealed class Flight
    {
        private readonly DA40FlapSchedule _s;
        private DateTime _now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        public double Flaps;
        public bool On = true;

        public Flight(DA40Variant v, double flaps) { _s = new DA40FlapSchedule(v); Flaps = flaps; }

        public DA40FlapSchedule Schedule => _s;

        /// <summary>Holds this for some seconds; the last movement asked for, which the switch then follows.</summary>
        public int? At(double agl, double vs, double ias, int seconds = 12, bool ground = false)
        {
            int? moved = null;
            for (int i = 0; i < seconds; i++)
            {
                _now = _now.AddSeconds(1);
                if (_s.Feed(new DA40FlapSchedule.Sample(_now, ground, Field + agl, agl, vs, ias, Flaps), On) is { } p) { moved = p; Flaps = p; }
            }
            return moved;
        }

        public Flight TakenOff()
        {
            At(0, 0, 60, ground: true);
            At(200, 700, 75);
            return this;
        }
    }

    private static Flight Descending(DA40Variant v, double ias = 100)
    {
        var f = new Flight(v, 0);
        f.At(4000, 0, ias);
        f.At(3000, -500, ias);
        return f;
    }

    [Theory]
    [InlineData(DA40Variant.NG, 72)]
    [InlineData(DA40Variant.XLS, 67)]
    public void After_takeoff_they_come_up_above_400_feet_at_the_climb_speed(DA40Variant v, double vy)
    {
        var f = new Flight(v, 1).TakenOff();
        Assert.Equal(1, f.Flaps);                       // 200 ft: not yet
        Assert.Null(f.At(500, 700, vy - 1));
        Assert.Equal(0, f.At(500, 700, vy));
    }

    [Fact]
    public void Landing_flaps_after_takeoff_are_the_pilots()
        => Assert.Null(new Flight(DA40Variant.NG, 2).TakenOff().At(600, 700, 80));

    [Fact]
    public void Switched_on_in_the_climb_it_leaves_the_flaps_out()
    {
        var f = new Flight(DA40Variant.NG, 1) { On = false }.TakenOff();
        f.Schedule.SwitchedOn();
        f.On = true;
        Assert.Null(f.At(600, 700, 85));
    }

    [Theory]
    [InlineData(DA40Variant.NG, 105, 93)]
    [InlineData(DA40Variant.XLS, 103, 86)]
    public void On_the_approach_each_comes_out_at_its_height_five_knots_under_its_limit(DA40Variant v, double takeoff, double landing)
    {
        var f = Descending(v, takeoff);
        Assert.Null(f.At(1600, -500, takeoff));
        Assert.Null(f.At(1400, -500, takeoff + 1));     // too fast: it waits, and says nothing
        Assert.Equal(1, f.At(1300, -500, takeoff));
        Assert.Null(f.At(700, -500, landing));
        Assert.Null(f.At(590, -500, landing + 1));
        Assert.Equal(2, f.At(500, -500, landing));
        Assert.Null(f.At(300, -400, 77));
    }

    [Fact]
    public void In_the_circuit_T_O_waits_for_the_descent()
    {
        var f = new Flight(DA40Variant.NG, 1).TakenOff();
        f.At(600, 700, 88);
        Assert.Equal(0, f.Flaps);
        Assert.Null(f.At(1000, 0, 95, 60));             // downwind, level at 1,000 ft
        Assert.Equal(1, f.At(690, -500, 85));
        Assert.Equal(2, f.At(580, -500, 80));
    }

    [Fact]
    public void Both_never_move_at_once()
    {
        var f = Descending(DA40Variant.NG, 85);
        Assert.Equal(1, f.At(550, -500, 85, 1));
        Assert.Null(f.At(550, -500, 85, 9));
        Assert.Equal(2, f.At(500, -500, 85, 2));
    }

    [Fact]
    public void A_setting_the_pilot_takes_back_stays_back()
    {
        var f = Descending(DA40Variant.NG);
        Assert.Equal(1, f.At(1300, -500, 100));
        f.Flaps = 0;
        Assert.Null(f.At(1200, -500, 100, 40));
    }

    [Fact]
    public void After_a_go_around_they_are_the_pilots()
    {
        var f = Descending(DA40Variant.NG, 85);
        f.At(1300, -500, 85);
        f.At(550, -500, 80);
        Assert.Equal(2, f.Flaps);
        Assert.Null(f.At(300, -400, 77));
        Assert.Null(f.At(550, 600, 75));
        f.Flaps = 1;
        Assert.Null(f.At(900, 600, 85, 30));
    }

    [Fact]
    public void Nothing_moves_on_the_ground_or_on_an_unread_value()
    {
        var f = Descending(DA40Variant.NG);
        Assert.Null(f.At(double.NaN, -500, 90));
        Assert.Null(f.At(700, -500, double.NaN));
        f.Flaps = double.NaN;
        Assert.Null(f.At(700, -500, 90));
        f.Flaps = 0;
        Assert.Null(f.At(0, 0, 50, ground: true));
    }

    [Fact]
    public void With_the_setting_off_it_only_keeps_track()
    {
        var f = Descending(DA40Variant.NG);
        f.On = false;
        Assert.Null(f.At(1300, -500, 90));
        f.On = true;
        Assert.Equal(1, f.At(1200, -500, 90, 1));
    }
}
