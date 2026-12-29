using System.Globalization;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// How far ahead of the aircraft datum the nosewheel stands, in metres. GSX's stop positions are
/// where the NOSEWHEEL stops, so docking needs it to know where the datum belongs ([DCK-16]).
/// <see cref="GsxAirplaneProfile.GetNosewheel"/> has the order of the sources. Pure text and file
/// reading, nothing else of the app, so the standalone probes can link it. Never throws.
/// </summary>
public static class GsxNosewheel
{
    private const double MetresPerFoot = 0.3048;
    private const double MinMetres = 0.5, MaxMetres = 45.0;
    /// <summary>The nosewheel stands on the centreline; a foremost wheel further out than this (feet) is a main gear.</summary>
    private const double CentrelineFeet = 1.5;

    /// <summary>
    /// Published wheelbases (nose gear to main gear), metres. The datum of every airliner measured
    /// lies 4.2 to 4.5 m ahead of its main gear, so the nosewheel is nearer the datum than the
    /// wheelbase says. See <see cref="FallbackShare"/>.
    /// </summary>
    private static readonly Dictionary<string, double> WheelbaseMetres = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A318"] = 10.25, ["A319"] = 11.04, ["A19N"] = 11.04, ["A320"] = 12.64, ["A20N"] = 12.64,
        ["A321"] = 16.90, ["A21N"] = 16.90, ["A306"] = 18.60, ["A30B"] = 18.60, ["A3ST"] = 18.60, ["A310"] = 15.21,
        ["A332"] = 22.18, ["A338"] = 22.18, ["A333"] = 25.37, ["A339"] = 25.37, ["A343"] = 25.37,
        ["A346"] = 33.00, ["A359"] = 28.66, ["A35K"] = 32.48, ["A388"] = 31.88,
        ["B712"] = 17.60, ["B733"] = 12.45, ["B734"] = 14.27, ["B735"] = 11.07, ["B736"] = 11.23,
        ["B737"] = 12.60, ["B37M"] = 12.60, ["B738"] = 15.60, ["B38M"] = 15.60, ["B739"] = 17.17, ["B39M"] = 17.17,
        ["B742"] = 25.60, ["B743"] = 25.60, ["B744"] = 25.60, ["B748"] = 29.70,
        ["B752"] = 18.29, ["B753"] = 22.35, ["B762"] = 19.69, ["B763"] = 22.76, ["B764"] = 26.20,
        ["B772"] = 25.88, ["B77L"] = 25.88, ["B773"] = 31.22, ["B77W"] = 31.22,
        ["B788"] = 22.78, ["B789"] = 25.83, ["B78X"] = 28.88, ["MD11"] = 24.61, ["DC10"] = 22.07,
        ["MD82"] = 22.05, ["MD83"] = 22.05, ["MD88"] = 22.05, ["MD87"] = 19.18, ["MD90"] = 23.52,
        ["E170"] = 10.60, ["E75L"] = 11.40, ["E75S"] = 11.40, ["E190"] = 13.83, ["E195"] = 14.64,
        ["BCS1"] = 13.10, ["BCS3"] = 15.24,   // Airbus A220, published to the foot (43 and 50 ft)
        ["CRJ2"] = 11.40, ["CRJ7"] = 15.01, ["CRJ9"] = 17.27, ["CRJX"] = 18.80, ["AT72"] = 10.77, ["AT75"] = 10.77, ["AT76"] = 10.77, ["DH8D"] = 13.94,
        ["AT43"] = 8.78, ["AT44"] = 8.78, ["AT45"] = 8.78, ["AT46"] = 8.78,
        ["B461"] = 10.09, ["B462"] = 11.20, ["B463"] = 12.52, ["RJ70"] = 10.09, ["RJ85"] = 11.20, ["RJ1H"] = 12.52,
    };

    /// <summary>
    /// The share of the wheelbase the fallback takes. Chosen to err SHORT of the stop, never past it:
    /// against the five types whose gsx.cfg was read it gives 1.8 to 3.2 m too much.
    /// </summary>
    private const double FallbackShare = 0.92;

    /// <summary>
    /// The ICAO designator for what the simulator reports: trimmed, upper case, and corrected for the
    /// aircraft that report something that is not a designator. The first word counts ("A359 ULR").
    /// Empty for nothing.
    /// </summary>
    public static string CanonicalIcao(string? icaoType)
        => (icaoType ?? string.Empty).Trim().Split(' ')[0].ToUpperInvariant() switch
        {
            "A380" => "A388",
            "MD11F" => "MD11",
            var other => other,
        };

    /// <summary>The estimate for a type from its published wheelbase, erring short; null for a type not in the table.</summary>
    public static double? TypeFallback(string? icaoType)
        => WheelbaseMetres.TryGetValue(CanonicalIcao(icaoType), out double wheelbase) ? wheelbase * FallbackShare : null;

    /// <summary><c>nosegear</c> of a gsx.cfg's [aircraft] section; null when missing or out of range.</summary>
    public static double? ParseGsxCfg(IReadOnlyList<string> lines)
    {
        foreach (var (section, key, value) in Entries(lines))
            if (section == "aircraft" && key == "nosegear")
                return Number(value) is { } metres ? InRange(metres) : null;
        return null;
    }

    /// <summary>
    /// The nosewheel of a flight_model.cfg: the foremost wheel contact point (class 1), when it is on
    /// the centreline, plus the datum's own offset; feet in the file. Reads the MSFS 2020 form
    /// (<c>point.0 = 1, 79.46, 0, ...</c>) and the 2024 one (<c>point.0 = Name:Nose#Properties:1, 79.46, 0, ...</c>).
    /// </summary>
    public static double? ParseFlightModel(IReadOnlyList<string> lines)
    {
        double datumFeet = 0;
        // By point, so that in merged files (LoadedAircraft) a preset's point replaces the common one.
        var wheels = new Dictionary<string, (double Along, double Lateral)>();
        foreach (var (section, key, value) in Entries(lines))
        {
            if (section == "weight_and_balance" && key == "reference_datum_position")
                datumFeet = Number(value.Split(',')[0]) ?? 0;
            else if (section == "contact_points" && key.StartsWith("point.", StringComparison.Ordinal))
            {
                int properties = value.IndexOf("Properties:", StringComparison.OrdinalIgnoreCase);
                string[] parts = (properties < 0 ? value : value[(properties + "Properties:".Length)..]).Split(',');
                wheels.Remove(key);
                if (parts.Length < 3 || Number(parts[0]) != 1.0
                    || Number(parts[1]) is not { } along || Number(parts[2]) is not { } lateral) continue;
                wheels[key] = (along, lateral);
            }
        }
        if (wheels.Count == 0) return null;
        var wheel = wheels.Values.MaxBy(w => w.Along);
        if (Math.Abs(wheel.Lateral) > CentrelineFeet) return null;
        return InRange((datumFeet + wheel.Along) * MetresPerFoot);
    }

    /// <summary>The <c>icaotype</c> of a gsx.cfg, canonical; empty when it names none.</summary>
    public static string GsxCfgIcao(IReadOnlyList<string> lines)
        => CanonicalIcao(Value(lines, "aircraft", "icaotype"));

    /// <summary>The first value of a key that is not empty, without its quotes; empty when there is none.</summary>
    public static string Value(IReadOnlyList<string> lines, string section, string key)
        => Entries(lines).Where(e => e.Section == section && e.Key == key)
            .Select(e => e.Value.Trim().Trim('"').Trim()).FirstOrDefault(v => v.Length > 0) ?? string.Empty;

    /// <summary>The key = value lines of a cfg with their section, both lower case, comments removed.</summary>
    private static IEnumerable<(string Section, string Key, string Value)> Entries(IReadOnlyList<string> lines)
    {
        string section = string.Empty;
        foreach (string raw in lines)
        {
            int comment = raw.IndexOf(';');
            string line = (comment >= 0 ? raw[..comment] : raw).Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim().ToLowerInvariant(); continue; }
            int eq = line.IndexOf('=');
            if (eq > 0) yield return (section, line[..eq].Trim().ToLowerInvariant(), line[(eq + 1)..].Trim());
        }
    }

    private static double? Number(string text)
        => double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

    private static double? InRange(double metres) => metres is >= MinMetres and <= MaxMetres ? metres : null;
}
