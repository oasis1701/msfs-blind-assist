using MSFSBlindAssist.Services.SimPerformance;

namespace MSFSBlindAssist.SimConnect;

/// <summary>What a <see cref="SimStateTracker"/> delivery changed. Two can arrive together: opening
/// the Esc menu during active pause ends active pause and starts the menu pause in one delivery.</summary>
[Flags]
public enum SimStateChange
{
    None = 0,
    Paused = 1,
    Unpaused = 2,
    ActivePauseOn = 4,
    ActivePauseOff = 8,
    SlewOn = 16,
    SlewOff = 32,
}

/// <summary>
/// Turns the sim's pause, slew and sim-rate signals into the changes worth speaking: the "Pause_EX1"
/// system event's flags, the "Sim" system event (flight running or not), and the <c>IS SLEW ACTIVE</c>
/// and <c>SIMULATION RATE</c> simvars.
///
/// <para>Measured live on MSFS 2024 (SU build 282174, 2026-10-17, FS2020 key layout):</para>
/// <list type="bullet">
/// <item>Esc (the pause menu) reports <see cref="SimPauseFlag"/> (8); active pause (Pause/Break)
/// reports <see cref="ActivePauseFlag"/> (4); closing the menu reports 0 and ENDS an active pause that
/// was on before it.</item>
/// <item><see cref="FullPauseFlag"/> (1) only ever came from the sim itself: two 13 ms blips while a
/// flight loaded, and once about a second after entering the cockpit, held until the next Esc while the
/// sim clock kept running. It is ignored, never spoken.</item>
/// <item>The flags combine (9 = full | sim pause), so each kind is read as its own bit.</item>
/// <item>A flight load starts with "Sim" 0, then flags 0 (the menu pause the pilot left through ends),
/// then "Sim" 1: nothing changes aloud while "Sim" is 0.</item>
/// <item>"Sim" stays 1 at the MSFS 2024 main menu and on the world map, with the last aircraft's title still
/// there (2026-12-24, 1.9.37), so the camera tells the menus: <c>CAMERA STATE</c> 32 at the main menu, 35 between
/// its pages, 12 on the world map, 14 on Free Flight's aircraft page, 30 while a flight loads, 34 and 29 in the pause menu
/// of a flight, and for a second 0, with "Sim" 0, while another aircraft is put in; 11 for a moment as the sim starts, before
/// its first 32. Neither 0 nor 11 is a camera. As a pause menu closes 32 shows too, for a fraction of a second
/// (<see cref="MenuStandsMs"/>).</item>
/// <item>SIMULATION RATE moves in steps (0.25, 0.5, 1, 2, 4) only when the rate really changes: the
/// sim-rate select key alone, or a step past the limit, delivers nothing.</item>
/// </list>
///
/// <para>Each subscription delivers the current state at once; the first delivery of each signal after
/// <see cref="Reset"/> only seeds it, so connecting to a paused or sped-up sim is silent. Not measured on
/// FS2020, where a pause may report only the full-pause bit and so go unspoken.</para>
/// </summary>
public sealed class SimStateTracker
{
    /// <summary>Pause_EX1 PAUSE_STATE_FLAG_PAUSE: a "full" pause. In MSFS 2024 only the sim's own (ignored).</summary>
    public const uint FullPauseFlag = 1;
    /// <summary>Pause_EX1 PAUSE_STATE_FLAG_ACTIVE_PAUSE: active pause.</summary>
    public const uint ActivePauseFlag = 4;
    /// <summary>Pause_EX1 PAUSE_STATE_FLAG_SIM_PAUSE: the Esc menu pause.</summary>
    public const uint SimPauseFlag = 8;

    // Rates are powers of two; anything closer than this is the same rate.
    private const double SameRate = 0.001;

    private bool? _paused;
    private bool? _activePause;
    private bool? _slew;
    private double? _simRate;
    // Assumed running until "Sim" says otherwise, so a missing "Sim" delivery can never mute the
    // announcements for a whole session. Volatile: SimConnectManager.FlightRunning is read off the UI thread.
    private volatile bool _simRunning = true;

