using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-03 Task 3: every page the A350's MFD menus reach on 2.0.0, with its KCCU key where one exists and its menu clicks; the window's page buttons and its "Go to MFD page" list.</summary>
public class A350MfdPagesTests
{
    private const string NeedsCapture = "needs a 2.0.0 capture: ";

    private static readonly (int, int) Selector = (116, 26), Fms = (105, 66);

    // The measured list, in menu order: the system selector, the system, then the header key and its list's item (the FMS) or the
    // system's tab (ATC COM, SURV, FCU BKUP). Added by 2.0.0: SEC INDEX's WHAT IF key, on the page SEC 1 opens.
    private static readonly (string Label, string? Key, (int, int)[] Clicks)[] Measured =
    {
        ("ACTIVE: F-PLN", "FPLAN", new[] { Selector, Fms, (115, 77), (115, 125) }),
        ("ACTIVE: PERF", "PERF", new[] { Selector, Fms, (115, 77), (115, 167) }),
        ("ACTIVE: FUEL&LOAD", "FUEL", new[] { Selector, Fms, (115, 77), (115, 209) }),
        ("ACTIVE: WIND", null, new[] { Selector, Fms, (115, 77), (115, 251) }),
        ("ACTIVE: INIT", "INIT", new[] { Selector, Fms, (115, 77), (115, 293) }),
        ("ACTIVE: F-PLN: DIRECT TO", "DIR_TO", Array.Empty<(int, int)>()),
        ("POSITION: MONITOR", null, new[] { Selector, Fms, (308, 77), (308, 125) }),
        ("POSITION: REPORT", null, new[] { Selector, Fms, (308, 77), (308, 167) }),
        ("POSITION: NAVAIDS", "RADNAV", new[] { Selector, Fms, (308, 77), (308, 209) }),
        ("POSITION: IRS", null, new[] { Selector, Fms, (308, 77), (308, 251) }),
        ("POSITION: GNSS", null, new[] { Selector, Fms, (308, 77), (308, 293) }),
        ("POSITION: TIME", null, new[] { Selector, Fms, (308, 77), (308, 335) }),
        ("SEC INDEX: SEC 1", "SEC", new[] { Selector, Fms, (501, 77), (501, 125) }),
        ("SEC INDEX: SEC 2", null, new[] { Selector, Fms, (501, 77), (501, 167) }),
        ("SEC INDEX: SEC 3", null, new[] { Selector, Fms, (501, 77), (501, 209) }),
        ("SEC INDEX: WHAT IF", null, new[] { Selector, Fms, (501, 77), (501, 125), (686, 768) }),
        ("DATA: STATUS", "REF", new[] { Selector, Fms, (694, 77), (694, 125) }),
        ("DATA: WAYPOINT", null, new[] { Selector, Fms, (694, 77), (694, 167) }),
        ("DATA: NAVAID", null, new[] { Selector, Fms, (694, 77), (694, 209) }),
        ("DATA: ROUTE", null, new[] { Selector, Fms, (694, 77), (694, 251) }),
        ("DATA: AIRPORT", null, new[] { Selector, Fms, (694, 77), (694, 293) }),
        ("DATA: PRINTER", null, new[] { Selector, Fms, (694, 77), (694, 335) }),
        ("ATC COM: CONNECT", null, new[] { Selector, (105, 98), (87, 77) }),
        ("ATC COM: REQUEST", "ATC", new[] { Selector, (105, 98), (216, 77) }),
        ("ATC COM: REPORT & MODIFY", null, new[] { Selector, (105, 98), (363, 77) }),
        ("ATC COM: MSG RECORD", null, new[] { Selector, (105, 98), (508, 77) }),
        ("ATC COM: D-ATIS", null, new[] { Selector, (105, 98), (627, 77) }),
        ("ATC COM: EMER", null, new[] { Selector, (105, 98), (735, 77) }),
        ("SURV: CONTROLS", "SURV", new[] { Selector, (105, 130), (93, 77) }),
        ("SURV: STATUS & SWITCHING", null, new[] { Selector, (105, 130), (316, 77) }),
        ("SURV: TRAFFIC", null, new[] { Selector, (105, 130), (536, 77) }),
        ("C/L MENU", "CL_MENU", new[] { Selector, (105, 162) }),
        ("FCU BKUP: EFIS CP", null, new[] { Selector, (105, 194), (96, 77) }),
        ("FCU BKUP: AFS CP", null, new[] { Selector, (105, 194), (301, 77) }),
    };

