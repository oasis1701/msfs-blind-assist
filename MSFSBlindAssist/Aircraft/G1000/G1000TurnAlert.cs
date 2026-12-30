using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.G1000;

/// <summary>
/// The G1000's waypoint alerter, "Next DTK 275° in 5 sec", said once per turn. It flashes over the active leg from
/// five seconds before the leg changes, counts down, says "now" for three seconds and goes: about eight seconds in
/// all (WaypointAlerter.tsx in msfs-avionics-mirror). Those are its only two texts; "Arriving at waypoint" and
/// "Hold direct" are the G3000's and G5000's.
///
/// ⚠️ THE TEXT IS NOT THE TURN. The seconds tick, and an aeroplane slower than the countdown makes the G1000 start it
/// again after "now" for the same leg. A turn is new when the countdown has begun again (more seconds than last read)
/// AND the leg or the track is another one. Both halves are needed: at the leg change the old countdown can still be
/// up beside the new leg, and along an airway one waypoint after another has the same track.
///
/// ⚠️ ONLY A TURN IS SAID. The alert comes at every leg change, so it is compared with the track of the leg flown now
/// (<see cref="NoteFlown"/>) and passed over when that is the same. A turn passed over is still one seen.
/// </summary>
internal sealed class G1000TurnAlert
{
    /// <summary>The PFD row the agent gives it. A CONTRACT with <c>A.pfdWindows</c> in coherent-da40-g1000-agent.js,
    /// as is <see cref="LegRow"/>.</summary>
    internal const string Row = "Waypoint alert: ";
    internal const string LegRow = "Active waypoint: ";

    /// <summary>The track of the leg flown now. Only while the CDI is on GPS: on LOC or VOR, and in OBS, the same box is
    /// a course the pilot set, and its row is "Selected course: ".</summary>
    internal const string TrackRow = "Desired track: ";

    /// <summary>A change of track up to this many degrees is no turn. Both figures are rounded and each is worked out at
    /// its own place on the earth, so two legs in line can show 2 apart, and 3 degrees is one second of a standard-rate
    /// turn. Seen in flight: 082 to 083 and 079 to 082 on one approach. The plan page's published course is no
    /// guide: it goes from 191 to 186 at FRIHO, where the track flown changes by half a degree and the alert says 191.</summary>
    internal const int SameTrackDegrees = 3;

    /// <summary>After this long without one, an alert is another turn whatever it says: the next lap of a hold.</summary>
    internal const int ForgetMs = 60000;

    private static readonly Regex Text = new(@"^Next DTK (\d{1,3})\s*°\s*(?:in (\d{1,2}) sec|now)$", RegexOptions.CultureInvariant);
    private static readonly Regex Degrees = new(@"^(\d{1,3})\s*°", RegexOptions.CultureInvariant);

    private string _leg = "";
    private int _track, _seconds;
    private DateTime _seenAt = DateTime.MinValue;

    private string? _flownLeg;
    private int? _flown;

    public void Forget()
    {
        _seenAt = DateTime.MinValue;
        _flownLeg = null;
        _flown = null;
    }

    /// <summary>What a read of the PFD says of a turn not said yet, with the seconds that read shows; null for nothing.
    /// Call it on every read, spoken or not, so that a turn passed over in silence is not said late.</summary>
    public string? Step(IReadOnlyList<string> rows, DateTime now)
    {
        string? row = rows.FirstOrDefault(r => r.StartsWith(Row, StringComparison.Ordinal));
        Match? m = row == null ? null : Text.Match(row[Row.Length..].Trim());
        if (m is { Success: false }) m = null;
        int seconds = m is { } c && c.Groups[2].Success ? int.Parse(c.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        string leg = LegOf(rows);

        NoteFlown(rows, leg, alerting: m != null, turning: m != null && seconds == 0, now);
        if (m == null) return null;

        int track = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        bool turn = _seenAt == DateTime.MinValue || (now - _seenAt).TotalMilliseconds > ForgetMs
            || seconds > _seconds && (leg != _leg || Apart(track, _track) > 2);   // 2: the G1000 works the track out as it flies
        _seenAt = now;
        _seconds = seconds;
        if (!turn) return null;
        (_leg, _track) = (leg, track);
        // ⚠️ 0 IS "NO NEXT TRACK", not north. The G1000 publishes 0 when it will not fly on into another leg: the plan
        // ends, or it stops sequencing at the runway because the next leg is the missed approach (computeTrackingData in
        // garminsdk's NavdataComputer.ts). A real track shows as 0 only within the half degree past north, and as 360 in
        // the half degree before it. BA cannot tell that half degree from "none", so a turn onto it goes unsaid.
        if (track == 0) return null;
        if (_flown is int flown && Apart(track, flown) <= SameTrackDegrees) return null;
        return Words(track, seconds);
    }

    /// <summary>
    /// Keeps the track of the leg flown now, for the alert to be compared with.
    ///
    /// ⚠️ Not from a read with the alert up, when an earlier one had it: once the turn begins, the desired track is
    /// already the next leg's with the old leg still named, and the turn would look like none.
    ///
    /// With the CDI on LOC or VOR nothing on the PFD says it. What was read earlier on the same leg still holds, and a leg
    /// begun since then is flown on the track its own alert gave. Otherwise it is unknown, and the turn is said.
    /// </summary>
    private void NoteFlown(IEnumerable<string> rows, string leg, bool alerting, bool turning, DateTime now)
    {
        int? shown = null;
        if (rows.FirstOrDefault(r => r.StartsWith(TrackRow, StringComparison.Ordinal)) is { } row
            && Degrees.Match(row[TrackRow.Length..].Trim()) is { Success: true } m)
            shown = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);

        if (leg == _flownLeg)
        {
            if (shown != null && (!alerting || _flown == null && !turning)) _flown = shown;
            return;
        }

        bool alerted = _flownLeg == _leg && _track != 0 && _seenAt != DateTime.MinValue
            && (now - _seenAt).TotalMilliseconds <= ForgetMs;
        _flown = _flownLeg == null && turning ? null : shown ?? (alerted ? _track : null);
        _flownLeg = leg;
    }

    internal static string Words(int track, int seconds) => FormattableString.Invariant(
        $"Track {track:000} {(seconds == 0 ? "now" : seconds == 1 ? "in 1 second" : $"in {seconds} seconds")}");

    private static int Apart(int a, int b)
    {
        int d = Math.Abs(a - b) % 360;
        return Math.Min(d, 360 - d);
    }

    /// <summary>The active leg, "WG607, from 2700FT", without the bearing and distance that move.</summary>
    private static string LegOf(IEnumerable<string> rows)
    {
        string leg = rows.FirstOrDefault(r => r.StartsWith(LegRow, StringComparison.Ordinal)) ?? "";
        int end = leg.IndexOf("bearing ", StringComparison.Ordinal);
        if (end < 0) end = leg.IndexOf("distance ", StringComparison.Ordinal);
        return end >= 0 ? leg[..end] : leg;
    }
}
