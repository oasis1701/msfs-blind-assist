using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The waypoint passing call ("Passing K A T O K. Next B E A N O, 21 miles."), as the DA40 has it
/// (<see cref="GpsWaypointSequencer"/>, the owner 2026-12-14 and 2026-12-17). The names are the FMS's own:
/// its active leg and the leg before it, from the MFD agent's dest() reply, since the stock GPS idents go
/// blank on procedures and are wrong on the ground. The test is the sequencer's: the active leg changed, the
/// leg before the new one is the one that was active, and the aircraft is moving. So a Direct To, a plan
/// edit and a parked import say nothing. Distance to the new leg from the same reply as its name, the stock
/// GPS frame's only where the reply has none (<see cref="C680Destination.WithFmsLeg"/>). Pure: the definition feeds it once a
/// second and speaks what it returns.
/// </summary>
internal sealed class C680WaypointPassing
{
    private string? _activeLeg;   // the FMS's active leg at the last frame that named one; null before the first

    /// <summary>The aircraft or the connection changed: the next frame is a baseline, never a passing.</summary>
    public void Reset() => _activeLeg = null;

    /// <summary>
    /// One GPS frame with the FMS reply read for it. The line to say when a waypoint was passed, else null.
    /// A reply that names no active leg (the MFD unreadable, a leg with no fix) changes nothing: the last
    /// named leg is kept, so the leg after an unnamed one is not called as a passing of it.
    /// </summary>
    public string? Feed(SimConnectManager.GpsWaypointData data, string? fmsReply, Func<double, string>? distance = null)
    {
        string next = C680Destination.ActiveLegName(fmsReply);
        if (next.Length == 0) return null;
        var reading = GpsWaypointSequencer.Read(data, _activeLeg, next, C680Destination.PreviousLegName(fmsReply));
        _activeLeg = next;
        if (reading.PassedId.Length == 0) return null;
        return GpsWaypointSequencer.ComposePassing(C680Destination.WithFmsLeg(reading, fmsReply), distance);
    }
}
