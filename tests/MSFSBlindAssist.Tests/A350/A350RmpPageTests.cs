using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

// The RMP's pages on 2.0.0 (plan v2-04 Task 3: captures of 2026-12-19 on the stand at EDHI, each page by its own key, the transponder
// in AUTO): what each reads and which key each line presses. The side keys' names cross: AIRLINER_RMP_LSKn is the aircraft's right-hand
// key, AIRLINER_RMP_ADKn its left-hand one. A page no 2.0.0 capture shows yet waits for one.
public class A350RmpPageTests
{
    private static IReadOnlyList<RmpLine> Read(string fixture) => A350RmpPage.Read(A350Fixtures.Capture(fixture + ".json"));
    private static List<string> Said(string fixture) => Read(fixture).Select(l => l.Spoken).ToList();
    private static RmpLine Line(string fixture, string spoken) => Read(fixture).Single(l => l.Spoken == spoken);

    // On 2.0.0's stand the transponder is in AUTO: the line at the foot of the pages says no mode.
    private const string Squawk = "SQUAWK : 2000, white";

    // Review 3 (M9): a page's rule reads what it knows; a line it does not know was lost on most pages, where the radio page reads the rest.
    [Theory]
    [InlineData("v2_rmp1_vhf.json")]
    [InlineData("v2_rmp2_vhf.json")]
    [InlineData("v2_rmp3_vhf.json")]
    [InlineData("v2_rmp1_hf.json")]
    [InlineData("v2_rmp1_sqwk.json")]
    [InlineData("v2_rmp1_menu.json")]
    [InlineData("v2_rmp1_nav.json")]
    public void What_a_page_does_not_name_still_reads(string fixture)
    {
        var capture = A350Fixtures.Capture(fixture);
        var extra = capture.Texts.First(t => !string.IsNullOrWhiteSpace(t.Text)) with { Text = "XYZZY", X = 500, Y = 300 };
        var lines = A350RmpPage.Read(capture with { Texts = capture.Texts.Append(extra).ToList() });
        Assert.Single(lines, l => l.Spoken.Contains("XYZZY", StringComparison.Ordinal));
    }

    // ...and what the rule has read is not said a second time.
    [Theory]
    [InlineData("v2_rmp1_vhf.json")]
    [InlineData("v2_rmp2_vhf.json")]
    [InlineData("v2_rmp3_vhf.json")]
    [InlineData("v2_rmp1_hf.json")]
    [InlineData("v2_rmp1_sqwk.json")]
    [InlineData("v2_rmp1_menu.json")]
    [InlineData("v2_rmp1_nav.json")]
    public void Nothing_a_page_read_comes_twice(string fixture)
    {
        var lines = A350RmpPage.Read(A350Fixtures.Capture(fixture)).Select(l => l.Spoken).ToList();
        Assert.Equal(lines.Count, lines.Distinct().Count());
    }

    // Each RMP's VHF page alike: the radio's name drawn black on its highlighted key reads no colour of its own.
    [Theory]
    [InlineData("v2_rmp1_vhf")]
    [InlineData("v2_rmp2_vhf")]
    [InlineData("v2_rmp3_vhf")]
    public void The_vhf_page_keeps_its_radios_and_presses_through_the_windows_own_keys(string fixture)
    {
        Assert.Equal(new[]
        {
            "VHF1: active 122.800, white; standby 123.450, cyan",
            "VHF2: active 121.500, white; standby 124.850, white",
            "VHF3: active DATA, white; standby 121.500, white",
            Squawk,
        }, Said(fixture));
        Assert.All(Read(fixture), l => Assert.Null(l.Key));
    }

    // The HF page; the TEL key shows this page again.
    [Fact]
    public void The_hf_page_reads_its_radios_and_the_am_key()
    {
        var said = Said("v2_rmp1_hf");
        Assert.Contains("HF1: active 6.200, white; standby 8.864, cyan", said);
        Assert.Contains("HF2: active DATA, white; standby 8.864, white", said);
        Assert.Equal("LSK3", Line("v2_rmp1_hf", "HF1 AM SELECT ON*, cyan").Key);
    }

