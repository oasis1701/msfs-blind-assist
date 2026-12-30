using System.Linq;
using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.G1000;

/// <summary>
/// The PFD's airspeed tape as the G1000 has it: the colour bands and the V-speeds of its markers, each at the value the
/// pilot or the aircraft gave it. A CONTRACT with <c>A.speedTape</c> in coherent-da40-g1000-agent.js.
/// </summary>
public sealed record G1000SpeedTape(IReadOnlyList<G1000SpeedTape.Band> Bands, IReadOnlyDictionary<string, double> Speeds)
{
    public sealed record Band(string Color, double From, double To);

    /// <summary>⚠️ The full global, never a bare "A": the agent keeps its namespace in a closure.</summary>
    public const string Expression = "window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.speedTapeJson()";

    /// <summary>Where a colour begins, from the bottom up.</summary>
    public double? Bottom(string color) => Bands.Where(b => b.Color == color).Select(b => (double?)b.From).Min();

    /// <summary>A marker's speed by the aircraft's name for it ("Vr"), or null.</summary>
    public double? Speed(string name) => Speeds.TryGetValue(name, out double v) ? v : null;

    /// <summary>The agent's reply, or null when no tape was read: no connection, a dark display or failed air data.</summary>
    public static G1000SpeedTape? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Is(root, "ok") || Is(root, "failed")) return null;
            var bands = root.GetProperty("bands").EnumerateArray()
                .Select(b => new Band(b.GetProperty("color").GetString() ?? "", b.GetProperty("from").GetDouble(), b.GetProperty("to").GetDouble()))
                .ToList();
            var speeds = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in root.GetProperty("speeds").EnumerateArray())
                speeds[s.GetProperty("name").GetString() ?? ""] = s.GetProperty("knots").GetDouble();
            return new G1000SpeedTape(bands, speeds);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    private static bool Is(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
}