    private volatile bool _menuCamera;
    private volatile bool _cameraPending;
    private bool _ownPauses;

    /// <summary>Whether a flight runs, by the last "Sim" event: false while no flight runs (a flight's load; the menus
    /// in FS2020); true until one says otherwise.</summary>
    public bool SimRunning => _simRunning;

    /// <summary>Whether a flight runs, by "Sim" and the camera: false at the main menu and on the world map of MSFS
    /// 2024 too, and on a new connection until the camera has answered; true in a flight's pause menu.</summary>
    public bool FlightRunning => _simRunning && !_cameraPending && !_menuCamera;

    /// <summary>Whether the camera, asked for on this connection, has not answered yet. It answers with the first frame of a
    /// simulator that has started; one that is still starting says "Sim" 1 without it (96 s measured, 2026-12-28).</summary>
    public bool CameraPending => _cameraPending;

    // Whether the pilot is the one who pauses. While MSFS 2024 starts (no camera yet), shows its map or main menu, or loads, it
    // pauses and goes on by itself: once a second when a flight would not start (2026-12-28). The other menu scenes (13 to 15,
    // 21) count where one of those led to them, as the map does to MSFS 2024's aircraft page (14, which counts for a connection
    // made there too); straight from a flight one may be MSFS 2020's pause menu, which is not measured.
    private bool ChangesAreThePilots => _simRunning && !_cameraPending && !_ownPauses;

    /// <summary>How long the main menu's camera (32) has to stand, straight from a flight's, to be the main menu: MSFS 2024 shows
    /// it for 0.13 to 0.34 s as the pause menu closes (every time, by Escape or Resume, 2026-12-29). A flight that is left comes
    /// to it by a page change (35) of some seconds, so a long wait costs nothing; a short one would end all guidance, unsaid,
    /// in a simulator that stalls as its pause menu closes.</summary>
    internal const long MenuStandsMs = 15000;

    private readonly Func<long> _clock;
    private bool _flightSeen;       // no Reset forgets it: a connection made at the menu tells that the last one's flight is over
    private bool _cameraSeen;       // on this connection
    private long? _mainMenuSince;   // straight from a flight's camera, not believed yet

    public SimStateTracker(Func<long>? clock = null) => _clock = clock ?? (() => Environment.TickCount64);

    /// <summary>A <c>CAMERA STATE</c> delivery. True as the pilot leaves a flight for the main menu, the world map or another
    /// menu scene, once per flight; not for the pause menu, nor for a load (30), which the pause menu's Restart shows too, nor
    /// for a page change (35), after which the menu itself comes. A main menu straight from the flight is told by
    /// <see cref="LeftMeanwhile"/>.</summary>
    public bool OnCameraState(double state)
    {
        int camera = (int)Math.Round(state);
        // No camera, the next one tells: 0 while one aircraft is swapped for another, 11 ("waiting") just before the main menu's
        // as MSFS 2024 starts (0.6 s, 2026-12-29).
        if (camera is 0 or 11) return false;
        bool fromFlight = _cameraSeen && _flightSeen && !_menuCamera;
        _cameraSeen = true;
        _cameraPending = false;
        if (camera == 32 && fromFlight)
        {
            _mainMenuSince ??= _clock();
            _ownPauses = true;
            return false;
        }
        _mainMenuSince = null;
        _menuCamera = IsMenuCamera(camera) && !(fromFlight && camera is 13 or 14 or 15 or 21);
        _ownPauses = camera is 12 or 30 or 32 or 35 || _menuCamera && (_ownPauses || camera == 14);
        if (!_menuCamera) { _flightSeen = true; return false; }
        if (!_flightSeen || camera is 30 or 35) return false;
        _flightSeen = false;
        return true;
    }

    /// <summary>Ask on every tick: true once, as a main menu that came straight from the flight has stood for
    /// <see cref="MenuStandsMs"/>. Until then the flight runs.</summary>
    public bool LeftMeanwhile()
    {
        if (_mainMenuSince is not { } since || _clock() - since < MenuStandsMs) return false;
        _mainMenuSince = null;
        _menuCamera = true;
        _flightSeen = false;
        return true;
    }

