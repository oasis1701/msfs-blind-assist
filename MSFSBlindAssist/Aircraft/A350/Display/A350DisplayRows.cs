namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// A display window's rows (pure), as the Fenix's display windows make theirs (plan 26; `FenixChannelDisplayForm.RowsFor` and
/// `RowToFollow`): what the display shows, one row each, or one status row "&lt;display&gt;: not available, &lt;reason&gt;" in place of
/// the content, so the list never holds a stale row and never an empty one. A dark screen's row is the one sentence every A350 window,
/// panel and hotkey says for it, <see cref="IniBuildsA350Definition.DarkScreen"/> (the owner, 2026-12-20, check 24: "Dark
/// everywhere"; the Fenix's windows keep their own "display off"). The reasons: <see cref="DisplayOff"/> (its screen is dark, whatever
/// the last draw held), "not read yet" (no draw young enough), "nothing shown" (a draw with nothing on it) and "read failed" (a reader
/// that threw; it costs that window only, reported once per distinct failure by the caller's report), and a draw's own reason it cannot
/// be read, judged on the draw shown (the CTR's showing no power is "display off", the SD's naming no page "not read yet"); before them
/// all, a display the aircraft is built without says why (the SND, the livery's choice on 2.0.0:
/// <c>A350Options.StandbyNavigationDisplayNotFitted</c>). While the display reader refuses the installed A350 its refusal stands alone in
/// place of "not read yet" (<see cref="Refusal(string)"/>). Ahead of everything, while the aircraft's own crash window shows, its sentence
/// (<see cref="Headed(string?, IReadOnlyList{string})"/>).
/// </summary>
public static class A350DisplayRows
{
    private static string StatusStart(string display) => display + ": not available, ";

    /// <summary>The reason for a display whose screen is dark (a feed's own judge returns it too): its row reads
    /// <see cref="IniBuildsA350Definition.DarkScreen"/>.</summary>
    public const string DisplayOff = "display off";

    /// <summary>The reason for a display with no draw young enough, or a draw that does not say what it shows.</summary>
    public const string NotReadYet = "not read yet";

    /// <summary>The display's one status row, "&lt;display&gt;: not available, &lt;reason&gt;"; for <see cref="DisplayOff"/> the dark
    /// sentence alone (<see cref="IniBuildsA350Definition.DarkScreen"/>).</summary>
    public static IReadOnlyList<string> Status(string display, string reason) =>
        new[] { reason == DisplayOff ? IniBuildsA350Definition.DarkScreen : StatusStart(display) + reason };

    private static readonly string RefusalStart = A350DisplayStatus.NotAvailable("");

    /// <summary>The one row while the display reader refuses the installed A350: its refusal as it says it
    /// (<see cref="A350DisplayStatus.NotAvailable"/>, the reason with it), in place of "not read yet" (final review I1). A status row
    /// too: nobody's row to follow.</summary>
    public static IReadOnlyList<string> Refusal(string refusal) => new[] { refusal };

    /// <summary>The rows the window lists for one read of <paramref name="display"/>.</summary>
    /// <param name="read">The display's lines from a draw; it runs on the UI thread and does no I/O.</param>
    /// <param name="report">Where a reader that throws is reported, as "read failed: &lt;type&gt;: &lt;message&gt;".</param>
    /// <param name="unavailable">Why the display is not there at all, or null.</param>
    /// <param name="unread">Why <paramref name="capture"/> itself cannot be read (re-review M3-M5: the CTR's draw showing no power, the
    /// SD's naming no page with the page variable unread), judged on the draw shown, or null; a judge that throws is a read that failed.</param>
    public static IReadOnlyList<string> For(string display, A350DrawCapture? capture, bool dark,
        Func<A350DrawCapture, IReadOnlyList<string>> read, Action<string>? report = null, string? unavailable = null,
        Func<A350DrawCapture, string?>? unread = null)
    {
        if (unavailable is not null) return Status(display, unavailable);
        if (dark) return Status(display, DisplayOff);
        if (capture is null) return Status(display, NotReadYet);
        IReadOnlyList<string> rows;
        try
        {
            if (unread?.Invoke(capture) is { } why) return Status(display, why);
            rows = read(capture);
        }
        catch (Exception ex)
        {
            report?.Invoke($"read failed: {ex.GetType().Name}: {ex.Message}");
            return Status(display, "read failed");
        }
        // The list box throws on a null row, and on the timer's tick: nothing shown.
        return rows is { Count: > 0 } && rows.All(r => r is not null) ? rows : Status(display, "nothing shown");
    }

