namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The MFD's shape interpreter (pure): one MFD's own capture as a plain screen model (<see cref="MfdScreen"/>). On the A350 2.0.0 each
/// MFD is a display of its own inside a display unit, and the display service hands out its own capture, in its own coordinates
/// (<see cref="A350ScreenReading"/>, cut by <see cref="A350UnitSplit"/>): both sides are read alike, from the same own coordinates, and
/// no side is shifted. It holds only what needs the capture's own structure, its fills and its strokes: the texts and elements in
/// draw order, each text's owner, each element's kind and the state flags read from what was painted. It makes no decision of the
/// page's composition (<see cref="A350MfdPage"/>): it hides, drops, merges and reorders nothing.
/// </summary>
public static class A350MfdShapes
{
    /// <summary>An MFD's own capture as the MFD's lines: its screen (<see cref="ToScreen"/>), composed by the page.</summary>
    public static IReadOnlyList<MfdLine> ReadCapture(A350DrawCapture own) => A350MfdPage.Read(ToScreen(own));

    /// <summary>An MFD's own capture's open list (<see cref="A350MfdPage.ListOf"/>), or null with none open.</summary>
    public static MfdList? ListOfCapture(A350DrawCapture own, float? at = null) => A350MfdPage.ListOf(ToScreen(own), at);

