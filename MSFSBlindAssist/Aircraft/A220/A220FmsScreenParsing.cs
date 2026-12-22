using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.A220;

/// <summary>
/// Pure parsing for the A220 FMS and ECL (CHKL) window scrapes returned by the
/// displays agent's <c>fms()</c>/<c>ecl()</c> calls (see
/// coherent-a220-displays-agent.js). No I/O — the forms deserialize the agent JSON
/// through <see cref="ParseAgentTokens"/> and shape it here; geometry constants were
/// measured live 2026-07-29 (labels are gray with their value 10-60 px BELOW at the
/// same x — the Pro Line Fusion label-above-value layout; ECL item checkboxes are
/// 28 px rects hugging the window's left edge, black fill = unchecked).
/// Pinned by A220FmsScreenParsingTests.
/// </summary>
internal static class A220FmsScreenParsing
{
    /// <summary><paramref name="Dropdown"/>/<paramref name="Options"/> mark a value
    /// the agent identified as the FACE OF A CLOSED DROPDOWN (its component carries
    /// an options array + onSelect). A closed dropdown renders only its current
    /// value, so without this it read as an ordinary data row and a blind pilot
    /// could not know a chooser was there. Optional so existing token fixtures
    /// (and the tests built on them) keep their positional construction.</summary>
    /// <summary><paramref name="Clickable"/> means the agent's fiber walk found an
    /// onClick on the token's OWN component (depth ≤ 3) — a genuine pressable
    /// (tile, sub-tab, soft key), as opposed to a data cell that merely inherits
    /// the page-level click catcher. Optional for the same fixture-compat reason
    /// as Dropdown; when NO token in a scrape carries it (older agent, dialog
    /// scrapes, test fixtures), button classification falls back to the text
    /// heuristic.</summary>
    /// <summary><paramref name="Min"/>/<paramref name="Max"/>: the entry range the
    /// aircraft's Input carries (ZFW 81750..128000 lb), when it has one — spoken
    /// when an entry is refused, so the pilot learns what WOULD be accepted.</summary>
    internal readonly record struct WinToken(string Text, double X, double Y, string Color,
        bool Dropdown = false, int Options = 0, bool Clickable = false,
        double? Min = null, double? Max = null, bool ReadOnly = false);
    internal readonly record struct WinBox(string Kind, double X, double Y, string Fill, double W = 0, double H = 0);

    internal sealed class AgentWindow
    {
        public bool Ok;
        public string? Reason;
        public List<WinToken> Tokens = new();
        public List<WinBox> Boxes = new();
    }

