using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Operating the MFD: typing through the KCCU's key L:vars (INI_MCDU1_* captain, INI_MCDU2_* first officer;
// live 2026-10-27: one calculator write of 1 pressed INIT), and clicking through the Coherent mouse route into
// the view whose wasm-instrument names the MFD gauge (the view number and guid change per session).
public class A350MfdInputTests
{
    // The point is DECIMAL: live 2026-10-28, in the MFD's ZFW field, INI_MCDU1_DECIMAL typed "167." and
    // INI_MCDU1_DOT typed nothing, so no weight or CG with a point could be entered.
    [Fact]
    public void Typed_text_maps_to_kccu_keys()
    {
        Assert.Equal(new[] { "V", "C", "B", "I", "SLASH", "1", "2", "DECIMAL", "5", "SPACE", "PLUS", "MINUS", "PLUS" },
            A350Kccu.KeysFor("vcbi/12.5 -+"));
        Assert.Null(A350Kccu.KeysFor("VC#BI"));   // no key for '#'
    }

    // Plan 09 Task 5 (live 2026-11-03, PERF APPR's OAT): MINUS alone types nothing, first, twice or after a wait ("8", "9"); PLUS then
    // MINUS types the minus ("-7"): the KCCU's minus turns a sign PLUS has begun.
    [Fact]
    public void A_minus_is_typed_as_plus_then_minus() =>
        Assert.Equal(new[] { "PLUS", "MINUS", "7" }, A350Kccu.KeysFor("-7"));

    [Fact]
    public void A_key_is_its_sides_lvar()
    {
        Assert.Equal("INI_MCDU1_ENTER", A350Kccu.LVar(0, "ENTER"));
        Assert.Equal("INI_MCDU2_INIT", A350Kccu.LVar(1, "INIT"));
    }

