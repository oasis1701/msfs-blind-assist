using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The touchscreen window's row model and key map. Rows come from coherent-gtc-agent.js:
/// "Page: X", text rows, "[Label]" / "[Label] (disabled)" button rows in the agent's button
/// order, and one "Knob: kind|label" row per knob the label bar names (walked, never listed).
/// Pure, so the key map is testable without a form.
/// </summary>
public static class C680GtcRows
{
    public enum Kind { Title, Text, Button, Knob, Layer }

    /// <summary>
    /// One row; <see cref="Display"/> is what the list shows. A flight-plan leg with altitude and
    /// FPA/speed boxes is one row ending in "(menu)" (<see cref="HasMenu"/>): the context-menu key
    /// lists its boxes (C680-8).
    /// </summary>
    public sealed record GtcRow(Kind Kind, string Label, bool Enabled, int ButtonIndex, string Raw, string KnobKind = "", bool HasMenu = false)
    {
        public string Display { get; init; } = Raw;
    }

    private const string DisabledSuffix = " (disabled)";
    /// <summary>The token a row with a context menu ends in, as the list shows it.</summary>
    public const string MenuSuffix = " (menu)";

    public static IReadOnlyList<GtcRow> Parse(IReadOnlyList<string> rows)
    {
        var list = new List<GtcRow>();
        int button = 0;
        foreach (var raw in rows)
        {
            if (raw.StartsWith("Page: ", StringComparison.Ordinal))
                list.Add(new GtcRow(Kind.Title, raw.Substring(6), true, -1, raw));
            else if (raw.StartsWith("Layer: ", StringComparison.Ordinal))
                list.Add(new GtcRow(Kind.Layer, raw.Substring(7), true, -1, raw));
            else if (raw.StartsWith("Knob: ", StringComparison.Ordinal))
            {
                string body = raw.Substring(6); int bar = body.IndexOf('|');
                list.Add(new GtcRow(Kind.Knob, bar >= 0 ? body.Substring(bar + 1) : body, true, -1, raw, KnobKind: bar >= 0 ? body.Substring(0, bar) : ""));
            }
            else if (raw.StartsWith("[", StringComparison.Ordinal))
            {
                // "[label]", then " (disabled)", then " (menu)".
                bool menu = raw.EndsWith(MenuSuffix, StringComparison.Ordinal);
                string rest = menu ? raw.Substring(0, raw.Length - MenuSuffix.Length) : raw;
                bool disabled = rest.EndsWith(DisabledSuffix, StringComparison.Ordinal);
                string body = disabled ? rest.Substring(0, rest.Length - DisabledSuffix.Length) : rest;
                string label = body.Length >= 2 && body.EndsWith("]", StringComparison.Ordinal) ? body.Substring(1, body.Length - 2) : body;
                list.Add(new GtcRow(Kind.Button, label, !disabled, button++, raw, HasMenu: menu));
            }
            else list.Add(new GtcRow(Kind.Text, raw, true, -1, raw));
        }
        return list;
    }

    /// <summary>The agent's whole answer for a dark screen (its #Electricity state is "off").</summary>
    public const string ScreenOffRow = "Screen: off";

    /// <summary>True when the scrape says the screen has no power.</summary>
    public static bool IsScreenOff(IReadOnlyList<string> rows) => rows.Count == 1 && rows[0] == ScreenOffRow;

    /// <summary>Which popup is on top ("0" for none), so a popup that keeps the title still counts as new.</summary>
    public static string LayerOf(IReadOnlyList<GtcRow> rows) => rows.FirstOrDefault(r => r.Kind == Kind.Layer)?.Label ?? "";

    /// <summary>The first text row after the title (a confirmation's question, "Remove LARGA?"), or "".</summary>
    public static string FirstText(IReadOnlyList<GtcRow> rows) => rows.FirstOrDefault(r => r.Kind == Kind.Text && r.Raw != "Radio bar:" && r.Raw != "Bottom bar:")?.Label.Replace(" | ", ", ") ?? "";

