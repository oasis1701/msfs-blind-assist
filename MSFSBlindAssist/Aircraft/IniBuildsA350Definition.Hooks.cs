using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Seams the display monitor calls into, so a background reader can live in a file of its own without editing the monitor
/// (A350PfdMonitor). Each `partial void` is optional: with no implementation its call compiles to nothing.
/// </summary>
public partial class IniBuildsA350Definition
{
    /// <summary>The captain's ND as the display monitor read it this tick: its screen's own capture (plan v2-04 Task 5: the records of
    /// its display in its own coordinates, whichever unit and half shows it), once a tick, after the FMA read, only when both the PFD
    /// and the ND were read. It runs on the monitor's POOL thread, so it must never touch SimConnect ([SIM-5], [SIM-20]): it reads the
    /// capture and speaks only through <paramref name="speak"/>, which posts the line to the UI thread. MainForm hands it on only while
    /// this definition is the current aircraft.</summary>
    /// <param name="nd">The ND's own capture (<see cref="A350ScreenReading.Shown"/>): read it, never change it. Null while it is dark,
    /// starting or shown nowhere: it draws nothing then.</param>
    /// <param name="at">When the tick drew it.</param>
    /// <param name="settling">True while the call-outs follow a flight just loaded silently.</param>
    /// <param name="muted">Whether a Ctrl+M row is unticked, asked by its key.</param>
    /// <param name="speak">Says a line: posted to the UI thread, where the announcer speaks.</param>
    /// <param name="speakNow">Says a line that should interrupt: posted to the UI thread, where the service's one interrupt gate
    /// (A350InterruptGate) lets it interrupt or queues it.</param>
    /// <param name="ndDark">Whether this tick's reading of the captain's ND is dark (its draw drew nothing, or its unit started no
    /// display).</param>
    /// <param name="pfd">The captain's PFD's own capture this tick (<see cref="A350ScreenReading.Shown"/>), which the radio altitude is read
    /// from; null when the PFD is dark (it shows no radio altitude then, as a dark display shows nothing).</param>
    internal void ObserveCaptainNd(A350DrawCapture? nd, DateTime at, bool settling, Func<string, bool> muted,
        Action<string> speak, Action<string> speakNow, bool ndDark = false, A350DrawCapture? pfd = null) =>
        ObserveNd(nd ?? NothingDrawn, at, settling, muted, speak, speakNow, ndDark, pfd);

    /// <summary>An ND that draws nothing (dark, starting or shown nowhere): read as a screen with no text.</summary>
    private static readonly A350DrawCapture NothingDrawn =
        new("ND", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 0);

    /// <summary>Plan 08's (IniBuildsA350Definition.Nd.cs); nothing until it is written.</summary>
    partial void ObserveNd(A350DrawCapture capture, DateTime at, bool settling, Func<string, bool> muted, Action<string> speak,
        Action<string> speakNow, bool ndDark, A350DrawCapture? pfd);
}