    // Where each FMS header's list was captured open.
    private static readonly IReadOnlyDictionary<int, string> MenuOpen = new Dictionary<int, string>
    {
        [115] = "v2_mfd_menu_active_open", [308] = "v2_mfd_menu_position_open",
        [501] = "v2_mfd_menu_sec_index_open", [694] = "v2_mfd_menu_data_open",
    };

    [Fact]
    public void The_page_list_is_the_measured_one()
    {
        Assert.Equal(Measured.Select(p => p.Label), A350MfdPages.All.Select(p => p.Label));
        foreach (var (label, key, clicks) in Measured)
        {
            var page = A350MfdPages.All.Single(p => p.Label == label);
            Assert.True(key == page.KccuKey, $"{label}: key {page.KccuKey}, measured {key}");
            Assert.True(clicks.SequenceEqual(page.MenuClicks), $"{label}: clicks {string.Join(" ", page.MenuClicks)}");
        }

        // Each click stands on what 2.0.0 draws there, in the side's own coordinates: the selector, the system's item in the open
        // selector, the FMS's header key, the header's list item in its open list, a system's tab and SEC INDEX's WHAT IF key.
        var anyFms = A350MfdFixtures.Lines("v2_mfd_active_fpln");
        var selectorOpen = A350MfdFixtures.Lines("v2_mfd_selector_open");
        var named = Rows().Where(r => r.Skip == null).ToDictionary(r => r.Label, r => r.Fixture!);
        foreach (var page in A350MfdPages.All.Where(p => p.MenuClicks.Count > 0))
        {
            var c = page.MenuClicks;
            Assert.Contains(anyFms, l => l.Kind == "menu" && l.ClickX == c[0].X && l.ClickY == c[0].Y);
            Assert.True(A350MfdPages.Offered(selectorOpen, c[1].X, c[1].Y), page.Label + ": the system");
            if (c.Count < 3) continue;
            if (c[1] == Fms)
            {
                Assert.True(A350MfdPages.Offered(anyFms, c[2].X, c[2].Y), page.Label + ": the header");
                Assert.True(A350MfdPages.Offered(A350MfdFixtures.Lines(MenuOpen[c[2].X]), c[3].X, c[3].Y), page.Label + ": the list's item");
                if (c.Count > 4)
                    Assert.True(A350MfdPages.Offered(A350MfdFixtures.Lines("v2_mfd_sec_index"), c[4].X, c[4].Y), page.Label + ": the key");
            }
            else
                Assert.True(A350MfdPages.Offered(A350MfdFixtures.Lines(named[page.Label]), c[2].X, c[2].Y), page.Label + ": the tab");
        }

        // Every listed page has a row of its own below, a fixture that names it or the capture it waits for.
        Assert.Equal(A350MfdPages.All.Select(p => p.Label), Rows().Select(r => r.Label));
    }