    /// <summary>The page title, or an empty string when the scrape carried none.</summary>
    public static string TitleOf(IReadOnlyList<GtcRow> rows)
        => rows.FirstOrDefault(r => r.Kind == Kind.Title)?.Label ?? "";

    /// <summary>
    /// True on a keyboard (letters) or keypad (digits with Enter, or with BKSP — the PFD Minimums
    /// keypad has digits and BKSP but no Enter, measured 2026-09-10) page, where typed keys press
    /// on-screen keys.
    /// </summary>
    public static bool IsKeyboardPage(IReadOnlyList<GtcRow> rows)
    {
        var labels = ButtonLabels(rows);
        bool letters = labels.Contains("A") && labels.Contains("B") && labels.Contains("C");
        // 0 and 1, not 9: the Transponder keypad has only 0–7 (octal), and asking for 9 left typed
        // digits dead on it (measured 2026-12-03).
        bool digits = labels.Contains("0") && labels.Contains("1") && (labels.Contains("Enter") || labels.Contains("BKSP") || labels.Contains("Backspace"));
        return letters || digits;
    }

    /// <summary>
    /// A typed key → the on-screen key's label, only while a keyboard or keypad page is up. Backspace
    /// becomes whichever spelling the page carries ("Backspace" on the keyboard, "BKSP" on the
    /// Minimums keypad); with no page rows to consult it stays "Backspace".
    /// </summary>
    public static string? KeyToButtonLabel(Keys key, bool keyboardUp, IReadOnlyList<GtcRow>? rows = null)
    {
        if (!keyboardUp) return null;
        if ((key & (Keys.Control | Keys.Alt)) != 0) return null;
        var k = key & Keys.KeyCode;
        if (k >= Keys.A && k <= Keys.Z) return ((char)('A' + (k - Keys.A))).ToString();
        if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
        if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return ((char)('0' + (k - Keys.NumPad0))).ToString();
        return k switch
        {
            Keys.Back => rows != null && !ButtonLabels(rows).Contains("Backspace") && ButtonLabels(rows).Contains("BKSP") ? "BKSP" : "Backspace",
            Keys.Space => "SPC",
            // A keypad with no "." key places the decimal itself (the COM keypad: 118700 reads
            // 118.700), so a typed point is nothing to press there (measured 2026-12-03).
            Keys.OemPeriod or Keys.Decimal => rows != null && !ButtonLabels(rows).Contains(".") ? null : ".",
            _ => null
        };
    }

    // The keys a pilot types: letters, digits, the decimal point, Backspace and Space. Enter is not
    // one of them: it stays listed (the user's choice, 2026-12-03).
    private static readonly Keys[] TypedKeys =
        Enumerable.Range(0, 26).Select(i => Keys.A + i)
            .Concat(Enumerable.Range(0, 10).Select(i => Keys.D0 + i))
            .Concat(new[] { Keys.OemPeriod, Keys.Back, Keys.Space }).ToArray();

    /// <summary>
    /// On a keyboard or keypad page, a button that typing presses (worked out from
    /// <see cref="KeyToButtonLabel"/>, so the two never disagree); false on any other page.
    /// </summary>
    public static bool IsTypedKey(GtcRow row, IReadOnlyList<GtcRow> page)
    {
        if (row.Kind != Kind.Button || !IsKeyboardPage(page)) return false;
        foreach (var k in TypedKeys)
            if (KeyToButtonLabel(k, keyboardUp: true, page) == row.Label) return true;
        return false;
    }

