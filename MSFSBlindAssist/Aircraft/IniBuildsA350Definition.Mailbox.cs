using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Aircraft;

/// <summary>The ATC mailbox as the display monitor reads the system display each tick, which draws it (plan v2-03 Task 5; the E/WD
/// monitor's UnitRead says when): a new uplink read out once (plan 28, D14).</summary>
public partial class IniBuildsA350Definition
{
    private readonly A350UplinkCallout _uplink = new();

    /// <summary>The mailbox in the system display's reading: its lines, and whether it is powered (the display shown and not dark;
    /// unpowered, no lines). Null for no reading, one that could not be made, or a capture that failed: no read, which changes
    /// nothing.</summary>
    internal static (IReadOnlyList<MfdLine> Lines, bool Powered)? MailboxOf(A350ScreenReading? systemDisplay)
    {
        if (systemDisplay == null || systemDisplay.Failed || systemDisplay.Shown is { Capture.Ok: false }) return null;
        if (systemDisplay.Dark || systemDisplay.Shown is not { } shown) return (Array.Empty<MfdLine>(), false);
        return (A350Mailbox.Read(shown.Capture), true);
    }

    /// <summary>The mailbox from the system display's reading (<paramref name="systemDisplay"/>, the monitor's latest,
    /// <see cref="MailboxOf"/>).</summary>
    internal void ObserveMailbox(A350ScreenReading? systemDisplay, bool settling, Func<string, bool> muted, Action<string> speak)
    {
        if (MailboxOf(systemDisplay) is { } mailbox)
            ObserveMailbox(mailbox.Lines, mailbox.Powered, settling, muted, speak);
    }

    /// <summary>Runs on the display monitor's pool thread: takes the mailbox's lines and speaks only through <paramref name="speak"/>
    /// (queued: an uplink never interrupts), never through an announcer ([SIM-5], [SIM-20]). Muted, the call-out still follows the
    /// mailbox, so ticking the row never says an uplink already shown. The mailbox window stays silent: this is the one speaker.</summary>
    internal void ObserveMailbox(IReadOnlyList<MfdLine> mailbox, bool powered, bool settling, Func<string, bool> muted, Action<string> speak)
    {
        if (_disposed) return;
        if (_uplink.Observe(mailbox, powered, settling) is { } said && !muted(A350UplinkCallout.Key) && !_disposed)
            speak(said);
    }
}
