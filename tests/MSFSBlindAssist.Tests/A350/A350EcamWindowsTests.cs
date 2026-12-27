using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 26 Task 5: the E/WD window (Alt+E) and the SD window (Alt+S), as the Fenix's: each display live, then the ECAM control
/// panel's keys that act on it (the Fenix: T.O CONFIG, CLR, RCL and EMER CANC on the E/WD; the page keys on the SD), every key of the
/// A350's three ECAM panels on one of the two. In the non-parallel collection of the reads that feed the symbols' shared unread count.</summary>
[Collection("A350SdSymbolsState")]
public class A350EcamWindowsTests
{
    [Fact]
    public void The_ewd_windows_keys()
    {
        Assert.Equal(new[]
        {
            "T.O CONFIG", "CLEAR left", "CLEAR right", "RCL LAST", "RCL ALL", "EMER CANC guard", "EMER CANC", "ABN PROC", "DEFRD PROC",
            "C/L left", "C/L right", "MORE", "DISPATCH", "Left wheel up", "Left wheel down", "Right wheel up", "Right wheel down",
        }, A350EwdWindow.Keys.Select(k => k.Label));
        Assert.Equal(new[]
        {
            "A350_ECAM_TO_CONFIG", "A350_ECAM_CLEAR_LEFT", "A350_ECAM_CLEAR_RIGHT", "A350_ECAM_RCL_LAST", "A350_ECAM_RCL_ALL",
            "A350_ECAM_EMER_CANCEL_GUARD", "A350_ECAM_EMER_CANCEL", "A350_ECAM_ABN", "A350_ECAM_DEFRD", "A350_ECAM_CHECKLIST_LEFT",
            "A350_ECAM_CHECKLIST_RIGHT", "A350_ECAM_MORE", "A350_ECAM_DISPCH", "A350_ECAM_SCROLL_L#INC", "A350_ECAM_SCROLL_L#DEC",
            "A350_ECAM_SCROLL_R#INC", "A350_ECAM_SCROLL_R#DEC",
        }, A350EwdWindow.Keys.Select(k => k.Row(0)));
        Assert.Equal(new[] { "EMER CANC guard" }, A350EwdWindow.Keys.Where(k => k.Toggle).Select(k => k.Label));
    }

    [Fact]
    public void The_sd_windows_keys()
    {
        Assert.Equal(new[]
        {
            "ENG", "APU", "BLEED", "COND", "PRESS", "DOOR", "EL/AC", "EL/DC", "FUEL", "WHEEL", "HYD", "F/CTL", "ALL", "STS", "VIDEO",
            "SD knob push", "SD knob up", "SD knob down",
        }, A350SdWindow.Keys.Select(k => k.Label));
        Assert.Equal(new[]
        {
            "A350_ECAM_ENG", "A350_ECAM_APU", "A350_ECAM_BLEED", "A350_ECAM_COND", "A350_ECAM_PRESS", "A350_ECAM_DOOR", "A350_ECAM_ELAC",
            "A350_ECAM_ELDC", "A350_ECAM_FUEL", "A350_ECAM_WHEEL", "A350_ECAM_HYD", "A350_ECAM_FCTL", "A350_ECAM_ALL", "A350_ECAM_STS",
            "A350_ECAM_VIDEO", "A350_ECAM_SD_KNOB_PUSH", "A350_ECAM_SD_KNOB#INC", "A350_ECAM_SD_KNOB#DEC",
        }, A350SdWindow.Keys.Select(k => k.Row(0)));
    }

    // Every row of the ECAM control panel, both pilots' keys included (on the one panel since 2026-12-21, [A350-44]), is on exactly one
    // of the two windows; but the panel's SD page selector, the page keys again as one combo, which the SD window gives as its buttons:
    // a combo would press a key at every page the reader arrows past (the Fenix SD window's reason).
    [Fact]
    public void Every_ecam_control_panel_row_is_on_one_of_the_two_windows()
    {
        var placement = A350PanelLayout.Place(A350ControlMap.Load());
        Assert.Equal(new[] { "ECAM Control Panel" }, placement.RowsByPanel.Keys.Where(p => p.Contains("ECAM", StringComparison.Ordinal)));
        var panel = placement.RowsByPanel["ECAM Control Panel"];
        Assert.Contains(panel, r => r.Name == "Captain ECAM clear");
        Assert.Contains(panel, r => r.Name == "First officer ECAM clear");
        var rows = panel.Select(r => r.Key).Where(r => r != IniBuildsA350Definition.SdPageKey).ToList();
        var onWindows = A350EwdWindow.Keys.Concat(A350SdWindow.Keys).Select(k => k.Row(0)).ToList();
        Assert.Equal(onWindows.Count, onWindows.Distinct().Count());
        Assert.Equal(rows.OrderBy(r => r, StringComparer.Ordinal), onWindows.OrderBy(r => r, StringComparer.Ordinal));
    }