    /// <summary>
    /// Ctrl+V: the on-screen keys that type <paramref name="text"/>, each character as its key would
    /// (<see cref="KeyToButtonLabel"/>, so paste and typing never disagree); a comma counts as the decimal point, and a
    /// point the keypad places itself is skipped. <paramref name="refused"/> is the first character no key types (the
    /// paste then presses nothing), or null. Pure.
    /// </summary>
    public static IReadOnlyList<string> PasteLabels(string text, IReadOnlyList<GtcRow> page, out char? refused)
    {
        refused = null;
        var labels = new List<string>();
        foreach (char raw in (text ?? "").Trim())
        {
            char c = char.ToUpperInvariant(raw);
            Keys? key = c switch
            {
                >= 'A' and <= 'Z' => Keys.A + (c - 'A'),
                >= '0' and <= '9' => Keys.D0 + (c - '0'),
                '.' or ',' => Keys.OemPeriod,
                ' ' => Keys.Space,
                _ => null,
            };
            if (key == null) { refused = raw; return Array.Empty<string>(); }
            if (KeyToButtonLabel(key.Value, keyboardUp: true, page) is { } label) labels.Add(label);
            else if (key != Keys.OemPeriod) { refused = raw; return Array.Empty<string>(); }
        }
        return labels;
    }

    /// <summary>The on-screen key a typed Backspace presses ("Backspace" or "BKSP").</summary>
    public static bool IsBackspaceKey(string label) => label is "Backspace" or "BKSP";   // the two spellings KeyToButtonLabel gives

    /// <summary>
    /// What a Backspace removed from an entry field: the first text row whose leading cell
    /// ("EGLL" in "EGLL | Heathrow") lost characters off its end ("EGLL" → "EGL" gives "L"; the
    /// last character gone, "E" → "blank", gives "E"). Empty when no field shrank.
    /// </summary>
    public static string RemovedByBackspace(IReadOnlyList<GtcRow> before, IReadOnlyList<GtcRow> after)
    {
        var b = before.Where(r => r.Kind == Kind.Text).Select(r => FirstCell(r.Label)).ToList();
        var a = after.Where(r => r.Kind == Kind.Text).Select(r => FirstCell(r.Label)).ToList();
        for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
        {
            if (a[i] == b[i] || b[i] == "blank") continue;
            string now = a[i] == "blank" ? "" : a[i];
            if (b[i].Length > now.Length && b[i].StartsWith(now, StringComparison.Ordinal)) return b[i].Substring(now.Length);
        }
        return "";
    }

    private static string FirstCell(string label) { int bar = label.IndexOf(" | ", StringComparison.Ordinal); return bar >= 0 ? label.Substring(0, bar) : label; }

    private static HashSet<string> ButtonLabels(IReadOnlyList<GtcRow> rows)
        => rows.Where(r => r.Kind == Kind.Button).Select(r => r.Label).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The rows without the two persistent bars every GTC page carries — the agent marks them with
    /// "Radio bar:" (Audio &amp; Radios, COM/MIC/MON) and "Bottom bar:" (XPDR, Back, Home, MSG) and
    /// lists them after the page's own buttons, before the knob rows. Button indices are the agent's
    /// and survive the filter, so a kept row still presses the right button.
    /// </summary>
    public static IReadOnlyList<GtcRow> WithoutBars(IReadOnlyList<GtcRow> rows)
    {
        var list = new List<GtcRow>(); bool inBar = false;
        foreach (var r in rows)
        {
            if (r.Kind == Kind.Text && (r.Raw == "Radio bar:" || r.Raw == "Bottom bar:")) { inBar = true; continue; }
            if (r.Kind == Kind.Knob) inBar = false;
            if (!inBar) list.Add(r);
        }
        return list;
    }

    /// <summary>
    /// The two persistent bars alone, as the window's Bars stop lists them: each marker row ("Radio bar:", "Bottom
    /// bar:") and the rows under it, up to the knob rows; what <see cref="WithoutBars"/> leaves out. Button indices
    /// are the agent's, so a row here presses the right button. Empty on a page that shows no bar.
    /// </summary>
    public static IReadOnlyList<GtcRow> Bars(IReadOnlyList<GtcRow> rows)
    {
        var list = new List<GtcRow>(); bool inBar = false;
        foreach (var r in rows)
        {
            if (r.Kind == Kind.Text && (r.Raw == "Radio bar:" || r.Raw == "Bottom bar:")) inBar = true;
            if (r.Kind == Kind.Knob) inBar = false;
            if (inBar) list.Add(r);
        }
        return list;
    }

