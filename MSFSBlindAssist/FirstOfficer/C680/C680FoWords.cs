using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// The values the Citation Sovereign+ First Officer speaks with a read-back line (<c>ChecklistItem.LiveValue</c>) or a
/// test result, in the pilot's words. Every number is formatted with the invariant culture ([CORE-21]): "25.1 volts",
/// never "25,1" on a German Windows. Pure: null for a value not read.
/// </summary>
internal static class C680FoWords
{
    private static bool Read(double v) => !double.IsNaN(v) && double.IsFinite(v);

    /// <summary>"left 25.1 volts, right 25.0 volts".</summary>
    public static string? BatteryVolts(double left, double right)
        => Read(left) && Read(right) ? FormattableString.Invariant($"left {left:0.0} volts, right {right:0.0} volts") : null;

    /// <summary>The sources on line, by name: "APU generator", "external power and APU generator"; "none" when every
    /// one reads off.</summary>
    public static string? PowerSources(IReadOnlyList<(string Name, double OnLine)> sources)
    {
        if (sources.Any(s => !Read(s.OnLine))) return null;
        var on = sources.Where(s => s.OnLine > 0.5).Select(s => s.Name).ToList();
        return on.Count == 0 ? "none" : string.Join(" and ", on);
    }

    /// <summary>"total 3,876 pounds" (the aircraft's gauges read pounds).</summary>
    public static string? FuelTotal(double pounds)
        => Read(pounds) ? FormattableString.Invariant($"total {Math.Round(pounds):N0} pounds") : null;

    /// <summary>"flaps 1", "flaps Up": the definition's own words for the selector.</summary>
    public static string? Flaps(string? words) => words == null ? null : "flaps " + words;

    /// <summary>The altimeters: "1013, 29.92" when all three agree within the tolerance, else each one by name.</summary>
    public static string? Altimeters(double pilot, double copilot, double standby, double agreeHpa)
    {
        if (!Read(pilot) || !Read(copilot) || !Read(standby)) return null;
        double max = Math.Max(pilot, Math.Max(copilot, standby)), min = Math.Min(pilot, Math.Min(copilot, standby));
        if (max - min <= agreeHpa) return AltimeterPhrase.BothUnits((int)Math.Round(pilot, MidpointRounding.AwayFromZero), pilot / AltimeterPhrase.HpaPerInHg);
        static string H(double mb) => FormattableString.Invariant($"{Math.Round(mb, MidpointRounding.AwayFromZero):0}");
        return $"pilot {H(pilot)}, copilot {H(copilot)}, standby {H(standby)} hectopascals";
    }

    /// <summary>"Alt, code 2000, traffic Auto": the transponder mode in the definition's words, the squawk's four digits
    /// (<paramref name="code"/> is the row's raw BCD reading, 0x2000), the traffic mode as the touchscreen names it.</summary>
    public static string? Transponder(string? mode, double code, string? traffic)
    {
        if (mode == null) return null;
        string text = mode;
        if (Read(code)) text += ", code " + SkywardC680Definition.SquawkWords(code);
        if (traffic != null) text += ", traffic " + traffic;
        return text;
    }

    /// <summary>"cabin altitude 1,200 feet, climbing 300 feet per minute" (level inside 50 feet per minute).</summary>
    public static string? Cabin(double altitudeFeet, double rateFpm)
    {
        if (!Read(altitudeFeet)) return null;
        string text = FormattableString.Invariant($"cabin altitude {Math.Round(altitudeFeet):N0} feet");
        if (Read(rateFpm))
            text += Math.Abs(rateFpm) < 50 ? ", level"
                : FormattableString.Invariant($", {(rateFpm > 0 ? "climbing" : "descending")} {Math.Round(Math.Abs(rateFpm)):N0} feet per minute");
        return text;
    }

    /// <summary>The pressurization's landing elevation: from the FMS destination in the FMS mode, else the value typed on
    /// the touchscreen, "not set" for the vendor's unset value.</summary>
    public static string? LandingElevation(string? mode, string? manualFeet, string fmsMode, double unsetFeet)
    {
        if (mode == null) return null;
        if (string.Equals(mode, fmsMode, StringComparison.OrdinalIgnoreCase)) return "from the FMS destination";
        if (!NumberParsing.TryParseExternal(manualFeet ?? "", out double feet)) return null;
        return Math.Abs(feet - unsetFeet) < 0.5 ? "not set" : FormattableString.Invariant($"{Math.Round(feet):N0} feet");
    }

    /// <summary>"engines on, wings off", "engines left on, right off": each pair of anti-ice buttons.</summary>
    public static string? AntiIce(double engineL, double engineR, double wingL, double wingR)
    {
        if (!Read(engineL) || !Read(engineR) || !Read(wingL) || !Read(wingR)) return null;
        static string Pair(string name, double l, double r)
            => (l > 0.5) == (r > 0.5) ? $"{name} {(l > 0.5 ? "on" : "off")}" : $"{name} left {(l > 0.5 ? "on" : "off")}, right {(r > 0.5 ? "on" : "off")}";
        return Pair("engines", engineL, engineR) + ", " + Pair("wings", wingL, wingR);
    }

    /// <summary>"1918 psi" for one bottle, "left 953, right 956 psi" for two; the vendor's full-bottle pressure for the
    /// outside temperature follows when the table is known ("full is 1850 at 81 degrees").</summary>
    public static string? Oxygen(double leftPsi, double rightPsi, bool twoBottles, double? fullPsi, double tempF)
    {
        if (!Read(leftPsi) || (twoBottles && !Read(rightPsi))) return null;
        string text = twoBottles
            ? FormattableString.Invariant($"left {Math.Round(leftPsi):0}, right {Math.Round(rightPsi):0} psi")
            : FormattableString.Invariant($"{Math.Round(leftPsi):0} psi");
        if (fullPsi is { } full && Read(tempF))
            text += FormattableString.Invariant($"; full is {Math.Round(full):0} at {Math.Round(tempF):0} degrees Fahrenheit");
        return text;
    }

    /// <summary>"302 cubic inches".</summary>
    public static string? HydraulicQuantity(double cubicInches)
        => Read(cubicInches) ? FormattableString.Invariant($"{Math.Round(cubicInches):0} cubic inches") : null;
}
