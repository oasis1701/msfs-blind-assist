using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// What the A350's warning display says on its own (pure): each line that appears, with its colours, once two reads in a
/// row agree on it [A350-2]. Lines agree each on its own (review 2026-10-29: when the whole list had to agree, one ticking
/// line held back every other, new warnings included). A line changing only in its digits is the same line, a countdown
/// ticking, except a warning or a caution (red, amber), whose digits say which engine or system it is. The first agreed
/// read is a silent baseline; an unpowered E/WD is an empty one, so a cold-and-dark power-up speaks the whole list as it
/// comes up. The cursor and the action boxes are not part of a line's identity: moving the cursor says nothing here.
/// A memo back unchanged within <see cref="MemoReturn"/> of going is taken back silently (the owner's answer to question 3,
/// 2026-10-31: the landing memo was said in full again 5 s after an AP OFF warning had displaced it); a warning or a caution
/// (red or amber in the main column) is always said. A memo-column line whose only change is its colour is said once the new colour has held
/// <see cref="ColourHold"/>, and not at all when it reverts within it (question 4: COMPANY MSG and WXR/PWS OFF swapped colours for
/// about a second, every few minutes, on 2026-10-31). A list the pilot opens with a key (<see cref="OpenedListTitles"/>) says
/// its title alone, and its "NO ..." line when empty; the lines under its title are held back while it is up (the owner,
/// 2026-11-16).
/// Each line said is a warning, a caution or a memo (<see cref="EcamRow"/>, a Ctrl+M row each, as on the Fenix; plan 28, D12). A
/// warning or caution said that goes, and stays gone <see cref="ClearedAfter"/>, is said "cleared". The reader sees only the drawn
/// lines, never the ECAM's own list of failures, so every going it can tell is something else says nothing: one first seen within
/// <see cref="ClearPressQuiet"/> of a CLR or EMER CANCEL press MSFSBA made (<see cref="NoteClearPress"/>; the owner: "Cleared, quiet
/// after CLR"), one during whose hold a new warning or caution was said (the newer may only have pushed it off), and every one while
/// the E/WD is dark or a list the pilot opened is up.
/// </summary>
public sealed class A350EcamAnnouncer
{
    /// <summary>How long a warning or caution said stays gone, after two reads agree on its going, before it is said cleared.</summary>
    public static readonly TimeSpan ClearedAfter = TimeSpan.FromSeconds(4.5);

    /// <summary>How long after a CLR or EMER CANCEL press MSFSBA made a line's going is taken for the press's, and says nothing.</summary>
    public static readonly TimeSpan ClearPressQuiet = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, (string Text, EcamRow Row)> _saidAlerts = new();   // warnings and cautions said, by identity
    private readonly Dictionary<string, (DateTime FirstGone, DateTime AgreedAt, string Text, EcamRow Row)> _clearPending = new();
    private DateTime? _clearPressAt;
    private DateTime? _lastNewAlertAt;   // the last read that said a new warning or caution
    private DateTime _previousAt;        // when the last read was made

    /// <summary>A CLR or EMER CANCEL press MSFSBA sent: a line whose going is first seen within <see cref="ClearPressQuiet"/> is not cleared.</summary>
    public void NoteClearPress() => _clearPressAt = _now();

    /// <summary>The row a line is said under: red in the main column a warning, amber there and no red a caution, every other a memo.</summary>
    private static EcamRow RowOf(EcamLine line) =>
        IsMemo(line) ? EcamRow.Memo
        : line.Cells.Any(c => !A350Ewd.InMemoColumn(c) && c.Colour == "red") ? EcamRow.Warning
        : line.Cells.Any(c => !A350Ewd.InMemoColumn(c) && c.Colour == "amber") ? EcamRow.Caution
        : EcamRow.Memo;
    private static readonly Regex Digits = new(@"\d+", RegexOptions.Compiled);

    /// <summary>How soon a memo that went may come back unchanged and not be said again.</summary>
    public static readonly TimeSpan MemoReturn = TimeSpan.FromSeconds(10);

    /// <summary>How long a memo's new colour holds before it is said.</summary>
    public static readonly TimeSpan ColourHold = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, string> _plainOf = new();                               // identity's text without colours
    private readonly Dictionary<string, (DateTime Since, List<string> Texts)> _colourPending = new();   // memos whose colour changed

    private readonly Func<DateTime> _now;
    private readonly Dictionary<string, DateTime> _memosWent = new();   // memos that went, by identity, with when
    private readonly HashSet<string> _memoIds = new();                    // the identities read as memos

