namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The notice an FMS page shows on its top line, between the system's menu and the flight number (pure): D-ATIS RECEIVED, a company
/// flight plan or winds received. A sighted pilot sees it come; it is no scratchpad message, so nothing said it (flown
/// 2026-12-23: the company plan and winds came unsaid). Said once two reads agree on it, by the background reader whether an MFD
/// window is open or not. Only an FMS page shows it: another system's page (ATC COM, SURV) says CHECK FMS MESSAGE there or
/// nothing, and decides nothing, so going there and back says nothing again.
/// </summary>
public sealed class A350FmsNotices
{
    private string? _agreed;    // the notice two reads of an FMS page last agreed on ("": none); null: the next agreement is the baseline
    private string? _pending;

    /// <summary>The notice to say now, or null.</summary>
    public string? Observe(IReadOnlyList<MfdLine> lines)
    {
        if (Notice(lines) is not { } notice) return null;
        var previous = _pending;
        _pending = notice;
        if (notice != previous || notice == _agreed) return null;
        var before = _agreed;
        _agreed = notice;
        return before == null || notice.Length == 0 || OnScratchpad(lines, notice) ? null : notice;
    }

    // The scratchpad brings the same words (D-ATIS RECEIVED): the message call-out, or the open MFD window, says them.
    private static bool OnScratchpad(IReadOnlyList<MfdLine> lines, string notice) =>
        A350MfdPage.Scratchpad(lines) is { } pad && A350MfdWording.Message(pad) == notice;

    public void Reset() { _agreed = null; _pending = null; }

    /// <summary>The top line's notice ("" for none), or null when the read decides nothing: no FMS page, or a torn text.</summary>
    internal static string? Notice(IReadOnlyList<MfdLine> lines)
    {
        int flight = -1;
        for (int i = 0; i < lines.Count && flight < 0; i++)
            if (lines[i].Spoken.StartsWith("Flight number: ", StringComparison.Ordinal)) flight = i;
        if (flight < 1 || !OnFms(lines.Take(flight))) return null;
        var top = lines.Take(flight).LastOrDefault(l => l.Kind == "text" && Math.Abs(l.ClickY - lines[flight].ClickY) < 15);
        if (top == null) return "";
        string said = A350MfdWording.Speak(top.Kind, top.Spoken);
        return said.Contains(A350MfdPage.Unreadable, StringComparison.Ordinal) ? null : said;
    }

    // The system by the selector's own line ("FMS 1 menu"), never an item of its open menu: that lists "FMS 1 button" over ATC COM's page too.
    private static bool OnFms(IEnumerable<MfdLine> top) =>
        top.FirstOrDefault(l => l.Kind == "menu") is { } selector && selector.Spoken.StartsWith("FMS ", StringComparison.Ordinal);
}
