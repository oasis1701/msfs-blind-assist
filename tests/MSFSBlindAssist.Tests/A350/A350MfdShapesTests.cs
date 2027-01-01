using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 03 Task 3: the shape interpreter. <see cref="A350MfdShapes.ToScreen"/> turns one MFD's own capture into the plain
/// screen model: every text and element in draw order, each text's owner, each element's kind, and the states read from fills and
/// strokes. Each fact is checked on a named 2.0.0 capture (plan v2-03: each side its own capture, <see cref="A350MfdFixtures"/>).</summary>
public class A350MfdShapesTests
{
    private static A350DrawCapture Own(string fixture, int side = 0) => A350MfdFixtures.Own(fixture, side);

    private static MfdScreen Screen(string fixture, int side = 0) => A350MfdFixtures.Screen(fixture, side);

    /// <summary>The captain's MFD of <paramref name="fixture"/> with these shapes recorded (null: none recorded).</summary>
    private static MfdScreen WithShapes(string fixture, IReadOnlyList<DrawnShape>? shapes) =>
        A350MfdShapes.ToScreen(Own(fixture) with { Shapes = shapes }, 0);

    // Every text and every element of the side, nothing dropped: blank, repeated and zero-size ones too.
    [Theory]
    [InlineData("v2_mfd_menu_active_open", 0, 44, 31)]
    [InlineData("v2_mfd_menu_active_open", 1, 39, 26)]
    [InlineData("v2_mfd_insert_next_wpt", 0, 97, 75)]
    [InlineData("v2_mfd_insert_next_wpt", 1, 90, 71)]
    [InlineData("v2_mfd_perf_to", 0, 77, 47)]
    [InlineData("v2_mfd_fcu_bkup_efis", 0, 48, 26)]
    public void ToScreen_keeps_every_text_and_element_of_the_side(string fixture, int side, int texts, int elements)
    {
        var s = Screen(fixture, side);
        Assert.Equal(side, s.Side);
        Assert.Equal(texts, s.Texts.Count(t => t.Owner != MfdScreenText.FromShape));
        Assert.Equal(elements, s.Elements.Count(e => e.Class != A350MfdShapes.NotepadBar));
    }

    // The texts and elements keep the capture's order and values: the side's texts in the order drawn, exactly as drawn.
    [Fact]
    public void ToScreen_keeps_the_draw_order_and_the_raw_texts()
    {
        var cap = Own("v2_mfd_fcu_bkup_efis");
        var s = A350MfdShapes.ToScreen(cap, 0);
        Assert.Equal(cap.Texts.Select(t => (t.Text, t.X, t.Y, t.Colour)), s.Texts.Where(t => t.Owner != MfdScreenText.FromShape)
            .Select(t => (t.Text, t.X, t.Y, t.Colour)));
        Assert.Contains(s.Texts, t => string.IsNullOrWhiteSpace(t.Text));   // the EFIS keys' blank light texts stay
        Assert.Equal(cap.Elements.Select(e => (e.Class, e.X, e.Y, e.RectW, e.RectH)),
            s.Elements.Where(e => e.Class != A350MfdShapes.NotepadBar).Select(e => (e.Class, e.X, e.Y, e.W, e.H)));
    }

    // Owner is the last element laid out at or before the text: it never goes down along the texts (a made-up text aside).
    [Theory]
    [InlineData("v2_mfd_insert_next_wpt", 0)]
    [InlineData("v2_mfd_insert_next_wpt", 1)]
    [InlineData("v2_mfd_menu_active_open", 0)]
    [InlineData("v2_mfd_perf_to", 0)]
    [InlineData("v2_mfd_perf_appr", 0)]
    [InlineData("v2_mfd_fcu_bkup_efis", 0)]
    public void ToScreen_owner_never_decreases(string fixture, int side)
    {
        var s = Screen(fixture, side);
        var owners = s.Texts.Where(t => t.Owner != MfdScreenText.FromShape).Select(t => t.Owner).ToList();
        Assert.All(owners, o => Assert.InRange(o, MfdScreenText.PageOwn, s.Elements.Count - 1));
        for (int i = 1; i < owners.Count; i++)
            Assert.True(owners[i] >= owners[i - 1], $"text {i} owner {owners[i]} after {owners[i - 1]}");
    }

