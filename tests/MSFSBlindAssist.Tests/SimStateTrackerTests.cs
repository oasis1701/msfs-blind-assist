// The pause, slew and sim-rate signals as MSFS 2024 delivered them live (probe, 2026-10-17): Esc
// reports Pause_EX1 = 8, active pause 4, closing the menu 0; the sim's own full-pause blips report 1; a
// flight load runs Sim 0, flags 0, Sim 1; SIMULATION RATE steps 0.25, 0.5, 1, 2, 4. Each test replays
// one measured sequence.

using System.Globalization;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

public class SimStateTrackerTests
{
    private static SimStateTracker Seeded(uint flags = 0, bool slew = false)
    {
        var tracker = new SimStateTracker();
        tracker.OnSimRunning(true);
        tracker.OnPauseFlags(flags);
        tracker.OnSlew(slew);
        return tracker;
    }

    [Fact]
    public void The_first_delivery_of_each_signal_only_seeds()
    {
        var tracker = new SimStateTracker();
        tracker.OnSimRunning(true);

        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(SimStateTracker.SimPauseFlag));
        Assert.Equal(SimStateChange.None, tracker.OnSlew(true));
    }

    [Fact]
    public void Esc_pauses_and_closing_the_menu_unpauses()
    {
        var tracker = Seeded();

        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));
        Assert.Equal(SimStateChange.Unpaused, tracker.OnPauseFlags(0));
    }

    [Fact]
    public void Active_pause_turns_on_and_off()
    {
        var tracker = Seeded();

        Assert.Equal(SimStateChange.ActivePauseOn, tracker.OnPauseFlags(4));
        Assert.Equal(SimStateChange.ActivePauseOff, tracker.OnPauseFlags(0));
    }

    [Fact]
    public void Esc_during_active_pause_ends_it_and_pauses_in_one_change()
    {
        var tracker = Seeded();
        tracker.OnPauseFlags(4);

        Assert.Equal(SimStateChange.Paused | SimStateChange.ActivePauseOff, tracker.OnPauseFlags(8));
        Assert.Equal(SimStateChange.Unpaused, tracker.OnPauseFlags(0));
    }

    [Fact]
    public void The_full_pause_flag_alone_is_never_spoken()
    {
        var tracker = Seeded();

        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(SimStateTracker.FullPauseFlag));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));
    }

    [Fact]
    public void Esc_on_top_of_the_sims_full_pause_reads_the_menu_bit_alone()
    {
        // Live: 1 (held after entering the cockpit), Esc -> 0, 9, 8, then 0 when the menu closed.
        var tracker = Seeded(flags: 1);

        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));
        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(9));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(8));
        Assert.Equal(SimStateChange.Unpaused, tracker.OnPauseFlags(0));
    }

    [Fact]
    public void A_flight_load_ends_the_menu_pause_silently()
    {
        // Leaving for the main menu goes through Esc (8); the next load runs Sim 0, flags 0, Sim 1,
        // then the 13 ms full-pause blips.
        var tracker = Seeded();
        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));

        tracker.OnSimRunning(false);
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));
        tracker.OnSimRunning(true);
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(1));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));

        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));
    }

    [Fact]
    public void Slew_turns_on_and_off()
    {
        var tracker = Seeded();

        Assert.Equal(SimStateChange.SlewOn, tracker.OnSlew(true));
        Assert.Equal(SimStateChange.None, tracker.OnSlew(true));
        Assert.Equal(SimStateChange.SlewOff, tracker.OnSlew(false));
    }

    [Fact]
    public void Slew_changes_while_no_flight_runs_are_silent()
    {
        var tracker = Seeded(slew: true);
        tracker.OnSimRunning(false);

        Assert.Equal(SimStateChange.None, tracker.OnSlew(false));
        tracker.OnSimRunning(true);
        Assert.Equal(SimStateChange.SlewOn, tracker.OnSlew(true));
    }

    [Fact]
    public void Reset_makes_the_next_deliveries_seed_again()
    {
        var tracker = Seeded();
        tracker.OnPauseFlags(8);
        tracker.OnSlew(true);

        tracker.Reset();

        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));
        Assert.Equal(SimStateChange.None, tracker.OnSlew(false));
    }

    [Fact]
    public void Before_any_sim_delivery_a_flight_counts_as_running()
    {
        var tracker = new SimStateTracker();
        tracker.OnPauseFlags(0);

        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));
    }

    [Theory]
    [InlineData(SimStateChange.Paused, "Sim paused")]
    [InlineData(SimStateChange.Unpaused, "Sim unpaused")]
    [InlineData(SimStateChange.ActivePauseOn, "Active pause on")]
    [InlineData(SimStateChange.ActivePauseOff, "Active pause off")]
    [InlineData(SimStateChange.SlewOn, "Slew on")]
    [InlineData(SimStateChange.SlewOff, "Slew off")]
    [InlineData(SimStateChange.Paused | SimStateChange.ActivePauseOff, "Sim paused. Active pause off")]
    public void Describe_words_each_change(SimStateChange change, string expected)
    {
        Assert.Equal(expected, SimStateTracker.Describe(change));
    }

    [Fact]
    public void Describe_says_nothing_when_nothing_changed()
    {
        Assert.Null(SimStateTracker.Describe(SimStateChange.None));
    }

    [Fact]
    public void The_first_sim_rate_only_seeds()
    {
        var tracker = new SimStateTracker();

        Assert.Null(tracker.OnSimRate(4));
    }

    [Fact]
    public void Each_sim_rate_step_is_reported()
    {
        // Live: 1 -> 0.5 -> 1 -> 0.5 -> 0.25 -> 0.5 -> 1 -> 2 -> 4.
        var tracker = new SimStateTracker();
        tracker.OnSimRate(1);

        Assert.Equal(0.5, tracker.OnSimRate(0.5));
        Assert.Equal(0.25, tracker.OnSimRate(0.25));
        Assert.Equal(1, tracker.OnSimRate(1));
        Assert.Equal(2, tracker.OnSimRate(2));
        Assert.Equal(4, tracker.OnSimRate(4));
    }

    [Fact]
    public void The_same_sim_rate_again_is_silent()
    {
        var tracker = new SimStateTracker();
        tracker.OnSimRate(2);

        Assert.Null(tracker.OnSimRate(2));
        Assert.Null(tracker.OnSimRate(2.0000001));
    }

    [Fact]
    public void A_sim_rate_of_zero_is_ignored()
    {
        var tracker = new SimStateTracker();
        tracker.OnSimRate(1);

        Assert.Null(tracker.OnSimRate(0));
        Assert.Null(tracker.OnSimRate(1));
    }

    [Fact]
    public void Sim_rate_changes_while_no_flight_runs_are_silent()
    {
        var tracker = new SimStateTracker();
        tracker.OnSimRate(4);
        tracker.OnSimRunning(false);

        Assert.Null(tracker.OnSimRate(1));
        tracker.OnSimRunning(true);
        Assert.Equal(2, tracker.OnSimRate(2));
    }

    [Fact]
    public void Reset_makes_the_next_sim_rate_seed_again()
    {
        var tracker = new SimStateTracker();
        tracker.OnSimRate(1);

        tracker.Reset();

        Assert.Null(tracker.OnSimRate(4));
    }

    [Theory]
    [InlineData(4, "Sim rate 4x")]
    [InlineData(1, "Sim rate 1x")]
    [InlineData(0.5, "Sim rate 0.5x")]
    [InlineData(0.25, "Sim rate 0.25x")]
    public void DescribeSimRate_uses_the_sim_performance_wording(double rate, string expected)
    {
        Assert.Equal(expected, SimStateTracker.DescribeSimRate(rate));
    }

    // Measured on MSFS 2024 1.9.37, 2026-12-24: "Sim" stays 1 in the menus, and only CAMERA STATE tells them.
    [Theory]
    [InlineData(32, false)]  // main menu
    [InlineData(35, false)]  // between two pages of it
    [InlineData(12, false)]  // world map
    [InlineData(30, false)]  // a flight loading
    [InlineData(2, true)]    // cockpit
    [InlineData(3, true)]    // outside
    [InlineData(16, true)]   // the flight's opening scene
    [InlineData(34, true)]   // the flight's pause menu, opening
    [InlineData(29, true)]   // and closing
    public void The_camera_tells_the_menus_from_a_flight(int camera, bool flight)
    {
        var tracker = Seeded();
        tracker.OnCameraState(camera);
        Assert.Equal(flight, tracker.FlightRunning);
        Assert.True(tracker.SimRunning);
    }

    // Guidance is for the flight it was started in: it ends as the pilot leaves for the menus, once, and not in the pause
    // menu, over a Restart's load or for the menu the simulator starts in.
    [Fact]
    public void A_flight_is_left_once_at_the_main_menu_or_the_world_map()
    {
        var tracker = Seeded();
        Assert.False(tracker.OnCameraState(35));   // connected at the menu: no flight to leave
        Assert.False(tracker.OnCameraState(32));
        Assert.False(tracker.OnCameraState(30));
        Assert.False(tracker.OnCameraState(2));
        Assert.False(tracker.OnCameraState(34));   // the pause menu
        Assert.False(tracker.OnCameraState(30));   // its Restart
        Assert.False(tracker.OnCameraState(16));
        Assert.False(tracker.OnCameraState(34));
        Assert.False(tracker.OnCameraState(35));
        Assert.True(tracker.OnCameraState(32));
        Assert.False(tracker.OnCameraState(12));

        tracker.OnCameraState(2);
        Assert.True(tracker.OnCameraState(12));
    }

    // Measured frame by frame on 2026-12-29: leaving is 34, 35 for 4.3 s, 32. Closing the pause menu, by Escape or Resume, is
    // 34, 32 for 0.13 to 0.34 s, 29, 2: taken for leaving, it ended the route, docking and the approach tones without a word.
    [Fact]
    public void Closing_the_pause_menu_leaves_no_flight()
    {
        long now = 0;
        var tracker = new SimStateTracker(() => now);
        tracker.OnPauseFlags(0);
        foreach (int camera in new[] { 2, 29, 34 }) Assert.False(tracker.OnCameraState(camera));
        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));

        now = 6000;
        Assert.False(tracker.OnCameraState(32));
        now += 340;
        Assert.False(tracker.LeftMeanwhile());
        Assert.True(tracker.FlightRunning);
        Assert.False(tracker.OnCameraState(29));
        now += 60_000;
        Assert.False(tracker.LeftMeanwhile());
        Assert.True(tracker.FlightRunning);
        Assert.Equal(SimStateChange.Unpaused, tracker.OnPauseFlags(0));
    }

    [Fact]
    public void A_main_menu_straight_from_the_flight_that_stays_is_a_flight_left_once()
    {
        long now = 0;
        var tracker = new SimStateTracker(() => now);
        tracker.OnCameraState(2);
        Assert.False(tracker.OnCameraState(32));
        now = SimStateTracker.MenuStandsMs - 1;
        Assert.False(tracker.LeftMeanwhile());
        now++;
        Assert.True(tracker.LeftMeanwhile());
        Assert.False(tracker.FlightRunning);
        Assert.False(tracker.LeftMeanwhile());
        Assert.False(tracker.OnCameraState(12));
    }

    // A simulator that quit or crashed in a flight and was started again: the route is the last flight's. A connection lost and
    // found within a flight keeps it.
    [Theory]
    [InlineData(32, true)]
    [InlineData(2, false)]
    public void A_menu_found_by_the_next_connection_leaves_the_flight_of_the_last(int camera, bool left)
    {
        var tracker = Seeded();
        tracker.OnCameraState(2);
        tracker.Reset(cameraFollows: true);
        Assert.Equal(left, tracker.OnCameraState(camera));
        Assert.Equal(!left, tracker.FlightRunning);
    }

    // The hangar and menu scenes: a menu where a menu led to them, as the map does to MSFS 2024's aircraft page (14). Straight
    // from a flight one may be MSFS 2020's pause menu, which is not measured: the flight goes on.
    [Theory]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(21)]
    public void A_menu_scene_straight_from_a_flight_leaves_none(int scene)
    {
        var tracker = Seeded();
        Assert.False(tracker.OnCameraState(scene));   // found at connect
        Assert.False(tracker.FlightRunning);

        tracker.OnCameraState(2);
        Assert.False(tracker.OnCameraState(scene));
        Assert.True(tracker.FlightRunning);
        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));

        tracker.OnCameraState(2);
        tracker.OnCameraState(35);
        Assert.True(tracker.OnCameraState(scene));
        Assert.False(tracker.FlightRunning);
    }

    [Fact]
    public void A_flight_camera_is_no_flight_while_Sim_says_stopped_and_a_reset_forgets_the_menu()
    {
        var tracker = Seeded();
        tracker.OnCameraState(2);
        tracker.OnSimRunning(false);
        Assert.False(tracker.FlightRunning);

        tracker.OnCameraState(32);
        tracker.Reset();
        Assert.True(tracker.FlightRunning);
    }

    // Measured 2026-12-28: connected while MSFS 2024 was starting, "Sim" said running for 96 s of loading screen before the
    // first camera state came, and a weather report for 0 north, 0 east was read out.
    [Fact]
    public void On_a_new_connection_no_flight_runs_until_the_camera_has_answered()
    {
        var tracker = Seeded();
        tracker.OnCameraState(2);

        tracker.Reset(cameraFollows: true);
        tracker.OnSimRunning(true);
        Assert.False(tracker.FlightRunning);
        Assert.True(tracker.CameraPending);

        tracker.OnCameraState(30);
        Assert.False(tracker.FlightRunning);
        Assert.False(tracker.CameraPending);
        tracker.OnCameraState(2);
        Assert.True(tracker.FlightRunning);

        tracker.Reset(cameraFollows: false);   // it could not be asked for: nothing may stay silent for good
        Assert.True(tracker.FlightRunning);
    }

    // Measured 2026-12-28: a World Photographer flight that would not start was paused by the simulator once a second.
    [Theory]
    [InlineData(12)]
    [InlineData(30)]
    [InlineData(32)]
    [InlineData(35)]
    public void The_simulators_own_pauses_in_its_menus_and_loads_are_silent(int camera)
    {
        var tracker = Seeded();
        tracker.OnSimRate(1);
        tracker.OnCameraState(camera);

        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(8));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));
        Assert.Equal(SimStateChange.None, tracker.OnSlew(true));
        Assert.Null(tracker.OnSimRate(2));

        tracker.OnCameraState(2);
        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));
        Assert.Equal(SimStateChange.SlewOff, tracker.OnSlew(false));
        Assert.Equal(1, tracker.OnSimRate(1));
    }

    // Measured 2026-12-28: the pause MSFS 2024 holds while it starts ended 0.7 s before the first camera state of the main
    // menu, and "Sim unpaused" was said there.
    [Fact]
    public void The_simulators_own_pause_while_it_starts_is_silent_before_the_camera_has_answered()
    {
        var tracker = new SimStateTracker();
        tracker.Reset(cameraFollows: true);
        tracker.OnSimRunning(true);
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(9));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(8));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));

        tracker.OnCameraState(32);
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(8));
        tracker.OnCameraState(2);
        Assert.Equal(SimStateChange.Unpaused, tracker.OnPauseFlags(0));
    }

    [Fact]
    public void Waiting_is_no_camera_the_main_menu_after_it_at_a_start_is_one_at_once()
    {
        // MSFS 2024, 2026-12-29: 11 for 0.6 s, then 32. "Airborne" and a weather report were said over the menu.
        var tracker = new SimStateTracker();
        tracker.Reset(cameraFollows: true);
        Assert.False(tracker.OnCameraState(11));
        Assert.False(tracker.FlightRunning);
        Assert.False(tracker.OnCameraState(32));
        Assert.False(tracker.FlightRunning);

        tracker.OnCameraState(2);
        Assert.False(tracker.OnCameraState(11));   // nor does it end a flight
        Assert.True(tracker.FlightRunning);
    }

    // Blind Assist started, or connected again, while the aircraft page shows.
    [Fact]
    public void The_aircraft_page_found_by_a_connection_is_silent_too()
    {
        var tracker = new SimStateTracker();
        tracker.Reset(cameraFollows: true);
        tracker.OnPauseFlags(SimStateTracker.SimPauseFlag);
        Assert.False(tracker.OnCameraState(14));

        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(SimStateTracker.SimPauseFlag));
    }

    // MSFS 2024, 2026-12-28: a variant chosen on Free Flight's aircraft page, reached from the world map.
    [Fact]
    public void The_simulators_own_pauses_on_its_aircraft_page_are_silent()
    {
        var tracker = new SimStateTracker();
        tracker.Reset(cameraFollows: true);
        tracker.OnCameraState(2);
        tracker.OnPauseFlags(0);
        Assert.True(tracker.OnCameraState(12));
        tracker.OnPauseFlags(SimStateTracker.SimPauseFlag);
        Assert.False(tracker.OnCameraState(14));

        tracker.OnSimRunning(false);                // the old aircraft goes, and with it the camera
        Assert.False(tracker.OnCameraState(0));
        tracker.OnSimRunning(true);
        Assert.False(tracker.FlightRunning);
        Assert.False(tracker.OnCameraState(14));    // no flight was left once more

        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(0));
        Assert.Equal(SimStateChange.None, tracker.OnPauseFlags(SimStateTracker.SimPauseFlag));
    }

    [Fact]
    public void No_camera_is_not_the_cameras_first_answer()
    {
        var tracker = new SimStateTracker();
        tracker.Reset(cameraFollows: true);

        Assert.False(tracker.OnCameraState(0));

        Assert.False(tracker.FlightRunning);
        Assert.True(tracker.CameraPending);
    }

    // 15 is a menu scene of MSFS 2020 whose place in its pause menu is not measured: a pause there is still said.
    [Theory]
    [InlineData(15)]
    [InlineData(29)]
    [InlineData(34)]
    public void A_pause_in_a_flights_pause_menu_is_said(int camera)
    {
        var tracker = Seeded();
        tracker.OnCameraState(2);
        tracker.OnCameraState(camera);
        Assert.Equal(SimStateChange.Paused, tracker.OnPauseFlags(8));
    }

    [Fact]
    public void DescribeSimRate_keeps_a_point_under_a_comma_decimal_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Sim rate 0.5x", SimStateTracker.DescribeSimRate(0.5));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
