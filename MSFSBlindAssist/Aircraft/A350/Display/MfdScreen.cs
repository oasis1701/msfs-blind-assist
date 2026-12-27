using System.Text.Encodings.Web;
using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>An element's state, as the filler reads it from fills and strokes. Each flag is read only for the classes its
/// comment names. Composition decides everything else, including what is hidden and what is open, from the order
/// contract and rectangles.</summary>
[Flags]
public enum MfdElementState
{
    None = 0,

    /// <summary>On the screen at all. Cleared only on a UIRectangleCheckbox whose fill is not drawn; set on every other
    /// element. It does not mean "uncovered": what an open pop-up or list hides is composition's to decide. Composition
    /// reads it on a UIRectangleCheckbox only, so it cannot hide any other element: leave out of Elements an element the
    /// page does not lay out.</summary>
    Shown = 1,

    /// <summary>For a BaseUITextBox, a DropdownTextBox or any other class ending in "TextBox" or "Textbox" except
    /// NotepadTextbox: its frame is stroked. True when no fills or strokes were recorded.
    /// For a BaseTexturedButton: it is filled (its icon named by <see cref="Stroked"/>, <see cref="Marked"/> and
    /// <see cref="BesideTrack"/>). False when no fills or
    /// strokes were recorded.
    /// Set true and never read for any other class, NotepadTextbox included.</summary>
    Enabled = 2,

    /// <summary>A BaseUICheckbox: filled inside. A UIRectangleCheckbox: crossed by a cyan stroke.</summary>
    Checked = 4,

    /// <summary>A WidgetSwitcherTab: filled black, which marks the tab the page is on. A BaseUIButton: filled lighter, the key of what the
    /// page shows (POSITION/IRS's IRS 1 to 3). A SurvStatusBox: its frame green, the system in use.</summary>
    Selected = 8,

    /// <summary>The notepad is open: set on the NotepadBar only, and the notepad counts as open only while a NotepadBar
    /// carrying it is in Elements (a bar with Open clear is a closed notepad). Whether a pop-up, a menu or an item is
    /// open is composition's test on the order contract (see "When composition counts a pop-up or an item open" on
    /// <see cref="MfdScreen"/>), so this flag stays clear on every other element.</summary>
    Open = 16,

    /// <summary>The DropdownButtonUI row under the KCCU's cyan box. The rows are the side's DropdownButtonUI elements
    /// with W and H > 0, one per (X, Y) keeping the first copy, ordered by Y; the flag goes on the boxed row's first
    /// copy.</summary>
    Highlighted = 32,

    /// <summary>A BaseTexturedButton with a stroke drawn inside its rectangle: its icon is a line drawing (the REQUEST page's
    /// delete key, an X).</summary>
    Stroked = 64,

    /// <summary>A BaseTexturedButton whose icon is one small filled mark (a fill inside it no more than half its width and half its
    /// height, its own background aside) and no stroke: a scroll key's arrow.</summary>
    Marked = 128,

    /// <summary>A BaseTexturedButton with a drawn scroll track beside it: a thin bar fill (at most 8 px wide, at least 40 px
    /// tall) standing within 12 px of its left or right edge and overlapping it top to bottom.</summary>
    BesideTrack = 256,

    /// <summary>A BaseTexturedButton whose icon is two such marks one over the other, touching: a double arrow up or down.</summary>
    MarksStacked = 512,

    /// <summary>A BaseTexturedButton whose icon is two such marks side by side, touching: a double arrow left or right.</summary>
    MarksAcross = 1024,

    /// <summary>A BaseTexturedButton whose marks are drawn dark (red under 0.6): nothing further that way.</summary>
    MarksDim = 2048,
}

/// <summary>A text as laid out, in draw order (see the order contract on <see cref="MfdScreen"/>).</summary>
/// <param name="Text">Exactly as drawn, blank, torn or repeated; composition does all normalization.</param>
/// <param name="X">Side-local position.</param>
/// <param name="Y">Side-local position.</param>
/// <param name="Colour">The text's own fill color; black stays black. Composition names it by the nearest of the
/// display's colors; a null Colour reads as "?" in the line ("INIT button, ?"), so give every text its color.</param>
/// <param name="Owner">The index into Elements of the side's last element laid out at or before this text;
/// PageOwn (-1) when it comes before every element; FromShape (-2) for a text made from a shape (the green dot),
/// which comes after every other text. It never decreases along Texts apart from FromShape texts.</param>
/// <param name="Background">The fill a black text is drawn on. Null when there is none, and on every text that is not
/// black. Composition reads it only on a text whose Colour is nearest black: such a text reads in its box's color (an
/// FMS message on white or amber, TMPY on yellow), and one with no Background reads "black", which the MFD window takes
/// for a message caught without its box, no read. A black text in the title bar's band (y 108 to 150) on a
/// Background nearest grey is the page's title: give the title its Background (with none in that band, the leftmost
/// black text there is taken for the title and the others read black).</param>
public sealed record MfdScreenText(string Text, float X, float Y, A350Rgba? Colour, int Owner, A350Rgba? Background)
{
    /// <summary>The owner of a text that comes before every element.</summary>
    public const int PageOwn = -1;