    [Fact]
    public void Every_row_they_press_is_a_row_of_the_aircraft()
    {
        var rows = new IniBuildsA350Definition().GetVariables();
        Assert.All(A350EwdWindow.Keys.Concat(A350SdWindow.Keys), k => Assert.True(rows.ContainsKey(k.Row(0)), k.Row(0)));
    }

    [Fact]
    public void Alt_e_and_alt_s_open_them()
    {
        Assert.Equal("E/WD", A350Hotkeys.DisplayWindows[HotkeyAction.ReadDisplayUpperECAM]);
        Assert.Equal("SD", A350Hotkeys.DisplayWindows[HotkeyAction.ReadDisplayLowerECAM]);
    }

    private static IReadOnlyList<string> Lines(string text) =>
        text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();

    // Each reads the unit's draw as its reader makes it: the E/WD with the SD page the ECAM shows, the SD on that page.
    [Fact]
    public void They_read_the_unit_as_their_readers_do()
    {
        var cache = new Dictionary<string, double>(StringComparer.Ordinal) { [IniBuildsA350Definition.SdPageKey] = 3 };
        var def = new IniBuildsA350Definition { Cached = (_, key) => cache.TryGetValue(key, out var v) ? v : null };
        def.Attach(new SimConnect.SimConnectManager(IntPtr.Zero));
        var ctr = A350SdPageTests.Unit("eldc_apu");
        Assert.Equal(Lines(A350SdText.Build(ctr, 3)), def.SdFeed().Read(ctr, 0));
        Assert.Null(def.SdFeed().Unread!(ctr, 0));
        // The E/WD reads the unit's two displays on 2.0.0 (plan v2-05 Task 3).
        var unit = A350Fixtures.Capture("v2_ewd_gen1a_procedure.json");
        Assert.Equal(Lines(A350EwdText.Build(unit)), def.EwdFeed().Read(unit, 0));
        Assert.Null(def.EwdFeed().Unread!(unit, 0));
    }

    // Plan 26's review minor: the E/WD and SD windows parsed the draw twice a tick each (whether it is dark, then the reader). The
    // definition reads a draw once, whoever asks (both windows: plan v2-05 Task 9).
    [Fact]
    public void A_draw_is_read_once_whoever_reads_it()
    {
        var def = new IniBuildsA350Definition();
        def.Attach(new SimConnect.SimConnectManager(IntPtr.Zero));
        var unit = A350Fixtures.Capture("v2_ewd_to_memo.json");
        Assert.Same(def.EwdView(unit), def.EwdView(unit));
        Assert.NotSame(def.EwdView(unit), def.EwdView(A350Fixtures.Capture("v2_ewd_to_memo.json")));
    }

    private static A350ScreenReading Own(string file, A350Screen screen) =>
        A350PfdMonitorTests.Lit(screen, A350Fixtures.OwnOf(file, screen == A350Screen.EngineWarning ? "EWD" : "SD")!);

    // The E/WD window reads the monitor's latest readings of the unit's two screens (plan v2-05 Task 3), the same draw while they are the
    // same readings (a window tells the latest from a fresh draw by identity), none while one is unread.
    [Fact]
    public async Task The_ewd_window_reads_the_two_screens_latest_readings()
    {
        const string file = "v2_ewd_alerts_3.json";
        var ewd = Own(file, A350Screen.EngineWarning);
        var sd = Own(file, A350Screen.SystemDisplay);
        var def = await A350DarkTests.Fed(s => s == A350Screen.EngineWarning ? ewd : s == A350Screen.SystemDisplay ? sd : null, (_, _) => null);
        var feed = def.EwdFeed();
        var latest = feed.Latest(0);
        Assert.NotNull(latest);
        Assert.Same(latest, feed.Latest(0));
        Assert.Equal(Lines(A350EwdText.Build(A350Fixtures.Capture(file))), feed.Read(latest!, 0));
        Assert.Null((await A350DarkTests.Fed(_ => null, (_, _) => null)).EwdFeed().Latest(0));
    }