    // Review 2026-10-29 (critical): the window pressed keys through SetLVar, whose calculator write is the same text for
    // a repeated key, and the MobiFlight channel drops a command identical to the one before it [VAR-4]: "330" typed
    // "30", "WMKK" typed "WMK". A press is one RPN string handed to the definition's Send, which makes each one unique.
    [Fact]
    public async Task A_repeated_key_is_pressed_again_through_the_definitions_sender()
    {
        var sent = new List<string>();
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition
        {
            Send = (_, rpn) => { lock (sent) if (!rpn.Contains("KCCU_KEY", StringComparison.Ordinal)) sent.Add(rpn); },
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
        };
        var input = def.NewMfdInput(null!, (_, _) => Task.CompletedTask);
        Assert.True(await input.TypeAsync(0, "330"));
        input.Press(1, "ENTER");
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_3)", "1 (>L:INI_MCDU1_3)", "1 (>L:INI_MCDU1_0)", "1 (>L:INI_MCDU2_ENTER)" }, sent);
    }

    /// <summary>An input whose sends, waits and clicks are recorded in order; the click waits on <paramref name="click"/>
    /// when given.</summary>
    private static (A350MfdInput Input, List<string> Log) Recorded(TaskCompletionSource<bool>? click = null)
    {
        var log = new List<string>();
        var input = new A350MfdInput(rpn => { lock (log) log.Add("send " + rpn); },
            (ms, _) => { lock (log) log.Add("wait " + ms); return Task.CompletedTask; },
            (side, x, y, _) => { lock (log) log.Add($"click {side} {x} {y}"); return click?.Task ?? Task.FromResult(true); });
        return (input, log);
    }

    // Review 2026-10-29: [A350-3] the MFD key is one the aircraft does not reset (1, a hold of about 180 ms, then 0), and
    // it was only ever written 1. The click's release goes out 120 ms after ClickJs returns, and typing started at once,
    // so the first key could reach the field focused before. A line's action moves the cursor, lets the key go, clicks,
    // waits for the click to land, then types and presses ENTER.
    [Fact]
    public async Task An_action_lets_the_mfd_key_go_and_types_after_the_click_lands()
    {
        var (input, log) = Recorded();
        Assert.Equal(MfdAction.Done, await input.ActAsync(1, 583.5f, 442f, "FL"));
        Assert.Equal(new[]
        {
            "send 1 (>L:INI_MCDU2_MFD)", "wait 180", "send 0 (>L:INI_MCDU2_MFD)", "wait 50", "click 1 583.5 442", "wait 250",
            "send 1 (>L:INI_MCDU2_F)", "wait 150", "send 1 (>L:INI_MCDU2_L)", "wait 150", "send 1 (>L:INI_MCDU2_ENTER)",
        }, log);
    }

    // Review 2026-10-30: the ND key pressed with Press sends a single 1 the aircraft never resets, so the next
    // press had no rising edge and the cursor stayed where it was. The ND and MFD keys move the cursor the same way: held
    // about 180 ms, then let go [A350-3].
    [Theory]
    [InlineData("ND", 0, "INI_MCDU1_ND")]
    [InlineData("MFD", 1, "INI_MCDU2_MFD")]
    public async Task The_cursor_keys_are_held_and_let_go(string screen, int side, string lvar)
    {
        var (input, log) = Recorded();
        await input.MoveCursorAsync(side, screen);
        Assert.Equal(new[] { $"send 1 (>L:{lvar})", "wait 180", $"send 0 (>L:{lvar})", "wait 50" }, log);
        await Assert.ThrowsAsync<ArgumentException>(() => input.MoveCursorAsync(side, "INIT"));
    }

    // Live 2026-11-16 (OMDB, GPS jamming on, a queue of FMS messages): after the CLR key cleared a message INI_MCDU1_CLR stayed 1
    // while every other KCCU key was back at 0, and each further 1 cleared nothing (the window said "Info cleared" as the message
    // stayed); a 0 before the 1 cleared one message every time. CLR is a key the aircraft does not reset, so a press holds it
    // and lets it go [A350-3], as the cursor keys are; every other key stays one write of 1.
    [Theory]
    [InlineData("CLR", 0, "INI_MCDU1_CLR")]
    [InlineData("MAILBOX", 1, "INI_MCDU2_MAILBOX")]
    [InlineData("ND", 0, "INI_MCDU1_ND")]
    public void A_key_the_aircraft_does_not_reset_is_held_and_let_go(string key, int side, string lvar)
    {
        var (input, log) = Recorded();
        input.Press(side, key);
        Assert.Equal(new[] { $"send 1 (>L:{lvar})", "wait 180", $"send 0 (>L:{lvar})" }, log);
    }

    [Fact]
    public void A_key_the_aircraft_resets_is_one_write_of_1()
    {
        var (input, log) = Recorded();
        input.Press(0, "ENTER");
        Assert.Equal(new[] { "send 1 (>L:INI_MCDU1_ENTER)" }, log);
    }

    [Fact]
    public async Task An_action_with_nothing_typed_only_clicks()
    {
        var (input, log) = Recorded();
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 10, 20, null));
        Assert.Equal("click 0 10 20", log[^2]);
        Assert.DoesNotContain(log, l => l.Contains("ENTER"));
    }

    // Review 2026-10-29: a second Enter during the first action's 1-2 s ran a second click and typing among the first
    // one's keys ("VVCCBBII").
    [Fact]
    public async Task A_second_action_while_one_runs_is_busy_and_sends_nothing()
    {
        var click = new TaskCompletionSource<bool>();
        var (input, log) = Recorded(click);
        var first = input.ActAsync(0, 10, 20, "VCBI");
        Assert.True(input.Busy);
        int before = log.Count;
        Assert.Equal(MfdAction.Busy, await input.ActAsync(0, 30, 40, "WMKK"));
        Assert.Equal(before, log.Count);
        click.SetResult(true);
        Assert.Equal(MfdAction.Done, await first);
        Assert.False(input.Busy);
    }

    [Fact]
    public async Task A_text_with_no_key_is_refused_before_anything_is_clicked()
    {
        var (input, log) = Recorded();
        Assert.Equal(MfdAction.NoKey, await input.ActAsync(0, 10, 20, "VC#BI"));
        Assert.Empty(log);
    }

    [Fact]
    public async Task An_unreachable_mfd_types_nothing()
    {
        var log = new List<string>();
        var input = new A350MfdInput(rpn => log.Add("send " + rpn), (_, _) => Task.CompletedTask, (_, _, _, _) => Task.FromResult(false));
        Assert.Equal(MfdAction.Unreachable, await input.ActAsync(0, 10, 20, "VCBI"));
        Assert.DoesNotContain(log, l => l.Contains("INI_MCDU1_V") || l.Contains("ENTER"));
    }

    // Plan v2-03 Task 5: a click is a point in the MFD's own coordinates, sent to the view of the unit that shows the MFD at the
    // display's own point plus its origin. The views are resolved by guid
    // order (A350UnitViews); the reading says where the MFD is.

    /// <summary>Six unit views whose guids run from <paramref name="first"/> in panel.cfg order (the crash reporter's guid skipped).</summary>
    private static IReadOnlyDictionary<A350Unit, A350UnitView> SixViews(int first) => new Dictionary<A350Unit, A350UnitView>
    {
        [A350Unit.InnerLeft] = new(A350Unit.InnerLeft, "VCockpit40 - WasmInstrument", first, 1644, 1024),
        [A350Unit.InnerRight] = new(A350Unit.InnerRight, "VCockpit41 - WasmInstrument", first + 1, 1644, 1024),
        [A350Unit.CenterUpper] = new(A350Unit.CenterUpper, "VCockpit42 - WasmInstrument - crashReportA380", first + 2, 1644, 1024),
        [A350Unit.CenterLower] = new(A350Unit.CenterLower, "VCockpit43 - WasmInstrument", first + 4, 1638, 1024),
        [A350Unit.OuterLeft] = new(A350Unit.OuterLeft, "VCockpit44 - WasmInstrument", first + 5, 1644, 1024),
        [A350Unit.OuterRight] = new(A350Unit.OuterRight, "VCockpit45 - WasmInstrument", first + 6, 1644, 1024),
    };

    /// <summary>An input on fakes: the screen's readings answered in turn (the last one again once they run out), the views, the
    /// view's answer to a click and the side's mouse switch, everything recorded in order.</summary>
    private sealed class Rig
    {
        public readonly List<string> Log = new();
        public readonly Queue<A350ScreenReading?> Readings = new();
        private A350ScreenReading? _last;
        public Func<IReadOnlyDictionary<A350Unit, A350UnitView>?> Views = () => SixViews(145);
        public Func<A350UnitView, string> Answer = _ => "ok";
        public bool? MouseOn = true;
        public int ViewsAsked;

        public Rig(params A350ScreenReading?[] readings)
        {
            foreach (var r in readings) Readings.Enqueue(r);
        }

        public A350MfdInput Input() => new(rpn => Log.Add("send " + rpn), (ms, _) => { Log.Add("wait " + ms); return Task.CompletedTask; },
            screen =>
            {
                Log.Add("read " + screen);
                if (Readings.Count > 0) _last = Readings.Dequeue();
                return Task.FromResult(_last);
            },
            (view, x, y) =>
            {
                Log.Add(FormattableString.Invariant($"click {view.Unit} {view.Guid} {x} {y}"));
                return Task.FromResult(Answer(view));
            },
            _ =>
            {
                ViewsAsked++;
                return Task.FromResult(Views());
            },
            (side, _) =>
            {
                Log.Add("mouse " + side);
                return Task.FromResult(MouseOn);
            });

        public IEnumerable<string> Clicks => Log.Where(l => l.StartsWith("click", StringComparison.Ordinal));
    }

    /// <summary>The side's MFD of a 2.0.0 capture shown on another unit and half, at that half's measured origin.</summary>
    private static A350ScreenReading ShownOn(A350Unit unit, A350Half half, int side = 0)
    {
        var home = A350MfdFixtures.Reading("v2_mfd_active_fpln", side);
        var shown = home.Shown! with { Unit = unit, Half = half, OriginX = half == A350Half.Left ? -9 : 841 };
        return home with { Shown = shown, Said = A350UnitTables.Elsewhere(home.Screen, unit) };
    }

    // The measured clicks: the captain's header ACTIVE at own (116, 86) landed at view (107, 86) of the center lower unit, the first
    // officer's POSITION at own (308, 86) at view (1149, 86): each display's own origin (-9 and 841), never a constant per side.
    [Fact]
    public async Task A_click_goes_to_the_unit_showing_the_mfd()
    {
        var captain = new Rig(A350MfdFixtures.Reading("v2_mfd_active_fpln", 0));
        Assert.Equal(MfdAction.Done, await captain.Input().ActAsync(0, 116, 86, null));
        Assert.Equal(new[] { "click CenterLower 149 107 86" }, captain.Clicks);

        var firstOfficer = new Rig(A350MfdFixtures.Reading("v2_mfd_active_fpln", 1));
        Assert.Equal(MfdAction.Done, await firstOfficer.Input().ActAsync(1, 308, 86, null));
        Assert.Equal(new[] { "click CenterLower 149 1149 86" }, firstOfficer.Clicks);
        Assert.Contains("read FirstOfficerMfd", firstOfficer.Log);
        Assert.Contains("send 1 (>L:INI_MCDU2_MFD)", firstOfficer.Log);
    }

    // Measured: the captain's OIS ON CENTER shows the captain's MFD on the captain's outer unit, right half; its header DATA at own
    // (692, 86) landed at view (1533, 86) of that unit.
    [Fact]
    public async Task A_moved_mfd_is_clicked_where_it_is()
    {
        var rig = new Rig(ShownOn(A350Unit.OuterLeft, A350Half.Right));
        Assert.Equal(MfdAction.Done, await rig.Input().ActAsync(0, 692, 86, null));
        Assert.Equal(new[] { "click OuterLeft 150 1533 86" }, rig.Clicks);
    }

    // A reconfiguration between the read and the click: the click goes where a reading still shows the MFD only once two readings
    // agree on it; a third place in a row is no place to click, and the pilot hears why.
    [Fact]
    public async Task A_display_that_moved_since_the_read_is_read_again()
    {
        var home = A350MfdFixtures.Reading("v2_mfd_active_fpln", 0);
        var moved = ShownOn(A350Unit.OuterLeft, A350Half.Right);
        var rig = new Rig(home, moved, moved);
        Assert.Equal(MfdAction.Done, await rig.Input().ActAsync(0, 692, 86, null));
        Assert.Equal(3, rig.Log.Count(l => l == "read CaptainMfd"));
        Assert.Equal(new[] { "click OuterLeft 150 1533 86" }, rig.Clicks);

        var restless = new Rig(home, moved, ShownOn(A350Unit.OuterRight, A350Half.Left));
        var input = restless.Input();
        Assert.Equal(MfdAction.NotShown, await input.ActAsync(0, 692, 86, "350"));
        Assert.Empty(restless.Clicks);
        Assert.DoesNotContain(restless.Log, l => l.Contains("INI_MCDU1_3", StringComparison.Ordinal));
        Assert.Equal("The MFD moved to another screen: nothing was pressed. Try again.", input.LastRefusal);
    }

    // Nothing is pressed on a dark MFD, not even the cursor key: the refusal is said.
    [Fact]
    public async Task A_dark_mfd_takes_no_click_and_says_so()
    {
        var rig = new Rig(A350MfdFixtures.Reading("v2_mfd_dark", 0));
        var input = rig.Input();
        Assert.Equal(MfdAction.Dark, await input.ActAsync(0, 116, 86, "350"));
        Assert.Equal(new[] { "read CaptainMfd" }, rig.Log);
        Assert.Equal("The MFD is dark.", input.LastRefusal);
    }

    // A failed unit: the service reads it dark (Off and Failed alike), so the press is refused in words and nothing is sent.
    [Fact]
    public async Task A_failed_unit_takes_no_mfd_press_and_says_so()
    {
        var rig = new Rig(new A350ScreenReading(A350Screen.FirstOfficerMfd, null, A350UnitState.Failed, true, null));
        var input = rig.Input();
        Assert.Equal(MfdAction.Dark, await input.ActAsync(1, 308, 86, "350"));
        Assert.Equal(new[] { "read FirstOfficerMfd" }, rig.Log);
        Assert.Equal("The MFD is dark.", input.LastRefusal);
    }

    [Fact]
    public async Task An_mfd_on_no_screen_takes_no_click_and_says_so()
    {
        var rig = new Rig(new A350ScreenReading(A350Screen.CaptainMfd, null, A350UnitState.On, false, A350ScreenReading.NotShown));
        var input = rig.Input();
        Assert.Equal(MfdAction.NotShown, await input.ActAsync(0, 116, 86, "350"));
        Assert.Equal(new[] { "read CaptainMfd" }, rig.Log);
        Assert.Equal("The MFD is not shown on any screen.", input.LastRefusal);

        // A unit still starting shows no MFD: its own words are said.
        var starting = new Rig(new A350ScreenReading(A350Screen.CaptainMfd, null, A350UnitState.Starting, false, "AUTO SAVE IN PROGRESS"));
        var startingInput = starting.Input();
        Assert.Equal(MfdAction.NotShown, await startingInput.ActAsync(0, 116, 86, null));
        Assert.Empty(starting.Clicks);
        Assert.Equal("AUTO SAVE IN PROGRESS", startingInput.LastRefusal);

        // No reading at all (the reader not running): nothing is pressed either.
        var unread = new Rig((A350ScreenReading?)null);
        var unreadInput = unread.Input();
        Assert.Equal(MfdAction.NotShown, await unreadInput.ActAsync(0, 116, 86, null));
        Assert.Equal(new[] { "read CaptainMfd" }, unread.Log);
        Assert.Equal(A350ScreenReading.Unreadable, unreadInput.LastRefusal);
    }

    // A reading caught between two frames (three of the six units, live 2026-12-25) refused the pilot's Enter: it is made once more, before
    // the cursor key and again before the click; a second failure refuses, nothing pressed.
    [Fact]
    public async Task A_reading_that_failed_is_made_once_more_before_a_press_is_refused()
    {
        var good = A350MfdFixtures.Reading("v2_mfd_active_fpln", 0);
        var failed = new A350ScreenReading(A350Screen.CaptainMfd, null, A350UnitState.Unknown, false, A350ScreenReading.Unreadable);
        var rig = new Rig(failed, good, failed, good);
        Assert.Equal(MfdAction.Done, await rig.Input().ActAsync(0, 116, 86, null));
        Assert.Single(rig.Clicks);
        Assert.Equal(4, rig.Log.Count(l => l == "read CaptainMfd"));

        var gone = new Rig(failed);
        var input = gone.Input();
        Assert.Equal(MfdAction.NotShown, await input.ActAsync(0, 116, 86, null));
        Assert.Equal(new[] { "read CaptainMfd", "read CaptainMfd" }, gone.Log);
        Assert.Equal(A350ScreenReading.Unreadable, input.LastRefusal);
    }

    // The sim rebuilt a view: the click answers 'moved' and nothing was clicked; the views are resolved again, once, and the click
    // goes to the new guid.
    [Fact]
    public async Task A_moved_guid_resolves_the_views_again()
    {
        var rig = new Rig(A350MfdFixtures.Reading("v2_mfd_active_fpln", 0));
        int resolved = 0;
        rig.Views = () => SixViews(resolved++ == 0 ? 145 : 160);
        rig.Answer = view => view.Guid == 149 ? "moved" : "ok";
        var input = rig.Input();
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 116, 86, null));
        Assert.Equal(new[] { "click CenterLower 149 107 86", "click CenterLower 164 107 86" }, rig.Clicks);
        Assert.Equal(2, rig.ViewsAsked);
        // Resolved once more, the views are kept for the next click.
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 116, 86, null));
        Assert.Equal(2, rig.ViewsAsked);
    }

    // Not six views, or a failed cross-check: nothing is clicked or typed, and the pilot hears why.
    [Fact]
    public async Task Unresolved_views_take_no_click_and_say_so()
    {
        var rig = new Rig(A350MfdFixtures.Reading("v2_mfd_active_fpln", 0)) { Views = () => null };
        var input = rig.Input();
        Assert.Equal(MfdAction.Unreachable, await input.ActAsync(0, 116, 86, "350"));
        Assert.Empty(rig.Clicks);
        Assert.DoesNotContain(rig.Log, l => l.Contains("INI_MCDU1_3", StringComparison.Ordinal) || l.Contains("ENTER", StringComparison.Ordinal));
        Assert.Equal("The A350's screens could not be reached for a click.", input.LastRefusal);
    }

    // A typed entry while the side's mouse switch cannot be read: the text would land in a box that kept the focus, so nothing is
    // clicked or typed, and no ESC goes out (it would close an open list).
    [Fact]
    public async Task An_unread_mouse_switch_holds_the_click()
    {
        var rig = new Rig(A350MfdFixtures.Reading("v2_mfd_active_fpln", 0)) { MouseOn = null };
        var input = rig.Input();
        Assert.Equal(MfdAction.MouseOff, await input.ActAsync(0, 116, 86, "350"));
        Assert.Empty(rig.Clicks);
        Assert.DoesNotContain(rig.Log, l => l.Contains("ESC", StringComparison.Ordinal) || l.Contains("INI_MCDU1_3", StringComparison.Ordinal));
        Assert.Equal(A350MfdInput.MouseUnreadSaid, input.LastRefusal);
        Assert.False(input.Busy);
    }

    // A click that went through leaves no refusal from an earlier one.
    [Fact]
    public async Task A_click_that_lands_clears_the_last_refusal()
    {
        var rig = new Rig(A350MfdFixtures.Reading("v2_mfd_dark", 0), A350MfdFixtures.Reading("v2_mfd_active_fpln", 0));
        var input = rig.Input();
        Assert.Equal(MfdAction.Dark, await input.ActAsync(0, 116, 86, null));
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 116, 86, null));
        Assert.Null(input.LastRefusal);
    }

    // C6, then final review M1: the ND's click is the unit click itself (A350UnitClick.ClickJs, a view point and no side offset); the MFD
    // input's forwarding shim, kept until the ND moved to the unit views, is gone.
    [Fact]
    public void The_nds_click_is_the_unit_click()
    {
        string Source(string file) => File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft", "A350", "Display", file));
        Assert.Contains("A350UnitClick.ClickJs(view.Guid, x, y)", Source("A350NdInput.cs"));
        Assert.DoesNotContain("string ClickJs(", Source("A350MfdInput.cs"));
        Assert.Contains("216.5", A350UnitClick.ClickJs(30, 216.5f, 247.25f));
    }

    [Fact]
    public void Every_alt_letter_page_key_is_a_kccu_key()
    {
        Assert.All(MSFSBlindAssist.Forms.A350.A350MfdWindow.ArrowKeys.Values, k => Assert.Contains(k, A350Kccu.FunctionKeys));
        Assert.All(MSFSBlindAssist.Forms.A350.A350MfdWindow.PageKeys.Values, k => Assert.Contains(k, A350Kccu.FunctionKeys));
        Assert.All(MSFSBlindAssist.Forms.A350.A350MfdWindow.ShiftPageKeys.Values, k => Assert.Contains(k, A350Kccu.FunctionKeys));
        // And every one is a key of the cockpit's own KCCU [A350-28]: never a variable the cockpit has no key for (2026-11-27).
        Assert.All(MSFSBlindAssist.Forms.A350.A350MfdWindow.PageKeys.Values, k => Assert.Contains(k, A350Kccu.CockpitKeys));
        Assert.All(MSFSBlindAssist.Forms.A350.A350MfdWindow.PageKeys.Values, k => Assert.DoesNotContain(k, A350Kccu.LeftoverKeys));
        Assert.Equal("INIT", MSFSBlindAssist.Forms.A350.A350MfdWindow.PageKeys[System.Windows.Forms.Keys.I]);   // A380 letters
        Assert.Equal("FPLAN", MSFSBlindAssist.Forms.A350.A350MfdWindow.PageKeys[System.Windows.Forms.Keys.F]);
    }

    // The aircraft's function key variables are the cockpit's own keys (its behavior file) and seven it has no key for. DIR_TO is
    // the cockpit's key for DIRECT TO; DIR, a second variable for that page, is a leftover.
    [Fact]
    public void The_function_keys_are_the_cockpit_s_and_the_leftovers()
    {
        Assert.Empty(A350Kccu.CockpitKeys.Intersect(A350Kccu.LeftoverKeys));
        Assert.Equal(A350Kccu.FunctionKeys.OrderBy(k => k, StringComparer.Ordinal),
            A350Kccu.CockpitKeys.Concat(A350Kccu.LeftoverKeys).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(new[] { "AIRPORT", "DATA", "DIR", "FUEL", "MENU", "PROG", "REF" }, A350Kccu.LeftoverKeys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Contains("DIR_TO", A350Kccu.CockpitKeys);
    }

    // Plan 25: Alt+S is the scratchpad, as in the A380's MFD window; the OIS key moves to Alt+W.
    [Fact]
    public void Alt_s_is_the_scratchpad_and_the_ois_is_alt_w()
    {
        Assert.DoesNotContain(System.Windows.Forms.Keys.S, MSFSBlindAssist.Forms.A350.A350MfdWindow.PageKeys.Keys);
        Assert.Equal("OIS", MSFSBlindAssist.Forms.A350.A350MfdWindow.PageKeys[System.Windows.Forms.Keys.W]);
    }

    // Plan 25 Task 4: a click selects a box's whole entry and a BACKSPACE empties it; ESC lets go of the box [A350-18] and leaves it empty
    // (live 2026-12-25: a radial, a radius, a course; a hand-tuned VOR went back to the FMS). The word CLR, typed until then, was a
    // waypoint's name to FIX INFO's REF IDENT.
    [Fact]
    public async Task A_field_is_cleared_with_a_backspace_and_let_go()
    {
        var (input, log) = Recorded();
        Assert.Equal(MfdAction.Done, await input.ClearAsync(0, 300, 200));
        Assert.Equal(new[]
        {
            "send 1 (>L:INI_MCDU1_MFD)", "wait 180", "send 0 (>L:INI_MCDU1_MFD)", "wait 50", "click 0 300 200", "wait 250",
            "send 1 (>L:INI_MCDU1_BACKSPACE)", "wait 150", "send 1 (>L:INI_MCDU1_ESC)",
        }, log);
    }

    [Fact]
    public async Task A_clear_while_an_action_runs_is_busy_and_sends_nothing()
    {
        var click = new TaskCompletionSource<bool>();
        var (input, log) = Recorded(click);
        var first = input.ActAsync(0, 10, 20, "VCBI");
        int before = log.Count;
        Assert.Equal(MfdAction.Busy, await input.ClearAsync(0, 300, 200));
        Assert.Equal(before, log.Count);
        click.SetResult(true);
        Assert.Equal(MfdAction.Done, await first);
    }

    [Fact]
    public async Task A_clear_that_cannot_reach_the_mfd_sends_no_clr()
    {
        var log = new List<string>();
        var input = new A350MfdInput(rpn => log.Add("send " + rpn), (_, _) => Task.CompletedTask, (_, _, _, _) => Task.FromResult(false));
        Assert.Equal(MfdAction.Unreachable, await input.ClearAsync(0, 300, 200));
        Assert.DoesNotContain(log, l => l.Contains("_C)") || l.Contains("ENTER"));
    }

    /// <summary>An input whose aircraft takes a key after <paramref name="asks"/> asks (0: never; null: it cannot be told).</summary>
    private static (A350MfdInput Input, List<string> Log) Asking(int? asks)
    {
        var log = new List<string>();
        var asked = new Dictionary<string, int>();
        return (new A350MfdInput(rpn => log.Add("send " + rpn), (ms, _) => { log.Add("wait " + ms); return Task.CompletedTask; },
            (_, _, _, _) => Task.FromResult(true), taken: (_, key, _) =>
            {
                log.Add("ask " + key);
                asked[key] = asked.GetValueOrDefault(key) + 1;
                bool? taken = asks == null ? null : asks > 0 && asked[key] >= asks;
                if (taken == true) asked[key] = 0;
                return Task.FromResult(taken);
            }), log);
    }

    // [A350-67], live 2026-12-25 at OMDB, 10 frames a second: "GATE A6" became the note "GATE", and G, A, 6 and ENTER written in one update
    // left the box empty: the aircraft takes the keys of one update in its own order, ENTER before the letters.
    [Fact]
    public async Task Each_key_waits_until_the_aircraft_has_taken_the_one_before()
    {
        var (input, log) = Asking(3);
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 10, 20, "A6"));
        var keys = log.Where(l => l.StartsWith("ask", StringComparison.Ordinal) || l.Contains("MCDU1_A)", StringComparison.Ordinal)
            || l.Contains("MCDU1_6)", StringComparison.Ordinal) || l.Contains("ENTER", StringComparison.Ordinal));
        Assert.Equal(new[] { "send 1 (>L:INI_MCDU1_A)", "ask A", "ask A", "ask A", "send 1 (>L:INI_MCDU1_6)", "ask 6", "ask 6", "ask 6",
            "send 1 (>L:INI_MCDU1_ENTER)" }, keys);
    }

    [Fact]
    public async Task A_key_never_taken_ends_the_entry_with_no_enter_and_says_so()
    {
        var (input, log) = Asking(0);
        Assert.Equal(MfdAction.Unreachable, await input.ActAsync(0, 10, 20, "A6"));
        Assert.Equal(A350MfdInput.KeysNotTakenSaid, input.LastRefusal);
        Assert.DoesNotContain(log, l => l.Contains("ENTER", StringComparison.Ordinal) || l.Contains("MCDU1_6)", StringComparison.Ordinal));
        Assert.False(input.Busy);
    }

    // Second review 2026-12-26: one ask with no answer sent the rest of the text at the fixed pace, ENTER too, into a simulator standing
    // still. Once an ask was answered, it is asked again.
    [Fact]
    public async Task An_ask_unanswered_in_the_middle_of_a_text_is_asked_again()
    {
        var log = new List<string>();
        int sixes = 0;
        var input = new A350MfdInput(rpn => log.Add("send " + rpn), (_, _) => Task.CompletedTask, (_, _, _, _) => Task.FromResult(true),
            taken: (_, key, _) => { log.Add("ask " + key); return Task.FromResult<bool?>(key == "6" && sixes++ < 3 ? null : true); });
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 10, 20, "A6"));
        Assert.Equal(4, log.Count(l => l == "ask 6"));
        Assert.True(log.LastIndexOf("ask 6") < log.FindIndex(l => l.Contains("MCDU1_ENTER", StringComparison.Ordinal)));
    }

    // CLR stays at 1 until it is let go [A350-3]: asked for, it never looked taken, and the ENTER after it was not pressed (Clear BTV).
    [Fact]
    public async Task Clr_is_held_and_let_go_before_the_next_key()
    {
        var (input, log) = Asking(1);
        Assert.True(await input.PressInTurnAsync(0, new[] { "CLR", "ENTER" }));
        Assert.Equal(new[] { "send 1 (>L:INI_MCDU1_CLR)", "wait 180", "send 0 (>L:INI_MCDU1_CLR)", "wait 150", "send 1 (>L:INI_MCDU1_ENTER)", "wait 40", "ask ENTER" }, log);
    }

    [Fact]
    public async Task Where_a_key_cannot_be_asked_for_the_keys_keep_their_pace()
    {
        var (input, log) = Asking(null);
        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 10, 20, "A6B"));
        Assert.Single(log, l => l.StartsWith("ask", StringComparison.Ordinal));
        Assert.Equal(3, log.Count(l => l == "wait 150"));
        Assert.Contains("send 1 (>L:INI_MCDU1_ENTER)", log);
    }

    // The notepad takes the word CLR for a note (live 2026-12-25).
    [Fact]
    public async Task The_notepad_is_emptied_by_a_backspace_for_each_character()
    {
        var (input, log) = Asking(1);
        Assert.Equal(MfdAction.Done, await input.ClearNoteAsync(0, 10, 20, 3));
        Assert.Equal(3, log.Count(l => l == "send 1 (>L:INI_MCDU1_BACKSPACE)"));
        Assert.Equal("send 1 (>L:INI_MCDU1_ENTER)", log.Last(l => l.StartsWith("send", StringComparison.Ordinal)));
    }

    // The key's state comes back with its ask's number: an answer that left before the copy (the last ask's) is not this one's.
    [Fact]
    public async Task A_key_state_read_before_its_copy_is_read_again()
    {
        var sent = new List<string>();
        var reads = new Queue<double?>(new double?[] { 0, 11, 10, 20 });
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition { Send = (_, rpn) => sent.Add(rpn), ReadFresh = (_, _, _) => Task.FromResult(reads.Dequeue()) };
        Assert.False(await def.KccuKeyTakenAsync(null!, 0, "A"));   // 0 is no answer of ask 1; 11: ask 1, the key still at 1
        Assert.True(await def.KccuKeyTakenAsync(null!, 1, "ENTER"));   // 10 is ask 1's; 20: ask 2, back at 0
        Assert.Equal(new[] { "(L:INI_MCDU1_A, number) 0 != 10 + (>L:MSFSBA_A350_KCCU_KEY)", "(L:INI_MCDU2_ENTER, number) 0 != 20 + (>L:MSFSBA_A350_KCCU_KEY)" }, sent);
        Assert.True(def.GetVariables().ContainsKey(MSFSBlindAssist.Aircraft.IniBuildsA350Definition.KccuKeyVar));
    }

    // The copy lagged the reads by more than four frames, ask after ask: "not taking the RMP's keys" while the swap went through (live
    // 2026-12-26). An answer still on its way is waited for, up to about a second.
    [Fact]
    public async Task A_key_state_whose_copy_comes_late_is_waited_for()
    {
        int reads = 0;
        var waits = new List<int>();
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition { Send = (_, _) => { }, Delay = ms => { waits.Add(ms); return Task.CompletedTask; } };
        def.ReadFresh = (_, _, _) => Task.FromResult<double?>(++reads < 12 ? 0 : 10);
        Assert.True(await def.KccuKeyTakenAsync(null!, 0, "A"));
        Assert.Equal(12, reads);
        def.ReadFresh = (_, _, _) => Task.FromResult<double?>(0);
        waits.Clear();
        Assert.Null(await def.KccuKeyTakenAsync(null!, 0, "A"));   // never an answer: given up
        Assert.InRange(waits.Sum(), 800, 1200);
    }
}