    /// <summary>Deserialize an agent fms()/ecl() JSON payload. Null on garbage.</summary>
    internal static AgentWindow? ParseAgentTokens(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var win = new AgentWindow { Ok = root.TryGetProperty("ok", out var ok) && ok.GetBoolean() };
            if (root.TryGetProperty("reason", out var reason)) win.Reason = reason.GetString();
            if (root.TryGetProperty("tokens", out var tokens))
                foreach (var t in tokens.EnumerateArray())
                    win.Tokens.Add(new WinToken(
                        t.GetProperty("t").GetString() ?? "",
                        t.GetProperty("x").GetDouble(), t.GetProperty("y").GetDouble(),
                        t.TryGetProperty("c", out var c) ? c.GetString() ?? "white" : "white",
                        t.TryGetProperty("dd", out var dd) && dd.GetInt32() != 0,
                        t.TryGetProperty("n", out var n) ? n.GetInt32() : 0,
                        t.TryGetProperty("cl", out var cl) && cl.GetInt32() != 0,
                        t.TryGetProperty("mn", out var mn) && mn.ValueKind == JsonValueKind.Number ? mn.GetDouble() : null,
                        t.TryGetProperty("mx", out var mx) && mx.ValueKind == JsonValueKind.Number ? mx.GetDouble() : null,
                        t.TryGetProperty("ro", out var ro) && ro.GetInt32() != 0));
            if (root.TryGetProperty("boxes", out var boxes))
                foreach (var b in boxes.EnumerateArray())
                    win.Boxes.Add(new WinBox(
                        b.TryGetProperty("k", out var k) ? k.GetString() ?? "box" : "box",
                        b.GetProperty("x").GetDouble(), b.GetProperty("y").GetDouble(),
                        b.TryGetProperty("f", out var f) ? f.GetString() ?? "" : "",
                        b.TryGetProperty("w", out var w) ? w.GetDouble() : 0,
                        b.TryGetProperty("h", out var h) ? h.GetDouble() : 0));
            return win;
        }
        catch { return null; }
    }

    // ==== FMS window ========================================================

    internal static readonly string[] FmsTiles = { "DBASE", "POS", "FPLN", "PERF", "ROUTE" };

    internal sealed class FmsField
    {
        public string Label = "";
        public string Value = "";
        /// <summary>0-based occurrence of this label text in document order — the
        /// argument clickFmsField needs when labels repeat (TRANS appears 3 times).</summary>
        public int Occurrence;
        /// <summary>True when the value sits inside a drawn value-box rect (the Fusion
        /// enterable-field frame) — only these read as "edit box" in the form. When the
        /// scrape carries no vbox rects at all (older agent / unexpected DOM), every
        /// field defaults to editable so nothing is lost.</summary>
        public bool Editable = true;
        /// <summary>The value is the face of a CLOSED dropdown: Enter opens the
        /// option list (it is a chooser, not a typeable field).</summary>
        public bool IsDropdown;
        /// <summary>How many options the closed dropdown holds (0 when unknown).</summary>
        public int OptionCount;
        /// <summary>Screen y of the field's LABEL — used to interleave fields,
        /// buttons and plain lines back into READING order in the form.</summary>
        public double Y;
        /// <summary>Screen x used to order fields that share a row (a table cell
        /// reads right after its row label, before the next column's field).</summary>
        public double X;
        /// <summary>What the pilot HEARS as the field's name, when it differs from
        /// the on-screen label that addresses the click: a table cell names its row
        /// AND column ("ZFW CG(%MAC)"), a label drawn over two lines is joined
        /// ("RESERVE/CONTINGENCY"). Null = speak <see cref="Label"/>.</summary>
        public string? SpokenLabel;
        public string Name => SpokenLabel ?? Label;
        /// <summary>Entry range from the aircraft's Input, when it declares one.</summary>
        public double? Min, Max;
        /// <summary>A boxed value with NO label of its own (the FUEL page's
        /// contingency-percent box) is clicked by the window-relative position of
        /// its value token (agent clickFmsAt) instead of by label.</summary>
        public double? ClickX, ClickY;
    }

    /// <summary>A pressable page text (soft key, sub-tab) with its screen y (and x /
    /// colour, which dialogs use to name a list column and its selected entry).</summary>
    internal readonly record struct FmsButton(string Text, double Y, double X = 0, string Color = "white",
        int Occurrence = 0);

    /// <summary>How many earlier texts of the window the agent's clickWinText would match for this
    /// one. Counted over EVERY text, not over the buttons: on PERF ▸ DEP the thrust value "CLB" comes
    /// before the CLB tab, and pressing the tab opened the thrust list (live 2026-12-22).</summary>
    private static int ClickOccurrence(IReadOnlyList<WinToken> tokens, int index)
    {
        string want = tokens[index].Text.TrimEnd('…');
        int n = 0;
        for (int i = 0; i < index; i++) if (tokens[i].Text.TrimEnd('…') == want) n++;
        return n;
    }

    /// <summary>A plain unclaimed line with the y of its first token.</summary>
    internal readonly record struct FmsLine(string Text, double Y);

    internal sealed class FmsModel
    {
        public string Side = "";                 // FMS1 / FMS2
        public string Mode = "";                 // ACT / MOD / SEC
        public List<string> Tiles = new();
        public List<FmsField> Fields = new();
        /// <summary>Clickable non-field texts (soft keys, sub-tabs) with their y.</summary>
        public List<FmsButton> ButtonRows = new();
        /// <summary>Button texts alone (projection of <see cref="ButtonRows"/>).</summary>
        public List<string> Buttons => ButtonRows.Select(b => b.Text).ToList();
        public List<string> Lines = new();       // full page, y-grouped reading order
        /// <summary>Lines claimed by NO field/button/tile row, with their y.</summary>
        public List<FmsLine> OrphanRows = new();
        /// <summary>Orphan line texts alone (projection of <see cref="OrphanRows"/>).</summary>
        public List<string> OrphanLines => OrphanRows.Select(l => l.Text).ToList();
        public bool ExecAvailable;
        /// <summary>The page carries the active VNAV block, so its bare DEL key clears the active speed.</summary>
        public bool HasActiveVnav;
        /// <summary>ROUTE ▸ LEGS only: one entry per flight-plan leg, already grouped
        /// (waypoint + track + distance + constraint + RNP). Empty on every other page.
        /// See <see cref="A220FmsLegParsing"/>.</summary>
        public List<A220FmsLegParsing.FmsLeg> Legs = new();
        /// <summary>LEGS prediction column shows FUEL, not UTC (see FmsLeg.Prediction).</summary>
        public bool PredictionIsFuel;
    }

    private const double FieldMinDy = 10, FieldMaxDy = 60, FieldMaxDx = 45;
    private const double LineTolY = 8;

    /// <summary>
    /// Restrict a scrape to an open dialog's rectangle (window-relative pixels, as
    /// the agent reports both). A Fusion dialog (CROSSING…, HOLD…, FIX…, DEP/ARR)
    /// is drawn OVER the page, so an unfiltered scrape interleaves the dialog's own
    /// fields with the page's — the pilot then edits a constraint while reading
    /// rows belonging to the page behind it. Clipping to the dialog is what makes
    /// it modal, exactly as it is for a sighted pilot (the aircraft's backdrop
    /// swallows every click outside).
    /// </summary>
    internal static (List<WinToken> Tokens, List<WinBox> Boxes) ClipTo(
        IReadOnlyList<WinToken> tokens, IReadOnlyList<WinBox> boxes,
        double x, double y, double w, double h)
    {
        // Tokens carry their TOP-LEFT; a token whose origin is on the frame edge
        // still belongs to the dialog, hence the small pad.
        const double Pad = 6;
        bool Inside(double tx, double ty)
            => tx >= x - Pad && tx <= x + w + Pad && ty >= y - Pad && ty <= y + h + Pad;
        return (
            tokens.Where(t => Inside(t.X, t.Y)).ToList(),
            boxes.Where(b => Inside(b.X, b.Y)).ToList());
    }

    /// <summary>Unit labels this renderer draws beside a value. Kept as a CLOSED
    /// set: any gray token to the right of a value would otherwise be swallowed as
    /// a "unit", including a neighbouring field's own label.</summary>
    private static readonly HashSet<string> UnitLabels = new(StringComparer.Ordinal)
    {
        "KT", "KTS", "NM", "MIN", "FT", "KG", "LB", "°", "°C", "Z", "%", "HR", "SEC", "M", "C",
    };

    /// <summary>
    /// The unit label annotating the value at <paramref name="valueIdx"/>: a gray
    /// token from <see cref="UnitLabels"/> on the same row, to its right, close by.
    /// Null when there is none — nothing is invented.
    /// </summary>
    private static string? FindTrailingUnit(IReadOnlyList<WinToken> tokens, int valueIdx)
    {
        int i = TrailingUnitIndex(tokens, valueIdx);
        return i < 0 ? null : tokens[i].Text.Trim();
    }

    /// <summary>Index of the unit token <see cref="FindTrailingUnit"/> reads, -1 when
    /// none — so the pairing pass can also mark it CLAIMED (a unit already spoken
    /// with its value must not reappear as a stray "°C" line).</summary>
    private static int TrailingUnitIndex(IReadOnlyList<WinToken> tokens, int valueIdx)
    {
        const double SameRowDy = 12, MaxDx = 130;
        var v = tokens[valueIdx];
        int best = -1;
        double bestDx = double.MaxValue;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (i == valueIdx) continue;
            var t = tokens[i];
            if (t.Color != "gray") continue;
            string text = t.Text.Trim();
            if (!UnitLabels.Contains(text)) continue;
            if (Math.Abs(t.Y - v.Y) > SameRowDy) continue;
            double dx = t.X - v.X;
            if (dx <= 0 || dx > MaxDx) continue;
            if (dx < bestDx) { bestDx = dx; best = i; }
        }
        return best;
    }

    /// <summary>True when the gray token at <paramref name="unitIdx"/> is a unit
    /// (<see cref="UnitLabels"/>) sitting just right of a non-gray value on its row —
    /// the mirror of <see cref="TrailingUnitIndex"/>.</summary>
    private static bool IsUnitOfValue(IReadOnlyList<WinToken> tokens, int unitIdx)
    {
        var u = tokens[unitIdx];
        if (!UnitLabels.Contains(u.Text.Trim())) return false;
        for (int i = 0; i < tokens.Count; i++)
        {
            var v = tokens[i];
            if (i == unitIdx || v.Color == "gray") continue;
            double dx = u.X - v.X;
            if (Math.Abs(u.Y - v.Y) <= 12 && dx > 0 && dx <= 130) return true;
        }
        return false;
    }

    /// <summary>
    /// What the nth repeated choice button in a dialog would pick: the value drawn
    /// on the SAME row, to that button's right. The A220's SELECT CONSTRAINT dialog
    /// (raised when deleting a discontinuity whose neighbouring legs carry
    /// constraints — live 2026-07-30) draws TWO identical "SELECT" buttons, one
    /// beside each candidate constraint, so spoken alone they are indistinguishable
    /// and a blind pilot is choosing blind. Returns null when nothing sits on that
    /// row, so the caller can say so honestly instead of inventing a meaning.
    /// </summary>
    internal static string? DialogChoiceValueFor(
        IReadOnlyList<WinToken> tokens, string button, int occurrence)
    {
        const double RowTolY = 12;
        var rows = tokens.Where(t => t.Text.Trim() == button).OrderBy(t => t.Y).ToList();
        if (occurrence < 0 || occurrence >= rows.Count) return null;
        var self = rows[occurrence];

        // Gray tokens are LABELS (the SELECT WPT picker draws a gray "FPLN" tag on
        // every option's row), never part of what the option picks.
        var parts = tokens
            .Where(t => Math.Abs(t.Y - self.Y) <= RowTolY && t.X > self.X && t.Color != "gray"
                        && !t.Clickable)                     // the dialog's own CNCL can share the row
            .OrderBy(t => t.X)
            .Select(t => t.Text.Trim())
            .Where(s => s.Length > 0 && s != button)
            .ToList();
        // A row carrying a CONSTRAINT (digits or a slash — the SELECT CONSTRAINT
        // dialog) names the option by itself. Anything else on the row (the
        // SELECT WPT picker's region code "LR") is only the START of the option's
        // description, whose rest is in the band below.
        bool rowIsConstraint = parts.Any(p => p.Any(char.IsDigit) || p.Contains('/'));
        if (parts.Count > 0 && rowIsConstraint)
        {
            // A constraint renders as adjacent tokens ("↓" then "/8000A"), so join
            // before speaking it through the same formatter the legs rows use.
            string raw = string.Concat(parts);
            string spoken = A220FmsLegParsing.FormatConstraint(raw);
            return spoken.Length > 0 ? spoken : raw;
        }

        // SELECT WPT / SELECT AIRWAY layout (bundle-verified 2026-07-30): the
        // describing content sits in a BAND BELOW each button, not on its row —
        // region, frequency, name and coordinates for a duplicate fix; the two
        // endpoint waypoints for an airway (child pitch 160/111 units). Read the
        // band down to the next same-text button so each choice is named; without
        // this every option said "no value shown on this line" and a blind pilot
        // was choosing between identical rows.
        double bandEnd = occurrence + 1 < rows.Count ? rows[occurrence + 1].Y : self.Y + 150;
        var band = tokens
            .Where(t => t.Y > self.Y + RowTolY && t.Y < bandEnd && t.Color != "gray" && !t.Clickable)
            .OrderBy(t => t.Y).ThenBy(t => t.X)
            .Select(t => t.Text.Trim())
            .Where(s => s.Length > 0 && s != button
                        && s != "SELECTION REQUIRED"      // the dialog's status line
                        && s.Trim('▯', '□', '-', '.', ' ').Length > 0)
            .ToList();
        band.InsertRange(0, parts);
        if (band.Count == 0) return null;
        string joined = string.Join(" ", band);
        return joined.Length > 90 ? joined[..90] : joined;
    }

    /// <summary>
    /// Spoken form of a field value: runs of the enterable-slot glyph (▯ U+25AF,
    /// with □ U+25A1 tolerated) collapse to "blank" — a screen reader would
    /// otherwise spell out "white vertical rectangle" per slot.
    /// </summary>
    internal static string SpokenFieldValue(string value)
    {
        string collapsed = System.Text.RegularExpressions.Regex
            .Replace(value, "[▯□]+", "blank");
        collapsed = collapsed.Trim();
        return collapsed.Length == 0 ? "blank" : collapsed;
    }

    /// <summary>
    /// The column heading a dialog button sits under, "" when it is not part of a
    /// list column. A heading is a gray token above the button (within 20 units of
    /// its x, below the dialog's header band) — the nearest one — and it only
    /// counts as a COLUMN when at least two buttons sit under it, so a lone
    /// button is never renamed after an unrelated label. A trailing count
    /// ("RWYS(2)") is dropped: the pilot hears the entries themselves.
    /// </summary>
    internal static string DialogColumnOf(IReadOnlyList<WinToken> tokens,
        IReadOnlyList<FmsButton> buttons, FmsButton button, double dialogTop)
    {
        WinToken? HeadingOf(FmsButton b)
        {
            WinToken? best = null;
            foreach (var t in tokens)
            {
                if (t.Color != "gray" || t.Y >= b.Y || t.Y - dialogTop < 30) continue;
                if (Math.Abs(t.X - b.X) > 20 || b.Y - t.Y > 450) continue;
                if (best == null || t.Y > best.Value.Y) best = t;
            }
            return best;
        }
        // A LIST column is judged from its TOP entry: every button stacked under it at the same x
        // shares that heading however long the list runs. Judged per button, entries more than
        // 450 units down lost their name (LGAV ARRIVALS, 32 STARs: from NEME1Q on, every STAR
        // read bare) and the approaches below the dialog's own gray "COPY TO SEC" label were
        // named after it (live 2026-09-24).
        var column = DialogListColumn(buttons, button);
        var own = HeadingOf(column.Count >= 2 ? column[0] : button);
        if (own == null) return "";
        int under = column.Count >= 2
            ? column.Count
            : buttons.Count(b => HeadingOf(b) is { } h && h.X == own.Value.X && h.Y == own.Value.Y);
        if (under < 2) return "";
        return QualifyListHeading(tokens, own.Value);
    }

    /// <summary>
    /// A dialog list heading as spoken, count dropped. A bare "TRANS" is qualified by the list it
    /// belongs to, because the ARRIVALS dialog carries TWO (TRANS | STARS | TRANS | APPR — each
    /// transition list sits LEFT of its procedure) and DEPARTURES one after SIDS: "STAR transition",
    /// "approach transition", "SID transition". Left unqualified when no neighbour says which.
    /// </summary>
    internal static string QualifyListHeading(IReadOnlyList<WinToken> tokens, WinToken heading)
    {
        string name = SplitListHeading(heading.Text).Name;
        if (string.Equals(name, "DEP", StringComparison.OrdinalIgnoreCase)) return "SID";   // v1.0.14 heads the SID column "DEP(24)"
        if (!string.Equals(name, "TRANS", StringComparison.OrdinalIgnoreCase)) return name;
        WinToken? right = null, left = null;
        foreach (var t in tokens)
        {
            if (t.Color != "gray" || Math.Abs(t.Y - heading.Y) > 10 || t.X == heading.X) continue;
            if (t.X > heading.X && (right == null || t.X < right.Value.X)) right = t;
            if (t.X < heading.X && (left == null || t.X > left.Value.X)) left = t;
        }
        static string? Proc(WinToken? t) => t == null ? null : SplitListHeading(t.Value.Text).Name.ToUpperInvariant() switch
        {
            "STARS" or "STAR" => "STAR",
            "APPR" or "APPRS" or "APPROACH" => "approach",
            "SIDS" or "SID" or "DEP" => "SID",
            _ => null
        };
        string? owner = Proc(right) is "STAR" or "approach" ? Proc(right) : Proc(left) is "SID" ? "SID" : null;
        return owner != null ? $"{owner} transition" : name;
    }

    /// <summary>The gray list heading token a dialog FIELD's label is, when it is one (nearest same-text gray token).</summary>
    internal static WinToken? ListHeadingToken(IReadOnlyList<WinToken> tokens, string label, double x, double y)
    {
        WinToken? best = null; double bestD = double.MaxValue;
        foreach (var t in tokens)
        {
            if (t.Color != "gray" || t.Text.Trim() != label.Trim()) continue;
            double d = Math.Abs(t.X - x) + Math.Abs(t.Y - y);
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }

    /// <summary>
    /// The list column a dialog button belongs to, top to bottom: the buttons drawn at the same x
    /// (within 4 units) in an unbroken vertical run (no gap over 80 units — list rows are ~48
    /// apart). A lone button returns just itself.
    /// </summary>
    internal static List<FmsButton> DialogListColumn(IReadOnlyList<FmsButton> buttons, FmsButton button)
    {
        var sameX = buttons.Where(b => Math.Abs(b.X - button.X) <= 4).OrderBy(b => b.Y).ToList();
        int at = sameX.IndexOf(button);
        if (at < 0) return new List<FmsButton> { button };
        int first = at, last = at;
        while (first > 0 && sameX[first].Y - sameX[first - 1].Y <= 80) first--;
        while (last < sameX.Count - 1 && sameX[last + 1].Y - sameX[last].Y <= 80) last++;
        return sameX.GetRange(first, last - first + 1);
    }

    /// <summary>A dialog list heading's trailing count ("STARS(32)" → ("STARS", 32)); count 0 when there is none.</summary>
    internal static (string Name, int Count) SplitListHeading(string heading)
    {
        var m = System.Text.RegularExpressions.Regex.Match(heading.Trim(), @"^(.*?)\s*\((\d+)\)$");
        return m.Success ? (m.Groups[1].Value.Trim(), int.Parse(m.Groups[2].Value)) : (heading.Trim(), 0);
    }

    /// <summary>One plan-leg row of the Direct-To dialog (Dialog/DirectTo.tsx).</summary>
    internal sealed class DirectToLeg
    {
        public string Ident = "";
        /// <summary>0-based occurrence of <see cref="Ident"/> among the dialog's
        /// texts in reading order — the argument clickDialogText needs (KEA appears
        /// four times on a route that leaves and returns to it).</summary>
        public int IdentOcc;
        /// <summary>The row's VERT → (vertical direct) is pressable — the aircraft
        /// grays it out on legs with no crossing altitude.</summary>
        public bool VertEnabled;
        /// <summary>The crossing altitude drawn on the VERT side ("" when empty).</summary>
        public string VertAlt = "";
        /// <summary>0-based occurrence of the row's "VERT →" token in reading order
        /// (counted over ALL VERT tokens, enabled or not) for clickDialogText.</summary>
        public int VertOcc;
        /// <summary>The first (magenta) row is the active leg.</summary>
        public bool Active;
        /// <summary>The altitude beside VERT → is an ENTRY box (bundle: an Input
        /// whose submit sets an AT constraint on this leg) — typing one is what
        /// enables VERT → on a leg that has none. Addressed by <see cref="VertOcc"/>
        /// (agent clickDirectToVertAlt).</summary>
        public bool HasAltBox;
    }

    internal sealed class DirectToModel
    {
        public List<DirectToLeg> Legs = new();
        /// <summary>OFFSET / CRS / ALT SEL rows, as parsed by the generic field
        /// pass (inline layout) — re-listed here so the renderer keeps one order.</summary>
        public List<FmsField> Fields = new();
        /// <summary>The typed-ident entry row (gray arrow + empty box) is present.</summary>
        public bool HasEntry;
    }

    /// <summary>
    /// Structure of the aircraft's Direct-To dialog (header "→ FPLN"), from its
    /// dialog-scoped token dump. Layout (live capture 2026-07-30): each plan leg is
    /// a row [→][ident-in-box] [VERT →][altitude-in-box]; the arrow and ident sit
    /// on the same text row, the ident inside a value box starting 40-60 units
    /// right of the arrow. The typed-entry row is the one whose arrow is GRAY.
    /// The generic ParseFms pass renders this as unreadable soup (glyph buttons,
    /// orphan altitudes, "VERT →: -----" pseudo-fields) — the user report this
    /// parser exists to fix.
    /// </summary>
    internal static DirectToModel ParseDirectTo(
        IReadOnlyList<WinToken> tokens, IReadOnlyList<WinBox>? boxes)
    {
        var m = new DirectToModel();
        var vboxes = boxes?.Where(b => b.Kind == "vbox" && b.W > 0 && b.H > 0).ToList()
                     ?? new List<WinBox>();
        bool InVbox(WinToken t) => vboxes.Any(b =>
            t.X >= b.X - 6 && t.X <= b.X + b.W + 6 && t.Y >= b.Y - 8 && t.Y <= b.Y + b.H + 8);

        var ordered = tokens.OrderBy(t => t.Y).ThenBy(t => t.X).ToList();
        var identOcc = new Dictionary<string, int>(StringComparer.Ordinal);
        int vertOcc = 0;

        double headerY = ordered.Count > 0 ? ordered.Min(t => t.Y) : 0;
        foreach (var t in ordered)
        {
            string text = t.Text.Trim();
            if (text != "→") continue;
            // The typed-ident entry: the ONE gray arrow below the header, with its
            // entry box BELOW-right of it, not beside it (bundle DirectTo.tsx:
            // arrow y=15, Input y=42 — live 2026-09-24 the box's value sat 52
            // units lower). The same-row search below never matched it, so the
            // "direct to a typed waypoint" row silently disappeared.
            if (t.Color == "gray" && t.Y - headerY > 30)
            {
                m.HasEntry = m.HasEntry || ordered.Any(o =>
                    o.Y - t.Y >= -8 && o.Y - t.Y <= 70 && o.X > t.X && o.X - t.X <= 130
                    && o.Text.Trim('▯', '□', '-', '.', ' ').Length == 0 && InVbox(o));
                continue;
            }
            // The row's ident: the next token on the same text row, inside a vbox
            // that starts right of the arrow. Nothing there → not a leg row (the
            // dialog header draws a bare arrow too).
            var ident = ordered.FirstOrDefault(o =>
                Math.Abs(o.Y - t.Y) <= 8 && o.X > t.X && o.X - t.X <= 130
                && o.Text.Trim().Length > 0 && o.Text.Trim() != "→" && InVbox(o));
            if (ident == default) continue;
            string id = ident.Text.Trim();
            bool placeholder = id.Trim('▯', '□', '-', '.', ' ').Length == 0;
            if (t.Color == "gray" || placeholder)
            {
                // the typed-ident entry row
                m.HasEntry = m.HasEntry || placeholder;
                continue;
            }
            var leg = new DirectToLeg { Ident = id, Active = ident.Color == "magenta" };
            int occ = identOcc.TryGetValue(id, out int o) ? o : 0;
            identOcc[id] = occ + 1;
            leg.IdentOcc = occ;
            // The VERT half: "VERT →" on the same row; its altitude sits in a vbox
            // to ITS right. Gray = disabled (no crossing altitude to fly to).
            var vert = ordered.FirstOrDefault(o =>
                Math.Abs(o.Y - t.Y) <= 8 && o.Text.Trim() == "VERT →");
            if (vert != default)
            {
                leg.VertEnabled = vert.Color != "gray";
                leg.VertOcc = vertOcc++;
                var alt = ordered.FirstOrDefault(o =>
                    Math.Abs(o.Y - vert.Y) <= 8 && o.X > vert.X && o.X - vert.X <= 150
                    && o.Text.Trim().Length > 0 && o.Text.Trim() != "VERT →" && InVbox(o));
                if (alt != default)
                {
                    leg.HasAltBox = true;
                    if (alt.Text.Trim('▯', '□', '-', '.', ' ').Length > 0)
                        leg.VertAlt = alt.Text.Trim();
                }
            }
            m.Legs.Add(leg);
        }

        // The scalar fields (OFFSET, ALT SEL, CRS) parse fine generically now that
        // the inline layout pairs — reuse that pass rather than re-deriving them.
        var generic = ParseFms(tokens, boxes);
        m.Fields = generic.Fields
            .Where(f => f.Label is "OFFSET" or "CRS" or "ALT SEL")
            .ToList();
        // ALT SEL is a READ-OUT of the FCP selected altitude (bundle: a framed
        // display, not an Input), whatever frame is drawn around it.
        foreach (var f in m.Fields.Where(f => f.Label == "ALT SEL")) f.Editable = false;
        // CRS is only an entry box once a direct-to has been chosen; before that
        // it is plain text beside its label (the current course), which the
        // box-gated inline pairing cannot see — and the row vanished. Read it.
        if (!m.Fields.Any(f => f.Label == "CRS"))
        {
            var crs = ordered.FirstOrDefault(o => o.Color == "gray" && o.Text.Trim() == "CRS");
            if (crs != default)
            {
                var val = ordered.FirstOrDefault(o => o.Color != "gray" && Math.Abs(o.Y - crs.Y) <= 12
                                                      && o.X > crs.X && o.X - crs.X <= 120);
                if (val != default)
                    m.Fields.Add(new FmsField
                    {
                        Label = "CRS", Value = val.Text.Trim() + "°", Editable = false, Y = crs.Y
                    });
            }
        }
        return m;
    }

    /// <summary>The key that clears the active speed restriction, drawn as a bare "DEL" beside
    /// ACTIVE TGT SPD (v1.0.14, PERF ▸ CLB / CRZ / DES).</summary>
    internal const string ClearActiveSpeedKey = "DEL";

    /// <summary>
    /// The active VNAV block at the foot of PERF ▸ CLB / CRZ / DES (v1.0.14), one row per fact. It is
    /// a two-column read-out whose left and right halves share rows, so the generic pass ran both
    /// "TTG/DTG" readings into one line with nothing saying which was which. Returns the rows and the
    /// tokens they used; empty when the block is not on the page. The DEL key is left to the caller
    /// when it can be pressed, and swallowed when the aircraft has it disabled.
    /// </summary>
    internal static List<FmsLine> ParseActiveVnav(IReadOnlyList<WinToken> tokens, out HashSet<int> used)
    {
        var rows = new List<FmsLine>();
        var claimed = new HashSet<int>();
        used = claimed;
        int spd = IndexOf("ACTIVE TGT SPD"), alt = IndexOf("ACTIVE TGT ALT");
        if (spd < 0 || alt < 0) return rows;
        double split = tokens[alt].X - 20, top = tokens[spd].Y;

        int IndexOf(string label)
        {
            for (int i = 0; i < tokens.Count; i++)
                if (tokens[i].Color == "gray" && tokens[i].Text.Trim() == label) return i;
            return -1;
        }
        bool SameSide(WinToken t, WinToken label) => t.X < split == label.X < split;
        // Values in the 'from'..'to' band under a label, in its own column.
        List<WinToken> Under(WinToken label, double from, double to, double minX = double.MinValue)
        {
            var hits = Enumerable.Range(0, tokens.Count)
                .Where(i => tokens[i].Color is not ("gray" or "dim") && !tokens[i].Clickable && !claimed.Contains(i)
                            && SameSide(tokens[i], label) && tokens[i].X >= minX
                            && tokens[i].Y - label.Y >= from && tokens[i].Y - label.Y <= to)
                .OrderBy(i => tokens[i].Y).ThenBy(i => tokens[i].X).ToList();
            foreach (int i in hits) claimed.Add(i);
            return hits.Select(i => tokens[i]).ToList();
        }
        static string Join(IEnumerable<WinToken> ts) => string.Join(" ", ts.Select(t => t.Text.Trim()));
        // "0:12/ 34.5" beside the TTG/DTG label in this column and band.
        string TimeAndDistance(WinToken label, double from, double to)
        {
            int l = Enumerable.Range(0, tokens.Count).FirstOrDefault(i => tokens[i].Text.Trim() == "TTG/DTG"
                && SameSide(tokens[i], label)
                && tokens[i].Y - label.Y >= from && tokens[i].Y - label.Y <= to, -1);
            if (l < 0) return "";
            claimed.Add(l);
            for (int i = 0; i < tokens.Count; i++)
                if (tokens[i].Color == "gray" && tokens[i].Text.Trim() == "NM"
                    && Math.Abs(tokens[i].Y - tokens[l].Y) <= 10 && SameSide(tokens[i], label)) claimed.Add(i);
            string[] parts = Join(Under(tokens[l], -10, 10, tokens[l].X)).Split('/');
            if (parts.Length != 2) return parts[0].Length > 0 ? ", " + parts[0] : "";
            string time = parts[0].Trim(), dist = parts[1].Trim();
            return (time.Contains('-') ? "" : $", in {time}") + $", {dist} miles";
        }
        void Fact(string label, string name, Func<WinToken, string>? tail = null)
        {
            int i = IndexOf(label);
            if (i < 0) return;
            claimed.Add(i);
            // First: the time and distance share the value's row and column.
            string rest = tail?.Invoke(tokens[i]) ?? "";
            string value = Join(Under(tokens[i], 15, 55));
            rows.Add(new FmsLine($"{name}: {(value.Length > 0 ? value : "none")}{rest}", tokens[i].Y));
        }

        Fact("ACTIVE MAX SPD", "Active maximum speed");
        Fact("ACTIVE TGT SPD", "Active target speed");
        Fact("NEXT TGT SPD", "Next target speed", l => TimeAndDistance(l, 20, 55));
        // The altitude is one row under its heading; TOC / TOD or the next altitude leg is the
        // row below it, with its angle at the right.
        claimed.Add(alt);
        string target = Join(Under(tokens[alt], 15, 52));
        rows.Add(new FmsLine($"Active target altitude: {(target.Length > 0 ? target : "none")}", tokens[alt].Y));
        var point = Under(tokens[alt], 60, 92);
        if (point.Count > 0)
            rows.Add(new FmsLine(string.Join(", angle ", point.Select(t => t.Text.Trim()))
                                 + TimeAndDistance(tokens[alt], 95, 130), tokens[alt].Y + 1));
        int cstr = IndexOf("NEXT ALT CSTR");
        if (cstr >= 0)
        {
            claimed.Add(cstr);
            var parts = Under(tokens[cstr], 15, 92);
            rows.Add(new FmsLine("Next altitude constraint: " + string.Join(" at ", parts.Select(t => t.Text.Trim()))
                                 + TimeAndDistance(tokens[cstr], 95, 135), tokens[cstr].Y));
        }
        for (int i = 0; i < tokens.Count; i++)
            if (tokens[i].Text.Trim() == ClearActiveSpeedKey && !tokens[i].Clickable
                && Math.Abs(tokens[i].Y - top) <= 60) claimed.Add(i);
        return rows;
    }

    /// <summary>
    /// ROUTE ▸ POS REPORT and FLT LOG: read-outs only, drawn as rows of gray label, value, gray unit,
    /// with a waypoint name on its own row above its figures. The generic pass paired a label with
    /// the waypoint name BELOW it ("ETE: (INTC)") and read an empty log as bare units (live v1.0.14).
    /// One row per screen row, each label with its own value or "none". Empty on any other page.
    /// </summary>
    internal static List<FmsLine> ParseReportPage(IReadOnlyList<WinToken> tokens, out HashSet<int> used)
    {
        used = new HashSet<int>();
        var rows = new List<FmsLine>();
        bool Has(string label) => tokens.Any(t => t.Color == "gray" && t.Text.Trim() == label);
        if (!(Has("TIME ALOFT") && Has("DIST FLOWN")) && !(Has("AVG TAS") && Has("AIR DIST"))) return rows;

        var body = Enumerable.Range(0, tokens.Count)
            .Where(i => !tokens[i].Clickable && tokens[i].Y is > 120 and < 1040)
            .OrderBy(i => tokens[i].Y).ToList();
        for (int start = 0; start < body.Count;)
        {
            double y = tokens[body[start]].Y;
            int end = start;
            while (end < body.Count && tokens[body[end]].Y - y <= LineTolY) end++;
            var row = body.GetRange(start, end - start);
            start = end;

            var parts = new List<string>();
            string label = "", value = "";
            void Flush()
            {
                if (label.Length > 0) parts.Add(value.Length > 0 ? $"{label} {value}" : $"{label} none");
                else if (value.Length > 0) parts.Add(value);
                label = value = "";
            }
            foreach (int i in row.OrderBy(i => tokens[i].X))
            {
                used.Add(i);
                string text = tokens[i].Text.Trim();
                bool isUnit = tokens[i].Color == "gray" && (UnitLabels.Contains(text));
                if (isUnit) { if (value.Length > 0) value += " " + text; continue; }
                // A zero total is drawn gray: a figure is never a label.
                if (tokens[i].Color == "gray" && !char.IsDigit(text.FirstOrDefault())) { Flush(); label = text; }
                else value = value.Length > 0 ? value + " " + text : text;
            }
            Flush();
            // A lone label is a heading ("MID PT"), not a reading with no value.
            if (parts.Count == 1 && row.Count == 1 && parts[0].EndsWith(" none", StringComparison.Ordinal))
                parts[0] = parts[0][..^5];
            if (parts.Count > 0) rows.Add(new FmsLine(string.Join(", ", parts), y));
        }
        return rows;
    }

    /// <summary>
    /// Read-out tables whose row name is a white value, not a gray label, so the generic pass lost
    /// which row a figure belongs to (all live v1.0.14, 2026-12-22): the THRUST dialog's N1 limits, the
    /// MESSAGES dialog, POS ▸ FMS and FPLN ▸ WIND/TEMP. Winds cannot be typed on this aircraft (its
    /// wind boxes have no submit handler); they arrive through FPLN WIND REQ. Empty on other pages.
    /// </summary>
    internal static List<FmsLine> ParseTablePage(IReadOnlyList<WinToken> tokens, out HashSet<int> used)
    {
        var taken = used = new HashSet<int>();
        var rows = new List<FmsLine>();
        int Gray(string text, int from = 0)
        {
            for (int i = from; i < tokens.Count; i++)
                if (tokens[i].Color == "gray" && tokens[i].Text.Trim() == text) return i;
            return -1;
        }
        // The non-clickable tokens of one screen row, left to right.
        List<int> RowAt(double y, double minX = 0, double maxX = 740) => Enumerable.Range(0, tokens.Count)
            .Where(i => !tokens[i].Clickable && Math.Abs(tokens[i].Y - y) <= LineTolY && tokens[i].X >= minX && tokens[i].X < maxX)
            .OrderBy(i => tokens[i].X).ToList();
        string Take(IEnumerable<int> idx)
        {
            var list = idx.ToList();
            foreach (int i in list) taken.Add(i);
            return string.Join(" ", list.Select(i => tokens[i].Text.Trim()));
        }

        int title = Gray("THRUST");
        if (title >= 0 && Gray("MODE TRANS") >= 0)
        {
            taken.Add(title);
            for (int u = Gray("%N1"); u >= 0; u = Gray("%N1", u + 1))
            {
                var row = RowAt(tokens[u].Y, 0, tokens[u].X);
                int value = row.LastOrDefault(i => char.IsDigit(tokens[i].Text.Trim().FirstOrDefault()), -1);
                // The mode may be a button when it can be picked: name the row by it either way.
                int mode = Enumerable.Range(0, tokens.Count).Where(i => Math.Abs(tokens[i].Y - tokens[u].Y) <= LineTolY
                    && tokens[i].X < 350 && tokens[i].Text.Trim() != "NEXT").DefaultIfEmpty(-1).MaxBy(i => i < 0 ? -1 : tokens[i].X);
                if (value < 0 || mode < 0) continue;
                bool next = row.Any(i => tokens[i].Text.Trim() == "NEXT");
                foreach (int i in row) taken.Add(i);
                taken.Add(u);
                rows.Add(new FmsLine($"{tokens[mode].Text.Trim()}: {tokens[value].Text.Trim()} percent N1"
                    + (tokens[mode].Color == "magenta" ? ", active" : "") + (next ? ", next" : ""), tokens[u].Y));
            }
            return rows;
        }

        int newMsg = Gray("NEW MESSAGES"), oldMsg = Gray("OLD MESSAGES");
        if (newMsg >= 0 && oldMsg >= 0)
        {
            taken.Add(newMsg); taken.Add(oldMsg);
            for (int i = 0; i < tokens.Count; i++)
            {
                if (tokens[i].Color == "gray" && tokens[i].Text.StartsWith("MESSAGES", StringComparison.Ordinal)) { taken.Add(i); continue; }
                if (tokens[i].Clickable || tokens[i].Color == "gray" || tokens[i].Y <= tokens[newMsg].Y
                    || Math.Abs(tokens[i].X - tokens[newMsg].X) > 30) continue;
                string kind = tokens[i].Y < tokens[oldMsg].Y ? "New" : "Old", text = tokens[i].Text.Trim();
                taken.Add(i);
                rows.Add(new FmsLine(text == "NONE" ? $"{kind} messages: none" : $"{kind} message: {text}", tokens[i].Y));
            }
            return rows;
        }

        if (Gray("P-RAIM AVAILABILITY") >= 0 && Gray("EPU") >= 0)
        {
            foreach (string head in new[] { "TRK/GS", "EPU", "SENSORS", "FMS POS DIFF" })
                for (int i = Gray(head); i >= 0; i = Gray(head, i + 1)) taken.Add(i);
            foreach (string side in new[] { "FMS1", "FMS2" })
            {
                int label = Gray(side);
                if (label < 0) continue;
                taken.Add(label);
                double y = tokens[label].Y;
                rows.Add(new FmsLine($"{side} position {Take(RowAt(y, 40, 400))}, track and ground speed "
                    + $"{Take(RowAt(y, 400, 600))}, EPU {Take(RowAt(y, 600))}", y));
            }
            int sensors = Gray("SENSORS"), raim = Gray("P-RAIM AVAILABILITY");
            foreach (int i in Enumerable.Range(0, tokens.Count).Where(i => tokens[i].X < 100 && tokens[i].Color != "gray"
                && tokens[i].Y > tokens[sensors].Y && tokens[i].Y < tokens[raim].Y).OrderBy(i => tokens[i].Y).ToList())
            {
                taken.Add(i);
                double y = tokens[i].Y;
                rows.Add(new FmsLine($"Sensor {tokens[i].Text.Trim()}, difference from FMS position {Take(RowAt(y, 200, 440))}, "
                    + $"track and ground speed {Take(RowAt(y, 440))}", y));
            }
            // Heading over an all-gray (unavailable) block: paired as a label it read "RNP: INITIALIZATION".
            int init = Gray("INITIALIZATION");
            if (init >= 0) { taken.Add(init); rows.Add(new FmsLine("Initialization", tokens[init].Y)); }
            return rows;
        }

        int climb = Gray("CLIMB"), waypoints = Gray("WAYPOINTS"), descent = Gray("DESCENT");
        if (climb >= 0 && waypoints >= 0 && descent >= 0 && tokens.Any(t => t.Text.Trim() == "FPLN WIND REQ"))
        {
            foreach (string head in new[] { "ALT", "OAT(°C)", "WIND" }) { int i = Gray(head); if (i >= 0) taken.Add(i); }
            string at = tokens.Where(t => t.Clickable && t.X < 200 && t.Y > tokens[waypoints].Y && t.Y < tokens[descent].Y - 20)
                .Select(t => t.Text.Trim()).FirstOrDefault() ?? "";
            var sections = new[]
            {
                (Name: "Climb wind", Head: climb, From: tokens[climb].Y - 20, To: tokens[waypoints].Y),
                (Name: at.Length > 0 ? $"Wind at {at}" : "Waypoint wind", Head: waypoints, From: tokens[waypoints].Y, To: tokens[descent].Y - 20),
                (Name: "Descent wind", Head: descent, From: tokens[descent].Y - 20, To: 1050.0),
            };
            foreach (var sec in sections)
            {
                taken.Add(sec.Head);
                int n = 0;
                foreach (double y in Enumerable.Range(0, tokens.Count).Where(i => !tokens[i].Clickable && tokens[i].X is > 250 and < 280
                    && tokens[i].Y > sec.From && tokens[i].Y < sec.To).Select(i => tokens[i].Y).OrderBy(y => y).ToList())
                {
                    string alt = Take(RowAt(y, 250, 370)), oat = Take(RowAt(y, 370, 455)), wind = Take(RowAt(y, 455));
                    if (!(alt + wind).Any(char.IsDigit)) continue;
                    rows.Add(new FmsLine($"{sec.Name} {++n}: {alt}, {oat} °C, {wind}", y));
                }
                if (n == 0) rows.Add(new FmsLine($"{sec.Name}: none loaded", tokens[sec.Head].Y));
            }
            rows.Add(new FmsLine("Winds cannot be typed here, FPLN WIND REQ loads them", tokens[climb].Y - 60));
        }
        return rows;
    }

    internal static FmsModel ParseFms(IReadOnlyList<WinToken> tokens, IReadOnlyList<WinBox>? boxes = null)
    {
        var vnavRows = ParseActiveVnav(tokens, out var vnavUsed);
        bool vnav = vnavRows.Count > 0;
        if (!vnav) vnavRows = ParseReportPage(tokens, out vnavUsed);
        if (vnavRows.Count == 0) vnavRows = ParseTablePage(tokens, out vnavUsed);
        if (vnavRows.Count > 0)
        {
            var rest = ParseFms(tokens.Where((_, i) => !vnavUsed.Contains(i)).ToList(), boxes);
            rest.OrphanRows.AddRange(vnavRows);
            rest.HasActiveVnav = vnav;
            rest.Lines = ComposeLines(tokens);
            return rest;
        }
        var m = new FmsModel();
        var consumedAsValue = new HashSet<int>();
        var labelIdx = new List<int>();
        var chrome = new HashSet<int>();          // header/tile tokens — never orphans

        // ROUTE ▸ LEGS is a repeating TABLE, not a label/value form: group it into
        // one row per leg FIRST and mark those tokens consumed, so the generic
        // passes below never re-emit "266° 29.9", "GENOS" and "2.00" as three
        // separate rows. Every other page leaves legConsumed empty and behaves
        // exactly as before.
        var legConsumed = new HashSet<int>();
        if (A220FmsLegParsing.IsLegsPage(tokens))
        {
            m.Legs = A220FmsLegParsing.ParseLegs(tokens, out legConsumed);
            m.PredictionIsFuel = A220FmsLegParsing.PredictionIsFuel(tokens);
        }

        for (int i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            if (t.Text is "FMS1" or "FMS2") { if (m.Side.Length == 0) m.Side = t.Text; chrome.Add(i); continue; }
            if (t.Text is "ACT" or "MOD" or "SEC" && m.Mode.Length == 0 && t.Y < 60) { m.Mode = t.Text; chrome.Add(i); continue; }
            if (FmsTiles.Contains(t.Text) && t.Y < 60) { m.Tiles.Add(t.Text); chrome.Add(i); continue; }
            // A unit drawn just right of a value ("+18" "°C") is that value's
            // annotation, never a field label. As a label it paired INLINE with the
            // next field's box and beat that field's own label: the PERF ▸ ARR page
            // read RWY WIND as "°C", then QNH and ALT as "°C QNH" / "°C ALT" (live
            // 2026-09-24). TrailingUnitIndex still attaches it to its value.
            if (t.Color == "gray" && !IsUnitOfValue(tokens, i)) labelIdx.Add(i);
        }

        // Value-box rects (the drawn frame around ENTERABLE fields). Whether "no
        // vbox" means "nothing editable" or "editability unknown" depends on the
        // scrape's vintage: a scrape carrying Clickable markers comes from the
        // current agent, whose vbox pass definitely ran — there, an empty box list
        // is the TRUTH (the DBASE status page has no editable field at all, and
        // reading its every value as "edit box" was part of the "FMS is a mess"
        // report). Without markers (dialog scrapes, fixtures, an older agent) the
        // old default-everything-editable fallback stands, so nothing is hidden.
        var valueBoxes = boxes?.Where(b => b.Kind == "vbox" && b.W > 0 && b.H > 0).ToList();
        bool haveBoxes = valueBoxes is { Count: > 0 };
        bool haveClickInfo = tokens.Any(t => t.Clickable);

        bool InAnyBox(WinToken t) => haveBoxes && valueBoxes!.Any(b =>
            t.X >= b.X - 6 && t.X <= b.X + b.W + 6 && t.Y >= b.Y - 8 && t.Y <= b.Y + b.H + 8);

        // Pass 1: each label's BEST value, by exactly the rules the agent's
        // bestValueNode clicks with (the form reads with one rule set and clicks
        // with the other, so they must agree).
        var occurrence = new Dictionary<string, int>();
        var cands = new List<(int Label, int Value, int Tier, double Dx, int Occ)>();
        foreach (int li in labelIdx)
        {
            var label = tokens[li];
            int occ = occurrence.TryGetValue(label.Text, out int o) ? o : 0;
            occurrence[label.Text] = occ + 1;

            if (legConsumed.Contains(li)) continue;
            int best = -1, bestTier = int.MaxValue;
            double bestDx = double.MaxValue;
            for (int i = 0; i < tokens.Count; i++)
            {
                if (i == li || tokens[i].Color == "gray" || legConsumed.Contains(i)) continue;
                // A "…" soft key is an ACTION, never a field's value. On the legs
                // page the pinned THRUST… sits ~49 px under the ALTN heading and
                // was being paired as "ALTN: THRUST…".
                if (tokens[i].Text.EndsWith("…", StringComparison.Ordinal)) continue;
                double dy = tokens[i].Y - label.Y;
                // Fusion draws fields in TWO layouts: value ~34 px BELOW the label
                // (pages, CROSSING), or INLINE — label with the value box directly
                // to its right on the same text row ("OFFSET [---.-] NM",
                // "CRS [255]°" — live Direct-To dialog 2026-07-30). The inline
                // form only counts when the value really sits in a vbox that
                // starts at/after the label: without the box gate, any white token
                // to the right of a gray label (a table cell, a chrome pair) would
                // false-pair.
                bool below = dy >= FieldMinDy && dy <= FieldMaxDy;
                bool inline_ = Math.Abs(dy) <= 8 && tokens[i].X > label.X;
                if (!below && !inline_) continue;
                double dx = Math.Abs(tokens[i].X - label.X);
                // The renderer CENTERS a short label over its value box instead of
                // left-aligning it (live 2026-07-30: the CROSSING dialog's "AT"
                // label sat at x=413 over the altitude box at x=342..445, value
                // "8000" at x=349 — dx 64, so the plain-dx test dropped the edit
                // box the pilot needed, while "AT/ABOVE" at dx 7 paired fine). A
                // label and value that fall inside the SAME value-box x-range are
                // the same field whatever their dx.
                bool sharedBox = haveBoxes && valueBoxes!.Any(b =>
                    label.X >= b.X - 6 && label.X <= b.X + b.W + 6 &&
                    tokens[i].X >= b.X - 6 && tokens[i].X <= b.X + b.W + 6 &&
                    tokens[i].Y >= b.Y - 8 && tokens[i].Y <= b.Y + b.H + 8);
                // 180, not 130: the FUEL page's "NUMBER OF PAX" entry box sits
                // 162 units right of its label (bundle Fuel.tsx: label x=8,
                // input x=170), the DEPARTURES dialog's OTHER AIRPORT box 172 —
                // with 130 those fields were unreachable. Keep in sync with the
                // agent's bestValueNode.
                bool inlineBoxed = inline_ && haveBoxes && valueBoxes!.Any(b =>
                    tokens[i].X >= b.X - 6 && tokens[i].X <= b.X + b.W + 6 &&
                    tokens[i].Y >= b.Y - 8 && tokens[i].Y <= b.Y + b.H + 8 &&
                    b.X >= label.X - 6 && b.X - label.X <= 180);
                // INLINE beats BELOW, and only then is nearest-dx used. In the
                // FUEL page's entry tables the row BELOW a label is the NEXT
                // field's box, sitting at the SAME dx as this label's own inline
                // box — a flat nearest-dx pick resolved that tie by DOM order,
                // i.e. by luck. Tiering makes the label's own row always win.
                // Keep in sync with the agent's bestValueNode.
                int tier = inlineBoxed ? 0
                    : below && (dx < FieldMaxDx || sharedBox) ? 1
                    : int.MaxValue;
                if (tier == int.MaxValue) continue;
                if (tier < bestTier || (tier == bestTier && dx < bestDx))
                { bestTier = tier; bestDx = dx; best = i; }
            }
            if (best < 0) continue;
            // A genuine PRESSABLE (soft key, SELECT) is never a field's value —
            // the SELECT WPT picker's header paired with the first SELECT button
            // as "SELECT WPT - TLA, edit box: SELECT". Drop the label rather than
            // fall back to a second-best value the agent's click would not pick.
            // (A pressable READ-OUT — the Direct-To dialog's ALT SEL "---" — is
            // still a value: only a worded key is excluded.)
            if (tokens[best].Clickable && !tokens[best].Dropdown
                && tokens[best].Text.Any(char.IsLetter)) continue;
            cands.Add((li, best, bestTier, bestDx, occ));
        }

        // Pass 2: ONE label per value. A column heading pairs BELOW with the
        // first cell under it while that cell's own row label pairs INLINE with
        // it, so the FUEL page read every entry twice under two names ("WT(LB),
        // edit box: 101000" AND "ZFW, edit box: 101000"; "FUEL PLANNING(LB)" AND
        // "BLOCK") and the INIT page's "AVG WIND" heading duplicated the CLB row
        // (live 2026-09-24). The closest claim wins (inline before below, then
        // nearest dx, then the earlier label); the loser is a heading and reads
        // as plain text. Only a label's OWN best value is ever used — never a
        // second-best — so the agent's click still lands where the row says.
        var winner = new Dictionary<int, (int Label, int Value, int Tier, double Dx, int Occ)>();
        foreach (var c in cands)
            if (!winner.TryGetValue(c.Value, out var w)
                || c.Tier < w.Tier || (c.Tier == w.Tier && c.Dx < w.Dx))
                winner[c.Value] = c;

        var pairedLabels = new HashSet<int>();
        var fieldOf = new Dictionary<int, (FmsField Field, int Tier, int LabelIdx)>();   // by value index
        foreach (var c in cands.Where(c => winner[c.Value] == c))
        {
            var label = tokens[c.Label];
            consumedAsValue.Add(c.Value);
            pairedLabels.Add(c.Label);
            // ReadOnly: the agent saw a framed READ-OUT (an Input with no submit
            // handler — the FUEL page's computed RESERVE weight), which the box
            // frame alone cannot tell from an entry field.
            bool editable = !tokens[c.Value].ReadOnly && (haveBoxes ? InAnyBox(tokens[c.Value]) : !haveClickInfo);
            // The UNIT is drawn as its own gray label just right of the value
            // ("HOLD SPD" / "200" / "KT" — live hold dialog 2026-07-30), so a
            // value spoken alone loses it: "hold speed 200" then, rows later, a
            // bare "KT". Attach it to the value it annotates.
            string value = tokens[c.Value].Text;
            int unitIdx = TrailingUnitIndex(tokens, c.Value);
            if (unitIdx >= 0) { value = $"{value} {tokens[unitIdx].Text.Trim()}"; pairedLabels.Add(unitIdx); }
            // A bare TRANS is one of two on the ARR summary (TRANS | STAR | TRANS |
            // APPR) — name which, as the ARRIVALS dialog already does.
            // (Bare "TRANS" only: a counted dialog heading "TRANS(3)" keeps its raw
            // label, the dialog renderer reads the count off it.)
            string? qualified = label.Text.Trim() == "TRANS" ? QualifyListHeading(tokens, label) : null;
            var field = new FmsField
            {
                SpokenLabel = qualified != null && qualified != "TRANS" ? qualified : null,
                Label = label.Text, Value = value, Occurrence = c.Occ, Editable = editable,
                // A chooser is never a typeable box, whatever frame it is drawn in.
                IsDropdown = tokens[c.Value].Dropdown,
                OptionCount = tokens[c.Value].Options,
                Min = tokens[c.Value].Min, Max = tokens[c.Value].Max,
                Y = label.Y, X = label.X
            };
            fieldOf[c.Value] = (field, c.Tier, c.Label);
            m.Fields.Add(field);
        }

        // A label drawn over TWO lines ("RESERVE/" above "CONTINGENCY") is one
        // name: the first line ends in a slash, the second sits directly under it
        // and pairs with nothing of its own.
        foreach (var (field, _, li) in fieldOf.Values)
        {
            if (!field.Label.EndsWith("/", StringComparison.Ordinal)) continue;
            var own = tokens[li];
            int next = labelIdx.FirstOrDefault(n => !pairedLabels.Contains(n) && !legConsumed.Contains(n)
                && tokens[n].Y - own.Y >= 10 && tokens[n].Y - own.Y <= 30
                && Math.Abs(tokens[n].X - own.X) <= 60, -1);
            if (next < 0) continue;
            field.SpokenLabel = field.Label + tokens[next].Text;
            pairedLabels.Add(next);
        }

        // A TABLE cell paired BELOW its column heading also belongs to the row it
        // sits on: name it by both ("ZFW CG(%MAC)"), taking the row's name from
        // the INLINE field whose value shares the row, left of it.
        foreach (var (vi, (field, tier, _)) in fieldOf)
        {
            if (tier != 1) continue;
            var v = tokens[vi];
            var row = fieldOf.Where(kv => kv.Value.Tier == 0 && kv.Key != vi
                                          && Math.Abs(tokens[kv.Key].Y - v.Y) <= 8 && tokens[kv.Key].X < v.X)
                             .OrderByDescending(kv => tokens[kv.Key].X)
                             .Select(kv => kv.Value.Field).FirstOrDefault();
            if (row != null)
            {
                field.SpokenLabel = $"{row.Name} {field.Label}";
                field.Y = row.Y; field.X = v.X;    // read with its row, not up at the heading
            }
        }

        // A boxed value NO label claimed (the FUEL page's contingency-percent box,
        // drawn beside the reserve box it qualifies) is still a field the pilot
        // must be able to reach: name it after the field on its row plus its own
        // unit ("RESERVE/CONTINGENCY %") and address it by POSITION. Before, it
        // was glued into an unrelated orphan line ("LW ▯▯.▯ %") and unreachable.
        if (haveBoxes)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                var t = tokens[i];
                if (consumedAsValue.Contains(i) || chrome.Contains(i) || legConsumed.Contains(i)) continue;
                if (t.Color == "gray" || t.Clickable || t.ReadOnly || !InAnyBox(t)) continue;
                var row = fieldOf.Where(kv => Math.Abs(tokens[kv.Key].Y - t.Y) <= 8 && tokens[kv.Key].X < t.X)
                                 .OrderByDescending(kv => tokens[kv.Key].X)
                                 .Select(kv => kv.Value.Field).FirstOrDefault();
                if (row == null) continue;
                int unitIdx = TrailingUnitIndex(tokens, i);
                // PERF ▸ ARR draws VREF as "[125] + [--]": the second box is the
                // speed ADDITIVE, and the "+" between the boxes says so. Before,
                // it read "VREF second box" with a stray "+" line under it.
                int plusIdx = -1;
                for (int p = 0; p < tokens.Count && plusIdx < 0; p++)
                    if (tokens[p].Text.Trim() == "+" && tokens[p].Color != "gray"
                        && Math.Abs(tokens[p].Y - t.Y) <= 8 && tokens[p].X < t.X && t.X - tokens[p].X <= 80)
                        plusIdx = p;
                string name = unitIdx >= 0 ? $"{row.Name} {tokens[unitIdx].Text}"
                    : plusIdx >= 0 ? $"{row.Name} additive"
                    : $"{row.Name} second box";
                if (unitIdx >= 0) pairedLabels.Add(unitIdx);
                if (plusIdx >= 0) pairedLabels.Add(plusIdx);
                consumedAsValue.Add(i);
                m.Fields.Add(new FmsField
                {
                    Label = name, Value = t.Text, Editable = true,
                    IsDropdown = t.Dropdown, OptionCount = t.Options,
                    Min = t.Min, Max = t.Max,
                    ClickX = t.X, ClickY = t.Y, Y = row.Y, X = t.X
                });
            }
        }

        // A pending modification is the MODE flag reading "MOD", NOT an on-screen
        // "EXEC" soft key. The A220's EXEC is a PHYSICAL key on the MKP with its own
        // lamp (MKP.xml, driven by `L:A22X Flight Plan Modified`) — the FMS window
        // never renders the word "EXEC" at all, so the old `Any(t => t.Text ==
        // "EXEC")` test was ALWAYS false and the "EXEC available" cue could never
        // fire. The renderer's own mode strings are ACT / SEC / MOD.
        m.ExecAvailable = m.Mode == "MOD";
        var consumedAsButton = new HashSet<int>();
        for (int i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            if (consumedAsValue.Contains(i) || chrome.Contains(i) || legConsumed.Contains(i)) continue;
            if (t.Color is "gray" or "dim") continue;
            if (t.Text.Length < 2 && !char.IsLetter(t.Text.FirstOrDefault())) continue;
            if (t.Text.All(char.IsDigit)) continue;
            // A run of dashes/placeholder glyphs is an EMPTY slot, not a button —
            // "-----, button" is a row the user can only be misled by.
            if (t.Text.Trim('-', '–', '—', '.', '▯', '□', ' ').Length == 0) continue;
            // With clickability info present, ONLY genuinely pressable tokens are
            // buttons — a DBASE table cell ("BD-500-1A11") or a date range is data,
            // and reading it as "…, button" was exactly the reported soup. Without
            // the info (dialog scrapes, fixtures) the text heuristic stands.
            if (haveClickInfo && !t.Clickable) continue;
            m.ButtonRows.Add(new FmsButton(t.Text, t.Y, t.X, t.Color, ClickOccurrence(tokens, i)));
            consumedAsButton.Add(i);
        }

        m.Lines = ComposeLines(tokens);

        // Anything no field/button/tile row claimed (bare numbers, dim dashes,
        // unpaired gray headings…) still reaches the user — as plain rows, not a
        // duplicated full-page dump.
        bool Free(int i) => !chrome.Contains(i) && !consumedAsValue.Contains(i) && !consumedAsButton.Contains(i)
                            && !pairedLabels.Contains(i) && !legConsumed.Contains(i);
        bool NothingBelow(WinToken h) => !tokens.Any(t => t.Y - h.Y >= FieldMinDy && t.Y - h.Y <= FieldMaxDy
                                                          && Math.Abs(t.X - h.X) <= 20);
        // A gray READ-OUT under its gray heading ("AIRPORT (PERF)" over "LGAV")
        // is one line, not two unrelated ones. Only when the value is alone on its
        // row, so a heading over a sub-heading row is untouched.
        var grayPairs = new Dictionary<int, int>();
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!Free(i) || tokens[i].Color != "gray" || tokens[i].Text.Trim() == "TRANS") continue;
            for (int j = 0; j < tokens.Count; j++)
            {
                if (j == i || !Free(j) || tokens[j].Color != "gray" || grayPairs.ContainsKey(j)) continue;
                double dy = tokens[j].Y - tokens[i].Y;
                if (dy < FieldMinDy || dy > FieldMaxDy || Math.Abs(tokens[j].X - tokens[i].X) >= FieldMaxDx) continue;
                int jj = j;
                if (tokens.Where((o, k) => k != jj && Math.Abs(o.Y - tokens[jj].Y) <= LineTolY).Any()) break;
                grayPairs[i] = j; pairedLabels.Add(j);
                break;
            }
        }
        var orphanTokens = new List<WinToken>();
        var extraRows = new List<FmsLine>();
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!Free(i)) continue;
            var t = tokens[i];
            // An empty transition slot on the ARR summary is a bare gray "TRANS"
            // with nothing under it: say which transition, and that none is set.
            if (t.Color == "gray" && t.Text.Trim() == "TRANS" && NothingBelow(t)
                && QualifyListHeading(tokens, t) is var q && q != "TRANS")
            {
                extraRows.Add(new FmsLine($"{q}: none", t.Y));
                continue;
            }
            if (grayPairs.TryGetValue(i, out int val))
            {
                extraRows.Add(new FmsLine($"{t.Text}: {tokens[val].Text}", t.Y));
                continue;
            }
            // A lone "/" is a separator glyph left over from a composite field.
            if (t.Text.Trim() == "/") continue;
            orphanTokens.Add(t);
        }
        m.OrphanRows = ComposeRows(orphanTokens);
        m.OrphanRows.AddRange(extraRows);
        return m;
    }

    /// <summary>Group tokens into reading-order lines (y within tolerance, x-sorted).</summary>
    internal static List<string> ComposeLines(IReadOnlyList<WinToken> tokens)
        => ComposeRows(tokens).Select(l => l.Text).ToList();

    /// <summary>As <see cref="ComposeLines"/>, keeping each line's y (its first token's).</summary>
    internal static List<FmsLine> ComposeRows(IReadOnlyList<WinToken> tokens)
    {
        var lines = new List<FmsLine>();
        foreach (var group in tokens
            .OrderBy(t => t.Y).ThenBy(t => t.X)
            .Aggregate(new List<List<WinToken>>(), (acc, t) =>
            {
                if (acc.Count > 0 && Math.Abs(acc[^1][0].Y - t.Y) <= LineTolY) acc[^1].Add(t);
                else acc.Add(new List<WinToken> { t });
                return acc;
            }))
        {
            lines.Add(new FmsLine(
                string.Join("  ", group.OrderBy(t => t.X).Select(t => t.Text)),
                group[0].Y));
        }
        return lines;
    }

    // ==== ECL (CHKL) window =================================================

    internal static readonly string[] EclTiles = { "SUMMARY", "NORMAL", "NON-NORMAL", "PROC", "FCTN" };

    internal sealed class EclItem
    {
        public string Text = "";
        /// <summary>null = no checkbox (free text / checklist name / option row).</summary>
        public bool? Checked;
        public string Color = "white";
        public double Y;
    }

    internal sealed class EclModel
    {
        public List<string> Tiles = new();
        /// <summary>Open checklist title, or null when a tile listing (Summary) shows.</summary>
        public string? Title;
        public string? PackName;                 // ECL_BCS3_SYN_072826_KG footer
        public List<EclItem> Items = new();
    }

    private const double BoxPairTolAbove = 8, BoxPairTolBelow = 30;

    internal static EclModel ParseEcl(IReadOnlyList<WinToken> tokens, IReadOnlyList<WinBox> boxes)
    {
        var m = new EclModel();
        var body = new List<WinToken>();
        double titleY = double.NaN;
        foreach (var t in tokens)
        {
            if (EclTiles.Contains(t.Text) && t.Y < 50) { m.Tiles.Add(t.Text); continue; }
            if (t.Text.StartsWith("ECL_", StringComparison.Ordinal)) { m.PackName = t.Text; continue; }
            // Title: centered heading under the tile row (items hug x≈50, the live
            // "Preflight" title sat at x=273).
            if (t.Y is > 50 and < 120 && t.X > 150 && m.Title == null) { m.Title = t.Text; titleY = t.Y; continue; }
            // A long title is drawn over two or three centred lines, 28 units apart.
            if (m.Title != null && t.X > 100 && t.Y - titleY is > 20 and < 36 && t.Y < 160)
            { m.Title += " " + t.Text; titleY = t.Y; continue; }
            body.Add(t);
        }

        var checkboxes = boxes.Where(b => b.Kind == "box").OrderBy(b => b.Y).ToList();
        var claimed = new HashSet<int>();

        foreach (var box in checkboxes)
        {
            var lineTokens = new List<int>();
            for (int i = 0; i < body.Count; i++)
            {
                if (claimed.Contains(i)) continue;
                double dy = body[i].Y - box.Y;
                if (dy >= -BoxPairTolAbove && dy <= BoxPairTolBelow && body[i].X > 40) lineTokens.Add(i);
            }
            if (lineTokens.Count == 0) continue;
            foreach (int i in lineTokens) claimed.Add(i);
            var first = body[lineTokens[0]];
            m.Items.Add(new EclItem
            {
                Text = string.Join(" ", lineTokens.OrderBy(i => body[i].X).Select(i => body[i].Text)),
                Checked = IsBoxChecked(box.Fill),
                Color = first.Color,
                Y = box.Y
            });
        }

        // Remaining body tokens: continuation lines get appended to the item above;
        // anything before the first checkbox (or in a no-checkbox listing) becomes
        // its own boxless row (checklist names on Summary, YES/NO options, notes).
        foreach (var (tok, idx) in body.Select((t, i) => (t, i)).Where(p => !claimed.Contains(p.i)).OrderBy(p => p.t.Y))
        {
            var owner = m.Items.LastOrDefault(it => it.Checked != null && it.Y < tok.Y
                && tok.Y - it.Y < 60 && checkboxes.All(b => !(b.Y > it.Y && b.Y <= tok.Y)));
            if (owner != null) owner.Text += " " + tok.Text;
            else m.Items.Add(new EclItem { Text = tok.Text, Checked = null, Color = tok.Color, Y = tok.Y });
        }
        m.Items.Sort((a, b) => a.Y.CompareTo(b.Y));
        return m;
    }

    /// <summary>Black/none fill = unchecked; anything painted = checked (sensed/ticked).</summary>
    internal static bool IsBoxChecked(string fill)
        => fill.Length != 0 && fill != "none" && fill != "rgb(0, 0, 0)" && fill != "rgba(0, 0, 0, 0)";

    /// <summary>
    /// Normalize a checklist line for matching against checklists.json: strip the
    /// dot-leader run (U+2024 "․" repeated) and everything after it (the response),
    /// collapse whitespace, uppercase. "* Ice detector test․․․․Complete" →
    /// "* ICE DETECTOR TEST".
    /// </summary>
    internal static string NormalizeChallenge(string scrapedLine)
    {
        int i = scrapedLine.IndexOf('․');
        string s = i >= 0 ? scrapedLine[..i] : scrapedLine;
        return string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }
}