    private static IniBuildsA350Definition WithPage(double? page) => WithPage(page, out _);

    private static IniBuildsA350Definition WithPage(double? page, out Dictionary<string, double> cache)
    {
        var values = cache = new Dictionary<string, double>(StringComparer.Ordinal);
        if (page is double p) values[IniBuildsA350Definition.SdPageKey] = p;
        var def = new IniBuildsA350Definition { Cached = (_, key) => values.TryGetValue(key, out var v) ? v : null };
        def.Attach(new SimConnect.SimConnectManager(IntPtr.Zero));
        return def;
    }

    // Re-review M1-M5: the SD was read by the page variable, which reaches MSFSBA a moment after the draw shows a new page. It is read
    // by the page its draw shows (A350SdPage.PageOf), the variable only where the draw names none.
    [Fact]
    public void The_sd_is_read_by_the_page_its_draw_shows()
    {
        var fuel = A350SdPageTests.Unit("fuel_apu");
        var def = WithPage(3);   // the variable still says ELEC DC
        Assert.Equal(Lines(A350SdText.Build(fuel, 8)), def.SdFeed().Read(fuel, 0));
        var unit = A350Fixtures.Capture("v2_sd_fuel_apu.json");
        Assert.Equal(Lines(A350EwdText.Build(unit)), def.EwdFeed().Read(unit, 0));
    }

    // STATUS chosen with nothing to say leaves another page drawn (1.2.8: the CRUISE page; here the WHEEL page): the variable's STATUS
    // stands, said "showing the Wheel page".
    [Fact]
    public void Status_drawing_another_page_is_still_status()
    {
        var status = A350SdPageTests.Unit("wheel_engines");
        Assert.Equal(Lines(A350SdText.Build(status, 14)), WithPage(14).SdFeed().Read(status, 0));
    }

    /// <summary>A powered center upper unit whose system page draws no title (as the power-up's self test drew it): a 2.0.0 ENG page
    /// with its title taken away.</summary>
    private static A350DrawCapture Nameless() => A350SdPageTests.Retitled("eng_engines", "");

    // Re-review M3/M4: the SD's "not read yet" is judged on the draw shown: with the page variable unread, a draw naming its page is read
    // (a press's fresh draw lifts it), one naming none is not read yet, never read as a guessed "Page 0"; the variable read, it is read.
    [Fact]
    public void The_sd_is_not_read_yet_by_the_draw_shown()
    {
        var feed = WithPage(null).SdFeed();
        Assert.Null(feed.Unavailable);
        Assert.Null(feed.Unread!(A350SdPageTests.Unit("fuel_apu"), 0));
        var nameless = Nameless();   // powered, its SD names no page
        Assert.Equal("not read yet", feed.Unread!(nameless, 0));
        Assert.Null(WithPage(3).SdFeed().Unread!(nameless, 0));
    }

    // Plan v2-05 Task 4's review: a draw whose title names no page MSFSBA reads (CRUISE until 2026-12-20, C/B until 2026-12-24) is refused
    // in words with its title as drawn, also while the page variable is unread, never "not read yet".
    [Fact]
    public void An_unknown_title_is_refused_in_words_while_the_page_variable_is_unread()
    {
        var unknown = A350SdPageTests.Retitled("eng_engines", "SEATS");
        var feed = WithPage(null).SdFeed();
        Assert.Null(feed.Unread!(unknown, 0));
        var lines = feed.Read(unknown, 0);
        Assert.Equal("SEATS page", lines[0]);
        Assert.Equal(A350MfdPage.NotReadableYet, lines[1]);
        Assert.Equal(Lines(A350SdText.Build(unknown, A350SdText.UnreadablePage)), lines);
    }

    // CRUISE, read since its 2.0.0 capture (v2_sd_cruise_air, 2026-12-20): known by its title while the page variable is unread, as
    // any page is, never refused.
    [Fact]
    public void The_cruise_page_is_read_while_the_page_variable_is_unread()
    {
        var feed = WithPage(null).SdFeed();
        var lines = feed.Read(A350SdPageTests.Unit("cruise_air"), 0);
        Assert.Equal("Cruise page", lines[0]);
        Assert.Contains("Cabin altitude: 6820 FT, green", lines);
    }