    /// <summary>
    /// The owner of a text made from a shape rather than drawn as text; such texts come last. Today the one such text is
    /// the green dot speed's mark on PERF T.O, which the display draws as a small green circle, a stroke and not a fill,
    /// with no text: its words are <see cref="GreenDot"/>, white, at the circle's left edge and its bottom.
    /// Composition takes such a text as given, with none of the clean-up it does on drawn texts (so give it its words as
    /// they are to be read). No control holds it, as if laid out before every element, and no open dialog or drop-down
    /// item hides it; an open revision pop-up's column and the open notepad's bar do. Otherwise it reads as any text
    /// does: on a row of its own, or as a label beside a field.
    /// </summary>
    public const int FromShape = -2;

    /// <summary>The words of the green dot speed's mark, a text made from a shape (<see cref="FromShape"/>).</summary>
    public const string GreenDot = "Green dot";

    /// <summary>Drawn outside the clip in force: not on the screen. A list scrolled past its
    /// window draws its further rows this way (DATA/ROUTE's stored route below 57N030W, 2.0.0); composition reads none of them.</summary>
    public bool Clipped { get; init; }
}

/// <summary>A UI element as laid out, in draw order (see the order contract on <see cref="MfdScreen"/>).</summary>
/// <param name="Kind">One of: button, textbox, dropdown, checkbox, tab, menu, menuitem, list, row, popup, label, other.
/// Composition does not read it: it decides by Class alone.</param>
/// <param name="Class">The MFD's UI class name, or NotepadBar for the one element the filler makes up. An element of a
/// class composition has no rule for reads as a button when it holds a text (a class ending in TextBox or Textbox reads
/// as a field, one ending in BoxItem as a selector's option).</param>
/// <param name="X">The element's side-local position.</param>
/// <param name="Y">The element's side-local position.</param>
/// <param name="W">The element's rectangle. It may be 0 by 0: zero-size elements are kept. A zero-size element is never
/// read as a control of its own, but it still counts for every text's Owner.</param>
/// <param name="H">The element's rectangle. It may be 0 by 0.</param>
/// <param name="State">The element's state flags.</param>
/// <param name="Scroll">On every DropdownButtonUI row of the side: the list's first row shown, a whole number of rows
/// held in a float. 0 on any other element. Composition reads Scroll and Total from the top row's first copy only (the
/// rows as <see cref="MfdElementState.Highlighted"/> orders them), so set them alike on every row.</param>
/// <param name="Total">On every DropdownButtonUI row of the side: how many rows the list holds. 0 on any other
/// element. With no scrollbar it is the number of rows shown, never 0: with 0 the list reads as already at its end,
/// and the MFD window says "End of list" on PageDown.</param>
public sealed record MfdScreenElement(string Kind, string Class, float X, float Y, float W, float H, MfdElementState State,
    float Scroll, int Total);