    // Each listed page's capture reads its name: the title line, or where the page prints none its selected
    // tab or the line in the title's place. A page with no capture of its own waits for one, named.
    [Theory]
    [InlineData("ACTIVE: F-PLN", "v2_mfd_active_fpln", "ACTIVE/F-PLN")]
    [InlineData("ACTIVE: PERF", "v2_mfd_active_perf", "ACTIVE/PERF")]
    [InlineData("ACTIVE: FUEL&LOAD", "v2_mfd_active_fuel_load", "ACTIVE/FUEL&LOAD")]
    [InlineData("ACTIVE: WIND", "v2_mfd_active_wind", "ACTIVE/WIND")]
    [InlineData("ACTIVE: INIT", "v2_mfd_active_init", "ACTIVE/INIT")]
    [InlineData("ACTIVE: F-PLN: DIRECT TO", null, null, Skip = NeedsCapture + "ACTIVE: F-PLN: DIRECT TO")]
    [InlineData("POSITION: MONITOR", "v2_mfd_position_monitor", "POSITION/MONITOR")]
    [InlineData("POSITION: REPORT", "v2_mfd_position_report", "POSITION/REPORT")]
    [InlineData("POSITION: NAVAIDS", "v2_mfd_position_navaids", "POSITION/NAVAIDS")]
    [InlineData("POSITION: IRS", "v2_mfd_position_irs", "POSITION/IRS")]
    [InlineData("POSITION: GNSS", "v2_mfd_position_gnss", "POSITION/GNSS")]
    [InlineData("POSITION: TIME", "v2_mfd_position_time", "POSITION/TIME")]
    [InlineData("SEC INDEX: SEC 1", "v2_mfd_sec_index", "SEC INDEX")]
    [InlineData("SEC INDEX: SEC 2", null, null, Skip = NeedsCapture + "SEC INDEX: SEC 2")]
    [InlineData("SEC INDEX: SEC 3", null, null, Skip = NeedsCapture + "SEC INDEX: SEC 3")]
    [InlineData("SEC INDEX: WHAT IF", "v2_mfd_sec1_what_if", "SEC1/WHAT IF")]
    [InlineData("DATA: STATUS", "v2_mfd_data_status", "DATA/STATUS")]
    [InlineData("DATA: WAYPOINT", "v2_mfd_data_waypoint", "DATA/WAYPOINT")]
    [InlineData("DATA: NAVAID", "v2_mfd_data_navaid", "DATABASE NAVAIDS")]
    [InlineData("DATA: ROUTE", "v2_mfd_data_route", "DATA/ROUTE")]
    [InlineData("DATA: AIRPORT", "v2_mfd_data_airport", "DATA/AIRPORT")]
    [InlineData("DATA: PRINTER", "v2_mfd_data_printer", "ACTIVE/PRINTER")]
    [InlineData("ATC COM: CONNECT", "v2_mfd_atc_connect", "CONNECT")]
    [InlineData("ATC COM: REQUEST", "v2_mfd_atc_request", "REQUEST")]
    [InlineData("ATC COM: REPORT & MODIFY", "v2_mfd_atc_report_modify", "REPORT&MODIFY")]
    [InlineData("ATC COM: MSG RECORD", "v2_mfd_atc_msg_record", "MSG RECORD")]
    [InlineData("ATC COM: D-ATIS", "v2_mfd_atc_datis", "D-ATIS/LIST")]
    [InlineData("ATC COM: EMER", "v2_mfd_atc_emer", "EMERGENCY")]
    [InlineData("SURV: CONTROLS", "v2_mfd_surv_controls", "CONTROLS")]
    [InlineData("SURV: STATUS & SWITCHING", "v2_mfd_surv_status_switching", "STATUS & SWITCHING")]
    [InlineData("SURV: TRAFFIC", "v2_mfd_surv_traffic", "TRAFFIC")]
    [InlineData("C/L MENU", "v2_mfd_cl_menu", "CHECKLISTS")]
    [InlineData("FCU BKUP: EFIS CP", "v2_mfd_fcu_bkup_efis", "EFIS CONTROL PANEL")]
    [InlineData("FCU BKUP: AFS CP", "v2_mfd_fcu_bkup_afs", "AFS CONTROL PANEL")]
    public void Every_page_has_a_fixture_that_names_it(string label, string? fixture, string? name)
    {
        Assert.Contains(A350MfdPages.All, p => p.Label == label);
        var lines = A350MfdFixtures.Lines(fixture!);
        Assert.True(Names(lines, name!), $"{fixture} does not name {name}: {A350MfdPage.PageTitle(lines)}");
    }

    private static bool Names(IReadOnlyList<MfdLine> lines, string name) =>
        A350MfdPage.PageTitle(lines) == name
        || lines.Any(l => l.Kind == "tab" && l.Spoken == name + " tab, selected")
        // The title's place (34, 130), where EMERGENCY stands amber and is read as a text.
        || lines.Any(l => l.ClickX == 34 && l.ClickY == 130 && (l.Spoken == name || l.Spoken.StartsWith(name + ", ", StringComparison.Ordinal)));

