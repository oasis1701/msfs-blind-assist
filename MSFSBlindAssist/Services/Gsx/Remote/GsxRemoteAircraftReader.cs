using System.Text.Json;

namespace MSFSBlindAssist.Services.Gsx.Remote;

/// <summary>
/// Reads the loaded aircraft's passenger doors from GSX's <c>handlerData.aircraft</c>: the ones GSX itself stops by
/// ([DCK-50]). Its database has its own entry for many aircraft and then leaves the package's gsx.cfg aside.
/// Never throws; null when GSX has published no aircraft, or none with a door.
/// </summary>
public static class GsxRemoteAircraftReader
{
    public static GsxLiveDoors? ReadDoors(JsonElement? aircraft)
    {
        if (aircraft is not { ValueKind: JsonValueKind.Object } a
            || !a.TryGetProperty("icaoType", out var icao) || icao.ValueKind != JsonValueKind.String
            || !a.TryGetProperty("exits", out var exits) || exits.ValueKind != JsonValueKind.Object
            || !exits.TryGetProperty("0", out var passenger) || passenger.ValueKind != JsonValueKind.Array)   // "0": the passenger doors
            return null;

        int preferred = Number(a, "preferredExit") is { } p ? (int)p : 0;   // counted from 0
        (double Ahead, double Side)? first = null, chosen = null;
        double foremost = double.MinValue;
        foreach (var exit in passenger.EnumerateArray())   // an aircraft with fewer doors has nulls in between
        {
            if (Number(exit, "x") is not { } ahead || Number(exit, "y") is not { } side) continue;
            first ??= (ahead, side);
            if (Number(exit, "index") == preferred) chosen ??= (ahead, side);
            foremost = Math.Max(foremost, ahead);
        }
        return (chosen ?? first) is { } door
            ? new GsxLiveDoors(icao.GetString()!, new GsxAircraftGeometry(door.Ahead, door.Side, null) { ForemostDoorMetres = foremost })
            : null;
    }

    private static double? Number(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
           && v.TryGetDouble(out double value) ? value : null;
}