/// <summary>
/// One side's MFD as a plain screen model.
///
/// The order contract. Texts and Elements are in draw order: the order in which the MFD's own drawing lays the page
/// out. Texts are not grouped by element. A text's Owner is the side's last element laid out at or before it; that is
/// a position, never a statement of meaning. Whoever fills the model keeps these eight orders, because composition
/// depends on them:
///
///  1. A pop-up's contents come right after it. A revision pop-up's own controls and texts follow it. The page frame
///     (NewDestPopup, MessageListButton, DropdownMenuContainer, MainHeaderUIButton) follows them. Without a frame
///     element after it, the pop-up's range runs to the end of the list.
///  2. A pop-up or open item shows what comes after it, and hides what came before. What comes after a PopupDialog,
///     EULADialog, DropdownButtonUI or FlightplanButtonActionButton and lies inside it is its own; what came before
///     and lies under it is hidden. The same holds for the notepad's box.
///  3. The F-PLN list's texts come before its column headers.
///  4. The scratchpad's message comes before its box: the scratchpad holds every text in its rectangle, whatever its
///     place.
///  5. A key's light is the first text after the key, inside it, blank texts included.
///  6. Of two copies of a text at one place, the later one stands. Of two copies of an element, the first.
///  7. A control holds only texts laid out after it, and a later control (not a field) laid out before the text takes
///     it over.
///  8. Ties go by order. Where position does not decide, list order does.
///
/// Three invariants hold for every screen:
///
///  - Owner never decreases along Texts, except that FromShape texts come last.
///  - Elements holds every element the page lays out on the side, with zero-size ones and repeats included, and no
///    other: no flag marks an element hidden.
///  - Texts holds every text of the side, with blank, torn, repeated and covered ones included.
///
/// When composition counts a pop-up or an item open. Nothing in the model says it; the order and the rectangles do.
/// "After" an element means a text whose Owner is that element's index or a later one; blank texts do not count.
///
///  - A PopupDialog or EULADialog with a rectangle is open when the first text after it lies inside its rectangle.
///  - A DropdownButtonUI or FlightplanButtonActionButton with a rectangle is open when any text after it lies inside
///    its rectangle.
///  - A revision pop-up (NextWaypointPopup, NewDestPopup), on a side with a UIFlightplanRevisionsMenu that has a
///    rectangle, is open when any text with a Y of 150 or more is laid out between it and the next page frame element
///    after it (NewDestPopup, MessageListButton, DropdownMenuContainer, MainHeaderUIButton), or the end of Texts with
///    none.
///  - The notepad is open while a NotepadBar carrying Open is in Elements.
///
/// So for anything closed, keep the element and lay out none of its own texts after it: a closed dialog whose words
/// are laid out after it reads open, and hides the page under it.
///
/// What composition does not read: Kind, Side and PageClass, and Shown on any class but UIRectangleCheckbox. It
/// decides by Class, the order and the rectangles.
/// </summary>
/// <param name="Side">0 for the captain's MFD, 1 for the first officer's. Every position is side-local. Composition
/// does not read it.</param>
/// <param name="PageClass">The page's class name when the filler knows it; empty otherwise. Composition does not
/// read it.</param>
/// <param name="BodyDescribed">True when the page's body has been read. False means only the common frame was read and
/// the page's body has no description yet.</param>
/// <param name="Texts">Every text of the side, in draw order (the order contract).</param>
/// <param name="Elements">Every element the page lays out on the side, in draw order (the order contract): an element
/// the page does not lay out is left out, as nothing else can hide it. The made-up NotepadBar comes last.</param>
public sealed record MfdScreen(int Side, string PageClass, bool BodyDescribed, IReadOnlyList<MfdScreenText> Texts,
    IReadOnlyList<MfdScreenElement> Elements);

/// <summary>
/// The screen's contract as one check: what a screen must keep to compose correctly, as far as the screen alone can show
/// it. A filler's tests can call it on every screen they build; <see cref="MfdScreenJson.Read"/> refuses a screen it
/// refuses. It checks that nothing is null; Side is 0 or 1; every Kind is one of the twelve; every position, size and
/// Scroll is a finite number; no Scroll or Total is negative; every Owner is PageOwn, FromShape or the index of an
/// element; Owner never decreases along Texts and every FromShape text comes after every other text; a NotepadBar is
/// the last element; only a NotepadBar carries Open; Scroll and Total are 0 on every element that is not a
/// DropdownButtonUI, and every DropdownButtonUI of a list carries the same Scroll, a whole number, and the same Total, which
/// is never fewer than the rows shown; at most one element of a list is Highlighted, and it is a row's first copy.
/// What it cannot check is which texts belong where: that a pop-up's own texts follow it, that a closed one has none
/// after it, that a key's light is the first text after the key. Those orders are the filler's to keep (see the order
/// contract on <see cref="MfdScreen"/>).
/// </summary>
public static class MfdScreenContract
{
    /// <summary>The twelve element kinds.</summary>
    internal static readonly string[] Kinds =
    {
        "button", "textbox", "dropdown", "checkbox", "tab", "menu", "menuitem", "list", "row", "popup", "label", "other",
    };

