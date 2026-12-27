using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The OIS's pause overlay, heard with its window closed (X6): the aircraft pauses the sim itself at the top of descent (OPTIONS
/// > SIMULATION > PAUSE AT T.O.D) and when the autopilot drops under time compression (AP DISCONNECT PROTECTION), and the OIS shows
/// why, over a RESUME FLIGHT button (its decoded bundle, 2026-10-30: <c>L:INI_IS_PAUSED</c> with <c>L:FMGS_PAUSE_TYPE</c> 1 and 2;
/// 0 is the toolbar's own pause, "please un-pause via the toolbar"). A pilot who cannot see the OIS must hear why the sim stopped.
/// Read with the displays, which needs no running sim.
/// </summary>
public class A350PauseAlertsTests
{
    [Fact]
    public void The_top_of_descent_pause_is_said_once_with_how_to_resume()
    {
        var alerts = new A350PauseAlerts();
        Assert.Null(alerts.Observe(new A350SimPause(false, 0)));
        Assert.Equal("Top of descent pause. The simulation has been paused. Resume with RESUME FLIGHT on the OIS.", alerts.Observe(new A350SimPause(true, 1)));
        Assert.Null(alerts.Observe(new A350SimPause(true, 1)));
    }

    [Fact]
    public void The_autopilot_pause_says_why() =>
        Assert.Equal("Autopilot disconnected during time compression. The simulation has been paused. Resume with RESUME FLIGHT on the OIS.",
            new A350PauseAlerts().Observe(new A350SimPause(true, 2)));

    // The toolbar's pause has no button on the OIS, and SimStateTracker speaks it.
    [Fact]
    public void A_pause_of_the_pilots_own_says_nothing() =>
        Assert.Null(new A350PauseAlerts().Observe(new A350SimPause(true, 0)));

    // FMGS_PAUSE_TYPE stays set after a resume (the bundle reads it only as the sim pauses): not paused is the end of it.
    [Fact]
    public void A_type_left_set_while_running_says_nothing_and_a_new_pause_is_said_again()
    {
        var alerts = new A350PauseAlerts();
        Assert.NotNull(alerts.Observe(new A350SimPause(true, 1)));
        Assert.Null(alerts.Observe(new A350SimPause(false, 1)));
        Assert.Null(alerts.Observe(new A350SimPause(false, 1)));
        Assert.NotNull(alerts.Observe(new A350SimPause(true, 1)));
    }

    // Either variable can land first.
    [Fact]
    public void The_type_coming_after_the_pause_is_still_said()
    {
        var alerts = new A350PauseAlerts();
        Assert.Null(alerts.Observe(new A350SimPause(true, 0)));
        Assert.NotNull(alerts.Observe(new A350SimPause(true, 1)));
    }

    private static readonly A350SimPause NoReason = new(true, 0);

    // Loading a save from the tablet or the OIS holds the simulator for some 39 s (OMDB, 2026-12-25: Pause_EX1 1, INI_IS_PAUSED 1,
    // FMGS_PAUSE_TYPE 0, the sim's clock standing), which SimStateTracker does not speak [SIM-21].
    [Fact]
    public void A_pause_that_is_not_the_pilots_is_said_once_the_clock_has_stood_and_again_at_its_end()
    {
        var alerts = new A350PauseAlerts();
        Assert.Null(alerts.Observe(NoReason, 500, false, 0));
        Assert.Null(alerts.Observe(NoReason, 500, false, 3900));
        Assert.Equal("Sim paused", alerts.Observe(NoReason, 500, false, 4000));
        Assert.Null(alerts.Observe(NoReason, 500, false, 9000));
        Assert.Null(alerts.Observe(new A350SimPause(false, 0), 500, false, 39000));   // the variable can go first
        Assert.Equal("Sim unpaused", alerts.Observe(new A350SimPause(false, 0), 501, false, 40000));
        Assert.Null(alerts.Observe(new A350SimPause(false, 0), 502, false, 41000));
    }