    /// <summary>
    /// After a press that left the page title unchanged, what to speak: the button's NEW label when
    /// the row at the pressed index is a button whose label moved ("Nav Source FMS" → "Nav Source
    /// LOC1", "Bearing 1 OFF" → "Bearing 1 NAV1"), else the label that was pressed.
    /// Only when the page kept its row count: a press that added or removed rows (a popup opening
    /// with no title of its own) shifted another button onto the index, and "Backspace" was spoken
    /// for Add Origin (measured 2026-12-03).
    /// A button whose label stays as it was but whose press moved a value on the page (Temperature's "Cockpit: Plus":
    /// the zone's slider and Selected temperature, 21 to 22 °C, live check 2026-12-14) reads back that value instead
    /// (<see cref="ValuesMovedByPress"/>, given <paramref name="before"/>, the page before the press).
    /// </summary>
    public static string SpokenAfterPress(IReadOnlyList<GtcRow> rows, int pressedIndex, string pressedLabel, int rowCountBefore = -1,
        IReadOnlyList<GtcRow>? before = null)
    {
        if (rowCountBefore >= 0 && rowCountBefore != rows.Count) return pressedLabel;
        if (pressedIndex >= 0 && pressedIndex < rows.Count && rows[pressedIndex].Kind == Kind.Button && rows[pressedIndex].Label != pressedLabel)
            return rows[pressedIndex].Label;
        if (before != null && ValuesMovedByPress(before, rows, pressedLabel) is { Length: > 0 } moved) return moved;
        return pressedLabel;
    }

    /// <summary>At most this many changed text rows are a press's read-back; more is a page that changed as a whole.</summary>
    public const int MaxMovedValues = 3;

