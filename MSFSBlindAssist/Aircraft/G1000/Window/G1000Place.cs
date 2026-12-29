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

    /// <summary>The line to select in <paramref name="now"/>, -1 when it has none. <paramref name="selected"/>
    /// is the line the pilot is on in <paramref name="before"/>, the screen the list shows now.</summary>
    public int After(G1000Screen? before, int selected, G1000Screen now)
    {
        if (before == null || before.Page != now.Page)
        {
            _under.Clear();
            return Landing(now);
        }

        var line = selected >= 0 && selected < before.Lines.Count ? before.Lines[selected] : null;
        if (before.View == now.View)
            return before.Question == now.Question && line != null ? Follow(line, selected, now) : Landing(now);

        int back = _under.FindIndex(u => u.View == now.View);
        if (back >= 0)
        {
            var (_, left, index) = _under[back];
            _under.RemoveRange(back, _under.Count - back);
            return left != null ? Follow(left, index, now) : Landing(now);
        }
        if (now.Over) _under.Add((before.View, line, selected));
        return Landing(now);
    }

    private static int Landing(G1000Screen screen)
    {
        for (int i = 0; i < screen.Lines.Count; i++)
            if (screen.Lines[i] is { Kind: G1000Kind.Item, State: "pick", Current: true }) return i;
        return screen.Lines.Count > 0 ? 0 : -1;
    }

    /// <summary>The same control, else the same words, else the same name with another value, else the same place.</summary>
    private static int Follow(G1000Line line, int index, G1000Screen now)
    {
        if (line.Id > 0)
            for (int i = 0; i < now.Lines.Count; i++)
                if (now.Lines[i].Id == line.Id) return i;

        int found = Nearest(now, index, l => l.Text == line.Text);
        if (found < 0 && NameOf(line) is { } name) found = Nearest(now, index, l => NameOf(l) == name);
        return found >= 0 ? found : Math.Min(index, now.Lines.Count - 1);
    }

    private static int Nearest(G1000Screen now, int index, Func<G1000Line, bool> matches)
    {
        int best = -1;
        for (int i = 0; i < now.Lines.Count; i++)
            if (matches(now.Lines[i]) && (best < 0 || Math.Abs(i - index) < Math.Abs(best - index))) best = i;
        return best;
    }

    /// <summary>What a line is called whatever it reads now: a leg's waypoint, else the words before the colon.</summary>
    private static string? NameOf(G1000Line line)
    {
        int end = line.Text.IndexOf(line.Kind == G1000Kind.Leg ? "," : ": ", StringComparison.Ordinal);
        return end > 0 ? line.Text[..end] : line.Kind == G1000Kind.Leg ? line.Text : null;
    }
}
