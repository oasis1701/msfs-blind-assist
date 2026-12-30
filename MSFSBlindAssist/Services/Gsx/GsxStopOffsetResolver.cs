namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// Resolves the GSX per-aircraft stop offset for a gate from the airport's <c>.py</c> profile and the
/// profile's handler script (both parsed once, by path + last-write-time). An offset the handler sets with
/// <c>gate.setStopPositionOffset</c> replaces the profile's own, as GSX's manual says. Returns
/// <see cref="GsxOffset.ByDoor"/> when there is none (no profile, no function: [DCK-50]) and null when there is one that
/// cannot be told (not readable, or no aircraft type to ask it for): docking then guides to the parking
/// position and says so ([DCK-48]).
/// Never throws.
///
/// This is the WRITE-side counterpart to GateDataSource (which deliberately does NOT parse
/// <c>.py</c> for the gate LIST). Only the docking stop position consumes these offsets.
/// </summary>
public sealed class GsxStopOffsetResolver
{
    private readonly GsxProfileLocator _locator;
    private readonly object _lock = new();
    // path -> (last-write-time, what was parsed). Two files per airport visited is plenty.
    private readonly Dictionary<string, (DateTime Stamp, object Parsed)> _cache = new(StringComparer.OrdinalIgnoreCase);

    public GsxStopOffsetResolver(GsxProfileLocator? locator = null)
        => _locator = locator ?? new GsxProfileLocator();

    /// <summary>
    /// Computes the stop offset for <paramref name="icao"/> gate <paramref name="number"/>
    /// of the profile group <paramref name="group"/> (<c>ParkingSpot.GsxParkingGroup</c>; null: by
    /// <paramref name="concourse"/>, the letter of <c>ParkingSpot.Name</c>)
    /// (+ optional <paramref name="suffix"/>) and aircraft <paramref name="ac"/>.
    /// A stand with a stop table (<paramref name="table"/>, <c>ParkingSpot.GsxStopTable</c>) takes the offset from it
    /// instead of a stop function ([DCK-49]).
    /// Null: the profile moves the stop, and by how much cannot be read.
    /// </summary>
    public GsxOffset? Resolve(string? icao, string? group, string? concourse, int number, string? suffix, GsxAircraftId? ac,
        GsxStopTable? table = null)
    {
        if (string.IsNullOrWhiteSpace(icao)) return GsxOffset.ByDoor;
        try
        {
            // "Gate 317 A" of the group GATE_A: the letter is the group's, and GSX gives a script no suffix for it ([DCK-48]).
            string letter = Letter(group, concourse), own = (suffix ?? string.Empty).Trim().ToUpperInvariant();
            if (own == letter) own = string.Empty;
            if (_locator.TryFindHandler(icao, out string handler)
                && Get(handler, path => GsxPython.Parse(File.ReadAllText(path)))
                    .TryGetHandlerOffset(new(icao, letter, number, own), ac, out var set))
                return set;
            if (table != null) return table.For(ac);
            return _locator.TryFindPyProfile(icao, out string profile)
                ? GsxPyOffsetEvaluator.Evaluate(Get(profile, GsxPyProfileReader.Load), group, concourse, number, suffix, ac)
                : GsxOffset.ByDoor;
        }
        catch
        {
            return null; // a file that is there and cannot be read
        }
    }

    // The letter of a GATE_A to GATE_Z group; a plain "[parking 12]" is called "P" and has none.
    private static string Letter(string? group, string? concourse)
    {
        if (!string.IsNullOrEmpty(group)) return group.StartsWith("GATE_", StringComparison.OrdinalIgnoreCase) ? group[5..].ToUpperInvariant() : string.Empty;
        string letter = (concourse ?? string.Empty).Trim().ToUpperInvariant();
        return letter.Length is 1 or 2 ? letter : string.Empty;
    }

    private T Get<T>(string path, Func<string, T> parse) where T : class
    {
        DateTime stamp = File.GetLastWriteTimeUtc(path);
        lock (_lock)
        {
            if (_cache.TryGetValue(path, out var known) && known.Stamp == stamp && known.Parsed is T parsed) return parsed;
            if (new FileInfo(path).Length > GsxPython.MaxFile) throw new InvalidDataException("GSX profile too large");
            T fresh = parse(path);
            _cache[path] = (stamp, fresh);
            return fresh;
        }
    }
}
