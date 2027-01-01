using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The Sovereign+'s speed readouts (Shift+1 to Shift+6). Shift+1 and Shift+4 read the reference V-speeds the PFD
/// draws, from the G3000's own V-speed settings on the MFD view (<see cref="C680SpeedsReading"/>); until the pilot
/// sets them they give an estimate scaled from the panel's own defaults. Shift+5 reads the PFD's low-speed colour
/// bands (<see cref="C680SpeedBands"/>). A weight is spoken in the avionics' own weight unit. The published limits
/// (Shift+2, Shift+3, Shift+6) are this class's constants.
/// </summary>
public static class C680Speeds
{
    /// <summary>The weights the panel's default V-speeds are for: max takeoff and max landing (PANEL.XML Performance).</summary>
    public const double RefTakeoffLb = 30775, RefLandingLb = 27575;
    public const int Vfto = 180;
    /// <summary>The panel's Configuration speed group (below 18000 feet): flaps 1 / gear / flaps 2 / flaps full.</summary>
    public const int VfeFlaps1 = 250, Vlo = 210, VfeFlaps2 = 200, VfeFull = 175;
    /// <summary>The standby instrument's published limits.</summary>
    public const int Vmo = 305;
    public const double Mmo = 0.80;

    /// <summary>The G3000's group names (WT <c>VSpeedGroupType</c>), as the MFD's settings carry them.</summary>
    public const string TakeoffGroup = "Takeoff", LandingGroup = "Landing";

    private const double KgPerLb = 0.45359237;

    private static int Whole(double knots) => (int)Math.Round(knots, MidpointRounding.AwayFromZero);

    /// <summary>"10957 kilograms" or "24155 pounds": a weight in pounds, said in <paramref name="unit"/>.</summary>
    public static string Weight(double lb, C680WeightUnit unit)
        => unit == C680WeightUnit.Kilograms
            ? FormattableString.Invariant($"{Whole(lb * KgPerLb)} kilograms")
            : FormattableString.Invariant($"{Whole(lb)} pounds");

    /// <summary>Shift+1: the takeoff V-speeds; see <see cref="ComposeGroup"/>.</summary>
    public static string ComposeTakeoff(C680SpeedsReading? reading, double? grossLb)
        => ComposeGroup(reading, TakeoffGroup, "Takeoff", RefTakeoffLb, grossLb);

    /// <summary>Shift+4: the landing V-speeds; see <see cref="ComposeGroup"/>.</summary>
    public static string ComposeLanding(C680SpeedsReading? reading, double? grossLb)
        => ComposeGroup(reading, LandingGroup, "Landing", RefLandingLb, grossLb);

    /// <summary>
    /// A group's V-speeds as the PFD draws them, in the group's own order and labels: "Vapp 111, Vref 104 knots". A
    /// speed the pilot has not set (no user or FMS value) is named after: ". Vfto not set, default 185". With none set,
    /// "Takeoff speeds not set. Estimate: " and the panel's defaults scaled by the square root of the weight ratio,
    /// "estimated at 10957 kilograms" (the weight in the avionics' unit, pounds when that is not read). Pure.
    /// </summary>
    public static string ComposeGroup(C680SpeedsReading? reading, string groupType, string name, double refWeightLb, double? grossLb)
    {
        if (reading == null) return $"{name} speeds not available: the MFD is not read";
        var group = reading.Groups.FirstOrDefault(g => g.Type == groupType);
        if (group == null || group.Speeds.Count == 0) return $"{name} speeds not available on the MFD";

        var set = group.Speeds.Where(s => s.Active != null).ToList();
        if (set.Count == 0) return $"{name} speeds not set. Estimate: {Estimate(group, reading.Unit, refWeightLb, grossLb)}";

        string line = string.Join(", ", set.Select(s => $"{s.Label} {Whole(s.Active!.Value)}")) + " knots";
        foreach (var unset in group.Speeds.Where(s => s.Active == null))
            line += unset.Default > 0 ? $". {unset.Label} not set, default {Whole(unset.Default)}" : $". {unset.Label} not set";
        return line;
    }