    private static IEnumerable<(string Label, string? Fixture, string? Skip)> Rows() =>
        typeof(A350MfdPagesTests).GetMethod(nameof(Every_page_has_a_fixture_that_names_it))!
            .GetCustomAttributes(typeof(InlineDataAttribute), false).Cast<InlineDataAttribute>()
            .Select(a => (Row: a.GetData(null!).Single(), a.Skip))
            .Select(r => ((string)r.Row[0], (string?)r.Row[1], r.Skip));

    // The hot pages, another aircraft's window key opening the MFD window on an A350 page (A350Hotkeys.MfdPages), each press the
    // KCCU key of a page the list holds.
    [Fact]
    public void A_hot_page_is_a_listed_page()
    {
        Assert.NotEmpty(A350Hotkeys.MfdPages);
        foreach (var key in A350Hotkeys.MfdPages.Values)
            Assert.Contains(A350MfdPages.All, p => p.KccuKey == key);
    }

    // The list is BA's own way to a page, no key of the cockpit's [A350-28 binds the window's keys and buttons]: DIRECT TO goes by
    // the cockpit's DIR_TO, and two entries keep a variable the cockpit has no key for as their shortcut (FUEL for ACTIVE's
    // FUEL&LOAD, REF for DATA's STATUS), each with the menu clicks that reach the same page. Never a leftover page's key.
    [Fact]
    public void The_list_s_keys_are_the_cockpit_s_but_for_two_shortcuts()
    {
        Assert.Equal("DIR_TO", A350MfdPages.All.Single(p => p.Label == "ACTIVE: F-PLN: DIRECT TO").KccuKey);
        var shortcuts = A350MfdPages.All.Where(p => p.KccuKey != null && !A350Kccu.CockpitKeys.Contains(p.KccuKey)).ToList();
        Assert.Equal(new[] { ("ACTIVE: FUEL&LOAD", "FUEL"), ("DATA: STATUS", "REF") }, shortcuts.Select(p => (p.Label, p.KccuKey!)));
        Assert.All(shortcuts, p => Assert.Equal(4, p.MenuClicks.Count));
    }

    [Fact]
    public void The_buttons_press_the_same_keys_as_the_alt_letters()
    {
        Assert.Equal(12, A350MfdWindow.PageButtons.Count);   // 15 less PROG, DATA and FUEL, keys the cockpit does not have (2026-11-27)
        foreach (var (text, hotkey, _) in A350MfdWindow.PageButtons)
        {
            int amp = text.IndexOf('&');
            if (amp < 0) continue;   // SEC: Alt+Shift+F, with no letter of its own free (A350MfdWindowKeysTests)
            Assert.True(amp < text.Length - 1, text);
            Assert.Equal(Keys.Alt | (Keys)char.ToUpperInvariant(text[amp + 1]), hotkey);
        }
    }

    // A closed drop-down list fires a change on every arrow: arrowing over pages navigates once, to where the arrowing stopped.
    [Fact]
    public void A_settled_selection_navigates_once()
    {
        var choice = new A350SettledChoice(TimeSpan.FromMilliseconds(350));
        var t0 = new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc);
        choice.Changed(1, t0);
        choice.Changed(2, t0.AddMilliseconds(100));
        choice.Changed(3, t0.AddMilliseconds(200));
        Assert.Null(choice.Due(t0.AddMilliseconds(400)));
        Assert.Equal(3, choice.Due(t0.AddMilliseconds(600)));
        Assert.Null(choice.Due(t0.AddMilliseconds(900)));
    }

    // ATC COM's REQUEST page on the ground offers VERTICAL grey (1.2.8 measured it on the air's VERTICAL list, ALT/FL grey): a page
    // item drawn grey is not offered, so nothing is pressed.
    [Fact]
    public void A_greyed_page_presses_nothing()
    {
        var lines = A350MfdFixtures.Lines("v2_mfd_atc_request");
        Assert.False(A350MfdPages.Offered(lines, 680, 171));   // VERTICAL button, grey
        Assert.True(A350MfdPages.Offered(lines, 680, 299));    // CLEARANCE button
        Assert.False(A350MfdPages.Offered(lines, 300, 300));   // nothing there
    }
}
