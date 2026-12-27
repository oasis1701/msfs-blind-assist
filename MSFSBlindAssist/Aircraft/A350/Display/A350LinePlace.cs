namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The line a pilot stood on when a list or a question opened over the page, and where it is once that is gone (pure): the
/// window's list box alone keeps the row number, which by then is another line's (OTHH, 2026-12-24: CONFIRM * of SELECT XPDR IN STBY?
/// left the MFD window on "G/S MODE: OFF", a runway picked for the ND's map left its window on "ARPT SEL tab").</summary>
public sealed record A350LinePlace(IReadOnlyList<MfdLine> Lines, int Index)
{
    /// <summary>The place of line <paramref name="on"/> of <paramref name="lines"/>, or null with none.</summary>
    public static A350LinePlace? Of(IReadOnlyList<MfdLine> lines, int? on) =>
        on is int i && i >= 0 && i < lines.Count ? new A350LinePlace(lines, i) : null;

    /// <summary>Where that line stands in <paramref name="now"/>, else its nearest neighbour that is still there: one of its own group
    /// first ("MODE: AUTO" for "MODE: STBY"), then the one above. Null when nothing of the page is left.</summary>
    public int? In(IReadOnlyList<MfdLine> now)
    {
        if (At(Index) is int same) return same;
        for (int away = 1; away < Lines.Count; away++)
        {
            int? above = At(Index - away), below = At(Index + away);
            if (above != null && below != null)
                return Group(Index) is { } group && Group(Index + away) == group && Group(Index - away) != group ? below : above;
            if ((above ?? below) is int near) return near;
        }
        return null;

        int? At(int line)
        {
            if (line < 0 || line >= Lines.Count) return null;
            for (int n = 0; n < now.Count; n++)
                if (Same(Lines[line], now[n])) return n;
            return null;
        }

        string? Group(int line) => Lines[line].Spoken.Split(':') is { Length: > 1 } parts ? parts[0] : null;
    }

    /// <summary>One control in two readings, whatever it holds: its kind at its click point; a line no click lands on, by its words; a
    /// name on the ND's map by the name, as the map moves under it.</summary>
    internal static bool Same(MfdLine a, MfdLine b)
    {
        if (a.Kind == "map") return b.Kind is "map" or "text" && Name(a) == Name(b);
        return a.Kind == b.Kind && (a.ClickX < 0
            ? b.ClickX < 0 && a.Spoken == b.Spoken
            : Math.Abs(a.ClickX - b.ClickX) < 2 && Math.Abs(a.ClickY - b.ClickY) < 2);

        static string Name(MfdLine l) => l.Spoken.Split(',', ':', '(')[0].TrimEnd();   // "Taxiway L6 (BTV exit)" once set is Taxiway L6 still
    }
}