    /// <summary>The camera states of a sim with no flight in it: the world map (12), the hangar and menu scenes (13 to
    /// 15, 21; straight from a flight they are not taken for it), and MSFS 2024's flight load (30), main menu (32) and page
    /// changes (35).</summary>
    public static bool IsMenuCamera(int state) => state is 12 or 13 or 14 or 15 or 21 or 30 or 32 or 35;

    /// <summary>Forgets every state: the next delivery of each signal seeds silently. Call per connection.
    /// <paramref name="cameraFollows"/>: the camera is asked for on it, so no flight counts as running before it answers; false
    /// where it cannot be, or everything that asks for a flight would stay silent for good.</summary>
    public void Reset(bool cameraFollows = false)
    {
        _cameraPending = cameraFollows;
        _ownPauses = false;
        _paused = null;
        _activePause = null;
        _slew = null;
        _simRate = null;
        _simRunning = true;
        _menuCamera = false;
        _cameraSeen = false;
        _mainMenuSince = null;
    }

    /// <summary>The "Sim" system event: true while a flight runs. While false, changes are tracked silently.</summary>
    public void OnSimRunning(bool running) => _simRunning = running;

    /// <summary>A "Pause_EX1" delivery. Returns what changed aloud.</summary>
    public SimStateChange OnPauseFlags(uint flags)
    {
        bool paused = (flags & SimPauseFlag) != 0;
        bool activePause = (flags & ActivePauseFlag) != 0;

        var change = SimStateChange.None;
        if (_paused is bool wasPaused && wasPaused != paused)
            change |= paused ? SimStateChange.Paused : SimStateChange.Unpaused;
        if (_activePause is bool wasActive && wasActive != activePause)
            change |= activePause ? SimStateChange.ActivePauseOn : SimStateChange.ActivePauseOff;

        _paused = paused;
        _activePause = activePause;
        return ChangesAreThePilots ? change : SimStateChange.None;
    }

    /// <summary>An <c>IS SLEW ACTIVE</c> delivery. Returns what changed aloud.</summary>
    public SimStateChange OnSlew(bool active)
    {
        var change = SimStateChange.None;
        if (_slew is bool was && was != active)
            change = active ? SimStateChange.SlewOn : SimStateChange.SlewOff;

        _slew = active;
        return ChangesAreThePilots ? change : SimStateChange.None;
    }

    /// <summary>A <c>SIMULATION RATE</c> delivery. Returns the new rate when it changed aloud, else null.
    /// A rate of zero or less is not a rate and is ignored.</summary>
    public double? OnSimRate(double rate)
    {
        if (rate <= 0) return null;
        bool changed = _simRate is double was && Math.Abs(was - rate) >= SameRate;
        _simRate = rate;
        return changed && ChangesAreThePilots ? rate : null;
    }

    /// <summary>The words for <paramref name="change"/>; null when nothing changed.</summary>
    public static string? Describe(SimStateChange change)
    {
        var parts = new List<string>(2);
        if (change.HasFlag(SimStateChange.Paused)) parts.Add("Sim paused");
        if (change.HasFlag(SimStateChange.Unpaused)) parts.Add("Sim unpaused");
        if (change.HasFlag(SimStateChange.ActivePauseOn)) parts.Add("Active pause on");
        if (change.HasFlag(SimStateChange.ActivePauseOff)) parts.Add("Active pause off");
        if (change.HasFlag(SimStateChange.SlewOn)) parts.Add("Slew on");
        if (change.HasFlag(SimStateChange.SlewOff)) parts.Add("Slew off");
        return parts.Count == 0 ? null : string.Join(". ", parts);
    }

    /// <summary>"Sim rate 4x", "Sim rate 0.5x": the Sim Performance window's wording for the rate.</summary>
    public static string DescribeSimRate(double rate) => $"Sim rate {SimPerformanceFormatter.SimRateText((float)rate)}";
}
