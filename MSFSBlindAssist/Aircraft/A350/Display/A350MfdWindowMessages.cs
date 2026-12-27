namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The FMS message line as the MFD window follows it (pure): a message is said on the first read that shows it
/// (<see cref="A350MfdPage.MessageJustArrived"/>). It starts from the background's agreed read
/// (<see cref="A350PfdMonitor.MfdWindowOpening"/>), so a message the background has read only once is the window's to say,
/// and its last read of the captain's MFD goes back to the background as it closes (<see cref="A350PfdMonitor.MfdWindowClosed"/>),
/// so what the window said is not said again (final review 2026-10-29: a message closing the window was said twice, and
/// one posted as it opened was said by neither).
/// </summary>
public sealed class A350MfdWindowMessages
{
    private string? _last;   // the last read, of either side; null: the next read is the baseline
    private string? _title;   // the last read's page
    private bool _emptiedOnce;   // the last read, of a new page, showed no message where one stood: a page is drawn without it for one read

    public A350MfdWindowMessages(string? backgroundAgreed) => _last = backgroundAgreed;

    /// <summary>The window's last read of the captain's message line, or null when it has read none: the background reads
    /// the captain's MFD only, so a read of the first officer's is never handed to it.</summary>
    public string? Captain { get; private set; }

    /// <summary>The message to say now, or null, from a read of <paramref name="side"/>'s page (0 the captain's): the message alone,
    /// as the A380's MFD window says its footer, with no colour (<see cref="A350MfdWording.Message"/>, plan 25); the reads it compares
    /// and hands back keep theirs.</summary>
    public string? Observe(IReadOnlyList<MfdLine> lines, int side)
    {
        var pad = A350MfdPage.Scratchpad(lines);
        string? title = A350MfdPage.PageTitle(lines), before = _title;
        if (title != null) _title = title;
        if (pad != null && A350MfdPage.NoMessageRead(pad))
            return null;   // a torn read is no read (review 2026-10-30), nor one without the message's box
        // A page change draws the line empty for one read, then the same message again: said twice within two seconds (flown
        // 2026-12-23, NAV ACCURACY UPGRADED). The line counts as emptied from its second empty read on. (On the page it stood on, an
        // open notepad covers it, and it is said again as the notepad closes.)
        if (pad == A350MfdPage.EmptyScratchpad && _last != null && _last != pad && !_emptiedOnce && title != null && before != null && title != before)
        {
            _emptiedOnce = true;
            return null;
        }
        _emptiedOnce = false;
        var said = A350MfdPage.MessageJustArrived(_last, pad);
        if (said != null && _last != A350MfdPage.EmptyScratchpad && A350MfdWording.Message(said) == A350MfdWording.Message(_last!))
            said = null;   // the same message in another colour
        if (pad != null)
        {
            _last = pad;
            if (side == 0) Captain = pad;
        }
        return said == null ? null : A350MfdWording.Message(said);
    }
}