    // MSFS can hold its full-pause bit while the simulator runs on (entering the cockpit after the walkaround).
    [Fact]
    public void A_pause_the_clock_runs_through_says_nothing()
    {
        var alerts = new A350PauseAlerts();
        for (int s = 0; s < 20; s++)
            Assert.Null(alerts.Observe(NoReason, 500 + s, false, s * 1000));
    }

    // The Esc menu's and active pause's are SimStateTracker's words, and so is the end of a pause the menu was opened in.
    [Fact]
    public void A_pause_of_the_pilots_own_stays_the_trackers_to_say()
    {
        var alerts = new A350PauseAlerts();
        for (int s = 0; s < 20; s++)
            Assert.Null(alerts.Observe(NoReason, 500, true, s * 1000));
        Assert.Null(alerts.Observe(NoReason, 500, false, 20000));   // the menu closed, the variable a reading behind
        Assert.Null(alerts.Observe(new A350SimPause(false, 0), 501, false, 21000));

        Assert.Null(alerts.Observe(NoReason, 600, false, 30000));
        Assert.Equal("Sim paused", alerts.Observe(NoReason, 600, false, 34000));
        Assert.Null(alerts.Observe(NoReason, 600, true, 34500));
        Assert.Null(alerts.Observe(new A350SimPause(false, 0), 601, false, 35000));

        Assert.Null(alerts.Observe(NoReason, 700, false, 40000));
        Assert.NotNull(alerts.Observe(NoReason, 700, false, 44000));
        Assert.Null(alerts.Observe(NoReason, null, false, 44500));   // the connection went
    }

    // The simulator gone in the middle of a held pause: the next one's first read is no end of it.
    [Fact]
    public void A_new_connection_does_not_end_the_last_ones_pause()
    {
        var alerts = new A350PauseAlerts();
        alerts.Observe(NoReason, 500, false, 0);
        Assert.Equal("Sim paused", alerts.Observe(NoReason, 500, false, 4000));
        alerts.Reset();
        Assert.Null(alerts.Observe(new A350SimPause(false, 0), 3, false, 200000));
    }

    // The top of descent's reason, landing late, is said and its end is not "Sim unpaused" twice over; without a clock nothing is judged.
    [Fact]
    public void A_pause_with_a_reason_keeps_its_own_words_and_no_clock_says_nothing()
    {
        var alerts = new A350PauseAlerts();
        Assert.StartsWith("Top of descent pause.", alerts.Observe(new A350SimPause(true, 1), 500, false, 0), StringComparison.Ordinal);
        Assert.Null(alerts.Observe(new A350SimPause(true, 1), 500, false, 9000));
        Assert.Null(alerts.Observe(new A350SimPause(false, 1), 501, false, 10000));

        var blind = new A350PauseAlerts();
        Assert.Null(blind.Observe(NoReason, null, false, 0));
        Assert.Null(blind.Observe(NoReason, null, false, 9000));
    }

    [Fact]
    public void The_definition_says_it_behind_its_row()
    {
        var speech = new SpeechCapture();
        var def = new IniBuildsA350Definition();
        def.ObservePause(new A350SimPause(true, 1), speech);
        Assert.Contains(speech.All, s => s.StartsWith("Top of descent pause", StringComparison.Ordinal));

        var muted = new SpeechCapture();
        new IniBuildsA350Definition { IsMuted = key => key == A350PauseAlerts.MuteKey }.ObservePause(new A350SimPause(true, 1), muted);
        Assert.Empty(muted.All);
    }

    [Fact]
    public void Ctrl_m_lists_its_row()
    {
        var rows = A350MonitorManagerForm.BuildRows(new Dictionary<string, SimVarDefinition>());
        Assert.Equal(A350PauseAlerts.MuteLabel, Assert.Single(rows, r => r.Key == A350PauseAlerts.MuteKey).Label);
    }
}
