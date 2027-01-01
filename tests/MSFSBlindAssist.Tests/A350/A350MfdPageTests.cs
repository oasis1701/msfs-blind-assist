using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The MFD read as lines a pilot can move through and act on, from its drawn elements and texts by geometry, on the 2.0.0
// captures (plan v2-03): each test reads the captain's MFD of a v2_mfd_* capture through the unit split, as the display
// service does (A350MfdFixtures). A test skipped "needs a 2.0.0 capture" names the capture it waits for; its expected lines
// are the 1.2.8 ones it was written against, to be checked against that capture by hand when it is taken.
public class A350MfdPageTests
{
    private const string NeedsCapture = "needs a 2.0.0 capture: ";

    /// <summary>The captain's MFD's own capture in a 2.0.0 fixture (its name without ".json").</summary>
    private static A350DrawCapture Load(string fixture) => A350MfdFixtures.Own(fixture);

    private static IReadOnlyList<MfdLine> PageLines(string fixture) => A350MfdFixtures.Lines(fixture);

    private static IReadOnlyList<string> Page(string fixture) => A350MfdFixtures.Spoken(fixture);

    private static List<string> Spoken(string fixture) => A350MfdFixtures.Spoken(fixture).ToList();

    private static IReadOnlyList<MfdLine> Read(A350DrawCapture own) => A350MfdShapes.ReadCapture(own);

    private static void AssertNear(float expected, float actual, float within = 1) =>
        Assert.True(Math.Abs(expected - actual) <= within, $"expected {expected} within {within}, was {actual}");

    // Review 2026-10-29 (readers minor 15): a torn reading gave titles such as "¨÷é..."
    // and an empty one, and the window would have announced them as a new page. Only a readable title is a page change.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(A350MfdPage.Unreadable)]   // a torn title, as the reader gives it since 2026-10-30
    [InlineData("¨÷é\u0013…")]
    [InlineData("ACTIVE\u0007/INIT")]
    public void A_title_that_cannot_be_read_is_no_page_change(string title)
    {
        var before = new[] { new MfdLine("title", "ACTIVE/F-PLN", 0, 0) };
        Assert.Null(A350MfdPage.PageJustChanged(before, new[] { new MfdLine("title", title, 0, 0) }));
        Assert.Equal("ACTIVE/INIT", A350MfdPage.PageJustChanged(before, new[] { new MfdLine("title", "ACTIVE/INIT", 0, 0) }));
    }

    // Live 2026-10-30: the box around DIRECT TO's own read as a field named after the heading beside it, "OPTIONS: empty".
    [Fact]
    public void A_list_box_holding_its_text_box_is_no_second_field()
    {
        var spoken = Spoken("v2_mfd_dir_tmpy");
        Assert.Contains("DIRECT TO: MOBUL, yellow", spoken);
        Assert.DoesNotContain(spoken, s => s.StartsWith("OPTIONS:", StringComparison.Ordinal));
        Assert.Contains("OPTIONS, white", spoken);
    }

    // Live 2026-10-30: the limit reads [250 KT] AT OR BELOW [10000 FT] under DES SPD LIMIT. The label between the two boxes went to both, with
    // the tab above each for a heading: "RTA AT OR BELOW: 250 KT", "SPD CSTR AT AT OR BELOW: 10000 FT".
    [Fact(Skip = NeedsCapture + "VERT REV's SPD tab at a descent waypoint, its DES SPD LIMIT row shown (250 KT AT OR BELOW 10000 FT)")]
    public void The_speed_limits_row_names_its_two_boxes()
    {
        var spoken = Spoken("v2_mfd_vert_rev_spd_limit");
        Assert.Contains("DES SPD LIMIT: 250 KT, cyan", spoken);
        Assert.Contains("AT OR BELOW: 10000 FT, cyan", spoken);
        Assert.DoesNotContain("DES SPD LIMIT, white", spoken);
    }

    // Live 2026-10-30: VERT REV's CMS tab draws three boxes under no labels: where the constant Mach segment begins, its Mach, where it ends.
    // On 2.0.0 (the CMS tab in a temporary revision) the Mach and the segment's end are yellow, its start cyan.
    [Fact]
    public void The_constant_mach_segments_boxes_have_names()
    {
        var spoken = Spoken("v2_mfd_vert_rev_cms_tmpy");
        Assert.Contains("CMS from: none, cyan", spoken);
        Assert.Contains("CMS Mach: none, yellow", spoken);
        Assert.Contains("CMS to: none, yellow", spoken);
    }

    // Second review pass (2026-11-13): the three names were indexed by every box's place on the page, so a labelled box left of
    // them gave the last one a fourth place and the whole page's read threw (the window kept its last page). The three are named
    // among themselves, whatever else the page holds.
    [Fact]
    public void The_constant_mach_segments_boxes_keep_their_names_beside_a_labelled_box()
    {
        var cms = Load("v2_mfd_vert_rev_cms_tmpy");
        int first = cms.Texts.Count;
        var white = A350Rgba.Of("white");
        var withBox = cms with
        {
            Elements = cms.Elements.Append(new DrawnElement(0, "BaseUITextBox", 20, 480, 60, 30, 20, 480, first)).ToList(),
            Texts = cms.Texts.Append(new DrawnText("ZZ", 5, 502, 5, 502, 0, white))
                .Append(new DrawnText("250", 25, 500, 25, 500, 0, A350Rgba.Of("cyan"))).ToList(),
        };
        var spoken = Read(withBox).Select(l => l.Spoken).ToList();
        Assert.Contains("ZZ: 250, cyan", spoken);
        Assert.Contains("CMS from: none, cyan", spoken);
        Assert.Contains("CMS Mach: none, yellow", spoken);
        Assert.Contains("CMS to: none, yellow", spoken);
    }

    // Live 2026-10-30: a stored waypoint draws one value under LAT and LONG, and the nearest heading took it all: "LONG 08°22.7N/077°08.9E".
    [Fact]
    public void One_value_under_two_headings_names_both_parts() =>
        Assert.Contains("LAT 25°30.0N, LONG 055°00.0E, green", Page("v2_mfd_data_stored_wpt_2of2"));

    // The step and scroll keys have no text: named by their icons and their places (seen in the cockpit, live 2026-12-25). Until then only
    // the first of the stored waypoints and routes, the first waypoint's winds and the first rows of SURV's traffic could be reached by them.
    [Theory]
    [InlineData("v2_mfd_data_stored_wpt_2of2", "WPT IDENT: TST01, cyan|Previous button|Next button|WPT IDENT: 1/2, white")]
    [InlineData("v2_mfd_data_status_fms_pn", "Previous button|Next button")]
    [InlineData("v2_mfd_wind_crz", "CRZ WIND AT: IDEKO, cyan|Scroll down button|Scroll up button")]
    [InlineData("v2_mfd_airways_tmpy", "Scroll down button|Scroll up button")]
    [InlineData("v2_mfd_sec_index", "Scroll down button, grey|Scroll up button, grey")]
    [InlineData("v2_mfd_surv_traffic", "Page up button|Scroll up button|Scroll down button|Page down button")]
    public void The_step_and_scroll_keys_are_named(string fixture, string keys)
    {
        var spoken = Spoken(fixture);
        var expected = keys.Split('|');
        int at = spoken.IndexOf(expected[0]);
        Assert.True(at >= 0, string.Join(" | ", spoken));
        Assert.Equal(expected, spoken.Skip(at).Take(expected.Length));
    }

    [Fact]
    public void Both_pairs_of_the_stored_routes_page_are_named()
    {
        var spoken = Spoken("v2_mfd_data_route");
        foreach (var key in new[] { "Previous button", "Next button", "Scroll down button", "Scroll up button" }) Assert.Single(spoken, key);
        Assert.Equal(spoken.IndexOf("Previous button") + 1, spoken.IndexOf("Next button"));
    }

    // The window turns a flight plan itself (Page Up and Page Down): its own pair is no row.
    [Fact]
    public void A_flight_plans_own_scroll_keys_are_no_rows() =>
        Assert.DoesNotContain(Spoken("v2_mfd_active_fpln"), l => l.StartsWith("Scroll", StringComparison.Ordinal));

    [Fact]
    public void A_step_key_says_what_it_brought_up_and_which_of_how_many()
    {
        var one = PageLines("v2_mfd_data_stored_wpt_2of2");
        var two = PageLines("v2_mfd_data_stored_wpt_next");
        Assert.True(A350MfdPage.IsStepKey(one.Single(l => l.Spoken == "Next button")));
        Assert.Equal(new[] { "WPT IDENT: TST02, cyan", "WPT IDENT: 2/2, white" }, A350MfdPage.SteppedTo(one, two)!.Select(l => l.Spoken));
        Assert.Null(A350MfdPage.SteppedTo(one, one));
    }

    // MFD DATA PRINTER (2.0.0, nothing ticked): a rectangle check box holds no text, its name is its row's and the title above its
    // column; Enter clicks the box.
    [Fact]
    public void The_printer_pages_check_boxes_read_with_their_row_and_title()
    {
        var lines = PageLines("v2_mfd_data_printer");
        var spoken = lines.Select(l => l.Spoken).ToList();
        Assert.Contains("F-PLN INIT PRINT * button", spoken);
        Assert.Contains("PRE-FLIGHT PRINT * button, grey", spoken);
        Assert.Contains("SEC3 PRINT * button, grey", spoken);
        Assert.Contains("AUTO PRINT ON RECEPTION: F-PLN INIT check box, not checked", spoken);
        Assert.Contains("AUTO PRINT ON RECEPTION: T.O DATA check box, not checked", spoken);
        Assert.Contains("AUTO PRINT ON RECEPTION: WIND DATA check box, not checked", spoken);
        Assert.Contains("AUTO PRINT: PRE-FLIGHT check box, not checked", spoken);
        Assert.Contains("AUTO PRINT: IN-FLIGHT check box, not checked", spoken);
        Assert.Contains("AUTO PRINT: POST-FLIGHT check box, not checked", spoken);
        // The label beside its box is the box's alone; the one beyond a button stays that row's too.
        Assert.Contains("F-PLN INIT, white", spoken);
        Assert.DoesNotContain("F-PLN INIT F-PLN INIT, white", spoken);
        Assert.Contains("PRE-FLIGHT, white", spoken);
        var box = lines.Single(l => l.Spoken.StartsWith("AUTO PRINT ON RECEPTION: T.O DATA", StringComparison.Ordinal));
        AssertNear(691, box.ClickX);
        AssertNear(335, box.ClickY);
    }

    // Live 2026-10-30: a box ticked reads checked (its cross a cyan stroke).
    [Fact]
    public void A_pressed_printer_check_box_changes_its_state()
    {
        var spoken = Spoken("v2_mfd_data_printer_ticked");
        Assert.Contains("AUTO PRINT ON RECEPTION: F-PLN INIT check box, checked", spoken);
        Assert.Contains("AUTO PRINT ON RECEPTION: T.O DATA check box, not checked", spoken);
        // The report boxes take no press while their PRINT keys are grey (a click left it as it was, live).
        Assert.Contains("AUTO PRINT: PRE-FLIGHT check box, not checked", spoken);
    }

    // POSITION/NAVAIDS' two rectangle check boxes are never drawn: they are no lines.
    [Fact]
    public void A_rectangle_check_box_never_drawn_is_no_line()
    {
        Assert.DoesNotContain(PageLines("v2_mfd_position_navaids"), l => l.Spoken.Contains("check box", StringComparison.Ordinal));
    }

    // With the ADFs shown, each has a BFO box with its label in it (live 2026-12-25; they read "ADF 1" and "FREQ").
    [Fact]
    public void A_check_box_with_its_label_in_it_takes_that_and_its_receiver()
    {
        var spoken = Spoken("v2_mfd_position_navaids_ils");
        Assert.Contains("ADF 1: BFO check box, not checked", spoken);
        Assert.Contains("ADF 2: BFO check box, not checked", spoken);
        Assert.DoesNotContain(spoken, l => l.StartsWith("BFO", StringComparison.Ordinal));
        Assert.Contains("IDENT: IDBR, cyan", spoken);
    }

    // ATC COM's REQUEST pages (live 2026-10-30, nothing sent; 2.0.0's DEPARTURE REQUEST): each template's boxes are among many hidden
    // ones, whose rectangles cover the labels; a box is on the screen when framed, named by the text on its left or by the words that
    // share it.
    [Theory]
    [InlineData("v2_mfd_atc_departure_request", new[] { "GATE: required, amber", "D-ATIS CODE: required, amber", "Delete request button" })]
    [InlineData("v2_mfd_atc_departure_request_filled", new[] { "GATE: A12, cyan", "D-ATIS CODE: K, cyan", "Delete request button" })]
    public void A_request_templates_boxes_read_by_their_own_words(string fixture, string[] expected)
    {
        var spoken = Spoken(fixture);
        foreach (var line in expected)
            Assert.Contains(line, spoken);
        Assert.DoesNotContain(spoken, l => l.StartsWith("Field:", StringComparison.Ordinal));
    }

