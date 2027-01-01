using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>[SIM-22]: "Airborne" and "On ground", and everything that follows the ground state, are a flight's own.</summary>
public class GroundStateGateTests
{
    private const long Settled = GroundStateGate.SettleMs;
    private readonly GroundStateGate _gate = new();

    [Fact]
    public void The_menus_aircraft_is_no_takeoff_and_the_next_flight_on_the_ground_begins_silently()
    {
        Assert.True(_gate.Accept(onGround: true, 0, flightRunning: true, 0));
        Assert.False(_gate.Accept(onGround: false, 0, flightRunning: false, 10_000));   // chosen on the aircraft page
        Assert.False(_gate.IsDue(flightRunning: false, 100_000));

        Assert.False(_gate.IsDue(flightRunning: true, 200_000));
        Assert.False(_gate.Accept(onGround: true, 0, flightRunning: true, 201_000));    // the flight's own state, a batch late
        Assert.False(_gate.IsDue(flightRunning: true, 200_000 + Settled - 1));
        Assert.True(_gate.IsDue(flightRunning: true, 200_000 + Settled));
        Assert.False(_gate.Begin(onGround: true));
        Assert.False(_gate.IsDue(flightRunning: true, 300_000));

        Assert.True(_gate.Accept(onGround: false, 150, flightRunning: true, 400_000));   // the real take-off
        Assert.True(_gate.Accept(onGround: true, 130, flightRunning: true, 500_000));    // the real landing
    }

    [Theory]
    [InlineData(true, true)]     // the last flight stood on the ground
    [InlineData(false, false)]   // it was left in the air: no change
    [InlineData(null, true)]     // Blind Assist was started at the menu
    public void A_flight_that_begins_in_the_air_says_so_when_that_is_news(bool? before, bool said)
    {
        if (before is { } onGround) Assert.True(_gate.Accept(onGround, 0, flightRunning: true, 0));
        Assert.False(_gate.Accept(true, 0, flightRunning: false, 1_000));   // the menu's own state counts for nothing
        _gate.IsDue(flightRunning: true, 2_000);
        Assert.True(_gate.IsDue(flightRunning: true, 2_000 + Settled));
        Assert.Equal(said, _gate.Begin(onGround: false));
    }

    [Fact]
    public void A_touchdown_just_after_a_pause_menu_is_still_a_landing()
    {
        Assert.True(_gate.Accept(false, 140, flightRunning: true, 0));
        _gate.IsDue(flightRunning: false, 1_000);   // a simulator that stops "Sim" there
        Assert.True(_gate.Accept(true, 135, flightRunning: true, 2_000));
        Assert.False(_gate.IsDue(flightRunning: true, 60_000));
    }

    [Fact]
    public void An_aircraft_still_dropping_onto_its_wheels_has_not_begun_in_the_air()
    {
        _gate.IsDue(flightRunning: false, 0);
        _gate.IsDue(flightRunning: true, 1_000);
        Assert.True(_gate.IsDropping(onGround: false, 0, 1_000 + Settled));          // the Fenix A320 at a stand, 2026-12-28
        Assert.True(_gate.IsDropping(onGround: false, null, 1_000 + Settled));
        Assert.False(_gate.IsDropping(onGround: true, 0, 7_000));                    // its wheels are down
        Assert.False(_gate.IsDropping(onGround: false, 180, 1_000 + Settled));       // a flight that begins in the air
        Assert.False(_gate.IsDropping(onGround: false, 0, 1_000 + GroundStateGate.DropMs));   // a hovering helicopter
    }

    // EDDM, 2026-12-28: Restart 700 m after touchdown put the DA40 back into the air 8 km away. Exit guidance took a position
    // from the load and said "Exit guidance ended: no usable route from here. Stop and hold position".
    [Fact]
    public void Guidance_takes_no_position_from_a_load_nor_from_elsewhere_before_the_flight_has_settled()
    {
        Assert.False(_gate.HoldsGuidance(flightRunning: true, 5, 0));
        Assert.True(_gate.HoldsGuidance(flightRunning: false, 7_996, 4_000));
        Assert.True(_gate.HoldsGuidance(flightRunning: true, 7_996, 5_000));
        Assert.True(_gate.HoldsGuidance(flightRunning: true, 7_996, 5_000 + Settled));   // its state is due, not taken yet
        _gate.Begin(onGround: false);
        Assert.False(_gate.HoldsGuidance(flightRunning: true, 7_996, 5_001 + Settled));
    }

    [Fact]
    public void Guidance_goes_on_at_once_after_a_pause_that_moved_nothing()
    {
        Assert.False(_gate.HoldsGuidance(flightRunning: true, 5, 0));
        Assert.True(_gate.HoldsGuidance(flightRunning: false, 0, 1_000));    // a simulator that stops "Sim" in its pause menu
        Assert.False(_gate.HoldsGuidance(flightRunning: true, 3, 60_000));
    }

    [Fact]
    public void Without_a_menu_nothing_waits_and_a_lost_connection_forgets()
    {
        Assert.False(_gate.IsDue(flightRunning: true, 0));
        Assert.True(_gate.Accept(false, 150, flightRunning: true, 10));
        _gate.IsDue(flightRunning: false, 20);
        _gate.Reset();
        Assert.False(_gate.IsDue(flightRunning: true, 60_000));
        Assert.True(_gate.Accept(false, null, flightRunning: true, 60_010));
    }
}