    // On INSERT NEXT WPT the page's first texts are laid out before every element of its own: they are the page's own.
    [Fact]
    public void ToScreen_texts_before_every_element_are_the_pages_own()
    {
        var cap = Own("v2_mfd_insert_next_wpt");
        var s = A350MfdShapes.ToScreen(cap, 0);
        int first = cap.Elements.First().TextStart;
        Assert.True(first > 0);
        Assert.All(s.Texts.Take(first), t => Assert.Equal(MfdScreenText.PageOwn, t.Owner));
        Assert.NotEqual(MfdScreenText.PageOwn, s.Texts[first].Owner);
    }

    // The model's invariants on every 2.0.0 MFD capture, both sides: every text and element of the side kept, in order; owners never
    // going down; a text made from a shape and the notepad's bar only at the ends.
    [Fact]
    public void ToScreen_keeps_its_invariants_on_every_mfd_fixture()
    {
        var files = A350MfdFixtures.All();
        Assert.True(files.Count >= 77, $"{files.Count} fixtures");
        foreach (var file in files)
            for (int side = 0; side < 2; side++)
            {
                if (A350MfdFixtures.Reading(file, side).Shown is not { } shown) continue;   // v2_mfd_dark: no MFD drawn
                var cap = shown.Capture;
                var s = A350MfdShapes.ToScreen(cap, side);
                var made = s.Texts.SkipWhile(t => t.Owner != MfdScreenText.FromShape).ToList();
                Assert.All(made, t => Assert.Equal(MfdScreenText.FromShape, t.Owner));
                var texts = s.Texts.Take(s.Texts.Count - made.Count).ToList();
                Assert.Equal(cap.Texts.Select(t => t.Text), texts.Select(t => t.Text));
                for (int i = 1; i < texts.Count; i++)
                    Assert.True(texts[i].Owner >= texts[i - 1].Owner, $"{file} side {side} text {i}");
                var bars = s.Elements.Count(e => e.Class == A350MfdShapes.NotepadBar);
                Assert.InRange(bars, 0, 1);
                if (bars == 1) Assert.Equal(A350MfdShapes.NotepadBar, s.Elements[^1].Class);
                Assert.Equal(cap.Elements.Select(e => e.Class), s.Elements.SkipLast(bars).Select(e => e.Class));
                Assert.All(texts, t => Assert.InRange(t.Owner, MfdScreenText.PageOwn, s.Elements.Count - 1 - bars));
            }
    }

    // The inventory's rule on INSERT NEXT WPT: each text's owner is the last element whose TextStart (the texts drawn before it) is at
    // or before the text; the pop-up's list box (DropdownTextBox) is laid out just before its text box (BaseUITextBox).
    [Fact]
    public void ToScreen_gives_a_text_its_last_element_laid_out_before_it()
    {
        var s = Screen("v2_mfd_insert_next_wpt");
        Assert.Equal("-------", s.Texts[86].Text);
        Assert.Equal(63, s.Texts[86].Owner);
        Assert.Equal("BaseUITextBox", s.Elements[63].Class);
        Assert.Equal("DropdownTextBox", s.Elements[62].Class);
        // The pop-up's title and waypoint are its own; the next pop-up's first text, the flight number, is NEW DEST's.
        Assert.Equal(("INSERT NEXT WPT FROM", 60), (s.Texts[81].Text, s.Texts[81].Owner));
        Assert.Equal("NextWaypointPopup", s.Elements[60].Class);
        Assert.Equal(("DLH350", 64), (s.Texts[87].Text, s.Texts[87].Owner));
    }