    public A350EcamAnnouncer(Func<DateTime>? now = null) => _now = now ?? (() => DateTime.UtcNow);

    /// <summary>A memo: a line of the memo column whatever its colour, or one with no red or amber in it.</summary>
    private static bool IsMemo(EcamLine line) =>
        line.Cells.Count > 0 && line.Cells.All(A350Ewd.InMemoColumn) || !line.Cells.Any(c => c.Colour is "red" or "amber");

    private Dictionary<string, int>? _previousRead;   // the last read's lines, by identity, counted
    private Dictionary<string, int>? _agreed;          // the lines two reads agreed on; null until the baseline
    private readonly Dictionary<string, List<string>> _agreedTexts = new();   // the texts last agreed, by identity

    /// <summary>A line's identity: its spoken text, its digits masked unless it is a warning or a caution.</summary>
    private static string IdentityOf(EcamLine line) =>
        line.Cells.Any(c => c.Colour is "red" or "amber") ? line.Spoken : Digits.Replace(line.Spoken, "#");

    /// <summary>The lines to speak for this read, in reading order, then any cleared (usually none).</summary>
    public IReadOnlyList<EcamSaid> Observe(A350EwdView view)
    {
        // A procedure's grey DEACTIVATE is a line only while the cursor stands on it (A350Ewd.Read): moving the cursor says nothing here.
        view = view with { Warning = view.Warning.Where(l => l.Cells is not [{ Text: "DEACTIVATE", Colour: "grey" }]).ToList() };
        var lines = view.Warning.Select(l => (Id: IdentityOf(l), Text: l.Spoken)).ToList();
        var memos = view.Warning.Where(IsMemo).Select(IdentityOf).ToHashSet();
        var memoColumn = view.Warning.Where(l => l.Cells.Count > 0 && l.Cells.All(A350Ewd.InMemoColumn)).Select(IdentityOf).ToHashSet();
        foreach (var l in view.Warning) _plainOf[IdentityOf(l)] = l.Text;
        var now0 = _now();
        foreach (var gone in _memosWent.Where(kv => now0 - kv.Value > MemoReturn).Select(kv => kv.Key).ToList())
            _memosWent.Remove(gone);
        var read = new Dictionary<string, int>();
        foreach (var (id, _) in lines) read[id] = read.GetValueOrDefault(id) + 1;
        var previous = _previousRead;
        var previousAt = _previousAt;
        _previousRead = read;
        _previousAt = now0;
        if (previous == null) return Array.Empty<EcamSaid>();
        // A dark E/WD, or a list the pilot opened in place of the lines: nothing that goes now has ended.
        bool noClears = !view.Powered || view.Warning.Any(l => OpenedListTitles.Contains(l.Text));

        bool baseline = _agreed == null;
        _agreed ??= new Dictionary<string, int>();
        // The texts the lines agreed before this read had, without their colours: a new memo with one of them changed colour only.
        var plainBefore = _agreed.Keys.Select(k => _plainOf.GetValueOrDefault(k)).OfType<string>().ToHashSet();
        var toSay = new Dictionary<string, List<string>>();   // by identity, the texts to say
        // Every identity either read holds, and every one agreed on before: one gone from both reads has agreed on gone.
        foreach (var id in read.Keys.Union(previous.Keys).Union(_agreed.Keys).ToList())
        {
            int now = read.GetValueOrDefault(id);
            if (now != previous.GetValueOrDefault(id)) continue;   // not agreed: what was agreed stands
            int was = _agreed.GetValueOrDefault(id);
            var texts = lines.Where(l => l.Id == id).Select(l => l.Text).ToList();
            if (!baseline && was == 0 && now > 0 && memos.Contains(id) && _memosWent.Remove(id))
            {
                // A memo back unchanged within MemoReturn: taken back silently.
            }
            else if (!baseline && was == 0 && now > 0 && memoColumn.Contains(id) && _plainOf.TryGetValue(id, out var plain)
                && plainBefore.Contains(plain) && !_agreed.ContainsKey(id))
            {
                _colourPending[id] = (now0, texts);   // only its colour changed: said once it holds
            }
            else if (!baseline && now > was)
            {
                // The texts new to this identity first (a second engine's line beside the first), then any.
                var known = _agreedTexts.GetValueOrDefault(id)?.ToList() ?? new List<string>();
                var fresh = texts.Where(t => !known.Remove(t)).ToList();
                toSay[id] = fresh.Concat(texts.Except(fresh)).Take(now - was).ToList();
            }
            if (_colourPending.TryGetValue(id, out var pending))
            {
                if (now == 0)
                    _colourPending.Remove(id);    // reverted within the hold: nothing to say
                else if (now0 - pending.Since >= ColourHold)
                {
                    _colourPending.Remove(id);
                    toSay[id] = texts;
                }
            }
            if (now == 0)
            {
                if (was > 0 && _memoIds.Contains(id))
                    _memosWent[id] = now0;
                // A warning or caution said, gone from two reads: first gone at the read before this one.
                if (was > 0 && _saidAlerts.Remove(id, out var alert) && !noClears
                    && !(_clearPressAt is { } pressed && previousAt >= pressed && previousAt - pressed <= ClearPressQuiet))
                    _clearPending[id] = (previousAt, now0, alert.Text, alert.Row);
                _agreed.Remove(id);
                _agreedTexts.Remove(id);
            }
            else
            {
                _agreed[id] = now;
                _agreedTexts[id] = texts;
            }
        }

        _memoIds.UnionWith(memos);
        // A list the pilot opened with a key says its title and, empty, its "NO ..." line; its items, the lines under the title,
        // stay in the window (the owner, 2026-11-16: ABN PROC said 19 lines at once; "just the title").
        float? listTop = view.Warning.FirstOrDefault(l => OpenedListTitles.Contains(l.Text))?.Y;
        var spoken = new List<EcamSaid>();
        foreach (var (line, (id, text)) in view.Warning.Zip(lines))
            if (toSay.TryGetValue(id, out var say) && say.Remove(text)
                && (listTop is not float top || line.Y < top || OpenedListTitles.Contains(line.Text)
                    || line.Text.StartsWith("NO ", StringComparison.Ordinal)))
            {
                var row = RowOf(line);
                spoken.Add(new EcamSaid(text, row, A350InterruptGate.HoldsRed(text)));
                if (row == EcamRow.Memo) continue;
                _saidAlerts[id] = (line.Text, row);
                _lastNewAlertAt = now0;
            }
        spoken.AddRange(Cleared(view, noClears, now0));
        return spoken;
    }

