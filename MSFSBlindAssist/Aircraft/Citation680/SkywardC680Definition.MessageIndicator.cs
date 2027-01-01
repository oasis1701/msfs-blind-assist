using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The PFD message indicator's wiring: one read of the indicator per GPS frame (once a second, over the CAS monitor's
/// PFD socket, [C680-4]) fed to <see cref="C680MessageIndicator"/>, and its line spoken unless its Ctrl+M row
/// ("PFD Message Indicator") is unticked. It speaks from a SimConnect callback, outside MainForm's mute wrap, so it
/// checks the row itself, as the waypoint passing call does.
/// </summary>
public partial class SkywardC680Definition
{
    internal const string MessageIndicatorKey = "C680_MESSAGE_INDICATOR";

    private readonly C680MessageIndicator _messageIndicator = new();
    private SimConnectManager? _messageIndicatorSource;
    private bool _messageIndicatorReading;

    /// <summary>From <see cref="Start"/>: follow the GPS frames of this connection.</summary>
    private void StartMessageIndicator(SimConnectManager simConnect)
    {
        StopMessageIndicator();
        _messageIndicatorSource = simConnect;
        simConnect.GpsWaypointReceived += OnMessageIndicatorFrame;
    }

    /// <summary>From <see cref="StopCasMonitor"/>: the aircraft is no longer current.</summary>
    private void StopMessageIndicator()
    {
        if (_messageIndicatorSource != null) _messageIndicatorSource.GpsWaypointReceived -= OnMessageIndicatorFrame;
        _messageIndicatorSource = null;
        _messageIndicator.Reset();
    }

    private async void OnMessageIndicatorFrame(object? sender, SimConnectManager.GpsWaypointData data)
    {
        // One read at a time: a slow answer never queues the frames behind it.
        if (_messageIndicatorReading || _casMonitor is not { } pfd) return;
        _messageIndicatorReading = true;
        try
        {
            string reply = await pfd.InvokeAsync("window.__MSFSBA_C680_CAS && __MSFSBA_C680_CAS.messageIndicator ? __MSFSBA_C680_CAS.messageIndicator() : ''");
            if (_messageIndicatorSource == null) return;   // stopped while the read was out
            if (_messageIndicator.Feed(reply, Environment.TickCount64) is { } line && !IsMuted(MessageIndicatorKey))
                _backgroundAnnouncer?.Announce(line);
        }
        catch (Exception ex) { Log.Debug("C680", $"Message indicator: {ex.Message}"); }
        finally { _messageIndicatorReading = false; }
    }
}
