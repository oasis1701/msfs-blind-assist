using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 09 Task 4: a long list on the MFD (OMDB 12R's SIDs, ten under nine rows; measured on 1.2.8, 2026-11-03). The KCCU's
/// DOWN moves a cyan box down the rows, from the first, and once it stands on the last row each press scrolls the list a row; at the
/// list's end DOWN does nothing, and SCROLL_DOWN never moves a list. The scrollbar's thumb, right of the rows, is as long against the
/// rows as the rows are against the list, and as far down.</summary>
public class A350MfdListTests
{
    private const string NeedsLongList = "needs a 2.0.0 capture: a long list scrolled (OMDB 12R's SIDs, nine rows of ten), plan 09";

    private static MfdList? ListOf(string fixture, int side = 0) => A350MfdShapes.ListOfCapture(A350MfdFixtures.Own(fixture, side));

    // 2.0.0 (captured on the stand): the frame's menus open with their first row boxed; the INIT page's company route list is short.
    [Fact]
    public void The_list_reads_its_rows_place_and_highlight()
    {
        Assert.Equal(new MfdList(5, 0, 5, 0), ListOf("v2_mfd_menu_active_open"));
        Assert.Equal(new MfdList(6, 0, 6, 0), ListOf("v2_mfd_menu_data_open"));
        Assert.Equal(new MfdList(6, 0, 6, 0), ListOf("v2_mfd_fo_menu_position_open", 1));
        Assert.Equal(new MfdList(2, 0, 2, null), ListOf("v2_mfd_init_cpny_received"));
        Assert.Null(ListOf("v2_mfd_active_init"));
    }

    // The long lists of 2.0.0: OTHH 34L's 22 arrivals before and after Page Down's 17 presses (2026-12-24), DIRECT TO's ten waypoints.
    [Fact]
    public void A_recorded_long_list_reads_its_place()
    {
        var top = ListOf("v2_mfd_star_list_p1");
        Assert.Equal(new MfdList(9, 0, 22, 0), top);
        Assert.Equal(17, A350MfdPage.PageDownPresses(top!.Value));
        Assert.Equal(new MfdList(9, 9, 22, 8), ListOf("v2_mfd_star_list_p2"));
        Assert.Equal(new MfdList(9, 0, 10, 0), ListOf("v2_mfd_dir_list"));

        var page2 = A350MfdWindow.PageLines(A350MfdFixtures.Own("v2_mfd_star_list_p2"), dark: false).Listed;
        Assert.Equal("TOSN2J button", page2[A350MfdListSearch.Find(page2, -1, "TOSN")!.Value].Spoken);
        Assert.Null(A350MfdListSearch.Find(page2, -1, "TRANS"));   // a key of the page, not of the list
    }

    // ATC REQUEST's CLEARANCE list (GENERIC, DEPARTURE, OCEANIC, 40 px apart) has no scrollbar: the 179 px wide fill of the
    // "WHEN CAN WE EXPECT" key flush right of its rows is that key, not a thumb. Three rows, all of them, none scrolled.
    [Fact]
    public void A_key_beside_a_list_is_no_scroll_thumb() =>
        Assert.Equal(new MfdList(3, 0, 3, null), ListOf("v2_mfd_atc_request_list_open"));

    // A long list made from the measured geometry of 1.2.8's OMDB 12R SIDs (2026-11-03, the p09 captures): nine rows 32 px apart from
    // y 399, x 372 to 561; a 20 px wide grey thumb 259 px long at x 563 (ten SIDs under nine rows), at the top, one row down, or
    // between. The thumb path is pinned here until a 2.0.0 capture of a long list exists.
    internal static A350DrawCapture LongList(float thumbTop, int? boxedRow = null, float thumbWidth = 20, bool keyUnderThumb = false)
    {
        var grey = new A350Rgba(0.39607844f, 0.39607844f, 0.4392157f, 1);
        var elements = Enumerable.Range(0, 9)
            .Select(i => new DrawnElement(i + 1, "DropdownButtonUI", 372, 399 + 32 * i, 189, 32, 372, 399 + 32 * i, 0)).ToList();
        var shapes = new List<DrawnShape> { new("fill", 563, thumbTop, 563 + thumbWidth, thumbTop + 259, 0, grey) };
        if (keyUnderThumb)
            elements.Add(new DrawnElement(20, "DualTextButton", 563, thumbTop, thumbWidth, 259, 563, thumbTop, 0));
        if (boxedRow is int r)
            shapes.Add(new DrawnShape("stroke", 372, 399 + 32 * r, 561, 431 + 32 * r, 0, A350Rgba.Of("cyan")));
        return new A350DrawCapture("DU_A350 0", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), elements, null, 0) { Shapes = shapes };
    }

    [Theory]
    [InlineData(399f, null, 0)]      // at the top, the list just opened
    [InlineData(413f, 4, 0)]         // half a row down still reads the top (rounded)
    [InlineData(427f, 8, 1)]         // at the end: the box on the last row
    public void A_narrow_fill_right_of_the_rows_is_the_scroll_thumb(float thumbTop, int? boxed, int first) =>
        Assert.Equal(new MfdList(9, first, 10, boxed), A350MfdShapes.ListOfCapture(LongList(thumbTop, boxed)));

    [Fact]
    public void A_thumb_in_the_middle_of_a_long_list_reads_its_place()
    {
        // Thirty rows under nine: a thumb 9/30 of the rows' height, a third of the way down.
        var thumb = new DrawnShape("fill", 563, 399 + 288f / 3, 583, 399 + 288f / 3 + 288f * 9 / 30, 0, A350Rgba.Of("grey"));
        var cap = LongList(399) with { Shapes = new[] { thumb } };
        Assert.Equal(new MfdList(9, 10, 30, null), A350MfdShapes.ListOfCapture(cap));
    }

    [Fact]
    public void A_wide_fill_or_an_elements_own_fill_is_no_scroll_thumb()
    {
        Assert.Equal(new MfdList(9, 0, 9, null), A350MfdShapes.ListOfCapture(LongList(427, thumbWidth: 179)));
        Assert.Equal(new MfdList(9, 0, 9, null), A350MfdShapes.ListOfCapture(LongList(427, keyUnderThumb: true)));
    }

    // From the top, eight presses take the box to the last row and one more scrolls the list's one row left.
    [Fact]
    public void PageDown_moves_the_list_a_screen_and_reads_it()
    {
        Assert.Equal(9, A350MfdPage.PageDownPresses(new MfdList(9, 0, 10, null)));
        Assert.Equal(8 - 2 + 9, A350MfdPage.PageDownPresses(new MfdList(9, 0, 30, 2)));   // a screen: nine rows on
        Assert.Equal(3 + 5, A350MfdPage.PageUpPresses(new MfdList(9, 5, 30, 3)));          // up to the top row, then the five above
    }

    // The window reads the list again only once the draw shows it moved, never the screen it had.
    [Fact]
    public void The_window_reads_only_after_the_list_has_moved()
    {
        var top = A350MfdShapes.ListOfCapture(LongList(399))!.Value;
        var end = A350MfdShapes.ListOfCapture(LongList(427, 8))!.Value;
        Assert.True(A350MfdPage.ListMoved(top, end));
        Assert.False(A350MfdPage.ListMoved(top, top));
    }

    [Fact]
    public void PageDown_at_the_end_says_end_of_list()
    {
        Assert.Null(A350MfdPage.PageDownPresses(new MfdList(9, 1, 10, 8)));
        Assert.Null(A350MfdPage.PageDownPresses(A350MfdShapes.ListOfCapture(LongList(427, 8))!.Value));
        Assert.Null(A350MfdPage.PageUpPresses(new MfdList(9, 0, 10, 0)));
    }

    [Fact]
    public void A_short_list_sends_no_scroll_key()
    {
        Assert.Null(A350MfdPage.PageDownPresses(ListOf("v2_mfd_menu_active_open")!.Value));
        Assert.Null(A350MfdPage.PageDownPresses(ListOf("v2_mfd_init_cpny_received")!.Value));
    }

    // The cyan box a sighted pilot follows: the row under it says so.
    [Fact]
    public void The_highlighted_row_says_so()
    {
        var shown = A350MfdWindow.PageLines(A350MfdFixtures.Own("v2_mfd_menu_active_open"), dark: false).Shown;
        Assert.Contains("F-PLN, button, highlighted", shown);
        Assert.Single(shown, l => l.Contains("highlighted", StringComparison.Ordinal));
    }

    // Two lists open at once (live 2026-12-25: DATA/NAVAID's CLASS left open, then POSITION's menu). Read as one, thirteen rows of
    // eighteen, NAVAIDS was picked with the KCCU's keys, which moved CLASS's box to DME; a click on it opens the page.
    [Fact]
    public void Two_open_lists_are_two()
    {
        const string fixture = "v2_mfd_data_new_navaid_two_menus";
        var lines = A350MfdFixtures.Lines(fixture);
        var spoken = lines.Select(l => l.Spoken).ToList();
        int position = spoken.IndexOf("POSITION button, menu open");
        Assert.True(position >= 0, string.Join(" | ", spoken));
        Assert.Equal(new[] { "MONITOR button", "REPORT button", "NAVAIDS button", "IRS button", "GNSS button", "TIME button", "SEC INDEX button" },
            spoken.Skip(position + 1).Take(7));
        var own = A350MfdFixtures.Own(fixture, 0);
        var navaids = lines.First(l => l.Spoken == "NAVAIDS button");
        Assert.Equal(new MfdList(6, 0, 6, 0), A350MfdShapes.ListOfCapture(own, navaids.ClickX));
        Assert.Equal(new MfdList(7, 0, 7, 0), A350MfdShapes.ListOfCapture(own, lines.First(l => l.Spoken == "DME button").ClickX));
        Assert.Equal(2, A350MfdListSearch.Row(lines, "NAVAIDS"));
        Assert.Equal(1, A350MfdListSearch.Row(lines, "DME"));
        // A waypoint flown twice: the one chosen, by its place, never the first of the name.
        var twice = new[] { "OTHH", "MUXED", "PASID", "MUXED" }.Select((n, i) => new MfdLine("menuitem", n + " button", 100, 200 + 40 * i)).ToList();
        Assert.Equal(3, A350MfdListSearch.Row(twice, "MUXED", twice[3]));
        Assert.Equal(1, A350MfdListSearch.Row(twice, "MUXED", twice[1]));
        Assert.Equal(1, A350MfdListSearch.Row(twice, "MUXED"));
        // The list has moved by a row: which of the two was meant cannot be told. One alone is found wherever it is.
        Assert.Null(A350MfdListSearch.Row(twice, "MUXED", twice[2]));
        Assert.Equal(2, A350MfdListSearch.Row(twice, "PASID", twice[0]));
        Assert.True(A350MfdListSearch.IsAt(twice, "MUXED", 3));
        Assert.False(A350MfdListSearch.IsAt(twice, "MUXED", 2));
        // The menu that has just opened over the list still open takes the pilot.
        Assert.Equal(position + 1, A350MfdPage.MenuJustOpened(A350MfdFixtures.Lines("v2_mfd_data_new_navaid_class_list"), lines));
    }
}