    /// <summary>The warnings and cautions whose hold has run out still gone; a pending one back on the display (by its words, whatever
    /// its colors), or with a new warning or caution said since it first went, is dropped, and every one while <paramref name="noClears"/>.</summary>
    private IEnumerable<EcamSaid> Cleared(A350EwdView view, bool noClears, DateTime now)
    {
        if (noClears)
        {
            _clearPending.Clear();
            return Array.Empty<EcamSaid>();
        }
        var cleared = new List<EcamSaid>();
        foreach (var (id, pending) in _clearPending.ToList())
        {
            if (view.Warning.Any(l => l.Text == pending.Text) || _lastNewAlertAt >= pending.FirstGone)
                _clearPending.Remove(id);
            else if (now - pending.AgreedAt >= ClearedAfter)
            {
                _clearPending.Remove(id);
                cleared.Add(new EcamSaid(pending.Text + " cleared", pending.Row, false));
            }
        }
        return cleared;
    }

    /// <summary>Forgets the warnings and cautions said so far and every pending clear (the monitor's, while the call-outs settle after a
    /// flight load: what it says then is never heard, so its going is no news either).</summary>
    internal void ForgetAlerts()
    {
        _saidAlerts.Clear();
        _clearPending.Clear();
    }

    /// <summary>The titles of the lists the pilot opens on the warning display with a key: ABN PROC's and DEFRD PROC's.</summary>
    public static readonly IReadOnlySet<string> OpenedListTitles = new HashSet<string>(StringComparer.Ordinal)
    {
        "ABNORMAL NOT-SENSED PROCEDURES", "DEFERRED PROCEDURES LIST",
    };

    /// <summary>Forgets the baseline (aircraft reloaded, reader restarted): the next agreed read is silent.</summary>
    public void Reset()
    {
        _previousRead = null;
        _agreed = null;
        _agreedTexts.Clear();
        _memosWent.Clear();
        _memoIds.Clear();
        _colourPending.Clear();
        _plainOf.Clear();
        ForgetAlerts();
        _clearPressAt = null;
        _lastNewAlertAt = null;
    }
}

/// <summary>The E/WD's three Ctrl+M rows (as on the Fenix): red in the main column, amber there and no red, and every other line.</summary>
public enum EcamRow { Warning, Caution, Memo }

/// <summary>One line the E/WD says: its spoken text, the row it is said under, and whether it holds red (it may interrupt).</summary>
public sealed record EcamSaid(string Text, EcamRow Row, bool Red);
