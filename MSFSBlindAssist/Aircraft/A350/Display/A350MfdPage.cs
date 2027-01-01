using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>One line of the MFD as a pilot moves through it: what kind it is (menu, button, tab, field,
/// scratchpad, text), how it is spoken, and where on the side's own MFD a click lands on it. <see cref="Carried"/>: how
/// many reads in a row it has been its last whole reading in place of a torn one (<see cref="A350MfdPage.KeepReadable"/>).
/// <paramref name="Opener"/>: a key that opens a list (DEPARTURE's RWY, the page headers' ACTIVE, INIT's MODE).</summary>
public sealed record MfdLine(string Kind, string Spoken, float ClickX, float ClickY, bool Popup = false, bool Opener = false)
{
    public int Carried { get; init; }

    /// <summary>A list item under the KCCU's cyan box (<see cref="A350MfdPage.ListOf"/>).</summary>
    public bool Highlighted { get; init; }

    /// <summary>On a field that is a list box (the aircraft's DropdownTextBox), where a click opens its list: its arrow, right of the
    /// text box inside it, on the line's own height [A350-21]. The line's click point is that text box, where a text is typed; a
    /// click there closes the list. Null on a plain text box.</summary>
    public float? ListX { get; init; }
}

/// <summary>An open list on the MFD: the rows drawn, the first's place in the list, how many the list holds, and the boxed row.</summary>
public readonly record struct MfdList(int Visible, int First, int Total, int? Highlight);

/// <summary>
/// One side's MFD page as lines (pure), from a screen model's UI elements and texts (<see cref="MfdScreen"/>) by geometry: a
/// button's, tab's or menu's text is the text inside its rectangle; a field's value is the text inside it and its label the nearest
/// text left of it on its row (else right of it, between two columns, with each column's header); the scratchpad (NotepadTextbox) holds what is typed and the FMS messages. Dialogs
/// and tab switchers are containers, never lines (the dismissed crash-report dialog's rectangle covers the whole
/// page); an element with nothing in it is a hidden tab's or an icon. Texts in no element read as rows. Every position is
/// the side's own, so both sides compose alike and a line's click point is on its own side's MFD.
/// </summary>
public static class A350MfdPage
{
    private static readonly HashSet<string> Containers = new(StringComparer.Ordinal)
    {
        "WidgetSwitcherUI", "PopupDialog", "CustomPopupDialog", "EULADialog", "DropdownMenuContainer", "SurvControlsBox",
        "UIFlightplanRevisionsMenu", "NextWaypointPopup", "NewDestPopup", NotepadBar,
    };

    /// <summary>The one element a screen's filler makes up: the open notepad's light bar across the scratchpad's row (KCCU NOTEPAD,
    /// live 2026-10-30), laid out after every element.</summary>
    public const string NotepadBar = "NotepadBar";

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    /// <summary>The font's degree sign after a number: a position's "07d10.5N/079d53.1E", a course's "C220d".</summary>
    private static readonly Regex PositionDegrees = new(@"(?<=\d)d(?![A-Za-z])", RegexOptions.Compiled);

    /// <summary>D-ATIS's time beside its airport.</summary>
    private static readonly Regex AtisTime = new(@"^- ?\d{4}Z$", RegexOptions.Compiled);

    /// <summary>A counter: which of how many ("1/8" over DATA/ROUTE's stored route, "1/6" beside DATA/STATUS's ELEMENT).</summary>
    private static readonly Regex Counter = new(@"^\d+/\d+$", RegexOptions.Compiled);

    /// <summary>How far over a counter (up, and either side) the words it is said with may stand: DATA/ROUTE's tab name, 34 px over
    /// its "1/8" and 33 px left of it (2.0.0, v2_mfd_data_route).</summary>
    private const float CounterLabelOverPixels = 45;

    /// <summary>How far over a row of menus the heading they are said with may stand: FCU BKUP's MODE AND RANGE, 103 px over its
    /// two menus, the mode check boxes between (2.0.0, v2_mfd_fcu_bkup_efis).</summary>
    private const float MenuHeadingOverPixels = 110;

    /// <summary>A symbol the MFD font draws as a lowercase letter after an ident (A350MFD-Regular.ttf's outlines: a a left
    /// arrow, b a right arrow, f the overfly triangle; its other lowercase letters are small capitals). An arrow is the
    /// procedure's turn there, read in words (BASU1D's BI611, the right turn after 500 ft; a screen reader may not say
    /// a bare arrow).</summary>
    private static readonly Regex IdentSymbol = new(@"^(?<id>[A-Z0-9][A-Z0-9/.-]*)(?<g>[abf])$", RegexOptions.Compiled);

    /// <summary>Decoration: a run of spaced dashes around a marker ("- - - - END OF TMPY F-PLN - - - -").</summary>
    private static readonly Regex MarkerDashes = new(@"\s*(?:-\s){2,}-\s*", RegexOptions.Compiled);

    /// <summary>The right arrow between two words of a key: the mode it switches to (FCU BKUP's "SPD b MACH", "MAG b TRUE").</summary>
    private static readonly Regex WordArrow = new(@"(?<=\S) b (?=\S)", RegexOptions.Compiled);

    /// <summary>The triangle before a word is a delta (FUEL&amp;LOAD's "fFUEL", "fTIME").</summary>
    private static readonly Regex Delta = new(@"(?<![A-Za-z0-9])f(?=[A-Z])", RegexOptions.Compiled);

    internal static string Glyphs(string text)
    {
        var t = MarkerDashes.Replace(text, " ").Trim();
        if (t.Length == 0) t = text.Trim();
        t = PositionDegrees.Replace(t, "°");
        var m = IdentSymbol.Match(t);
        return m.Success
            ? m.Groups["id"].Value + (m.Groups["g"].Value switch { "a" => " (left turn)", "b" => " (right turn)", _ => " (overfly)" })
            : Delta.Replace(WordArrow.Replace(t, " to "), "delta ");
    }

    /// <summary>What a torn text reads as: a reading that spans two frames caught a label the A350 rebuilds every frame half
    /// made (FCU BKUP's HPA -> INHG key, live 2026-10-30). No A350 MFD text holds a control character (127 captures); a torn
    /// one nearly always does, but not every one: it can hold another label's printable text (a torn VERT REV title read
    /// "12000.000000").</summary>
    public const string Unreadable = "unreadable";

    private static bool Torn(string text) => text.Any(char.IsControl);

    /// <summary>An element as the page reads it: the screen's element and its place in the screen's elements, which every test of
    /// order reads (a text's owner against it). Two copies of one element are two elements: their places differ.</summary>
    private sealed record Ui(MfdScreenElement E, int At)
    {
        public string Class => E.Class;
        public float X => E.X;
        public float Y => E.Y;
        public float W => E.W;
        public float H => E.H;
        public MfdElementState State => E.State;
    }

    /// <summary>The screen's elements with their places.</summary>
    private static List<Ui> Placed(MfdScreen screen) => screen.Elements.Select((e, i) => new Ui(e, i)).ToList();

    /// <summary>A text as the page reads it; <see cref="Index"/> is its place in the screen's texts (-1 for a text made from a
    /// shape, before every element).</summary>
    private sealed record Cell(string Text, string Colour, float X, float Y, int Index);

    public static IReadOnlyList<MfdLine> Read(MfdScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        // A text's owner: the last element laid out at or before it (the screen's order contract); a text made from a shape
        // comes before every element.
        int OwnerOf(Cell c) => c.Index < 0 ? MfdScreenText.PageOwn : screen.Texts[c.Index].Owner;
        // The drawn texts with their places; a text made from a shape is no drawn text, so the typed-text pass never sees it. A text
        // drawn outside the clip in force is not on the screen (DATA/ROUTE's stored route scrolled past its window, 2.0.0).
        var drawn = Enumerable.Range(0, screen.Texts.Count).Where(i => screen.Texts[i].Owner >= MfdScreenText.PageOwn && !screen.Texts[i].Clipped).ToList();
        var cells = Overlaid(drawn.Select(i => screen.Texts[i]).ToList()).Select((t, k) => (t, i: drawn[k])).Where(p => !string.IsNullOrWhiteSpace(p.t.Text))
            .Select(p => new Cell(Torn(p.t.Text) ? Unreadable : Glyphs(Spaces.Replace(A350Ewd.WithoutLeaders(p.t.Text), " ")),
                A350Rgba.NameOf(p.t.Colour), p.t.X, p.t.Y, p.i))
            .Where(c => c.Text.Length > 0).ToList();
        // A frame can hold a text twice at one place (the F-PLN INFO pages' first frame, live 2026-10-30): the last one stands.
        cells = cells.GroupBy(c => (c.Text, c.Colour, c.X, c.Y)).Select(g => g.Last()).OrderBy(c => c.Index).ToList();
        cells = JoinTimes(cells);
        // Black text is drawn on a filled box (every page, 2026-10-27/28): the scratchpad's message on white or amber, TMPY on
        // yellow, the page's title on the light title bar. It reads as the colour of the box a pilot sees; the title bar's row
        // as the page's title (a text with no box under it keeps black).
        var onBox = new HashSet<Cell>();
        var titleRow = new List<Cell>();
        for (int k = 0; k < cells.Count; k++)
        {
            var c = cells[k];
            if (c.Colour != "black") continue;
            if (screen.Texts[c.Index].Background is { } box)
            {
                cells[k] = c = c with { Colour = InTitleBar(c) && A350Rgba.NameOf(box) == "grey" ? TitleBar : A350Rgba.NameOf(box) };
                onBox.Add(c);
            }
            if (InTitleBar(c)) titleRow.Add(c);
        }
        // The green dot speed's label is no text but a drawn green circle (PERF T.O, live): the screen's text made from a shape,
        // a cell before every element (place -1), never hidden by a pop-up.
        foreach (var t in screen.Texts.Where(t => t.Owner == MfdScreenText.FromShape))
            cells.Add(new Cell(t.Text, A350Rgba.NameOf(t.Colour), t.X, t.Y, -1));
        // An open pop-up hides what was drawn under it before it: those texts and controls are not on the screen (SURV's
        // DEFAULT SETTINGS confirmation over the ADS-B TRAFFIC box and the DEFAULT SETTINGS key, live). Open is a
        // PopupDialog with texts of its own drawn after it inside it; a dismissed one keeps its element and draws none.
        // The CRASH REPORTING consent (EULADialog, over DATA/STATUS after an update) is one too. Its own texts come first
        // after it begins, inside it: the dismissed consent dialog sits in every frame, and what is drawn after it (the
        // FMS system menu beside it, a list over its place) is never its own (review, 2026-10-28).
        // (A control drawn twice in a frame, as its text above, is one control.)
        var elements = Placed(screen).Where(e => e.W > 0 && e.H > 0).DistinctBy(e => (e.Class, e.X, e.Y, e.W, e.H)).ToList();
        // The notepad, open (KCCU NOTEPAD, live 2026-10-30): a light bar named NOTE PAD across the scratchpad's row hides CLEAR INFO and the
        // FMS message; what is left of it is its own box, the key for its saved notes in the box's row and the key right of it that closes it.
        // ATC COM's pages paint the bar and an empty box, with no control in it. The bar counts only while it carries Open.
        bool notepadOpen = screen.Elements.Any(e => e.Class == NotepadBar && e.State.HasFlag(MfdElementState.Open));
        var notepad = elements.FirstOrDefault(e => e.Class == "NotepadTextbox");
        var notepadBox = !notepadOpen || notepad == null ? null : elements.FirstOrDefault(e => e.Class == "BaseUITextBox" && Math.Abs(e.X - notepad.X) <= 2 && Math.Abs(e.Y - notepad.Y) <= 2);
        if (notepadOpen)
        {
            cells.RemoveAll(c => (notepadBox == null || OwnerOf(c) < notepadBox.At) && c.X >= NotepadBarX0 && c.X <= NotepadBarX1 && c.Y >= NotepadBarY0 && c.Y <= NotepadBarY1);
            elements.RemoveAll(e => e.Class == "MessageListButton");
        }
        // A dialog drawn over another at its own place covers it, each with a box of its own: SURV's SELECT TCAS IN STBY? over
        // SELECT XPDR IN STBY? (the owner at the stand, 2026-12-21: both STBY rows pressed, the two questions read as one line).
        // The later dialog is the earlier's copy to the list above (one class, one place), so the pair is found among every
        // element drawn, and the earlier one's own texts, drawn between the two, go: the dialog kept then reads the one on top.
        bool IsOpen(Ui p) => cells.Where(c => OwnerOf(c) >= p.At).MinBy(c => c.Index) is { } first && Inside(p, first.X, first.Y);
        var dialogs = Placed(screen).Where(p => p.W > 0 && p.H > 0 && p.Class is "PopupDialog" or "EULADialog").ToList();
        var stacked = dialogs.SelectMany(under => dialogs.Where(over => over.At > under.At && SamePlace(under, over) && IsOpen(over))
            .Select(over => (Under: under, Over: over))).ToList();
        foreach (var (under, over) in stacked)
            cells.RemoveAll(c => c.Index >= 0 && OwnerOf(c) >= under.At && OwnerOf(c) < over.At && Inside(over, c.X, c.Y));
        var popups = elements.Where(p => p.Class is "PopupDialog" or "EULADialog" && IsOpen(p)).ToList();
        // The dialogs alone, before the open menus join them below: their lines are flagged as a pop-up's (see the end).
        var shownDialogs = popups.ToList();
        // An open drop-down menu's items (DropdownButtonUI with their own texts drawn after them) hide what they cover,
        // as a pop-up does: ACTIVE's menu over DATA/STATUS's left column (live 2026-10-28).
        var menuItems = elements.Where(p => p.Class == "DropdownButtonUI"
            && cells.Any(c => OwnerOf(c) >= p.At && Covers(p, c.X, c.Y))).ToList();
        popups.AddRange(menuItems);
        // A waypoint revision's pop-up (INSERT NEXT WPT, NEW DEST) or the revision menu covers the F-PLN in the menu's
        // column, from its title or first item to its lowest key: the rows beside it read without the TIME, SPD and ALT
        // it covers, as a sighted pilot sees them (ReadFlightPlan); the DISCONTINUITY marker shows either side of it. A
        // pop-up's own texts are drawn after it; what is under it before it is gone.
        var revisionPopup = RevisionPopupOf(screen, cells, OwnerOf);
        var overlay = RevisionOverlayOf(screen, cells, revisionPopup, OwnerOf);
        if (revisionPopup != null && overlay != null)
            cells.RemoveAll(c => OwnerOf(c) < overlay.Start && overlay.Covers(c.X, c.Y));
        // The consent dialog is modal: the slivers of the page left and right of it (DATA/STATUS's NAV DATABASE label,
        // which ran into the dialog's line level with it) are behind it too.
        bool Covers(Ui p, float x, float y) =>
            (p.Class == "EULADialog" || (x >= p.X && x <= p.X + p.W)) && y >= p.Y && y <= p.Y + p.H;
        bool Inside(Ui p, float x, float y) =>
            x >= p.X && x <= p.X + p.W && y >= p.Y && y <= p.Y + p.H;
        cells.RemoveAll(c => popups.Any(p => c.Index >= 0 && OwnerOf(c) < p.At && Covers(p, c.X, c.Y)));
        var hidden = elements.Where(q => popups.Any(p => q.At < p.At
            && Covers(p, q.X + q.W / 2, q.Y + q.H / 2))).ToHashSet();
        // A key drawn again later at its own place by another key with a text of its own is under that key's fill, its text with it:
        // VERT REV's STEP ALTs tab in a temporary revision draws TMPY F-PLN over INSERT (2.0.0, a fill over INSERT's glyphs).
        bool IsKey(Ui e) => !Containers.Contains(e.Class) && !IsField(e) && e.Class != "NotepadTextbox";
        bool SamePlace(Ui a, Ui b) => Math.Abs(a.X - b.X) <= 3 && Math.Abs(a.Y - b.Y) <= 3 && Math.Abs(a.W - b.W) <= 3 && Math.Abs(a.H - b.H) <= 3;
        var overKeys = elements.Where(p => IsKey(p) && cells.Any(c => OwnerOf(c) >= p.At && Inside(p, c.X, c.Y))
            && elements.Any(q => q.At < p.At && IsKey(q) && SamePlace(p, q))).ToList();
        hidden.UnionWith(elements.Where(q => IsKey(q) && overKeys.Any(p => q.At < p.At && SamePlace(p, q))));
        cells.RemoveAll(c => overKeys.Any(p => c.Index >= 0 && OwnerOf(c) < p.At && Inside(p, c.X, c.Y)));
        var used = new HashSet<Cell>();
        var lines = new List<(float Top, float Left, MfdLine Line)>();
        if (notepadOpen && notepad == null)
            lines.Add((NotepadBarY0, NotepadBarX0, new MfdLine("text", NotepadNoBox, (NotepadBarX0 + NotepadBarX1) / 2, (NotepadBarY0 + NotepadBarY1) / 2)));
        // The title bar: the page's title, then what else it holds, in its own box's colour (TMPY on yellow); an open menu
        // over it (ACTIVE's) hides it.
        titleRow.RemoveAll(c => !cells.Contains(c));
        if (titleRow.Count > 0)
        {
            used.UnionWith(titleRow);
            // The title is the text on the title bar; with no box under them every text of the row stays black, and then the
            // leftmost black text is the title, the others (TMPY) apart from it, as a row on its box reads them (live 2026-11-16:
            // "ACTIVE/F-PLN TMPY" then "ACTIVE/F-PLN; TMPY", the title said twice).
            var title = titleRow.Where(c => c.Colour == TitleBar).OrderBy(c => c.X).ToList();
            if (title.Count == 0 && titleRow.Where(c => c.Colour == "black").MinBy(c => c.X) is { } bare)
                title.Add(bare);
            var parts = (title.Count > 0 ? new[] { string.Join(" ", title.Select(c => c.Text)) } : Array.Empty<string>())
                .Concat(titleRow.Except(title).OrderBy(c => c.X).Select(c => $"{c.Text}, {c.Colour}"));
            var at = title.FirstOrDefault() ?? titleRow.MinBy(c => c.X)!;
            lines.Add((at.Y - 14, at.X, new MfdLine(title.Count > 0 ? "title" : "text", string.Join("; ", parts), at.X, at.Y - 7)));
        }
        var fields = new List<(float Top, float X0, float X1, Cell? Label, string? Value, float Cx, float Cy, bool Inherited, bool Above, float? ListX)>();
        var leftLabels = new HashSet<Cell>();
        var checkboxLabels = new HashSet<Cell>();
        var headers = new HashSet<Cell>();
        var keys = new List<(int At, string Name, float X0, float X1, float Top, float RowY)>();   // the keys' lines, for their columns and rows
        string? pageTab = null;   // the tab the page is on
        // Texts inside a control are its own, never another control's label or header.
        var inControls = elements.Where(e => !hidden.Contains(e) && !Containers.Contains(e.Class)).SelectMany(e =>
        {
            float x0 = e.X, x1 = x0 + e.W;
            return cells.Where(c => c.X >= x0 && c.X <= x1 && c.Y >= e.Y && c.Y <= e.Y + e.H + 4);
        }).ToHashSet();
        var inFields = elements.Where(e => !hidden.Contains(e) && IsField(e)).SelectMany(e =>
        {
            float x0 = e.X, x1 = x0 + e.W;
            return cells.Where(c => c.X >= x0 && c.X <= x1 && c.Y >= e.Y && c.Y <= e.Y + e.H + 4);
        }).ToHashSet();
        // Every check box's label (its own text, or the one just right of it), taken before any box is named: a box on a
        // check box's row is that choice's value, and VERT REV's AT OR ABOVE box is drawn before its check box (review
        // 2026-10-28).
        foreach (var e in elements.Where(e => !hidden.Contains(e) && e.Class == "BaseUICheckbox"))
        {
            float x0 = e.X, x1 = x0 + e.W;
            var own = cells.Where(c => OwnerOf(c) >= e.At && c.X >= x0 && c.X <= x1 && c.Y >= e.Y && c.Y <= e.Y + e.H + 4).ToList();
            if (own.Count == 0 && cells.Where(c => !inControls.Contains(c) && c.X > x1 && c.X - x1 <= 60
                    && Math.Abs(c.Y - (e.Y + e.H * 0.75f)) <= 12).OrderBy(c => c.X).FirstOrDefault() is { } right)
                own.Add(right);
            checkboxLabels.UnionWith(own);
        }
        // A rectangle check box (MFD DATA PRINTER's AUTO PRINT boxes, live 2026-10-30) holds no text. It is on the screen when its
        // fill is drawn (RAD NAV keeps two that never are), and is named by the text nearest left on its row, which it owns when
        // close (F-PLN INIT beside its box; PRE-FLIGHT, beyond a button, stays that row's too).
        var rectangleBoxes = new Dictionary<Ui, Cell?>();
        foreach (var e in elements.Where(e => !hidden.Contains(e) && e.Class == "UIRectangleCheckbox"))
        {
            float x0 = e.X;
            if (!e.State.HasFlag(MfdElementState.Shown))
                continue;
            var label = cells.Where(c => !inControls.Contains(c) && c.X < x0 && Math.Abs(c.Y - (e.Y + e.H * 0.75f)) <= 12)
                .OrderByDescending(c => c.X).FirstOrDefault();
            rectangleBoxes[e] = label;
            if (label != null && x0 - label.X <= RectangleBoxOwnsLabelPixels)
                used.Add(label);
        }

        // A waypoint's open revision menu or a drop-down (its items with their own texts drawn after them): its items are
        // its own, never the F-PLN's column headers (FROM P.POS DIR TO, and POSITION's REPORT, white, sit in their band,
        // live 2026-10-28); what either covers is left out of the rows under it.
        var revisionItems = elements.Where(e => !hidden.Contains(e) && e.Class == RevisionItem
            && cells.Any(c => OwnerOf(c) >= e.At && Covers(e, c.X, c.Y))).ToList();
        var itemCells = cells.Where(c => revisionItems.Concat(menuItems)
            .Any(e => OwnerOf(c) >= e.At && Covers(e, c.X, c.Y))).ToHashSet();
        var overlays = new List<Overlay>();
        if (overlay != null)
            overlays.Add(overlay);
        if (menuItems.Count > 0)
            overlays.Add(new Overlay(menuItems.Min(m => m.X), menuItems.Max(m => m.X + m.W),
                menuItems.Min(m => m.Y), menuItems.Max(m => m.Y + m.H), menuItems.Min(m => m.At)));

        bool requestPage = titleRow.Any(c => c.Text == "REQUEST");
        bool flightPlan = titleRow.Any(c => c.Text.EndsWith("F-PLN", StringComparison.Ordinal));
        bool perfPage = titleRow.Any(c => c.Text.EndsWith("/PERF", StringComparison.Ordinal));
        if (flightPlan)
            ReadFlightPlan(screen, cells.Where(c => !itemCells.Contains(c)).ToList(), used, lines, overlays);

        foreach (var e in elements.Where(e => !hidden.Contains(e) && !Containers.Contains(e.Class)))
        {
            // The F-PLN's row boxes are the F-PLN reader's (hidden rows' boxes reach under the bottom keys).
            if (flightPlan && e.Class == "BaseFlightPlanButton") continue;
            float x0 = e.X, y0 = e.Y, x1 = x0 + e.W, y1 = y0 + e.H + 4;
            // A control holds only what was drawn after it began: an open menu covers list rows drawn before it.
            // The scratchpad's message is drawn before its box (live): it holds every text drawn, the one made from a shape aside.
            bool After(Cell c) => e.Class == "NotepadTextbox" ? c.Index >= 0 : OwnerOf(c) >= e.At;
            // A text a later control is drawn over is that control's, never a field's under it (the INSERT key over the
            // AIRWAYS list's off-screen text boxes, live 2026-10-28).
            int at = elements.IndexOf(e);
            // (A control holds only what is drawn after it begins: a field's own text under a later empty one stays the field's.)
            // A key's too: DATA/WAYPOINT's CONFIRM over the next key (live 2026-10-30).
            bool OverByLater(Cell c) => elements.Skip(at + 1).Any(o => !Containers.Contains(o.Class) && !IsField(o)
                && !hidden.Contains(o) && OwnerOf(c) >= o.At
                && c.X >= o.X && c.X <= o.X + o.W && c.Y >= o.Y && c.Y <= o.Y + o.H + 4);
            // An open list's item owns its text, over whatever key it hangs across (the notepad's saved notes over the F-PLN's INIT key, live 2026-10-30).
            bool isItem = e.Class == RevisionItem || menuItems.Contains(e);
            var inside = InReadingOrder(cells.Where(c => !used.Contains(c) && After(c) && c.X >= x0 && c.X <= x1 && c.Y >= y0 && c.Y <= y1
                && !OverByLater(c) && (isItem || !itemCells.Contains(c))));
            float cx = x0 + e.W / 2, cy = y0 + e.H / 2;
            string value = Words(inside.Select(c => c.Text));
            string colour = inside.FirstOrDefault(c => c.Colour != "grey")?.Colour ?? inside.FirstOrDefault()?.Colour ?? "white";
            if (e == notepadBox) continue;
            if (e.Class == "NotepadTextbox")
            {
                used.UnionWith(inside);
                lines.Add(notepadBox == null
                    ? (y0, x0, new MfdLine("scratchpad", inside.Count == 0 ? "Scratchpad: empty" : $"Scratchpad: {value}, {colour}", cx, cy))
                    : (y0, x0, new MfdLine("field", inside.Count == 0 ? NotepadLabel + "empty" : $"{NotepadLabel}{value}, {colour}", x0 + notepadBox.W / 2, cy)));
                continue;
            }
            if (notepadBox != null && e.Class == "BaseTexturedButton" && Math.Abs(cy - (notepadBox.Y + notepadBox.H / 2f)) <= 2)
            {
                lines.Add((notepadBox.Y, x0, new MfdLine("button", x0 < notepadBox.X + notepadBox.W + NotepadKeyReach ? "Saved notes button" : "Close notepad button", cx, cy)));
                continue;
            }
            if (e.Class.EndsWith("BoxItem", StringComparison.Ordinal))
            {
                // One option of a selector box (SURV CONTROLS): an unselected option is grey.
                if (inside.Count == 0) continue;
                used.UnionWith(inside);
                var box = screen.Elements.FirstOrDefault(b => b.Class == e.Class[..^4] && b.X <= e.X && b.X + b.W >= e.X + e.W
                    && b.Y <= e.Y && b.Y + b.H >= e.Y + e.H);
                var header = box == null ? new List<Cell>() : cells.Where(c => !inControls.Contains(c) && c.X >= box.X
                    && c.X <= box.X + box.W && c.Y >= box.Y - 50 && c.Y < box.Y).OrderBy(c => c.Y).ToList();
                headers.UnionWith(header);
                string name = header.Count == 0 ? value : $"{string.Join(" ", header.Select(c => c.Text))}: {value}";
                // A box's options read together, in order (top before left would interleave the boxes).
                float top = box?.Y ?? y0, left = (box == null ? x0 : box.X) + (y0 - top) / 1000f;
                lines.Add((top, left, new MfdLine("option", inside.All(c => c.Colour == "grey") ? name : $"{name}, selected, {colour}", cx, cy)));
                continue;
            }
            if (e.Class == "UIRectangleCheckbox")
            {
                if (!rectangleBoxes.TryGetValue(e, out var rowLabel))
                    continue;
                // The title over its column; its cross is a cyan stroke inside it.
                var boxTitle = cells.Where(c => !inControls.Contains(c) && !rectangleBoxes.ContainsValue(c) && c.Colour == "white"
                    && c.X >= x0 - RectangleBoxOwnsLabelPixels && c.X <= x1 && c.Y < y0 && y0 - c.Y <= RectangleBoxTitleReachPixels)
                    .OrderByDescending(c => c.Y).ThenBy(c => Math.Abs(c.X - x0)).FirstOrDefault();
                bool crossed = e.State.HasFlag(MfdElementState.Checked);
                string boxName = boxTitle == null ? rowLabel?.Text ?? "" : rowLabel == null ? boxTitle.Text : $"{boxTitle.Text}: {rowLabel.Text}";
                lines.Add((y0, x0, new MfdLine("checkbox", $"{boxName} check box, {(crossed ? "checked" : "not checked")}".TrimStart(), cx, cy)));
                continue;
            }
            if (e.Class == "BaseUICheckbox")
            {
                // A box with its label right of it, outside its rectangle (PERF T.O's TOGA and FLEX, any colour: FLEX
                // is cyan while selected).
                if (inside.Count == 0
                    && cells.Where(c => !used.Contains(c) && !inControls.Contains(c) && c.X > x1 && c.X - x1 <= 60
                        && Math.Abs(c.Y - (y0 + e.H * 0.75f)) <= 12).OrderBy(c => c.X).FirstOrDefault() is { } boxLabel)
                {
                    inside = new List<Cell> { boxLabel };
                    value = boxLabel.Text;
                    colour = boxLabel.Colour;
                    checkboxLabels.Add(boxLabel);
                }
                if (inside.Count == 0) continue;
                used.UnionWith(inside);
                checkboxLabels.UnionWith(inside);   // a box on its row is this choice's value (VERT REV's AT OR BELOW, HOLD's TIME)
                bool check = e.State.HasFlag(MfdElementState.Checked);
                string state = $"{value} check box, {(check ? "checked" : "not checked")}";
                lines.Add((y0, x0, new MfdLine("checkbox", colour == "grey" ? $"{state}, unavailable" : colour == "white" ? state : $"{state}, {colour}", cx, cy)));
                continue;
            }
            if (IsField(e) && requestPage)
            {
                // ATC COM's REQUEST pages (live 2026-10-30): every template keeps its boxes in the draw, framed only while up, their rectangles over
                // the labels. Up, a box is named by the words sharing it (OCEANIC CENTER ooooo), else by the text left of it on its row.
                bool framed = e.State.HasFlag(MfdElementState.Enabled);
                // (Two templates' boxes can stand on one place, a pixel apart; the DEPARTURE REQUEST form's empty boxes stand 3 px over its
                // filled ones and read "empty" before each value, plan 22: within 6 px an empty box gives way to the one with content.)
                int near = lines.FindIndex(l => l.Line.Kind == "field" && Math.Abs(l.Line.ClickX - cx) <= 2 && Math.Abs(l.Line.ClickY - cy) <= 6);
                if (!framed || near >= 0 && (Math.Abs(lines[near].Line.ClickY - cy) <= 2 || inside.Count == 0)) continue;
                if (near >= 0 && lines[near].Line.Spoken.EndsWith(": empty", StringComparison.Ordinal)) lines.RemoveAt(near);
                float line = y0 + e.H * 0.75f;
                var words = inside.Where(c => c.Colour == "white" && Word(c.Text) is not ("required" or "none")).ToList();
                var entry = inside.Except(words).ToList();
                var beside = cells.Where(c => !inside.Contains(c) && c.Colour == "white" && c.X < x0 && x0 - c.X <= 300 && Math.Abs(c.Y - line) <= 12)
                    .OrderByDescending(c => c.X).FirstOrDefault();
                used.UnionWith(inside);
                if (beside != null) used.Add(beside);
                string requestName = entry.Count > 0 && words.Count > 0 ? Words(words.Select(c => c.Text)) : beside?.Text ?? "Request";
                string requestValue = entry.Count > 0 ? $"{Words(entry.Select(c => c.Text))}, {entry[0].Colour}" : words.Count > 0 ? $"{Words(words.Select(c => c.Text))}, {words[0].Colour}" : "empty";
                lines.Add((y0, x0, new MfdLine("field", $"{requestName}: {requestValue}", cx, cy)));
                continue;
            }
            // A textured key has no text: it is named by its icon. A scroll pair is two keys of one size one under the other, each
            // icon one small filled mark beside a drawn scroll track (DEPARTURE REQUEST's request list, 2.0.0): the upper scrolls
            // up, the lower down. Which way each arrow points is not in the capture: the pair's order is.
            const MfdElementState scrollKey = MfdElementState.Enabled | MfdElementState.Marked | MfdElementState.BesideTrack;
            if (e.Class == "BaseTexturedButton" && e.State.HasFlag(scrollKey)
                && elements.FirstOrDefault(o => o != e && !hidden.Contains(o) && o.Class == e.Class && o.State.HasFlag(scrollKey)
                    && Math.Abs(o.X - e.X) <= 2 && Math.Abs(o.W - e.W) <= 2 && Math.Abs(o.H - e.H) <= 2
                    && Math.Abs(o.Y - e.Y) is > 2 and var apart && apart <= e.H + ScrollPairGapPixels) is { } pair)
            {
                lines.Add((y0, x0, new MfdLine("button", pair.Y > e.Y ? "Scroll up button" : "Scroll down button", cx, cy)));
                continue;
            }
            // On a REQUEST page the delete key stands on the request's title row, right of its title, its icon a stroke (the X).
            // Any other textured key there is not known: "Unnamed key", never a guess.
            if (requestPage && e.Class == "BaseTexturedButton" && e.State.HasFlag(MfdElementState.Enabled))
            {
                bool delete = e.State.HasFlag(MfdElementState.Stroked) && cells.Any(c => c.Text.EndsWith("REQUEST", StringComparison.Ordinal)
                    && c.X < x0 && c.Y >= y0 && c.Y <= y0 + e.H);
                lines.Add((y0, x0, new MfdLine("button", delete ? "Delete request button" : "Unnamed key", cx, cy)));
                continue;
            }
            if (IsField(e))
            {
                float rowY = y0 + e.H * 0.75f;
                // A check box's label on the row, whatever its colour (yellow or cyan while chosen) and though inside the
                // check box, names the box beside it: that choice's value.
                // (D-ATIS's "- 1416Z" beside its airport box is the ATIS's time, no label.)
                // (Nor is a slash or a dash between two boxes: NEW WPT's LAT / LONG, PLACE / BRG / DIST.)
                bool OnRow(Cell c) => !inside.Contains(c) && (checkboxLabels.Contains(c) || !inControls.Contains(c) && c.Colour == "white")
                    && Math.Abs(c.Y - rowY) <= 12 && !AtisTime.IsMatch(c.Text) && c.Text is not ("/" or "-");
                // The nearest label left of the field, one field each (DATA STATUS: IDLE [ ] PERF [ ] [ ]); a label
                // between two columns (RAD NAV's IDENT, FREQ, CRS) also stands right of the left column's fields.
                // (A label beside a field sits close to it, within 200 px: FUEL&LOAD's row label DEST, 465 px left of its MIN
                // FUEL AT DEST field, is the table row's, the field's the heading above it. A check box's label reaches
                // further: VERT REV's AT OR BELOW stands 277 px left of its box.)
                // (A time unit just right of a box is its own: POSITION/TIME's [ ] H [ ] MIN.)
                var beside = cells.Where(c => OnRow(c) && c.X > x1 && c.X - x1 <= 15 && c.Text is "H" or "MIN").OrderBy(c => c.X).FirstOrDefault()
                    ?? cells.Where(c => OnRow(c) && c.X < x0 && x0 - c.X <= (checkboxLabels.Contains(c) ? 320 : 200) && !leftLabels.Contains(c))
                        .OrderByDescending(c => c.X).FirstOrDefault()
                    ?? cells.Where(c => OnRow(c) && c.X > x1 && c.X - x1 <= 120).OrderBy(c => c.X).FirstOrDefault();
                var label = beside
                    // else a label just above it (SURV's SQWK; FUEL&LOAD's MIN FUEL AT DEST heading, 26 px up; HOLD's
                    // INBOUND CRS, at the page's margin 79 px left of its box)
                    ?? cells.Where(c => !inControls.Contains(c) && c.Colour == "white" && c.X >= x0 - 100 && c.X <= x1 && c.Y < y0 && y0 - c.Y <= 30)
                        .OrderByDescending(c => c.Y).ThenBy(c => Math.Abs(c.X - (x0 + x1) / 2)).FirstOrDefault();
                // An empty box labelled only by a text above it is no entry the page shows (FUEL&LOAD, under CI); nor is
                // one whose frame is not drawn (VERT REV's AT and AT OR ABOVE boxes, HOLD's DIST box, until chosen).
                bool Framed() => e.State.HasFlag(MfdElementState.Enabled);
                // A list's box holds a text box: its value and label are the list's, and the empty text box inside takes none of its own (DIRECT TO's, beside OPTIONS).
                if (inside.Count == 0 && e.Class == "BaseUITextBox" && elements.Any(o => o.Class == "DropdownTextBox" && e.X >= o.X && e.Y >= o.Y
                        && e.X + e.W <= o.X + o.W && e.Y + e.H <= o.Y + o.H))
                    continue;
                // A key of the box's own rectangle under it: the box takes an entry, empty or not (CLOSEST AIRPORTS' OTHER ARPT, live 2026-10-30).
                bool onKey = elements.Any(o => o.Class == "BaseUIButton" && Math.Abs(o.X - e.X) <= 2 && Math.Abs(o.Y - e.Y) <= 2 && Math.Abs(o.W - e.W) <= 2);
                if (inside.Count == 0 && !onKey && (label == null || beside == null || !Framed())) continue;
                // White text in a box with no frame is another page's drawn over a box not on the screen (D-ATIS's under its RECEIVED page, live
                // 2026-10-30); a read-only value is a box's with no frame, in its value's colour (DATA STATUS's IDLE, POSITION/TIME's UTC).
                if (inside.Count > 0 && !onKey && !Framed() && inside.All(c => c.Colour == "white")) continue;
                used.UnionWith(inside);
                if (label != null && label.X < x0) leftLabels.Add(label);
                // A list's box opens its list at its arrow, between the right edge of the text box inside it and its own [A350-21]:
                // a click on the text box itself closes the list again (OFFSET's END WPT, live 2026-11-21).
                float? listX = null;
                if (e.Class == "DropdownTextBox")
                {
                    var text = elements.FirstOrDefault(o => o.Class == "BaseUITextBox" && o.X >= e.X && o.Y >= e.Y
                        && o.X + o.W <= e.X + e.W && o.Y + o.H <= e.Y + e.H);
                    float textRight = text != null ? text.X + text.W : x1 - ListArrowWidth;
                    listX = x1 - textRight >= 8 ? (textRight + x1) / 2 : x1 - ListArrowWidth / 2;
                }
                fields.Add((y0, x0, x1, label, inside.Count == 0 ? null : $"{value}, {colour}", cx, cy, false, beside == null, listX));
                continue;
            }
            // A key with no text of its own is named by the white text drawn just under it or over it, across its width (FCU
            // BKUP's EFIS keys: CSTR to ARPT under theirs, WX, TERR and TRAF over theirs; live 2026-10-30). Its colour is its
            // light's: the first text laid out after it inside it, an empty one (grey while the backup is not in use).
            if (inside.Count == 0 && e.Class == "BaseUIButton"
                && !elements.Any(o => IsField(o) && Math.Abs(o.X - e.X) <= 2 && Math.Abs(o.Y - e.Y) <= 2 && Math.Abs(o.W - e.W) <= 2)
                && cells.Where(c => !used.Contains(c) && !inControls.Contains(c) && !onBox.Contains(c) && c.Colour == "white" && c.X >= x0 - 10 && c.X <= x1
                        && (c.Y > y1 && c.Y - y1 <= 45 || c.Y < y0 && y0 - c.Y <= 25))
                    .OrderBy(c => c.Y > y1 ? c.Y - y1 : y0 - c.Y).FirstOrDefault() is { } nameBeside)
            {
                inside = new List<Cell> { nameBeside };
                value = nameBeside.Text;
                colour = screen.Texts.FirstOrDefault(t => t.Owner >= e.At && t.X >= x0 && t.X <= x1 && t.Y >= y0 && t.Y <= y1)
                    is { } light ? A350Rgba.NameOf(light.Colour) : "white";
            }
            if (inside.Count == 0) continue;
            used.UnionWith(inside);
            // The tab the page is on is filled black, the others dark grey (every tabbed page, 2026-10-27/28).
            bool OnTab()
            {
                bool on = e.State.HasFlag(MfdElementState.Selected);
                if (on) pageTab = value;
                return on;
            }
            string menuLabel = "";
            // A menu's own label: white words left of it on its row, else just over it.
            Cell? MenuOwnLabel(Ui m, bool unusedOnly) =>
                cells.Where(c => (!unusedOnly || !used.Contains(c)) && !inControls.Contains(c) && c.Colour == "white" && c.X < m.X && m.X - c.X <= 160
                        && Math.Abs(c.Y - (m.Y + m.H * 0.75f)) <= 12).OrderByDescending(c => c.X).FirstOrDefault()
                ?? cells.Where(c => (!unusedOnly || !used.Contains(c)) && !inControls.Contains(c) && c.Colour == "white" && c.X >= m.X - 40 && c.X <= m.X + m.W
                        && c.Y < m.Y && m.Y - c.Y <= 30).OrderByDescending(c => c.Y).FirstOrDefault();
            if (e.Class == "MainHeaderDropdownMenu" && y0 > 100 && MenuOwnLabel(e, unusedOnly: true) is { } ml)
            {
                used.Add(ml);
                menuLabel = ml.Text.TrimEnd(':') + ": ";
            }
            // A row of menus none of which has a label of its own takes the heading over the row: FCU BKUP's NAV and range menus under
            // MODE AND RANGE, the mode check boxes between (2.0.0). The heading is words, never an empty value's dashes, and stays a
            // line of its own, as a sighted pilot sees it.
            else if (e.Class == "MainHeaderDropdownMenu" && y0 > 100
                && elements.Where(o => o.Class == e.Class && Math.Abs(o.Y - e.Y) <= 4).ToList() is { Count: > 1 } menuRow
                && menuRow.All(o => MenuOwnLabel(o, unusedOnly: false) is null)
                && cells.Where(c => !used.Contains(c) && !inControls.Contains(c) && !checkboxLabels.Contains(c) && c.Colour == "white"
                        && c.Text.Any(char.IsLetter) && Word(c.Text) is not "none" && c.Y < y0 && y0 - c.Y <= MenuHeadingOverPixels
                        && c.X >= menuRow.Min(o => o.X) - 40 && c.X <= menuRow.Max(o => o.X + o.W))
                    .OrderByDescending(c => c.Y).FirstOrDefault() is { } menuHeading)
                menuLabel = menuHeading.Text.TrimEnd(':') + ": ";
            var (kind, spoken) = e.Class switch
            {
                "MainHeaderDropdownMenu" => ("menu", $"{menuLabel}{value} menu, {colour}"),
                // PERF draws the current flight phase's tab green: "active" after it (the owner, 2026-12-20, check 34), PERF's alone.
                "WidgetSwitcherTab" => ("tab", (OnTab() ? $"{value} tab, selected" : $"{value} tab") + (perfPage && colour == "green" ? ", active" : "")),
                // An open menu's item: a drop-down's, or a waypoint's revision menu's.
                "DropdownButtonUI" or RevisionItem => ("menuitem", colour == "white" ? $"{value} button" : $"{value} button, {colour}"),
                _ => ("button", colour == "white" ? $"{value} button" : $"{value} button, {colour}"),
            };
            // (A SURV status box names its own system, SYS 1 or SYS 2, in each of its sections: never a heading near it, 2.0.0's STATUS &
            // SWITCHING read its lower pair "TAWS SYS 1" and "TCAS SYS 2", the labels of the rows beside and above them.)
            if (kind == "button" && e.Class != "SurvStatusBox") keys.Add((lines.Count, value, x0, x1, y0, y0 + e.H * 0.75f));
            lines.Add((y0, x0, new MfdLine(kind, spoken, cx, cy, Opener: e.Class is "MainHeaderDropdownMenu" or "MainHeaderUIButton" or "DropdownVariable")));
        }

        // A page with no scratchpad box (the checklists) still shows the FMS message in its place, on its box; there is
        // nothing to type into there.
        if (!elements.Any(e => e.Class == "NotepadTextbox"))
        {
            var message = InReadingOrder(cells.Where(c => !used.Contains(c) && onBox.Contains(c) && c.X >= MessageX0 && c.X <= MessageX1
                && c.Y >= MessageY0 && c.Y <= MessageY1));
            if (message.Count > 0)
            {
                used.UnionWith(message);
                lines.Add((MessageY0, MessageX0, new MfdLine("message", $"Scratchpad: {Words(message.Select(c => c.Text))}, {message[0].Colour}",
                    (MessageX0 + MessageX1) / 2, (MessageY0 + MessageY1) / 2)));
            }
        }

        // The header's flight number, top right (live: "UAE111" at x 613, y 36; dashes before INIT).
        if (cells.FirstOrDefault(c => !used.Contains(c) && !inControls.Contains(c) && c.Colour == "white" && c.Y < 45 && c.X >= 560) is { } flight)
        {
            used.Add(flight);
            lines.Add((flight.Y - 14, flight.X, new MfdLine("text", $"Flight number: {Word(flight.Text)}, white", flight.X, flight.Y - 7)));
        }

        // A field with no label of its own shares the label of the field left of it on its row (FUEL&LOAD's RTE RSV
        // weight and percentage, FINAL fuel and time; WIND DES's ALTN TRIP WIND altitude, direction and speed, 61 px from the
        // altitude's box to the direction's, 2.0.0). A box touching one that shares it shares it too (the speed's box, 5 px right of the
        // direction's).
        foreach (int k in Enumerable.Range(0, fields.Count).OrderBy(i => fields[i].X0).ToList())
        {
            var f = fields[k];
            if (f.Label != null) continue;
            var left = fields.Where(o => o.Label != null && (!o.Inherited || f.X0 - o.X1 <= SharedBoxTouchPixels) && Math.Abs(o.Top - f.Top) <= 12
                    && o.X1 <= f.X0 + 1 && f.X0 - o.X1 <= RowShareReach)
                .OrderByDescending(o => o.X1).FirstOrDefault();
            if (left.Label != null) fields[k] = f with { Label = left.Label, Inherited = true };
        }

        // A box with no label of its own takes its column's header: the nearest white text above it over its column (WIND
        // CRZ's ALT and T.WIND, live 2026-10-28), every word of that row over the column (FCU BKUP's MAG HDG), numbered by
        // row where its column holds several.
        string? ColumnHeader(float top, float x0, float x1, float reach = KeyColumnHeaderReach, HashSet<Cell>? took = null)
        {
            // (Under the title bar: the header's flight number is no column's, live 2026-10-30. CLOSEST AIRPORTS' last box stands 540 px under EFF WIND.)
            var over = cells.Where(c => !inFields.Contains(c) && !inControls.Contains(c) && c.Y >= TitleBottom
                && c.Colour == "white" && c.Y < top && top - c.Y <= reach && c.X >= x0 - 40 && c.X <= x1 + 40).ToList();
            if (over.Count == 0) return null;
            float row = over.Max(c => c.Y);
            var header = over.Where(c => row - c.Y <= 4).OrderBy(c => c.X).ToList();
            // (A heading over the column itself, of a row of headings; else what stands beside it, the 40 px either way.)
            if (header.Where(c => c.X >= x0 && c.X <= x1).ToList() is { Count: > 0 } own) header = own;
            // (Right over its box it heads a table, said with its values, not a page's part: FCU BKUP's EFIS CP BACKUP stays a line.)
            if (top - row <= TableHeaderOverPixels) took?.UnionWith(header);
            return string.Join(" ", header.Select(c => c.Text));
        }
        var columnNames = new Dictionary<int, string>();
        // (D-ATIS's boxes hold airports: the white text over them is the ATIS above, never their header: plan 22's "INITIAL CTC YOU HAVE
        // INFO 1: VRMM", the ATIS's last line taken for a label and lost.)
        bool datis = titleRow.Any(c => c.Text.StartsWith("D-ATIS", StringComparison.Ordinal));
        foreach (var column in fields.Select((f, k) => (f, k)).Where(p => p.f.Label == null && !datis)
                     .Select(p => (p.k, p.f, Header: ColumnHeader(p.f.Top, p.f.X0, p.f.X1, FieldColumnHeaderReach, headers))).Where(p => p.Header != null)
                     .GroupBy(p => (p.Header!, (int)Math.Round(p.f.X0))))
        {
            var rowsOf = column.OrderBy(p => p.f.Top).ToList();
            // (The row above them may have that heading for its own label: POSITION/TIME's time markers.)
            int firstRow = fields.Any(o => o.Label?.Text == column.Key.Item1 && o.Top < rowsOf[0].f.Top && Math.Abs(o.X0 - column.Key.Item2) <= 1) ? 2 : 1;
            for (int r = 0; r < rowsOf.Count; r++)
                columnNames[rowsOf[r].k] = rowsOf.Count > 1 || firstRow > 1 ? $"{column.Key.Item1} {r + firstRow}" : column.Key.Item1;
        }

        // Keys of one name in several columns take their column's header (FCU BKUP's SELECTED and MANAGED under SPD, MAG HDG,
        // ALT and V/S; live 2026-10-30).
        // Down one column their row's label tells them apart (POSITION/TIME's MODIFY beside BLOCK TIME and FLIGHT TIME, the PRINTER page's
        // PRINT beside what it prints, live 2026-10-30).
        foreach (var same in keys.GroupBy(k => k.Name).Where(g => g.Count() > 1))
        {
            foreach (var key in same)
            {
                bool downOneColumn = same.Count(k => Math.Abs(k.X0 - key.X0) <= 2) > 1;
                var rowLabel = !downOneColumn ? null : cells.Where(c => c.Colour == "white" && !inControls.Contains(c) && c.X < key.X0 && Math.Abs(c.Y - key.RowY) <= 12)
                    .OrderByDescending(c => c.X).FirstOrDefault();
                if ((rowLabel?.Text ?? ColumnHeader(key.Top, key.X0, key.X1)) is { } header)
                    lines[key.At] = lines[key.At] with { Line = lines[key.At].Line with { Spoken = $"{header} {lines[key.At].Line.Spoken}" } };
            }
        }

        // A label two fields share takes each field's column header: the nearest text above it in its column.
        int unnamed = Enumerable.Range(0, fields.Count).Count(k => fields[k].Label == null && !columnNames.ContainsKey(k));
        // VERT REV's CMS draws three boxes under no labels: where the constant Mach segment begins, its Mach, where it ends (live 2026-10-30).
        // (Ordered among themselves: a labelled box left of them is no part of the three, second review pass 2026-11-13.)
        var inCmsOrder = pageTab == "CMS" && unnamed == 3
            ? Enumerable.Range(0, fields.Count).Where(k => fields[k].Label == null && !columnNames.ContainsKey(k)).Select(k => fields[k].X0).OrderBy(x => x).ToList()
            : null;
        for (int k = 0; k < fields.Count; k++)
        {
            var f = fields[k];
            // With no label and no column, the tab the page is on says what the page's one such box holds (VERT REV's SPD);
            // with several, a tab name would mislead ("CRZ: ..." on PERF CRZ).
            // (A label may be drawn with its colon: NOTIFY TO ATC:. D-ATIS's boxes hold airports and have no label.)
            string name = f.Label?.Text.TrimEnd(':', ' ') ?? columnNames.GetValueOrDefault(k) ?? (inCmsOrder != null ? new[] { "CMS from", "CMS Mach", "CMS to" }[inCmsOrder.IndexOf(f.X0)] : null) ?? (unnamed == 1 ? pageTab : null)
                ?? (titleRow.Any(c => c.Text.StartsWith("D-ATIS", StringComparison.Ordinal)) ? "Airport" : "Field");
            if (f.Label?.Text is "H" or "MIN")
            {
                var heading = cells.Where(c => !inFields.Contains(c) && c.Colour == "white" && c.Text is not ("H" or "MIN") && c.Y < f.Top && f.Top - c.Y <= 120 && c.X <= f.X1)
                    .OrderByDescending(c => c.Y).ThenByDescending(c => c.X).FirstOrDefault();
                if (heading != null) name = $"{heading.Text} {name}";
            }
            // VERT REV's speed limit: [250 KT] AT OR BELOW [10000 FT], under its name. The words between them are the right box's, the name the left's.
            else if (f.Label?.Text == "AT OR BELOW" && fields.Count(o => o.Label == f.Label) > 1)
            {
                var limit = f.X1 > f.Label.X ? null : cells.Where(c => !inFields.Contains(c) && c.Colour == "white" && c.Y < f.Top && f.Top - c.Y <= 90 && c.X <= f.X1)
                    .OrderByDescending(c => c.Y).FirstOrDefault();
                if (limit != null)
                {
                    name = limit.Text;
                    used.Add(limit);
                }
            }
            else if (f.Label != null && !f.Inherited && !f.Above && fields.Count(o => o.Label == f.Label && !o.Inherited && !o.Above) > 1)
            {
                var header = cells.Where(c => !inFields.Contains(c) && c.Y < f.Top && c.X >= f.X0 && c.X <= f.X1)
                    .OrderByDescending(c => c.Y).FirstOrDefault();
                if (header != null) name = $"{header.Text} {name}";
            }
            lines.Add((f.Top, f.X0, new MfdLine("field", f.Value == null ? $"{name}: empty" : $"{name}: {f.Value}", f.Cx, f.Cy) { ListX = f.ListX }));
        }
        used.UnionWith(fields.Where(f => f.Label != null).Select(f => f.Label!));
        used.UnionWith(headers);
        // A slash or dash between a row's boxes is no line of its own (NEW WPT's).
        used.UnionWith(cells.Where(c => c.Text is "/" or "-" && fields.Count(f => Math.Abs(f.Top + 26 - c.Y) <= 16) >= 2));

        var rows = A350DrawLayout.Rows(cells.Where(c => !used.Contains(c))
            .Select(c => new DrawnCell(c.Text, c.Colour, c.X, c.Y))).ToList();
        var paired = new HashSet<int>();
        for (int i = 0; i < rows.Count; i++)
        {
            // Headings are white words: a row holding an empty value (dashes, NONE) is labels and values instead.
            if (paired.Contains(i) || rows[i].Any(c => c.Colour != "white" || Word(c.Text) is "none" || c.Text == "NONE")) continue;
            int last = i;
            // A table's rows follow its headings closely (WIND's: 83 px under them, 78 px apart, live 2026-10-28; CLOSEST AIRPORTS': 92).
            for (int j = i + 1; j < rows.Count && rows[j][0].Y - rows[last][0].Y <= (rows[i].Count == 1 ? 50 : 95); j++)
            {
                if (paired.Contains(j)) continue;
                // A white word alone left of the headings names the row of values just under it (PERF CLB and DES's MANAGED, 19 px
                // over its speed and Mach, 2.0.0). One white word alone between two rows of the table is a line of its own and the
                // table goes on (CLB's SPD LIM under the managed speed, over the ECON speed row).
                if (rows[j].Count == 1 && rows[j][0].Colour == "white" && rows[i].Count > 1 && j + 1 < rows.Count && !paired.Contains(j + 1))
                {
                    if (rows[j][0].X < rows[i].Min(h => h.X) - 40 && rows[j + 1][0].Y - rows[j][0].Y <= RowNameOverPixels
                        && TableRow(rows[i], rows[j].Concat(rows[j + 1]).ToList()) is { } named)
                    {
                        paired.Add(j);
                        paired.Add(j + 1);
                        lines.Add((rows[j][0].Y - 14, rows[j][0].X, new MfdLine("text", named, rows[j][0].X, rows[j][0].Y - 7)));
                        last = j + 1;
                        j++;
                        continue;
                    }
                    if (last != i && rows[j + 1][0].Y - rows[last][0].Y <= 95 && TableRow(rows[i], rows[j + 1]) != null) continue;
                }
                if (TableRow(rows[i], rows[j]) is not { } line)
                {
                    if (last != i) break;   // the rows of a table follow each other; before the first, a row may sit between
                    continue;
                }
                paired.Add(j);
                lines.Add((rows[j][0].Y - 14, rows[j][0].X, new MfdLine("text", line, rows[j][0].X, rows[j][0].Y - 7)));
                last = j;
            }
            if (last != i) paired.Add(i);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            if (paired.Contains(i)) continue;
            var row = rows[i];
            string spoken = Row(row);
            if (row.All(c => c.Colour != "white")
                && fields.Where(f => f.Label != null && f.X1 <= row[0].X + 1 && Math.Abs(f.Top + 30 - row[0].Y) <= 12)
                    .OrderByDescending(f => f.X1).FirstOrDefault() is { Label: { } owner })
                spoken = $"{owner.Text}: {spoken}";
            // Values under a box's label, ending where it ends, are the label's too: POSITION/MONITOR's BRG / DIST TO names the box for
            // the waypoint and the bearing and distance under it (2.0.0, both drawn right-aligned at x 601 to 604, 41 px apart).
            else if (row.All(c => c.Colour != "white")
                && fields.Where(f => f.Label is { } l && row[0].Y - l.Y > 0 && row[0].Y - l.Y <= ValuesUnderLabelPixels
                        && Math.Abs(row[^1].X - l.X) <= RightAlignedPixels)
                    .OrderByDescending(f => f.Label!.Y).FirstOrDefault() is { Label: { } over })
                spoken = $"{over.Text}: {spoken}";
            // A counter ("1/6": which of how many) is said with the words it is drawn with: the nearest white text left of it on its
            // row (DATA/STATUS FMS P/N's ELEMENT), else the white text just over it (DATA/ROUTE's PILOT STORED RTEs, its tab's
            // name 34 px over it), in the display's own words (2.0.0, plan v2-03).
            else if (row.Count == 1 && Counter.IsMatch(row[0].Text) && CounterLabel(row[0]) is { } counterLabel)
                spoken = $"{counterLabel.Text.TrimEnd(':', ' ')}: {spoken}";
            lines.Add((row[0].Y - 14, row[0].X, new MfdLine("text", spoken, row[0].X, row[0].Y - 7)));
        }

        Cell? CounterLabel(DrawnCell counter) =>
            cells.Where(c => c.Colour == "white" && c.Text.Trim().Length > 0 && !Counter.IsMatch(c.Text) && c.X < counter.X
                    && Math.Abs(c.Y - counter.Y) <= 6).OrderByDescending(c => c.X).FirstOrDefault()
            ?? cells.Where(c => c.Colour == "white" && c.Text.Trim().Length > 0 && c.Y < counter.Y - 6 && counter.Y - c.Y <= CounterLabelOverPixels
                    && Math.Abs(c.X - counter.X) <= CounterLabelOverPixels).OrderByDescending(c => c.Y).FirstOrDefault();

        var ordered = InRows(lines);
        if (menuItems.Count > 0)
            ordered = WithMenuAfterItsButton(ordered, menuItems,
                // (The notepad's saved notes hang from its box, whatever key the top of their list comes to.)
                notepadBox != null && Math.Abs(menuItems.Max(m => m.Y + m.H) - notepadBox.Y) <= TouchPx ? new[] { notepadBox }
                    : elements.Where(e => !hidden.Contains(e) && !Containers.Contains(e.Class)));
        if (revisionItems.Count > 0)
            ordered = WithRevisionMenuAfterTitle(ordered, revisionItems);
        if (revisionPopup != null)
        {
            ordered = ordered.Select(l => l.Kind == "field" && revisionPopup.Fields.Any(e => AtCentre(l, e))
                ? l with { Spoken = revisionPopup.Title + ": " + ValueOf(l.Spoken) } : l).ToList();
            ordered = WithPopUpAfterTitle(ordered, revisionPopup, cells, OwnerOf);
        }
        // A shown dialog's lines (the aircraft's question and its keys: what is under it is gone, above) are a pop-up's, so the
        // window moves to its first line as it opens (MenuJustOpened): it opens where the dialog is drawn, away from the key
        // that asked for it, and a sighted pilot's eyes go to it. They read together, where the first of them stands: a dialog
        // beside another box (SURV's DEFAULT SETTINGS question, right of the TCAS box) read that box's rows between its question
        // and its keys (the owner's question at the stand, 2026-12-21).
        foreach (var dialog in shownDialogs)
            ordered = WithDialogTogether(ordered, l => HasClickPoint(l) && Inside(dialog, l.ClickX, l.ClickY));
        // The list item under the KCCU's cyan box, the one DOWN and UP move (plan 09 Task 4).
        if (ListOf(screen) is { Highlight: int boxed } && menuItems.Count > 0)
        {
            var listRows = menuItems.DistinctBy(e => (e.X, e.Y)).OrderBy(e => e.Y).ToList();
            if (boxed < listRows.Count && ordered.FindIndex(l => AtCentre(l, listRows[boxed])) is int at && at >= 0)
                ordered[at] = ordered[at] with { Highlighted = true };
        }
        // Only the common frame was read: the pilot hears it, then that the page's body cannot be read yet.
        if (!screen.BodyDescribed)
            ordered.Add(new MfdLine("text", NotReadableYet, NoClick, NoClick));
        return ordered;
    }

    /// <summary>
    /// The lines as a pilot reads the page: row by row, each row left to right. A row is the lines whose middles lie within
    /// <see cref="RowBandPixels"/> of its first line's: a key's middle, a text's (its baseline less 7). Tops alone put a taller key
    /// ahead of the labels level with it (2.0.0: INIT's CPNY F-PLN REQUEST before FLT NBR, PERF T.O's T.O SHIFT before RWY, a
    /// HOLD's TIME before its own check box). A box taller than one row (a SURV status box, a list) stands at its top, before what it
    /// holds; a selector box's options at the box's top, together, in their own order.
    /// </summary>
    private static List<MfdLine> InRows(List<(float Top, float Left, MfdLine Line)> lines)
    {
        static float Middle((float Top, float Left, MfdLine Line) l) =>
            l.Line.Kind == "option" || l.Line.ClickY == NoClick || l.Line.ClickY - l.Top > OneRowHalfPixels ? l.Top : l.Line.ClickY;
        var result = new List<MfdLine>();
        var sorted = lines.Select((l, k) => (l, k, Mid: Middle(l))).OrderBy(p => p.Mid).ThenBy(p => p.l.Left).ThenBy(p => p.k).ToList();
        for (int i = 0; i < sorted.Count;)
        {
            int j = i + 1;
            while (j < sorted.Count && sorted[j].Mid - sorted[i].Mid <= RowBandPixels) j++;
            result.AddRange(sorted.Skip(i).Take(j - i).OrderBy(p => p.l.Left).ThenBy(p => p.Mid).ThenBy(p => p.k).Select(p => p.l.Line));
            i = j;
        }
        return result;
    }

    /// <summary>How far over its values a table row's name may stand on a row of its own (PERF's MANAGED: 19 px).</summary>
    private const float RowNameOverPixels = 30;

    /// <summary>How far apart two unlabelled values on a row start to be two columns' values, not one value's words.</summary>
    private const float ColumnApartPixels = 150;

    /// <summary>How far left of the first heading a table's first value may start (POSITION/GNSS's position: 88 px).</summary>
    private const float FirstValueLeftOfHeading = 100;

    /// <summary>How far under a box's label a row of values may stand and still be the label's (POSITION/MONITOR's: 41 px).</summary>
    private const float ValuesUnderLabelPixels = 50;

    /// <summary>How near two right-aligned texts' ends are to stand in one column.</summary>
    private const float RightAlignedPixels = 8;

    /// <summary>How far apart two lines' middles may be and stand on one row.</summary>
    private const float RowBandPixels = 8;

    /// <summary>Half the height of the tallest one-row control: a box whose middle is further below its top holds rows.</summary>
    private const float OneRowHalfPixels = 30;

    /// <summary>An open list's rows (as the MFD draws them, at most nine, one under the other) and where they stand: OMDB 12R's ten
    /// SIDs under nine rows, live 2026-11-03. Its scrollbar's thumb, right of the rows, is as long against them as the rows are
    /// against the list, and as far down as the list is scrolled; the KCCU's cyan box marks the row DOWN and UP move (on 2.0.0 a
    /// frame menu opens with its first row boxed). Null with no list open.</summary>
    public static MfdList? ListOf(MfdScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        // The rows, their place in the list and the boxed one are the screen's (its elements' Scroll, Total and Highlighted).
        var rows = ListRows(screen.Elements);
        if (rows.Count == 0) return null;
        var listed = screen.Elements[rows[0]];
        int boxed = rows.FindIndex(i => screen.Elements[i].State.HasFlag(MfdElementState.Highlighted));
        return new MfdList(rows.Count, (int)listed.Scroll, listed.Total, boxed < 0 ? null : boxed);
    }

    /// <summary>A row of an open list (a drop-down's item).</summary>
    internal const string ListRow = "DropdownButtonUI";

    /// <summary>An open list's rows: the indices of the side's drop-down rows with a rectangle, one per place (the first copy kept),
    /// top to bottom. The screen's filler and the page's list both order them by this.</summary>
    internal static List<int> ListRows(IReadOnlyList<MfdScreenElement> elements) =>
        Enumerable.Range(0, elements.Count).Where(i => elements[i].Class == ListRow && elements[i].W > 0 && elements[i].H > 0)
            .DistinctBy(i => (elements[i].X, elements[i].Y)).OrderBy(i => elements[i].Y).ToList();

    /// <summary>The KCCU DOWN presses that page a list a screen on: to the last row (from the first when no row is boxed), then one a
    /// row scrolled, a screen's worth or what is left; null at the list's end, a short list's too.</summary>
    public static int? PageDownPresses(MfdList list)
    {
        int left = list.Total - (list.First + list.Visible);
        return left <= 0 ? null : list.Visible - 1 - (list.Highlight ?? 0) + Math.Min(list.Visible, left);
    }

    /// <summary>The KCCU UP presses that page a list a screen back: to the first row, then one a row scrolled; null at its top.</summary>
    public static int? PageUpPresses(MfdList list) =>
        list.First <= 0 ? null : (list.Highlight ?? 0) + Math.Min(list.Visible, list.First);

    /// <summary>Whether a list's draw shows it scrolled since another.</summary>
    public static bool ListMoved(MfdList before, MfdList after) => before.First != after.First;

    /// <summary>A revision pop-up (INSERT NEXT WPT, NEW DEST) reads together after the page title (it read woven between
    /// the F-PLN rows by height, its CANCEL key down the column, live 2026-10-28), its lines flagged so the window moves
    /// to its field as it opens: its own controls and the texts it drew (the F-PLN's DISCONTINUITY under its column is
    /// the plan's).</summary>
    private static List<MfdLine> WithPopUpAfterTitle(List<MfdLine> lines, RevisionPopup popup, List<Cell> cells, Func<Cell, int> ownerOf)
    {
        // Below the title band, as RevisionPopupOf takes them: the page frame (flight number, title) draws in its range.
        var texts = cells.Where(c => popup.Holds(ownerOf(c)) && c.Y >= 150).ToList();
        bool Its(MfdLine l) => popup.Own.Any(e => AtCentre(l, e))
            || l.Kind == "text" && texts.Any(c => Math.Abs(c.X - l.ClickX) < 1 && Math.Abs(c.Y - 7 - l.ClickY) < 1);
        var own = lines.Where(Its).Select(l => l with { Popup = true }).ToList();
        var result = lines.Where(l => !Its(l)).ToList();
        int title = result.FindIndex(l => l.Kind == "title");
        if (title < 0)
            return lines.Select(l => Its(l) ? l with { Popup = true } : l).ToList();   // no title: in place, still the pop-up's
        result.InsertRange(title + 1, own);
        return result;
    }

    /// <summary>A shown dialog's own lines (<paramref name="its"/>: the aircraft's question and its keys) flagged as a pop-up's
    /// and read together where the first of them stands, in their own order; the lines that lay between them follow.</summary>
    private static List<MfdLine> WithDialogTogether(List<MfdLine> lines, Func<MfdLine, bool> its)
    {
        int first = lines.FindIndex(l => its(l));
        if (first < 0) return lines;
        var result = lines.Where(l => !its(l)).ToList();
        result.InsertRange(first, lines.Where(its).Select(l => l with { Popup = true }));
        return result;
    }

    /// <summary>A field line's value: what follows its name ("C220°: none, cyan" → "none, cyan").</summary>
    private static string ValueOf(string spoken) => spoken.IndexOf(": ", StringComparison.Ordinal) is int at and >= 0 ? spoken[(at + 2)..] : spoken;

    /// <summary>An open waypoint revision pop-up: the revision menu's column it draws in, the places in the screen's elements of the
    /// pop-up and of the page frame's element after it (<see cref="End"/>, null with none: its range runs to the end), which bound
    /// the owners of its texts, its title (its top row: "INSERT NEXT WPT FROM BASUR"), its entry fields, and its top and bottom
    /// edges (its title's line, its CANCEL key's: NEW DEST's stands in mid-page, INSERT NEXT WPT's below the column).</summary>
    private sealed record RevisionPopup(Ui Column, int Start, int? End, string Title, IReadOnlyList<Ui> Fields,
        float Top, float Bottom, IReadOnlyList<Ui> Own)
    {
        /// <summary>Whether a text of this owner is laid out in the pop-up's range.</summary>
        public bool Holds(int owner) => owner >= Start && (End is not int end || owner < end);
    }

    /// <summary>A text's height above the point it is drawn at (the MFD's texts sit on their line's lower part).</summary>
    private const float TextHeight = 22;

    /// <summary>What an open revision menu or pop-up covers, in the side's own coordinates, and the place in the screen's
    /// elements it starts at (what was laid out before it under it is hidden).</summary>
    private sealed record Overlay(float X0, float X1, float Y0, float Y1, int Start)
    {
        public bool Covers(float x, float y) => x >= X0 && x <= X1 && y >= Y0 && y <= Y1;
    }

    /// <summary>What covers the revision menu's column: an open pop-up, from its title to its lowest key, or the open
    /// menu, from its first item to its last (the column's own rectangle stops above WHAT IF).</summary>
    private static Overlay? RevisionOverlayOf(MfdScreen screen, List<Cell> cells, RevisionPopup? popup, Func<Cell, int> ownerOf)
    {
        var all = Placed(screen);
        var column = popup?.Column
            ?? all.FirstOrDefault(e => e.Class == "UIFlightplanRevisionsMenu" && e.W > 0 && e.H > 0);
        if (column == null)
            return null;
        float x0 = column.X, x1 = x0 + column.W;
        if (popup != null)
            return new Overlay(x0, x1, popup.Top, popup.Bottom, popup.Start);
        var items = all.Where(e => e.Class == RevisionItem && e.W > 0 && e.H > 0
            && cells.Any(c => ownerOf(c) >= e.At && c.X >= e.X && c.X <= e.X + e.W
                && c.Y >= e.Y && c.Y <= e.Y + e.H)).ToList();
        return items.Count == 0 ? null
            : new Overlay(x0, x1, items.Min(e => e.Y), items.Max(e => e.Y + e.H), column.At);
    }

    /// <summary>
    /// INSERT NEXT WPT and NEW DEST (NextWaypointPopup, NewDestPopup) have no rectangle of their own: they draw in the
    /// revision menu's column (UIFlightplanRevisionsMenu) after it, one after the other, before the page frame
    /// (MessageListButton, the header). One is open while texts are drawn between its start and the next of those, below
    /// the title band (1.2.7, live 2026-10-28); a closed one draws none there.
    /// </summary>
    private static RevisionPopup? RevisionPopupOf(MfdScreen screen, List<Cell> cells, Func<Cell, int> ownerOf)
    {
        var all = Placed(screen);
        var column = all.FirstOrDefault(e => e.Class == "UIFlightplanRevisionsMenu" && e.W > 0 && e.H > 0);
        if (column == null)
            return null;
        // Whether a text is laid out from element lo up to (not at) element hi.
        bool AnyLaidOut(int lo, int hi) => screen.Texts.Any(t => t.Owner >= lo && t.Owner < hi);
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Class is not ("NextWaypointPopup" or "NewDestPopup"))
                continue;
            int? end = all.Skip(i + 1).Where(e => e.Class is "NewDestPopup" or "MessageListButton" or "DropdownMenuContainer" or "MainHeaderUIButton")
                .Select(e => (int?)e.At).FirstOrDefault();
            var popup = new RevisionPopup(column, i, end, "", Array.Empty<Ui>(), 0, 0, Array.Empty<Ui>());
            // Below the page title's band: the page frame drawn next (the flight number, the title) is not the pop-up's.
            var mineTexts = cells.Where(c => popup.Holds(ownerOf(c)) && c.Y >= 150).ToList();
            if (mineTexts.Count == 0)
                continue;
            float top = mineTexts.Min(c => c.Y);
            string title = string.Join(" ", mineTexts.Where(c => c.Y - top <= 10).OrderBy(c => c.X).Select(c => c.Text));
            // Its own controls: the elements after it while a text is laid out between each and the frame's element; with no frame
            // element after it, every later element (the one made up for the open notepad aside, which no text follows).
            var own = all.Skip(i + 1).TakeWhile(e => end is not int stop || AnyLaidOut(e.At, stop))
                .Where(e => e.W > 0 && e.H > 0 && e.Class != NotepadBar).ToList();
            var fields = own.Where(e => e.Class is "BaseUITextBox" or "DropdownTextBox").ToList();
            float bottom = own.Select(e => e.Y + e.H).Concat(mineTexts.Select(c => c.Y)).Max();
            return popup with { Title = title, Fields = fields, Top = top - TextHeight, Bottom = bottom, Own = own };
        }
        return null;
    }

    /// <summary>How far right of a labelled box on its row a box with no label of its own may stand and share that label.</summary>
    private const float RowShareReach = 70;

    /// <summary>How near a box must stand to one that shares a label to share it too (WIND's speed box, 5 px from the direction's).</summary>
    private const float SharedBoxTouchPixels = 12;

    /// <summary>How far above a box or a key its column's heading may stand, and how near it heads a table.</summary>
    private const float FieldColumnHeaderReach = 560, KeyColumnHeaderReach = 300, TableHeaderOverPixels = 100;

    /// <summary>A button of a waypoint's revision menu (UIFlightplanRevisionsMenu).</summary>
    private const string RevisionItem = "FlightplanButtonActionButton";

    /// <summary>How far left a rectangle check box's row label is its own, and how far up the title over its column may stand.</summary>
    private const float RectangleBoxOwnsLabelPixels = 300, RectangleBoxTitleReachPixels = 200;

    /// <summary>The title bar's colour, as its texts read: they are the page's title, said without a colour.</summary>
    private const string TitleBar = "title";

    /// <summary>The title bar's band (its fill from y 108, its texts drawn at y 137). Above it black on a box is a key's: ATC COM's
    /// EMER tab, on amber (live 2026-10-30).</summary>
    private const float TitleTop = 108, TitleBottom = 150;

    private static bool InTitleBar(Cell c) => c.Y >= TitleTop && c.Y < TitleBottom;

    /// <summary>What an open notepad reads as on a page with no box in it (ATC COM's).</summary>
    public const string NotepadNoBox = "Notepad open, no box on this page";

    /// <summary>What the open notepad's box reads as before what is in it ("Notepad: empty", "Notepad: GATE A6, cyan").</summary>
    private const string NotepadLabel = "Notepad: ";

    /// <summary>Whether a read page shows the notepad open (KCCU NOTEPAD): its box's line, or on a page with no box
    /// <see cref="NotepadNoBox"/>; null for no lines (a dark screen, no draw), which say nothing of it. What the MFD window says
    /// after its NOTEPAD key is this, read from a draw taken after the key.</summary>
    public static bool? NotepadOpen(IReadOnlyList<MfdLine> lines) =>
        lines.Count == 0 ? null
        : lines.Any(l => l.Kind == "field" && l.Spoken.StartsWith(NotepadLabel, StringComparison.Ordinal) || l.Kind == "text" && l.Spoken == NotepadNoBox);

    /// <summary>What a page reads as after its frame when only the frame was read: its body has no description yet.</summary>
    public const string NotReadableYet = "This page is not readable yet";

    /// <summary>The click point of a line that is read and never clicked (both coordinates): off the screen, on the assumption that
    /// side-local positions are never negative. That holds on every screen fixture; nothing in the model guarantees it. A window
    /// does nothing on such a line (<see cref="HasClickPoint"/>).</summary>
    public const float NoClick = -1;

    /// <summary>Whether a line has a place on the screen to click: one with <see cref="NoClick"/> (the not-readable line) has none.</summary>
    public static bool HasClickPoint(MfdLine line) => line.ClickX >= 0 && line.ClickY >= 0;

    /// <summary>The open notepad's light bar (live 2026-10-30), and how far right of its box its saved notes' key stands: the box
    /// ends where that key begins, the key that closes it is 36 px on.</summary>
    internal const float NotepadBarX0 = 20, NotepadBarX1 = 789, NotepadBarY0 = 950, NotepadBarY1 = 1009;

    private const float NotepadKeyReach = 10;

    /// <summary>The most space between the two keys of a scroll pair, one under the other: DEPARTURE REQUEST's stand 4 px apart.</summary>
    private const float ScrollPairGapPixels = 12;

    /// <summary>Where the FMS message shows: the scratchpad box's place on the pages that have one (x 129, y 960, 597 x 39).</summary>
    private const float MessageX0 = 129, MessageX1 = 726, MessageY0 = 960, MessageY1 = 1003;

    /// <summary>The page's title line, from its title bar ("ACTIVE/F-PLN", y 137; "ACTIVE/F-PLN; TMPY, yellow"), or null.</summary>
    public static string? PageTitle(IReadOnlyList<MfdLine> lines) => lines.FirstOrDefault(l => l.Kind == "title")?.Spoken;

    /// <summary>A text box being typed in draws its text as two runs at one place, the second padded with spaces where the first
    /// stands ("25" then "  0"; an empty box's placeholder "oo" then "  o"; plan 09, 2026-11-03): laid over each other they are one
    /// text, in the first run's place, the second left empty. The list keeps its length, so every text keeps its place. On 2.0.0
    /// the second run is the character under the cursor, drawn black on the cursor's block (INIT's CRZ FL typed, "39" cyan then
    /// "  0" black; it read "FL 39 0"): it takes the first run's colour.</summary>
    internal static IReadOnlyList<MfdScreenText> Overlaid(IReadOnlyList<MfdScreenText> texts)
    {
        var o = texts.ToList();
        for (int i = 1; i < o.Count; i++)
        {
            var (p, t) = (o[i - 1], o[i]);
            int pad = t.Text.Length - t.Text.TrimStart(' ').Length;
            string colour = A350Rgba.NameOf(t.Colour);
            if (pad == 0 || p.Text.Length == 0 || p.Text.Length > pad || p.Text[0] == ' '
                || colour != A350Rgba.NameOf(p.Colour) && colour != "black"
                || Math.Abs(p.X - t.X) > 0.5f || Math.Abs(p.Y - t.Y) > 0.5f)
                continue;
            o[i - 1] = p with { Text = p.Text.PadRight(pad) + t.Text[pad..] };
            o[i] = t with { Text = "" };
        }
        return o;
    }

    private const string MenuOpen = ", menu open";

    /// <summary>The share of a list box its arrow takes at its right end, where the box holds no text box to measure it by
    /// (OFFSET's END WPT: a box of 177 px, its text box 145 px from its left edge).</summary>
    private const float ListArrowWidth = 28;

    private const string Unavailable = ", unavailable";

    /// <summary>The reader's own role word after a line's text, before its first state or at its end ("RWY button", "FMS 1 menu,
    /// cyan", "F-PLN tab, selected", "FULL check box, checked"); lowercase, so never the page's own capitals.</summary>
    private static readonly Regex ReaderRole = new(@"(?:^| )(?<w>button|menu|tab|check box)(?=,|$)", RegexOptions.Compiled);

    /// <summary>A line as the MFD window shows it, as the A380's MFD window shows its own (plan 25; `FBWA380MCDUForm.RoleWord`):
    /// "&lt;text&gt;, &lt;role&gt;[, state][, dimmed]", its colours in the owner's words (<see cref="A350MfdWording.Speak"/>). A field and the
    /// scratchpad are an "edit"; a key, a menu's item and an F-PLN row (it opens its waypoint's revision menu) a "button"; a list
    /// opener a "combo box", collapsed or expanded; a tab a "tab"; a check box a "check box"; a selector's option a "radio button".
    /// A grey control, or one read unavailable, ends "dimmed"; the list row under the KCCU's box "highlighted". Texts, the title
    /// and a message have no role.</summary>
    public static string Shown(MfdLine line)
    {
        string s = A350MfdWording.Speak(line);
        bool dimmed = A350MfdWording.IsDimmed(line);
        if (s.EndsWith(Unavailable, StringComparison.Ordinal)) s = s[..^Unavailable.Length];
        bool open = s.EndsWith(MenuOpen, StringComparison.Ordinal);
        string Ends(string shown) => shown + (dimmed ? ", dimmed" : "") + (line.Highlighted ? ", highlighted" : "");
        // A list box is both: a text can be typed into it, and its list opens under it [A350-21].
        if (line.ListX != null)
            return Ends($"{(open ? s[..^MenuOpen.Length] : s)}, combo box, editable, {(open ? "expanded" : "collapsed")}");
        if (line.Kind is "field" or "scratchpad")
            return Ends(open ? s[..^MenuOpen.Length] + ", edit" + MenuOpen : s + ", edit");
        if (line.Opener)
        {
            if (open) s = s[..^MenuOpen.Length];
            var m = ReaderRole.Match(s);
            string text = m.Success ? s[..m.Index] + s[(m.Index + m.Length)..] : s;
            return Ends($"{text}, combo box, {(open ? "expanded" : "collapsed")}");
        }
        return line.Kind switch
        {
            "button" or "menuitem" => Ends(WithRole(s, "button")),
            "tab" => Ends(WithRole(s, "tab")),
            "checkbox" => Ends(WithRole(s, "check box")),
            "option" => Ends(s.IndexOf(", selected", StringComparison.Ordinal) is int at and >= 0
                ? s[..at] + ", radio button" + s[at..] : s + ", radio button"),
            "waypoint" => Ends(s + ", button"),
            _ => Ends(s),
        };
    }

    /// <summary>The line's text, the A380 window's role after a comma, then the line's states: the reader's own role word moves
    /// behind the text ("INSERT * TMPY button" → "INSERT * TMPY, button"); a line with none takes the role at its end.</summary>
    private static string WithRole(string s, string role)
    {
        var m = ReaderRole.Match(s);
        if (!m.Success) return $"{s}, {role}";
        string text = s[..m.Index];
        return (text.Length == 0 ? role : $"{text}, {role}") + s[(m.Index + m.Length)..];
    }

    /// <summary>The FMS message line as the window compares it: the scratchpad's, or a checklist page's message; a read page
    /// showing none is an empty scratchpad (a checklist page has no box, so the first message there is a change too);
    /// null before any page is read. The open notepad covers the line, so a page under it reads as an empty scratchpad too,
    /// and a message still standing is said again once the closed notepad shows it: left so, as any message that shows
    /// again is said (the owner, 2026-11-25).</summary>
    public static string? Scratchpad(IReadOnlyList<MfdLine> lines) =>
        lines.Count == 0 ? null : lines.FirstOrDefault(l => l.Kind is "scratchpad" or "message")?.Spoken ?? EmptyScratchpad;

    /// <summary>The message to speak when the FMS posted one since the last read (a sighted pilot sees it appear), else
    /// null: never on the window's first read, never for the scratchpad emptying.</summary>
    public static string? MessageJustArrived(string? before, string? now) =>
        before != null && now != null && now != before && now != EmptyScratchpad ? now : null;

    private const string EmptyScratchpad = "Scratchpad: empty";

    /// <summary>Whether a read of the message line is no read: a torn text, or the message without its box (black text drawn
    /// on a white or amber box, a reading catching the box undrawn; live 2026-11-03, "CHECK IRS/AIRPORT POS, black" said, then
    /// "..., amber").</summary>
    public static bool NoMessageRead(string pad) =>
        pad.Contains(Unreadable, StringComparison.Ordinal) || pad.EndsWith(", black", StringComparison.Ordinal);

    /// <summary>The new page's title when the page changed since the last read (a page key, a menu pick, C/L COMPLETE
    /// going back to the page before), else null: a sighted pilot sees the new title bar at once. Nothing on the window's
    /// first read.</summary>
    public static string? PageJustChanged(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now) =>
        before.Count == 0 || PageTitle(now) is not { } title || !Readable(title) || SameTitle(title, PageTitle(before)) ? null : title;

    /// <summary>Where the MFD window moves on a new page: the first line read after the title, the page's own first line. What
    /// reads before the title is the page frame, the same on every page of a system (the system's menu, the flight number, the
    /// FMS's ACTIVE, POSITION, SEC INDEX and DATA menus or another system's page keys): it stays listed, above. Null with no
    /// title (an open frame menu hides it) or nothing after it.</summary>
    public static int? FirstBelowTitle(IReadOnlyList<MfdLine> lines)
    {
        for (int i = 0; i < lines.Count - 1; i++)
            if (lines[i].Kind == "title") return i + 1;
        return null;
    }

    /// <summary>Two titles a pilot hears alike: the colour of TMPY's box is no word of it, and a title read with no box under it has none.</summary>
    private static bool SameTitle(string title, string? other) =>
        other != null && A350MfdWording.Speak("title", title) == A350MfdWording.Speak("title", other);

    /// <summary>How many reads in a row a title that is no page's may be read as the page's own (a read a second).</summary>
    public const int MaxTitleCarried = 6;

    /// <summary>The page with its title kept where the read of it was torn: the A350 rebuilds a long title every frame, and a
    /// reading taken meanwhile holds what its memory was used for next, garbage or another text (live 2026-12-27, VERT REV/STEP ALT:
    /// "NAV ACCUR DOWNGRADED" on the title bar for a read or four at a time, 20 times in 20 minutes). Taken for a new page, each one
    /// was read out and put the pilot back on the page's first row, and so did the whole title after it. Kept only while the page's
    /// controls stand where they stood, so a page change is never swallowed (review 2026-10-30), and only over a title that cannot be
    /// said or has no "/" where the page's has one; at most <see cref="MaxTitleCarried"/> reads in a row.</summary>
    public static IReadOnlyList<MfdLine> KeepTitle(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now)
    {
        if (before.FirstOrDefault(l => l.Kind == "title") is not { } last || now.FirstOrDefault(l => l.Kind == "title") is not { } read)
            return now;
        if (last.Carried >= MaxTitleCarried || !Readable(last.Spoken) || !TitleName(last.Spoken).Contains('/')) return now;
        if (Readable(read.Spoken) && TitleName(read.Spoken).Contains('/')) return now;
        if (!SameControls(before, now)) return now;
        return now.Select(l => ReferenceEquals(l, read) ? last with { Carried = last.Carried + 1 } : l).ToList();
    }

    /// <summary>A title's page, without what else its bar holds ("ACTIVE/F-PLN; TMPY, yellow": "ACTIVE/F-PLN").</summary>
    private static string TitleName(string title) => title.Split(';', 2)[0].Trim();

    /// <summary>Whether a changed title is the same page's: only what stands beside its name changed (TMPY, after an entry made a
    /// temporary plan). It is said, and the pilot stays on the row they are on.</summary>
    public static bool SamePageName(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now) =>
        PageTitle(before) is { } a && PageTitle(now) is { } b && TitleName(a) == TitleName(b);

    /// <summary>Whether two reads show one page's controls: the same tab is selected (VERT REV's tabs share most of their controls)
    /// and most stand where they stood. An open list's items are left out, and
    /// what a list covers may be missing.</summary>
    private static bool SameControls(IReadOnlyList<MfdLine> a, IReadOnlyList<MfdLine> b)
    {
        static HashSet<(string, int, int)> Controls(IReadOnlyList<MfdLine> page) => page
            .Where(l => l.Kind is not ("title" or "text" or "menuitem" or "scratchpad"))
            .Select(l => (l.Kind, (int)Math.Round(l.ClickX), (int)Math.Round(l.ClickY))).ToHashSet();
        static HashSet<(int, int)> Selected(IReadOnlyList<MfdLine> page) => page
            .Where(l => l.Kind == "tab" && l.Spoken.Contains(", selected", StringComparison.Ordinal))
            .Select(l => ((int)Math.Round(l.ClickX), (int)Math.Round(l.ClickY))).ToHashSet();
        if (!Selected(a).SetEquals(Selected(b))) return false;
        var (x, y) = (Controls(a), Controls(b));
        int most = Math.Max(x.Count, y.Count);
        x.IntersectWith(y);
        return most > 0 && x.Count * 10 >= most * 6;
    }

    /// <summary>How many reads in a row a torn line may read as its last whole reading before it reads unreadable again.</summary>
    public const int MaxCarried = 3;

    /// <summary>The page with each line a torn text left unreadable read as it last read whole, where the last read has a
    /// line of its kind at the same click point: the window does not flicker to "unreadable" while the A350 rebuilds a
    /// label every frame (most readings catch it torn), and a label that changed reads anew on its next whole read. Only
    /// between two reads of the same whole title, and never the title itself: every page has its title at one point and
    /// keys of other pages share click points (review 2026-10-30); at most <see cref="MaxCarried"/> reads in a row, so a
    /// label that stays torn after a press says so instead of its old state.</summary>
    public static IReadOnlyList<MfdLine> KeepReadable(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now)
    {
        static bool HasUnreadable(MfdLine l) => l.Spoken.Contains(Unreadable, StringComparison.Ordinal);
        if (PageTitle(now) is not { } title || !Readable(title) || !SameTitle(title, PageTitle(before)))
            return now;
        return now.Select(l => l.Kind != "title" && HasUnreadable(l) && before.FirstOrDefault(b => b.Kind == l.Kind && !HasUnreadable(b)
                && b.Carried < MaxCarried && Math.Abs(b.ClickX - l.ClickX) <= 2 && Math.Abs(b.ClickY - l.ClickY) <= 2) is { } whole
            ? l with { Spoken = whole.Spoken, Carried = whole.Carried + 1 } : l).ToList();
    }

    /// <summary>Whether a title can be said: some text and no control character. Torn readings gave titles such as
    /// "¨÷é\x13…" and an empty one; announced as a new page they told the pilot nothing (review 2026-10-29).</summary>
    private static bool Readable(string title) => !string.IsNullOrWhiteSpace(title) && !title.Any(char.IsControl)
        && !title.Contains(Unreadable, StringComparison.Ordinal);

    /// <summary>Where the MFD window moves when a menu has just opened: its first item, as a sighted pilot's eyes go to
    /// it; null while none opened since the last read (an open menu keeps the pilot's own place). A pop-up likewise: a
    /// revision pop-up's entry field, a question's first line (the aircraft's own dialog: SURV's SELECT XPDR IN STBY?).</summary>
    public static int? MenuJustOpened(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now)
    {
        var list = now.ToList();
        int popup = list.FindIndex(l => l.Popup);
        if (popup >= 0)
        {
            // A revision pop-up opening (chosen from the waypoint's menu): its entry field, where the pilot types.
            int field = list.FindIndex(l => l.Popup && l.Kind == "field");
            if (!before.Any(l => l.Popup))
                return field >= 0 ? field : popup;
            // A question that takes another's place is new too (the TCAS's drawn over the transponder's, the transponder's
            // shown again once that one is answered). Never a pop-up with a box: what it reads changes as the pilot types.
            if (field < 0 && !before.Any(l => l.Popup && l.Spoken == list[popup].Spoken))
                return popup;
        }
        // A menu is new when its first item stands where no item stood before: one replacing another (RWY's list, then
        // SID's) as well as one opening; the same menu still open, scrolled or not, keeps the pilot's place.
        var open = before.Where(l => l.Kind == "menuitem").Select(l => (l.ClickX, l.ClickY)).ToHashSet();
        for (int i = 0; i < now.Count; i++)
            if (now[i].Kind == "menuitem")
                return open.Contains((now[i].ClickX, now[i].ClickY)) ? null : i;
        return null;
    }

    private static bool AtCentre(MfdLine l, Ui e) =>
        Math.Abs(l.ClickX - (e.X + e.W / 2)) < 1 && Math.Abs(l.ClickY - (e.Y + e.H / 2)) < 1;

    /// <summary>A waypoint's revision menu is drawn at a fixed place and names no waypoint: its items read together
    /// after the page title, top to bottom (the MFD window moves to the first when a menu opens).</summary>
    private static List<MfdLine> WithRevisionMenuAfterTitle(List<MfdLine> lines, List<Ui> items)
    {
        bool IsItem(MfdLine l) => items.Any(e => AtCentre(l, e));
        var menu = lines.Where(IsItem).OrderBy(l => l.ClickY).ToList();
        var result = lines.Where(l => !IsItem(l)).ToList();
        int title = result.FindIndex(l => l.Kind == "title" && l.Spoken.Contains("F-PLN", StringComparison.Ordinal));
        if (title < 0)
            return lines;   // no title to follow (not drawn): the items stay where they read
        result.InsertRange(title + 1, menu);
        return result;
    }

    /// <summary>How far an open list may stand from the control it hangs from: RWY's list starts 6 px under its key,
    /// ACTIVE's flush with it, the notepad's saved notes 11 px over its box (live).</summary>
    private const float TouchPx = 12;

    /// <summary>An open drop-down's items read right after the control it hangs from, which says the menu is open; a
    /// sighted pilot sees the list hanging off it. That control is the one whose edge the list touches (a field's list
    /// too, and a list opening upward); a list touching none keeps its place and names no owner.</summary>
    private static List<MfdLine> WithMenuAfterItsButton(List<MfdLine> lines, List<Ui> items, IEnumerable<Ui> controls)
    {
        float x0 = items.Min(e => e.X), x1 = items.Max(e => e.X + e.W);
        float top = items.Min(e => e.Y), bottom = items.Max(e => e.Y + e.H);
        bool IsItem(MfdLine l) => items.Any(e => AtCentre(l, e));
        bool In(MfdLine l, Ui e) =>
            l.ClickX >= e.X && l.ClickX <= e.X + e.W && l.ClickY >= e.Y && l.ClickY <= e.Y + e.H;
        var menu = lines.Where(IsItem).ToList();
        MfdLine? LineOf(Ui e) => lines.FirstOrDefault(l => !IsItem(l) && l.Kind is "button" or "menu" or "field" && In(l, e));
        var others = controls.Where(e => !items.Contains(e)).ToList();
        bool Across(Ui e) => e.X < x1 && e.X + e.W > x0;
        // The control it hangs under first, then one it opens up from: a list under its key may reach down to the next key's top (D-ATIS's
        // UPDATE OR PRINT list to the >>> key, which took "menu open": plan 22, 2026-11-02).
        var owner = others.Where(e => Across(e) && Math.Abs(e.Y + e.H - top) <= TouchPx).Select(LineOf).FirstOrDefault(l => l != null)
            ?? others.Where(e => Across(e) && Math.Abs(e.Y - bottom) <= TouchPx).Select(LineOf).FirstOrDefault(l => l != null)
            // else the control beside it, its top level with the list's: ATC COM REQUEST's lists hang left of their keys (plan 09,
            // 2026-11-03: VERTICAL's at x 384-586, the key from 590), and read interleaved with the other keys without an owner
            ?? others.Where(e => (Math.Abs(e.X - x1) <= TouchPx || Math.Abs(e.X + e.W - x0) <= TouchPx)
                    && Math.Abs(e.Y - top) <= TouchPx)
                .Select(LineOf).FirstOrDefault(l => l != null);
        if (owner == null || menu.Count == 0)
            return lines;
        var result = lines.Where(l => !IsItem(l)).ToList();
        int at = result.IndexOf(owner);
        result[at] = owner with { Spoken = owner.Spoken + ", menu open" };
        result.InsertRange(at + 1, menu);
        return result;
    }

    /// <summary>A leg's flight path angle, signed with one decimal ("-3.0").</summary>
    private static readonly Regex FlightPathAngle = new(@"^[+-]\d{1,2}\.\d$", RegexOptions.Compiled);

    /// <summary>The A380 window's F-PLN grid (question 13): ident 8, airway 6, track 5, distance 4, speed 5, altitude 7 and time
    /// 5 cells, 40 in all, one line of a 40-cell braille display.</summary>
    private static readonly int[] GridWidths = { 8, 6, 5, 4, 5, 7, 5 };

    /// <summary>A grid cell as the A380's padCell: the value padded with spaces to its width, a value that fills it followed by
    /// one space (never cut).</summary>
    private static string GridCell(string value, int width) => value.Length >= width ? value + " " : value.PadRight(width);

    /// <summary>A grid line: its cells, without the spaces after the last value.</summary>
    private static string GridLine(IEnumerable<string> cells) => string.Concat(cells.Zip(GridWidths, GridCell)).TrimEnd();

    /// <summary>An ident read with its symbol in words (<see cref="IdentSymbol"/>): the ident for the grid, the symbol said
    /// after the row's colour.</summary>
    private static readonly Regex IdentWords = new(@"^(?<id>\S+) \((?<s>left turn|right turn|overfly)\)$", RegexOptions.Compiled);

    private static (string Ident, string? Symbol) IdentAndSymbol(string text) =>
        IdentWords.Match(text) is { Success: true } m ? (m.Groups["id"].Value, m.Groups["s"].Value) : (text, null);

    /// <summary>
    /// An F-PLN page (live, ACTIVE/F-PLN): each waypoint row is four boxes (ident, time, speed, altitude;
    /// <c>BaseFlightPlanButton</c>), the leg into it (airway, track, distance, FPA) drawn just above its row, and the
    /// DISCONTINUITY and END rows full width. One line per waypoint in the A380 window's grid (<see cref="GridWidths"/>:
    /// ident, airway, track, distance, speed, altitude, time, then a descent's FPA) under one column-header line, then the
    /// row's colour and what the grid cannot hold; only the rows above the destination bar, as a sighted pilot sees them
    /// (the draw goes on below it, hidden); the destination bar as one line.
    /// </summary>
    private static void ReadFlightPlan(MfdScreen screen, List<Cell> cells,
        HashSet<Cell> used, List<(float Top, float Left, MfdLine Line)> lines, IReadOnlyList<Overlay> overlays)
    {
        var boxes = screen.Elements.Where(e => e.Class == "BaseFlightPlanButton")
            .Select(e => (e.X, e.Y, e.W, e.H)).ToList();   // none while the plan is empty
        // The destination bar's top: its DEST and destination keys (live: y 816 and 825).
        float barTop = screen.Elements.Where(e => e.Y > 780 && e.Y < 900
                && e.Class is "BaseUIButton" or "BaseTexturedButton").Select(e => e.Y).DefaultIfEmpty(816).Min();

        // The column headers (live: FROM 25, TIME 262, TRK 605, DIST 722, FPA 741 at y 174; SPD ALT is a menu).
        var header = cells.Where(c => c.Colour == "white" && c.Y is > 160 and < 190 && !c.Text.Contains("  ")).ToList();
        string? Header(float x0, float x1) => header.FirstOrDefault(c => c.X >= x0 && c.X < x1)?.Text;
        string? from = Header(0, 100);
        string time = Header(200, 334) ?? "TIME";
        var spdAlt = (cells.FirstOrDefault(c => c.Y is > 160 and < 190 && c.Text.Contains("  "))?.Text ?? "SPD ALT")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string spd = spdAlt.ElementAtOrDefault(0) ?? "SPD", alt = spdAlt.ElementAtOrDefault(1) ?? "ALT";
        var legHeaders = header.Where(c => c.X >= 560).OrderBy(c => c.X).ToList();
        used.UnionWith(header);
        int headerIndex = header.Select(c => c.Index).DefaultIfEmpty(int.MaxValue).Min();

        // Hidden behind the destination bar: the list's texts (drawn after the scratchpad's message and before the
        // header) at or below the bar's top.
        int listStart = cells.Where(c => c.Index < headerIndex && boxes.Any(b => b.Y < barTop && c.X >= b.X && c.X <= b.X + b.W && c.Y >= b.Y && c.Y <= b.Y + b.H))
            .Select(c => c.Index).DefaultIfEmpty(headerIndex).Min();
        bool InList(Cell c) => c.Index >= listStart && c.Index < headerIndex;
        used.UnionWith(cells.Where(c => InList(c) && c.Y >= barTop));

        // A dash placeholder (no prediction yet) is a blank cell; a ditto mark and a constraint's star stay as drawn.
        static string Literal(Cell c) => c.Text.Contains('-') && c.Text.All(ch => ch is '-' or ':' or '.' or 'd') ? "" : c.Text;

        float prevBottom = header.Select(c => c.Y).DefaultIfEmpty(174).Max() + 10;   // the first row's leg starts under the header
        bool headerDone = false;
        var rows = boxes.Where(b => b.Y + b.H <= barTop && b.X < 40 && (b.W < 200 || b.W > 600)).OrderBy(b => b.Y).ToList();
        foreach (var b in rows)
        {
            var inBox = cells.Where(c => !used.Contains(c) && InList(c) && c.X >= b.X && c.X <= b.X + b.W && c.Y >= b.Y && c.Y <= b.Y + b.H).ToList();
            if (b.W > 600)
            {
                // DISCONTINUITY, END OF F-PLN: the marker without its dashes.
                used.UnionWith(inBox);
                if (inBox.Count > 0)
                    lines.Add((b.Y, 0, new MfdLine("text", $"{inBox[0].Text}, {inBox[0].Colour}", b.X + b.W / 2, b.Y + b.H / 2)));
                prevBottom = b.Y + b.H;
                continue;
            }
            var ident = inBox.OrderBy(c => c.X).FirstOrDefault();
            if (ident == null) { prevBottom = b.Y + b.H; continue; }
            used.Add(ident);
            var row = cells.Where(c => !used.Contains(c) && InList(c) && Math.Abs(c.Y - ident.Y) <= 6 && c.X >= 200 && c.X < 563).ToList();
            used.UnionWith(row);
            var leg = cells.Where(c => !used.Contains(c) && InList(c) && c.Y >= prevBottom && c.Y < b.Y && (c.X < 200 || c.X >= 560)).ToList();
            used.UnionWith(leg);
            // The row's colour: its values' most common (the TO waypoint's ident is white in a yellow plan).
            string colour = row.Concat(leg.Where(c => c.X >= 560)).Where(c => c.Colour != "grey").GroupBy(c => c.Colour)
                .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? ident.Colour;

            // The column-header line above the first waypoint, as the A380's: the A350 draws FROM over the first column only
            // while the top row is the FROM waypoint (the last sequenced; scrolled down, none).
            if (!headerDone)
            {
                headerDone = true;
                var headerLine = GridLine(new[] { from ?? "", "", "TRK", "NM", spd, alt, time });
                lines.Add((b.Y - 1, 0, new MfdLine("text", $"{headerLine}, {header.FirstOrDefault()?.Colour ?? "white"}", 150,
                    header.Select(c => c.Y).DefaultIfEmpty(174).Min())));
            }

            // A torn text in the row reads unreadable after its ident, never a grid pushed out of line by the word.
            if (ident.Text == Unreadable || row.Concat(leg).Any(c => c.Text == Unreadable))
            {
                string torn = (ident.Text == Unreadable ? "" : GridCell(IdentAndSymbol(ident.Text).Ident, GridWidths[0])) + Unreadable;
                lines.Add((b.Y, 0, new MfdLine("waypoint", $"{torn}, {colour}", b.X + b.W / 2, b.Y + b.H / 2)));
                prevBottom = b.Y + b.H;
                continue;
            }

            // What the grid cannot hold, said after the row's colour: the ident's symbol, and a cell drawn in another colour
            // than its row (a constraint's star in words: the Airbus FMS's magenta star met, amber missed; live, BI613's).
            var (identText, symbol) = IdentAndSymbol(ident.Text);
            var notes = new List<string>();
            if (symbol != null) notes.Add(symbol);
            if (ident.Colour != colour) notes.Add($"ident {ident.Colour}");
            string Cells(IEnumerable<Cell> inCell, string name)
            {
                var drawn = inCell.OrderBy(c => c.X).ToList();
                foreach (var c in drawn.Where(c => c.Colour != colour && c.Colour != "grey" && (c.Text == "*" || Literal(c).Length > 0)))
                    notes.Add(c.Text != "*" ? $"{name} {c.Colour}" : c.Colour switch
                    {
                        "magenta" => $"{name} constraint met",
                        "amber" => $"{name} constraint missed",
                        _ => $"{name} constraint {c.Colour}",
                    });
                var star = drawn.FirstOrDefault(c => c.Text == "*");
                return (star != null ? "*" : "") + string.Join(" ", drawn.Where(c => c != star).Select(Literal).Where(v => v.Length > 0));
            }

            // The leg into the row, drawn above it: the airway (white in any plan), then track, distance and a descent's flight
            // path angle by their headers; a signed decimal is the FPA (the ILS final's "-3.0", white), drawn beside its
            // distance, nearer the DIST header than the FPA one (live, OMDB 12L).
            string airway = leg.Where(c => c.X < 200).OrderBy(c => c.X).Select(Literal).FirstOrDefault() ?? "";
            var legValues = leg.Where(c => c.X >= 560).ToList();
            string? HeaderOf(Cell c) => FlightPathAngle.IsMatch(c.Text) ? "FPA"
                : legHeaders.OrderBy(h => Math.Abs(h.X - c.X)).FirstOrDefault()?.Text ?? (c.X < 680 ? "TRK" : "DIST");
            string track = Cells(legValues.Where(c => HeaderOf(c) == "TRK"), "TRK");
            string distance = Cells(legValues.Where(c => HeaderOf(c) is not ("TRK" or "FPA")), "NM");
            // A column whose value an open menu or pop-up covers is blank: a sighted pilot sees the menu there. Each column's
            // values are drawn at one x (live: TIME 262, SPD 357, ALT 443).
            string Column(float x0, float x1, float valueX, string name) => overlays.Any(o => o.Covers(valueX, ident.Y)) ? ""
                : Cells(row.Where(c => c.X >= x0 && c.X < x1), name);
            string speed = Column(334, 422, 357, spd), altitude = Column(422, 563, 443, alt), at = Column(200, 334, 262, time);
            var fpaCells = legValues.Where(c => HeaderOf(c) == "FPA").ToList();
            string fpa = Cells(fpaCells, "FPA");
            string grid = GridLine(new[] { identText, airway, track, distance, speed, altitude, at }) + (fpa.Length > 0 ? " FPA " + fpa : "");
            lines.Add((b.Y, 0, new MfdLine("waypoint", string.Join(", ", new[] { grid, colour }.Concat(notes)), b.X + b.W / 2, b.Y + b.H / 2)));
            prevBottom = b.Y + b.H;
        }

        // The destination bar: its key (the destination, which opens its arrival page), time, EFOB and distance.
        if (screen.Elements.FirstOrDefault(e => e.Class == "BaseUIButton" && e.X < 40 && e.Y >= barTop - 1 && e.Y < barTop + 40) is { } dest)
        {
            float dx = dest.X;
            var key = cells.FirstOrDefault(c => !used.Contains(c) && c.X >= dx && c.X <= dx + dest.W && c.Y >= dest.Y && c.Y <= dest.Y + dest.H + 4);
            var data = cells.Where(c => !used.Contains(c) && c != key && c.Y >= barTop && c.Y < barTop + 60 && c.X >= 200 && c.X < 560)
                .OrderBy(c => c.X).ToList();
            // (A bar holding nothing but grey has no figure to name: it reads as drawn, second review pass 2026-11-13.)
            var values = data.Where(c => c.Colour != "grey").ToList();
            if (key != null && values.Count > 0)
            {
                used.Add(key);
                used.UnionWith(data);
                string Unit(Cell v) => data.FirstOrDefault(u => u.Colour == "grey" && u.X > v.X && u.X - v.X < 40) is { } u ? " " + u.Text : "";
                var named = values.Select((v, i) => $"{(i switch { 0 => "time", 1 => "EFOB", 2 => "distance", _ => "value" })} {Word(v.Text)}{Unit(v)}");
                // (No destination yet draws dashes on its key: SEC1/F-PLN's, 2.0.0.)
                lines.Add((dest.Y, 0, new MfdLine("button", $"Destination {Word(key.Text)}: {string.Join(", ", named)}, {values.First().Colour}",
                    dx + dest.W / 2, dest.Y + dest.H / 2)));
            }
        }
    }

    /// <summary>A unit the MFD may draw in a colour of its own just right of its value (HOLD's LAST EXIT EFOB: "--.-"
    /// magenta, "T" cyan 8 px right).</summary>
    private static readonly Regex UnitWord = new(@"^(T|KG|LBS|NM|KT|FT|MN)$", RegexOptions.Compiled);

    /// <summary>A row's texts as tokens: each read as a word, a time drawn in parts joined ("--", grey ":", "--"), a
    /// grey unit, or a unit word just right of it, kept with the value left of it (its "d" a degree sign, its "dC" degrees
    /// Celsius: POSITION/REPORT's SAT read "-51 dC", live 2026-11-27).</summary>
    private static List<DrawnCell> Tokens(IReadOnlyList<DrawnCell> row)
    {
        var tokens = new List<DrawnCell>();
        foreach (var c in row.OrderBy(c => c.X))
        {
            var prev = tokens.LastOrDefault();
            // (An empty value drawn white keeps its unit too: SEC1/WHAT IF's "---.-" and its grey "T", 2.0.0.)
            if (prev != null && prev.Colour != "grey" && (prev.Colour != "white" || prev.Text == "none")
                && (c.Colour == "grey" && c.X - prev.X <= 60 || UnitWord.IsMatch(c.Text) && c.X - prev.X <= 20))
                tokens[^1] = prev with { Text = prev.Text + (c.Text == "d" ? "°" : DegreeUnit.IsMatch(c.Text) ? " " + Word(c.Text) : " " + c.Text) };
            else
                tokens.Add(c with { Text = Word(c.Text) });
        }
        return tokens;
    }

    /// <summary>A text row as spoken: a row of white labels and values reads "LABEL: value, value; LABEL: value, colour"
    /// (a label with values both sides, RAD NAV's CLASS, takes both); any other row by its colour runs.</summary>
    private static string Row(IReadOnlyList<DrawnCell> row)
    {
        var tokens = Tokens(row);
        var values = tokens.Where(t => t.Colour is not ("white" or "grey" or "black")).ToList();
        // Values with no label, a column apart, are two values: SURV STATUS & SWITCHING's TURB 1 in the SYS 1 box and TURB 2 in
        // the SYS 2 box, 383 px apart, read "TURB 1 TURB 2" as one (2.0.0). Empty ones too: SEC1/WHAT IF's time and fuel, white
        // dashes 161 px apart, read "none none T".
        var apart = tokens.Where(t => t.Colour != "grey").ToList();
        if (apart.Count > 1 && apart.All(v => v.Colour == apart[0].Colour) && (apart[0].Colour != "white" || apart.All(v => v.Text.Split(' ')[0] == "none"))
            && apart.Zip(apart.Skip(1)).All(p => p.Second.X - p.First.X >= ColumnApartPixels))
            return $"{string.Join(", ", apart.Select(v => v.Text))}, {apart[0].Colour}";
        // White dashes are an empty value, never a label: PERF's OPT and REC MAX, white "---" beside their white names, read
        // "OPT none REC MAX none" as one text (2.0.0).
        static bool EmptyValue(DrawnCell t) => t.Colour == "white" && t.Text.Split(' ')[0] == "none";
        if (!tokens.Any(t => t.Colour == "white" && !EmptyValue(t)) || (values.Count == 0 && !tokens.Any(EmptyValue)))
            return A350DrawLayout.Speak(tokens);
        string colour = values.Count == 0 ? "white" : values.GroupBy(v => v.Colour).OrderByDescending(g => g.Count()).First().Key;
        string Value(DrawnCell v) => v.Text + (v.Colour != colour && !EmptyValue(v) ? $" ({v.Colour})" : "");
        var segments = new List<(string? Label, List<string> Values)>();
        // A slash right of a value is no label: it joins that value and the next (POSITION/REPORT's T.WIND, "224°", "/",
        // "080 KT", read "T.WIND: 224°; /: 080 KT" live 2026-11-27), as the WIND page's own "none° / none KT" reads; drawn green
        // too (PERF CLB's CLB SPD LIM, "250 KT", "/", "10000 FT", 2.0.0).
        bool joins = false;
        foreach (var t in tokens)
        {
            if (t.Text == "/" && t.Colour is not ("grey" or "black") && segments.Count > 0 && segments[^1].Values.Count > 0)
                joins = true;
            else if (t.Colour == "white" && !EmptyValue(t))
            {
                segments.Add((t.Text, new List<string>()));
                joins = false;
            }
            else if (t.Colour != "grey" && t.Colour != "black")
            {
                if (segments.Count == 0) segments.Add((null, new List<string>()));
                if (joins) segments[^1].Values[^1] += " / " + Value(t);
                else segments[^1].Values.Add(Value(t));
                joins = false;
            }
        }
        if (segments.Count > 1 && segments[0].Label == null)
        {
            segments[1].Values.InsertRange(0, segments[0].Values);   // values left of a centre label are its too
            segments.RemoveAt(0);
        }
        string Segment((string? Label, List<string> Values) g) => g.Label == null ? string.Join(", ", g.Values)
            : g.Values.Count == 0 ? g.Label
            : $"{(g.Label.EndsWith(':') ? g.Label : g.Label + ":")} {string.Join(", ", g.Values)}";
        return $"{string.Join("; ", segments.Select(Segment))}, {colour}";
    }

    /// <summary>A row of a table under white headings, or null: its values pair with the headings (in order when the
    /// counts match, else with the nearest heading; LENGTH's value ends nearer CRS than LENGTH); a white row label and
    /// any values left of the first heading name the row (FUEL&amp;LOAD's "DEST OMDB"); a single heading takes all.</summary>
    private static string? TableRow(IReadOnlyList<DrawnCell> headers, IReadOnlyList<DrawnCell> row)
    {
        var hs = headers.OrderBy(c => c.X).ToList();
        var tokens = Tokens(row);
        // Values past the last heading's reach, under no heading, follow a row that has one value a heading (PERF CRZ's managed
        // row: its time and distance at x 585 and 708, beyond MODE, MACH and SPD, 2.0.0): said last, as drawn, with no name.
        var beyond = hs.Count > 1 ? tokens.Where(t => t.X > hs[^1].X + 160 && t.Colour is not ("grey" or "black")).ToList() : new List<DrawnCell>();
        if (beyond.Count > 0 && beyond.Count < tokens.Count) tokens = tokens.Except(beyond).ToList();
        else beyond.Clear();
        // A white value is a placeholder: an empty one drawn as dashes, or NONE (SEC DEPARTURE's EOSID, live 2026-10-28);
        // any other white text is a label or another row of headings.
        static bool Placeholder(DrawnCell t) => t.Text is "none" or "NONE" or "AT DEST" || t.Text.StartsWith("none ", StringComparison.Ordinal);
        int start = tokens.Count > 0 && tokens[0].Colour == "white" && !Placeholder(tokens[0]) && hs.Count > 1 ? 1 : 0;
        if (tokens.Skip(start).Any(t => t.Colour == "white" && !Placeholder(t))) return null;
        float first = hs[0].X - 40;
        // One value a heading and no row label: the leftmost is the first heading's, however far left it starts (POSITION/GNSS's
        // GNSS 1 position starts 88 px left of its heading, 2.0.0, and read as the row's name; PERF's SELECTED under MODE).
        // (Further left it names the row: POSITION/TIME's LFBO, 190 px left of the UTC DIFF heading over the boxes beside it.)
        bool onePerHeading = start == 0 && hs.Count > 1 && tokens.Count(t => t.Colour is not ("grey" or "black")) == hs.Count
            && tokens.Count > 0 && tokens[0].X >= hs[0].X - FirstValueLeftOfHeading;
        if (beyond.Count > 0 && !onePerHeading) return null;
        if (beyond.Any(b => b.Colour != tokens[0].Colour)) return null;
        string after = beyond.Count == 0 ? "" : ", " + string.Join(", ", beyond.Select(b => b.Text));
        var label = tokens.Take(start).Concat(tokens.Skip(start).Where(t => t.X < first && hs.Count > 1 && !onePerHeading)).ToList();
        var vals = tokens.Where(t => !label.Contains(t) && t.Colour is not ("grey" or "black")).ToList();
        if (vals.Count == 0) return null;
        float x0 = hs.Count == 1 ? hs[0].X - 150 : onePerHeading ? hs[0].X - FirstValueLeftOfHeading : first, x1 = hs.Count == 1 ? hs[0].X + 150 : hs[^1].X + 160;
        if (vals.Any(v => v.X < x0 || v.X > x1)) return null;
        string colour = vals.GroupBy(v => v.Colour).OrderByDescending(g => g.Count()).First().Key;
        string Value(DrawnCell v) => v.Text + (v.Colour != colour && v.Colour != "grey" ? $" ({v.Colour})" : "");
        // Values not one per heading: each heading reads every token nearest it, its grey units too (WIND's "FL", the
        // altitude, then "none° / none KT", live 2026-10-28).
        DrawnCell Nearest(DrawnCell t) => hs.OrderBy(h => Math.Abs(h.X - t.X)).First();
        // One value for all its headings, a slash between the parts: a stored waypoint's "08°22.7N/077°08.9E" under LAT and LONG.
        if (hs.Count > 1 && vals.Count == 1 && vals[0].Text.Split('/') is var parts && parts.Length == hs.Count)
            return (label.Count == 0 ? "" : $"{string.Join(" ", label.Select(l => l.Text))}: ") + string.Join(", ", hs.Select((h, i) => $"{h.Text} {parts[i].Trim()}")) + $", {colour}";
        string body = hs.Count == 1
            ? $"{hs[0].Text}: {string.Join(", ", vals.Select(Value))}"
            : string.Join(", ", vals.Count == hs.Count
                ? hs.Select((h, i) => $"{h.Text} {Value(vals[i])}")
                : hs.Select(h => (h, Cells: tokens.Where(t => !label.Contains(t) && Nearest(t) == h).ToList()))
                    .Where(p => p.Cells.Any(vals.Contains))
                    .Select(p => $"{p.h.Text} {string.Join(" ", p.Cells.Select(Value))}"));
        body += after;
        return label.Count == 0 ? $"{body}, {colour}" : $"{string.Join(" ", label.Select(l => l.Text))}: {body}, {colour}";
    }

    /// <summary>Texts in reading order: by line (within 8 px of a line's top text: a value sits a few px below its unit),
    /// then left to right.</summary>
    private static List<Cell> InReadingOrder(IEnumerable<Cell> cells)
    {
        var result = new List<Cell>();
        foreach (var line in cells.OrderBy(c => c.Y).Aggregate(new List<List<Cell>>(), (ls, c) =>
                 {
                     if (ls.Count == 0 || c.Y - ls[^1][0].Y > 8) ls.Add(new List<Cell>());
                     ls[^1].Add(c);
                     return ls;
                 }))
            result.AddRange(line.OrderBy(c => c.X));
        return result;
    }

    private static readonly Regex TimePart = new(@"^[0-9-]{1,2}$", RegexOptions.Compiled);

    /// <summary>A time drawn as "--", a grey ":" and "--" (FUEL&amp;LOAD, live) as one text.</summary>
    private static List<Cell> JoinTimes(List<Cell> cells)
    {
        var colons = cells.Where(c => c.Text == ":" && c.Colour == "grey").ToList();
        foreach (var colon in colons)
        {
            var a = cells.Where(c => TimePart.IsMatch(c.Text) && Math.Abs(c.Y - colon.Y) <= 4 && c.X < colon.X && colon.X - c.X <= 14)
                .OrderByDescending(c => c.X).FirstOrDefault();
            var b = cells.Where(c => TimePart.IsMatch(c.Text) && Math.Abs(c.Y - colon.Y) <= 4 && c.X > colon.X && c.X - colon.X <= 14)
                .OrderBy(c => c.X).FirstOrDefault();
            if (a == null || b == null) continue;
            cells.Remove(colon);
            cells.Remove(b);
            cells[cells.IndexOf(a)] = a with { Text = a.Text + ":" + b.Text };
        }
        return cells;
    }

    private static bool IsField(Ui e) => e.Class != "NotepadTextbox" && e.W > 0 && e.H > 0
        && (e.Class.EndsWith("TextBox", StringComparison.Ordinal) || e.Class.EndsWith("Textbox", StringComparison.Ordinal));

    /// <summary>A drawn token as said: amber boxes ("oooo") are a required entry, dashes nothing yet (a position's "--d--.-" too), "dC" degrees
    /// Celsius, a checklist's line to fill ("____") blank. Dot leaders are colons already (<see cref="A350Ewd"/>).</summary>
    private static string Word(string token) =>
        token.Length > 0 && token.Contains('o') && token.All(ch => ch is 'o' or '.') ? "required"
        : token.Length > 0 && token.Contains('-') && token.All(ch => ch is '-' or ':' or '.' or 'd') ? "none"
        : DegreeUnit.IsMatch(token) ? "°" + char.ToUpperInvariant(token[1]) : Blank.Replace(token, "blank");

    /// <summary>The font's degree sign before a unit letter: "dC" degrees Celsius, "dT" or "dt" degrees true (POSITION/IRS's T.TRK,
    /// GNSS's TRK; its lowercase letters are small capitals), "dE" a variation east (2.0.0).</summary>
    private static readonly Regex DegreeUnit = new(@"^d[CTEWct]$", RegexOptions.Compiled);

    /// <summary>A field's tokens as said; a lone "d" is the degree sign of the number before it ("F040 d").</summary>
    private static string Words(IEnumerable<string> tokens)
    {
        var words = new List<string>();
        foreach (var t in tokens)
        {
            if (t == "d" && words.Count > 0) words[^1] += "°";
            else words.Add(Word(t));
        }
        return string.Join(" ", words);
    }

    private static readonly Regex Blank = new(@"_{3,}", RegexOptions.Compiled);

}