    // The DEPARTURE REQUEST form keeps its GATE box twice in the draw, one over the other (elements at 266,199): one line.
    [Fact]
    public void A_request_box_kept_twice_in_the_draw_is_one_line()
    {
        var spoken = Spoken("v2_mfd_atc_departure_request");
        Assert.Single(spoken, l => l.StartsWith("GATE:", StringComparison.Ordinal));
        Assert.Single(spoken, l => l.StartsWith("D-ATIS CODE:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_request_template_with_no_entry_of_its_own_says_what_it_holds()
    {
        var spoken = Spoken("v2_mfd_atc_departure_request");
        Assert.Contains("DEPARTURE REQUEST, white", spoken);
        Assert.Contains("(NO NOTIFICATION REQUIRED), white", spoken);
        Assert.Contains("XFR TO MAILBOX button, grey", spoken);
    }

    // A real D-ATIS (Hoppie, VCBI, live 2026-10-30): the airport's box keeps its name, the time beside it is a line of its own.
    [Fact]
    public void A_received_atis_says_its_time_apart_from_its_airport()
    {
        var spoken = Spoken("v2_mfd_atc_datis_received_list");
        Assert.Contains("Airport: OMDB, cyan", spoken);
        Assert.Contains("- 0217Z, white", spoken);
        Assert.Contains("UPDATE OR PRINT button", spoken);
    }

    // The RECEIVED page draws over the list's boxes, which stay in the draw with no frame: its text is the message's, no box's.
    [Fact]
    public void A_box_with_no_frame_holds_no_text()
    {
        var lines = PageLines("v2_mfd_atc_datis_received");
        Assert.Contains(lines, l => l.Kind == "text" && l.Spoken == "WIND 090 AT 4. CAVOK. TEMP 16,, white");
        Assert.DoesNotContain(lines, l => l.Kind == "field");
    }

    // New York's ATIS on two pages (live 2026-12-25): the page keys stood between the first lines of the text, and the count read as "PGE"
    // and a key "1/2 button", which pressed does nothing.
    [Theory]
    [InlineData("v2_mfd_atc_datis_two_pages", "KJFK JOHN F KENNEDY INTL, white", "ASSESSMENT IS ONGOING. ADVS ON, white", "PGE 1/2, white")]
    [InlineData("v2_mfd_atc_datis_received", "OMDB DUBAI INTL ARPT, INFO, white", "PAPA., white", "PGE 1/1, white")]
    public void A_received_atis_reads_whole_then_its_count_and_its_page_keys(string fixture, string first, string last, string count)
    {
        var lines = PageLines(fixture);
        var spoken = lines.Select(l => l.Spoken).ToList();
        int from = spoken.IndexOf(first), to = spoken.IndexOf(last);
        Assert.Equal(spoken.IndexOf("PREVIOUS tab") + 1, from);
        Assert.All(lines.Skip(from).Take(to - from + 1), l => Assert.Equal("text", l.Kind));
        Assert.Equal(new[] { count, "Page up button", "Page down button", "RETURN TO LIST button" }, spoken.Skip(to + 1).Take(4));
        Assert.Equal("Page down button", A350MfdPage.PagingKey(lines, down: true)?.Spoken);
        Assert.Equal("Page up button", A350MfdPage.PagingKey(lines, down: false)?.Spoken);
    }

    [Fact]
    public void The_atc_datis_page_names_its_airports_and_its_keys_only_by_their_own_words()
    {
        var spoken = Spoken("v2_mfd_atc_datis");
        Assert.Contains("Airport: EDHI, cyan", spoken);
        Assert.Contains("Airport: LFBO, cyan", spoken);
        Assert.Contains("SEND REQUEST button", spoken);       // the flight number in the header is no column of these keys
        Assert.DoesNotContain(spoken, l => l.Contains("DLH350 SEND", StringComparison.Ordinal) || l.Contains("DLH350 AUTO", StringComparison.Ordinal));
    }

    // Two airports with a received ATIS (OMDB and OTHH, live 2026-12-24): each has an UPDATE OR PRINT and a >>> key, and each took the
    // ATIS's text left of it into its name, read just before ("- 1228Z UPDATE OR PRINT", "DP 10. QNH 1020. TRL 150. CTN, INC >>>").
    [Fact]
    public void Each_of_two_received_atis_reads_once_and_its_keys_by_their_own_words()
    {
        var lines = Spoken("v2_mfd_datis_two_airports");
        Assert.Equal(2, lines.Count(l => l == "UPDATE OR PRINT button"));
        Assert.Equal(2, lines.Count(l => l == ">>> button"));
        Assert.Single(lines, l => l.Contains("1116Z", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("1228Z", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("TRL 150. ADVS ON INITIAL CTC", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("DP 10. QNH 1020", StringComparison.Ordinal));
        // Each airport stands before its own ATIS and keys.
        int omdb = lines.IndexOf("Airport: OMDB, cyan"), othh = lines.IndexOf("Airport: OTHH, cyan"), oedf = lines.IndexOf("Airport: OEDF, cyan");
        Assert.True(omdb >= 0 && omdb < lines.IndexOf("UPDATE OR PRINT button") && lines.IndexOf(">>> button") < othh, string.Join(" | ", lines));
        Assert.True(othh < lines.LastIndexOf("UPDATE OR PRINT button") && lines.LastIndexOf(">>> button") < oedf, string.Join(" | ", lines));
    }

    // The notepad (KCCU NOTEPAD, Alt+N in the window; live 2026-10-30, recorded on 2.0.0 on 2026-12-25): open, a light bar named NOTE PAD
    // is painted across the scratchpad's row, over CLEAR INFO and the FMS message, with its own box, a key for the saved notes and a key
    // that closes it.
    [Fact]
    public void An_open_notepad_reads_as_its_field_and_its_keys_and_hides_what_it_covers()
    {
        var lines = PageLines("v2_mfd_notepad_open");
        var spoken = lines.Select(l => l.Spoken).ToList();
        var note = lines.Single(l => l.Spoken.StartsWith("Notepad: GATE B2", StringComparison.Ordinal));
        Assert.Equal("field", note.Kind);
        AssertNear(414, note.ClickX, 10);
        AssertNear(979.5f, note.ClickY, 1);
        Assert.Equal(new[] { "Saved notes button", "Close notepad button" }, spoken.TakeLast(2));
        Assert.DoesNotContain(spoken, l => l.Contains("CLEAR", StringComparison.Ordinal) || l.Contains("NOTE", StringComparison.Ordinal)
            || l.StartsWith("Scratchpad", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Kind == "scratchpad");
    }

    [Fact]
    public void The_saved_notes_read_after_the_notepad_oldest_first_each_one_a_key()
    {
        var lines = PageLines("v2_mfd_notepad_list");
        var spoken = lines.Select(l => l.Spoken).ToList();
        int note = spoken.FindIndex(l => l.StartsWith("Notepad: QNH 1021", StringComparison.Ordinal) && l.EndsWith(", menu open", StringComparison.Ordinal));
        Assert.True(note >= 0, string.Join(" | ", spoken));
        Assert.Equal(new[] { "STAND B1QNH 1021 button", "CLR button", "GATE button", "QNH 1021 button" }, spoken.Skip(note + 1).Take(4));
        Assert.All(lines.Skip(note + 1).Take(4), l => Assert.Equal("menuitem", l.Kind));
    }

    [Fact]
    public void A_note_being_typed_is_read_in_its_box()
    {
        Assert.Contains(Spoken("v2_mfd_notepad_typing"), l => l.StartsWith("Notepad: BCDEFGHIJKLMNOPQRSTUVWXYZ0123", StringComparison.Ordinal));
    }

    // DATA/WAYPOINT's NEW WPT (live 2026-10-30): the slashes and dashes between its boxes are no labels; each box takes its heading above.
    [Fact]
    public void A_new_waypoints_boxes_read_under_their_headings()
    {
        var spoken = Spoken("v2_mfd_data_new_wpt");
        Assert.Contains("WPT IDENT: none, cyan", spoken);
        Assert.Contains("LAT: none, cyan", spoken);
        Assert.Contains("LONG: none, cyan", spoken);
        Assert.Contains("DIST: none NM, cyan", spoken);
        Assert.DoesNotContain(spoken, l => l.StartsWith("/:", StringComparison.Ordinal) || l.StartsWith("-:", StringComparison.Ordinal) || l.Contains(" /:", StringComparison.Ordinal) || l.Contains(" -:", StringComparison.Ordinal));
        Assert.DoesNotContain(spoken, l => l.StartsWith("/", StringComparison.Ordinal) || l.Contains(" / ", StringComparison.Ordinal));
        // PLACE/BRG/DIST's, and both of PLACE-BRG/PLACE-BRG's.
        Assert.Equal(new[] { "PLACE: none, cyan", "BRG: none°, cyan", "DIST: none NM, cyan", "PLACE 2: none, cyan", "BRG 2: none°, cyan", "PLACE 3: none, cyan", "BRG 3: none°, cyan" },
            spoken.SkipWhile(l => !l.StartsWith("PLACE", StringComparison.Ordinal)).Take(7));
    }

    // DATA/NAVAID's NEW NAVAID (live 2026-12-25): the aircraft draws LAT alone before a position's two boxes.
    [Fact]
    public void A_new_navaids_second_position_box_is_its_longitude()
    {
        // Under the open CLASS list its name is covered, and it is not the tab's either.
        Assert.DoesNotContain(Spoken("v2_mfd_data_new_navaid_class_list"), l => l.StartsWith("PILOT STORED NAVAIDS:", StringComparison.Ordinal));
        Assert.Contains(Spoken("v2_mfd_vert_rev_spd"), l => l.StartsWith("SPD: ", StringComparison.Ordinal));
        var spoken = Spoken("v2_mfd_data_new_navaid");
        int at = spoken.IndexOf("LAT: none, cyan");
        Assert.True(at >= 0, string.Join(" | ", spoken));
        Assert.Equal("LONG: none, cyan", spoken[at + 1]);
        Assert.Single(spoken, "LAT: none, cyan");
    }

    // Its stored list, and the confirmation over DELETE STORED WPT, whose CONFIRM key stands partly on the next key (live 2026-10-30).
    [Fact]
    public void A_key_drawn_over_another_keeps_its_own_text()
    {
        var spoken = Spoken("v2_mfd_data_delete_wpt");
        Assert.Contains("DELETE STORED WAYPOINT ?, white", spoken);
        Assert.Contains("CONFIRM * button", spoken);
        Assert.Contains("CANCEL button", spoken);
        Assert.Contains("DELETE ALL * STORED WPTs button, grey", spoken);
    }

    // POSITION/TIME (live 2026-10-30; 2.0.0 at EDHI): a closed pop-up's rectangle lay over the time marker's headings, and two MODIFY
    // keys in one column are told apart by their rows.
    [Fact]
    public void The_time_page_names_its_time_markers_and_its_modify_keys()
    {
        var spoken = Spoken("v2_mfd_position_time");
        Assert.Contains("UTC: none, cyan", spoken);
        Assert.Contains("REMAINING TIME: none, cyan", spoken);
        Assert.Contains("TEXT: none, grey", spoken);
        Assert.Contains("AURAL ALERT check box, not checked", spoken);
        Assert.Contains("UTC 2: none, cyan", spoken);
        Assert.Contains("REMAINING TIME 3: none, cyan", spoken);
        Assert.Contains("TEXT 2: none, grey", spoken);
        Assert.Contains("BLOCK TIME MODIFY button", spoken);
        Assert.Contains("FLIGHT TIME MODIFY button", spoken);
        Assert.DoesNotContain(spoken, l => l.StartsWith("Field", StringComparison.Ordinal) || l.StartsWith("check box", StringComparison.Ordinal));
    }

    // OMDB, 2026-12-25: a time marker 20 minutes ahead, and the page's own clock, drawn in five parts.
    [Fact]
    public void A_time_marker_and_the_clock_read_whole()
    {
        var spoken = Spoken("v2_mfd_time_marker");
        Assert.Contains(spoken, l => l.StartsWith("UTC: 08:43:50", StringComparison.Ordinal));
        Assert.Contains("UTC: 09:03:40, cyan", spoken);
        Assert.Contains("TEXT: none, cyan", spoken);
        Assert.Contains("TEXT 2: none, grey", spoken);
        Assert.Equal(new[] { "AURAL ALERT", "AURAL ALERT 2", "AURAL ALERT 3" },
            spoken.Where(l => l.Contains(" check box", StringComparison.Ordinal) && l.StartsWith("AURAL", StringComparison.Ordinal)).Select(l => l.Split(" check box")[0]));
        Assert.Contains("UTC DIFF H 2: none, cyan", spoken);   // OTHH's, after OMDB's
        // The other pages' boxes keep their names: GNSS's SELECTED stands twice, under two headings.
        Assert.Equal(2, Spoken("v2_mfd_position_gnss").Count(l => l.StartsWith("SELECTED check box", StringComparison.Ordinal)));
    }

    // DATA/AIRPORT, a runway picked from its airport's list (OTHH 34L, 2026-12-25): the keys beside its number bring the others.
    [Fact]
    public void An_airports_runway_has_its_page_and_its_step_keys()
    {
        var spoken = Spoken("v2_mfd_data_rwy_34l");
        foreach (var l in new[] { "RWY: 34L; 3/4, green", "Previous button", "Next button", "LAT/LONG: 25°15.3N/051°36.3E, green", "ELEVATION: 66 FT, green",
            "LENGTH: 4250 M; CRS: 341°, green", "LS IDENT: HJJ, green", "RWY LIST button" })
            Assert.Contains(l, spoken);
    }

    // Its local time table: the hours and minutes boxes under UTC DIFF, each named by the unit right of it.
    [Fact]
    public void The_time_page_names_its_local_time_table()
    {
        var spoken = Spoken("v2_mfd_position_time");
        Assert.Contains("ARPT: EDHI, cyan", spoken);
        // Two airports, their boxes told apart by number.
        foreach (string box in new[] { "UTC DIFF H", "UTC DIFF MIN", "UTC DIFF H 2", "UTC DIFF MIN 2" })
            Assert.Single(spoken, l => l == box + ": none, cyan");
        Assert.Contains("LOCAL TIME none, LOCAL ETA AT DEST (white), green", spoken);
        Assert.Contains("LFBO: LOCAL TIME none, LOCAL ETA none, green", spoken);
    }

    // Its other airports are boxes under keys of the same rectangle: boxes a pilot types into, so fields, empty or not.
    [Fact]
    public void The_closest_airports_other_airport_boxes_take_an_entry()
    {
        var lines = PageLines("v2_mfd_closest_airports");
        var first = lines.Single(l => l.Spoken == "OTHER ARPT: empty");
        Assert.Equal("field", first.Kind);
        Assert.Equal(648, first.ClickY);
        Assert.Contains(lines, l => l.Spoken == "OTHER ARPT 2: empty" && l.ClickY == 704);
        Assert.Contains(lines, l => l.Spoken == "OTHER ARPT 3: empty" && l.ClickY == 762);
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("OTHER ARPT button", StringComparison.Ordinal));
    }

    // A frame can hold a text twice at one place (the F-PLN INFO pages' first frame, live 2026-10-30): it is one text on the screen.
    [Fact]
    public void A_text_drawn_twice_in_one_place_reads_once()
    {
        var once = Load("v2_mfd_closest_airports");
        var spoken = Read(once with { Texts = once.Texts.Concat(once.Texts).ToList() }).Select(l => l.Spoken).ToList();
        Assert.Equal(Spoken("v2_mfd_closest_airports"), spoken);
        Assert.Contains("RETURN button", spoken);
        Assert.Contains("EFF WIND 5: 000 KT, cyan", spoken);
    }

    // CLOSEST AIRPORTS (F-PLN INFO; live 2026-10-30): the table's values under their headings; EFF WIND is its boxes' column, down to the
    // other airports' boxes far below the heading.
    [Fact]
    public void The_closest_airports_table_reads_under_its_headings()
    {
        var spoken = Spoken("v2_mfd_closest_airports");
        Assert.Contains("DIST 0 NM, BRG 095°, UTC none, EFOB none T, green", spoken);
        Assert.Contains("DIST 10 NM, BRG 063°, UTC none, EFOB none T, green", spoken);
        Assert.Contains("EFF WIND 1: 000 KT, cyan", spoken);
        Assert.Contains("EFF WIND 7: 000 KT, cyan", spoken);
        Assert.DoesNotContain(spoken, l => l.StartsWith("Field", StringComparison.Ordinal));
    }

    // FIX INFO (F-PLN INFO; live 2026-12-25): each meeting with the flight plan under its box's name, its values under their headings.
    [Fact]
    public void Fix_infos_meetings_with_the_flight_plan_are_named()
    {
        var spoken = Spoken("v2_mfd_fix_info_filled");
        Assert.Contains("REF IDENT: NABIX, cyan", spoken);
        Assert.Contains("RADIAL: 180°, cyan", spoken);
        Assert.Contains("RADIAL: UTC none, DIST none NM, ALT none, green", spoken);
        Assert.Contains("RADIAL 2: UTC none, DIST none, ALT none, green", spoken);
        Assert.Contains("RADIUS: UTC none, DIST 56 NM, ALT FL 000, green", spoken);
        Assert.Contains("ABEAM: UTC none, DIST 273 NM, ALT FL 000, green", spoken);
        Assert.DoesNotContain(spoken, l => l.StartsWith("UTC", StringComparison.Ordinal) || l.StartsWith("ABEAM,", StringComparison.Ordinal) || l == "ABEAM, white");
        Assert.True(spoken.IndexOf("RADIUS: 10 NM, cyan") < spoken.IndexOf("RADIUS: UTC none, DIST 56 NM, ALT FL 000, green"), string.Join(" | ", spoken));
    }

    // On the F-PLN the list lies over the plan's rows, and with eleven notes well above its box: the aircraft draws five of them, as high up
    // as if it drew all (live 2026-12-25). They read together after the box, the keys and rows beside them as they were.
    [Fact]
    public void A_long_list_of_notes_over_the_flight_plan_reads_together_after_its_box()
    {
        var spoken = Spoken("v2_mfd_notepad_list_fpln");
        int note = spoken.FindIndex(l => l.StartsWith("Notepad: FL 220", StringComparison.Ordinal) && l.EndsWith(", menu open", StringComparison.Ordinal));
        Assert.True(note >= 0, string.Join(" | ", spoken));
        Assert.Equal(new[] { "STAND B1QNH 1021 button", "CLR button", "GATE button", "QNH 1021 button", "GATE A6 button", "Saved notes button",
            "Close notepad button" }, spoken.Skip(note + 1));
        Assert.Contains("INIT button", spoken);
        Assert.Contains("F-PLN INFO button", spoken);
    }

    // ATC COM's pages have no scratchpad box: the open notepad's bar and empty box still cover CLEAR INFO and the message (live 2026-10-30).
    [Fact]
    public void An_open_notepad_on_a_page_with_no_box_says_so_and_still_covers_the_message()
    {
        var spoken = Spoken("v2_mfd_notepad_atc");
        Assert.Contains("Notepad open, no box on this page", spoken);
        Assert.DoesNotContain(spoken, l => l.Contains("CLEAR INFO", StringComparison.Ordinal) || l.Contains("NOTE", StringComparison.Ordinal)
            || l.StartsWith("Scratchpad", StringComparison.Ordinal));
    }

    // Closed, its close key is there but draws nothing and takes no press (live 2026-10-30): no line.
    [Fact]
    public void A_closed_notepad_is_no_line()
    {
        var spoken = Spoken("v2_mfd_atc_request");
        Assert.Contains("CLEAR INFO button", spoken);
        Assert.DoesNotContain(spoken, l => l.Contains("otepad", StringComparison.Ordinal) || l.Contains("Saved notes", StringComparison.Ordinal));
    }

    // The notepad as 2.0.0 draws it, on the first officer's MFD (live 2026-12-22, parked at TJSJ; KCCU NOTEPAD pressed once on
    // DATA/STATUS): its empty box and its two keys, over CLEAR INFO and the scratchpad's message.
    [Fact]
    public void An_open_empty_notepad_reads_as_its_box_and_its_two_keys()
    {
        var lines = A350MfdFixtures.Lines("v2_mfd_fo_notepad_empty", side: 1);
        var spoken = lines.Select(l => l.Spoken).ToList();
        Assert.Equal(new[] { "Notepad: empty", "Saved notes button", "Close notepad button" }, spoken.TakeLast(3));
        Assert.Equal("field", lines[^3].Kind);
        Assert.DoesNotContain(spoken, l => l.Contains("CLEAR", StringComparison.Ordinal) || l.StartsWith("Scratchpad", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Kind is "scratchpad" or "message");
        // The same page with the key pressed again: CLEAR INFO and the message are back, the notepad's lines gone.
        var closed = A350MfdFixtures.Spoken("v2_mfd_fo_notepad_closed", side: 1);
        Assert.Equal(new[] { "CLEAR INFO button", "Scratchpad: D-ATIS RECEIVED, white" }, closed.TakeLast(2));
        Assert.DoesNotContain(closed, l => l.Contains("otepad", StringComparison.Ordinal) || l.Contains("Saved notes", StringComparison.Ordinal));
    }

    // The checklists have no scratchpad box (live 2026-12-22, C/L MENU on the first officer's MFD): the open notepad says so, in
    // place of CLEAR INFO and the message.
    [Fact]
    public void An_open_notepad_on_the_checklists_says_it_has_no_box()
    {
        var spoken = A350MfdFixtures.Spoken("v2_mfd_fo_notepad_checklists", side: 1);
        Assert.Equal(A350MfdPage.NotepadNoBox, spoken[^1]);
        Assert.DoesNotContain(spoken, l => l.Contains("CLEAR", StringComparison.Ordinal) || l.StartsWith("Scratchpad", StringComparison.Ordinal));
    }

    // What the MFD window says after its Alt+N (the KCCU's NOTEPAD key) is read from the page: open with its box, open on a page
    // with no box, closed; a screen with no lines (dark, no draw) gives no answer.
    [Theory]
    [InlineData("v2_mfd_fo_notepad_empty", true)]
    [InlineData("v2_mfd_fo_notepad_checklists", true)]
    [InlineData("v2_mfd_fo_notepad_closed", false)]
    public void A_page_says_whether_its_notepad_is_open(string fixture, bool open)
    {
        Assert.Equal(open, A350MfdPage.NotepadOpen(A350MfdFixtures.Lines(fixture, side: 1)));
    }

    [Fact]
    public void A_screen_with_no_lines_does_not_say_whether_its_notepad_is_open()
    {
        Assert.Null(A350MfdPage.NotepadOpen(Array.Empty<MfdLine>()));
    }

    // The open notepad covers the scratchpad's row, the FMS message with it: the page under it reads as an empty scratchpad, so
    // the message is said again once the closed notepad shows it (A350MfdWindowMessagesTests has why that stays).
    [Fact]
    public void The_message_line_under_an_open_notepad_reads_as_an_empty_scratchpad()
    {
        Assert.Equal("Scratchpad: empty", A350MfdPage.Scratchpad(A350MfdFixtures.Lines("v2_mfd_fo_notepad_empty", side: 1)));
        Assert.Equal("Scratchpad: D-ATIS RECEIVED, white", A350MfdPage.Scratchpad(A350MfdFixtures.Lines("v2_mfd_fo_notepad_closed", side: 1)));
    }

    // Every other 2.0.0 capture has the notepad closed (A350MfdShapesTests: no bar on any): no page's own lines read as an open one.
    [Fact]
    public void No_page_with_the_notepad_closed_reads_as_open()
    {
        Assert.All(A350MfdFixtures.All().Where(f => f != "v2_mfd_dark" && !f.StartsWith("v2_mfd_notepad_", StringComparison.Ordinal)),
            f => Assert.Equal(false, A350MfdPage.NotepadOpen(A350MfdFixtures.Lines(f))));
    }

    [Fact]
    public void The_scratchpads_message_never_names_a_key_with_no_text()
    {
        var spoken = Spoken("v2_mfd_atc_msg_record");
        Assert.Contains("Scratchpad: NAV ACCURACY UPGRADED, white", spoken);
        Assert.DoesNotContain(spoken, l => l.EndsWith("UPGRADED button", StringComparison.Ordinal) || l.EndsWith("DOWNGRADED button", StringComparison.Ordinal));
        Assert.Contains("ALL MSG button", spoken);
    }

    // ATC COM's sixth tab, black on amber above the title bar (live 2026-10-30): a key, never the title's.
    [Fact]
    public void The_atc_emergency_tab_is_a_key_and_no_part_of_the_title()
    {
        var lines = PageLines("v2_mfd_atc_msg_record");
        Assert.Equal("MSG RECORD", lines.Single(l => l.Kind == "title").Spoken);
        var emer = lines.Single(l => l.Spoken == "EMER button, amber");
        AssertNear(735, emer.ClickX);
        AssertNear(77, emer.ClickY);
    }

    [Fact]
    public void A_label_drawn_with_its_colon_is_said_once()
    {
        Assert.Contains("NOTIFY TO ATC: none, cyan", Spoken("v2_mfd_atc_connect"));
    }

    [Fact]
    public void The_data_status_page_reads_as_lines()
    {
        var lines = Page("v2_mfd_data_status");
        Assert.Equal("FMS 1 menu, cyan", lines[0]);
        Assert.Equal("Flight number: DLH350, white", lines[1]);   // the header
        Assert.Equal(new[] { "ACTIVE button", "POSITION button", "SEC INDEX button", "DATA button" }, lines.Skip(2).Take(4));
        Assert.Contains("ACFT STATUS tab, selected", lines);
        Assert.Contains("FMS P/N tab", lines);
        Assert.Contains("IDLE: +0.0, green", lines);
        Assert.Contains("PERF: +0.0, green", lines);
        Assert.Contains("FUEL PENALTY: +000.0 %, cyan", lines);
        Assert.Contains("MODIFY button", lines);
        Assert.Contains("SWAP * button", lines);
        Assert.Contains("DELETE ALL * button", lines);
        Assert.Contains("CLEAR INFO button", lines);
        Assert.Contains("A350-900P / TRENT XWB-84, green", lines);
        Assert.Contains("NAV DATABASE: SJ6192002, green", lines);
        Assert.Equal("Scratchpad: NAV ACCURACY UPGRADED, white", lines[^1]);   // an FMS message shows in the scratchpad
    }

    // The INIT page before the company plan (2.0.0, a request pending): amber boxes are a required entry, dashes nothing yet.
    [Fact]
    public void Boxes_dashes_and_units_read_as_words()
    {
        var lines = Page("v2_mfd_init_cpny_request_pending");
        Assert.Contains("FLT NBR: required, amber", lines);
        Assert.Contains("FROM: required, grey", lines);
        Assert.Contains("ALTN: none, grey", lines);
        Assert.Contains("CRZ TEMP: none °C, grey", lines);
        Assert.Contains("TROPO: 36090 FT, cyan", lines);
    }

    // POSITION/NAVAIDS (RAD NAV on 1.2.8): IDENT, FREQ and CRS sit between the VOR 1 and VOR 2 columns and serve both, so each field
    // takes its column's header too; the LS fields have their own labels.
    [Fact]
    public void A_label_shared_by_two_columns_takes_each_columns_header()
    {
        var lines = Page("v2_mfd_position_navaids");
        Assert.Contains("VOR 1 IDENT: ALF, cyan", lines);
        Assert.Contains("VOR 2 IDENT: ALF, cyan", lines);
        Assert.Contains("VOR 1 FREQ: 115.80, cyan", lines);
        Assert.Contains("VOR 2 CRS: empty", lines);
        Assert.Contains("IDENT: empty", lines);
        Assert.Contains("FREQ/CHAN: empty", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Field:"));
    }

    // PARKING, recorded 2026-12-24 with the engines and the fuel pumps off: an open item's dot leader reads as a colon, as on the E/WD, and
    // the two the aircraft sensed (drawn green, with no leader) read as checked.
    [Fact]
    public void A_checklist_item_reads_without_its_dot_leader()
    {
        var lines = Page("v2_mfd_checklist_parking");
        Assert.Contains("PARKING BRAKE OR CHOCKS: SET check box, not checked", lines);
        Assert.Contains("WING LIGHTS: OFF check box, not checked", lines);
        Assert.Contains("ENGINES OFF check box, checked", lines);
        Assert.Contains("FUEL PUMPs OFF check box, checked", lines);
        Assert.Contains("C/L COMPLETE button", lines);
    }

    // Flown 2026-12-23: Taif's D-ATIS read "unreadable" for its first line, and each began with a brace the display does not draw.
    [Theory]
    [InlineData("{OETF TA\u0092IF RGNL ARPT, INFO INDIA.", "OETF TA'IF RGNL ARPT, INFO INDIA.")]
    [InlineData("{OETF TA\u00E2\u0080\u0099IF RGNL ARPT", "OETF TA'IF RGNL ARPT")]
    [InlineData("TA\u0019IF", "TA'IF")]
    [InlineData("1200\u0019", "1200\u0019")]      // no word round it: torn still
    [InlineData("F-PLN", "F-PLN")]
    public void A_typographic_apostrophe_is_no_torn_text(string drawn, string read) => Assert.Equal(read, A350MfdPage.AsDrawn(drawn));

    // LINE-UP and APPROACH, flown 2026-12-23: an open item is cyan, a done one green; the window says no colours, so ticked and
    // open read alike. They are check boxes on a page with C/L COMPLETE, and only there; its own keys stay buttons.
    [Fact]
    public void A_checklists_items_say_whether_they_are_done()
    {
        static MfdLine Key(string spoken) => new("button", spoken, 0, 0);
        var read = A350MfdPage.ChecklistItems(new List<MfdLine>
        {
            Key("BARO REF: blank (BOTH) button, cyan"), Key("SEAT BELTS ON button, green"), Key("RESET button"), Key("C/L COMPLETE button"),
        });
        Assert.Equal(new[] { "BARO REF: blank (BOTH), check box, not checked", "SEAT BELTS ON, check box, checked", "RESET, button", "C/L COMPLETE, button" },
            read.Select(A350MfdPage.Shown));
        var elsewhere = A350MfdPage.ChecklistItems(new List<MfdLine> { Key("SYS 1 button, green"), Key("DEP button, cyan") });
        Assert.All(elsewhere, l => Assert.Equal("button", l.Kind));
    }

    // C/L MENU parked at OMDB, 2026-12-24, COCKPIT PREPARATION and BEFORE START completed: their titles turn from cyan to grey. Grey on
    // any other key is a key that does nothing; here it is the only sign that a checklist is done, and Enter still presses it.
    [Fact]
    public void A_completed_checklists_title_says_so_and_can_be_pressed()
    {
        var lines = PageLines("v2_mfd_cl_menu_done");
        MfdLine Title(string text) => Assert.Single(lines, l => l.Spoken.StartsWith(text + " button", StringComparison.Ordinal));
        Assert.Equal("COCKPIT PREPARATION, button, completed", A350MfdPage.Shown(Title("COCKPIT PREPARATION")));
        Assert.Equal("BEFORE START, button, completed", A350MfdPage.Shown(Title("BEFORE START")));
        Assert.Equal("AFTER START, button", A350MfdPage.Shown(Title("AFTER START")));
        Assert.True(MSFSBlindAssist.Forms.A350.A350MfdWindow.Acts(Title("COCKPIT PREPARATION")));
        Assert.DoesNotContain(PageLines("v2_mfd_cl_menu"), l => l.Spoken.Contains("completed", StringComparison.Ordinal));
    }

    // COCKPIT PREPARATION with every item ticked, recorded 2026-12-24: a ticked item is drawn "GEAR PINS & COVERS : REMOVED", its leader
    // replaced by a spaced colon; it reads as the unticked one does, and the line to fill ("____") as blank.
    [Fact]
    public void A_ticked_checklist_item_reads_its_colon_unspaced()
    {
        var lines = Page("v2_mfd_checklist_ticked");
        Assert.Contains("GEAR PINS & COVERS: REMOVED check box, checked", lines);
        Assert.Contains("FUEL QUANTITY: blank KG check box, checked", lines);
        Assert.Contains("SIGNS ON/AUTO check box, checked", lines);
        Assert.Contains("BARO REF: blank (BOTH) check box, checked", lines);
        Assert.DoesNotContain(lines, l => l.Contains(" : "));
    }

    // The font draws a degree sign as "d" ("dC" is °C): HOLD's inbound course and PERF APPR's wind direction read it.
    [Fact]
    public void A_course_reads_its_degree_sign()
    {
        Assert.Contains("INBOUND CRS: 199°, yellow", Page("v2_mfd_hold_tmpy"));
        Assert.Contains("MAG WIND: none°, cyan", Page("v2_mfd_perf_appr"));
    }

    // ILS 30R at OMDB tuned (live 2026-12-25): the LS boxes read the ident, the frequency and the front course "F298" with its degree sign.
    [Fact]
    public void An_ils_tuned_reads_in_the_ls_boxes()
    {
        var lines = Page("v2_mfd_position_navaids_ils");
        Assert.Contains("CRS: F298°, cyan", lines);
        Assert.Contains("FREQ/CHAN: 110.90, cyan", lines);
        Assert.Contains("IDENT: IDBR, cyan", lines);
    }

    // SURV's DEFAULT SETTINGS asks to confirm (live 2026-10-28; the capture is the owner's question at the stand at KJFK, 2.0.0,
    // 2026-12-21 15:43): an open pop-up (a PopupDialog with its own texts) hides what was drawn under it, the ADS-B TRAFFIC box
    // and the DEFAULT SETTINGS key, whose places its CANCEL and CONFIRM * keys took (they read "ADS-B TRAFFIC: CANCEL OFF" and
    // "DEFAULT SETTINGS CONFIRM * button"); what is outside it reads.
    [Fact]
    public void An_open_pop_up_hides_what_it_covers()
    {
        var lines = Page("v2_mfd_surv_default_confirm");
        Assert.Contains("SELECT SURV DEFAULT SETTINGS?, white", lines);
        Assert.Single(lines, l => l == "CANCEL button");
        Assert.Single(lines, l => l == "CONFIRM * button");
        Assert.DoesNotContain(lines, l => l.Contains("ADS-B TRAFFIC") || l.Contains("DEFAULT SETTINGS CONFIRM") || l.StartsWith("DEFAULT SETTINGS", StringComparison.Ordinal));
        Assert.Contains("ADS-B RPTG: ON, selected, white, inop", lines);   // the transponder's, outside it, its name amber
        Assert.Contains("TA/RA check box, checked, unavailable", lines);
        Assert.Contains("SQWK: 2000, cyan", lines);
    }

    // That question stands right of the TCAS box, whose TA ONLY, ABV, STBY and BLW check boxes lie level with it, between the
    // question's row and its keys' row: read row by row, the four came between the question and CANCEL. A sighted pilot sees one
    // box, so the question and its two keys read together, where the question stands; what lies beside the box follows it.
    [Fact]
    public void A_question_reads_with_its_keys_whatever_lies_beside_it()
    {
        var lines = Page("v2_mfd_surv_default_confirm").ToList();
        int question = lines.IndexOf("SELECT SURV DEFAULT SETTINGS?, white");
        Assert.True(question >= 0);
        Assert.Equal(new[] { "CANCEL button", "CONFIRM * button" }, lines.Skip(question + 1).Take(2));
        Assert.Equal(new[] { "TA ONLY check box, not checked, unavailable", "ABV check box, not checked, unavailable",
            "STBY check box, not checked, unavailable", "BLW check box, not checked, unavailable" }, lines.Skip(question + 3).Take(4));
        Assert.Equal("NORM check box, checked, unavailable", lines[question - 1]);   // the box's rows above the question stay above it
    }

    // The owner's SURV page at the stand at KJFK (2026-12-21 01:36, after the Parking flow's reminders): he had pressed the
    // transponder's STBY, then the TCAS's STBY, and each time the aircraft asked its own question ("SELECT XPDR IN STBY?",
    // "SELECT TCAS IN STBY?", each with CANCEL and CONFIRM *), the second dialog drawn over the first at the same place, each
    // with a box of its own. A sighted pilot sees the one on top; the two read as one line, "SELECT XPDR IN STBY? SELECT TCAS
    // IN STBY?", the later dialog taken for the first's copy.
    [Fact]
    public void A_question_drawn_over_another_reads_alone()
    {
        var lines = Page("v2_mfd_surv_stby_confirm");
        Assert.Contains("SELECT TCAS IN STBY?, white", lines);
        Assert.Single(lines, l => l == "CANCEL button");
        Assert.Single(lines, l => l == "CONFIRM * button");
        Assert.DoesNotContain(lines, l => l.Contains("XPDR IN STBY", StringComparison.Ordinal));
        Assert.Contains("MODE: STBY", lines);                    // the transponder's own rows, outside the question
        Assert.Contains("STBY check box, not checked", lines);   // the TCAS's
    }

    // He pressed Enter on "MODE: STBY" and "nothing happens": the question opened some lines above, in the TAWS box's place, and
    // nothing took him to it. As a menu's first item, a question's first line is where the window moves as it opens.
    [Fact]
    public void The_window_moves_to_a_question_as_it_opens_and_only_then()
    {
        var page = PageLines("v2_mfd_surv_controls");
        var asked = PageLines("v2_mfd_surv_stby_confirm");
        int question = asked.ToList().FindIndex(l => l.Spoken == "SELECT TCAS IN STBY?, white");
        Assert.True(question >= 0);
        Assert.Equal(question, A350MfdPage.MenuJustOpened(page, asked));
        Assert.Equal(question, A350MfdPage.MenuJustOpened(Array.Empty<MfdLine>(), asked));   // shown as the window opens
        Assert.Null(A350MfdPage.MenuJustOpened(asked, asked));   // still asked: the pilot's place (on CONFIRM *) is kept
        Assert.Null(A350MfdPage.MenuJustOpened(asked, page));    // answered
    }

    // OTHH, 2026-12-24: CONFIRM * of SELECT XPDR IN STBY? left the window on "G/S MODE: OFF", the row number CONFIRM * had stood at.
    [Fact]
    public void An_answered_question_goes_back_to_the_row_it_was_asked_from()
    {
        var page = PageLines("v2_mfd_surv_controls").ToList();
        var asked = PageLines("v2_mfd_surv_stby_question").ToList();
        var answered = PageLines("v2_mfd_surv_xpdr_stby").ToList();
        int stby = page.FindIndex(l => l.Spoken.StartsWith("MODE: STBY", StringComparison.Ordinal));
        int confirm = asked.FindIndex(l => l.Popup && l.Spoken == "CONFIRM * button");

        var from = A350MfdPage.AskedFrom(null, page, asked, stby);
        from = A350MfdPage.AskedFrom(from, asked, asked, confirm);   // read again while it is shown
        Assert.Equal("MODE: STBY, selected, white", answered[A350MfdPage.QuestionJustClosed(asked, answered, confirm, from)!.Value].Spoken);
        Assert.Null(A350MfdPage.QuestionJustClosed(asked, asked, confirm, from));                        // still asked
        Assert.Null(A350MfdPage.QuestionJustClosed(asked, answered, asked.FindIndex(l => l.Kind == "field"), from));   // the pilot had left it
        Assert.Null(A350MfdPage.QuestionJustClosed(asked, PageLines("v2_mfd_surv_traffic"), confirm, from));   // another page came
        Assert.Null(A350MfdPage.AskedFrom(from, asked, answered, confirm));

        // A row the answer took away (ALT RPTG has no ON in standby): its own group's other row.
        int on = page.FindIndex(l => l.Spoken.StartsWith("ALT RPTG: ON", StringComparison.Ordinal));
        Assert.Equal("ALT RPTG: OFF, selected, white", answered[A350LinePlace.Of(page, on)!.In(answered)!.Value].Spoken);
    }

    // Live at Dubai, 2026-12-24: NABI3F picked in DEPARTURE's SID list, the cursor was on the page's last line.
    [Fact]
    public void Picking_from_a_list_goes_back_to_the_control_that_opened_it()
    {
        MfdLine Title(string t) => new("title", t, 300, 90);
        MfdLine Rwy(string state) => new("menu", "RWY combo box, " + state, 100, 300);
        MfdLine Sid(string state) => new("menu", "SID combo box, " + state, 200, 300);
        var item = new MfdLine("menuitem", "NABI3F button", 200, 400);
        var done = new MfdLine("button", "RETURN button", 60, 900);
        IReadOnlyList<MfdLine> open = new[] { Title("ACTIVE/F-PLN/DEPARTURE"), Rwy("menu closed"), Sid("menu open"), item with { ClickY = 330 }, item, done };
        IReadOnlyList<MfdLine> picked = new[] { Title("ACTIVE/F-PLN/DEPARTURE; TMPY, yellow"), Rwy("menu closed"), Sid("menu closed"), done };
        Assert.Equal(2, A350MfdPage.MenuJustClosed(open, picked, 4));
        Assert.Null(A350MfdPage.MenuJustClosed(open, picked, 5));      // the pilot had left the list
        Assert.Null(A350MfdPage.MenuJustClosed(open, open, 4));        // still open
        Assert.Null(A350MfdPage.MenuJustClosed(open, picked, null));
        Assert.Null(A350MfdPage.MenuJustClosed(open, new[] { Title("ACTIVE/F-PLN"), Sid("menu closed") }, 4));   // another page came
        var hanging = open.Where(l => l.Kind != "menu").ToList();
        Assert.Null(A350MfdPage.MenuJustClosed(hanging, picked, 2));   // a list no control opened
    }

    // Live at Dubai, 2026-12-25: CPNY F-PLN REPORT picked from F-PLN INFO's list closes it and nothing else; the pilot was left on DB410.
    [Fact]
    public void A_menu_that_names_no_opener_goes_back_to_the_line_it_was_opened_from()
    {
        var page = PageLines("v2_mfd_active_fpln");
        int key = page.ToList().FindIndex(l => l.Spoken.StartsWith("F-PLN INFO", StringComparison.Ordinal));
        Assert.True(key > 0);
        var open = page.Take(4).Concat(new[] { new MfdLine("menuitem", "ALTERNATE button", 439, 700), new MfdLine("menuitem", "CPNY F-PLN REPORT button", 439, 871) })
            .Concat(page.Skip(4)).ToList();
        var from = A350MfdPage.MenuFrom(null, page, open, key);
        from = A350MfdPage.MenuFrom(from, open, open, 5);   // read again while it is shown
        Assert.Null(A350MfdPage.MenuJustClosed(open, page, 5));
        Assert.Equal(key, A350MfdPage.MenuLeft(open, page, 5, from));
        Assert.Null(A350MfdPage.MenuLeft(open, page, 1, from));   // the pilot had left the list
        Assert.Null(A350MfdPage.MenuLeft(open, open, 5, from));   // still open
        Assert.Null(A350MfdPage.MenuLeft(open, PageLines("v2_mfd_surv_traffic"), 5, from));   // another page came
        Assert.Null(A350MfdPage.MenuFrom(from, open, page, 5));

        // A pop-up chosen from a waypoint's menu goes back to the waypoint.
        var asked = page.Append(new MfdLine("field", "INSERT NEXT WPT: none", 300, 500) { Popup = true }).ToList();
        Assert.Equal(key, A350MfdPage.QuestionJustClosed(asked, page, asked.Count - 1, A350MfdPage.AskedFrom(null, open, asked, 5, from)));
    }

    // CLEARANCE's list on ATC COM REQUEST, DEPARTURE picked: its form comes up above the keys, and the pilot goes to its first line.
    [Fact]
    public void Picking_a_form_from_a_keys_list_goes_to_the_form()
    {
        var open = PageLines("v2_mfd_atc_request_list_open").ToList();
        var form = PageLines("v2_mfd_atc_departure_request");
        int picked = open.FindIndex(l => l.Kind == "menuitem");
        Assert.True(picked > 0);
        Assert.StartsWith("DEPARTURE REQUEST", form[A350MfdPage.MenuJustClosed(open, form, picked)!.Value].Spoken);
        Assert.Equal(open[picked - 1].ClickX, PageLines("v2_mfd_atc_request")[A350MfdPage.MenuJustClosed(open, PageLines("v2_mfd_atc_request"), picked)!.Value].ClickX);   // closed with nothing picked
    }

    // A question that takes another's place is a new one: the TCAS's drawn over the transponder's, and the transponder's shown
    // again once the TCAS's is answered.
    [Fact]
    public void The_window_moves_to_a_question_that_takes_anothers_place()
    {
        var tcas = PageLines("v2_mfd_surv_stby_confirm");
        int question = tcas.ToList().FindIndex(l => l.Spoken == "SELECT TCAS IN STBY?, white");
        var xpdr = tcas.Select((l, i) => i == question ? l with { Spoken = "SELECT XPDR IN STBY?, white" } : l).ToList();
        Assert.Equal(question, A350MfdPage.MenuJustOpened(xpdr, tcas));
        Assert.Equal(question, A350MfdPage.MenuJustOpened(tcas, xpdr));
    }

    // A revision pop-up has a box the pilot types into: what it reads changes under him, and his place is kept.
    [Fact]
    public void A_pop_up_typed_into_keeps_the_pilots_place()
    {
        var open = PageLines("v2_mfd_insert_next_wpt");
        var typed = open.Select(l => l.Popup ? l with { Spoken = l.Spoken + " X" } : l).ToList();
        Assert.Contains(open, l => l.Popup);
        Assert.Null(A350MfdPage.MenuJustOpened(open, typed));
    }

    // SURV CONTROLS (2.0.0, transponder on AUTO): a selector box's options each read with the header above the box and whether
    // selected (an unselected option is grey); a check box reads checked (a fill in its square) or not, grey while unavailable; the
    // squawk field takes the label above it.
    [Fact]
    public void Surv_controls_read_their_options_and_check_boxes()
    {
        var lines = Page("v2_mfd_surv_controls").ToList();
        Assert.Contains("TERR SYS: ON, selected, green", lines);
        Assert.Contains("TERR SYS: OFF", lines);
        Assert.Contains("G/S MODE: ON, selected, green", lines);
        Assert.Contains("WXR/PWS: AUTO, selected, green", lines);
        Assert.Contains("WXR/PWS: OFF", lines);
        Assert.Contains("MODE: AUTO, selected, green", lines);
        Assert.Contains("MODE: STBY", lines);
        Assert.Contains("ALT RPTG: OFF, selected, white", lines);
        Assert.Contains("SQWK: 2000, cyan", lines);
        Assert.Contains("STBY check box, not checked", lines);
        Assert.Contains("TA/RA check box, checked, green", lines);
        Assert.Contains("NORM check box, checked, green", lines);
        Assert.Contains("ELEVN check box, not checked, unavailable", lines);
        Assert.DoesNotContain(lines, l => l.Contains("ON OFF"));
        Assert.Equal(lines.IndexOf("TERR SYS: ON, selected, green") + 1, lines.IndexOf("TERR SYS: OFF"));   // a box reads together
    }

    // ACTIVE/F-PLN: the hidden revisions menu's rectangle covers the list and the header; it is a container, so each F-PLN row and the
    // POSITION key read on their own.
    [Fact]
    public void The_flight_plan_reads_row_by_row()
    {
        var lines = Page("v2_mfd_active_fpln");
        Assert.Contains("POSITION button", lines);
        Assert.Contains("IDEKO, green", lines);
        Assert.Contains("DISCONTINUITY, white", lines);
        Assert.Contains("NIE     N850  183° 22, green", lines);
        Assert.DoesNotContain(lines, l => l.Contains("DISCONTINUITY") && l.Contains("IDEKO"));
    }

    // The first waypoint's revisions menu open over the F-PLN (2.0.0): a menu item holds only what was drawn after it began
    // (DrawnElement.TextStart), never the list rows under it.
    [Fact]
    public void An_open_menu_reads_its_own_items_only()
    {
        var lines = Page("v2_mfd_fpln_revisions_first_wpt");
        Assert.Contains("FROM P.POS DIR TO button, grey", lines);
        Assert.Contains("INSERT NEXT WPT button", lines);
        Assert.Contains("DEPARTURE button, grey", lines);
        Assert.Contains("NEW DEST button", lines);
        Assert.Contains("HOLD button, grey", lines);
        Assert.Contains("DISCONTINUITY, white", lines);
        Assert.Contains("NEMOS         228° 13, green", lines);
    }

    // ACTIVE/F-PLN with the EDHI-LFBO plan (2.0.0): one line per waypoint with the leg into it (drawn just above its row), in the A380
    // window's grid (A350MfdFplnGridTests), dashes blank, the track's "d" a degree sign; only the rows above the destination bar (a
    // sighted pilot sees no more); the destination bar as one line.
    private static IReadOnlyList<string> FlightPlan() => Page("v2_mfd_fpln_route");

    [Fact]
    public void A_flight_plan_reads_one_line_per_waypoint_with_its_leg()
    {
        var lines = FlightPlan();
        Assert.Contains("EDHI                               00:00, green", lines);
        Assert.Contains("IDEKO, green", lines);
        Assert.Contains("NIE     N850  183° 22, green", lines);
        Assert.Contains("WRB     N850  183° 23, green", lines);
        Assert.Contains("DISCONTINUITY, white", lines);
    }

    [Fact]
    public void A_flight_plan_reads_only_what_shows_above_the_destination_bar()
    {
        var lines = FlightPlan();
        Assert.DoesNotContain(lines, l => l.Contains("LEBL") || l.Contains("ALTN F-PLN") || l.Contains("END OF F-PLN"));
        Assert.Single(lines, l => l.Contains("DISCONTINUITY"));
        Assert.Contains("Destination LFBO: time none, EFOB none T, distance 735 NM, green", lines);
        Assert.Contains("DEST button", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("FROM TIME") || l.Contains("183d"));
        Assert.Contains("CLEAR INFO button", lines);   // a hidden row's box reaches under the bottom keys
        Assert.Contains("Scratchpad: NAV ACCURACY UPGRADED, white", lines);
    }

    // Second review pass (2026-11-13): the destination bar's line took its colour from its first value that is not grey; with
    // nothing but grey there the whole page's read threw. The bar then reads as drawn, the destination's key still a key.
    [Fact]
    public void A_destination_bar_with_only_grey_figures_still_reads()
    {
        var plan = Load("v2_mfd_fpln_route");
        var grey = A350Rgba.Of("grey");
        var allGrey = plan with
        {
            Texts = plan.Texts.Select(t => t.X is >= 200 and < 560 && t.Y is >= 850 and < 860 ? t with { Colour = grey } : t).ToList(),
        };
        var lines = Read(allGrey).Select(l => l.Spoken).ToList();
        Assert.Contains(lines, l => l.Contains("LFBO", StringComparison.Ordinal));
        Assert.Contains("DEST button", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Destination LFBO:", StringComparison.Ordinal));
    }

    // POSITION/IRS (aligned): IRS 3's texts sit at y 437 and 439, a row is the texts near each other, wherever they fall. A
    // position's "d" is its degree sign.
    [Fact]
    public void A_row_is_texts_near_each_other_and_a_position_reads_degrees()
    {
        var lines = Page("v2_mfd_position_irs");
        Assert.Contains("IRS 3: NAV, 0.3 NM, green", lines);
        Assert.Contains("IRS ALIGNED ON GNSS POS: 53°32.3N/009°49.4E, green", lines);
    }

    // 2.0.0's INSERT NEXT WPT for IDEKO opens a pop-up in the revision menu's column (NextWaypointPopup, no rectangle of its own): its
    // entry field read the label of the F-PLN row under it on 1.2.8. The field takes the pop-up's title, and the row text it covers is gone.
    [Fact]
    public void An_insert_next_waypoint_popup_names_its_field_by_its_title()
    {
        var all = PageLines("v2_mfd_insert_next_wpt");
        var field = Assert.Single(all, l => l.Kind == "field" && l.Spoken.StartsWith("INSERT NEXT WPT FROM IDEKO", StringComparison.Ordinal));
        Assert.Equal("INSERT NEXT WPT FROM IDEKO: none, cyan", field.Spoken);
        Assert.DoesNotContain(all, l => l.Kind == "field" && l.Spoken.Contains("°:", StringComparison.Ordinal));
        Assert.Contains("CANCEL button", all.Select(l => l.Spoken));
    }

    // INSERT NEXT WPT's pop-up reads woven between the F-PLN rows by height (title, coordinates, entry field, CANCEL down the
    // column; live 2026-10-28): it reads together after the page title.
    [Theory]
    [InlineData("v2_mfd_insert_next_wpt", "INSERT NEXT WPT FROM: IDEKO, green", "INSERT NEXT WPT FROM IDEKO: none, cyan", "CANCEL button")]
    public void A_revision_pop_up_reads_together_after_the_page_title(string fixture, string title, string field, string cancel)
    {
        var lines = Page(fixture).ToList();
        int at = lines.IndexOf("ACTIVE/F-PLN");
        var popup = lines.Skip(at + 1).TakeWhile(l => !l.StartsWith("FROM ", StringComparison.Ordinal) && !l.Contains("(overfly)")).ToList();
        Assert.Equal(title, popup[0]);
        Assert.Contains(field, popup);
        Assert.Equal(cancel, popup[^1]);
    }

    [Fact]
    public void A_new_destination_pop_up_reads_together_after_the_page_title()
    {
        var lines = Page("v2_mfd_new_dest").ToList();
        int at = lines.IndexOf("ACTIVE/F-PLN");
        var popup = lines.Skip(at + 1).TakeWhile(l => !l.StartsWith("FROM ", StringComparison.Ordinal) && !l.Contains("(overfly)")).ToList();
        Assert.Equal("NEW DEST FROM: NABIX, green", popup[0]);
        Assert.Contains("NEW DEST FROM NABIX: none, cyan", popup);
        Assert.Equal("CANCEL button", popup[^1]);
    }

    // As a menu's first item when it opens, the pop-up's entry field when one opens (from the waypoint's revision menu,
    // where the pilot chose it): where the pilot types.
    [Fact]
    public void The_window_moves_to_a_pop_ups_field_as_it_opens()
    {
        var menu = PageLines("v2_mfd_fpln_revisions");
        var open = PageLines("v2_mfd_insert_next_wpt");
        int field = open.ToList().FindIndex(l => l.Kind == "field" && l.Spoken.StartsWith("INSERT NEXT WPT", StringComparison.Ordinal));
        Assert.True(field >= 0);
        Assert.Equal(field, A350MfdPage.MenuJustOpened(menu, open));
        Assert.Null(A350MfdPage.MenuJustOpened(open, open));   // already open: the pilot's place is kept
    }

    // Live 2026-10-28, AIRWAYS after VIA P570 TO ITURA: the page's VIA/TO list keeps text boxes for rows off the screen,
    // one under the INSERT key, which read "Field: INSERT". The key is drawn after (over) the box: the text is its.
    [Fact]
    public void A_key_drawn_over_a_hidden_list_box_keeps_its_text()
    {
        var lines = Page("v2_mfd_airways_typed");
        Assert.Contains("TMPY F-PLN button, yellow", lines);
        Assert.DoesNotContain(lines, l => l.Contains("Field:", StringComparison.Ordinal));
        Assert.Contains("VIA: P699, yellow", lines);
        Assert.Contains("TO: MOBUL, yellow", lines);
    }

    // ACTIVE/WIND, CRZ tab (2.0.0 at IDEKO): four rows of altitude, direction and speed boxes under the headers ALT and T.WIND read
    // "Field: none" twelve times on 1.2.8. A box with no label of its own takes its column's header, numbered by row.
    [Fact]
    public void A_table_of_boxes_takes_its_column_headers_by_row()
    {
        var lines = Page("v2_mfd_wind_crz");
        Assert.DoesNotContain(lines, l => l.StartsWith("Field:", StringComparison.Ordinal));
        Assert.Contains("CRZ WIND AT: IDEKO, cyan", lines);
        int first = lines.ToList().IndexOf("ALT 1: none, cyan");
        Assert.True(first >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "ALT 1: none, cyan", "T.WIND 1: none°, cyan", "T.WIND 1: none KT, cyan", "ALT 2: none, cyan" },
            lines.Skip(first).Take(4));
        Assert.Contains("T.WIND 4: none KT, cyan", lines);
    }

    // The levels are the first waypoint's to set; a later one draws them as plain text, which read "FL; 450, dimmed" (live 2026-12-26).
    [Fact]
    public void A_later_waypoints_wind_levels_read_under_their_heading_and_number()
    {
        var lines = Page("v2_mfd_wind_crz_next_wpt").ToList();
        int first = lines.IndexOf("ALT 1: FL 450, green");
        Assert.True(first >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "ALT 1: FL 450, green", "T.WIND 1: 309°, cyan", "T.WIND 1: 088 KT, cyan", "ALT 2: FL 390, green" }, lines.Skip(first).Take(4));
        Assert.Contains("ALT 4: FL 300, green", lines);
        Assert.Contains("ALT: FL 210, cyan", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("FL", StringComparison.Ordinal));
        Assert.Equal(5, lines.Count(l => l.StartsWith("ALT", StringComparison.Ordinal)));   // four levels and the cruise level: the heading is no line of its own
    }

    // Once CRZ is on a later waypoint the aircraft draws that waypoint's plain levels on every tab, first, under CLB's boxes: the boxes hide them
    // on the glass, and they read as lines of their own ("450", "FL; 300, dimmed", live 2026-12-26).
    [Fact]
    public void A_text_drawn_under_a_filled_box_is_not_read()
    {
        var lines = Page("v2_mfd_wind_clb_after_crz").ToList();
        int first = lines.IndexOf("ALT 1: FL 450, cyan");
        Assert.True(first >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "ALT 1: FL 450, cyan", "T.WIND 1: 309°, cyan", "T.WIND 1: 094 KT, cyan", "ALT 2: FL 340, cyan" }, lines.Skip(first).Take(4));
        Assert.Contains("ALT 4: 10000 FT, cyan", lines);
        Assert.DoesNotContain(lines, l => l.Contains("390") || l.Contains("300") || l.EndsWith("green", StringComparison.Ordinal));
    }

    // Which IRS's data the page shows: its key is filled lighter, with the cursor on another key too (live 2026-12-26).
    [Fact]
    public void The_key_of_what_the_page_shows_says_selected()
    {
        var lines = Page("v2_mfd_position_irs3_frozen");
        Assert.True(lines.Contains("IRS 3 button, selected"), string.Join(" | ", lines));
        Assert.Contains("IRS 1 button", lines);
        Assert.Contains("IRS 2 button", lines);
        Assert.Contains("UNFREEZE * IRS DATA button", lines);
        Assert.Single(lines, l => l.EndsWith("button, selected", StringComparison.Ordinal));
    }

    // The company's take-off data: FLEX's temperature, a plain text right of its check box, read as VR's ("VR: 139 KT, +72", live 2026-12-26).
    [Fact]
    public void A_value_beside_a_check_box_reads_under_its_name()
    {
        var lines = Page("v2_mfd_to_cpny_received").ToList();
        Assert.True(lines.Contains("VR: 139 KT, green"), string.Join(" | ", lines));
        int flex = lines.FindIndex(l => l.StartsWith("FLEX check box, checked", StringComparison.Ordinal));
        Assert.True(flex >= 0, string.Join(" | ", lines));
        Assert.Equal("FLEX: +72, green", lines[flex + 1]);
        Assert.Single(lines, l => l.Contains("+72"));
    }

    [Fact]
    public void The_window_moves_to_a_menu_as_it_opens_and_only_then()
    {
        var closed = Page("v2_mfd_active_fpln").Select(s => new MfdLine("text", s, 0, 0)).ToList();
        var open = PageLines("v2_mfd_fpln_revisions");
        int first = open.ToList().FindIndex(l => l.Kind == "menuitem");
        Assert.Equal(first, A350MfdPage.MenuJustOpened(closed, open));
        Assert.Null(A350MfdPage.MenuJustOpened(open, open));     // already open: the pilot's place is kept
        Assert.Null(A350MfdPage.MenuJustOpened(open, closed));   // closed
    }

    // Live 2026-10-28: a waypoint's revision menu read woven between the F-PLN rows, and its first item, FROM P.POS DIR TO, white in
    // the column-header band, was taken for a header and lost. The menu (UIFlightplanRevisionsMenu) is drawn at a fixed place and
    // names no waypoint: its items read together after the page title, as menu items (the window moves to the first when a menu
    // opens), and the rows stay readable.
    [Fact]
    public void A_waypoints_revision_menu_reads_whole_and_together()
    {
        var all = PageLines("v2_mfd_fpln_revisions");
        var lines = all.Select(l => l.Spoken).ToList();
        var items = new[]
        {
            "FROM P.POS DIR TO button", "INSERT NEXT WPT button", "DELETE * button", "DEPARTURE button, grey", "ARRIVAL button, grey",
            "OFFSET button", "OVERFLY * button", "HOLD button", "AIRWAYS button", "ENABLE ALTN * button", "NEW DEST button",
            "CONSTRAINTS button", "CMS button", "STEP ALTS button", "WIND button", "WHAT IF button, grey",
        };
        int first = lines.IndexOf(items[0]);
        Assert.True(first > 0, string.Join(" | ", lines));
        Assert.Equal(items, lines.Skip(first).Take(items.Length));
        Assert.Equal("ACTIVE/F-PLN", lines[first - 1]);
        Assert.All(all.Skip(first).Take(items.Length), l => Assert.Equal("menuitem", l.Kind));
        Assert.Contains("NIE     N850  183° 22, green", lines);
    }

    // A row of white headings over a row of values (DATA/STATUS's ACTIVE and SECOND database dates) reads each value with its heading.
    [Fact]
    public void Headings_over_values_read_each_value_with_its_heading()
    {
        var status = Page("v2_mfd_data_status");
        Assert.Contains("ACTIVE 26NOV-24DEC, SECOND 29OCT-26NOV, green", status);
        Assert.DoesNotContain(status, l => l.StartsWith("ACTIVE SECOND"));
    }

    // DEPARTURE's RWY LENGTH CRS and its EOSID FREQ/CHAN SID TRANS: a grey unit after its value (the font's "d" a degree sign); by
    // order when the counts match (LENGTH's value ends nearer CRS than LENGTH).
    [Fact]
    public void A_departures_headings_read_each_value_with_its_heading()
    {
        var departure = Page("v2_mfd_departure");
        Assert.Contains("RWY 30R, LENGTH 4350 M, CRS 303°, green", departure);
        Assert.Contains("EOSID NONE, FREQ/CHAN 110.90, SID NABI3F, TRANS NONE, green", departure);
        Assert.Contains("FROM: OMDB ILS IDBR, green", departure);
    }

    // A temporary revision (2.0.0's HOLD at IDEKO): the A350 draws temporary data yellow; a text's colour survives the row reading
    // (yellow read as white before).
    [Fact]
    public void A_temporary_revision_reads_yellow()
    {
        var lines = Page("v2_mfd_hold_tmpy");
        Assert.Contains("COMPUTED HOLD AT: IDEKO, yellow", lines);
        Assert.Contains("INBOUND CRS: 199°, yellow", lines);
        Assert.Contains("TMPY F-PLN button, yellow", lines);
    }

    // DEPARTURE in a temporary revision (live, runway 22 picked): the SID list reads one button per SID.
    [Fact]
    public void A_temporary_departure_reads_yellow_and_its_sids_as_keys()
    {
        var lines = Page("v2_mfd_departure_sid_list_tmpy");
        Assert.Contains("RWY 12R, LENGTH 4450 M, CRS 123°, yellow", lines);
        Assert.Contains("FROM: OMDB ILS IDBE, yellow", lines);
        Assert.Contains("ANVI5G button", lines);
        // Scrolled (Page Down): the list keeps nine, from the second to the last.
        Assert.Contains("SENP3G button", Page("v2_mfd_departure_sid_list_scrolled"));
        Assert.DoesNotContain("NONE button", Page("v2_mfd_departure_sid_list_scrolled"));
        Assert.Contains("TMPY F-PLN button, yellow", lines);
    }

    // The temporary F-PLN (2.0.0, a hold inserted at IDEKO): its rows yellow to its end, the discontinuity white as drawn.
    [Fact]
    public void A_temporary_flight_plan_reads_yellow_to_its_end()
    {
        var lines = Page("v2_mfd_fpln_tmpy_hold");
        Assert.Contains("HOLD R, yellow", lines);
        Assert.Contains("NIE     N850  183° 22, yellow", lines);
        Assert.Contains("DISCONTINUITY, white", lines);
        Assert.Contains("INSERT * TMPY button, amber", lines);
        // (Its END OF TMPY F-PLN row is drawn outside the list's clip, under the UNDO and INSERT TMPY keys: not on the screen.)
        Assert.DoesNotContain("END OF TMPY F-PLN, yellow", lines);
    }

    // The system selector at the page's head can still say SURV over a flight plan (live 2026-12-26, OMDB-OTHH, the arrival's TMPY F-PLN):
    // the plan's amber keys are keys, not surveillance functions out of work ("INSERT inop * TMPY inop").
    [Fact]
    public void A_temporary_flight_plan_under_a_SURV_selector_has_no_function_out_of_work()
    {
        var page = Load("v2_mfd_fpln_tmpy_hold");
        Assert.Contains(page.Texts, t => t.Text == "FMS 1" && t.Y < 60);
        var lines = Read(page with { Texts = page.Texts.Select(t => t.Text == "FMS 1" && t.Y < 60 ? t with { Text = "SURV" } : t).ToList() })
            .Select(l => l.Spoken).ToList();
        Assert.Contains("INSERT * TMPY button, amber", lines);
        Assert.DoesNotContain(lines, l => l.Contains("inop", StringComparison.Ordinal));
    }

    // The temporary F-PLN with EMER2F at OMDB (2026-12-25), the degree sign drawn as a lowercase d in the MFD's font. A row's colour is its
    // values'; an ident of another colour (the white TO waypoint in a yellow plan) says so once.
    [Fact]
    public void A_temporary_flight_plan_reads_its_symbols_and_colours()
    {
        var lines = Page("v2_mfd_fpln_tmpy_emer2f");
        Assert.Contains("ACTIVE/F-PLN; TMPY, yellow", lines);
        Assert.Contains("460     C299° 299° 1        FL004, yellow, ident white, ALT magenta", lines);
        Assert.Contains("DB586   EMER2F 242° 4   190  FL025, yellow, SPD magenta, ALT magenta", lines);
        Assert.Contains("GINLA   EMER2F 245° 9, yellow", lines);
        Assert.Contains("ERASE * TMPY button, amber", lines);
        Assert.Contains("INSERT * TMPY button, amber", lines);
    }

    // The active F-PLN with predictions (OMDB to OTHH, 2026-12-25): an altitude column can hold a constraint's star and the predicted
    // altitude, both read; a magenta star is a constraint predicted to be met, an amber one missed, said after the row's colour.
    // A ditto mark stays as drawn, as the A380 window's grid keeps it (question 13).
    [Fact]
    public void A_flight_plans_constraint_star_and_ditto_read_as_drawn()
    {
        var lines = Page("v2_mfd_fpln_predictions");
        Assert.Contains("DB586   NABI3F 242° 4   *220 *6060  00:02, green, SPD constraint met, ALT constraint met", lines);
        Assert.Contains("NABIX   NABI3F 271° 12  \"    FL197  00:09, green", lines);
        var arrival = Page("v2_mfd_fpln_final_predictions");
        Assert.Contains("EGNUG   TOSN2V 206° 12  250  *8860  00:34, green, ALT constraint met", arrival);
        Assert.Contains("MANUAL  TOSN2V 156° 0   *220 \"      00:38, green, SPD constraint met", arrival);
        Assert.Contains("(FLAP1)            3   \"    \"      00:39, green", arrival);
    }

    // After the 1.2.7 hotfix (live 2026-10-28) both MFDs opened on the CRASH REPORTING consent dialog (EULADialog) over DATA/STATUS:
    // its sentences were read woven into the page's lines. It hides what it covers, as a pop-up does, and keeps its two buttons.
    [Fact(Skip = NeedsCapture + "the CRASH REPORTING consent dialog open over DATA/STATUS")]
    public void The_crash_reporting_dialog_hides_the_page_under_it()
    {
        var lines = Page("v2_mfd_crash_reporting");
        Assert.Contains("CRASH REPORTING, white", lines);
        Assert.Contains("IF YOU DECLINE THEN NOTHING IS SENT., white", lines);
        Assert.Contains("DECLINE button", lines);
        Assert.Contains("ACCEPT button", lines);
        Assert.DoesNotContain(lines, l => l.Contains("NAV DATABASE", StringComparison.Ordinal) || l.Contains("IDLE:", StringComparison.Ordinal));
    }

    // Live 2026-10-28: ACTIVE's menu read woven into DATA/STATUS. A sighted pilot sees the menu hanging off ACTIVE, over the page's
    // left column: its items follow their button, and what it covers is gone; the tab beside it stays.
    [Fact]
    public void An_open_header_menu_reads_after_its_button_and_hides_what_it_covers()
    {
        var all = PageLines("v2_mfd_menu_active_open");
        var lines = all.Select(l => l.Spoken).ToList();
        int active = lines.IndexOf("ACTIVE button, menu open");
        Assert.True(active >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "F-PLN button", "PERF button", "FUEL&LOAD button", "WIND button", "INIT button" }, lines.Skip(active + 1).Take(5));
        Assert.All(all.Skip(active + 1).Take(5), l => Assert.Equal("menuitem", l.Kind));
        Assert.DoesNotContain(lines, l => l.StartsWith("DATA/STATUS", StringComparison.Ordinal));   // under the menu
        Assert.Contains("ACFT STATUS tab, selected", lines);                                        // beside it
        Assert.Contains("POSITION button", lines);
    }

    // The ILS 34L final at OTHH, read at the stand in Dubai (2026-12-25; first seen on 12L at OMDB, 2026-10-28): the final leg's flight path angle "-3.0" (white) is drawn beside its distance,
    // nearer the DIST header than the FPA one; it read "DIST -3.0 (white)". In the grid it is the A380's suffix after the time.
    [Fact]
    public void A_final_legs_flight_path_angle_reads_as_its_fpa()
    {
        var lines = Page("v2_mfd_fpln_ils_final");
        var final = Assert.Single(lines, l => l.StartsWith("OTHH34L ", StringComparison.Ordinal));
        Assert.Equal("OTHH34L C336° 336° 7   137  *70    00:44 FPA -3.0, green, ALT constraint met, FPA white", final);
    }

    // FUEL&LOAD (2.0.0, ZFW and ZFWCG entered): a value then its unit (the unit sits 4 px higher); a second box on a row shares the
    // row's label (RTE RSV weight and percent, FINAL fuel and time); a label beside a field is close to it (MIN FUEL AT DEST's field
    // takes the heading above it); a menu takes its label; times drawn in parts read as one; a table's rows carry their row labels.
    [Fact]
    public void Fuel_and_load_reads_every_value_with_its_label()
    {
        var lines = Page("v2_mfd_active_fuel_load");
        foreach (var l in new[]
        {
            "GW: none; CG: none; FOB: none, green", "ZFW: 168.1 T, cyan", "ZFWCG: 28.0 %, cyan", "FUEL * PLANNING button",
            "TAXI: none T, grey", "PAX NBR: 252, cyan", "MODE: ECON menu, cyan", "TRIP: none T, none, green", "CI: 94, grey",
            "RTE RSV: none T, grey", "RTE RSV: none %, grey", "ALTN: none T, cyan", "ALTN: none, green", "TOW: none, green",
            "FINAL: none T, cyan", "FINAL: 00:30, cyan", "LW: none, green", "MIN FUEL AT DEST: none T, cyan",
            "DEST LFBO: UTC none, EFOB none, green", "ALTN LEBL: UTC none, EFOB none, green", "EXTRA: none T, none, green",
        })
            Assert.Contains(l, lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Field:") || l.Contains(" CI:"));
    }

    // PERF T.O after the OIS sent its speeds (2.0.0): TOGA and FLEX are check boxes labelled right of the box; the uplinked speeds
    // (yellow) beside V1, VR and V2 are theirs; FLAPS, PACKS and ANTI-ICE label their menus from above; a label is shared only with
    // a box right beside it.
    [Fact]
    public void Perf_takeoff_reads_its_check_boxes_and_the_uplinked_speeds()
    {
        var lines = Page("v2_mfd_perf_to");
        foreach (var l in new[]
        {
            "TOGA check box, checked, unavailable", "FLEX check box, not checked, unavailable",
            "V1: required KT, green", "V1: 144 KT, yellow", "VR: 144 KT, yellow", "V2: 151 KT, yellow",
            "CONFIRM * TO SPDs button, yellow", "FLAPS: 1 menu, green", "PACKS: ON menu, green", "ANTI-ICE: OFF menu, green",
            "THS FOR: 26.4 %, green",
        })
            Assert.Contains(l, lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("TOGA:") || l.StartsWith("FLEX:"));
    }

    // PERF APPR (2.0.0): the F, S and green dot speeds; green dot's label is no text but a drawn green circle (a 20 px square stroke)
    // left of its value.
    [Fact]
    public void The_green_dot_speed_takes_its_drawn_symbol_as_label()
    {
        var lines = Page("v2_mfd_perf_appr");
        foreach (var l in new[] { "F: none, green", "S: none, green", "Green dot: none, green" })
            Assert.Contains(l, lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("none, green", StringComparison.Ordinal));   // no value without its label
    }

    // A line clicks at its own MFD's point: the captain's MODIFY on DATA/STATUS, and the first officer's in its own coordinates
    // (the first officer's MFD on DATA/STATUS, POSITION's menu open).
    [Fact]
    public void A_line_knows_where_to_click()
    {
        var modify = PageLines("v2_mfd_data_status").Single(l => l.Spoken == "MODIFY button");
        AssertNear(584, modify.ClickX);
        AssertNear(442, modify.ClickY);
        var fo = A350MfdFixtures.Lines("v2_mfd_fo_menu_position_open", 1);
        var foModify = fo.Single(l => l.Spoken == "MODIFY button");
        Assert.Equal((modify.ClickX, modify.ClickY), (foModify.ClickX, foModify.ClickY));
        Assert.Equal("FMS 2 menu, cyan", fo[0].Spoken);
    }

    /// <summary>A drop-down opened on a capture, drawn where an open menu's is (ACTIVE's, live): its items
    /// (DropdownButtonUI) and their texts right after the element they hang from, <paramref name="after"/>, each item
    /// <paramref name="height"/> tall from <paramref name="top"/>; what is drawn later moves down the draw order.</summary>
    private static A350DrawCapture WithDropdown(A350DrawCapture cap, int after, float x, float top, float width, float height,
        params string[] items)
    {
        int at = after + 1 < cap.Elements.Count ? cap.Elements[after + 1].TextStart : cap.Texts.Count;
        var elements = cap.Elements.Select((e, i) => i > after ? e with { TextStart = e.TextStart + items.Length } : e).ToList();
        var texts = cap.Texts.ToList();
        var white = new A350Rgba(1, 1, 1, 1);
        for (int i = 0; i < items.Length; i++)
        {
            float y = top + i * height;
            elements.Insert(after + 1 + i, new DrawnElement(0, "DropdownButtonUI", x, y, width, height, x, y, at + i));
            texts.Insert(at + i, new DrawnText(items[i], x + 6, y + height * 0.7f, x + 6, y + height * 0.7f, 0, white));
        }
        return cap with { Elements = elements, Texts = texts };
    }

    /// <summary>Texts drawn inside the element at draw-order index <paramref name="element"/>, after its own: the later
    /// elements' texts move down the draw order.</summary>
    private static A350DrawCapture WithTexts(A350DrawCapture cap, int element, params DrawnText[] added)
    {
        int at = element + 1 < cap.Elements.Count ? cap.Elements[element + 1].TextStart : cap.Texts.Count;
        var elements = cap.Elements.Select((e, i) => i > element ? e with { TextStart = e.TextStart + added.Length } : e).ToList();
        var texts = cap.Texts.ToList();
        texts.InsertRange(at, added);
        return cap with { Elements = elements, Texts = texts };
    }

    /// <summary>The draw-order index of the capture's element of <paramref name="cls"/> at <paramref name="x"/>, <paramref name="y"/>.</summary>
    private static int ElementAt(A350DrawCapture cap, string cls, float x, float y) =>
        cap.Elements.Select((e, i) => (e, i)).Single(p => p.e.Class == cls && p.e.X == x && p.e.Y == y).i;

    // Review 2026-10-28: check box labels were taken in draw order, and VERT REV's AT OR ABOVE box (379,422) is drawn before its
    // check box: a value in it read under the waypoint field's name ("ALT CSTR AT: FL 100"), telling the pilot AT.
    [Fact]
    public void A_box_drawn_before_its_check_box_is_still_named_by_it()
    {
        var page = Load("v2_mfd_vert_rev_alt");
        var grey = new A350Rgba(0.5f, 0.5f, 0.5f, 1);
        var cyan = new A350Rgba(0, 1, 1, 1);
        var cap = WithTexts(page, ElementAt(page, "BaseUITextBox", 379, 422),
            new DrawnText("FL", 386, 451, 386, 451, 0, grey), new DrawnText("100", 417, 453, 417, 453, 0, cyan));
        var lines = Read(cap).Select(l => l.Spoken).ToList();
        Assert.Contains("AT OR ABOVE: FL 100, cyan", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("ALT CSTR AT: FL", StringComparison.Ordinal));
    }

    // Review 2026-10-28: a text drawn before a later control is never that control's (every control claims only what is
    // drawn after it): a field's own text under a later empty element, a hit area drawn over it, stays the field's.
    [Fact]
    public void A_fields_own_text_under_a_later_empty_control_stays_its_own()
    {
        var page = Load("v2_mfd_data_status");
        var cap = page with { Elements = page.Elements.Append(new DrawnElement(0, "BaseUIButton", 130, 417, 120, 50, 130, 417, page.Texts.Count)).ToList() };
        var lines = Read(cap);
        Assert.Contains(lines, l => l.Kind == "field" && l.Spoken == "IDLE: +0.0, green");   // the field, where Enter types
        Assert.DoesNotContain(lines, l => l.Spoken == "IDLE: empty");
    }

    // Review 2026-10-28: a menu replacing another between two reads (ACTIVE's, then POSITION's) is a menu just opened: the window
    // moves to its first item, as it does for the first menu; the same menu still open keeps its place.
    [Fact]
    public void A_menu_replacing_another_takes_the_window_to_its_first_item()
    {
        var active = PageLines("v2_mfd_menu_active_open");
        var position = PageLines("v2_mfd_menu_position_open");
        Assert.Equal(position.ToList().FindIndex(l => l.Spoken == "MONITOR button"), A350MfdPage.MenuJustOpened(active, position));
        Assert.Null(A350MfdPage.MenuJustOpened(position, position));
    }

    // Review 2026-10-28: with no title line to follow, the revision menu went to the very top, above the page's header
    // keys: it stays where it reads.
    [Fact]
    public void Without_a_title_the_revision_menu_stays_in_place()
    {
        var page = Load("v2_mfd_fpln_revisions");
        var lines = Read(page with { Texts = page.Texts.Select(t => t.Text == "ACTIVE/F-PLN" ? t with { Text = " " } : t).ToList() });
        Assert.Equal("FMS 1 menu, cyan", lines[0].Spoken);
        int first = lines.ToList().FindIndex(l => l.Kind == "menuitem");
        Assert.True(first > lines.ToList().FindIndex(l => l.Spoken == "DATA button"), string.Join(" | ", lines.Select(l => l.Spoken)));
    }

    // Review 2026-10-28 (minor 11): the selected tab's name names a box with no label and no column only where it is the
    // page's one such box (VERT REV's SPD, its speed); with two, a tab name would mislead ("CRZ: ..." on PERF CRZ).
    [Fact]
    public void The_tab_names_only_a_pages_one_unnamed_box()
    {
        Assert.Contains("SPD: none KT, cyan", Page("v2_mfd_vert_rev_spd"));
        var page = Load("v2_mfd_vert_rev_spd");
        var cap = WithTexts(page, ElementAt(page, "BaseUITextBox", 59, 573), new DrawnText("250", 139, 606, 139, 606, 0, new A350Rgba(0, 1, 1, 1)));
        var lines = Read(cap).Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(lines, l => l.StartsWith("SPD: ", StringComparison.Ordinal));
        Assert.Contains("Field: 250, cyan", lines);
        // An open list takes the box's name only where it stands just left of it, not elsewhere on the page (review, 2026-12-25).
        IReadOnlyList<string> Under(float x, float y)
        {
            int box = ElementAt(page, "BaseUITextBox", 405, 573);
            var elements = page.Elements.ToList();
            int start = box + 1 < elements.Count ? elements[box + 1].TextStart : page.Texts.Count;
            elements.Insert(box + 1, elements[box] with { Class = "DropdownButtonUI", X = x, Y = y, RectW = 40, RectH = 32, TextStart = start });
            return Read(WithTexts(page with { Elements = elements }, box + 1, new DrawnText("AB", x + 20, y + 16, x + 20, y + 16, 0, new A350Rgba(1, 1, 1, 1))))
                .Select(l => l.Spoken).ToList();
        }
        Assert.Contains("SPD: none KT, cyan", Under(600, 330));
        Assert.DoesNotContain(Under(10, 378), l => l.StartsWith("SPD: ", StringComparison.Ordinal));
    }

    // Review 2026-10-28: the dismissed consent dialog (EULADialog, 600 x 600 from y 212) sits in every FMS frame, and
    // only the FMS system menu is drawn after it. Its open test was its band at any x, so the menu's fifth item (y 244,
    // left of the dialog) judged it open, and the whole page in its band was hidden. Open is its own text first, inside it.
    [Fact]
    public void The_fms_system_menu_beside_the_dismissed_consent_dialog_hides_nothing()
    {
        var page = Load("v2_mfd_data_status");
        var cap = WithDropdown(page, ElementAt(page, "MainHeaderDropdownMenu", 21, 6), 21, 46, 190, 42,
            "ITEM 1", "ITEM 2", "ITEM 3", "ITEM 4", "ITEM 5");
        var lines = Read(cap).Select(l => l.Spoken).ToList();
        Assert.Contains("IDLE: +0.0, green", lines);
        Assert.Contains("NAV DATABASE: SJ6192002, green", lines);
        int menu = lines.IndexOf("FMS 1 menu, cyan, menu open");
        Assert.True(menu >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "ITEM 1 button", "ITEM 2 button", "ITEM 3 button", "ITEM 4 button", "ITEM 5 button" },
            lines.Skip(menu + 1).Take(5));
    }

    // Review 2026-10-28: an open list took as its owner any key above it in its column, so a list hanging off the INSERT
    // NEXT WPT pop-up's entry field (a DropdownTextBox) went to the POSITION key, 250 px up, which then read "menu open".
    // The owner is the control whose edge the list touches. (This 2.0.0 capture also draws the F-PLN's SPD ALT list item, EFOB
    // T.WIND, from an earlier opening of that menu; its text is taken out, so the only list open is the one this test opens.)
    [Fact]
    public void A_list_hangs_from_the_control_it_touches()
    {
        var drawn = Load("v2_mfd_insert_next_wpt");
        var page = drawn with { Texts = drawn.Texts.Select(t => t.Text == "EFOB  T.WIND" ? t with { Text = "" } : t).ToList() };
        var cap = WithDropdown(page, ElementAt(page, "BaseUITextBox", 288, 314), 285, 357, 178, 32, "NIE", "ISPOF");
        var lines = Read(cap).Select(l => l.Spoken).ToList();
        Assert.Contains("POSITION button", lines);
        int field = lines.IndexOf("INSERT NEXT WPT FROM IDEKO: none, cyan, menu open");
        Assert.True(field >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "NIE button", "ISPOF button" }, lines.Skip(field + 1).Take(2));
    }

    [Fact]
    public void A_list_touching_no_control_keeps_its_place_and_names_no_owner()
    {
        var page = Load("v2_mfd_insert_next_wpt");
        var cap = WithDropdown(page, ElementAt(page, "BaseUITextBox", 288, 314), 500, 600, 150, 32, "LOOSE 1", "LOOSE 2");
        var lines = Read(cap).Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(lines, l => l.EndsWith("menu open", StringComparison.Ordinal));
        Assert.Contains("LOOSE 1 button", lines);
    }

    // Review 2026-10-28: the INSERT NEXT WPT pop-up removed the F-PLN cells under it, and the rows then read them as absent; the
    // open revision menu covers the same columns and left them readable. One rule for both: a column under the overlay is blank in
    // its row, as a sighted pilot sees it: each row's grid ends with the leg's distance (EDHI's time, under it, is gone).
    [Theory]
    [InlineData("v2_mfd_insert_next_wpt")]
    [InlineData("v2_mfd_fpln_revisions")]
    public void A_column_under_a_revision_overlay_is_blank_in_its_row(string fixture)
    {
        var rows = PageLines(fixture).Where(l => l.Kind == "waypoint").Select(l => l.Spoken).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.True(Grid(row).Length <= 24, row));
        Assert.Contains("EDHI, green", rows);
        Assert.Contains("NIE     N850  183° 22, green", rows);
    }

    /// <summary>An F-PLN row's grid: the line before its colour.</summary>
    private static string Grid(string row) => row[..row.IndexOf(", ", StringComparison.Ordinal)];

    // FROM is the F-PLN's first column heading, drawn only while the first row is the FROM waypoint (the last sequenced, no leg
    // into it): it heads the grid's first column then. Scrolled down, the top row is any waypoint with its leg (NEMOS on 2.0.0's
    // first waypoint revision), and it once read "FROM DB416: TRK 298°, DIST 3; ...".
    [Fact]
    public void Only_the_from_waypoint_is_called_from()
    {
        var scrolled = PageLines("v2_mfd_fpln_revisions_first_wpt").Where(l => l.Kind != "menuitem").Select(l => l.Spoken).ToList();
        Assert.StartsWith("NEMOS         228° 13", scrolled.First(l => l.Contains("NEMOS", StringComparison.Ordinal)));
        Assert.DoesNotContain(scrolled, l => l.StartsWith("FROM", StringComparison.Ordinal));
        var active = Page("v2_mfd_active_fpln");
        Assert.StartsWith("EDHI  ", active.First(l => l.Contains("EDHI", StringComparison.Ordinal)));
        Assert.Single(active, l => l.StartsWith("FROM  ", StringComparison.Ordinal));
    }

    // ACTIVE/WIND, HISTORY tab (2.0.0): under the ALT and T.WIND headings each row is a grey FL, the altitude, the direction with its
    // degree glyph, a grey "/" and the speed with its grey KT. The rows read with their headings and units, never "FL, grey" apart.
    [Fact]
    public void A_wind_table_reads_each_row_under_its_headings_with_its_units()
    {
        var lines = Page("v2_mfd_active_wind");
        var row = new Regex(@"ALT FL \d{3}, T\.WIND \d{3}° / \d{3} KT, green$");
        Assert.Equal(4, lines.Count(l => row.IsMatch(l)));
        Assert.Contains("ALT FL 250, T.WIND 077° / 018 KT, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("FL, grey", StringComparison.Ordinal));
    }

    // Live 2026-10-28: C/L COMPLETE sent the MFD from the checklists back to INIT, and the window changed its list without
    // a word; a sighted pilot sees the new title bar at once (the A380's MFD window says the new title once).
    [Fact]
    public void A_page_change_names_the_new_page_once()
    {
        var checklists = PageLines("v2_mfd_cl_menu");
        var init = PageLines("v2_mfd_init_filled");
        Assert.Equal("CHECKLISTS", A350MfdPage.PageTitle(checklists));
        Assert.Equal("ACTIVE/INIT", A350MfdPage.PageJustChanged(checklists, init));
        Assert.Null(A350MfdPage.PageJustChanged(init, init));                       // the same page: nothing
        Assert.Null(A350MfdPage.PageJustChanged(Array.Empty<MfdLine>(), init));    // the window's first read: nothing
        Assert.Equal("ACTIVE/F-PLN/AIRWAYS; TMPY, yellow", A350MfdPage.PageJustChanged(init, PageLines("v2_mfd_airways_tmpy")));
    }

    // Live 2026-11-16 (OMDB, the MFD window, DELETE on a waypoint): the window said "ACTIVE/F-PLN TMPY", then "ACTIVE/F-PLN;
    // TMPY". A draw without shapes (the background's) finds no yellow box under TMPY, so its black text joined the title; a fresh
    // draw with shapes read it apart. The title bar's other texts stand apart from the title either way, and a title that differs
    // only in a colour the pilot never hears is no new page.
    [Fact]
    public void A_title_reads_the_same_with_or_without_the_shapes()
    {
        var withShapes = PageLines("v2_mfd_airways_tmpy");
        var withoutShapes = Read(Load("v2_mfd_airways_tmpy") with { Shapes = null });
        Assert.Equal("ACTIVE/F-PLN/AIRWAYS; TMPY", A350MfdWording.Speak("title", A350MfdPage.PageTitle(withoutShapes)!));
        Assert.Equal("ACTIVE/F-PLN/AIRWAYS; TMPY", A350MfdWording.Speak("title", A350MfdPage.PageTitle(withShapes)!));
        Assert.Null(A350MfdPage.PageJustChanged(withShapes, withoutShapes));
        Assert.Null(A350MfdPage.PageJustChanged(withoutShapes, withShapes));
        Assert.Equal("ACTIVE/F-PLN", A350MfdPage.PageTitle(Read(Load("v2_mfd_active_fpln") with { Shapes = null })));
    }

    // Black text is drawn on a filled box (every page, 2026-10-27/28): the scratchpad's message on white or amber, TMPY on
    // yellow, the page title on the light title bar. It read "black"; a sighted pilot sees the box's colour, and the title.
    [Fact]
    public void Black_text_reads_as_the_box_it_is_drawn_on()
    {
        Assert.Contains("Scratchpad: NAV ACCUR DOWNGRADED, amber", Page("v2_mfd_init_filled"));
        var tmpy = PageLines("v2_mfd_airways_tmpy");
        var title = Assert.Single(tmpy, l => l.Kind == "title");
        Assert.Equal("ACTIVE/F-PLN/AIRWAYS; TMPY, yellow", title.Spoken);
        Assert.Equal("ACTIVE/F-PLN", A350MfdPage.PageTitle(PageLines("v2_mfd_active_fpln")));
    }

    [Theory]
    [InlineData("v2_mfd_data_status")]
    [InlineData("v2_mfd_active_fpln")]
    [InlineData("v2_mfd_hold_tmpy")]
    [InlineData("v2_mfd_cl_menu")]
    [InlineData("v2_mfd_wind_crz")]
    [InlineData("v2_mfd_airways_tmpy")]
    [InlineData("v2_mfd_init_crz_fl_typed")]
    public void No_line_reads_black(string fixture) =>
        Assert.DoesNotContain(Page(fixture), l => l.Contains("black", StringComparison.Ordinal));

    // The header's flight number, top right (x 613; dashes before INIT), read by name.
    [Fact]
    public void The_flight_number_reads_by_name() =>
        Assert.Contains("Flight number: DLH350, white", Page("v2_mfd_cl_menu"));

    // The checklist pages have no scratchpad box, yet the FMS message shows in its place (live 2026-10-28; 2.0.0's C/L MENU):
    // it read as a bare line at the bottom.
    [Fact]
    public void A_checklist_page_reads_the_fms_message_as_the_scratchpad()
    {
        var lines = PageLines("v2_mfd_cl_menu");
        var message = Assert.Single(lines, l => l.Spoken.StartsWith("Scratchpad: ", StringComparison.Ordinal));
        Assert.Equal("Scratchpad: NAV ACCURACY UPGRADED, white", message.Spoken);
        Assert.Equal("message", message.Kind);   // nothing to type into: Enter must not type and press ENTER on a checklist
        Assert.Equal("CHECKLISTS", A350MfdPage.PageTitle(lines));
    }

    // Review 2026-10-29 (Important 2): a checklist page with no message has no scratchpad line, so the window's last
    // scratchpad became null and the first message to appear there was never said, only one replacing another.
    [Fact]
    public void A_first_message_on_a_checklist_page_is_said()
    {
        var page = Load("v2_mfd_cl_menu");
        var quiet = Read(page with { Texts = page.Texts.Select(t => t.Text == "NAV ACCURACY UPGRADED" ? t with { Text = " " } : t).ToList() });
        var posted = Read(page);
        Assert.Equal("Scratchpad: empty", A350MfdPage.Scratchpad(quiet));
        Assert.Equal("Scratchpad: NAV ACCURACY UPGRADED, white",
            A350MfdPage.MessageJustArrived(A350MfdPage.Scratchpad(quiet), A350MfdPage.Scratchpad(posted)));
        Assert.Null(A350MfdPage.MessageJustArrived(null, A350MfdPage.Scratchpad(posted)));                 // the window's first read
        Assert.Null(A350MfdPage.MessageJustArrived(A350MfdPage.Scratchpad(posted), "Scratchpad: empty"));  // cleared: nothing to say
        Assert.Null(A350MfdPage.Scratchpad(Array.Empty<MfdLine>()));                                       // no page read
    }

    // DEPARTURE's RWY key opened (live 2026-10-28): its list starts 6 px under the key and reads right after it.
    [Fact]
    public void The_runway_list_hangs_from_the_rwy_key()
    {
        var lines = Page("v2_mfd_departure_rwy_list");
        int rwy = lines.ToList().IndexOf("RWY button, menu open");
        Assert.True(rwy >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "12L 4350M ILS button", "12R 4450M ILS button", "30L 4450M ILS button", "30R 4350M ILS button", "SID button" }, lines.Skip(rwy + 1).Take(5));
        Assert.DoesNotContain(Page("v2_mfd_departure"), l => l.Contains("menu open", StringComparison.Ordinal));   // closed
    }

    // The tab a page is on is drawn black, the others dark grey (every tabbed page captured): a sighted pilot sees which, and the read
    // said none (PERF's T.O or APPR, VERT REV's ALT or SPD).
    [Theory]
    [InlineData("v2_mfd_perf_to", "T.O tab, selected")]
    [InlineData("v2_mfd_perf_appr", "APPR tab, selected")]
    [InlineData("v2_mfd_active_wind", "HISTORY tab, selected")]
    [InlineData("v2_mfd_wind_crz", "CRZ tab, selected")]
    [InlineData("v2_mfd_position_navaids", "TUNED FOR DISPLAY tab, selected")]
    [InlineData("v2_mfd_data_status", "ACFT STATUS tab, selected")]
    [InlineData("v2_mfd_sec_index", "SEC 1 tab, selected")]
    [InlineData("v2_mfd_vert_rev_alt", "ALT tab, selected")]
    [InlineData("v2_mfd_vert_rev_spd", "SPD tab, selected")]
    public void The_tab_a_page_is_on_says_so(string fixture, string selected)
    {
        var lines = Page(fixture);
        Assert.Equal(selected, Assert.Single(lines, l => l.EndsWith(" tab, selected", StringComparison.Ordinal)));
    }

    // PERF draws the tab of the current flight phase green (DES in every 2.0.0 PERF capture), the others white: the window says
    // "active" after it (the owner, 2026-12-20, check 34: "CLB tab, active"), whichever tab the page is on. Only PERF's phase tabs:
    // another page's tabs say no such word.
    [Theory]
    [InlineData("v2_mfd_perf_to", "T.O tab, selected")]
    [InlineData("v2_mfd_perf_clb", "CLB tab, selected")]
    [InlineData("v2_mfd_perf_crz", "CRZ tab, selected")]
    [InlineData("v2_mfd_perf_appr", "APPR tab, selected")]
    [InlineData("v2_mfd_perf_ga", "GA tab, selected")]
    public void Perf_says_the_active_phase_tab(string fixture, string selected)
    {
        var lines = Page(fixture);
        Assert.Equal("DES tab, active", Assert.Single(lines, l => l.Contains(" tab, active", StringComparison.Ordinal)));
        Assert.Contains(selected, lines);
        foreach (var white in new[] { "T.O", "CLB", "CRZ", "APPR", "GA" })
            Assert.Contains(lines, l => l.StartsWith(white + " tab", StringComparison.Ordinal) && !l.Contains("active", StringComparison.Ordinal));
        Assert.DoesNotContain(Page("v2_mfd_wind_crz"), l => l.Contains("active", StringComparison.Ordinal) && l.Contains(" tab", StringComparison.Ordinal));
        // The window shows it with the reader's role, as it shows "selected".
        Assert.Contains("DES, tab, active", A350MfdFixtures.Lines(fixture).Select(A350MfdPage.Shown));
    }

    // The page on the active phase's own tab: both words, "selected" first (v2_mfd_active_perf, on DES: "DES tab, selected, active",
    // A350MfdEveryPageTests); here on T.O, drawn in DES's green, DES in T.O's white.
    [Fact]
    public void Perf_on_the_active_phase_tab_says_both()
    {
        var own = A350MfdFixtures.Own("v2_mfd_perf_to");
        bool IsTab(DrawnText t, string name) => t.Text == name && t.Y > 200 && t.Y < 300;
        var green = own.Texts.First(t => IsTab(t, "DES")).Colour;
        var white = own.Texts.First(t => IsTab(t, "T.O")).Colour;
        var swapped = own with { Texts = own.Texts.Select(t => IsTab(t, "T.O") ? t with { Colour = green } : IsTab(t, "DES") ? t with { Colour = white } : t).ToList() };
        var lines = A350MfdShapes.ReadCapture(swapped).Select(l => l.Spoken).ToList();
        Assert.Contains("T.O tab, selected, active", lines);
        Assert.Contains("DES tab", lines);
    }

    // A box on a check box's row is that choice's value, whatever the label's colour (yellow or cyan while chosen) and inside the
    // box's own rectangle: the HOLD page's TIME and DIST legs. It read the waypoint field's name or none ("Field: 1.0 MN").
    [Fact]
    public void A_box_on_a_check_box_row_is_named_by_it()
    {
        var lines = Page("v2_mfd_hold_tmpy");
        Assert.Contains("TIME: 1.5 MN, yellow", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Field:", StringComparison.Ordinal));
        // The box of the choice not taken is not drawn (no frame) until it is chosen: no entry the page shows.
        Assert.DoesNotContain("DIST: empty", lines);
    }

    // VERT REV's ALT tab with nothing chosen (2.0.0 at NINTU): the AT, AT OR ABOVE and AT OR BELOW boxes are not drawn until one is
    // chosen: no entry the page shows, and no box under the waypoint field's name.
    [Fact]
    public void The_boxes_of_choices_not_taken_are_no_lines()
    {
        var lines = Page("v2_mfd_vert_rev_alt");
        Assert.DoesNotContain(lines, l => l is "AT: empty" or "AT OR ABOVE: empty" or "AT OR BELOW: empty");
        Assert.DoesNotContain(lines, l => l.StartsWith("Field:", StringComparison.Ordinal));
        Assert.Contains("ALT CSTR AT: NINTU, cyan", lines);
    }

    // VERT REV's ALT tab at IMPED (live 2026-10-28): the AT OR BELOW box filled reads under its check box, never the waypoint field's
    // name ("ALT CSTR AT: FL 120").
    [Fact]
    public void A_chosen_constraints_box_is_named_by_its_check_box()
    {
        var lines = Page("v2_mfd_vert_rev_alt_fl200");
        Assert.Contains("AT OR BELOW check box, checked, yellow", lines);
        Assert.Contains("AT OR BELOW: FL 200, yellow", lines);
        Assert.Contains("ALT CSTR AT: NABIX, yellow", lines);
        Assert.DoesNotContain(lines, l => l is "AT: empty" or "AT OR ABOVE: empty");
    }

    // The HOLD page's INBOUND CRS heads its box from above and a little left of it (the page's left margin).
    [Fact]
    public void A_heading_above_a_box_names_it()
    {
        Assert.Contains("INBOUND CRS: 199°, yellow", Page("v2_mfd_hold_tmpy"));
    }

    // The HOLD page's LAST EXIT row (live 2026-10-28 at IMPED; 2.0.0 at IDEKO): under AT, UTC and EFOB, the time ("--:--", nearest
    // UTC) and the EFOB ("--.-") with its unit "T" drawn cyan 8 px right of it. The unit counted as a third value, so the row paired
    // by order: "AT none, UTC none, EFOB T (cyan), magenta".
    [Fact]
    public void The_last_exit_row_pairs_its_values_with_their_headings()
    {
        var lines = Page("v2_mfd_hold_tmpy");
        Assert.Contains("UTC none, EFOB none T, magenta", lines);
        Assert.DoesNotContain(lines, l => l.Contains("EFOB T (cyan)", StringComparison.Ordinal));
    }

    // SEC 1's DEPARTURE and ARRIVAL with nothing selected yet (live 2026-10-28 and 2026-12-25): their tables' empty values are white
    // like their headings (dashes, EOSID's NONE), so no row paired and "RWY LENGTH CRS" read apart from "none none ... d".
    [Fact]
    public void A_table_of_empty_white_values_pairs_with_its_headings()
    {
        var lines = Page("v2_mfd_sec1_departure_empty");
        Assert.Contains("RWY none, LENGTH none M, CRS none°, white", lines);
        Assert.Contains("EOSID NONE, FREQ/CHAN none, SID none, TRANS none, white", lines);
        Assert.DoesNotContain("RWY LENGTH CRS, white", lines);
        var arrival = Page("v2_mfd_sec1_arrival_empty");
        Assert.Contains("LS none, RWY none, LENGTH none M, CRS none°, white", arrival);
        Assert.Contains("APPR none, FREQ/CHAN none, VIA none, STAR none, TRANS none, white", arrival);
    }

    [Fact]
    public void An_arrival_reads_its_runway_and_procedures_under_their_headings()
    {
        var lines = Page("v2_mfd_arrival");
        Assert.Contains("TO: OTHH, green", lines);
        Assert.Contains("LS HJJ, RWY 34L, LENGTH 4250 M, CRS 335°, green", lines);
        Assert.Contains("APPR ILS34L, FREQ/CHAN 111.90, VIA NONE, STAR TOSN2V, TRANS NONE, green", lines);
    }

    // A row of labels with empty values (PERF's OPT and REC MAX dashes) is no row of headings: EO MAX under it is its own row,
    // never a table row of it.
    [Fact]
    public void A_row_holding_empty_values_heads_no_table()
    {
        var lines = Page("v2_mfd_perf_to");
        Assert.DoesNotContain(lines, l => l.StartsWith("EO MAX: ---", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("OPT", StringComparison.Ordinal));
        // (White dashes are its empty value, said after its label: 2.0.0 Task 7.)
        Assert.Contains("EO MAX: none, white", lines);
        // With an engine out its name is drawn amber (UAE841, 2026-12-26): the row's name still, its grey FL no part of it.
        Assert.Contains("EO MAX: 282, green", Page("v2_mfd_perf_eo"));
    }

    // VERT REV's SPD tab: the speed box has no label of its own; the tab the page is on says what it holds.
    [Fact]
    public void A_box_with_no_label_takes_the_tab_the_page_is_on()
    {
        var lines = Page("v2_mfd_vert_rev_spd");
        Assert.Contains("SPD: none KT, cyan", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Field:", StringComparison.Ordinal));
    }

    // ACTIVE/INIT after the company flight plan arrived (2.0.0): RECEIVED CPNY F-PLN's menu open.
    [Fact]
    public void The_received_company_plan_reads_its_menu()
    {
        var lines = Page("v2_mfd_init_cpny_received");
        int received = lines.ToList().IndexOf("RECEIVED CPNY F-PLN button, menu open");
        Assert.True(received >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "INSERT * button", "CLEAR * button" }, lines.Skip(received + 1).Take(2));
        Assert.Contains("ACTIVE/INIT", lines);
        Assert.Contains("ACFT STATUS button", lines);
    }

    // AIRWAYS from IDEKO, before an airway is typed (2.0.0): the two entry fields by their labels.
    [Fact]
    public void The_airways_page_reads_its_entry_fields()
    {
        var lines = Page("v2_mfd_airways_tmpy");
        Assert.Contains("ACTIVE/F-PLN/AIRWAYS; TMPY, yellow", lines);
        Assert.Contains("VIA: none, cyan", lines);
        Assert.Contains("TO: none, cyan", lines);
    }

    // The POSITION menu open over the F-PLN (live 2026-10-28): its REPORT item (text at y 176) sits in the F-PLN's column
    // header band and was taken as the TIME header ("REPORT none") while the item itself read nothing. A menu's texts are
    // its own, and the TIME and SPD values it covers are left out of the rows under it, as the revision menu's are.
    [Fact]
    public void A_drop_down_over_the_flight_plan_keeps_its_items_and_covers_its_columns()
    {
        var all = PageLines("v2_mfd_menu_pos_over_fpln");
        var lines = all.Select(l => l.Spoken).ToList();
        int position = lines.IndexOf("POSITION button, menu open");
        Assert.True(position >= 0, string.Join(" | ", lines));
        Assert.Equal(new[] { "MONITOR button", "REPORT button", "NAVAIDS button", "IRS button", "GNSS button", "TIME button" },
            lines.Skip(position + 1).Take(6));
        Assert.DoesNotContain(lines, l => l.Contains("REPORT none", StringComparison.Ordinal));
        Assert.Contains(all, l => l.Kind == "waypoint" && l.Spoken == "OMDB30R, green");
    }

    // NEW DEST's pop-up stands in mid-page (live 2026-10-28, y 444 to its CANCEL key at 599): the rows above and below
    // it show their columns, the rows beside it do not.
    [Fact]
    public void A_pop_up_covers_only_the_rows_beside_it()
    {
        var rows = PageLines("v2_mfd_new_dest").Where(l => l.Kind == "waypoint").Select(l => l.Spoken).ToList();
        Assert.Contains("DB570   NABI3F 299° 3   180, green, SPD magenta", rows);
        Assert.Contains("DB586   NABI3F 242° 4, green", rows);   // its 190 and 2500 are under it
        Assert.Contains("NEW DEST FROM NABIX: none, cyan", PageLines("v2_mfd_new_dest").Select(l => l.Spoken));
    }

    // Without an overlay every column reads: EDHI's time, which INSERT NEXT WPT's pop-up and the revision menu cover.
    [Fact]
    public void Without_an_overlay_every_column_reads()
    {
        var rows = PageLines("v2_mfd_active_fpln").Where(l => l.Kind == "waypoint").Select(l => l.Spoken).ToList();
        Assert.Contains("EDHI                               00:00, green", rows);
        Assert.Contains("NIE     N850  183° 22, green", rows);
    }

    // FCU BKUP's AFS CP page (grey while the FCU works): its toggle keys draw the font's right arrow as "b" ("SPD b MACH");
    // SELECTED and MANAGED stand under each of the SPD, MAG HDG, ALT and V/S columns and read three times alike; the heading
    // column's header is two words, MAG and HDG, and its box read "MAG".
    [Fact]
    public void The_afs_backup_keys_read_their_arrows_and_columns()
    {
        var lines = Page("v2_mfd_fcu_bkup_afs");
        Assert.Contains("SPD to MACH button, grey", lines);
        Assert.Contains("MAG to TRUE button, grey", lines);
        Assert.Contains("HDG-V/S to TRK-FPA button, grey", lines);
        Assert.Contains("SPD SELECTED button, grey", lines);
        Assert.Contains("SPD MANAGED button, grey", lines);
        Assert.Contains("MAG HDG SELECTED button, grey", lines);
        Assert.Contains("MAG HDG MANAGED button, grey", lines);
        Assert.Contains("OPEN button, grey", lines);
        Assert.Contains("ALT MANAGED button, grey", lines);
        Assert.Contains("V/S SELECTED button, grey", lines);
        Assert.Contains(lines, l => l.StartsWith("MAG HDG: none", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains(" b ", StringComparison.Ordinal) || l is "SELECTED button, grey" or "MANAGED button, grey");
    }

    // The EFIS CP page: the CSTR, WPT, VORD, NDB and ARPT keys carry no text of their own, their names drawn under them, and
    // the WX, TERR and TRAF keys' over them; all eight read as a row of words and could not be pressed.
    [Fact]
    public void The_efis_backup_keys_take_the_names_drawn_beside_them()
    {
        var lines = PageLines("v2_mfd_fcu_bkup_efis");
        foreach (var name in new[] { "CSTR", "WPT", "VORD", "NDB", "ARPT", "WX", "TERR", "TRAF" })
            Assert.Single(lines, l => l.Kind == "button" && l.Spoken == $"{name} button, grey");
        Assert.DoesNotContain(lines, l => l.Spoken.StartsWith("CSTR WPT", StringComparison.Ordinal) || l.Spoken.StartsWith("WX TERR", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Spoken == "HPA -> INHG button, grey");
        Assert.Contains(lines, l => l.Spoken.Contains("1013 HPA", StringComparison.Ordinal));
    }

    // The baro unit key's label is rebuilt every frame, so a reading across a frame can catch it torn, its text garbage
    // ("Xé\u0018…\u0012"). Never read out: the
    // key reads unreadable, and the MFD window keeps the last good reading of that line.
    [Fact]
    public void A_torn_label_reads_unreadable_and_the_window_keeps_the_last_good_one()
    {
        var page = Load("v2_mfd_fcu_bkup_efis");
        var torn = Read(page with { Texts = page.Texts.Select(t => t.Text == "HPA -> INHG" ? t with { Text = "Xé\u0018\u0001\u0012" } : t).ToList() });
        var key = Assert.Single(torn, l => l.Kind == "button" && Math.Abs(l.ClickX - 126) < 2 && Math.Abs(l.ClickY - 527) < 2);
        Assert.Equal("unreadable button, grey", key.Spoken);
        Assert.DoesNotContain(torn, l => l.Spoken.Any(char.IsControl));
        var good = PageLines("v2_mfd_fcu_bkup_efis");
        Assert.Contains("HPA -> INHG button, grey", A350MfdPage.KeepReadable(good, torn).Select(l => l.Spoken));
        Assert.Equal("unreadable button, grey", A350MfdPage.KeepReadable(Array.Empty<MfdLine>(), torn)
            .Single(l => Math.Abs(l.ClickX - 126) < 2 && Math.Abs(l.ClickY - 527) < 2).Spoken);
    }

    // Review 2026-10-30: the title stands at (34, 130) on every page and keys of other pages share click points (AIRWAYS'
    // INSERT where DEPARTURE's TMPY F-PLN is): a torn title read as the last page's title and swallowed the page change,
    // and a torn key on a new page read as the old page's key. A label torn in most reads kept saying its old state
    // after a press. Lines carry over only between two reads of the same whole title, never the title, three reads at most.
    [Fact]
    public void A_torn_line_is_carried_only_on_the_same_page_never_its_title_and_not_for_long()
    {
        static MfdLine Title(string t) => new("title", t, 34, 130);
        static MfdLine Key(string t) => new("button", t + " button", 126, 527);
        var torn = Key(A350MfdPage.Unreadable);
        var before = new[] { Title("DATA/STATUS"), Key("MODIFY") };
        Assert.Equal(A350MfdPage.Unreadable, A350MfdPage.KeepReadable(before, new[] { Title(A350MfdPage.Unreadable), Key("X") })[0].Spoken);
        Assert.Equal(torn.Spoken, A350MfdPage.KeepReadable(before, new[] { Title("ACTIVE/F-PLN/AIRWAYS"), torn })[1].Spoken);
        IReadOnlyList<MfdLine> shown = new[] { Title("EFIS CONTROL PANEL"), Key("HPA -> INHG") };
        for (int read = 1; read <= 3; read++)
        {
            shown = A350MfdPage.KeepReadable(shown, new[] { Title("EFIS CONTROL PANEL"), torn });
            Assert.Equal("HPA -> INHG button", shown[1].Spoken);
        }
        shown = A350MfdPage.KeepReadable(shown, new[] { Title("EFIS CONTROL PANEL"), torn });   // the fourth torn read in a row
        Assert.Equal(torn.Spoken, shown[1].Spoken);
    }

    // The ATC COM and FUEL pages' prompts: the font's triangle before a word is a delta (FUEL&LOAD's "fFUEL", "fTIME").
    [Theory]
    [InlineData("fFUEL", "delta FUEL")]
    [InlineData("fTIME", "delta TIME")]
    [InlineData("TRUE b MAG", "TRUE to MAG")]
    [InlineData("TRK-FPA b HDG-V/S", "TRK-FPA to HDG-V/S")]
    [InlineData("BI611b", "BI611 (right turn)")]
    [InlineData("DER22f", "DER22 (overfly)")]
    public void The_fonts_symbols_read_as_words(string drawn, string read) =>
        Assert.Equal(read, A350MfdPage.Glyphs(drawn));

    // Plan 09 Task 5 (in the air, 2026-11-03): ATC COM REQUEST's lists hang beside their keys, not under them, and read interleaved
    // with the other keys: "CLIMB TO, VERTICAL, DESCEND TO, LATERAL". On 2.0.0 CLEARANCE's list (GENERIC, DEPARTURE, OCEANIC) hangs
    // left of its key, its top level with the key's.
    [Theory]
    [InlineData("v2_mfd_atc_request_list_open", "CLEARANCE", "WHEN CAN WE EXPECT button, grey",
        "GENERIC button, grey", "DEPARTURE button", "OCEANIC button, grey")]
    public void A_list_beside_its_key_reads_after_it(string fixture, string key, string next, params string[] items)
    {
        var lines = Spoken(fixture);
        int at = lines.IndexOf(key + " button, menu open");
        Assert.True(at >= 0, string.Join(" | ", lines));
        Assert.Equal(items, lines.Skip(at + 1).Take(items.Length));
        Assert.Equal(next, lines[at + 1 + items.Length]);
    }

    // Plan 22's D-ATIS (2026-11-02, handed to plan 09): D-ATIS's boxes hold airports and have no label.
    [Fact]
    public void Datis_airport_boxes_read_airport()
    {
        var lines = Spoken("v2_mfd_atc_datis");
        Assert.Contains("Airport: EDHI, cyan", lines);
        Assert.Contains("Airport: LFBO, cyan", lines);
        Assert.Contains("Airport: LEBL, cyan", lines);
    }

    // The ATIS's last line, "INITIAL CTC YOU HAVE INFO .......", became the label of the airport boxes under it ("INITIAL CTC YOU
    // HAVE INFO 1: VRMM") and was not read: it reads whole.
    [Fact]
    public void Datis_atis_reads_whole_above_the_next_airport_box()
    {
        var lines = Spoken("v2_mfd_atc_datis_received_list");
        Assert.DoesNotContain(lines, l => l.StartsWith("CTC YOU HAVE INFO 1", StringComparison.Ordinal));
        Assert.Contains("CTC YOU HAVE INFO, white", lines);
        Assert.Contains("INCREASED BIRD ACTIVITY. ADVS ON I, white", lines);
    }

    // Plan 22: with UPDATE OR PRINT's list open, "menu open" went to the >>> key under the list, whose top it touches, not to the key it
    // hangs from (four items under UPDATE OR PRINT, 37 px apart, to the >>> key's top).
    [Fact]
    public void An_open_list_names_the_key_it_hangs_from_not_the_one_under_it()
    {
        var lines = Spoken("v2_mfd_atc_datis_print_menu");
        int key = lines.IndexOf("UPDATE OR PRINT button, menu open");
        Assert.True(key >= 0);
        Assert.Equal(new[] { "UPDATE button", "AUTO UPDATE button, grey", "PRINT button", "AUTO PRINT button" }, lines.Skip(key + 1).Take(4));
        Assert.DoesNotContain(">>> button, menu open", lines);
    }

    // Plan 22: the DEPARTURE REQUEST form draws ACFT TYPE, DESTINATION and STATION twice, an empty box 3 px over the filled one, and each
    // read twice ("ACFT TYPE: empty", "ACFT TYPE: A359"). One box, its value.
    [Fact]
    public void A_box_drawn_twice_in_one_place_reads_once()
    {
        var lines = Spoken("v2_mfd_atc_departure_request");
        foreach (var name in new[] { "ACFT TYPE", "DESTINATION", "STATION" })
        {
            Assert.Single(lines, l => l.StartsWith(name + ":", StringComparison.Ordinal));
            Assert.DoesNotContain(name + ": empty", lines);
        }
        Assert.Contains("ACFT TYPE: A359, cyan", lines);
    }

    // A field being typed in is drawn as two runs at one place, the second padded with spaces where the first stands ("39" and "  0";
    // the empty field's placeholder "--" and "  -"); on 2.0.0 the second run is the character under the cursor, drawn black: one
    // text, "390", and the empty field "none" once.
    [Fact]
    public void A_field_being_typed_in_reads_its_text_whole()
    {
        Assert.Contains("CRZ FL: FL 390, cyan", Spoken("v2_mfd_init_crz_fl_typed"));
        Assert.Contains("CRZ FL: FL none, cyan", Spoken("v2_mfd_init_crz_fl_focused"));
    }

    // No MFD test reads a 1.2.8 capture (plan v2-03): those fixtures are gone, and every MFD test reads a v2_mfd_* capture through the
    // unit split. A file in this folder naming one (a quoted name starting mfd_, ground_MFD or pNN_mfd_) fails here.
    [Fact]
    public void No_a350_test_reads_a_1_2_8_mfd_capture()
    {
        var old = new Regex(@"""(?:mfd_|ground_MFD|p\d\d_mfd_)", RegexOptions.CultureInvariant);
        string folder = Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "tests", "MSFSBlindAssist.Tests", "A350");
        var offenders = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, line, i)))
            .Where(p => old.IsMatch(p.line))
            .Select(p => $"{Path.GetFileName(p.f)}:{p.i + 1}: {p.line.Trim()}").ToList();
        Assert.Empty(offenders);
        // Nor is one left in the fixtures (the same names, as the quote before a name would stand).
        Assert.Empty(Directory.GetFiles(A350Fixtures.Dir, "*.json", SearchOption.AllDirectories)
            .Where(f => old.IsMatch('"' + Path.GetFileName(f))));
    }
}
