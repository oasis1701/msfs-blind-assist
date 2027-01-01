namespace MSFSBlindAssist.SimConnect;

/// <summary>
/// The aircraft's position as the simulator answers now. <see cref="SimConnectManager.LastKnownPosition"/> is only what
/// some feature last asked for: in a quiet cruise nothing asks, and it can be hours old.
/// </summary>
internal static class FreshAircraftPosition
{
    internal const int DefaultTimeoutMs = 1500;

    /// <summary>Asks through <paramref name="request"/> and waits for its answer: null when none comes in time (the caller
    /// skips its turn; an old position is never handed out as a new one), or when it is 0/0, the simulator's position before a
    /// flight has one.</summary>
    public static async Task<SimConnectManager.AircraftPosition?> AskAsync(
        Action<Action<SimConnectManager.AircraftPosition>> request, int timeoutMs = DefaultTimeoutMs)
    {
        var answer = new TaskCompletionSource<SimConnectManager.AircraftPosition>(TaskCreationOptions.RunContinuationsAsynchronously);
        request(position => answer.TrySetResult(position));
        if (await Task.WhenAny(answer.Task, Task.Delay(timeoutMs)) != answer.Task) return null;
        var fresh = await answer.Task;
        return fresh.Latitude == 0 && fresh.Longitude == 0 ? null : fresh;
    }

    /// <summary><see cref="AskAsync"/> through this connection; null at once without one.</summary>
    public static Task<SimConnectManager.AircraftPosition?> GetFreshPositionAsync(
        this SimConnectManager sim, int timeoutMs = DefaultTimeoutMs) =>
        sim.IsConnected ? AskAsync(sim.RequestAircraftPositionAsync, timeoutMs) : Task.FromResult<SimConnectManager.AircraftPosition?>(null);
}