    // Each MFD is drawn in its own coordinates (plan v2-03): the first officer's texts and elements read where its own capture puts
    // them, never shifted, and its owners count on its own list.
    [Fact]
    public void ToScreen_gives_the_first_officers_side_its_own_positions()
    {
        var cap = Own("v2_mfd_insert_next_wpt", 1);
        var s = Screen("v2_mfd_insert_next_wpt", 1);
        Assert.Equal(1, s.Side);
        Assert.Equal(cap.Texts.Select(t => (t.X, t.Y)), s.Texts.Where(t => t.Owner != MfdScreenText.FromShape).Select(t => (t.X, t.Y)));
        Assert.Equal(cap.Elements.Select(e => e.X), s.Elements.Where(e => e.Class != A350MfdShapes.NotepadBar).Select(e => e.X));
        Assert.All(s.Texts, t => Assert.InRange(t.X, 0, A350MfdOwnScreenTests.MfdWidth));
        Assert.Equal(MfdScreenText.PageOwn, s.Texts[0].Owner);
    }

    // Each element's kind by its class, as the inventory's table gives it.
    [Theory]
    [InlineData("BaseUIButton", "button")]
    [InlineData("CheckListItemUIButton", "button")]
    [InlineData("WidgetSwitcherTabButton", "button")]
    [InlineData("NotepadTextbox", "textbox")]
    [InlineData("BaseUITextBox", "textbox")]
    [InlineData("DropdownVariable", "dropdown")]
    [InlineData("UIRectangleCheckbox", "checkbox")]
    [InlineData("WidgetSwitcherTab", "tab")]
    [InlineData("SpeedAltDropdownMenu", "menu")]
    [InlineData("FlightplanButtonActionButton", "menuitem")]
    [InlineData("DropdownMenuContainer", "list")]
    [InlineData("BaseFlightPlanButton", "row")]
    [InlineData("NewDestPopup", "popup")]
    [InlineData("NotepadBar", "popup")]
    [InlineData("BaseUILabel", "label")]
    [InlineData("WidgetSwitcherUI", "other")]
    [InlineData("SurvControlsBoxItem", "other")]
    [InlineData("SomethingNew", "other")]
    public void ToScreen_kinds_follow_the_table(string cls, string kind) => Assert.Equal(kind, A350MfdShapes.KindOf(cls));

    private static IEnumerable<MfdScreenElement> OfClass(MfdScreen s, string cls) => s.Elements.Where(e => e.Class == cls);

    private static bool Has(MfdScreenElement e, MfdElementState flag) => e.State.HasFlag(flag);

    // Row 25: a rectangle check box is on the screen only while its fill is drawn: POSITION/NAVAIDS keeps two that never are (as RAD
    // NAV did on 1.2.8), the printer page's six are. Every other element is shown. With no shapes recorded, no rectangle box is.
    [Fact]
    public void ToScreen_shows_a_rectangle_box_only_while_its_fill_is_drawn()
    {
        var navaids = Screen("v2_mfd_position_navaids");
        Assert.Equal(2, OfClass(navaids, "UIRectangleCheckbox").Count());
        Assert.All(OfClass(navaids, "UIRectangleCheckbox"), e => Assert.False(Has(e, MfdElementState.Shown)));
        var printer = Screen("v2_mfd_data_printer");
        Assert.Equal(6, OfClass(printer, "UIRectangleCheckbox").Count());
        Assert.All(OfClass(printer, "UIRectangleCheckbox"), e => Assert.True(Has(e, MfdElementState.Shown)));
        var bare = WithShapes("v2_mfd_data_printer", null);
        Assert.All(OfClass(bare, "UIRectangleCheckbox"), e => Assert.False(Has(e, MfdElementState.Shown)));
    }

    // Row 34: a rectangle check box is checked while a cyan stroke crosses it. On 2.0.0's printer page every box is clear (no AUTO PRINT
    // on), and none is checked with no shapes recorded.
    [Fact]
    public void ToScreen_marks_an_uncrossed_rectangle_box_unchecked()
    {
        static List<float> Checked(MfdScreen s) =>
            OfClass(s, "UIRectangleCheckbox").Where(e => Has(e, MfdElementState.Checked)).Select(e => e.Y).ToList();
        Assert.Empty(Checked(Screen("v2_mfd_data_printer")));
        Assert.Empty(Checked(WithShapes("v2_mfd_data_printer", null)));
    }