    /// <summary>An MFD's own capture (one display's, in its own coordinates) as its screen model. <paramref name="side"/> only
    /// labels the screen (<see cref="MfdScreen.Side"/>, which composition does not read): it moves nothing.</summary>
    public static MfdScreen ToScreen(A350DrawCapture own, int side = 0)
    {
        ArgumentNullException.ThrowIfNull(own);
        var capture = own;

        // Every element, in draw order: zero-size ones and repeats too.
        var raw = capture.Elements.ToList();
        var elements = raw.Select(e => new MfdScreenElement(KindOf(e.Class), e.Class, e.X, e.Y, e.RectW, e.RectH,
            StateOf(e, capture.Shapes), 0, 0)).ToList();

        // An open list's rows (as the MFD draws them, at most nine, one under the other: 32 px apart on OMDB 12R's SIDs, 40 on 2.0.0's
        // ATC CLEARANCE list): its scrollbar's thumb, right of the rows, is as long against them as the rows are against the list, and
        // as far down as the list is scrolled (OMDB 12R's ten SIDs under nine rows, live 2026-11-03). A thumb is narrow (ThumbMaxWidth)
        // and is no element's own fill: a key drawn flush right of the rows (2.0.0's "WHEN CAN WE EXPECT", 179 px wide beside the
        // CLEARANCE list) is not one. Every drop-down row carries the list's place, copies and zero-size ones too (with two lists open,
        // each its own).
        var lists = A350MfdPage.Lists(elements);
        foreach (var rows in lists)
        {
            var r = rows.Select(i => raw[i]).ToList();
            float x0 = r.Min(e => e.X), x1 = r.Max(e => e.X + e.RectW), top = r.Min(e => e.Y), bottom = r.Max(e => e.Y + e.RectH);
            float rowH = (bottom - top) / r.Count;
            var shapes = capture.Shapes ?? Array.Empty<DrawnShape>();
            var thumb = shapes.FirstOrDefault(s => s.Kind == "fill" && s.Image == 0
                && s.X0 >= x1 - 2 && s.X0 <= x1 + 12 && s.Y0 >= top - 3 && s.Y1 <= bottom + 3 && s.Y1 > s.Y0
                && s.X1 - s.X0 <= ThumbMaxWidth && !raw.Any(e => IsOwnFill(s, e)));
            int total = r.Count, first = 0;
            if (thumb != null && thumb.Y1 - thumb.Y0 < bottom - top - rowH / 2)
            {
                total = (int)Math.Round(r.Count * (bottom - top) / (thumb.Y1 - thumb.Y0));
                first = (int)Math.Round((thumb.Y0 - top) / (bottom - top) * total);
            }
            for (int i = 0; i < elements.Count; i++)
                if (elements[i].Class == ListRow && (lists.Count == 1 || A350MfdPage.SameList(elements[i], elements[rows[0]])))
                    elements[i] = elements[i] with { Scroll = first, Total = total };
            // The KCCU's cyan box marks the row DOWN and UP move (on 1.2.8 none on a list just opened; on 2.0.0 a frame menu opens
            // with its first row boxed): its first copy is Highlighted.
            var box = shapes.FirstOrDefault(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "cyan" && s.X0 >= x0 - 4 && s.X1 <= x1 + 4
                && (s.Y0 + s.Y1) / 2 >= top && (s.Y0 + s.Y1) / 2 < bottom);
            if (box != null)
            {
                int boxed = rows[Math.Clamp((int)((((box.Y0 + box.Y1) / 2) - top) / rowH), 0, r.Count - 1)];
                elements[boxed] = elements[boxed] with { State = elements[boxed].State | MfdElementState.Highlighted };
            }
        }

        // Every text, in draw order: blank, torn, repeated and covered ones too. Its owner is the last element laid out at or
        // before it (an element's TextStart is the count of texts drawn before it).
        var texts = new List<MfdScreenText>();
        for (int i = 0; i < capture.Texts.Count; i++)
        {
            var t = capture.Texts[i];
            int owner = raw.FindLastIndex(e => e.TextStart <= i);
            texts.Add(new MfdScreenText(t.Text, t.X, t.Y, t.Colour, owner, t.ColourName == "black" ? BoxUnder(capture.Shapes, t.X, t.Y) : null)
                { Clipped = t.Clipped });
        }

        // The green dot speed's label is no text but a drawn green circle, a small square stroke (PERF T.O, live): a text made from
        // a shape, after every other text and owned by no element.
        foreach (var sh in (capture.Shapes ?? Array.Empty<DrawnShape>()).Where(sh => sh.Kind == "stroke" && sh.Image == 0
                     && A350Rgba.NameOf(sh.Colour) == "green"
                     && sh.X1 - sh.X0 is >= 14 and <= 26 && Math.Abs(sh.X1 - sh.X0 - (sh.Y1 - sh.Y0)) <= 3))
            texts.Add(new MfdScreenText(MfdScreenText.GreenDot, sh.X0, sh.Y1, A350Rgba.Of("white"), MfdScreenText.FromShape, null));

        // The notepad, open (KCCU NOTEPAD, live 2026-10-30): a light bar named NOTE PAD across the scratchpad's row. ATC COM's
        // pages paint it with no notepad box, so it is an element of its own, after every element: no text is laid out after it.
        if (capture.Shapes?.FirstOrDefault(sh => sh.Kind == "fill" && sh.Image == 0 && Math.Abs(sh.X0 - NotepadBarX0) <= 2
                && Math.Abs(sh.X1 - NotepadBarX1) <= 2 && Math.Abs(sh.Y0 - NotepadBarY0) <= 2 && Math.Abs(sh.Y1 - NotepadBarY1) <= 2) is { } bar)
            elements.Add(new MfdScreenElement(KindOf(NotepadBar), NotepadBar, bar.X0, bar.Y0, bar.X1 - bar.X0, bar.Y1 - bar.Y0,
                MfdElementState.Shown | MfdElementState.Enabled | MfdElementState.Open, 0, 0));

        return new MfdScreen(side, "", true, texts, elements);
    }

    /// <summary>The widest fill read as a list's scrollbar thumb. Every thumb and track measured is 20 px wide: 1.2.8's OMDB 12R SID
    /// list (the p09 departure captures, 2026-11-03, x 563 to 583) and its short approach list, and 2.0.0's frame selector (the
    /// v2_mfd_selector_open capture, x 180 to 200); 4 px of room over that.</summary>
    internal const float ThumbMaxWidth = 24;

