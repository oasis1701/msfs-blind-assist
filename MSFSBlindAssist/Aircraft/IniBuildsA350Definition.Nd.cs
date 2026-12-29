using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Aircraft;

/// <summary>The captain's ND as the display monitor draws it each tick (plan 01's seam, <see cref="ObserveCaptainNd"/>), read from
/// its screen's own capture.</summary>
public partial class IniBuildsA350Definition
{
    private readonly A350WaypointCallout _nextWaypoint = new();
    private readonly A350NdMessageCallout _ndMessages = new();

    /// <summary>Below this radio altitude (the A350's LAND mode height) the next waypoint is held: on an approach the only change
    /// there is the threshold's, to the missed approach, said in the flare on plan 08's flight (2026-11-03).</summary>
    private const int WaypointHeldBelowFeet = 400;

    /// <summary>The captain's ND mode knob's row ("Captain ND mode": an encoder in 2.0.0, a selector row stepped to the pick, its state
    /// <c>L:INI_MAP_MODE_CAPT_SWITCH</c>: 0 to 2 rose, 3 arc, 4 plan).</summary>
    private const string CaptainNdModeKey = "A350_EFIS_MODE_LEFT";

    /// <summary>Runs on the monitor's pool thread: reads the capture and speaks only through <paramref name="speak"/>
    /// ([SIM-5], [SIM-20]); the ground is the sim's cache, which is safe to read here. The call-out keeps its baseline while
    /// muted, so ticking the row never says a stale waypoint; on the ground it takes each change silently, and below 400 ft it
    /// holds one for a go-around (the owner: quiet on the ground and in the flare). Beside it the ND's messages (plan 28, D13,
    /// <see cref="A350NdMessageCallout"/>): a red one appearing goes to <paramref name="speakNow"/>, an amber one and every one gone
    /// to <paramref name="speak"/>; quiet on the ground, as the waypoint is (the owner, 2026-11-26: the IRS aligning and the ADIRS going
    /// off said four and five lines on the stand; the ND window still shows them), and muted it still follows the ND, so ticking its row replays nothing; a dark ND is not read at all.</summary>
    partial void ObserveNd(A350DrawCapture capture, DateTime at, bool settling, Func<string, bool> muted, Action<string> speak,
        Action<string> speakNow, bool ndDark, A350DrawCapture? pfd)
    {
        // Plan 01's condition for this seam: a draw handed in after the aircraft switched says nothing.
        if (_disposed) return;
        // The radio altitude is the PFD's own: read from its own capture (null while it is dark).
        bool held = pfd is not null && A350Pfd.RadioAltitude(pfd) is < WaypointHeldBelowFeet;
        // The name, the distance and the time of the TO box (the owner, 2026-11-25), the latter two from this read.
        string? to = A350GroundDisplays.ToWaypointLine(capture);
        if (_nextWaypoint.Observe(A350GroundDisplays.ToWaypointNameOf(to), settling || IsOnGroundNow(), held,
                to == null ? null : A350Hotkeys.NextWaypoint(to)) is { } said
            && !muted(A350WaypointCallout.Key))
            speak(said);
        // A dark ND (its reading this tick: it drew nothing) is unread: what was known is kept and nothing is said, as the mailbox
        // treats its display (final review M1); the screen that comes back is a new baseline (ruling R26).
        if (ndDark)
        {
            _ndMessages.Dark();
            return;
        }
        // A powered ND that draws no text (its start-up, about 45 s) is unread too: two such reads are dark (ruling R26, third amendment).
        if (!A350GroundDisplays.NdDrawsText(capture))
        {
            _ndMessages.Blank();
            return;
        }
        // The mode knob from the sim's cache, safe here as the ground is: a new mode is a new baseline (Plan draws no HDG).
        int? mode = _sim is { } sim && Cached(sim, CaptainNdModeKey) is double knob ? (int)Math.Round(knob) : null;
        // The time from the definition's monotonic clock (Environment.TickCount64; tests replace it), never the draw's wall-clock
        // `at`: a system clock stepped back would hold a pending "gone" (review fix round 1).
        // On the ground (the waypoint's own signal) every change is taken silently: the owner, 2026-11-26, "Yes, quiet on ground".
        var messages = _ndMessages.Observe(A350GroundDisplays.NdMessages(capture), settling, Clock(), mode, IsOnGroundNow());
        if (muted(A350NdMessageCallout.Key)) return;
        foreach (var (line, red) in messages)
        {
            if (_disposed) return;
            if (red) speakNow(line);
            else speak(line);
        }
    }
}