    [Fact]
    public void ToScreen_marks_a_crossed_rectangle_box_checked()
    {
        Assert.Single(OfClass(Screen("v2_mfd_data_printer_ticked"), "UIRectangleCheckbox"), e => Has(e, MfdElementState.Checked));
        Assert.DoesNotContain(OfClass(Screen("v2_mfd_data_printer"), "UIRectangleCheckbox"), e => Has(e, MfdElementState.Checked));
    }

    // Row 35: a check box is checked while it is filled inside: PERF T.O's TOGA, not its FLEX; PERF APPR's FULL, not its CONF3.
    [Theory]
    [InlineData("v2_mfd_perf_to")]
    [InlineData("v2_mfd_perf_appr")]
    public void ToScreen_marks_a_filled_check_box_checked(string fixture)
    {
        var boxes = OfClass(Screen(fixture), "BaseUICheckbox").ToList();
        Assert.Equal(2, boxes.Count);
        Assert.Single(boxes, e => Has(e, MfdElementState.Checked));
        Assert.DoesNotContain(WithShapes(fixture, null).Elements, e => Has(e, MfdElementState.Checked));
        // A checklist's line is a button whose state no shape gives (the checklist menu's lines, 2.0.0).
        var checklist = Screen("v2_mfd_cl_menu");
        Assert.Contains(checklist.Elements, e => e.Class.StartsWith("CheckList", StringComparison.Ordinal));
        Assert.DoesNotContain(checklist.Elements, e => Has(e, MfdElementState.Checked));
    }

    // Ticked, a checklist's line is drawn green and no shape says so: its state is read from its colour (A350MfdPage.ChecklistItems).
    [Theory]
    [InlineData("v2_mfd_checklist_parking")]
    [InlineData("v2_mfd_checklist_ticked")]
    public void ToScreen_leaves_a_ticked_checklist_line_unchecked(string fixture)
    {
        var items = OfClass(Screen(fixture), "CheckListItemUIButton").ToList();
        Assert.Equal(4, items.Count);
        Assert.DoesNotContain(items, e => Has(e, MfdElementState.Checked));
    }

    private static bool IsTextBox(MfdScreenElement e) => e.Class != "NotepadTextbox"
        && (e.Class.EndsWith("TextBox", StringComparison.Ordinal) || e.Class.EndsWith("Textbox", StringComparison.Ordinal));

    // Rows 36 and 38: a text box is Enabled while its frame is stroked. VERT REV's constraint boxes are drawn unframed until chosen; a
    // REQUEST page keeps every template's boxes in the draw, framed only while up. With no shapes recorded, null or none, every box is
    // framed. Any class with no Enabled test of its own is Enabled.
    [Theory]
    [InlineData("v2_mfd_vert_rev_alt")]
    [InlineData("v2_mfd_atc_departure_request")]
    public void ToScreen_marks_a_framed_text_box_enabled(string fixture)
    {
        var boxes = Screen(fixture).Elements.Where(e => IsTextBox(e) && e.W > 0 && e.H > 0).ToList();
        Assert.Contains(boxes, e => Has(e, MfdElementState.Enabled));
        Assert.Contains(boxes, e => !Has(e, MfdElementState.Enabled));
        foreach (var shapes in new[] { null, Array.Empty<DrawnShape>() })
            Assert.All(WithShapes(fixture, shapes).Elements.Where(IsTextBox), e => Assert.True(Has(e, MfdElementState.Enabled)));
        Assert.All(Screen(fixture).Elements.Where(e => !IsTextBox(e) && e.Class != "BaseTexturedButton"),
            e => Assert.True(Has(e, MfdElementState.Enabled)));
    }

    // Row 37: a textured key is Enabled while it is filled: on the DEPARTURE REQUEST page, its delete-request keys. With no shapes
    // recorded, none is.
    [Fact]
    public void ToScreen_marks_a_filled_textured_key_enabled()
    {
        Assert.Contains(OfClass(Screen("v2_mfd_atc_departure_request"), "BaseTexturedButton"), e => Has(e, MfdElementState.Enabled));
        Assert.DoesNotContain(OfClass(WithShapes("v2_mfd_atc_departure_request", null), "BaseTexturedButton"),
            e => Has(e, MfdElementState.Enabled));
    }