    /// <summary>A fill lying on an element's own rectangle (within 2 px each side): the element's background, never a thumb.</summary>
    private static bool IsOwnFill(DrawnShape s, DrawnElement e) => e.RectW > 0 && e.RectH > 0
        && Math.Abs(s.X0 - e.X) <= 2 && Math.Abs(s.Y0 - e.Y) <= 2
        && Math.Abs(s.X1 - (e.X + e.RectW)) <= 2 && Math.Abs(s.Y1 - (e.Y + e.RectH)) <= 2;

    /// <summary>A row of an open list (a drop-down's item).</summary>
    internal const string ListRow = A350MfdPage.ListRow;

    /// <summary>An open list's rows: the indices of the side's drop-down rows with a rectangle, one per place (the first copy kept),
    /// top to bottom. ToScreen and the page's list read both order them by this (<see cref="A350MfdPage.ListRows"/>).</summary>
    internal static List<int> ListRows(IReadOnlyList<MfdScreenElement> elements) => A350MfdPage.ListRows(elements);

    /// <summary>The open notepad's light bar (live 2026-10-30).</summary>
    internal const float NotepadBarX0 = A350MfdPage.NotepadBarX0, NotepadBarX1 = A350MfdPage.NotepadBarX1,
        NotepadBarY0 = A350MfdPage.NotepadBarY0, NotepadBarY1 = A350MfdPage.NotepadBarY1;

    /// <summary>The color of the filled box a black text is drawn on (every page, 2026-10-27/28: the scratchpad's message on white or
    /// amber, TMPY on yellow, the page's title on the grey title bar), or null with none or no shapes recorded. The smallest box
    /// holding the text wins; of boxes of one area, the first drawn.</summary>
    private static A350Rgba? BoxUnder(IReadOnlyList<DrawnShape>? shapes, float x, float y) =>
        (shapes ?? Array.Empty<DrawnShape>()).Where(sh => sh.Kind == "fill" && sh.Image == 0
                && A350Rgba.NameOf(sh.Colour) != "black" && x >= sh.X0 - 2 && x <= sh.X1 + 2
                && y >= sh.Y0 - 2 && y <= sh.Y1 + 6)
            .OrderBy(sh => (sh.X1 - sh.X0) * (sh.Y1 - sh.Y0)).FirstOrDefault()?.Colour;