    [Fact]
    public void The_squawk_page_says_the_code_under_its_label_and_the_ident_key()
    {
        Assert.Equal(new[] { "AUTO, grey", "SQWK: 2000, cyan", "*IDENT, cyan" }, Said("v2_rmp1_sqwk"));
        Assert.Equal("ADK3", Line("v2_rmp1_sqwk", "*IDENT, cyan").Key);
    }

    // The transponder in AUTO, and after IDENT the RMP's message, held until MSG CLR (1.2.8, plan 10).
    [Fact(Skip = "needs a 2.0.0 capture: the SQWK page after IDENT, its TRANSMITTING IDENT message shown")]
    public void The_squawk_page_says_the_ident_message()
    {
        Assert.Equal(new[] { "AUTO, grey", "SQWK: 2000, cyan", "*IDENT, cyan", "TRANSMITTING IDENT, white" }, Said("v2_rmp1_sqwk_ident"));
        Assert.Equal("ADK3", Line("v2_rmp1_sqwk_ident", "*IDENT, cyan").Key);
    }

    // The NAV page as it is drawn: its title, then its two keys in the colour they show (grey with standby radio navigation off). The
    // title is no key: the cockpit has none for STBY RAD NAV, and MSFSBA's own row for it is gone (the owner, 2026-11-21: "Drop it").
    [Fact]
    public void The_nav_page_reads_its_title_and_its_keys()
    {
        Assert.Equal(new[] { "STBY RAD NAV, white", "LS >, grey", "VOR >, grey", Squawk }, Said("v2_rmp1_nav"));
        Assert.Null(Line("v2_rmp1_nav", "STBY RAD NAV, white").Key);
        Assert.Equal("LSK1", Line("v2_rmp1_nav", "LS >, grey").Key);
        Assert.Equal("LSK2", Line("v2_rmp1_nav", "VOR >, grey").Key);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the NAV page with standby radio navigation on (its LS and VOR keys white)")]
    public void The_nav_page_reads_its_keys_lit() =>
        Assert.Equal(new[] { "STBY RAD NAV, white", "LS >, white", "VOR >, white", Squawk }, Said("v2_rmp1_nav_on"));

    [Fact(Skip = "needs a 2.0.0 capture: the LS page with an ILS frequency and course set")]
    public void The_ls_page_names_its_frequency_and_course_and_each_takes_its_own_key()
    {
        Assert.Equal(new[] { "LS frequency: 109.50, white", "LS course: 120, white", "ILS ACTIVE, grey", "GLS >, grey", Squawk }, Said("v2_rmp1_ls"));
        var frequency = Line("v2_rmp1_ls", "LS frequency: 109.50, white");
        Assert.Equal("ADK1", frequency.Key);
        Assert.True(frequency.Typed);
        var course = Line("v2_rmp1_ls", "LS course: 120, white");
        Assert.Equal("LSK1", course.Key);
        Assert.True(course.Typed);
        Assert.False(course.IsFrequency);
        Assert.True(frequency.IsFrequency);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the VOR page with VOR 1 set and VOR 2's course not set")]
    public void The_vor_page_names_each_receiver_and_an_unset_course()
    {
        Assert.Equal(new[]
        {
            "VOR1 frequency: 113.90, white", "VOR1 course: 270, cyan",
            "VOR2 frequency: 114.10, white", "VOR2 course: not set, amber",
            Squawk,
        }, Said("v2_rmp1_vor"));
        Assert.Equal("ADK2", Line("v2_rmp1_vor", "VOR2 frequency: 114.10, white").Key);
        Assert.Equal("LSK2", Line("v2_rmp1_vor", "VOR2 course: not set, amber").Key);
    }

    [Fact]
    public void The_menu_is_a_list_of_keys()
    {
        Assert.Equal(new[] { "MENU, white", "DATALINK ROUTER >, white", "SATCOM INFO >, grey", Squawk }, Said("v2_rmp1_menu"));
        Assert.Equal("LSK2", Line("v2_rmp1_menu", "DATALINK ROUTER >, white").Key);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the DATALINK ROUTER page (MENU, DATALINK ROUTER)")]
    public void The_router_is_a_list_of_keys()
    {
        Assert.Equal(new[] { "DATALINK ROUTER, white", "INIT >, white", "COM STATUS >, white", "VHF PROVIDER >, white", "< RETURN, white", Squawk }, Said("v2_rmp1_router"));
        Assert.Equal("LSK3", Line("v2_rmp1_router", "VHF PROVIDER >, white").Key);
        Assert.Equal("ADK3", Line("v2_rmp1_router", "< RETURN, white").Key);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the DATALINK INIT page")]
    public void The_datalink_init_page_pairs_labels_and_values()
    {
        var said = Said("v2_rmp1_datalink_init");
        Assert.Contains("DATALINK INIT, white", said);
        Assert.Contains("A/C REGISTATION FIELD: N/A, grey", said);   // the aircraft's spelling
        Assert.Contains("A/L IDENT: IN / INI, grey", said);
        Assert.Equal("ADK3", Line("v2_rmp1_datalink_init", "< RETURN, white").Key);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the DATALINK COM STATUS page")]
    public void The_com_status_page_reads_as_a_table()
    {
        var said = Said("v2_rmp1_com_status");
        Assert.Contains("DATALINK COM STATUS, white", said);
        Assert.Contains("VHF 3: EQPT STATUS DATA, DTLNK COM STATUS AVAIL, grey", said);
        Assert.Contains("HF 1/2: EQPT STATUS DATA, DTLNK COM STATUS AVAIL, grey", said);
        Assert.Contains("SAT: EQPT STATUS DATA, DTLNK COM STATUS AVAIL, grey", said);
    }

    [Fact(Skip = "needs a 2.0.0 capture: the VHF DATALINK PROVIDER page")]
    public void The_vhf_provider_page_pairs_labels_and_values()
    {
        var said = Said("v2_rmp1_vhf_provider");
        Assert.Contains("VHF DATALINK PROVIDER, white", said);
        Assert.Contains("SCAN MODE: AUTO, grey", said);
        Assert.Contains("ACTIVE PROVIDER: CONNECTED, white", said);
        Assert.Equal("ADK3", Line("v2_rmp1_vhf_provider", "MAN SCAN ACTIVATE, cyan").Key);
    }

    // RMP 1 switched off with its BRT/OFF knob (L:INI_RMP_BRT_1 0, live 2026-12-19): 2.0.0 still draws all 11 texts of its VHF page and
    // closes the draw with one fill over the whole gauge, black at alpha 1 (lit, the same closing fill has alpha 0). It reads dark, and
    // the RMP window, which asks the panel whether its screen is dark, says so.
    [Fact]
    public void A_dark_rmp_reads_dark()
    {
        var off = A350Fixtures.Capture("v2_rmp1_brt_off.json");
        var lit = A350Fixtures.Capture("v2_rmp1_vhf.json");
        Assert.Equal(11, off.Texts.Count);
        foreach (var panel in new[] { "RMP 1 display", "RMP 2 display", "RMP 3 display" })
        {
            var d = IniBuildsA350Definition.DisplayPanels.Single(p => p.Panel == panel);
            Assert.True(IniBuildsA350Definition.DrewDark(d, off));
            Assert.False(IniBuildsA350Definition.DrewDark(d, lit));
        }
        var rmp1 = IniBuildsA350Definition.DisplayPanels.Single(p => p.Panel == "RMP 1 display");
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen },
            Forms.A350.A350RmpWindow.Lines(off, dark: IniBuildsA350Definition.DrewDark(rmp1, off)));
        Assert.NotEqual(new[] { IniBuildsA350Definition.DarkScreen },
            Forms.A350.A350RmpWindow.Lines(lit, dark: IniBuildsA350Definition.DrewDark(rmp1, lit)));
    }

    [Theory]
    [InlineData("109.5", true, new[] { "1", "0", "9", "PERIOD", "5", "0" })]
    [InlineData("113.90", true, new[] { "1", "1", "3", "PERIOD", "9", "0" })]
    [InlineData("11390", true, new[] { "1", "1", "3", "PERIOD", "9", "0" })]
    [InlineData("70", false, new[] { "0", "7", "0" })]
    [InlineData("270", false, new[] { "2", "7", "0" })]
    [InlineData("360", false, new[] { "3", "6", "0" })]
    public void A_typed_entry_becomes_the_keys_the_field_takes(string typed, bool frequency, string[] keys) =>
        Assert.Equal(keys, A350Rmp.TuningKeys(typed, frequency));

    [Theory]
    [InlineData("107.95", true)]
    [InlineData("118.00", true)]
    [InlineData("abc", true)]
    [InlineData("", true)]
    [InlineData("361", false)]
    [InlineData("1000", false)]
    [InlineData("12.5", false)]
    // Second review pass (2026-11-13): digits of another script passed as digits and then threw as the course was parsed; the
    // keypad has keys for 0 to 9 alone.
    [InlineData("٣٦٠", false)]
    [InlineData("١٠٩.٥٠", true)]
    public void A_typed_entry_out_of_range_is_refused(string typed, bool frequency) => Assert.Null(A350Rmp.TuningKeys(typed, frequency));

    // The Surroundings window's Enter tunes VHF 1 through RMP 1's keys, as a pilot does (manual p. 74-75): the VHF page, a new entry's
    // CLR presses and its line's key, the digits, the line's key to load it as standby, the activation key to swap it in.
    [Fact]
    public void Tuning_vhf1_from_outside_presses_the_rmps_own_keys()
    {
        var clears = Enumerable.Repeat("CLR", A350RmpEntry.ClearPresses);
        Assert.Equal(new[] { "VHF" }.Concat(clears).Concat(new[] { "LSK1", "1", "1", "8", "7", "0", "0", "LSK1" }), A350Rmp.ComTuningKeys(118_700_000, active: false));
        Assert.Equal(new[] { "VHF" }.Concat(clears).Concat(new[] { "LSK1", "1", "2", "1", "8", "3", "3", "LSK1", "ADK1" }), A350Rmp.ComTuningKeys(121_833_000, active: true));
    }

    [Fact]
    public void The_screen_says_what_vhf1_holds()
    {
        var lines = Read("v2_rmp1_vhf");
        Assert.Equal(122_800_000, A350RmpPage.VhfHz(lines, 1, active: true));
        Assert.Equal(123_450_000, A350RmpPage.VhfHz(lines, 1, active: false));
        Assert.Null(A350RmpPage.VhfHz(Read("v2_rmp1_hf"), 1, active: true));
        // VHF 3's DATA is no frequency: it would never stand on VHF 1, and says nothing if it did.
        Assert.Null(A350RmpPage.VhfHz(new[] { new RmpLine("VHF1: active DATA, white; standby 121.500, white") }, 1, active: true));
    }

    // Every RMP key is one Set of its own input event, the NAV page's key too. Nothing MSFSBA presses writes an RMP's radio mode
    // variable (the owner, 2026-11-21: no row for what no cockpit control does).
    [Fact]
    public void Every_key_pressed_is_its_input_event()
    {
        Assert.Equal("1 (>B:AIRLINER_RMP_NAV_2_Set)", A350Rmp.Press(2, "NAV"));
        Assert.Equal("1 (>B:AIRLINER_RMP_LSK1_1_Set)", A350Rmp.Press(1, A350Rmp.LineSelectKey(1)));
        Assert.DoesNotContain(new MSFSBlindAssist.Aircraft.IniBuildsA350Definition().GetVariables(),
            v => v.Key.Contains("STBY_RAD_NAV", StringComparison.Ordinal) || v.Value.Name.Contains("RADIO_MODE", StringComparison.Ordinal));
    }
}
