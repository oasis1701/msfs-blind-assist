using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.G1000;

/// <summary>
/// An aircraft flown through the stock Working Title G1000's display windows
/// (<see cref="Forms.G1000.G1000Window"/>): the COWS DA40 and the Cessna 172. The window
/// hands it what it reads. MainForm starts its CAS watcher in both <c>MainForm_Load</c> and
/// <c>SwitchAircraft</c> (DA40S-7), and stops all its background work when the pilot switches away.
/// </summary>
public interface IG1000DisplayOwner
{
    /// <summary>Starts the always-on CAS and FMA watcher (<see cref="G1000CasWatcher"/>).</summary>
    void StartCasMonitor(ScreenReaderAnnouncer announcer);

    /// <summary>
    /// The aircraft is being switched away: stops the CAS watcher and everything else this definition
    /// left running (settle timers, held presses, a window reading through it), so nothing speaks for
    /// it or writes to the aircraft that comes next.
    /// </summary>
    void StopBackgroundWork();

    /// <summary>The PFD window's rows, fed in while the window holds the AS1000_PFD socket.</summary>
    void ProcessCasRows(List<string> rows);

    /// <summary>The PFD window takes the socket (true) or gives it back (false).</summary>
    void SuspendCasMonitor(bool suspended, Func<string, Task<string>>? invokeWhileSuspended = null);

    /// <summary>The MFD window's rows, for the G1000's unit settings (the DA40 reads its readouts in them).</summary>
    void NoteDisplayUnits(IEnumerable<string> rows);

    /// <summary>A radio the window just tuned, so the aircraft's own settle announcer does not say it again.</summary>
    void MarkRadioTunedByWindow(string varKey);

    /// <summary>A PFD softkey the window just pressed, so the watcher does not repeat what its read-back says.</summary>
    void NotePfdSoftkeyPress();

    /// <summary>Tunes a standby frequency, inside the range <see cref="Window.G1000Entry"/> checked, and confirms it aloud.</summary>
    void SetStandby(bool com, int radio, double mhz, SimConnectManager sim, ScreenReaderAnnouncer announcer);

    /// <summary>Swaps a radio's active and standby frequencies and says so.</summary>
    void SwapRadio(bool com, int radio, SimConnectManager sim, ScreenReaderAnnouncer announcer);

    /// <summary>Sets the altimeter the PFD shows and confirms it aloud.</summary>
    void SetMainAltimeter(double inHg, SimConnectManager sim, ScreenReaderAnnouncer announcer);

    /// <summary>Sets the squawk, four digits 0 to 7. The window says what the display then shows; the
    /// aircraft keeps its own background call-out of that code quiet.</summary>
    void SetTransponder(string code, SimConnectManager sim, ScreenReaderAnnouncer announcer);
}
