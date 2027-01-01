namespace MSFSBlindAssist.SimConnect;

/// <summary>The per-frame data a guidance mode asks for when it is switched on, and for nothing else.</summary>
public enum GuidanceStream { TakeoffAssist, Taxi, HandFly, Visual }

/// <summary>
/// Which guidance streams are wanted, across a lost connection ([SIM-27]). A request dies with its connection
/// while the mode it feeds stays on, so what is wanted is kept apart from what this connection was asked for.
/// Thread-safe: guidance can start on another thread than the one that stops it.
/// </summary>
public sealed class GuidanceStreams
{
    private readonly object _lock = new();
    private readonly HashSet<GuidanceStream> _wanted = new();
    private readonly HashSet<GuidanceStream> _asked = new();

    /// <summary>The mode is on, connected or not.</summary>
    public void Want(GuidanceStream stream) { lock (_lock) _wanted.Add(stream); }

    /// <summary>This connection was asked for the stream.</summary>
    public void Asked(GuidanceStream stream) { lock (_lock) _asked.Add(stream); }

    /// <summary>The mode is off, connected or not.</summary>
    public void Drop(GuidanceStream stream) { lock (_lock) { _wanted.Remove(stream); _asked.Remove(stream); } }

    /// <summary>A new connection, asked for nothing yet.</summary>
    public void ConnectionOpened() { lock (_lock) _asked.Clear(); }

    /// <summary>Wanted, and not asked of this connection yet.</summary>
    public IReadOnlyList<GuidanceStream> Missing()
    {
        // Asked for on every tick: nothing is allocated while nothing is missing.
        lock (_lock) return _wanted.IsSubsetOf(_asked) ? Array.Empty<GuidanceStream>() : _wanted.Except(_asked).Order().ToArray();
    }
}
