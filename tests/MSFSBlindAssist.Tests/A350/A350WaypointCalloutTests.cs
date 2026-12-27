using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 08 Task 1: the next waypoint said as the captain's ND's TO waypoint changes (the owner's answer to question 7,
/// 2026-10-31: "Next waypoint {name}", the name as the ND draws it, its row off until the pilot ticks it).</summary>
public class A350WaypointCalloutTests
{
    private static string? Read(A350WaypointCallout c, string? name, bool settling = false, bool held = false) => c.Observe(name, settling, held);

    /// <summary>Two agreeing reads take the baseline, silently.</summary>
    private static A350WaypointCallout Flying(string at)
    {
        var c = new A350WaypointCallout();
        Read(c, at);
        Read(c, at);
        return c;
    }

    [Fact]
    public void A_new_to_waypoint_is_said_once_when_two_reads_agree()
    {
        var c = Flying("BI614");
        Assert.Null(Read(c, "KAT"));
        Assert.Equal("Next waypoint KAT", Read(c, "KAT"));
        Assert.Null(Read(c, "KAT"));
        Assert.Null(Read(c, "KAT"));
    }

    // The owner, 2026-11-25 (F5): the distance and the time come from the read that confirms the name; they change from read to read,
    // so they never hold the call-out back or make it repeat.
    [Fact]
    public void The_distance_and_time_are_the_confirming_reads_and_never_repeat_it()
    {
        var c = Flying("BI614");
        Assert.Null(c.Observe("KAT", false, false, "Next waypoint KAT, 10.1 nautical miles, 14:47"));
        Assert.Equal("Next waypoint KAT, 10.0 nautical miles, 14:47", c.Observe("KAT", false, false, "Next waypoint KAT, 10.0 nautical miles, 14:47"));
        Assert.Null(c.Observe("KAT", false, false, "Next waypoint KAT, 9.9 nautical miles, 14:47"));
        Assert.Null(c.Observe("KAT", false, false, "Next waypoint KAT, 9.8 nautical miles, 14:48"));
    }

    [Fact]
    public void A_change_held_is_said_with_the_distance_of_the_read_that_ends_the_hold()
    {
        var c = Flying("VCBI04");
        Assert.Null(c.Observe("IKONA", false, true, "Next waypoint IKONA, 6.0 nautical miles"));
        Assert.Null(c.Observe("IKONA", false, true, "Next waypoint IKONA, 5.9 nautical miles"));
        Assert.Equal("Next waypoint IKONA, 5.5 nautical miles", c.Observe("IKONA", false, false, "Next waypoint IKONA, 5.5 nautical miles"));
    }

    // A torn reading can hold a garbage name for one read.
    [Fact]
    public void A_torn_read_says_nothing()
    {
        var c = Flying("BI614");
        Assert.Null(Read(c, "B#6?4"));
        Assert.Null(Read(c, "BI614"));
        Assert.Null(Read(c, "BI614"));
    }

    // The end of the route, a discontinuity: the TO field is blank. The next real waypoint is said when it appears; the same
    // waypoint back after a blank is not news.
    [Fact]
    public void A_blank_to_field_says_nothing()
    {
        var c = Flying("BI614");
        Assert.Null(Read(c, null));
        Assert.Null(Read(c, ""));
        Assert.Null(Read(c, "BI614"));
        Assert.Null(Read(c, "BI614"));
        Assert.Null(Read(c, null));
        Assert.Null(Read(c, "GOPRU"));
        Assert.Equal("Next waypoint GOPRU", Read(c, "GOPRU"));
    }

    // A flight load or an OIS restore: the call-outs settle silently, and the waypoint read then is where the pilot is.
    [Fact]
    public void The_first_read_after_a_load_is_silent()
    {
        var c = Flying("BI614");
        Assert.Null(Read(c, "DB403", settling: true));
        Assert.Null(Read(c, "DB403", settling: true));
        Assert.Null(Read(c, "DB403"));
        var fresh = new A350WaypointCallout();
        Assert.Null(Read(fresh, "DB403"));
        Assert.Null(Read(fresh, "DB403"));   // the first agreed read of all is a baseline too
    }

    /// <summary>Why a test of the TO waypoint as an ND draws it waits (fix round 1 of plan v2-04 Task 5): no 2.0.0 capture has a flight
    /// plan yet. The names below are the 1.2.8 flight's, kept until those captures replace them.</summary>
    internal const string NeedsFlightPlan = "needs a 2.0.0 capture: a flight plan with a TO waypoint (ND, stand and in flight)";

    [Fact(Skip = NeedsFlightPlan)]
    public void The_name_is_read_from_the_nd_as_drawn()
    {
        Assert.Equal("BI614", A350GroundDisplays.ToWaypointName(Nd("v2_nd_cpt_flight_plan_stand")));
        Assert.Equal("BI614", A350GroundDisplays.ToWaypointName(Nd("v2_nd_fo_flight_plan_stand")));
        Assert.Equal("BI614", A350GroundDisplays.ToWaypointName(Nd("v2_pfd_cpt_flight_plan_climb")));
        Assert.Equal("DB403", A350GroundDisplays.ToWaypointName(Nd("v2_pfd_cpt_flight_plan_arrival")));
    }

    /// <summary>The captures of a lit ND that do hold a flight plan, its TO waypoint drawn: the departure from EDDB 06R, TO "1150"
    /// (plan v2-04 Task F3), and the same plan once "1150" was sequenced, TO DB552 (Task F3b; <see cref="A350NdPlanPointTests"/>), and lined up at Dubai for OTHH (2026-12-24).</summary>
    private static readonly string[] WithAFlightPlan = { "v2_nd_cpt_departure_plan_point_1150", "v2_nd_cpt_sequenced_plan_point_1150", "v2_nd_navaid_min", "v2_nd_navaid_min_rose", "v2_nd_arc_wpt_menu", "v2_nd_chrono_running", "v2_nd_chrono_1h30",
        "v2_nd_fo_dirto_panel", "v2_nd_fo_dirto_list", "v2_nd_fo_dirto_abeam", "v2_nd_fo_dirto_crsin", "v2_nd_fo_dirto_crsout",
        "v2_nd_traffic_behind_vd" };

    /// <summary>Every 2.0.0 capture of a lit ND today without a flight plan: the v2_nd_ ones on the stand and every in-flight unit's.</summary>
    public static TheoryData<string> CapturesWithoutAFlightPlan()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(A350Fixtures.Dir, "v2_*.json").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal))
            if ((file!.StartsWith("v2_nd_", StringComparison.Ordinal) || file.Contains("_flight_", StringComparison.Ordinal))
                && !WithAFlightPlan.Contains(file, StringComparer.Ordinal))
                data.Add(file);
        return data;
    }

    // Fix round 1 (the review's critical finding): on ROSE NAV the navaid ALF's label crossed the TO box's place and was read as the TO
    // waypoint, and in the air two agreeing reads would have said "Next waypoint" for a map label. No capture today has a flight plan:
    // none may say a TO waypoint, and the call-out says nothing for any of them.
    [Theory]
    [MemberData(nameof(CapturesWithoutAFlightPlan))]
    public void No_capture_without_a_flight_plan_says_a_to_waypoint(string fixture)
    {
        var nd = A350Fixtures.OwnOf(fixture + ".json", "ND");
        if (nd == null) return;   // a unit whose ND has not started
        Assert.DoesNotContain(A350GroundDisplays.ReadNd(nd), l => l.StartsWith("To waypoint", StringComparison.Ordinal));
        Assert.DoesNotContain(A350NdPage.Read(nd), l => l.Spoken.StartsWith("To waypoint", StringComparison.Ordinal));
        Assert.Null(A350GroundDisplays.ToWaypointName(nd));
        Assert.Empty(Fly(false, nd, nd, nd));
    }

    private static A350DrawCapture Nd(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "ND")!;

    private static A350DrawCapture Pfd(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "PFD")!;

    /// <summary>A flight plan's TO waypoint on the stand and, sequenced, the next: captures still to come (<see cref="NeedsFlightPlan"/>).</summary>
    private static A350DrawCapture ToFirst() => Nd("v2_nd_cpt_flight_plan_stand");

    private static A350DrawCapture ToNext() => Nd("v2_nd_cpt_flight_plan_sequenced");

    // Plan 08's flight (2026-11-03): the owner wants it quiet on the ground and in the flare. The threshold sequenced the TO waypoint to the
    // missed approach's IKONA as the flare began, and it was said. Below 400 ft (the A350's LAND mode height) a change is held: a landing
    // takes it silently on the ground, a go-around says it once the aircraft climbs back through 400 ft.
    [Fact]
    public void A_change_while_held_is_said_once_the_hold_ends()
    {
        var c = Flying("VCBI04");
        Assert.Null(Read(c, "IKONA", held: true));
        Assert.Null(Read(c, "IKONA", held: true));
        Assert.Equal("Next waypoint IKONA", Read(c, "IKONA"));
        Assert.Null(Read(c, "IKONA"));
    }

    [Fact]
    public void A_change_held_into_the_landing_is_never_said()
    {
        var c = Flying("VCBI04");
        Assert.Null(Read(c, "IKONA", held: true));
        Assert.Null(Read(c, "IKONA", held: true));
        Assert.Null(Read(c, "IKONA", settling: true));   // touchdown: on the ground
        Assert.Null(Read(c, "IKONA"));
    }

    /// <summary>The captain's ND and PFD in the air at 10000 ft (no radio altitude drawn) as the monitor hands them in.</summary>
    private static List<string> Fly(bool muted, params A350DrawCapture[] nds) =>
        Fly(muted, airborne: true, nds.Select(nd => (nd, (A350DrawCapture?)Pfd("v2_pfd_cpt_flight_level_10000"))).ToArray());

    private static List<string> Fly(bool muted, bool airborne, params (A350DrawCapture Nd, A350DrawCapture? Pfd)[] draws)
    {
        var def = new IniBuildsA350Definition();
        if (airborne) def.ProcessSimVarUpdate("SIM_ON_GROUND", 0, new SpeechCapture());
        var said = new List<string>();
        // The ND's messages beside it (plan 28, Task 16) are A350NdMessageTests': muted here.
        foreach (var (nd, pfd) in draws)
            def.ObserveCaptainNd(nd, DateTime.UtcNow, settling: false,
                key => key == A350NdMessageCallout.Key || muted && key == A350WaypointCallout.Key, said.Add, said.Add,
                pfd: pfd);   // the captain's PFD's own capture, the radio altitude's source
        return said;
    }

    /// <summary>The captain's PFD in the air with a radio altitude drawn under its aircraft symbol, where the A350 draws it (x 359).</summary>
    private static A350DrawCapture WithRadioAltitude(string feet)
    {
        var pfd = Pfd("v2_pfd_cpt_flight_level_10000");
        var ra = new DrawnText(feet, 359, 574, 359, 574, 0, A350Rgba.Of("green")) { Display = pfd.Texts[0].Display };
        return pfd with { Texts = pfd.Texts.Append(ra).ToList() };
    }

    [Fact(Skip = NeedsFlightPlan)]
    public void On_the_ground_the_definition_says_no_waypoint()
    {
        var ground = Pfd("v2_pfd_cpt_ground");
        Assert.Empty(Fly(false, airborne: false, (ToFirst(), ground), (ToFirst(), ground), (ToNext(), ground), (ToNext(), ground)));
    }

    [Fact(Skip = NeedsFlightPlan)]
    public void In_the_flare_the_definition_says_no_waypoint()
    {
        var flare = WithRadioAltitude("40");
        Assert.Empty(Fly(false, airborne: true, (ToFirst(), flare), (ToFirst(), flare), (ToNext(), flare), (ToNext(), flare)));
    }

    /// <summary>What the call-out says for an ND's TO waypoint: the ND's line in Ctrl+W's words, the track left out.</summary>
    private static string Sentence(A350DrawCapture nd) => A350Hotkeys.NextWaypoint(
        A350GroundDisplays.ReadNd(nd).First(l => l.StartsWith("To waypoint: ", StringComparison.Ordinal)));

    [Fact(Skip = NeedsFlightPlan)]
    public void Above_400_feet_the_definition_still_speaks()
    {
        var final = WithRadioAltitude("450");
        Assert.Equal(new[] { Sentence(ToNext()) }, Fly(false, airborne: true, (ToFirst(), final), (ToFirst(), final), (ToNext(), final), (ToNext(), final)));
    }

    [Fact]
    public void The_pfd_gives_the_radio_altitude_where_it_draws_one()
    {
        Assert.Equal(450, A350Pfd.RadioAltitude(WithRadioAltitude("450")));
        Assert.Null(A350Pfd.RadioAltitude(Pfd("v2_pfd_cpt_flight_level_10000")));   // above 2500 ft none is drawn
    }

    [Fact(Skip = NeedsFlightPlan)]
    public void The_definition_says_the_captains_next_waypoint()
    {
        var said = Assert.Single(Fly(false, ToFirst(), ToFirst(), ToNext(), ToNext()));
        Assert.Equal(Sentence(ToNext()), said);
        Assert.DoesNotContain("degrees", said);
    }

    // The climb's capture, said: every part of the TO box in Ctrl+W's words (the fixture's line is pinned by A350HotkeyWordingTests).
    [Fact(Skip = NeedsFlightPlan)]
    public void The_definition_says_the_distance_and_time_as_drawn()
    {
        Assert.Equal(new[] { "Next waypoint BI614, 6.2 nautical miles, 07:20" }, Fly(false,
            Nd("v2_pfd_cpt_flight_plan_arrival"), Nd("v2_pfd_cpt_flight_plan_arrival"), Nd("v2_pfd_cpt_flight_plan_climb"), Nd("v2_pfd_cpt_flight_plan_climb")));
    }

    // Plan 01's condition for the seam's body (plan 21): once the definition is disposed (the aircraft switched), a draw the monitor
    // still hands in says nothing.
    [Fact(Skip = NeedsFlightPlan)]
    public void A_disposed_definition_says_no_waypoint()
    {
        var def = new IniBuildsA350Definition();
        def.ProcessSimVarUpdate("SIM_ON_GROUND", 0, new SpeechCapture());
        var said = new List<string>();
        foreach (var nd in new[] { ToFirst(), ToFirst() })
            def.ObserveCaptainNd(nd, DateTime.UtcNow, settling: false, _ => false, said.Add, said.Add);
        def.Dispose();
        foreach (var nd in new[] { ToNext(), ToNext() })
            def.ObserveCaptainNd(nd, DateTime.UtcNow, settling: false, _ => false, said.Add, said.Add);
        Assert.Empty(said);
    }

    [Fact(Skip = NeedsFlightPlan)]
    public void A_muted_row_says_nothing()
    {
        Assert.Empty(Fly(true, ToFirst(), ToFirst(), ToNext(), ToNext()));
    }

    [Fact]
    public void Its_row_is_in_ctrl_m()
    {
        Assert.Contains((A350WaypointCallout.Key, "Next waypoint call-out"), A350CalloutRows.Nd);
        var rows = MSFSBlindAssist.Forms.A350.A350MonitorManagerForm.BuildRows(new IniBuildsA350Definition().GetVariables());
        Assert.Contains(rows, r => r.Key == A350WaypointCallout.Key && r.Label == "Next waypoint call-out");
    }

    [Fact]
    public void The_next_waypoint_row_starts_ticked()
    {
        var s = new UserSettings();
        SettingsManager.SeedA350MonitorDefaults(s);
        Assert.True(SettingsManager.SeedA350NextWaypointOn(s));
        Assert.True(s.A350MonitorDefaultsSeeded);
        Assert.True(s.A350NextWaypointOnSeeded);
        Assert.DoesNotContain(A350WaypointCallout.Key, s.A350DisabledMonitorVariables);
        Assert.Equal(s.A350DisabledMonitorVariables.ToHashSet(), s.A350DisabledMonitorVariablesSet.ToHashSet());   // deferred 7
    }

    [Fact]
    public void An_old_seed_is_ticked_once()
    {
        var s = new UserSettings { A350MonitorDefaultsSeeded = true };
        s.A350DisabledMonitorVariables.Add(A350WaypointCallout.Key);
        Assert.True(SettingsManager.SeedA350NextWaypointOn(s));
        Assert.DoesNotContain(A350WaypointCallout.Key, s.A350DisabledMonitorVariables);
        // Deferred 7: the set MainForm and the call-outs ask agrees with the list the seed changed.
        Assert.DoesNotContain(A350WaypointCallout.Key, s.A350DisabledMonitorVariablesSet);
        Assert.Equal(s.A350DisabledMonitorVariables.ToHashSet(), s.A350DisabledMonitorVariablesSet.ToHashSet());
    }

    // Final review M10: the marker survives a restart, so a row unticked after the one tick stays unticked in the next session.
    [Fact]
    public void The_tick_and_an_untick_after_it_survive_a_restart()
    {
        var s = new UserSettings { A350MonitorDefaultsSeeded = true };
        Assert.True(SettingsManager.SeedA350NextWaypointOn(s));
        s.A350DisabledMonitorVariables.Add(A350WaypointCallout.Key);
        string json = System.Text.Json.JsonSerializer.Serialize(s, SettingsManager.JsonOptions);
        var back = System.Text.Json.JsonSerializer.Deserialize<UserSettings>(json, SettingsManager.JsonOptions)!;
        back.RebuildDisabledMonitorVariableCaches();   // as SettingsManager.Load does
        Assert.True(back.A350NextWaypointOnSeeded);
        Assert.False(SettingsManager.SeedA350NextWaypointOn(back));
        Assert.Contains(A350WaypointCallout.Key, back.A350DisabledMonitorVariables);
        Assert.Contains(A350WaypointCallout.Key, back.A350DisabledMonitorVariablesSet);
    }

    [Fact]
    public void A_row_unticked_after_the_tick_stays_unticked()
    {
        var s = new UserSettings { A350MonitorDefaultsSeeded = true };
        Assert.True(SettingsManager.SeedA350NextWaypointOn(s));
        s.A350DisabledMonitorVariables.Add(A350WaypointCallout.Key);   // the pilot unticks it
        Assert.False(SettingsManager.SeedA350NextWaypointOn(s));
        Assert.Contains(A350WaypointCallout.Key, s.A350DisabledMonitorVariables);
    }
}