    private static string Estimate(C680VSpeedGroup group, C680WeightUnit? unit, double refWeightLb, double? grossLb)
    {
        var defaults = group.Speeds.Where(s => s.Default > 0).ToList();
        if (defaults.Count == 0) return "no default speeds on the MFD";
        if (grossLb is not > 0)
            return string.Join(", ", defaults.Select(s => $"{s.Label} {Whole(s.Default)}")) + " knots at reference weight";
        double ratio = Math.Sqrt(grossLb.Value / refWeightLb);
        return string.Join(", ", defaults.Select(s => $"{s.Label} {Whole(s.Default * ratio)}"))
            + $" knots, estimated at {Weight(grossLb.Value, unit ?? C680WeightUnit.Pounds)}";
    }

    public static string ComposeLimits() => FormattableString.Invariant($"Vmo {Vmo} knots, Mmo {Mmo:0.00}");

    public static string ComposeFlapLimits() => $"Flaps 1: {VfeFlaps1} knots. Flaps 2: {VfeFlaps2}. Flaps full: {VfeFull}. Gear operate and extended: {Vlo}";

    public static string ComposeVfto() => $"Flaps up {Vfto} knots; gear operate and extended {Vlo}";
}

/// <summary>The avionics' weight unit (garminsdk <c>UnitsWeightSettingMode</c>).</summary>
public enum C680WeightUnit { Pounds, Kilograms }

/// <summary>
/// One reference V-speed as the G3000 keeps it: its default (the panel's own value), the pilot's typed value and the
/// FMS value set when Takeoff or Landing Data is accepted; -1 is none.
/// </summary>
public sealed record C680VSpeed(string Name, string Label, double Default, double User, double Fms)
{
    /// <summary>
    /// The value the pilot or the FMS set, as the PFD's bug takes it (garminsdk.js <c>VSpeedBug</c>): a user value
    /// first, else the FMS value; null when neither is set (the bug then shows the default). A user value of 0 hides
    /// the FMS value there too, so it reads null here.
    /// </summary>
    public double? Active => User >= 0 ? (User > 0 ? User : null) : Fms > 0 ? Fms : null;
}

public sealed record C680VSpeedGroup(string Type, IReadOnlyList<C680VSpeed> Speeds);

/// <summary>The MFD agent's <c>speeds()</c> reply: the weight unit (null when not read) and the V-speed groups.</summary>
public sealed record C680SpeedsReading(C680WeightUnit? Unit, IReadOnlyList<C680VSpeedGroup> Groups)
{
    /// <summary>The touchscreen's Flap Speeds page (MFD Home, PERF): each flap setting's name ("Flaps 1") and speed as set now.</summary>
    public IReadOnlyList<(string Name, double Knots)> FlapSpeeds { get; init; } = Array.Empty<(string, double)>();

