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
/// </summary>
internal sealed class G1000TurnAlert
{
    /// <summary>The PFD row the agent gives it. A CONTRACT with <c>A.pfdWindows</c> in coherent-da40-g1000-agent.js,
    /// as is <see cref="LegRow"/>.</summary>
    internal const string Row = "Waypoint alert: ";
    internal const string LegRow = "Active waypoint: ";

    /// <summary>After this long without one, an alert is another turn whatever it says: the next lap of a hold.</summary>
    internal const int ForgetMs = 60000;

    private static readonly Regex Text = new(@"^Next DTK (\d{1,3})\s*°\s*(?:in (\d{1,2}) sec|now)$", RegexOptions.CultureInvariant);

    private string _leg = "";
    private int _track, _seconds;
    private DateTime _seenAt = DateTime.MinValue;

    public void Forget() => _seenAt = DateTime.MinValue;

    /// <summary>What a read of the PFD says of a turn not said yet, with the seconds that read shows; null for nothing.
    /// Call it on every read, spoken or not, so that a turn passed over in silence is not said late.</summary>
    public string? Step(IReadOnlyList<string> rows, DateTime now)
    {
        string? row = rows.FirstOrDefault(r => r.StartsWith(Row, StringComparison.Ordinal));
        if (row == null || Text.Match(row[Row.Length..].Trim()) is not { Success: true } m) return null;

        int track = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int seconds = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        string leg = LegOf(rows);

        bool turn = _seenAt == DateTime.MinValue || (now - _seenAt).TotalMilliseconds > ForgetMs
            || seconds > _seconds && (leg != _leg || Apart(track, _track) > 2);   // 2: the G1000 works the track out as it flies
        _seenAt = now;
        _seconds = seconds;
        if (!turn) return null;
        (_leg, _track) = (leg, track);
        return Words(track, seconds);
    }

    internal static string Words(int track, int seconds) => FormattableString.Invariant(
        $"Next desired track {(track == 0 ? 360 : track):000} {(seconds == 0 ? "now" : seconds == 1 ? "in 1 second" : $"in {seconds} seconds")}");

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
