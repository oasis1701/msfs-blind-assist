namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>An ECAM action box beside a line: cyan while the item is still to do (Airbus colours: cyan is
/// an action to take, white an action done).</summary>
public enum EcamBox { None, ToDo, Done }

/// <summary>One line of the warning display: its cells with colours, its baseline, whether the ECAM cursor
/// (the cyan wide frame the ECP wheel moves) is on it, and its action box.</summary>
/// <param name="Choice">On a YES/NO row the ECAM cursor is on: the answer it boxes ("YES" or "NO"), else null.</param>
/// <param name="MoreBelow">A waiting alert with more under it: 2.0.0 draws a white "..." under its title, read on the title's line.</param>
public sealed record EcamLine(IReadOnlyList<DrawnCell> Cells, float Y, bool Selected, EcamBox Box, string? Choice = null, bool MoreBelow = false)
{
    public string Text => string.Join(" ", Cells.Select(c => c.Text));

    /// <summary>The line as spoken: each colour run with its colour ("SURV TCAS STBY, amber").</summary>
    public string Spoken => A350DrawLayout.Speak(Cells);
}

/// <summary>The center upper unit read as the pilot sees it: the engine block, the warning display, the SD page and
/// the SD's permanent data line (TAT, SAT, ISA, UTC, GW, CG, FOB).</summary>
/// <param name="EngineDark">The engine and warning display (the engine block, the SD page and the permanent data) is dark while
/// the other reads (the unit's two displays are dark apart, plan v2-01 fix round 1).</param>
/// <param name="WarningDark">The system display (the warning display and the mailbox) is dark while the other reads.</param>
/// <param name="PageMenu">The line of the page menu drawn over the permanent data (<see cref="A350SdPageMenu"/>); null while none is
/// up. The permanent data are then only what it leaves in sight.</param>
/// <param name="MoreAbove">The warning display's green up arrow: a procedure too long for it has lines above the first one shown.</param>
/// <param name="MoreBelow">Its green down arrow: lines below the last one shown.</param>
/// <param name="EngineFrames">The frame the engine display draws round one engine's THR and EGT gauges, a line each
/// (<see cref="A350Ewd.EngineFrameLines"/>); null or empty with none.</param>
public sealed record A350EwdView(
    IReadOnlyList<IReadOnlyList<DrawnCell>> Engine, IReadOnlyList<EcamLine> Warning,
    IReadOnlyList<IReadOnlyList<DrawnCell>> SystemDisplay, IReadOnlyList<IReadOnlyList<DrawnCell>> PermanentData,
    bool Powered, bool EngineDark = false, bool WarningDark = false, string? PageMenu = null, bool MoreAbove = false, bool MoreBelow = false,
    IReadOnlyList<string>? EngineFrames = null);

/// <summary>Turns a draw of the center upper unit into an <see cref="A350EwdView"/> (pure): each of its two displays in its own
/// coordinates (<see cref="Read"/>), a record belonging to a display by its <c>Display</c>, from a whole unit's capture or from its two
/// screens' own readings (<see cref="Pair"/>), which the ECAM monitor, both windows, the SD's status display and the mailbox read (plan
/// v2-05 Task 9: no CTR gauge is composed). Texts are placed at their baseline; a frame belongs to the warning-display row whose glyphs
/// it overlaps most.</summary>
public static class A350Ewd
{
    /// <summary>The display classes of the center upper unit's two displays (A350Units): the engine and warning display on the left,
    /// the system display on the right.</summary>
    public const string EngineWarningClass = "EWD", SystemDisplayClass = "SD";

    /// <summary>A waiting alert's "..." stands about 40 px under its title (live 2.0.0, 2026-12-19): within this it is the title's.</summary>
    private const float MoreBelowReach = 50;
    private const float CursorMinWidth = 60;   // YES's box, the narrowest, is 138 wide
    /// <summary>A row's glyphs sit above its baseline: about the ECAM font's height.</summary>
    private const float GlyphHeight = 22;

    // A dot leader between an item and its action ("APU MASTER SW ......OFF", the T.O memo's "TO CONFIG ..TEST")
    // reads as a colon; a trailing one is dropped. A screen reader would otherwise say "dot" thirty times. A done
    // memo item is drawn with a spaced colon ("FLAPS : TO"), read as the leader is; never between digits (a time).
    private static readonly System.Text.RegularExpressions.Regex Leader = new(@"\s*\.{2,}\s*", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex SpacedColon = new(@"(?<!\d)\s+:\s+", System.Text.RegularExpressions.RegexOptions.Compiled);

    internal static string WithoutLeaders(string text)
    {
        var t = text.Trim();
        return SpacedColon.Replace(Leader.Replace(t, m => m.Index + m.Length == t.Length ? "" : ": "), ": ");
    }

    // The warning display's right column of memos, beside the main column (alerts, procedures and the T.O memo, x 20 to 223); the CLEAR
    // prompt further right (x 673) belongs to its procedure. In the system display's own coordinates (2.0.0: memos at
    // x 417; the 1.2.8 CTR gauge drew the same column 836 further right, at 1240 to 1480).
    private const float MemoColumnX = 404, MemoColumnEnd = 644;

    /// <summary>Whether a warning-display cell (the system display's own coordinates) is in the right column of memos.</summary>
    internal static bool InMemoColumn(DrawnCell c) => c.X >= MemoColumnX && c.X < MemoColumnEnd;

    private static bool IsDotRow(IReadOnlyList<DrawnCell> row) => row.All(c => c.Text.Trim('.', ' ').Length == 0);

    private static float Overlap(float a0, float a1, float b0, float b1) => Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));

    /// <summary>The engine block's thrust reversers, each engine's "REV" with its colour, engine 1 left of the THR label (live
    /// 2026-11-02, landing on 1.2.8: REV at x 256 and 504, THR at 408); none while stowed.</summary>
    public static IReadOnlyList<(int Engine, string Colour)> Reversers(A350EwdView view) =>
        view.Engine.SelectMany(row => row).Where(c => c.Text.Trim() == "REV")
            .Select(c => (Engine: c.X < ReverserSplitX ? 1 : 2, c.Colour)).OrderBy(r => r.Engine).ToList();

    private const float ReverserSplitX = 380;

    /// <summary>A draw of the center upper unit on 2.0.0 (a whole unit's capture, or <see cref="Pair"/>'s): the engine display, the SD page
    /// (<see cref="A350DrawLayout.SystemPage"/>, the place <see cref="A350SdPage.PageRows"/> reads) and the permanent data
    /// from the engine and warning display (class EWD), the warning display from the system display (class SD), each in its own
    /// coordinates (<see cref="A350UnitSplit"/>); a display the draw does not hold is dark.</summary>
    public static A350EwdView Read(A350DrawCapture unit)
    {
        var parts = A350UnitSplit.Split(unit);
        var ewd = parts.Where(p => p.Display.Class == EngineWarningClass).Select(p => p.Own).FirstOrDefault();
        var sd = parts.Where(p => p.Display.Class == SystemDisplayClass).Select(p => p.Own).FirstOrDefault();
        var none = Array.Empty<IReadOnlyList<DrawnCell>>();
        var ewdTexts = ewd?.Texts ?? Array.Empty<DrawnText>();
        return new A350EwdView(
            ewd == null ? none : A350DrawLayout.Rows(A350DrawLayout.Region(ewdTexts, A350DrawLayout.CtrEngineDisplay)),
            sd == null ? Array.Empty<EcamLine>()
                : WarningLines(sd.Texts, sd.Frames, A350DrawLayout.CtrWarningDisplay),
            ewd == null ? none : A350DrawLayout.Rows(A350DrawLayout.Region(ewdTexts, A350DrawLayout.SystemPage)),
            ewd == null ? none : A350DrawLayout.Rows(A350SdPageMenu.InSight(A350DrawLayout.Region(ewdTexts, A350DrawLayout.CtrPermanentData))),
            ewdTexts.Concat(sd?.Texts ?? Array.Empty<DrawnText>()).Any(t => !string.IsNullOrWhiteSpace(t.Text)),
            EngineDark: ewd == null, WarningDark: sd == null, PageMenu: ewd == null ? null : A350SdPageMenu.Line(ewd),
            MoreAbove: Arrow(sd, 309), MoreBelow: Arrow(sd, 969), EngineFrames: ewd == null ? null : EngineFrameLines(ewd));
    }

    /// <summary>The frame round one engine's THR and EGT gauges on the engine display (own coordinates: x 31 to 369 for engine 1, 447 to
    /// 785 for engine 2, y 47 to 256): amber while an alert names that engine (vibration, a failure), white while it starts. Said with the
    /// words of the frame the SD's ENG page draws at the same moments (<see cref="A350SdSymbols"/>). Another colour is not named.</summary>
    internal static IReadOnlyList<string> EngineFrameLines(A350DrawCapture ewd) =>
        (ewd.Shapes ?? Array.Empty<DrawnShape>())
            .Where(s => s.Kind == "stroke" && Math.Abs(s.Y0 - 47) <= 4 && Math.Abs(s.Y1 - 256) <= 4 && Math.Abs(s.X1 - s.X0 - 338) <= 6)
            .Select(s => (Engine: Math.Abs(s.X0 - 31) <= 4 ? 1 : Math.Abs(s.X0 - 447) <= 4 ? 2 : 0, Colour: A350Rgba.NameOf(s.Colour)))
            .Where(f => f.Engine > 0 && f.Colour is "amber" or "white").Distinct().OrderBy(f => f.Engine)
            .Select(f => f.Colour == "amber" ? $"Engine {f.Engine} alert frame: amber" : $"Engine {f.Engine} start sequence: in progress, white")
            .ToList();

    /// <summary>Whether the warning display's left edge holds its green arrow with its top at <paramref name="top"/>: 30 by 36 px at own x 23,
    /// up at y 309 beside the title, down at y 969 (HYD G+Y SYS PRESS LO with four pumps failed, OTHH 2026-12-25, against the cockpit).</summary>
    private static bool Arrow(A350DrawCapture? sd, float top) => sd?.Shapes is { } shapes && shapes.Any(s => s.Kind == "fill"
        && A350Rgba.NameOf(s.Colour) == "green" && Math.Abs(s.X0 - 23) <= 3 && Math.Abs(s.X1 - 53) <= 3 && Math.Abs(s.Y0 - top) <= 3);

    /// <summary>The permanent data line's rows of the engine and warning display's own capture, for the gross weight read-out: what the
    /// draw holds, also under the page menu (<see cref="A350SdPageMenu"/>), whose labels are left out. The read-out answers a question
    /// about the figure; what the screen shows of the line is <see cref="Read"/>'s.</summary>
    public static IReadOnlyList<IReadOnlyList<DrawnCell>> OwnPermanentData(A350DrawCapture engineWarning) =>
        A350DrawLayout.Rows(A350SdPageMenu.WithoutLabels(A350DrawLayout.Region(engineWarning.Texts, A350DrawLayout.CtrPermanentData)));

    /// <summary>The system display's own capture, in its own coordinates, which the mailbox reader (<see cref="A350Mailbox"/>) reads;
    /// null when the draw holds no system display.</summary>
    public static A350DrawCapture? MailboxCapture(A350DrawCapture unit) =>
        A350UnitSplit.Split(unit).Where(p => p.Display.Class == SystemDisplayClass).Select(p => p.Own).FirstOrDefault();

    private const int PairEngineWarning = 1, PairSystemDisplay = 2;

    /// <summary>The unit's draw made of its two screens' own readings (<see cref="A350Screen.EngineWarning"/>,
    /// <see cref="A350Screen.SystemDisplay"/>, in any order), as <see cref="Read"/> reads a whole unit's: each screen's records tagged
    /// with its display, in its own coordinates. A dark screen, or one shown nowhere, is left out (its display then reads dark). Null
    /// when a screen could not be read (no reading for it, or one that failed): without the warning display there is no true picture
    /// (it would read as "No messages").</summary>
    public static A350DrawCapture? Pair(IReadOnlyList<A350ScreenReading?> readings)
    {
        var texts = new List<DrawnText>();
        var frames = new List<DrawnFrame>();
        var elements = new List<DrawnElement>();
        var shapes = new List<DrawnShape>();
        var displays = new List<DrawnDisplay>();
        double ms = 0;
        foreach (var (screen, ptr, cls) in new[]
                 {
                     (A350Screen.EngineWarning, PairEngineWarning, EngineWarningClass), (A350Screen.SystemDisplay, PairSystemDisplay, SystemDisplayClass),
                 })
        {
            if (readings.FirstOrDefault(r => r?.Screen == screen) is not { Failed: false } reading) return null;
            if (reading.Dark || reading.Shown is null) continue;
            var own = reading.Shown.Capture;
            if (!own.Ok) return null;
            int textStart = texts.Count;
            texts.AddRange(own.Texts.Select(t => t with { Display = ptr }));
            frames.AddRange(own.Frames.Select(f => f with { Display = ptr }));
            elements.AddRange(own.Elements.Select(e => e with { Display = ptr, TextStart = e.TextStart + textStart }));
            if (own.Shapes is { } drawn) shapes.AddRange(drawn.Select(s => s with { Display = ptr }));
            displays.Add(new DrawnDisplay(ptr, cls, 0, 0, 1));
            ms = Math.Max(ms, own.Milliseconds);
        }
        return new A350DrawCapture("DU_A350", texts, frames, elements, null, ms) { Shapes = shapes, Displays = displays };
    }

    /// <summary>The warning display's lines from its texts and frames in <paramref name="region"/>, in the system display's own
    /// coordinates; a waiting alert's "..." reads on its title's line, never as a row of dots.</summary>
    private static IReadOnlyList<EcamLine> WarningLines(IReadOnlyList<DrawnText> texts, IReadOnlyList<DrawnFrame> frames, A350Rect region)
    {
        var allRows = A350DrawLayout.Rows(A350DrawLayout.Region(texts, region));
        var dotRows = allRows.Where(IsDotRow).ToList();
        var wdRows = allRows.Where(r => !IsDotRow(r)).ToList();
        var wdFrames = frames.Where(f => region.Contains(f.X, f.Y)).ToList();

        int RowOf(DrawnFrame f)
        {
            int best = -1; float bestOverlap = 0;
            for (int i = 0; i < wdRows.Count; i++)
            {
                float y = wdRows[i][0].Y;
                float o = Overlap(f.Y, f.Y + f.H, y - GlyphHeight, y + 2);
                if (o > bestOverlap) { bestOverlap = o; best = i; }
            }
            return best;
        }

        var selected = new HashSet<int>();
        var cursors = new Dictionary<int, DrawnFrame>();   // the ECAM cursor by row: on a YES/NO row it boxes one answer
        var boxes = new Dictionary<int, EcamBox>();
        foreach (var f in wdFrames)
        {
            int row = RowOf(f);
            if (row < 0) continue;
            string colour = A350Rgba.NameOf(f.Colour);
            // The cursor: cyan on the next action, white once the wheel has moved it elsewhere (OTHH, 2026-12-25: FOR LDG: FLAP LVR 3 boxed
            // white read as nothing selected). The display's scroll bar is a white frame too, 20 px wide and as tall as the list.
            if (f.Wide && colour is "cyan" or "white" && f.W >= CursorMinWidth) { selected.Add(row); cursors[row] = f; }
            else if (!f.Wide && f.W < 30 && f.H < 30)   // an action box (15 x 20)
                boxes[row] = colour == "cyan" ? EcamBox.ToDo : EcamBox.Done;
        }

        // The LIMITATIONS block: its heading, ALL PHASES left and APPR & LDG right, the cyan limitations under them. The
        // headings straddle the memo column, so it reads in place, each limitation with its phase (live 2026-10-28 it
        // read "ALL PHASES, STS, LIMITATIONS, APPR & LDG, FLAPS SLOW").
        var block = new List<EcamLine>();
        var inBlock = new HashSet<int>();
        var headings = new HashSet<DrawnCell>();   // the headings alone: another text on their row reads as its own
        int phases = wdRows.FindIndex(r => r.Any(c => c.Text == "ALL PHASES") && r.Any(c => c.Text == "APPR & LDG"));
        float blockTop = float.MaxValue;
        if (phases >= 0)
        {
            var allPhases = wdRows[phases].First(c => c.Text == "ALL PHASES");
            var apprLdg = wdRows[phases].First(c => c.Text == "APPR & LDG");
            float split = (allPhases.X + apprLdg.X) / 2;
            headings.Add(allPhases);
            headings.Add(apprLdg);
            blockTop = wdRows[phases][0].Y;
            if (phases > 0 && wdRows[phases - 1] is [{ Text: "LIMITATIONS" } heading])
            {
                inBlock.Add(phases - 1);
                blockTop = heading.Y;
                block.Add(new EcamLine(new[] { heading }, heading.Y, false, EcamBox.None));
            }
            // A limitation is cyan, with neither the ECAM cursor nor an action box (those are a procedure's actions).
            var items = new List<IReadOnlyList<DrawnCell>>();
            for (int k = phases + 1; k < wdRows.Count && wdRows[k].All(c => c.Colour == "cyan") && !selected.Contains(k)
                     && !boxes.ContainsKey(k) && wdRows[k][0].Y - wdRows[k - 1][0].Y <= 60; k++)
            {
                inBlock.Add(k);
                items.Add(wdRows[k]);
            }
            foreach (var (phase, inPhase) in new (DrawnCell Phase, Func<DrawnCell, bool> In)[] { (allPhases, c => c.X < split), (apprLdg, c => c.X >= split) })
                foreach (var row in items.Select(r => r.Where(inPhase).OrderBy(c => c.X).ToList()).Where(r => r.Count > 0))
                {
                    var item = row[0] with { Text = phase.Text + ": " + WithoutLeaders(string.Join(" ", row.Select(c => c.Text))) };
                    block.Add(new EcamLine(new[] { item }, item.Y, false, EcamBox.None));
                }
        }

        // Each column reads on its own, the main one first: a row drawn across both is two lines. A procedure's choice
        // (YES and NO on one row, NO where the memo column is) is one line, and its markers are no action boxes.
        var main = new List<EcamLine>();
        var memos = new List<EcamLine>();
        for (int i = 0; i < wdRows.Count; i++)
        {
            if (inBlock.Contains(i)) continue;
            var cells = wdRows[i].Where(c => !headings.Contains(c)).Select(c => c with { Text = WithoutLeaders(c.Text) }).ToList();
            if (cells.Count == 0) continue;
            var left = cells.Where(c => !InMemoColumn(c)).ToList();
            var right = cells.Where(InMemoColumn).ToList();
            if (left.Count == 1 && right.Count == 1 && left[0].Text == "YES" && right[0].Text == "NO")
            {
                // The cursor boxes one answer (live 2026-11-03: x 960 to 1098 around YES, NO at 1295): said with the line.
                string? choice = cursors.TryGetValue(i, out var cursor)
                    ? (left[0].X >= cursor.X && left[0].X <= cursor.X + cursor.W ? "YES"
                        : right[0].X >= cursor.X && right[0].X <= cursor.X + cursor.W ? "NO" : null)
                    : null;
                // Answered: the ECAM greys the answer not given (PRIM RESET SUCCESSFUL ?, OTHH 2026-12-25: YES white, NO grey).
                if (choice == null && (left[0].Colour == "grey") != (right[0].Colour == "grey"))
                {
                    var answer = left[0].Colour == "grey" ? right[0] : left[0];
                    main.Add(new EcamLine(new[] { answer with { Text = "Answered " + answer.Text } }, left[0].Y, selected.Contains(i), EcamBox.None));
                    continue;
                }
                main.Add(new EcamLine(new[] { left[0], left[0] with { Text = "or" }, right[0] }, left[0].Y, selected.Contains(i), EcamBox.None, choice));
                continue;
            }
            // A procedure from ABN PROC (OTHH 2026-12-26): "ACTIVATE..." white with "DEACTIVATE..." grey beside it, the choice not
            // given, and at its end a cyan DEACTIVATE above CLEAR. Both are the procedure's own, no memos. The wheel turned up onto the
            // first row boxes DEACTIVATE, and C/L then cancels the procedure (in flight, 2026-12-26): there it is the line selected.
            bool isDeactivate = right is [{ Text: "DEACTIVATE" }];
            bool onRight = isDeactivate && cursors.TryGetValue(i, out var box) && right[0].X >= box.X && right[0].X <= box.X + box.W
                && left.All(c => c.X < box.X);
            if (isDeactivate && !onRight && left is [{ Text: "ACTIVATE" } activate] && right[0].Colour == "grey" && activate.Colour != "grey") right.Clear();
            if (left.Count > 0) main.Add(new EcamLine(left, left[0].Y, selected.Contains(i) && !onRight, boxes.GetValueOrDefault(i, EcamBox.None)));
            if (isDeactivate && right.Count > 0) main.Add(new EcamLine(right, right[0].Y, onRight || (left.Count == 0 && selected.Contains(i)), EcamBox.None));
            else if (right.Count > 0) memos.Add(new EcamLine(right, right[0].Y, false, EcamBox.None));
        }
        // With a LIMITATIONS block: what the main column holds above it, the block, the memos, then the main column under
        // the block (STS, at the bottom).
        // A waiting alert's white "..." (2.0.0, about 40 px under its title): said on the title's line, never as a line of dots.
        foreach (var dots in dotRows.Where(r => r.All(c => !InMemoColumn(c))))
        {
            int title = main.FindLastIndex(l => l.Y < dots[0].Y && dots[0].Y - l.Y <= MoreBelowReach);
            if (title >= 0) main[title] = main[title] with { MoreBelow = true };
        }
        return block.Count == 0 ? main.Concat(memos).ToList()
            : main.Where(l => l.Y < blockTop).Concat(block).Concat(memos).Concat(main.Where(l => l.Y >= blockTop)).ToList();
    }
}
