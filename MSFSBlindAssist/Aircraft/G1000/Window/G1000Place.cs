namespace MSFSBlindAssist.Aircraft.G1000.Window;

/// <summary>
/// The pilot's place in the G1000 window's list. A page that is redrawn keeps the line they were on, a
/// window that opens over it starts at its own first line (a choice list at its current choice), and
/// when that window closes the list is back on the line it was opened from, however many windows deep.
/// </summary>
public sealed class G1000Place
{
    /// <summary>The screens under the one showing, each with the line it was left on, the page first.</summary>
    private readonly List<(string View, G1000Line? Line, int Index)> _under = new();

    /// <summary>Whether the last <see cref="After"/> was a window closing: the pilot is back where they were, so its title is no news.</summary>
    public bool Returned { get; private set; }

    private bool _replaced;

    /// <summary>The page box shuts every open window before it opens the next, so the one the next <see cref="After"/> finds
    /// has nothing but the page under it, and none of those passed through is there to come back to.</summary>
    public void WindowReplaced() => _replaced = true;

    /// <summary>The line to select in <paramref name="now"/>, -1 when it has none. <paramref name="selected"/>
    /// is the line the pilot is on in <paramref name="before"/>, the screen the list shows now.</summary>
    public int After(G1000Screen? before, int selected, G1000Screen now)
    {
        Returned = false;
        bool replaced = _replaced;
        _replaced = false;
        if (before == null || before.Page != now.Page)
        {
            _under.Clear();
            return Landing(now);
        }

        var line = selected >= 0 && selected < before.Lines.Count ? before.Lines[selected] : null;
        if (before.View == now.View)
            return before.Question == now.Question && line != null && !IsAnotherList(before, now) ? Follow(line, selected, now) : Landing(now);

        if (replaced) _under.RemoveAll(u => u.View != now.Page);
        int back = _under.FindIndex(u => u.View == now.View);
        if (back >= 0)
        {
            var (_, left, index) = _under[back];
            _under.RemoveRange(back, _under.Count - back);
            Returned = true;
            return left != null ? Follow(left, index, now) : Landing(now);
        }
        if (now.Over && !(replaced && before.Over)) _under.Add((before.View, line, selected));
        return Landing(now);
    }

    /// <summary>Whether a list of choices has given way to another in the same window: picking an approach opens the list of its
    /// transitions where its own was.</summary>
    public static bool IsAnotherList(G1000Screen before, G1000Screen now)
    {
        static IEnumerable<int> Choices(G1000Screen s) => s.Lines.Where(l => l is { Kind: G1000Kind.Item, State: "pick", Id: > 0 }).Select(l => l.Id);
        return before.View == now.View && Choices(before).Any() && Choices(now).Any() && !Choices(before).Intersect(Choices(now)).Any();
    }

    /// <summary>A question's own line was spoken as it opened, so the pilot starts on its first answer, with the question above.</summary>
    private static int Landing(G1000Screen screen)
    {
        // The checklist groups begin with the emergency ones, which are what a pilot opens the list in a hurry for: from the
        // current group, further down, they would have to know to go up (2026-12-30).
        bool fromTheTop = screen.View.EndsWith("ChecklistCategorySelectionPopup", StringComparison.Ordinal);
        for (int i = 0; i < screen.Lines.Count && !fromTheTop; i++)
            if (screen.Lines[i] is { Kind: G1000Kind.Item, State: "pick", Current: true }) return i;
        if (screen.Question.Length > 0 && screen.Lines.Count > 1 && screen.Lines[0].Text == screen.Question) return 1;
        return screen.Lines.Count > 0 ? 0 : -1;
    }

    /// <summary>The same control, else the same words, else the same name with another value, else the same place.</summary>
    private static int Follow(G1000Line line, int index, G1000Screen now)
    {
        if (line.Id != 0)
            for (int i = 0; i < now.Lines.Count; i++)
                if (now.Lines[i].Id == line.Id) return i;

        int found = Nearest(now, index, l => l.Text == line.Text);
        if (found < 0 && G1000Screen.NameOf(line) is { } name) found = Nearest(now, index, l => G1000Screen.NameOf(l) == name);
        return found >= 0 ? found : Math.Min(index, now.Lines.Count - 1);
    }

    private static int Nearest(G1000Screen now, int index, Func<G1000Line, bool> matches)
    {
        int best = -1;
        for (int i = 0; i < now.Lines.Count; i++)
            if (matches(now.Lines[i]) && (best < 0 || Math.Abs(i - index) < Math.Abs(best - index))) best = i;
        return best;
    }
}
