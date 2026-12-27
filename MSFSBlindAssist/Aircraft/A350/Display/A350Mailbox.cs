using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The ATC mailbox, at the top of the system display above the WD (live 2026-10-30): the message shown, a request
/// transferred from the MFD's ATC COM or an uplink, its time and station, the message and page counts, and its buttons. As on the
/// ND, every control is in every draw: one is on the screen when its fill is drawn, its texts are those drawn between it and the
/// next control, and a control drawn over another hides it (SEND over CLOSE). The body of the message shown is black on a cyan box.
/// On 2.0.0 the system display (class SD, display type 6) draws it in its own coordinates
/// (v2_mailbox_request: the 1.2.8 CTR's layout 836 to the left). Pure.
/// </summary>
public static class A350Mailbox
{
    private const float SameSpotPixels = 3;

    /// <summary>The mailbox's band in the system display's own coordinates: its top 270 rows (the grey rule under it at own y 264 to
    /// 269, v2_mailbox_request), the warning display below.</summary>
    private static readonly A350Rect Band = new(0, 0, float.MaxValue, 270);

    /// <summary>Where the message's column begins and ends: MSG and its count stand left of it, PGE and its count right of it.
    /// Both are the 1.2.8 CTR's 960 and 1392 minus 836, proven on 2.0.0 by v2_mailbox_uplink (a clearance of two pages, the sixth
    /// of six messages): its body at own x 136, "MSG" over "6/6" at x 77, "PGE" over "1/2" at x 590, under the page arrows (own y
    /// 195 and 220), and the status word "OPEN" at x 565 (A350MailboxTests'
    /// An_uplink_reads_its_counts_and_message_arrows_where_they_are_drawn).</summary>
    private const float BodyLeft = 124, BodyRight = 556;

    /// <summary>The arrows, which hold a picture and no text, by where they are drawn. The page arrows are drawn alike with every
    /// message, of one page (v2_mailbox_request: their fills at own 557,50 and 557,94) or more (v2_mailbox_uplink, page 1 of 2), so
    /// an arrow drawn is no page to turn to (<see cref="PageCount"/>). The message arrows are the 1.2.8 places minus 836: elements
    /// with no fill while the mailbox holds one message, drawn with their fills once it holds several, both on the last message
    /// too (v2_mailbox_uplink, MSG 6/6).</summary>
    private static string? ArrowName(DrawnElement e) => ((int)e.X, (int)e.Y) switch
    {
        (28, 9) => "Previous message",
        (29, 125) => "Next message",
        (557, 50) => PreviousPage,
        (557, 94) => NextPage,
        _ => null,
    };

    /// <summary>The names of the two arrows that turn the pages of the message shown, the upper and the lower.</summary>
    public const string PreviousPage = "Previous page", NextPage = "Next page";

    /// <summary>Whether a line of <see cref="Read"/> is one of the two arrows that turn the pages of the message shown. The
    /// mailbox window lists neither (the owner, 2026-12-19: "this should behave similarly to the MFD where there are no controls for
    /// this"): its Page Up and Page Down, and Alt with Up or Down, press them (<see cref="PageArrow"/>). An arrow holds a picture
    /// and no text, so it has no colour; the mailbox's own keys are named in capitals.</summary>
    public static bool IsPageArrow(MfdLine line) =>
        line.Kind == "button" && line.Spoken is PreviousPage + " button" or NextPage + " button";

    /// <summary>The arrow among <paramref name="lines"/> (<see cref="Read"/>'s) that turns to the next page
    /// (<paramref name="down"/>) or the previous one, null when the mailbox draws none.</summary>
    public static MfdLine? PageArrow(IEnumerable<MfdLine> lines, bool down)
    {
        string name = (down ? NextPage : PreviousPage) + " button";
        return lines.FirstOrDefault(l => IsPageArrow(l) && l.Spoken == name);
    }

