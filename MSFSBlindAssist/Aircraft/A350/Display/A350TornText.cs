namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>A text read while the aircraft was changing it (pure): a piece of its memory instead of words, in a draw that says nothing
/// of it (<see cref="A350DrawCapture.Torn"/> false) [A350-58]. About one recording in 300 of 2026-12-24 held one: ",Ñ$" as a check
/// box's name, "¸Ý{…Ñ$" as a green line of the E/WD.</summary>
public static class A350TornText
{
    /// <summary>The display class of the MFD, whose reader says "unreadable" in such a text's place, or the words its line held before
    /// (<see cref="A350MfdPage"/>): its texts are left to it.</summary>
    private const string MfdClass = "FMGS";

    /// <summary>Whether a text is no text of the A350's: a character outside 0x20 to 0x7E, which none of 1,688 recordings and fixtures
    /// holds in a genuine one, but for a D-ATIS's typographic apostrophe (<see cref="A350MfdPage.AsDrawn"/>); or one of its program's own
    /// names, "dme_elevation" where the PFD writes SPD BRK AUTO EXT (once in the automatic emergency descent of 2026-12-25).</summary>
    public static bool Is(string text) => ProgramName.IsMatch(text.Trim()) || Outside(text) && Outside(A350MfdPage.AsDrawn(text));

    /// <summary>Small letters joined by underlines: the A350 draws an underline only in its blanks ("____").</summary>
    private static readonly System.Text.RegularExpressions.Regex ProgramName = new("^[a-z][a-z0-9]*(_[a-z0-9]+)+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static bool Outside(string text)
    {
        foreach (char c in text)
            if (c is < ' ' or > '~') return true;
        return false;
    }

    /// <summary>Whether a good draw holds such a text.</summary>
    public static bool In(A350DrawCapture capture) => capture.Ok && capture.Texts.Any(t => Is(t.Text));

    /// <summary>The draw with each such text blank, the others and every place in it as they were (an element knows its texts by their
    /// number): for a window, where the rest is better than nothing.</summary>
    public static A350DrawCapture Without(A350DrawCapture capture)
    {
        if (!In(capture)) return capture;
        var mfds = (capture.Displays ?? Array.Empty<DrawnDisplay>()).Where(d => d.Class == MfdClass).Select(d => d.Ptr).ToHashSet();
        return capture with { Texts = capture.Texts.Select(t => Is(t.Text) && !mfds.Contains(t.Display) ? t with { Text = "" } : t).ToList() };
    }
}