    /// <summary>The first rule the screen breaks, as a sentence, or null when it keeps the contract.</summary>
    public static string? FirstViolation(MfdScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        if (screen.Texts is null) return "The screen has no Texts list.";
        if (screen.Elements is null) return "The screen has no Elements list.";
        if (screen.PageClass is null) return "The screen has no page class; it is empty when unknown.";
        if (screen.Side is not (0 or 1)) return $"The screen's side is {screen.Side}; it is 0 or 1.";
        var texts = screen.Texts;
        var elements = screen.Elements;

        for (int i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            if (e is null) return $"Element {i} is null.";
            if (e.Class is null) return $"Element {i} has no class.";
            if (e.Kind is null || Array.IndexOf(Kinds, e.Kind) < 0) return $"Element {i} ({e.Class}) has the kind \"{e.Kind}\", not one of the twelve.";
            if (!float.IsFinite(e.X) || !float.IsFinite(e.Y) || !float.IsFinite(e.W) || !float.IsFinite(e.H) || !float.IsFinite(e.Scroll))
                return $"Element {i} ({e.Class}) has a position, size or Scroll that is not a finite number.";
            if (e.Scroll < 0 || e.Total < 0) return $"Element {i} ({e.Class}) has a negative Scroll or Total.";
        }
        for (int i = 0; i < texts.Count; i++)
        {
            var t = texts[i];
            if (t is null) return $"Text {i} is null.";
            if (t.Text is null) return $"Text {i} has no text; a blank text is empty.";
            if (!float.IsFinite(t.X) || !float.IsFinite(t.Y)) return $"Text {i} has a position that is not a finite number.";
            if (t.Owner < MfdScreenText.FromShape || t.Owner >= elements.Count)
                return $"Text {i} has the owner {t.Owner}: an owner is PageOwn, FromShape or the index of one of the {elements.Count} elements.";
        }

        int last = MfdScreenText.PageOwn;
        bool shapeSeen = false;
        for (int i = 0; i < texts.Count; i++)
        {
            int owner = texts[i].Owner;
            if (owner == MfdScreenText.FromShape) { shapeSeen = true; continue; }
            if (shapeSeen) return $"Text {i} comes after a text made from a shape; those come after every other text.";
            if (owner < last) return $"Text {i} has the owner {owner} after a text of owner {last}: Owner never decreases along Texts.";
            last = owner;
        }

        for (int i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            if (e.Class == A350MfdPage.NotepadBar && i != elements.Count - 1)
                return $"The NotepadBar is element {i} of {elements.Count}; it is the last element.";
            if (e.State.HasFlag(MfdElementState.Open) && e.Class != A350MfdPage.NotepadBar)
                return $"Element {i} ({e.Class}) carries Open; only the NotepadBar does.";
            if (e.Class != A350MfdPage.ListRow && (e.Scroll != 0 || e.Total != 0))
                return $"Element {i} ({e.Class}) has Scroll {e.Scroll} and Total {e.Total}; both are 0 on an element that is not a {A350MfdPage.ListRow}.";
        }

        var allRows = Enumerable.Range(0, elements.Count).Where(i => elements[i].Class == A350MfdPage.ListRow).ToList();
        var lists = A350MfdPage.Lists(elements);
        // (With two lists open each agrees within itself; a row of neither, without a rectangle, is no list's.)
        foreach (var listRows in lists.Count <= 1 ? new List<List<int>> { allRows }
                     : lists.Select(l => allRows.Where(i => A350MfdPage.SameList(elements[i], elements[l[0]])).ToList()).ToList())
        {
            if (listRows.Count == 0) continue;
            var first = elements[listRows[0]];
            foreach (int i in listRows)
                if (elements[i].Scroll != first.Scroll || elements[i].Total != first.Total)
                    return $"Element {i} has Scroll {elements[i].Scroll} and Total {elements[i].Total} where element {listRows[0]} has {first.Scroll} and {first.Total}: every {A350MfdPage.ListRow} carries the same Scroll and Total.";
            if (first.Scroll != MathF.Floor(first.Scroll))
                return $"The list's Scroll is {first.Scroll}; it is a whole number of rows.";
            int shown = A350MfdPage.ListRows(elements).Count(listRows.Contains);
            if (shown > 0 && first.Total < shown)
                return $"The list's Total is {first.Total} with {shown} rows shown; it is never fewer than the rows shown.";
        }

        var highlighted = Enumerable.Range(0, elements.Count).Where(i => elements[i].State.HasFlag(MfdElementState.Highlighted)).ToList();
        foreach (int i in highlighted)
            if (!A350MfdPage.ListRows(elements).Contains(i))
                return $"Element {i} ({elements[i].Class}) is Highlighted, and it is not a list row's first copy with a rectangle.";
        if (highlighted.Count > 1 && highlighted.DistinctBy(i => lists.FindIndex(l => l.Contains(i))).Count() < highlighted.Count)
            return $"Elements {string.Join(", ", highlighted)} are Highlighted; at most one element of a list is.";
        return null;
    }
}

