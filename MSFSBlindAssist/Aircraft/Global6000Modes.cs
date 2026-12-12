namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global's autopilot mode names as spoken words. The codes are the Working Title FMA codes and
/// the autothrottle mode strings, measured on the aircraft's data bus in flight (2026-12-11,
/// docs/global-6000.md): no sim variable carries them, so these tables serve the bus reader of
/// project 2. Null for a code that was never measured.
/// </summary>
public static class Global6000Modes
{
    private static readonly Dictionary<int, string> LateralNames = new()
    {
        [1] = "Roll", [3] = "FMS", [4] = "Heading", [6] = "Localizer", [7] = "Back course", [11] = "Go-around",
    };

    private static readonly Dictionary<int, string> VerticalNames = new()
    {
        [2] = "Vertical speed", [3] = "Flight level change", [4] = "Altitude hold", [7] = "Glideslope", [10] = "Go-around",
    };

    private static readonly Dictionary<string, string> AutothrottleNames = new(StringComparer.Ordinal)
    {
        ["SPD"] = "Speed", ["GA"] = "Go-around thrust", ["OFF"] = "Off",
    };

    public static string? Lateral(double code) => Lookup(LateralNames, code);

    public static string? Vertical(double code) => Lookup(VerticalNames, code);

    /// <summary>The bus gives the autothrottle mode as a string ("OFF", "SPD", "GA").</summary>
    public static string? Autothrottle(string? mode) =>
        mode != null && AutothrottleNames.TryGetValue(mode, out var name) ? name : null;

    private static string? Lookup(Dictionary<int, string> names, double code) =>
        code == Math.Round(code) && names.TryGetValue((int)code, out var name) ? name : null;
}