    /// <summary>An element's state from what was painted: only plain paints count, never an image's sprite. Each test runs on the
    /// capture's whole shape list, in the display's own coordinates.</summary>
    private static MfdElementState StateOf(DrawnElement e, IReadOnlyList<DrawnShape>? shapes)
    {
        float x0 = e.X, y0 = e.Y, x1 = x0 + e.RectW;
        var state = MfdElementState.None;
        // A rectangle check box (MFD DATA PRINTER's AUTO PRINT boxes, live 2026-10-30) is on the screen only while its fill is
        // drawn (RAD NAV keeps two that never are); with no shapes recorded, it is not.
        if (e.Class != "UIRectangleCheckbox"
            || shapes?.Any(sh => sh.Kind == "fill" && sh.Image == 0 && Math.Abs(sh.X0 - x0) <= 2 && Math.Abs(sh.Y0 - e.Y) <= 2) == true)
            state |= MfdElementState.Shown;
        // A rectangle check box's cross is a cyan stroke inside it.
        if (e.Class == "UIRectangleCheckbox" && shapes?.Any(sh => sh.Kind == "stroke" && sh.Image == 0 && A350Rgba.NameOf(sh.Colour) == "cyan"
                && sh.X0 >= x0 - 2 && sh.X1 <= x1 + 2 && sh.Y0 >= y0 - 2 && sh.Y1 <= y0 + e.RectH + 2) == true)
            state |= MfdElementState.Checked;
        // A check box is checked while it is filled inside.
        if (e.Class == "BaseUICheckbox" && shapes?.Any(sh => sh.Kind == "fill" && sh.Image == 0 && sh.X0 >= x0 && sh.X1 <= x0 + e.RectW
                && sh.Y0 >= y0 && sh.Y1 <= y0 + e.RectH) == true)
            state |= MfdElementState.Checked;
        // A text box is up only while its frame is stroked (a REQUEST page's templates, VERT REV's AT boxes until chosen); with no
        // shapes recorded, null or none, it is framed. Any class with no test of its own is enabled.
        if (IsTextBoxClass(e.Class))
        {
            if (shapes is not { Count: > 0 } drawn || drawn.Any(sh => sh.Kind == "stroke" && sh.Image == 0
                    && Math.Abs(sh.X0 - x0) <= 4 && Math.Abs(sh.Y0 - y0) <= 4 && Math.Abs(sh.X1 - x1) <= 6))
                state |= MfdElementState.Enabled;
        }
        // A textured key is enabled while it is filled; with no shapes, it is not. Its icon is read from what is painted inside it
        // (2.0.0's DEPARTURE REQUEST, 2026-12-19): the delete key's X is a stroke; each key of the request list's scroll pair holds
        // one small white fill (18 by 14 px in a 42 by 40 key) and no stroke, beside the list's scroll track (a grey bar 3 px wide).
        else if (e.Class == "BaseTexturedButton")
        {
            if (shapes?.Any(sh => sh.Kind == "fill" && sh.Image == 0 && Math.Abs(sh.X0 - x0) <= 2 && Math.Abs(sh.Y0 - y0) <= 2) == true)
                state |= MfdElementState.Enabled;
            float y1 = y0 + e.RectH;
            var inside = (shapes ?? Array.Empty<DrawnShape>()).Where(sh => sh.Image == 0 && e.RectW > 0 && e.RectH > 0
                && sh.X0 >= x0 - 1 && sh.X1 <= x1 + 1 && sh.Y0 >= y0 - 1 && sh.Y1 <= y1 + 1).ToList();
            bool stroked = inside.Any(sh => sh.Kind == "stroke");
            if (stroked)
                state |= MfdElementState.Stroked;
            var marks = inside.Where(sh => sh.Kind == "fill" && sh.X1 - sh.X0 <= Math.Max(e.RectW / 2, DoubleMarkPixels)
                && sh.Y1 - sh.Y0 <= Math.Max(e.RectH / 2, DoubleMarkPixels)).ToList();
            if (!stroked && marks.Count(sh => sh.X1 - sh.X0 <= e.RectW / 2 && sh.Y1 - sh.Y0 <= e.RectH / 2) == 1)
                state |= MfdElementState.Marked;
            // A double arrow is two triangles, touching (every scroll and step key, 27 by 14 px each, live 2026-12-25).
            if (marks.Count == 2 && marks.OrderBy(m => m.X0 + m.Y0).ToList() is var two)
            {
                if (Math.Abs(two[0].X0 - two[1].X0) <= 2 && Math.Abs(two[0].Y1 - two[1].Y0) <= 2) state |= MfdElementState.MarksStacked;
                else if (Math.Abs(two[0].Y0 - two[1].Y0) <= 2 && Math.Abs(two[0].X1 - two[1].X0) <= 2) state |= MfdElementState.MarksAcross;
            }
            if (marks.Count > 0 && marks.All(m => m.Colour is { R: < 0.6f })) state |= MfdElementState.MarksDim;
            if (e.RectW > 0 && e.RectH > 0 && shapes?.Any(sh => sh.Kind == "fill" && sh.Image == 0 && A350Rgba.NameOf(sh.Colour) == "grey"
                    && sh.X1 - sh.X0 <= TrackMaxWidth && sh.Y1 - sh.Y0 >= TrackMinHeight && sh.Y0 <= y1 && sh.Y1 >= y0
                    && (x0 - sh.X1 is >= 0 and <= TrackReach || sh.X0 - x1 is >= 0 and <= TrackReach)) == true)
                state |= MfdElementState.BesideTrack;
        }
        else
            state |= MfdElementState.Enabled;
        // The tab the page is on is filled black, the others dark grey (every tabbed page, 2026-10-27/28): raw RGB, not the name.
        if (e.Class == "WidgetSwitcherTab" && shapes?.Any(sh => sh.Kind == "fill" && sh.Image == 0 && sh.Colour is { R: < 0.05f, G: < 0.05f, B: < 0.05f }
                && sh.X0 >= x0 - 1 && sh.X1 <= x1 + 1 && sh.Y0 >= y0 - 1 && sh.Y1 <= y0 + e.RectH + 1) == true)
            state |= MfdElementState.Selected;
        // SURV's system in use has its frame drawn green, the other one's grey (live 2026-12-25, each pressed in turn).
        if (e.Class == "SurvStatusBox" && shapes?.Any(sh => sh.Kind == "fill" && sh.Image == 0 && A350Rgba.NameOf(sh.Colour) == "green"
                && Math.Abs(sh.X0 - x0) <= 1 && sh.X1 - sh.X0 <= 4 && Math.Abs(sh.Y0 - y0) <= 2 && sh.Y1 - sh.Y0 >= e.RectH / 2) == true)
            state |= MfdElementState.Selected;
        // A plain key that chooses what the page shows is filled lighter while it is chosen, wherever the cursor is (POSITION/IRS's IRS 1 to 3:
        // IRS 3 still light with the cursor on FREEZE, live 2026-12-26; ATC COM's CLEARANCE over its open list): raw RGB, 0.40 against 0.19.
        if (e.Class == "BaseUIButton" && shapes?.Any(sh => IsOwnFill(sh, e) && sh.Kind == "fill" && sh.Image == 0
                && sh.Colour is { R: > 0.35f and < 0.45f, G: > 0.35f and < 0.45f, B: > 0.35f and < 0.5f }) == true)
            state |= MfdElementState.Selected;
        return state;
    }