/// <summary>
/// Writes a screen as indented JSON and reads it back. Both lists keep their order; every member is written; numbers
/// use the invariant culture whatever the PC's; writing is deterministic. A color is written as an object with the
/// members R, G, B and A (the shape a recorded color already has) and is left out when null; a text's Clipped is written
/// only when true ("clipped"), and a text without it reads as on the screen. Reading refuses a Kind
/// outside the twelve, an unknown state name, an Owner below -2 or past the last element, a missing required member,
/// a member it does not know (naming it: a misspelled "color" is no color), a number no float holds (1e999), and a
/// screen that breaks the contract (<see cref="MfdScreenContract.FirstViolation"/>, its sentence in the message).
/// </summary>
public static class MfdScreenJson
{
    private static readonly string[] Kinds = MfdScreenContract.Kinds;

    private static readonly string[] ScreenMembers = { "side", "pageClass", "bodyDescribed", "texts", "elements" };

    private static readonly string[] TextMembers = { "text", "x", "y", "colour", "owner", "background", "clipped" };

    private static readonly string[] ElementMembers = { "kind", "class", "x", "y", "w", "h", "state", "scroll", "total" };

    private static readonly string[] ColourMembers = { "R", "G", "B", "A" };

    private static readonly (string Name, MfdElementState Flag)[] Flags =
    {
        ("shown", MfdElementState.Shown), ("enabled", MfdElementState.Enabled), ("checked", MfdElementState.Checked),
        ("selected", MfdElementState.Selected), ("open", MfdElementState.Open), ("highlighted", MfdElementState.Highlighted),
        ("stroked", MfdElementState.Stroked), ("marked", MfdElementState.Marked), ("besideTrack", MfdElementState.BesideTrack),
        ("marksStacked", MfdElementState.MarksStacked), ("marksAcross", MfdElementState.MarksAcross), ("marksDim", MfdElementState.MarksDim),
    };

    public static string Write(MfdScreen s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var options = new JsonWriterOptions
        {
            Indented = true,
            IndentSize = 2,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, options))
        {
            w.WriteStartObject();
            w.WriteNumber("side", s.Side);
            w.WriteString("pageClass", s.PageClass);
            w.WriteBoolean("bodyDescribed", s.BodyDescribed);
            w.WriteStartArray("texts");
            foreach (var t in s.Texts)
            {
                w.WriteStartObject();
                w.WriteString("text", t.Text);
                w.WriteNumber("x", t.X);
                w.WriteNumber("y", t.Y);
                WriteColour(w, "colour", t.Colour);
                w.WriteNumber("owner", t.Owner);
                WriteColour(w, "background", t.Background);
                if (t.Clipped) w.WriteBoolean("clipped", true);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("elements");
            foreach (var e in s.Elements)
            {
                w.WriteStartObject();
                w.WriteString("kind", e.Kind);
                w.WriteString("class", e.Class);
                w.WriteNumber("x", e.X);
                w.WriteNumber("y", e.Y);
                w.WriteNumber("w", e.W);
                w.WriteNumber("h", e.H);
                w.WriteStartArray("state");
                foreach (var (name, flag) in Flags)
                    if (e.State.HasFlag(flag)) w.WriteStringValue(name);
                w.WriteEndArray();
                w.WriteNumber("scroll", e.Scroll);
                w.WriteNumber("total", e.Total);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    public static MfdScreen Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException ex) { throw new FormatException("The screen is not valid JSON: " + ex.Message, ex); }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new FormatException("The screen is not a JSON object.");
            int side = Int(root, "side", "screen");
            string pageClass = Str(root, "pageClass", "screen");
            bool described = Bool(root, "bodyDescribed", "screen");
            var textItems = Arr(root, "texts", "screen");
            var elementItems = Arr(root, "elements", "screen");

            var elements = new List<MfdScreenElement>();
            foreach (var e in elementItems.EnumerateArray())
            {
                string where = $"element {elements.Count}";
                string kind = Str(e, "kind", where);
                if (Array.IndexOf(Kinds, kind) < 0) throw new FormatException($"The {where} has an unknown kind \"{kind}\".");
                var state = MfdElementState.None;
                foreach (var f in Arr(e, "state", where).EnumerateArray())
                {
                    string name = f.ValueKind == JsonValueKind.String ? f.GetString()! : f.ToString();
                    int at = Array.FindIndex(Flags, x => x.Name == name);
                    if (at < 0) throw new FormatException($"The {where} has an unknown state \"{name}\".");
                    state |= Flags[at].Flag;
                }
                elements.Add(new MfdScreenElement(kind, Str(e, "class", where), Float(e, "x", where), Float(e, "y", where),
                    Float(e, "w", where), Float(e, "h", where), state, Float(e, "scroll", where), Int(e, "total", where)));
                OnlyKnown(e, ElementMembers, where);
            }

            var texts = new List<MfdScreenText>();
            foreach (var t in textItems.EnumerateArray())
            {
                string where = $"text {texts.Count}";
                int owner = Int(t, "owner", where);
                if (owner < MfdScreenText.FromShape || owner >= elements.Count)
                    throw new FormatException($"The {where} has an owner {owner} outside the {elements.Count} elements.");
                texts.Add(new MfdScreenText(Str(t, "text", where), Float(t, "x", where), Float(t, "y", where),
                    Colour(t, "colour", where), owner, Colour(t, "background", where))
                    { Clipped = t.TryGetProperty("clipped", out _) && Bool(t, "clipped", where) });
                OnlyKnown(t, TextMembers, where);
            }
            OnlyKnown(root, ScreenMembers, "screen");
            var screen = new MfdScreen(side, pageClass, described, texts, elements);
            if (MfdScreenContract.FirstViolation(screen) is { } violation)
                throw new FormatException("The screen breaks its contract: " + violation);
            return screen;
        }
    }