    /// <summary>A window's rows with the aircraft's crash window ahead of them ([A350-35]): <paramref name="crash"/>, the sentence while the
    /// crash window shows (<see cref="A350CrashPoll.Sentence"/>), is the first row, before anything the display's own reading puts first
    /// (where it is shown, dark, not shown, not read); the frozen rows below stay as read. The rows unchanged with no crash.</summary>
    public static IReadOnlyList<string> Headed(string? crash, IReadOnlyList<string> rows) =>
        string.IsNullOrEmpty(crash) ? rows : rows.Prepend(crash).ToList();

    /// <summary>The same for a window whose rows are lines it acts on (the ND, the MFD, the mailbox): the crash sentence is a line too,
    /// with nothing to press on it (no click point), so every row keeps its line.</summary>
    public static (IReadOnlyList<MfdLine> Lines, IReadOnlyList<string> Shown) Headed(string? crash, IReadOnlyList<MfdLine> lines,
        IReadOnlyList<string> shown) =>
        string.IsNullOrEmpty(crash) ? (lines, shown) : (lines.Prepend(CrashLine(crash)).ToList(), Headed(crash, shown));

    /// <summary>The crash sentence as a line: read, never pressed.</summary>
    public static MfdLine CrashLine(string crash) => new("text", crash, -1, -1);

    /// <summary>Whether <paramref name="rows"/> is <paramref name="display"/>'s one status row (the dark sentence among them), or the
    /// reader's refusal (<see cref="Refusal"/>): nobody's row to follow.</summary>
    public static bool IsStatusRow(string display, IReadOnlyList<string> rows) =>
        rows.Count == 1 && (rows[0].StartsWith(StatusStart(display), StringComparison.Ordinal)
            || rows[0] == IniBuildsA350Definition.DarkScreen
            || rows[0].StartsWith(RefusalStart, StringComparison.Ordinal));

    /// <summary>The index in <paramref name="rows"/> of the row the pilot was on (<paramref name="followed"/>, its text before the
    /// refresh), or -1 when none reads like it: a row with that exact text, the nearest to <paramref name="currentIndex"/> when several
    /// are; else the row sharing the most leading words with it, at least one (split on spaces, compared ordinally), the nearest on a
    /// tie. "Altitude -63 feet, STD" is followed to "Altitude -64 feet, STD" though a row appeared above it.</summary>
    public static int RowToFollow(IReadOnlyList<string> rows, string? followed, int currentIndex)
    {
        if (followed is null) return -1;
        int exact = Nearest(rows, currentIndex, row => string.Equals(row, followed, StringComparison.Ordinal) ? 1 : 0);
        if (exact != -1) return exact;
        var words = Words(followed);
        return Nearest(rows, currentIndex, row => LeadingWordsShared(words, Words(row)));
    }

    // The index of the row with the highest score above 0, the nearest to currentIndex among equals (the lower index when two are
    // as near); -1 when no row scores.
    private static int Nearest(IReadOnlyList<string> rows, int currentIndex, Func<string, int> score)
    {
        int best = -1, bestScore = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            int s = score(rows[i]);
            if (s == 0) continue;
            if (s > bestScore || (s == bestScore && Math.Abs(i - currentIndex) < Math.Abs(best - currentIndex)))
            {
                best = i;
                bestScore = s;
            }
        }
        return best;
    }

    private static string[] Words(string row) => row.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static int LeadingWordsShared(string[] first, string[] second)
    {
        int shared = 0;
        while (shared < first.Length && shared < second.Length && string.Equals(first[shared], second[shared], StringComparison.Ordinal))
            shared++;
        return shared;
    }
}
