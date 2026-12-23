using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The Autobrake panel's three runway condition rows on the definition (the owner's design, 2026-12-20): "Runway condition knob
/// pull", "Runway condition" and "Runway condition knob push" work the cockpit's own knob (<see cref="A350RunwayConditionKnob"/>),
/// and the combo's items come from the knob's menu on the E/WD at run time. What the aircraft does with each send is the menu the
/// test gives; the last tests read it through the real display monitor from the one saved read of the open menu.
/// </summary>
public class A350RunwayConditionRowsTests
{
    private const string Pull = "1 (>B:AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_PULL_Set)";
    private const string Push = "1 (>B:AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_PUSH_Set)";
    private const string TowardIce = "-1 (>B:AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_Set)";

    private readonly SpeechCapture _speech = new();
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private readonly List<string> _sent = new();
    private readonly List<(int Ms, TaskCompletionSource Wait)> _waits = new();
    private bool _canLand = true;
    /// <summary>The Ctrl+M rows unticked.</summary>
    private readonly HashSet<string> _muted = new();

    /// <summary>The menu a display tick read since the last send; null: none yet.</summary>
    private A350RunwayConditionMenu? _menu;

    private IniBuildsA350Definition New(bool readsTheMenu = true)
    {
        var def = new IniBuildsA350Definition
        {
            IsMuted = _muted.Contains,
            CanLand = _ => _canLand,
            Cached = (_, _) => null,
            Send = (_, rpn) => { _sent.Add(rpn); _menu = null; },
            ReRead = (_, _) => { },
            Delay = ms => { var wait = new TaskCompletionSource(); _waits.Add((ms, wait)); return wait.Task; },
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
        };
        if (readsTheMenu) def.RunwayConditionMenuRead = () => _menu;
        def.Attach(_sim);
        return def;
    }

    private bool Set(IniBuildsA350Definition def, string key, double value) =>
        def.HandleUIVariableSet(key, value, def.GetVariables()[key], _sim, _speech);

    /// <summary>The gap after a send has passed.</summary>
    private void EndGaps()
    {
        foreach (var (_, wait) in _waits.Where(w => w.Ms == A350RunwayCondition.ClickGapMs).ToList())
            wait.TrySetResult();
    }

    /// <summary>A display tick read <paramref name="menu"/> on the E/WD, a reading of its own, and the definition follows it.</summary>
    private void Tick(IniBuildsA350Definition def, A350RunwayConditionMenu menu)
    {
        _menu = menu with { };
        def.FollowRunwayConditionMenu(_speech);
    }

    private static A350RunwayConditionMenu Open(int code) => new(A350RunwayMenuState.Open, code);
    private static readonly A350RunwayConditionMenu Closed = new(A350RunwayMenuState.Closed);

    private static (string[] Items, double? Selected) Combo(IniBuildsA350Definition def)
    {
        var (items, selected) = def.GetVariables()[A350RunwayCondition.Key].RunTimeComboItems!();
        return (items.Select(i => i.Value).ToArray(), selected);
    }

    [Fact]
    public void The_condition_rows_combo_is_filled_at_run_time_and_empty_while_the_menu_is_closed()
    {
        var def = New();
        var row = def.GetVariables()[A350RunwayCondition.Key];
        Assert.Equal("Runway condition", row.DisplayName);
        Assert.NotNull(row.RunTimeComboItems);
        Assert.DoesNotContain("Not known", row.ValueDescriptions.Values);
        Assert.Empty(Combo(def).Items);   // nothing read yet
        Assert.Null(Combo(def).Selected);
        Tick(def, Closed);
        Assert.Empty(Combo(def).Items);
        Assert.Null(Combo(def).Selected);
    }

    [Fact]
    public void The_pull_row_opens_the_menu_and_says_the_code_it_opened_on()
    {
        var def = New();
        int refills = 0;
        def.RunwayConditionComboChanged = () => refills++;
        Tick(def, Closed);
        Assert.True(Set(def, A350RunwayCondition.PullKey, 1));
        Assert.Equal(new[] { Pull }, _sent);
        Assert.Empty(_speech.All);   // the reader said the button; nothing is known of the menu yet
        Tick(def, Open(5));
        Assert.Equal(new[] { "Runway condition menu open: 5, wet, good" }, _speech.All);
        var (items, selected) = Combo(def);
        Assert.Equal(new[]
        {
            "6, dry", "5, wet, good", "4, compacted snow, good to medium", "3, snow or slippery when wet, medium",
            "2, standing water or slush, medium to poor", "1, ice, poor",
        }, items);
        Assert.Equal(5, selected);
        Assert.Equal(1, refills);   // the panel's combo is filled
    }

