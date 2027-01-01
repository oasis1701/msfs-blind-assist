using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The waypoint passing call's wiring: one FMS read per GPS frame (once a second, over the definition's one MFD
/// client, [C680-4]) fed to <see cref="C680WaypointPassing"/>, and its line spoken unless its Ctrl+M row
/// ("Waypoint Passing Call") is unticked. It speaks from a SimConnect callback, outside MainForm's mute wrap, so it
/// checks the row itself, as the settle and the gear line do.
/// </summary>
public partial class SkywardC680Definition
{
    internal const string WaypointPassingKey = "C680_WAYPOINT_PASSING";

    private readonly C680WaypointPassing _waypointPassing = new();
    private SimConnectManager? _waypointSource;
    private bool _waypointReading;

    private static bool IsWaypointPassingMuted => IsMuted(WaypointPassingKey);

    /// <summary>From <see cref="Start"/>: follow the GPS frames of this connection.</summary>
    private void StartWaypointPassing(SimConnectManager simConnect)
    {
        StopWaypointPassing();
        _waypointSource = simConnect;
        simConnect.GpsWaypointReceived += OnGpsWaypointFrame;
    }

    /// <summary>From <see cref="StopCasMonitor"/>: the aircraft is no longer current.</summary>
    private void StopWaypointPassing()
    {
        if (_waypointSource != null) _waypointSource.GpsWaypointReceived -= OnGpsWaypointFrame;
        _waypointSource = null;
        _waypointPassing.Reset();
    }

    private async void OnGpsWaypointFrame(object? sender, SimConnectManager.GpsWaypointData data)
    {
        // One read at a time: a slow answer never queues the frames behind it.
        if (_waypointReading) return;
        _waypointReading = true;
        try
        {
            string reply = await ReadFmsReplyAsync();
            if (_waypointSource == null) return;   // stopped while the read was out
            if (_waypointPassing.Feed(data, reply) is { } line && !IsWaypointPassingMuted)
                _backgroundAnnouncer?.AnnounceImmediate(line);   // at once: a report is due within seconds of the fix
        }
        catch (Exception ex) { Log.Debug("C680", $"Waypoint passing: {ex.Message}"); }
        finally { _waypointReading = false; }
    }
}