    /// <summary>"PGE 2/3" as <see cref="Said"/> gives the count's line: the page shown, then the pages the message has.</summary>
    private static readonly Regex PageCountLine = new(@"^PGE\s*(\d+)\s*/\s*(\d+)$", RegexOptions.Compiled);

    /// <summary>The page count the mailbox draws for the message shown, among <paramref name="lines"/> (<see cref="Read"/>'s): the
    /// page shown and the pages the message has ("PGE 1/2" is 1 of 2). Null when it draws none: a message of one page draws its
    /// two page arrows and no count (v2_mailbox_request; the one-page uplinks of 2026-12-19 and 20). The count is the only sign of
    /// where a message ends: the aircraft draws both arrows with every message and takes a click on the lower one on the last
    /// page, which counts on to "PGE 3/2" over an empty page (the owner's clearance, 2026-12-20). A button is never the count.</summary>
    public static (int Page, int Pages)? PageCount(IEnumerable<MfdLine> lines)
    {
        foreach (var line in lines)
        {
            if (line.Kind != "text" || PageCountLine.Match(Said(line)) is not { Success: true } m) continue;
            if (int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int page)
                && int.TryParse(m.Groups[2].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int pages))
                return (page, pages);
        }
        return null;
    }

    /// <summary>"MSG 2/3" or "PGE 1/2" as <see cref="Said"/> gives a count's line.</summary>
    private static readonly Regex Count = new(@"^(?:MSG|PGE) \d+/\d+$", RegexOptions.Compiled);

    /// <summary>Whether a text line is one of the two counts, no words of the message.</summary>
    public static bool IsCount(MfdLine line) => line.Kind == "text" && Count.IsMatch(Said(line));

    /// <summary>The message's status alone on its line, right of the body: one word, drawn in color (OPEN cyan, WILCO on cyan),
    /// where the body is white.</summary>
    public static bool IsStatusWord(MfdLine line)
    {
        string text = Said(line);
        return text.Length > 0 && !text.Contains(' ') && text.All(char.IsLetter) && !line.Spoken.EndsWith(", white", StringComparison.Ordinal);
    }

    /// <summary>Whether a line is one of the words of the message, its header or its body. The counts and the status are none of them: they
    /// change under a message that stays. SENDING and SENT are a status too, drawn white as a body is (v2_mailbox_wilco_sent).</summary>
    public static bool IsMessageWord(MfdLine line) => line.Kind == "text" && !IsCount(line) && !IsStatusWord(line) && Said(line) is not ("SENDING" or "SENT");

    /// <summary>The header and the body of the message shown, among <paramref name="lines"/> (<see cref="Read"/>'s); what the window lists
    /// over the header (where the display is shown, the crash window) is none of it.</summary>
    public static IReadOnlyList<string> MessageWords(IReadOnlyList<MfdLine> lines) =>
        lines.Skip(Math.Max(0, HeaderAt(lines))).Where(IsMessageWord).Select(Said).ToList();

    /// <summary>Whether two readings hold the very same message, page and all [A350-60]: the same number among the messages, the same header
    /// and the same body. All three, for two messages of one station within one minute draw one header. A mailbox of one message draws no
    /// number: it is the first. The one test of the selection, of Enter and of "Sent"; in doubt, false.</summary>
    public static bool SameMessage(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now) =>
        NumberOf(before) == NumberOf(now) && MessageWords(before).SequenceEqual(MessageWords(now));

    /// <summary>The n of "MSG n/m".</summary>
    private static readonly Regex MessageCountLine = new(@"^MSG (\d+)/(\d+)$", RegexOptions.Compiled);

    /// <summary>How many messages the mailbox holds, and the count as drawn ("MSG 1/2") while one stands behind the message shown, else
    /// null: 1 with a message and no count, 0 with none.</summary>
    public static (int Count, string? Behind) MessagesWaiting(IReadOnlyList<MfdLine> lines) =>
        lines.Select(l => MessageCountLine.Match(Said(l))).FirstOrDefault(m => m.Success) is { } count
            && int.TryParse(count.Groups[2].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int all)
            ? (all, count.Groups[1].Value != count.Groups[2].Value ? count.Value : null) : (HeaderAt(lines) >= 0 ? 1 : 0, null);

    /// <summary>The message shown among those waiting, as its two arrows say it ("Message 2 of 3"); null with one message or none.</summary>
    public static string? MessageShown(IReadOnlyList<MfdLine> lines) =>
        lines.Select(l => MessageCountLine.Match(Said(l))).FirstOrDefault(m => m.Success) is { } count
            ? $"Message {count.Groups[1].Value} of {count.Groups[2].Value}" : null;

    private static string NumberOf(IEnumerable<MfdLine> lines) =>
        lines.Where(l => l.Kind == "text").Select(l => MessageCountLine.Match(Said(l))).FirstOrDefault(m => m.Success)?.Groups[1].Value ?? "1";

    /// <summary>The answers the mailbox offers to a message from ATC (WILCO, STANDBY and UNABLE seen; the others are the datalink's own):
    /// SEND follows one. CLOSE, CANCEL, PRINT and RECALL are none.</summary>
    private static readonly IReadOnlySet<string> Answers = new HashSet<string>
    {
        "WILCO", "UNABLE", "STANDBY", "STBY", "ROGER", "AFFIRM", "AFFIRMATIVE", "NEGATIVE", "NEGATV", "ACCEPT", "REJECT",
    };

    private const string Send = "SEND button", Dimmed = ", dimmed";

    /// <summary>The buttons that do nothing to a message: they print it, or show another.</summary>
    private static readonly IReadOnlySet<string> Harmless = new HashSet<string> { "PRINT", "RECALL", "Previous message", "Next message", PreviousPage, NextPage };

    private static string NameOf(MfdLine line) => line.Kind == "button" ? Said(line).Replace(Dimmed, "").Replace(" button", "") : "";

    /// <summary>Whether a line is a button that acts on the message shown: an answer, SEND, CANCEL, CLOSE, and any not known.</summary>
    public static bool Acts(MfdLine line) => line.Kind == "button" && !Harmless.Contains(NameOf(line));

    /// <summary>What a message's first line looks like: its time, and the station it is from or to.</summary>
    private static readonly Regex Header = new(@"^\d{4}Z (?:FROM|TO) ", RegexOptions.Compiled);

    /// <summary>Where the header of the message shown stands among <paramref name="lines"/>; -1 with none (no message).</summary>
    public static int HeaderAt(IReadOnlyList<MfdLine> lines) =>
        Enumerable.Range(0, lines.Count).FirstOrDefault(i => lines[i].Kind == "text" && Header.IsMatch(Said(lines[i])), -1);

    /// <summary>The line to select once the mailbox changed under the selection, both lists as the window has them; null: the selection
    /// stays. One rule [A350-60]: the selection is on a button that acts (<see cref="Acts"/>) only while the very message it was on stands
    /// (<see cref="SameMessage"/>); in doubt it is on a text line, for one Enter transmits. Under the same message a line still there is
    /// followed, and an answer picked leads to SEND: it goes as it is pressed (WILCO, 2026-12-23: the list, keeping its index, stood on
    /// UNABLE). Under another message the other buttons alone are followed, and any other goes to the new message's header.</summary>
    public static int? Follow(IReadOnlyList<MfdLine> before, int selected, IReadOnlyList<MfdLine> now)
    {
        if (selected < 0) return null;
        if (selected < before.Count)
        {
            var on = before[selected];
            bool same = SameMessage(before, now);
            if (same || !Acts(on))
            {
                // A line that stands twice in the message: the one of the same count among its twins, else the selection jumped back
                // to the first at every reading and the pilot could not arrow past the second.
                var twins = Enumerable.Range(0, now.Count).Where(i => Said(now[i]) == Said(on)).ToList();
                if (twins.Count > 0)
                {
                    int at = twins[Math.Min(before.Take(selected).Count(l => Said(l) == Said(on)), twins.Count - 1)];
                    return at == selected ? null : at;
                }
                if (same && Answers.Contains(NameOf(on)) && now.Select(Said).ToList().IndexOf(Send) is var send and >= 0) return send;
            }
            if (!same && on.Kind == "button" && HeaderAt(now) is var header and >= 0) return header == selected ? null : header;
        }
        int stays = Math.Min(selected, now.Count - 1);
        if (stays < 0 || now[stays].Kind != "button") return null;
        int over = stays;
        while (over >= 0 && now[over].Kind == "button") over--;
        return over;   // -1, no line at all: a mailbox of keys alone
    }

    /// <summary>The button <paramref name="listed"/> of the message <paramref name="before"/> held, among the lines read now: the one
    /// of the same words under the same message. Null when another message (or page) is shown, or the button is gone or dimmed: what
    /// is drawn at its place then is another message's answer (review of PR 392).</summary>
    public static MfdLine? ButtonNow(IReadOnlyList<MfdLine> before, MfdLine listed, IReadOnlyList<MfdLine> now) =>
        !SameMessage(before, now) ? null
        : now.Where(l => l.Kind == "button" && Said(l) == Said(listed))
            .OrderBy(l => Math.Abs(l.ClickX - listed.ClickX) + Math.Abs(l.ClickY - listed.ClickY)).FirstOrDefault();

    /// <summary>What the mailbox shows: its lines top to bottom, then its buttons (click points in the system display's own
    /// coordinates). <paramref name="capture"/> is the system display's own capture (<see cref="A350Ewd.MailboxCapture"/>'s); a
    /// capture of several displays (a unit's, or <see cref="A350Ewd.Pair"/>'s) is read through its system display.</summary>
    public static IReadOnlyList<MfdLine> Read(A350DrawCapture capture)
    {
        capture = SystemDisplayOf(capture);
        var band = Band;
        var elements = capture.Elements.Where(e => band.Contains(e.X, e.Y) && e.RectW > 0 && e.RectH > 0).ToList();
        var shapes = capture.Shapes ?? Array.Empty<DrawnShape>();
        var ownedTexts = new HashSet<int>();
        var controls = new List<(DrawnElement Element, string Name, string? Colour)>();
        for (int i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            int end = i + 1 < elements.Count ? elements[i + 1].TextStart : capture.Texts.Count;
            var own = Enumerable.Range(e.TextStart, Math.Max(0, end - e.TextStart))
                .Where(k => k < capture.Texts.Count && Inside(e, capture.Texts[k]) && !string.IsNullOrWhiteSpace(capture.Texts[k].Text)).ToList();
            ownedTexts.UnionWith(own);
            if (!shapes.Any(s => s.Kind == "fill" && Math.Abs(s.X0 - e.X) <= SameSpotPixels && Math.Abs(s.Y0 - e.Y) <= SameSpotPixels
                    && Math.Abs(s.X1 - (e.X + e.RectW)) <= SameSpotPixels))
                continue;
            string name = own.Count > 0 ? string.Join(" ", own.Select(k => capture.Texts[k].Text.Trim())) : ArrowName(e) ?? "";
            if (name.Length == 0)
                continue;
            controls.RemoveAll(c => Math.Abs(c.Element.X - e.X) <= SameSpotPixels && Math.Abs(c.Element.Y - e.Y) <= SameSpotPixels);
            controls.Add((e, name, own.Count > 0 ? capture.Texts[own[0]].ColourName : null));
        }

        var free = capture.Texts.Where((t, k) => !ownedTexts.Contains(k) && band.Contains(t.X, t.Y)).ToList();
        var lines = new List<MfdLine>();
        foreach (var column in new[] { free.Where(t => t.X >= BodyLeft && t.X < BodyRight), free.Where(t => t.X < BodyLeft), free.Where(t => t.X >= BodyRight) })
            lines.AddRange(CountsJoined(A350DrawLayout.Rows(column)).Select(row =>
                new MfdLine("text", A350DrawLayout.Speak(row.Select(c => Painted(c, shapes)).ToList()), -1, -1)));
        lines.AddRange(controls.Select(c => new MfdLine("button", c.Name + (c.Colour is null or "white" ? " button" : $" button, {c.Colour}"), c.Element.X + c.Element.RectW / 2, c.Element.Y + c.Element.RectH / 2)));
        return lines;
    }

    /// <summary>A run's colour as <see cref="Read"/> writes it after its comma, at the end or before the next run ("OPEN, cyan",
    /// "WILCO, on cyan"; "?" for a colour with no name). The reader's colours are lowercase and close a run; a message's own words
    /// never do both.</summary>
    private static readonly Regex Colour = new(@", (?:on )?(?:white|green|cyan|amber|magenta|yellow|grey|black|red|blue|\?)(?=;|$)",
        RegexOptions.Compiled);

    /// <summary>A line as the pilot hears it ([A350-37]; the owner after the first 2.0.0 flight, 2026-12-19: "remove the color readings
    /// from the ATC Mailbox messages. The colors are irrelevant there and only clutter up speech"): its words as drawn and no colour,
    /// a line of two colours as one. A grey button says "dimmed", the MFD window's word for one ([A350-16]). <see cref="Read"/> keeps
    /// its colours for the reader's own logic: the uplink call-out tells the status word from the body by them.</summary>
    public static string Said(MfdLine line)
    {
        string text = Colour.Replace(line.Spoken, "").Replace("; ", " ").Trim();
        return line.Kind == "button" && line.Spoken.EndsWith(", grey", StringComparison.Ordinal) ? text + Dimmed : text;
    }

    /// <summary>The system display's own capture: out of a capture of two displays (a unit's, <see cref="A350Ewd.Pair"/>'s), its own
    /// part; a capture of one display as it is. No "CTR" gauge is composed any more (plan v2-05 Task 9).</summary>
    private static A350DrawCapture SystemDisplayOf(A350DrawCapture capture)
    {
        return capture.Displays is { Count: > 1 } && A350UnitSplit.Split(capture).FirstOrDefault(s => s.Display.Class == "SD") is { Own: { } own }
            ? own : capture;
    }

    /// <summary>"MSG" over "1/2" is one line, as is "PGE" over its count.</summary>
    private static IEnumerable<IReadOnlyList<DrawnCell>> CountsJoined(IReadOnlyList<IReadOnlyList<DrawnCell>> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Count == 1 && rows[i][0].Text is "MSG" or "PGE" && i + 1 < rows.Count && rows[i + 1].Count == 1 && rows[i + 1][0].Text.Contains('/'))
            {
                yield return new[] { rows[i][0], rows[i + 1][0] };
                i++;
                continue;
            }
            yield return rows[i];
        }
    }

    private static bool Inside(DrawnElement e, DrawnText t) =>
        t.X >= e.X && t.X <= e.X + e.RectW && t.Y >= e.Y && t.Y <= e.Y + e.RectH + 4;

    /// <summary>A black text says the box it is drawn on: black alone says nothing a sighted pilot sees.</summary>
    private static DrawnCell Painted(DrawnCell cell, IReadOnlyList<DrawnShape> shapes)
    {
        if (cell.Colour != "black")
            return cell;
        var box = shapes.LastOrDefault(s => s.Kind == "fill" && s.Image == 0 && cell.X >= s.X0 && cell.X <= s.X1 && cell.Y >= s.Y0 && cell.Y <= s.Y1
            && A350Rgba.NameOf(s.Colour) != "black");
        return box == null ? cell : cell with { Colour = "on " + A350Rgba.NameOf(box.Colour) };
    }
}
