namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Letters typed while a list is open on the MFD [A350-61] (pure): the entry they name among the list's rows on screen, and the way
/// through the rest of the list, a screen at a time, while none does. Live 2026-12-24 at OTHH: 22 arrivals under nine rows, and TOSN,
/// on the second screen, typed on the first went to the page's own "TRANS" and "TO: OTHH".
/// </summary>
internal static class A350MfdListSearch
{
    /// <summary>A pause this long ends the word, as in Windows' lists; one not on screen is then looked for in the rest of the list.</summary>
    internal const int PauseMs = 1000;

    /// <summary>Whether a list is open: its entries are rows of the page.</summary>
    public static bool IsOpen(IReadOnlyList<MfdLine> lines) => lines.Any(IsEntry);

    public static bool IsEntry(MfdLine line) => line.Kind == "menuitem";

    /// <summary>The list's entry <paramref name="word"/> names, an index of <paramref name="lines"/>: one named exactly so, else the
    /// first that starts with it, from the row <paramref name="on"/> (after it for <paramref name="next"/>) round the entries on
    /// screen; null for none. Case, spaces and signs do not count.</summary>
    public static int? Find(IReadOnlyList<MfdLine> lines, int on, string word, bool next = false)
    {
        var entries = Enumerable.Range(0, lines.Count).Where(i => IsEntry(lines[i])).ToList();
        int from = next ? on + 1 : on;
        var round = entries.Where(i => i >= from).Concat(entries.Where(i => i < from)).ToList();
        foreach (var fits in new Func<string, bool>[] { n => n == word, n => n.StartsWith(word, StringComparison.Ordinal) })
            foreach (int i in round)
                if (fits(Name(lines[i])))
                    return i;
        return null;
    }

    /// <summary>The row of the open list on screen that has exactly this name (<see cref="Name"/>), its first row 0; null for none. Of two
    /// with one name (a waypoint flown twice) it is the one at <paramref name="chosen"/>'s own place; null when neither is, the list having
    /// moved, for which one was meant cannot be told.</summary>
    public static int? Row(IReadOnlyList<MfdLine> lines, string name, MfdLine? chosen = null)
    {
        var named = Rows(lines).Where(p => Name(p.Line) == name).ToList();
        if (chosen != null && named.Count > 1)
            named = named.Where(p => Math.Abs(p.Line.ClickX - chosen.ClickX) < 2 && Math.Abs(p.Line.ClickY - chosen.ClickY) < 4).ToList();
        return named.Count > 0 ? named[0].Row : null;
    }

    /// <summary>Whether the open list's row <paramref name="row"/> has this name.</summary>
    public static bool IsAt(IReadOnlyList<MfdLine> lines, string name, int? row) => Rows(lines).Any(p => p.Row == row && Name(p.Line) == name);

    private static IEnumerable<(MfdLine Line, int Row)> Rows(IReadOnlyList<MfdLine> lines) =>
        lines.Where(IsEntry).GroupBy(l => l.ClickX).SelectMany(list => list.Select((l, row) => (l, row)));

    /// <summary>What an entry is called: the reader's words before its role, letters and digits alone.</summary>
    public static string Name(MfdLine line)
    {
        int role = line.Spoken.LastIndexOf(" button", StringComparison.Ordinal);
        return string.Concat((role < 0 ? line.Spoken : line.Spoken[..role]).Where(char.IsLetterOrDigit)).ToUpperInvariant();
    }

    /// <summary>One letter typed over and over: the next entry it names, as in Windows' lists (a digit is not: 11 is a runway).</summary>
    public static bool IsOneLetter(string word) => char.IsLetter(word[0]) && word.All(c => c == word[0]);

    /// <summary>The first row of the screen to look at next: down to the list's end, a screen at a time, then, for a search begun
    /// below the top, from where it <paramref name="began"/> up to the top (<paramref name="up"/>). Null once all of it was seen.</summary>
    public static int? NextFirst(MfdList list, int began, ref bool up)
    {
        int last = list.Total - list.Visible;
        if (!up)
        {
            if (list.First < last) return Math.Min(list.First + list.Visible, last);
            if (began <= 0) return null;
            up = true;
            if (began < list.First) return began;
        }
        return list.First > 0 ? Math.Max(list.First - list.Visible, 0) : null;
    }
}