    // Row 41: the tab the page is on is filled black, the others dark grey. With no shapes recorded, no tab is selected.
    [Theory]
    [InlineData("v2_mfd_menu_active_open")]
    [InlineData("v2_mfd_perf_to")]
    public void ToScreen_marks_the_selected_tab(string fixture)
    {
        var tabs = OfClass(Screen(fixture), "WidgetSwitcherTab").ToList();
        Assert.True(tabs.Count > 1);
        Assert.Single(tabs, e => Has(e, MfdElementState.Selected));
        Assert.DoesNotContain(WithShapes(fixture, null).Elements, e => Has(e, MfdElementState.Selected));
        Assert.DoesNotContain(Screen(fixture).Elements, e => e.Class != "WidgetSwitcherTab" && Has(e, MfdElementState.Selected));
    }

    // Row 12: the open notepad's light bar across the scratchpad's row is an element of its own, after every element, open. On the
    // first officer's MFD (live 2026-12-22): open on DATA/STATUS and on the checklists, which have no box; closed again on DATA/STATUS.
    [Theory]
    [InlineData("v2_mfd_fo_notepad_empty")]
    [InlineData("v2_mfd_fo_notepad_checklists")]
    public void ToScreen_adds_the_open_notepads_bar(string fixture)
    {
        var s = Screen(fixture, 1);
        var bar = Assert.Single(OfClass(s, A350MfdShapes.NotepadBar));
        Assert.Equal(s.Elements[^1], bar);
        Assert.True(Has(bar, MfdElementState.Open));
        Assert.Empty(OfClass(Screen("v2_mfd_fo_notepad_closed", 1), A350MfdShapes.NotepadBar));
    }

    [Fact]
    public void ToScreen_adds_no_bar_while_the_notepad_is_closed()
    {
        Assert.Empty(OfClass(Screen("v2_mfd_insert_next_wpt"), A350MfdShapes.NotepadBar));
        Assert.All(A350MfdFixtures.All().Where(f => f != "v2_mfd_dark" && !f.StartsWith("v2_mfd_notepad_", StringComparison.Ordinal)),
            f => Assert.Empty(OfClass(Screen(f), A350MfdShapes.NotepadBar)));
    }

    // Row 8: a black text drawn on a filled box carries the box's color as its Background, its own color staying black: TMPY on
    // yellow and the page's title on the grey title bar (on 2.0.0 also the scratchpad's message, black on its message color). Every
    // text with one is black, and none has one with no shapes recorded.
    [Theory]
    [InlineData("v2_mfd_fpln_tmpy_hold")]
    [InlineData("v2_mfd_vert_rev_cms_tmpy")]
    public void ToScreen_gives_a_black_text_its_box(string fixture)
    {
        var s = Screen(fixture);
        var tmpy = Assert.Single(s.Texts, t => t.Text == "TMPY" && t.Background != null);
        Assert.Equal("black", A350Rgba.NameOf(tmpy.Colour));
        Assert.Equal("yellow", A350Rgba.NameOf(tmpy.Background));
        Assert.Contains(s.Texts, t => t.Y is >= 108 and < 150 && A350Rgba.NameOf(t.Background) == "grey");
        Assert.All(s.Texts.Where(t => t.Background != null), t => Assert.Equal("black", A350Rgba.NameOf(t.Colour)));
        Assert.All(WithShapes(fixture, null).Texts, t => Assert.Null(t.Background));
    }

    // Row 10: PERF's green dot speed has no text, only a drawn green circle: ToScreen adds a white "Green dot" at the circle's lower
    // left, after every other text, owned by no element. On 2.0.0 PERF APPR and GA draw it on the stand (PERF T.O does not); the first
    // officer's side, on F-PLN, has none, nor any with no shapes recorded.
    [Theory]
    [InlineData("v2_mfd_perf_appr")]
    [InlineData("v2_mfd_perf_ga")]
    public void ToScreen_reads_the_green_dot(string fixture)
    {
        var s = Screen(fixture);
        var dot = Assert.Single(s.Texts, t => t.Owner == MfdScreenText.FromShape);
        Assert.Same(dot, s.Texts[^1]);
        Assert.Equal("Green dot", dot.Text);
        Assert.Equal("white", A350Rgba.NameOf(dot.Colour));
        Assert.Null(dot.Background);
        Assert.DoesNotContain(WithShapes(fixture, null).Texts, t => t.Owner == MfdScreenText.FromShape);
        Assert.DoesNotContain(Screen(fixture, 1).Texts, t => t.Owner == MfdScreenText.FromShape);
    }

