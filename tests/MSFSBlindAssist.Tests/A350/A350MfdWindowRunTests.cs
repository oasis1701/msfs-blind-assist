using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The MFD window's runs of several presses (review of PR 392): "Go to MFD page" and a long list's paging keep the side they began on,
/// stop at a click that was not made or once the window is closed, and nothing else of the window is pressed among their keys; nor
/// is anything while another window has the KCCU [A350-54].
/// </summary>
public class A350MfdWindowRunTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    internal sealed class Rig : IDisposable
    {
        public readonly A350MfdWindow Window;
        public readonly A350MfdInput Input;
        public readonly A350NdInput Nd;
        public readonly SpeechCapture Speech = new();
        public readonly List<string> Sent = new();
        public readonly List<(int Side, float X, float Y)> Clicks = new();
        public Func<int, A350DrawCapture?> Draw = side => A350MfdFixtures.Own("v2_mfd_active_init", side);

        /// <summary>Where the MFD is shown, away from its own unit.</summary>
        public string? Where;

        /// <summary>What happens at each wait of the window, by its number.</summary>
        public Action<int>? AtWait;
        public int Waits;

        /// <summary>A click at this point waits for ever.</summary>
        public (float X, float Y)? Stuck;

        public Rig()
        {
            var turn = new A350KccuTurn();
            Input = new A350MfdInput(Sent.Add, (_, _) => Task.CompletedTask, (side, x, y, _) =>
            {
                Clicks.Add((side, x, y));
                return Stuck == (x, y) ? new TaskCompletionSource<bool>().Task : Task.FromResult(true);
            }, null, turn);
            Nd = new A350NdInput(Sent.Add, null, turn);
            Window = new A350MfdWindow(side => Draw(side), side => Task.FromResult(Draw(side)), _ => false, Input, Speech, where: _ => Where)
            {
                Wait = _ => { AtWait?.Invoke(Waits++); return Task.CompletedTask; },
            };
        }

        public Task Run(string method, params object[] args) => (Task)typeof(A350MfdWindow).GetMethod(method, Hidden)!.Invoke(Window, args)!;

        public Task GoTo(string label) => Run("GoToAsync", A350MfdPages.All.Single(p => p.Label == label));

        public void Press(Keys keys)
        {
            Window.ActiveControl = Window.DisplayList;
            typeof(A350MfdWindow).GetMethod("ProcessCmdKey", Hidden)!.Invoke(Window, new object[] { new Message(), keys });
        }

        /// <summary>The list on a line Enter clicks.</summary>
        public async Task SelectPressable()
        {
            await Run("RefreshAsync", true);
            var listed = A350MfdWindow.PageLines(Draw(0), false).Listed;
            Window.DisplayList.SelectedIndex = listed.ToList().FindIndex(l => l.Kind == "button" && A350MfdWindow.Acts(l));
            Assert.True(Window.DisplayList.SelectedIndex >= 0, "the fixture shows a key to press");
        }

        /// <summary>The list on the page's first entry field.</summary>
        public async Task SelectField()
        {
            await Run("RefreshAsync", true);
            var listed = A350MfdWindow.PageLines(Draw(0), false).Listed;
            Window.DisplayList.SelectedIndex = listed.ToList().FindIndex(l => l.Kind == "field" && l.ListX == null && A350MfdWindow.Acts(l));
            Assert.True(Window.DisplayList.SelectedIndex >= 0, "the fixture shows a field");
        }

        /// <summary>Key presses but for the cursor key a click moves first.</summary>
        public int Pressed(string key) => Sent.Count(s => s == $"1 (>L:INI_MCDU1_{key})");

        public SideBox Side => new(Window.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Side"));
        public sealed record SideBox(ComboBox Box);

        public void Dispose() => Window.Dispose();
    }

    private const string Connect = "ATC COM: CONNECT";
    private static IEnumerable<(int, float, float)> ClicksOf(string label, int side) =>
        A350MfdPages.All.Single(p => p.Label == label).MenuClicks.Select(c => (side, (float)c.X, (float)c.Y));

    [Fact]
    public async Task Go_to_page_clicks_its_menus_in_turn()
    {
        using var rig = new Rig();
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0), rig.Clicks);
    }

    // Side was read again for every click, 700 ms apart: the rest of a run went to the other pilot's MFD.
    [Fact]
    public async Task Go_to_page_stays_on_the_side_it_began_on()
    {
        using var rig = new Rig();
        rig.AtWait = n => { if (n == 0) rig.Side.Box.SelectedIndex = 1; };
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0), rig.Clicks);
    }

    [Fact]
    public async Task Go_to_page_stops_once_the_window_is_closed()
    {
        var rig = new Rig();
        rig.AtWait = n => { if (n == 0) rig.Window.Dispose(); };
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0).Take(1), rig.Clicks);
    }

    // A click that comes back Busy was never made: the next one would land on the page, where no list is open.
    [Fact]
    public async Task Go_to_page_stops_and_says_so_at_a_click_that_was_not_made()
    {
        using var rig = new Rig { Stuck = (1, 2) };
        rig.AtWait = n => { if (n == 0) _ = rig.Input.ActAsync(0, 1, 2, null); };
        await rig.GoTo(Connect);
        Assert.Equal(ClicksOf(Connect, 0).Take(1).Append((0, 1f, 2f)), rig.Clicks);
        Assert.Equal("The MFD is still busy with the last entry; choose the page again", rig.Speech.Interrupts[^1]);
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Alt | Keys.E)]
    [InlineData(Keys.PageDown)]
    [InlineData(Keys.Control | Keys.Down)]
    public async Task Nothing_else_is_pressed_among_go_to_pages_clicks(Keys keys)
    {
        using var rig = new Rig();
        await rig.SelectPressable();
        bool pressed = false;
        rig.AtWait = _ =>
        {
            if (pressed || rig.Clicks.Count != 1) return;
            pressed = true;
            rig.Press(keys);
        };
        await rig.GoTo(Connect);
        Assert.True(pressed, "the run waits after its first click");
        Assert.Equal(ClicksOf(Connect, 0), rig.Clicks);
        Assert.Contains(A350MfdWindow.StillBusy, rig.Speech.Interrupts);
        Assert.Equal(0, rig.Pressed("PERF") + rig.Pressed("DOWN") + rig.Pressed("SCROLL_DOWN"));
    }

    /// <summary>A long list at its top until nine DOWNs have moved it to its end.</summary>
    private static Rig OnLongList()
    {
        var rig = new Rig();
        rig.Draw = _ => rig.Pressed("DOWN") >= 9 ? A350MfdListTests.LongList(427, 8) : A350MfdListTests.LongList(399);
        return rig;
    }

    [Fact]
    public async Task Page_down_pages_a_long_list_by_a_screen()
    {
        using var rig = OnLongList();
        await rig.Run("PageAsync", true);
        Assert.Equal(9, rig.Pressed("DOWN"));
    }

    // One page takes about six seconds with nothing said: a second Page Down ran a second paging from a half-moved list, and Enter
    // closed the list, the remaining keys going to the page.
    [Theory]
    [InlineData(Keys.PageDown)]
    [InlineData(Keys.PageUp)]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Alt | Keys.F)]
    [InlineData(Keys.Back)]
    public async Task A_key_pressed_while_a_list_pages_presses_nothing_and_says_so(Keys keys)
    {
        using var rig = OnLongList();
        await rig.Run("RefreshAsync", true);
        if (rig.Window.DisplayList.Items.Count > 0) rig.Window.DisplayList.SelectedIndex = 0;
        rig.AtWait = n => { if (n == 2) rig.Press(keys); };
        await rig.Run("PageAsync", true);
        Assert.Equal(9, rig.Pressed("DOWN"));
        Assert.Equal(0, rig.Pressed("UP") + rig.Pressed("FPLAN") + rig.Pressed("CLR"));
        Assert.Empty(rig.Clicks);
        Assert.Contains(rig.Speech.Interrupts, s => s == A350MfdWindow.StillBusy || s == "The MFD is still busy with the last entry; press the key again");
    }

    [Fact]
    public async Task Paging_stops_once_the_window_is_closed()
    {
        var rig = OnLongList();
        rig.AtWait = n => { if (n == 2) rig.Window.Dispose(); };
        await rig.Run("PageAsync", true);
        Assert.Equal(3, rig.Pressed("DOWN"));
    }

    // With no list open a page key is one press, as before: two in a row scroll twice.
    [Fact]
    public async Task With_no_list_open_each_page_key_scrolls_the_page()
    {
        using var rig = new Rig();
        var first = rig.Run("PageAsync", true);
        var second = rig.Run("PageAsync", true);
        await Task.WhenAll(first, second);
        Assert.Equal(2, rig.Pressed("SCROLL_DOWN"));
        Assert.Equal(new[] { "Next page", "Next page" }, rig.Speech.All.Where(s => s == "Next page"));
    }

    // DATA/AIRPORT, live 2026-12-25: a runway's page and RWY LIST's runways have one title, and the selection stayed on its row's number.
    [Fact]
    public async Task A_key_whose_rows_give_way_to_others_leaves_the_pilot_on_them_and_back()
    {
        using var rig = new Rig();
        string shown = "v2_mfd_data_airport_othh";
        rig.Draw = side => A350MfdFixtures.Own(shown, side);
        await rig.Run("RefreshAsync", true);
        string On() => rig.Window.DisplayList.SelectedItem!.ToString()!;
        async Task Press(string key, string next)
        {
            rig.Window.DisplayList.SelectedIndex = rig.Window.DisplayList.Items.Cast<object>().ToList().FindIndex(i => i.ToString()!.StartsWith(key, StringComparison.Ordinal));
            rig.AtWait = _ => shown = next;
            await rig.Run("ActivateAsync");
        }
        foreach (string runway in new[] { "34L ", "16R " })
        {
            await Press(runway, "v2_mfd_data_rwy_34l");
            Assert.StartsWith("RWY: 34L", On());
            await Press("RWY LIST", "v2_mfd_data_airport_othh");
            Assert.StartsWith(runway, On());
        }
    }

    // Live at Dubai, 2026-12-25: SURV's page came for one reading with nothing but CLEAR INFO and the scratchpad under its title.
    [Fact]
    public void A_page_drawn_a_reading_after_its_title_takes_the_pilot_to_its_first_line()
    {
        var page = A350MfdFixtures.Lines("v2_mfd_data_new_wpt", 0);
        int title = page.ToList().FindIndex(l => l.Kind == "title");
        var bare = page.Where((l, i) => i <= title || l.Kind == "scratchpad" || l.Spoken.StartsWith("CLEAR INFO", StringComparison.Ordinal)).ToList();
        Assert.Equal(title + 1, A350MfdPage.BodyCame(bare, page, title + 1));
        var message = bare.Select(l => l.Kind == "scratchpad" ? l with { Kind = "message", Spoken = "Scratchpad: TIME MARKER REACHED, white" } : l).ToList();
        Assert.NotEqual(bare, message);
        Assert.Equal(title + 1, A350MfdPage.BodyCame(message, page, title + 1));   // the FMS message in the scratchpad's row
        Assert.Null(A350MfdPage.BodyCame(bare, page, 2));                // the pilot has moved
        Assert.Null(A350MfdPage.BodyCame(bare, bare, title + 1));        // still bare
        Assert.Null(A350MfdPage.BodyCame(page, page, title + 1));        // any later reading
    }

    // Live at Dubai, 2026-12-25: EMERGENCY stands on an amber bar and was no title, so the page came without a word and the pilot stayed on EMER.
    [Fact]
    public void The_emergency_page_is_a_new_page()
    {
        var page = A350MfdFixtures.Lines("v2_mfd_atc_emer", 0);
        Assert.Equal("EMERGENCY", A350MfdPage.PageJustChanged(A350MfdFixtures.Lines("v2_mfd_data_new_wpt", 0), page));
        Assert.StartsWith("ADS-C EMERGENCY: ARMED", page[A350MfdPage.FirstBelowTitle(page)!.Value].Spoken);
    }

    // NEW WPT's form draws its STORE key where NEW WPT stood; a revision going into the plan moves nobody.
    [Theory]
    [InlineData("v2_mfd_data_stored_wpt_next", "NEW WPT", "v2_mfd_data_new_wpt", "WPT IDENT: none")]
    [InlineData("v2_mfd_data_new_wpt", "CANCEL", "v2_mfd_data_stored_wpt_next", "WPT IDENT: TST02")]
    [InlineData("v2_mfd_fpln_tmpy_below", "INSERT", "v2_mfd_active_fpln", null)]
    public void A_keys_rows_begin_at_the_first_that_changed(string shown, string key, string next, string? on)
    {
        var before = A350MfdFixtures.Lines(shown, 0);
        var now = A350MfdFixtures.Lines(next, 0);
        int at = before.ToList().FindIndex(l => l.Spoken.StartsWith(key, StringComparison.Ordinal));
        int? came = A350MfdPage.KeysRows(before, now, at, before[at], null);
        if (on == null) Assert.Null(came);
        else Assert.StartsWith(on, now[came!.Value].Spoken);
    }

    // CANCEL with no waypoint stored brings two rows alone, one of them NEW WPT (live 2026-12-25: the pilot was left on the scratchpad).
    [Fact]
    public void The_key_the_rows_were_left_by_takes_the_pilot_back()
    {
        MfdLine Row(string kind, string spoken, float y) => new(kind, spoken, 100, y);
        var add = Row("button", "NEW WPT button", 300);
        var form = new[] { Row("title", "DATA/WAYPOINT", 10), Row("field", "WPT IDENT: none, cyan", 100), Row("field", "LAT: none, cyan", 150), Row("button", "CANCEL button", 400) };
        var list = new[] { Row("title", "DATA/WAYPOINT", 10), Row("text", "NO PILOT STORED WPT", 120), add, Row("button", "CLEAR INFO button", 500) };
        Assert.Equal(2, A350MfdPage.KeysRows(form, list, 3, form[3], add));
        // Another key of that list, its own words changed: NEW WPT stood there all along and draws no one back (review, 2026-12-25).
        var one = new[] { list[0], add, Row("button", "DELETE button", 350) };
        var other = new[] { list[0], add, Row("text", "DELETE, grey", 350) };
        Assert.Null(A350MfdPage.KeysRows(one, other, 2, one[2], add));
    }

    // A clock above the new rows has run on meanwhile: it is not what the key brought.
    [Fact]
    public void A_clock_that_ran_on_is_not_what_a_key_brought()
    {
        MfdLine Row(string kind, string spoken, float y) => new(kind, spoken, 100, y);
        var before = new[] { Row("title", "POSITION/TIME", 10), Row("field", "UTC: 08:43:50", 100), Row("button", "MODIFY button", 200) };
        var now = new[] { Row("title", "POSITION/TIME", 10), Row("field", "UTC: 08:43:51", 100), Row("field", "H: 8", 220), Row("button", "CONFIRM button", 240) };
        Assert.Equal(2, A350MfdPage.KeysRows(before, now, 2, before[2], null));
    }

    // Live at Dubai, 2026-12-25: Page Down on the flight plan said "Next page" and brought one more waypoint. Now eight steps of the
    // wheel, and the selection on the first waypoint not on the page before.
    [Fact]
    public async Task On_a_flight_plan_a_page_key_brings_the_next_page()
    {
        using var rig = new Rig { Draw = side => A350MfdFixtures.Own("v2_mfd_active_fpln", side) };
        await rig.Run("RefreshAsync", true);
        bool followed = false;
        rig.AtWait = _ =>
        {
            followed |= rig.Window.RefreshesBySecond;
            if (rig.Pressed("SCROLL_DOWN") == 8) rig.Draw = side => A350MfdFixtures.Own("v2_mfd_fpln_arrival_rnp", side);
        };
        await rig.Run("PageAsync", true);
        Assert.False(followed, "the rows passing by would be read out");
        Assert.True(rig.Window.RefreshesBySecond);
        Assert.Equal(8, rig.Pressed("SCROLL_DOWN"));
        Assert.Equal("Next page", rig.Speech.All.Single(s => s.EndsWith("page", StringComparison.Ordinal)));
        var lines = A350MfdFixtures.Lines("v2_mfd_fpln_arrival_rnp", 0);
        string first = lines[A350MfdPage.FlightPlanRows(lines)[0]].Spoken.Split(' ')[0];
        Assert.StartsWith(first, rig.Window.DisplayList.SelectedItem!.ToString());
    }

    // D-ATIS/RECEIVED (live 2026-12-25): the KCCU's wheel does nothing there, its own page keys turn the message.
    [Fact]
    public async Task A_page_with_its_own_page_keys_is_turned_by_them()
    {
        using var rig = new Rig();
        rig.Draw = side => A350MfdFixtures.Own(rig.Clicks.Count == 0 ? "v2_mfd_atc_datis_two_pages" : "v2_mfd_atc_datis_second_page", side);
        await rig.Run("RefreshAsync", true);
        await rig.Run("PageAsync", true);
        Assert.Single(rig.Clicks);
        Assert.Equal(0, rig.Pressed("SCROLL_DOWN"));
        Assert.Single(rig.Speech.All, s => s == "Next page");
        Assert.StartsWith("COURSE HDG", rig.Window.DisplayList.SelectedItem!.ToString());
    }

    [Theory]
    [InlineData(true, "v2_mfd_atc_datis_second_page", "End of list")]
    [InlineData(false, "v2_mfd_atc_datis_two_pages", "Top of list")]
    public async Task A_page_its_own_keys_no_longer_turn_is_at_its_end(bool down, string fixture, string said)
    {
        using var rig = new Rig { Draw = side => A350MfdFixtures.Own(fixture, side) };
        await rig.Run("RefreshAsync", true);
        await rig.Run("PageAsync", down);
        Assert.Contains(said, rig.Speech.All);
        Assert.DoesNotContain(rig.Speech.All, s => s.EndsWith("page", StringComparison.Ordinal));
    }

    // Shown on another screen, the window's first line says so: it is no new row of the page.
    [Fact]
    public async Task The_line_saying_where_the_mfd_is_shown_is_no_new_page()
    {
        using var rig = new Rig { Where = "On the outer left screen.", Draw = side => A350MfdFixtures.Own("v2_mfd_atc_datis_second_page", side) };
        await rig.Run("RefreshAsync", true);
        await rig.Run("PageAsync", true);
        Assert.Contains("End of list", rig.Speech.All);
        Assert.DoesNotContain("Next page", rig.Speech.All);
    }

    [Theory]
    [InlineData(true, "End of list")]
    [InlineData(false, "Top of list")]
    public async Task At_the_flight_plans_end_the_page_key_says_so(bool down, string said)
    {
        using var rig = new Rig { Draw = side => A350MfdFixtures.Own("v2_mfd_active_fpln", side) };
        await rig.Run("RefreshAsync", true);
        await rig.Run("PageAsync", down);
        Assert.Contains(said, rig.Speech.Interrupts);
        Assert.DoesNotContain(rig.Speech.All, s => s.EndsWith("page", StringComparison.Ordinal));
    }

    // In flight the TO waypoint's distance and the times run on: at the plan's end that is no next page.
    [Theory]
    [InlineData(true, "End of list")]
    [InlineData(false, "Top of list")]
    public async Task A_distance_counting_down_at_the_flight_plans_end_is_no_page(bool down, string said)
    {
        int reads = 0;
        using var rig = new Rig();
        rig.Draw = side =>
        {
            var at = A350MfdFixtures.Own("v2_mfd_fpln_predictions", side);
            return reads < 1 ? at : at with { Texts = at.Texts.Select(t => t.Text == "00:03" ? t with { Text = "00:04" } : t).ToList() };
        };
        await rig.Run("RefreshAsync", true);
        rig.AtWait = _ => reads++;
        await rig.Run("PageAsync", down);
        Assert.Contains(said, rig.Speech.Interrupts);
        Assert.DoesNotContain(rig.Speech.All, s => s.EndsWith("page", StringComparison.Ordinal));
    }

    [Fact]
    public void Rows_are_the_same_by_their_names()
    {
        Assert.True(A350MfdPage.SameRows(new[] { "DB586   NABI3F 242° 4", "LOPAP, green" }, new[] { "DB586   NABI3F 242° 3", "LOPAP, green" }));
        Assert.False(A350MfdPage.SameRows(new[] { "DB586", "LOPAP" }, new[] { "LOPAP", "NABIX" }));
    }

    // The end of the live plan: MANUAL stays from the page before, the discontinuity under it is the first new row, never skipped.
    [Theory]
    [InlineData("OXAGO,LUBAK,BAYAN,EGNUG,MISOX,SIDMU,LOVAN,MUXED,MANUAL", "MANUAL,DISCONTINUITY,PASID,HH811,OTHH34L,GOLSI,END,OTHH,DISCONTINUITY", 1)]
    [InlineData("A,B,C,D,E,F,G,H,END", "D,E,F,G,H,END", 6)]
    [InlineData("A,B,C", "X,Y,Z", 0)]
    public void The_rows_kept_from_the_page_before_are_counted(string before, string now, int kept) =>
        Assert.Equal(kept, A350MfdPage.RowsKept(before.Split(',').Select(n => n + "  T 12, button").ToList(), now.Split(',')));

    [Fact]
    public async Task While_another_window_has_the_kccu_nothing_is_pressed_and_the_window_says_whose_it_is()
    {
        using var rig = new Rig();
        await rig.SelectPressable();
        const string held = "The ND window is still using the KCCU: try again when it is done";
        using (rig.Nd.Hold())
        {
            int said = 0;
            foreach (var act in new Func<Task>[]
            {
                () => rig.Run("ActivateAsync"), () => rig.Run("PageAsync", true), () => rig.GoTo(Connect), () => rig.GoTo("ACTIVE: PERF"),
                () => { rig.Press(Keys.Alt | Keys.F); return Task.CompletedTask; }, () => { rig.Press(Keys.Alt | Keys.N); return Task.CompletedTask; },
                () => { rig.Press(Keys.Control | Keys.Down); return Task.CompletedTask; }, () => { rig.Window.PressPage("PERF"); return Task.CompletedTask; },
                () => rig.Run("ClearKeyAsync", false),
            })
            {
                await act();
                Assert.Equal(++said, rig.Speech.Interrupts.Count(s => s == held));
            }
        }
        Assert.Empty(rig.Sent);
        Assert.Empty(rig.Clicks);
        Assert.DoesNotContain("Next page", rig.Speech.All);
    }

    // Flown 2026-12-23: at 17 fps the read 600 ms after an entry found the field half typed, and the list read "OAT: 2", then "+27".
    [Fact]
    public async Task An_entry_is_read_once_two_reads_agree_on_its_field_and_not_by_the_timer_before()
    {
        using var rig = new Rig();
        await rig.SelectField();
        var entering = typeof(A350MfdWindow).GetProperty("Entering", Hidden)!;
        var held = new List<bool>();
        rig.AtWait = _ => held.Add((bool)entering.GetValue(rig.Window)!);
        rig.Window.Controls.OfType<TextBox>().First(t => !t.ReadOnly).Text = "27";
        await rig.Run("ActivateAsync");
        Assert.Equal(new[] { true, true, true, true }, held);   // the field reads as before: four reads, for a slow FMS
        Assert.StartsWith("No change, ", rig.Speech.All[^1]);
        Assert.False((bool)entering.GetValue(rig.Window)!);
    }

    // Enter on another line while an entry's reads go on let the timer read the page half typed.
    [Fact]
    public async Task A_second_enter_during_an_entrys_reads_does_not_end_its_hold_on_the_timer()
    {
        using var rig = new Rig();
        await rig.SelectField();
        var entering = typeof(A350MfdWindow).GetProperty("Entering", Hidden)!;
        var held = new List<bool>();
        bool pressed = false;
        rig.AtWait = _ =>
        {
            held.Add((bool)entering.GetValue(rig.Window)!);
            if (pressed) return;
            pressed = true;
            var listed = A350MfdWindow.PageLines(rig.Draw(0), false).Listed.ToList();
            rig.Window.DisplayList.SelectedIndex = listed.FindIndex(l => l.Kind == "button" && A350MfdWindow.Acts(l));
            rig.Press(Keys.Enter);
        };
        rig.Window.Controls.OfType<TextBox>().First(t => !t.ReadOnly).Text = "27";
        await rig.Run("ActivateAsync");
        Assert.Equal(2, rig.Clicks.Count);
        Assert.All(held, Assert.True);
        Assert.False((bool)entering.GetValue(rig.Window)!);
    }
}