    /// <summary>The reply → the reading, or null when the MFD gave none or no instrument. Pure.</summary>
    public static C680SpeedsReading? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return null;
            C680WeightUnit? unit = (root.TryGetProperty("unit", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null) switch
            {
                "kilograms" => C680WeightUnit.Kilograms,
                "pounds" => C680WeightUnit.Pounds,
                _ => null,
            };
            var groups = new List<C680VSpeedGroup>();
            if (root.TryGetProperty("groups", out var gs) && gs.ValueKind == JsonValueKind.Array)
                foreach (var g in gs.EnumerateArray())
                {
                    var speeds = new List<C680VSpeed>();
                    if (g.TryGetProperty("speeds", out var ss) && ss.ValueKind == JsonValueKind.Array)
                        foreach (var s in ss.EnumerateArray())
                            speeds.Add(new C680VSpeed(Str(s, "name"), Str(s, "label"), Num(s, "def"), Num(s, "user"), Num(s, "fms")));
                    groups.Add(new C680VSpeedGroup(Str(g, "type"), speeds));
                }
            var flaps = new List<(string, double)>();
            if (root.TryGetProperty("flaps", out var fs) && fs.ValueKind == JsonValueKind.Array)
                foreach (var f in fs.EnumerateArray()) flaps.Add((Str(f, "name"), Num(f, "value")));
            return new C680SpeedsReading(unit, groups) { FlapSpeeds = flaps };
        }
        catch (JsonException) { return null; }
    }

    private static string Str(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static double Num(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : -1;
}

/// <summary>One flap setting's own speed (the Flap Speeds page) and its limit (the avionics' Configuration speeds), in knots.</summary>
public readonly record struct C680FlapStep(double SpeedKts, double LimitKts);

/// <summary>The aircraft's numbers the flap schedule works from ([FOC-11]), by flap selector position; never BA's own.</summary>
public sealed record C680FlapNumbers(IReadOnlyDictionary<int, C680FlapStep> Steps, int Last, double? V2Kts)
{
    /// <summary>The gear's own limit in the same Configuration group ("gr"), for the auto gear down; null when missing.</summary>
    public double? GearKts { get; init; }

    public C680FlapStep? For(int position) => Steps.TryGetValue(position, out var s) ? s : null;

    /// <summary>
    /// The numbers from a reading, for the selector positions as the Flap Selector row names them ("Up", "1", "2", "Full").
    /// The page names a setting "Flaps " and the position's word; the Configuration speed is "f" and the word's first
    /// letter (f1, f2, ff). A position with either missing has no step, so it is never selected. V2 only as set. Pure.
    /// </summary>
    public static C680FlapNumbers? From(C680SpeedsReading? reading, IReadOnlyDictionary<double, string> positions)
    {
        if (reading == null || positions.Count == 0) return null;
        var limits = reading.Groups.FirstOrDefault(g => g.Type == "Configuration")?.Speeds;
        var steps = new Dictionary<int, C680FlapStep>();
        foreach (var (position, word) in positions)
        {
            if (position < 0.5 || word.Length == 0) continue;
            double speed = reading.FlapSpeeds.FirstOrDefault(f => string.Equals(f.Name, "Flaps " + word, StringComparison.OrdinalIgnoreCase)).Knots;
            var limit = limits?.FirstOrDefault(l => string.Equals(l.Name, "f" + word[0], StringComparison.OrdinalIgnoreCase));
            if (speed > 0 && limit is { } v && (v.Active ?? v.Default) is > 0 and var knots) steps[(int)Math.Round(position)] = new C680FlapStep(speed, knots);
        }
        double? v2 = reading.Groups.FirstOrDefault(g => g.Type == C680Speeds.TakeoffGroup)?.Speeds.FirstOrDefault(s => s.Name == "2")?.Active;
        double? gear = limits?.FirstOrDefault(l => l.Name == "gr") is { } g && (g.Active ?? g.Default) is > 0 and var gearKts ? gearKts : null;
        return new C680FlapNumbers(steps, (int)Math.Round(positions.Keys.Max()), v2) { GearKts = gear };
    }
}

/// <summary>
/// Shift+5: the PFD airspeed tape's low-speed bands, read from the PFD itself (the PFD agent's <c>speedBands()</c>):
/// the aircraft's PANEL.XML colour bands with each AoA end resolved by the PFD's own AoA data, as the tape draws them.
/// On the Sovereign+ (package 1.0.7) the yellow band runs from normalized AoA 0.9 up to 0.7 and the red one from
/// 40 knots up to 0.9. Never estimated: a band the PFD cannot draw is said so.
/// </summary>
public static class C680SpeedBands
{
    /// <summary>The words the colours are said with: the PFD's caution and warning colours, as the pilot's call-outs name them.</summary>
    private static readonly (string Color, string Word)[] LowSpeedColours = { ("Yellow", "amber"), ("Red", "red") };

    /// <summary>"Low speed: amber 112, red 98", or why there is none. Pure.</summary>
    public static string Compose(string? json)
    {
        const string NotRead = "Low speed bands not available: the PFD is not read";
        if (string.IsNullOrWhiteSpace(json)) return NotRead;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return NotRead;
            bool Flag(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
            var bands = new List<(string Color, double Max)>();
            if (root.TryGetProperty("bands", out var bs) && bs.ValueKind == JsonValueKind.Array)
                foreach (var b in bs.EnumerateArray())
                    if (b.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String
                        && b.TryGetProperty("max", out var m) && m.ValueKind == JsonValueKind.Number && double.IsFinite(m.GetDouble()))
                        bands.Add((c.GetString() ?? "", m.GetDouble()));

            var parts = new List<(string Word, double Top)>();
            foreach (var (color, word) in LowSpeedColours)
                if (bands.Where(b => b.Color == color).Select(b => (double?)b.Max).Min() is { } top) parts.Add((word, top));
            if (parts.Count > 0)
                return "Low speed: " + string.Join(", ", parts.OrderByDescending(p => p.Top)
                    .Select(p => FormattableString.Invariant($"{p.Word} {(int)Math.Round(p.Top, MidpointRounding.AwayFromZero)}")));
            if (Flag("onGround")) return "Low speed bands not shown on the ground";
            if (Flag("failed")) return "Low speed bands not shown: the angle of attack data has failed";
            return "Low speed bands not shown";
        }
        catch (JsonException) { return NotRead; }
    }
}