    [Fact]
    public void ToScreen_reads_no_green_dot_off_perf() =>
        Assert.DoesNotContain(Screen("v2_mfd_insert_next_wpt").Texts, t => t.Owner == MfdScreenText.FromShape);

    // Row 51: an open list's scrollbar thumb gives the first row shown (Scroll) and how many rows the list holds (Total), on every
    // drop-down row of the side, copies and zero-size ones too; a short list has no thumb, so all its rows. Other elements carry 0.
    // (On 2.0.0 only the frame's menus and short pop-up lists were captured open: plan 09 captures a long one.)
    [Theory]
    [InlineData("v2_mfd_menu_active_open", 0, 5)]
    [InlineData("v2_mfd_menu_data_open", 0, 6)]
    [InlineData("v2_mfd_init_cpny_received", 0, 2)]
    public void ToScreen_gives_the_list_scroll(string fixture, int scroll, int total)
    {
        var s = Screen(fixture);
        var rows = OfClass(s, "DropdownButtonUI").ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, e => Assert.Equal((scroll, total), ((int)e.Scroll, e.Total)));
        Assert.All(s.Elements.Where(e => e.Class != "DropdownButtonUI"), e => Assert.Equal((0f, 0), (e.Scroll, e.Total)));
        // With no shapes recorded there is no thumb: the list is its rows.
        int drawn = rows.Where(e => e.W > 0 && e.H > 0).Select(e => (e.X, e.Y)).Distinct().Count();
        Assert.All(OfClass(WithShapes(fixture, null), "DropdownButtonUI"), e => Assert.Equal((0f, drawn), (e.Scroll, e.Total)));
    }

    // The departures of a runway of OMDB, ten, moved down by one: nine are drawn, the last one boxed.
    [Fact]
    public void ToScreen_gives_a_long_lists_scroll()
    {
        var rows = OfClass(Screen("v2_mfd_departure_sid_list_scrolled"), "DropdownButtonUI").ToList();
        Assert.Equal(9, rows.Count);
        Assert.All(rows, e => Assert.Equal((1f, 10), (e.Scroll, e.Total)));
        Assert.True(Has(rows[^1], MfdElementState.Highlighted));
    }

    // Row 52: the row under the KCCU's cyan box is Highlighted: on 2.0.0 a frame menu opens with its first row boxed; none with no
    // shapes recorded. The flag is on one element only, the boxed row's first copy.
    [Theory]
    [InlineData("v2_mfd_menu_active_open", 0)]
    [InlineData("v2_mfd_menu_data_open", 0)]
    [InlineData("v2_mfd_init_cpny_received", null)]
    public void ToScreen_marks_the_boxed_list_row(string fixture, int? row)
    {
        var s = Screen(fixture);
        var rows = A350MfdShapes.ListRows(s.Elements);
        var marked = Enumerable.Range(0, s.Elements.Count).Where(i => Has(s.Elements[i], MfdElementState.Highlighted)).ToList();
        Assert.Equal(row is int r ? new[] { rows[r] } : Array.Empty<int>(), marked);
        Assert.DoesNotContain(WithShapes(fixture, null).Elements, e => Has(e, MfdElementState.Highlighted));
    }

    [Fact]
    public void ToScreen_kinds_every_element_of_a_page()
    {
        var s = Screen("v2_mfd_insert_next_wpt");
        Assert.Equal("dropdown", s.Elements[62].Kind);
        Assert.Equal("textbox", s.Elements[63].Kind);
        Assert.Contains(s.Elements, e => e.Kind == "popup" && e.Class == "NextWaypointPopup");
    }
}
