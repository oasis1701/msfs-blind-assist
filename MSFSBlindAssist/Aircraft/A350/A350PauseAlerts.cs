namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The OIS's pause overlay, heard with its window closed (X6): the aircraft pauses the sim itself at the top of descent (OPTIONS >
/// SIMULATION > PAUSE AT T.O.D) and when the autopilot drops under time compression (AP DISCONNECT PROTECTION), and the OIS shows why
/// over its RESUME FLIGHT button. Said once a pause, in the OIS's words, with where to resume. A pause with no reason of the aircraft's
/// has no such button: the pilot's own is SimStateTracker's to say, and one that is not (a save loading holds the simulator for some
/// 39 s; MSFS raises only its full-pause bit, which the tracker must not speak [SIM-21]) is said here once the sim's clock has stood
/// still for <see cref="HeldFor"/>, and again as the clock runs on. Pure.
/// </summary>
public sealed class A350PauseAlerts
{
    public const string MuteKey = "A350_OIS_PAUSE", MuteLabel = "OIS pause alerts";

    private const string Resume = "The simulation has been paused. Resume with RESUME FLIGHT on the OIS.";

    /// <summary>How long the clock must stand: a flight's load pauses for up to 1.2 s several times over (2026-12-25).</summary>
    public static readonly TimeSpan HeldFor = TimeSpan.FromSeconds(4);

    private bool _said;
    private double? _heldAt;   // the sim's clock at which an unexplained pause was first seen, seconds
    private long _heldSince;   // the wall clock then, ms
    private bool _heldSaid;

    /// <summary>Forgets a pause: a new connection's first read must not end the last one's aloud.</summary>
    public void Reset()
    {
        _said = _heldSaid = false;
        _heldAt = null;
    }

    /// <summary>What to say for one read, else null: the pause, the sim's clock (SIMULATION TIME, seconds; null when not known), whether
    /// the pilot paused or slews or no flight runs (nothing of such a pause is said here), and the wall clock (ms).</summary>
    public string? Observe(Display.A350SimPause pause, double? simSeconds = null, bool notOurs = false, long wallMs = 0)
    {
        if (_heldSaid && (notOurs || simSeconds != _heldAt))
        {
            _heldSaid = false;
            _heldAt = null;
            return notOurs || simSeconds == null ? null : "Sim unpaused";
        }
        if (!pause.IsPaused)
        {
            _said = false;
            if (!_heldSaid) _heldAt = null;
            return null;
        }
        if (_said)
            return null;
        string? why = pause.Type switch
        {
            Display.A350SimPause.TopOfDescent => "Top of descent pause.",
            Display.A350SimPause.AutopilotDisconnect => "Autopilot disconnected during time compression.",
            _ => null,
        };
        if (why == null)
            return Held(simSeconds, notOurs, wallMs);
        _said = true;
        _heldAt = null;
        _heldSaid = false;
        return $"{why} {Resume}";
    }

    private string? Held(double? simSeconds, bool notOurs, long wallMs)
    {
        if (_heldSaid)
            return null;
        if (notOurs || simSeconds is not double now)
        {
            _heldAt = null;
            return null;
        }
        if (_heldAt != now)
        {
            _heldAt = now;
            _heldSince = wallMs;
            return null;
        }
        if (wallMs - _heldSince < HeldFor.TotalMilliseconds)
            return null;
        _heldSaid = true;
        return "Sim paused";
    }
}