    /// <summary>
    /// The text rows a press changed on a page that kept its rows ("Cockpit slider: 30%. Selected: 22 ° C"), or "" for
    /// none, a page whose rows moved, or more than <see cref="MaxMovedValues"/>. A button named for its group
    /// ("Cockpit: Plus", the group title before ": ") whose title is a text row of the page reads only that group's rows:
    /// those after the title, up to the next title (a text row with no ": ") or button. Rows compared by position, as the
    /// page keeps them. Pure.
    /// </summary>
    public static string ValuesMovedByPress(IReadOnlyList<GtcRow> before, IReadOnlyList<GtcRow> after, string pressedLabel)
    {
        if (before.Count != after.Count) return "";
        int from = 0, to = after.Count;
        int colon = pressedLabel.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0)
        {
            string group = pressedLabel.Substring(0, colon);
            int title = -1;
            for (int i = 0; i < after.Count; i++)
                if (after[i].Kind == Kind.Text && after[i].Label == group) { title = i; break; }
            if (title >= 0)
            {
                from = title + 1;
                to = from;
                while (to < after.Count && after[to].Kind == Kind.Text && after[to].Label.Contains(": ", StringComparison.Ordinal)) to++;
            }
        }
        var moved = new List<string>();
        for (int i = from; i < to; i++)
        {
            if (before[i].Kind != after[i].Kind) return "";
            if (after[i].Kind != Kind.Text || after[i].Raw is "Radio bar:" or "Bottom bar:" || before[i].Display == after[i].Display) continue;
            moved.Add(RowSpeech(after[i]));
        }
        return moved.Count is > 0 and <= MaxMovedValues ? string.Join(". ", moved) : "";
    }

    /// <summary>
    /// Where the button just pressed is in the list after the press, so the cursor stays on it: the row whose label
    /// reads as the pressed one's once a state word is set aside ("Units tab" is "Units tab, selected" after the press),
    /// nearest the old row; -1 when it is gone (a press that opened another page) or was a bar's button (Home, Back,
    /// which go on to another page by design). A tab's page can change its text rows above the tabs, and its title
    /// (Waypoint Info's tabs), so the old row number pointed elsewhere and the cursor left the tab (the user,
    /// 2026-12-11; seen again 2026-12-14). Pure.
    /// </summary>
    public static int PressedRowAfter(IReadOnlyList<GtcRow> before, int pressedIndex, IReadOnlyList<GtcRow> after)
    {
        if (pressedIndex < 0 || pressedIndex >= before.Count || before[pressedIndex].Kind != Kind.Button || InBar(before, pressedIndex)) return -1;
        string core = Stateless(before[pressedIndex].Label);
        int best = -1;
        for (int i = 0; i < after.Count; i++)
        {
            if (after[i].Kind != Kind.Button || InBar(after, i) || Stateless(after[i].Label) != core) continue;
            if (best < 0 || Math.Abs(i - pressedIndex) < Math.Abs(best - pressedIndex)) best = i;
        }
        return best;
    }

    private static readonly string[] StateSuffixes = { ", selected", ", on", ", off" };

    private static string Stateless(string label)
    {
        foreach (var s in StateSuffixes)
            if (label.EndsWith(s, StringComparison.Ordinal)) return label.Substring(0, label.Length - s.Length);
        return label;
    }

    /// <summary>True when row <paramref name="i"/> follows a "Radio bar:" or "Bottom bar:" marker (before any knob row).</summary>
    private static bool InBar(IReadOnlyList<GtcRow> rows, int i)
    {
        for (int k = i - 1; k >= 0; k--)
        {
            if (rows[k].Kind == Kind.Knob) return false;
            if (rows[k].Kind == Kind.Text && (rows[k].Raw == "Radio bar:" || rows[k].Raw == "Bottom bar:")) return true;
        }
        return false;
    }

    /// <summary>
    /// How a row reads when it is spoken on its own: its label with the " | " cell separators as
    /// commas, a greyed-out button ending ", disabled".
    /// </summary>
    public static string RowSpeech(GtcRow row)
        => row.Label.Replace(" | ", ", ") + (row.Kind == Kind.Button && !row.Enabled ? ", disabled" : "");

    /// <summary>
    /// The row under the cursor changed (an ACARS request turning "Ready for Import", an entry field
    /// after Backspace): what to say, or "" when it did not change or reads exactly as
    /// <paramref name="justSpoken"/>, the press read-back of a moment ago. Every other change is
    /// spoken, however soon after a press it comes (the user, 2026-12-03).
    /// </summary>
    public static string CursorRowChange(GtcRow? before, GtcRow? now, string justSpoken = "")
    {
        if (before == null || now == null || before.Display == now.Display) return "";
        string said = RowSpeech(now);
        return said == justSpoken ? "" : said;
    }

    /// <summary>
    /// A popup that opened or closed under an unchanged title, not by a press: what to say where the
    /// cursor went. An opened popup's own text ("Remove LARGA?"), else the title; a closed one (layer
    /// "0" again) the title. "" when the title changed (spoken as a new page) or the layer did not.
    /// <paramref name="page"/> is every row (it carries the layer), <paramref name="listed"/> the list's.
    /// </summary>
    public static string LayerChangeSpeech(string layerBefore, string titleBefore, IReadOnlyList<GtcRow> page, IReadOnlyList<GtcRow> listed)
    {
        string layer = LayerOf(page), title = TitleOf(listed);
        if (layerBefore.Length == 0 || layer.Length == 0 || layer == layerBefore || title.Length == 0 || title != titleBefore) return "";
        if (layer == "0") return title;
        string text = FirstText(listed);
        return text.Length > 0 ? text : title;
    }

    /// <summary>
    /// F2 "read this page": the title, then every text row in order (the bars' marker rows are not
    /// text), as one sentence each; a page with no text says how many of its own buttons it has, so
    /// the pilot knows to arrow through them. The " | " cell separators become commas.
    /// </summary>
    public static string PageSummary(IReadOnlyList<GtcRow> rows)
    {
        var parts = new List<string>();
        string title = TitleOf(rows);
        if (title.Length > 0) parts.Add(title);
        int buttons = 0; bool inBar = false;
        foreach (var r in rows)
        {
            if (r.Kind == Kind.Text && (r.Raw == "Radio bar:" || r.Raw == "Bottom bar:")) { inBar = true; continue; }
            if (r.Kind == Kind.Knob) inBar = false;
            if (inBar) continue;
            if (r.Kind == Kind.Text) parts.Add(r.Label.Replace(" | ", ", "));
            else if (r.Kind == Kind.Button) buttons++;
        }
        if (parts.Count <= 1) parts.Add(buttons == 1 ? "1 button" : $"{buttons} buttons");
        return string.Join(". ", parts);
    }

    /// <summary>
    /// The rows the list shows: every row but the knobs (walked with Ctrl+Left/Right) and, on a
    /// keyboard or keypad page, the keys typing presses (the lookup keyboard put Find, 123... and
    /// Backspace between B and C; the user chose to type and hide them, 2026-12-03). Pass the whole
    /// page as <paramref name="page"/> when <paramref name="rows"/> is already filtered.
    /// </summary>
    public static IReadOnlyList<GtcRow> Listed(IReadOnlyList<GtcRow> rows, IReadOnlyList<GtcRow>? page = null)
    {
        page ??= rows;
        return rows.Where(r => r.Kind != Kind.Knob && r.Kind != Kind.Layer && !IsTypedKey(r, page)).ToList();
    }

    /// <summary>
    /// Search the list: the row index of the next (or previous) row containing
    /// <paramref name="text"/>, case ignored, starting AFTER <paramref name="from"/> and wrapping
    /// round; -1 when no row has it. Pass from = -1 forward to search from the top.
    /// </summary>
    public static int FindRow(IReadOnlyList<string> lines, string text, int from, bool forward)
    {
        int n = lines.Count; if (n == 0 || string.IsNullOrWhiteSpace(text)) return -1;
        for (int step = 1; step <= n; step++)
        {
            int i = ((forward ? from + step : from - step) % n + n) % n;
            if (lines[i].Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    /// <summary>The knobs the label bar names on this page, in its order.</summary>
    public static IReadOnlyList<GtcRow> Knobs(IReadOnlyList<GtcRow> rows) => rows.Where(r => r.Kind == Kind.Knob).ToList();

    /// <summary>
    /// The key with only the modifiers physically held: a modifier WinForms added from a stale key state (a Ctrl whose
    /// release went to another window) is dropped, so a plain Enter never pushes a knob (2026-12-11 13:26:50: "COM2 Freq,
    /// push 1–2, hold swap" with no knob touched). Pure.
    /// </summary>
    public static Keys WithHeldModifiers(Keys key, bool ctrlHeld, bool shiftHeld, bool altHeld)
    {
        if (!ctrlHeld) key &= ~Keys.Control;
        if (!shiftHeld) key &= ~Keys.Shift;
        if (!altHeld) key &= ~Keys.Alt;
        return key;
    }

    /// <summary>
    /// A knob chord → the command: Ctrl+Left / Ctrl+Right step to the previous / next knob ("prev",
    /// "next"); Ctrl+Up / Ctrl+Down turn the selected knob ("inc", "dec"), with Shift its outer ring
    /// ("inc2", "dec2"); Ctrl+Enter pushes ("push"), Ctrl+Shift+Enter holds ("hold"); Alt+arrows pan
    /// the map ("up", "down", "left", "right"). The agent maps a command to the knob's own event.
    /// </summary>
    public static string? KeyToKnobCommand(Keys key)
    {
        bool ctrl = (key & Keys.Control) != 0, shift = (key & Keys.Shift) != 0, alt = (key & Keys.Alt) != 0;
        var k = key & Keys.KeyCode;
        if (ctrl && !alt && !shift)
            return k switch { Keys.Left => "prev", Keys.Right => "next", Keys.Up => "inc", Keys.Down => "dec", Keys.Enter => "push", _ => null };
        if (ctrl && shift && !alt)
            return k switch { Keys.Up => "inc2", Keys.Down => "dec2", Keys.Enter => "hold", _ => null };
        if (alt && !ctrl && !shift)
            return k switch { Keys.Up => "up", Keys.Down => "down", Keys.Left => "left", Keys.Right => "right", _ => null };
        return null;
    }

    /// <summary>The commands that turn a knob or move the map joystick: the ones a held key repeats.</summary>
    public static bool IsTurn(string command) => command is "inc" or "dec" or "inc2" or "dec2" or "up" or "down" or "left" or "right";

    /// <summary>
    /// A knob's label with the value it turns after its name: "COM1 Freq, push: COM 1 or 2, hold: swap" and
    /// "STBY 124.300" give "COM1 Freq, STBY 124.300, push: COM 1 or 2, hold: swap". The name ends where the
    /// actions start (", push" or ", hold"); a label with no action takes the value at its end. No value: the label.
    /// </summary>
    public static string KnobWithValue(string label, string value)
    {
        value = (value ?? "").Trim();
        if (value.Length == 0) return label;
        var m = System.Text.RegularExpressions.Regex.Match(label, @",\s*(?:push|hold)\b");
        return m.Success ? label[..m.Index] + ", " + value + label[m.Index..] : label + ", " + value;
    }

    /// <summary>
    /// One knob turn at a time while a turn key is held ([C680-55]). Key repeat starts a turn every 30 ms and
    /// each ran beside the others: the same H event sent many times in one frame stopped turning the knob,
    /// every run read the same page ("STBY 128.575" eleven times in 0.6 s, then the knob's name thirty-five
    /// times) and the runs still queued turned the knob on after the key was let go (2026-12-17). Now a key
    /// that arrives while a turn runs is kept as the ONE next turn; the release drops it, so the knob stops
    /// within the turn in flight; a turn that changed nothing ends the run. Pure: the window calls it on
    /// the UI thread.
    /// </summary>
    public sealed class KnobTurns
    {
        private bool _running;
        private string? _next;

        /// <summary>A turn key. True: run it now. False: a turn is in flight, and this one follows it.</summary>
        public bool Begin(string command)
        {
            if (_running) { _next = command; return false; }
            _running = true; _next = null;
            return true;
        }

        /// <summary>After a turn: the turn to run next, or null when the run ends (no key since, the key let go, or nothing changed).</summary>
        public string? Next(bool changed)
        {
            string? next = changed ? _next : null;
            _next = null;
            if (next == null) _running = false;
            return next;
        }

        /// <summary>The key was let go, or the window left: no turn follows the one in flight.</summary>
        public void Release() => _next = null;

        /// <summary>The run ended some other way (the window closed, an error).</summary>
        public void End() { _next = null; _running = false; }
    }

    /// <summary>
    /// What a knob turn changed: the rows the page shows after it that it did not show before
    /// ("STBY 124.855" after "STBY 124.850"), brackets dropped, joined. Empty when nothing visible
    /// changed (a volume knob on a page with no volume).
    /// </summary>
    public static string ChangedAfterTurn(IReadOnlyList<GtcRow> before, IReadOnlyList<GtcRow> after)
    {
        var old = before.Where(r => r.Kind is not (Kind.Knob or Kind.Layer)).Select(r => r.Raw).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var changed = new List<string>();
        foreach (var r in after)
        {
            if (r.Kind is Kind.Knob or Kind.Layer) continue;
            if (old.TryGetValue(r.Raw, out int n) && n > 0) { old[r.Raw] = n - 1; continue; }
            changed.Add(r.Kind == Kind.Button ? r.Label : r.Label.Replace(" | ", ", "));
        }
        return string.Join(". ", changed);
    }

    /// <summary>
    /// The agent's answer for a leg's boxes, "alt|Altitude: at 4000 feet" lines → (kind, label,
    /// enabled) for the context menu, in the agent's order (altitude first).
    /// </summary>
    public static IReadOnlyList<(string Kind, string Label, bool Enabled)> ParseLegBoxes(string answer)
    {
        var list = new List<(string, string, bool)>();
        foreach (var line in (answer ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int bar = line.IndexOf('|'); if (bar <= 0) continue;
            string label = line.Substring(bar + 1).TrimEnd('\r');
            bool disabled = label.EndsWith(DisabledSuffix, StringComparison.Ordinal);
            list.Add((line.Substring(0, bar), disabled ? label.Substring(0, label.Length - DisabledSuffix.Length) : label, !disabled));
        }
        return list;
    }
}