    // Plan v2-05 Task 5's review: the SD window's symbol hold (A350SymbolHold) ends whenever the window reads no page, so a symbol caught
    // turning after the display comes back is never said as what the window read before it went off. The Unread path: the draw has no
    // power ("display off").
    [Fact]
    public void The_sd_window_holds_a_turning_start_valve_at_its_last_state()
    {
        var feed = WithPage(1).SdFeed();
        var start = A350SdPageTests.Unit("eng_start_t15");
        var turning = A350SdPageTests.Unit("eng_start_t15", own => A350SdSymbolsV2Tests.Rotated(own, 616, 849, 53, 45));
        Assert.Contains("Engine 2 start valve: open, green", feed.Read(start, 0));
        Assert.Contains("Engine 2 start valve: open, green", feed.Read(turning, 0));
        // Another window's feed, with no read before, says nothing of it.
        Assert.DoesNotContain(WithPage(1).SdFeed().Read(turning, 0), l => l.StartsWith("Engine 2 start valve", StringComparison.Ordinal));
    }

    // The Unread path's hold end (Task 6).
    [Fact]
    public void The_sd_windows_symbol_hold_ends_when_the_display_is_off()
    {
        var def = WithPage(5);
        var feed = def.SdFeed();
        var bleed = A350SdPageTests.Unit("bleed_apu");
        Assert.Null(feed.Unread!(bleed, 0));
        Assert.Contains("APU bleed valve: open, green", feed.Read(bleed, 0));
        Assert.Equal("BLEED", def.SdWindowSymbols.Page);
        var off = new A350DrawCapture("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);
        Assert.Equal("display off", feed.Unread!(off, 0));
        Assert.Null(def.SdWindowSymbols.Page);
    }

    // The "" path: neither the draw nor the page variable names a page (the reader is "not read yet"), and the window's read gives no line.
    [Fact]
    public void The_sd_windows_symbol_hold_ends_when_no_page_is_named()
    {
        var def = WithPage(null);
        var feed = def.SdFeed();
        feed.Read(A350SdPageTests.Unit("bleed_apu"), 0);
        Assert.Equal("BLEED", def.SdWindowSymbols.Page);
        var nameless = Nameless();   // powered, its SD names no page
        Assert.Empty(feed.Read(nameless, 0));
        Assert.Null(def.SdWindowSymbols.Page);
        feed.Read(A350SdPageTests.Unit("bleed_apu"), 0);
        Assert.Equal("not read yet", feed.Unread!(nameless, 0));
        Assert.Null(def.SdWindowSymbols.Page);
    }

    // Re-review M5: the unit's power is judged on the draw shown (a press's fresh draw standing over the monitor's), not the latest.
    [Fact]
    public void A_draw_with_no_power_is_off()
    {
        var off = new A350DrawCapture("DU_A350", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);
        var def = WithPage(3);
        Assert.Equal("display off", def.SdFeed().Unread!(off, 0));
        Assert.Equal("display off", def.EwdFeed().Unread!(off, 0));
        Assert.Null(def.EwdFeed().Unread!(A350Fixtures.Capture("v2_sd_elac_apu.json"), 0));
        var bothDark = A350Ewd.Pair(new[]
        {
            A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning), A350PfdMonitorTests.DarkReading(A350Screen.SystemDisplay),
        })!;
        Assert.Equal("display off", def.EwdFeed().Unread!(bothDark, 0));
    }