    /// <summary>An arrow's longer side: 27 px, more than half of the 42 px keys of SURV's TRAFFIC list.</summary>
    private const float DoubleMarkPixels = 28;

    /// <summary>A scroll track beside a textured key (<see cref="MfdElementState.BesideTrack"/>): at most this wide, at least this tall,
    /// its edge at most this far from the key's. DEPARTURE REQUEST's track is 3 by 278 px, 5 px left of its scroll pair.</summary>
    internal const float TrackMaxWidth = 8, TrackMinHeight = 40, TrackReach = 12;

    /// <summary>A class whose Enabled is its frame: one ending in TextBox or Textbox, the notepad's own box aside.</summary>
    private static bool IsTextBoxClass(string cls) => cls != "NotepadTextbox"
        && (cls.EndsWith("TextBox", StringComparison.Ordinal) || cls.EndsWith("Textbox", StringComparison.Ordinal));

    /// <summary>An element's kind by its class (the inventory's table, plan 03); a class not listed is "other".</summary>
    internal static string KindOf(string cls) => cls switch
    {
        "BaseUIButton" or "BaseTexturedButton" or "MainHeaderUIButton" or "MessageListButton" or "DualTextButton"
            or "UIFplanInfoButton" or "CheckListItemUIButton" or "CheckListMenuItemUIButton" or "WidgetSwitcherTabButton" => "button",
        "BaseUITextBox" or "NotepadTextbox" => "textbox",
        "DropdownTextBox" or "DropdownVariable" => "dropdown",
        "BaseUICheckbox" or "UIRectangleCheckbox" => "checkbox",
        "WidgetSwitcherTab" => "tab",
        "MainHeaderDropdownMenu" or "SpeedAltDropdownMenu" or "UIFlightplanRevisionsMenu" => "menu",
        "DropdownButtonUI" or "FlightplanButtonActionButton" => "menuitem",
        "DropdownMenuContainer" => "list",
        "BaseFlightPlanButton" => "row",
        "PopupDialog" or "CustomPopupDialog" or "EULADialog" or "NextWaypointPopup" or "NewDestPopup" or NotepadBar => "popup",
        "BaseUILabel" => "label",
        _ => "other",
    };

    /// <summary>The one element ToScreen makes up: the open notepad's light bar across the scratchpad's row.</summary>
    public const string NotepadBar = A350MfdPage.NotepadBar;
}