    /// <summary>Refuses a member the format does not have, by name.</summary>
    private static void OnlyKnown(JsonElement o, string[] known, string where)
    {
        foreach (var p in o.EnumerateObject())
            if (Array.IndexOf(known, p.Name) < 0)
                throw new FormatException($"The {where} has an unknown member \"{p.Name}\".");
    }

    private static void WriteColour(Utf8JsonWriter w, string name, A350Rgba? c)
    {
        if (c is not A350Rgba v) return;
        w.WriteStartObject(name);
        w.WriteNumber("R", v.R);
        w.WriteNumber("G", v.G);
        w.WriteNumber("B", v.B);
        w.WriteNumber("A", v.A);
        w.WriteEndObject();
    }

    private static JsonElement Need(JsonElement o, string name, string where, JsonValueKind kind)
    {
        if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty(name, out var v))
            throw new FormatException($"The {where} has no \"{name}\".");
        if (v.ValueKind != kind) throw new FormatException($"The \"{name}\" of the {where} is not a {kind}.");
        return v;
    }

    private static string Str(JsonElement o, string name, string where) => Need(o, name, where, JsonValueKind.String).GetString()!;

    private static JsonElement Arr(JsonElement o, string name, string where) => Need(o, name, where, JsonValueKind.Array);

    private static bool Bool(JsonElement o, string name, string where)
    {
        if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty(name, out var v))
            throw new FormatException($"The {where} has no \"{name}\".");
        if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new FormatException($"The \"{name}\" of the {where} is not a boolean.");
        return v.GetBoolean();
    }

    private static float Float(JsonElement o, string name, string where)
    {
        if (!Number(o, name, where).TryGetSingle(out float f) || !float.IsFinite(f))
            throw new FormatException($"The \"{name}\" of the {where} is not a finite number a float holds.");
        return f;
    }

    private static int Int(JsonElement o, string name, string where)
    {
        var v = Number(o, name, where);
        if (!v.TryGetInt32(out int n)) throw new FormatException($"The \"{name}\" of the {where} is not a whole number.");
        return n;
    }

    private static JsonElement Number(JsonElement o, string name, string where) => Need(o, name, where, JsonValueKind.Number);

    private static A350Rgba? Colour(JsonElement o, string name, string where)
    {
        if (!o.TryGetProperty(name, out var c) || c.ValueKind == JsonValueKind.Null) return null;
        if (c.ValueKind != JsonValueKind.Object) throw new FormatException($"The \"{name}\" of the {where} is not a color object.");
        string inner = $"{name} of the {where}";
        var colour = new A350Rgba(Float(c, "R", inner), Float(c, "G", inner), Float(c, "B", inner), Float(c, "A", inner));
        OnlyKnown(c, ColourMembers, inner);
        return colour;
    }
}
