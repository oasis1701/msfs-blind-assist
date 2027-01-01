using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The MFD's list boxes [A350-21]: a box with a text box in it and an arrow at its right end (<see cref="MfdLine.ListX"/>).
/// A click on the arrow opens the list under the box and a click on an entry selects it; a click on the text box closes the list and takes the keys, which
/// filter the list and, on a box whose page takes a typed name (DIRECT TO's), enter it. A page that takes a choice of its list
/// alone (OFFSET's START WPT and END WPT) shows nothing of what was typed: the box keeps its value. Live 2026-11-21, the owner's
/// flight: END WPT kept AJJAY for RIKAL typed seven times; a click at the arrow and one on RIKAL selected it. Pure.
/// </summary>
internal static class A350MfdListBox
{
    private static readonly Regex EntryName = new(@"^(?<name>.+?) button(?:,.*)?$", RegexOptions.Compiled);

    /// <summary>The same box in another read: a list box at its place.</summary>
    private static int IndexOf(IReadOnlyList<MfdLine> lines, MfdLine box)
    {
        for (int i = 0; i < lines.Count; i++)
            if (lines[i].ListX != null && Math.Abs(lines[i].ClickX - box.ClickX) <= 2 && Math.Abs(lines[i].ClickY - box.ClickY) <= 2)
                return i;
        return -1;
    }

    /// <summary>The entries of <paramref name="box"/>'s list while it is open in <paramref name="lines"/>: the reader puts an open
    /// list's items straight after the control that owns it, which then says "menu open". None while it is closed.</summary>
    public static IReadOnlyList<MfdLine> Entries(IReadOnlyList<MfdLine> lines, MfdLine box)
    {
        int at = IndexOf(lines, box);
        if (at < 0 || !lines[at].Spoken.EndsWith(MenuOpen, StringComparison.Ordinal))
            return Array.Empty<MfdLine>();
        return lines.Skip(at + 1).TakeWhile(l => l.Kind == "menuitem").ToList();
    }

    /// <summary>The entry of the open list that is <paramref name="typed"/>: its whole name, case ignored (a part of a name picks
    /// nothing: it could be two entries'). Null with the list closed or no such entry.</summary>
    public static MfdLine? EntryFor(IReadOnlyList<MfdLine> lines, MfdLine box, string typed) =>
        Entries(lines, box).FirstOrDefault(l => EntryName.Match(l.Spoken) is { Success: true } m
            && string.Equals(m.Groups["name"].Value.Trim(), typed.Trim(), StringComparison.OrdinalIgnoreCase));

    private const string MenuOpen = ", menu open";

    /// <summary>What a list box shows as its value: the reader's line is the box's name, a colon, the value, a comma and its
    /// colour, and ", menu open" after that while its list is open.</summary>
    private static string ValueOf(string spoken)
    {
        int name = spoken.IndexOf(": ", StringComparison.Ordinal);
        string value = name < 0 ? spoken : spoken[(name + 2)..];
        if (value.EndsWith(MenuOpen, StringComparison.Ordinal)) value = value[..^MenuOpen.Length];
        int colour = value.LastIndexOf(", ", StringComparison.Ordinal);
        return colour < 0 ? value : value[..colour];
    }

    /// <summary>Whether what was typed into <paramref name="box"/>'s text box was not taken: the box, read again, is still there and
    /// shows the value it had (<paramref name="box"/> is the line as it read before the entry), with nothing of what was typed in
    /// it. A box whose value changed took the entry, in whatever form it shows it; a page that went on (the box gone) took it, or
    /// is no longer this box's to judge.</summary>
    public static bool NotTaken(IReadOnlyList<MfdLine> lines, MfdLine box, string typed) =>
        IndexOf(lines, box) is int at and >= 0 && typed.Trim().Length > 0
        && ValueOf(lines[at].Spoken) == ValueOf(box.Spoken)
        && !ValueOf(lines[at].Spoken).Contains(typed.Trim(), StringComparison.OrdinalIgnoreCase);
}
