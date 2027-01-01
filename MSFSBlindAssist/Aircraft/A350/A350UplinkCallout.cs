using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// An ATC uplink read out once when it arrives (plan 28, D14), from the mailbox as <see cref="A350Mailbox.Read"/> gives it: the
/// header ("2132Z FROM VCBI"), then the body down to the message count, the page count, the status word (OPEN, WILCO on cyan) or a
/// button, said "ATC message: header. body" in the display's own words and without colors; a message of more than one page ends
/// with the display's own page count, ", PGE 1/3" (final review I3), so a page that goes on is not heard as the whole message. A request the pilot transferred has a
/// "TO" header and is never said. An uplink is known by its header and its first body line; a page after the first is known by
/// its header alone, so paging through an uplink already heard never says it again. A read is taken once two reads in a row agree;
/// the first agreed read and every read while the call-outs settle are the baseline, and a settle's first read forgets the uplinks
/// heard; unpowered, nothing is read and the read before it is forgotten. An uplink that comes behind the one shown is not drawn, only
/// counted: that is said, "Another ATC message, MSG 1/2" (OMDB, 2026-12-25: the clearance itself came so, unheard), behind a request of
/// the pilot's too. Pure.
/// </summary>
public sealed class A350UplinkCallout
{
    public const string Key = "A350_ATC_UPLINK", Label = "ATC uplink call-out";

    private static readonly Regex Header = new(@"^\d{4}Z FROM \S+", RegexOptions.Compiled);
    private static readonly Regex Page = new(@"^PGE (\d+)/(\d+)$", RegexOptions.Compiled);

    private string? _previous;      // the last read's message: a whole uplink (header, body, page) or a request's words, null for none
    private int _previousCount;     // how many messages the last read counted
    private string? _shown;         // the last agreed read's message, and how many messages the pilot knows of
    private int _known;
    private bool _hasPrevious;      // whether _previous is a powered read (deferred 28: the very first read agrees with nothing)
    private bool _wasSettling;
    private bool _baselined;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);          // header + first body line ("*" for a later page)
    private readonly HashSet<string> _seenHeaders = new(StringComparer.Ordinal);

    /// <summary>One mailbox read: the sentence for an uplink not seen before, else null. Called on the display tick's thread.</summary>
    public string? Observe(IReadOnlyList<MfdLine> mailbox, bool powered, bool settling)
    {
        // The first read of a settle (a flight loaded) forgets the uplinks heard (deferred 27): a flight restarted at the same sim
        // time repeats an uplink's header and first line, which would otherwise never be said in that session.
        if (settling && !_wasSettling)
        {
            _seen.Clear();
            _seenHeaders.Clear();
        }
        _wasSettling = settling;
        if (!powered)
        {
            _hasPrevious = false;   // two fresh reads are needed once power returns (deferred 28)
            return null;
        }
        var uplink = Find(mailbox);
        string? whole = uplink is { } u ? u.Header + "\n" + string.Join("\n", u.Body) + "\n" + u.Page
            : A350Mailbox.HeaderAt(mailbox) >= 0 ? string.Join("\n", A350Mailbox.MessageWords(mailbox)) : null;
        var (count, more) = A350Mailbox.MessagesWaiting(mailbox);
        bool agreed = _hasPrevious && whole == _previous && count == _previousCount;
        _previous = whole;
        _previousCount = count;
        _hasPrevious = true;
        if (!settling && !agreed) return null;
        bool news = _baselined && !settling && uplink is { } n && IsNew(n);
        // One more than the pilot knows of, behind the very message still shown (a recalled one or a request of their own is shown itself).
        bool behind = _baselined && !settling && whole != null && more != null && (news ? count > _known + 1 : whole == _shown && count > _known);
        string another = "Another ATC message, " + more;
        _baselined = true;
        _shown = whole;
        _known = count;
        if (uplink is not { } shown) return behind ? another : null;   // behind the pilot's own request
        _seen.Add(IdentityOf(shown));
        _seenHeaders.Add(shown.Header);
        if (!news) return behind ? another : null;
        string said = $"ATC message: {shown.Header}. {string.Join(" ", shown.Body)}";
        if (shown.PageCount is { } pages) said += ", " + pages;
        return behind ? said + ", " + more : said;
    }

    /// <summary>An uplink as shown: its page, and the page count as drawn ("PGE 1/3") when it has more than one page.</summary>
    private sealed record Uplink(string Header, IReadOnlyList<string> Body, int Page, string? PageCount);

    private static string IdentityOf(Uplink u) => u.Page > 1 ? u.Header + "\n*" : u.Header + "\n" + (u.Body.Count > 0 ? u.Body[0] : "");

    private bool IsNew(Uplink u) => u.Page > 1
        ? !_seenHeaders.Contains(u.Header)
        : !_seen.Contains(IdentityOf(u)) && !_seen.Contains(u.Header + "\n*");

    private static Uplink? Find(IReadOnlyList<MfdLine> mailbox)
    {
        int at = -1;
        for (int i = 0; i < mailbox.Count && at < 0; i++)
            if (mailbox[i].Kind == "text" && Header.IsMatch(TextOf(mailbox[i])))
                at = i;
        if (at < 0) return null;
        var body = new List<string>();
        for (int i = at + 1; i < mailbox.Count; i++)
        {
            var line = mailbox[i];
            string text = TextOf(line);
            if (line.Kind != "text" || A350Mailbox.IsCount(line) || A350Mailbox.IsStatusWord(line)) break;
            if (text.Length > 0) body.Add(text);
        }
        int page = 1;
        string? count = null;
        foreach (var line in mailbox)
        {
            string text = TextOf(line);
            if (line.Kind == "text" && Page.Match(text) is { Success: true } m && int.TryParse(m.Groups[1].Value,
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int p))
            {
                page = p;
                count = int.TryParse(m.Groups[2].Value, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int pages) && pages > 1 ? text : null;
            }
        }
        return new Uplink(TextOf(mailbox[at]), body, page, count);
    }

    /// <summary>A line's text as drawn, its colors gone ("2132Z FROM VCBI, green" is "2132Z FROM VCBI"): what the mailbox window
    /// lists for it (<see cref="A350Mailbox.Said"/>; only a text line's is used here).</summary>
    private static string TextOf(MfdLine line) => A350Mailbox.Said(line);
}