    // Fix round 1 (plan v2-01 Task 9): the center upper unit's displays are dark apart. The engine and warning display (the left part)
    // draws the engine block, the system page and the permanent data; the system display (the right part) the warning display and the
    // mailbox. A window reads its lit part and says the dark line for its dark part; the SD window, all of whose page is the left part's,
    // is off with it. Both windows read the two screens' own readings (plan v2-05 Tasks 3 and 9).
    [Fact]
    public void A_dark_display_of_the_unit_is_dark_for_its_own_readers_only()
    {
        const string eldc = "v2_sd_eldc_apu.json";   // the ELEC DC page, on the APU
        var def = WithPage(3);
        var litSd = def.SdFeed().Read(A350DarkTests.UnitOf(eldc), 0);
        Assert.NotEmpty(litSd);

        var warningDark = A350DarkTests.UnitOf(eldc, warningDark: true);
        Assert.Null(def.SdFeed().Unread!(warningDark, 0));
        Assert.Equal(litSd, def.SdFeed().Read(warningDark, 0));   // the system page reads on
        var engineDark = A350DarkTests.UnitOf(eldc, engineDark: true);
        Assert.Equal("display off", def.SdFeed().Unread!(engineDark, 0));

        const string file = "v2_ewd_gen1a_procedure.json";
        var ewdLit = Own(file, A350Screen.EngineWarning);
        var sdLit = Own(file, A350Screen.SystemDisplay);
        var litEwd = def.EwdFeed().Read(A350Ewd.Pair(new[] { ewdLit, sdLit })!, 0);
        Assert.Contains("ELEC GEN 1A FAULT, amber", litEwd);

        var noWarning = A350Ewd.Pair(new[] { ewdLit, A350PfdMonitorTests.DarkReading(A350Screen.SystemDisplay) })!;
        Assert.Null(def.EwdFeed().Unread!(noWarning, 0));
        var ewd = def.EwdFeed().Read(noWarning, 0);
        int warning = ewd.ToList().IndexOf("Warning display:");
        Assert.Equal(litEwd.TakeWhile(l => l != "Warning display:" && l != "Mailbox:"), ewd.Take(warning));   // the engine block reads on
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, ewd.Skip(warning + 1));