    [Fact]
    public void A_step_in_the_combo_is_one_click_of_the_knob()
    {
        var def = New();
        Tick(def, Open(6));
        Assert.True(Set(def, A350RunwayCondition.Key, 5));
        Assert.Equal(new[] { TowardIce }, _sent);
        Tick(def, Open(5));
        Assert.Empty(_speech.All);
        Assert.Equal(5, Combo(def).Selected);
    }

    [Fact]
    public void The_push_row_says_the_code_the_aircraft_holds_in_place_of_pressed()
    {
        var def = New();
        Tick(def, Open(5));
        Assert.True(Set(def, A350RunwayCondition.PushKey, 1));
        Assert.Equal(new[] { Push }, _sent);
        Assert.Empty(_speech.All);
        Tick(def, Closed);
        Assert.Equal(new[] { "Runway condition 5, wet, good" }, _speech.All);
        Assert.Empty(Combo(def).Items);
    }

    /// <summary>The codes are said and listed as written on a PC whose culture writes a decimal comma (CI runs en-US only).</summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_codes_are_said_and_listed_the_same_under_a_comma_decimal_culture(string culture)
    {
        var was = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
        try
        {
            var def = New();
            Tick(def, Closed);
            Set(def, A350RunwayCondition.PullKey, 1);
            Tick(def, Open(6));
            Assert.Equal("6, dry", Combo(def).Items[0]);
            Assert.Equal("2, standing water or slush, medium to poor", Combo(def).Items[4]);
            EndGaps();
            Set(def, A350RunwayCondition.Key, 5);
            Tick(def, Open(5));
            EndGaps();
            Set(def, A350RunwayCondition.PushKey, 1);
            Tick(def, Closed);
            Assert.Equal(new[] { "Runway condition menu open: 6, dry", "Runway condition 5, wet, good" }, _speech.All);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public void A_push_with_no_menu_open_is_confirmed_as_any_press()
    {
        var def = New();
        Tick(def, Closed);
        Set(def, A350RunwayCondition.PushKey, 1);
        Tick(def, Closed);
        Assert.Equal(new[] { "Runway condition knob push pressed" }, _speech.All);
    }

    // ---- the Ctrl+M row "Runway condition call-outs": what was done to the knob in the cockpit is a background call-out, as
    // every other the A350 makes on its own; the answer to the rows' own pull, step and push is never muted ----

    [Fact]
    public void The_call_outs_have_a_row_of_their_own_in_the_Monitor_Manager()
    {
        Assert.Equal("Runway condition call-outs", A350RunwayCondition.MuteLabel);
        Assert.Contains((A350RunwayCondition.MuteKey, A350RunwayCondition.MuteLabel), A350CalloutRows.Ecam);
        var rows = MSFSBlindAssist.Forms.A350.A350MonitorManagerForm.BuildRows(New().GetVariables());
        Assert.Single(rows, r => r.Key == A350RunwayCondition.MuteKey && r.Label == "Runway condition call-outs");
    }

    [Fact]
    public void A_pull_a_turn_and_a_push_made_in_the_cockpit_are_called_out()
    {
        var def = New();
        Tick(def, Closed);
        Tick(def, Closed);
        Tick(def, Open(6));   // pulled in the cockpit
        Tick(def, Open(4));   // turned
        Tick(def, Closed);    // pushed: one reading alone is not taken
        Assert.Equal(2, _speech.All.Count);
        Tick(def, Closed);
        Assert.Equal(new[]
        {
            "Runway condition menu open: 6, dry", "Runway condition menu shows 4, compacted snow, good to medium",
            "Runway condition 4, compacted snow, good to medium",
        }, _speech.All);
        Assert.Empty(_sent);
    }

    [Fact]
    public void With_their_row_unticked_the_cockpits_own_are_not_said_and_the_combo_still_follows()
    {
        _muted.Add(A350RunwayCondition.MuteKey);
        var def = New();
        Tick(def, Closed);
        Tick(def, Closed);
        Tick(def, Open(6));
        Assert.Equal(6, Combo(def).Selected);
        Tick(def, Open(4));
        Assert.Equal(4, Combo(def).Selected);
        Tick(def, Closed);
        Tick(def, Closed);
        Assert.Empty(Combo(def).Items);
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void With_their_row_unticked_the_answer_to_the_rows_own_pull_step_and_push_is_still_said()
    {
        _muted.Add(A350RunwayCondition.MuteKey);
        var def = New();
        Tick(def, Closed);
        Tick(def, Closed);
        Set(def, A350RunwayCondition.PullKey, 1);
        Tick(def, Open(6));
        EndGaps();
        Set(def, A350RunwayCondition.Key, 5);
        Tick(def, Open(6));   // the click did not land
        EndGaps();
        Set(def, A350RunwayCondition.PushKey, 1);
        Tick(def, Closed);
        Assert.Equal(new[]
        {
            "Runway condition menu open: 6, dry", "Runway condition menu shows 6, dry", "Runway condition 6, dry",
        }, _speech.All);
    }

    // The failure of 2026-12-20: a pull 19 ms after a push left the menu closed. The pull row pressed right after the push row is
    // sent only when the E/WD was read since the push, whatever the clock says.
    [Fact]
    public void The_pull_row_pressed_right_after_the_push_row_waits_for_the_EWD()
    {
        var def = New();
        Tick(def, Open(6));
        Set(def, A350RunwayCondition.PushKey, 1);
        Set(def, A350RunwayCondition.PullKey, 1);
        EndGaps();
        Assert.Equal(new[] { Push }, _sent);
        Tick(def, Closed);
        Assert.Equal(new[] { Push, Pull }, _sent);
        Tick(def, Open(6));
        Assert.Equal(new[] { "Runway condition 6, dry", "Runway condition menu open: 6, dry" }, _speech.All);
    }

    [Theory]
    [InlineData(A350RunwayCondition.PullKey, "Runway condition knob pull unavailable")]
    [InlineData(A350RunwayCondition.PushKey, "Runway condition knob push unavailable")]
    [InlineData(A350RunwayCondition.Key, "Runway condition unavailable")]
    public void A_row_whose_write_cannot_land_is_refused_aloud(string key, string said)
    {
        var def = New();
        Tick(def, Open(6));
        _canLand = false;
        Assert.True(Set(def, key, key == A350RunwayCondition.Key ? 5 : 1));
        Assert.Empty(_sent);
        Assert.Equal(new[] { said }, _speech.All);
        Assert.Equal(6, Combo(def).Selected);   // the combo is not left on a pick that was never sent
    }

    [Fact]
    public void A_pick_that_was_not_sent_puts_the_panels_combo_back()
    {
        var def = New();
        Tick(def, Open(6));
        int refills = 0;
        def.RunwayConditionComboChanged = () => refills++;
        _canLand = false;
        Set(def, A350RunwayCondition.Key, 3);
        Assert.Equal(1, refills);
    }

    [Fact]
    public void With_no_display_reader_running_a_pull_is_sent_and_says_why_the_combo_stays_empty()
    {
        var def = New(readsTheMenu: false);   // no monitor: nothing reads the E/WD
        Set(def, A350RunwayCondition.PullKey, 1);
        Assert.Equal(new[] { Pull }, _sent);
        Assert.Equal(new[] { "Runway condition menu not readable: the E/WD could not be read." }, _speech.All);
        Assert.Empty(Combo(def).Items);
    }

    [Fact]
    public void A_flight_load_empties_the_combo_and_the_next_reading_is_a_baseline()
    {
        var def = New();
        Tick(def, Open(4));
        def.OnSimContextReset();
        Assert.Empty(Combo(def).Items);
        Tick(def, Open(4));
        Assert.Equal(4, Combo(def).Selected);
        Assert.Empty(_speech.All);
    }

    // Review 2026-10-29 (panels minor 4), kept for the knob's clicks: disposing mid-way through a jump sends none of its clicks left,
    // which one burst would land as one click.
    [Fact]
    public void Disposing_during_a_jump_abandons_its_clicks()
    {
        var def = New();
        Tick(def, Open(6));
        Set(def, A350RunwayCondition.Key, 1);
        Assert.Single(_sent);
        def.Dispose();
        EndGaps();
        Assert.Single(_sent);
    }

    // ---- through the display monitor, from the saved read ----

    private DateTime _now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>The next ticks cannot read the engine and warning display: the monitor keeps the reading it had.</summary>
    private bool _ewdUnread;

    /// <summary>A monitor whose engine and warning display draws <paramref name="ewd"/> each tick (null: dark).</summary>
    private A350PfdMonitor Monitor(Func<A350DrawCapture?> ewd) => A350PfdMonitorTests.New(
        A350PfdMonitorTests.Screens(s => s != A350Screen.EngineWarning || _ewdUnread ? null
            : ewd() is { } drawn ? A350PfdMonitorTests.Lit(s, drawn) : A350PfdMonitorTests.DarkReading(s)),
        A350PfdMonitorTests.NoGauges, _ => true, _ => { }, () => _now);

    private static A350DrawCapture NoMenu() => A350Fixtures.OwnOf("v2_ewd_to_memo.json", A350Ewd.EngineWarningClass)!;

    // The whole path on the one capture there is: the pull, a tick's reading of the saved E/WD draw, the combo. A reading made
    // before the pull could have landed (the monitor's 600 ms) is no reading of its menu.
    [Fact]
    public async Task The_pull_is_followed_on_the_display_ticks_own_reading_of_the_EWD()
    {
        var def = New(readsTheMenu: false);
        var drawn = NoMenu();
        var monitor = Monitor(() => drawn);
        def.Pfd = monitor;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Empty(Combo(def).Items);

        Set(def, A350RunwayCondition.PullKey, 1);
        drawn = A350RunwayConditionMenuTests.Menu();   // the saved read: the menu open on DRY
        await monitor.TickAsync();                     // taken at the press: maybe before it landed
        def.FollowRunwayConditionMenu(_speech);
        Assert.Empty(Combo(def).Items);
        Assert.Empty(_speech.All);

        _now += A350PfdMonitor.PressSettle;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Equal(new[] { "Runway condition menu open: 6, dry" }, _speech.All);
        Assert.Equal(6, Combo(def).Selected);

        // A step, read back on the capture DERIVED from the saved read (the cyan moved to WET), then the push on one with no menu.
        EndGaps();
        Set(def, A350RunwayCondition.Key, 5);
        drawn = A350RunwayConditionMenuTests.Select(5);
        _now += A350PfdMonitor.PressSettle;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Equal(5, Combo(def).Selected);
        EndGaps();
        Set(def, A350RunwayCondition.PushKey, 1);
        drawn = NoMenu();
        _now += A350PfdMonitor.PressSettle;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Equal(new[] { Pull, TowardIce, Push }, _sent);
        Assert.Equal(new[] { "Runway condition menu open: 6, dry", "Runway condition 5, wet, good" }, _speech.All);
        Assert.Empty(Combo(def).Items);
    }

    [Fact]
    public async Task A_pull_with_the_EWD_dark_says_so_and_leaves_the_combo_empty()
    {
        var def = New(readsTheMenu: false);
        var monitor = Monitor(() => null);
        def.Pfd = monitor;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Set(def, A350RunwayCondition.PullKey, 1);
        _now += A350PfdMonitor.PressSettle;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Empty(_speech.All);   // one dark reading alone is not taken
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Equal(new[] { "Runway condition menu not readable: the E/WD is dark." }, _speech.All);
        Assert.Empty(Combo(def).Items);
    }

    // A tick that could not read the E/WD keeps the reading before it, and MainForm still hands the tick on: that reading,
    // followed again, is one reading and not a second that agrees. "Did not open" waits for a reading of its own.
    [Fact]
    public async Task A_tick_that_could_not_read_the_EWD_is_no_second_reading()
    {
        var def = New(readsTheMenu: false);
        var monitor = Monitor(NoMenu);
        def.Pfd = monitor;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);

        Set(def, A350RunwayCondition.PullKey, 1);   // and the menu does not open
        _now += A350PfdMonitor.PressSettle;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        _ewdUnread = true;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Empty(_speech.All);

        _ewdUnread = false;
        await monitor.TickAsync();
        def.FollowRunwayConditionMenu(_speech);
        Assert.Equal(new[] { "Runway condition menu did not open." }, _speech.All);
    }

    // ---- MainForm's wiring, as far as a test can reach it: no test can build MainForm, so the two places it wires the knob are
    // static helpers it calls (MainForm.A350EcamDrawn; MainForm.RunTimeComboPicked, in RunTimeComboTests) ----

    [Fact]
    public void The_ticks_EWD_hook_hands_the_readings_to_the_EWD_monitor_and_then_posts_the_knobs_follow()
    {
        var log = new List<string>();
        var posted = new List<Action>();
        bool current = true;
        var ewd = A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning);
        var sd = A350PfdMonitorTests.DarkReading(A350Screen.SystemDisplay);
        var hook = MainForm.A350EcamDrawn(
            (e, s) => log.Add(ReferenceEquals(e, ewd) && ReferenceEquals(s, sd) ? "observed" : "observed something else"),
            posted.Add, () => current, () => log.Add("followed"));

        hook(ewd, sd);
        Assert.Equal(new[] { "observed" }, log);   // the follow is posted to the UI thread, never run on the tick's pool thread
        Assert.Single(posted);
        posted[0]();
        Assert.Equal(new[] { "observed", "followed" }, log);

        // Posted while the A350 was the aircraft, run after it was switched away: nothing is followed.
        hook(ewd, sd);
        current = false;
        posted[1]();
        Assert.Equal(new[] { "observed", "followed", "observed" }, log);
    }

    [Fact]
    public void The_ticks_EWD_hook_posts_the_knobs_follow_when_the_EWD_monitor_throws()
    {
        var posted = new List<Action>();
        int followed = 0;
        var hook = MainForm.A350EcamDrawn((_, _) => throw new InvalidOperationException("E/WD"), posted.Add, () => true, () => followed++);
        Assert.Throws<InvalidOperationException>(() => hook(null, null));   // the monitor's own catch takes it, as before
        Assert.Single(posted);
        posted[0]();
        Assert.Equal(1, followed);
    }
}