        var noEngine = A350Ewd.Pair(new[] { A350PfdMonitorTests.DarkReading(A350Screen.EngineWarning), sdLit })!;
        Assert.Null(def.EwdFeed().Unread!(noEngine, 0));
        var engineless = def.EwdFeed().Read(noEngine, 0);
        Assert.Equal(new[] { "Engine display:", IniBuildsA350Definition.DarkScreen }, engineless.Take(2));
        Assert.Equal(litEwd.SkipWhile(l => l != "Warning display:" && l != "Mailbox:"), engineless.Skip(2));   // the warnings read on
    }

    private sealed class Rows : IA350WindowRows
    {
        public string? State(string row) => null;
        public void Press(string row, double value = 1) { }
        public void Toggle(string row) { }
        public void Type(string row, string text) { }
    }

    /// <summary>A lit screen of <paramref name="file"/> shown on <paramref name="unit"/>, with the service's sentence for it there.</summary>
    private static A350ScreenReading ShownOn(string file, A350Screen screen, A350Unit unit, A350Half half) =>
        new(screen, new A350ShownDisplay(screen, unit, half,
                A350Fixtures.OwnOf(file, screen == A350Screen.EngineWarning ? A350Ewd.EngineWarningClass : A350Ewd.SystemDisplayClass)!, 0, 0, 1),
            A350UnitState.On, false, A350UnitTables.Elsewhere(screen, unit));

    // Plan v2-05 Task 9, as plan 04's PFD and ND windows: with the center upper unit off, its two displays are shown on the center lower
    // unit (live 2.0.0, v2_unit_center_lower_center_upper_off); the E/WD and SD windows' first line says where, once, then the display.
    // At home they start with the display itself.
    [Fact]
    public async Task The_ewd_and_sd_windows_say_where_a_moved_display_is()
    {
        const string file = "v2_unit_center_lower_center_upper_off.json";
        var ewd = ShownOn(file, A350Screen.EngineWarning, A350Unit.CenterLower, A350Half.Left);
        var sd = ShownOn(file, A350Screen.SystemDisplay, A350Unit.CenterLower, A350Half.Right);
        Assert.Equal("On the center lower screen.", ewd.Said);
        var def = await A350DarkTests.Fed(s => s == A350Screen.EngineWarning ? ewd : s == A350Screen.SystemDisplay ? sd : null, (_, _) => null,
            WithPage(3));
        var ewdFeed = def.EwdFeed();
        var sdFeed = def.SdFeed();
        Assert.Equal("On the center lower screen.", ewdFeed.Said!(0));   // once for both displays
        Assert.Equal("On the center lower screen.", sdFeed.Said!(0));

        using var ewdWindow = new A350EwdWindow(ewdFeed, new Rows());
        ewdWindow.StartLive();
        var ewdItems = ewdWindow.Controls.OfType<DisplayListBox>().Single().Items.Cast<string>().ToList();
        Assert.Equal("On the center lower screen.", ewdItems[0]);
        Assert.Equal(ewdFeed.Read(ewdFeed.Latest(0)!, 0), ewdItems.Skip(1));
        Assert.Contains("CDS CENTER UPPER DU FAULT, amber", ewdItems);
        using var sdWindow = new A350SdWindow(sdFeed, new Rows());
        sdWindow.StartLive();
        var sdItems = sdWindow.Controls.OfType<DisplayListBox>().Single().Items.Cast<string>().ToList();
        Assert.Equal("On the center lower screen.", sdItems[0]);
        Assert.Equal(1, sdItems.Count(l => l == "On the center lower screen."));

        // At home: no first line of its own.
        var home = await A350DarkTests.Fed(s => s == A350Screen.EngineWarning ? Own(file, s) : s == A350Screen.SystemDisplay ? Own(file, s) : null,
            (_, _) => null, WithPage(3));
        Assert.Null(home.EwdFeed().Said!(0));
        Assert.Null(home.SdFeed().Said!(0));
    }

    /// <summary>An ECAM key pressed as the panel, a window or a hotkey presses it: through the panel's write path.</summary>
    private static void Press(IniBuildsA350Definition def, string row) =>
        def.HandleUIVariableSet(row, 1, def.GetVariables()[row], new SimConnect.SimConnectManager(IntPtr.Zero), new SpeechCapture());

    // Re-review M1: leaving STATUS, the draw shows the new page a moment before the variable leaves STATUS, and one draw cannot tell
    // "STATUS showing the Engine page" from "ENG just pressed". After an ECAM key pressed (the panel's, a window's or a hotkey's) the
    // variable's STATUS does not stand once the draw shows another page than it showed at the press, until the variable changes or 1.5 s
    // on: the page the draw shows is read meanwhile, by both windows.
    [Fact]
    public void A_key_leaving_status_reads_the_page_drawn()
    {
        var status = A350SdPageTests.Unit("wheel_engines");   // STATUS with nothing to say: the page drawn before it, WHEEL
        var engine = A350SdPageTests.Unit("eng_engines");
        var def = WithPage(14);
        long now = 0;
        def.Clock = () => now;
        var sd = def.SdFeed();
        Assert.Equal(Lines(A350SdText.Build(engine, 14)), sd.Read(engine, 0));   // no key pressed: STATUS showing the Engine page
        Assert.Equal(Lines(A350SdText.Build(status, 14)), sd.Read(status, 0));
        Press(def, "A350_ECAM_ENG");
        Assert.Equal(Lines(A350SdText.Build(status, 14)), sd.Read(status, 0));   // the draw has not changed yet
        Assert.Equal(Lines(A350SdText.Build(engine, 1)), sd.Read(engine, 0));
        var unit = A350Fixtures.Capture("v2_sd_eng_engines.json");
        Assert.Equal(Lines(A350EwdText.Build(unit)), def.EwdFeed().Read(unit, 0));
        now = 1500;
        Assert.Equal(Lines(A350SdText.Build(engine, 14)), sd.Read(engine, 0));
    }

    // Review m1: a key that changes nothing (T.O CONFIG, a wheel step) leaves STATUS standing: the draw still shows the page it showed.
    [Fact]
    public void A_key_that_changes_nothing_leaves_status_standing()
    {
        var status = A350SdPageTests.Unit("wheel_engines");
        var def = WithPage(14);
        def.Clock = () => 0;
        var sd = def.SdFeed();
        Assert.Equal(Lines(A350SdText.Build(status, 14)), sd.Read(status, 0));
        Press(def, "A350_ECAM_TO_CONFIG");
        Assert.Equal(Lines(A350SdText.Build(status, 14)), sd.Read(status, 0));
    }

    // The hold ends as soon as the variable changes: STATUS taken by a key, with nothing to say (another page drawn: 1.2.8's CRUISE, here
    // WHEEL), is STATUS once the variable says it.
    [Fact]
    public void A_key_holds_status_only_until_the_variable_changes()
    {
        var status = A350SdPageTests.Unit("wheel_engines");
        var engine = A350SdPageTests.Unit("eng_engines");
        var def = WithPage(1, out var cache);
        def.Clock = () => 0;
        var sd = def.SdFeed();
        Assert.Equal(Lines(A350SdText.Build(engine, 1)), sd.Read(engine, 0));   // on ENG
        Press(def, "A350_ECAM_STS");
        Assert.Equal(Lines(A350SdText.Build(status, 12)), sd.Read(status, 0));   // the variable still says ENG: the page drawn
        cache[IniBuildsA350Definition.SdPageKey] = 14;
        Assert.Equal(Lines(A350SdText.Build(status, 14)), sd.Read(status, 0));
    }
}
