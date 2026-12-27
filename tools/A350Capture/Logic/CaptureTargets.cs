using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>One thing to capture: a display unit (<see cref="Unit"/> set) or a gauge that is no unit.</summary>
/// <param name="Name">Its part of a file name ("unit_center_upper", "rmp1", "hud_cpt").</param>
/// <param name="Label">What the tool calls it.</param>
/// <param name="Gauge">The display the component draws.</param>
/// <param name="Index">Its index; for a unit unused, as its place comes from the reading's own list of units.</param>
internal sealed record CaptureTarget(string Name, string Label, A350Unit? Unit, string Gauge, int Index);

/// <summary>What a WHAT and a SIDE on the command line ask for: a target, or the screens that would do, first choice first (a display
/// is captured with the whole unit showing it), or why neither.</summary>
internal sealed record CaptureAsk(CaptureTarget? Target, IReadOnlyList<A350Screen> Screens, string? Error);

/// <summary>Names of the things to capture and of the files they go into (pure).</summary>
internal static class CaptureTargets
{
    public const string UnitGauge = "DU_A350";

    public static readonly IReadOnlyList<CaptureTarget> Units = Enum.GetValues<A350Unit>().Select(OfUnit).ToList();

    public static readonly IReadOnlyList<CaptureTarget> Gauges = new CaptureTarget[]
    {
        new("fcu", "FCU", null, "FCU", 0),
        new("hud_cpt", "captain's HUD", null, "HUD", 0),
        new("hud_fo", "first officer's HUD", null, "HUD", 1),
        new("isis1", "ISIS 1", null, "ISIS", 1),
        new("rmp1", "RMP 1", null, "RMP", 0),
        new("rmp2", "RMP 2", null, "RMP", 1),
        new("rmp3", "RMP 3", null, "RMP", 2),
        new("bat", "BAT display", null, "BAT", 0),
        new("sfd", "standby flight display", null, "SFD", 0),
        new("snd", "standby navigation display", null, "SND", 0),
    };

    public static readonly IReadOnlyList<CaptureTarget> All = Units.Concat(Gauges).ToList();

    public static CaptureTarget OfUnit(A350Unit unit) =>
        new("unit_" + Snake(unit.ToString()), A350UnitTables.Name(unit) + " unit", unit, UnitGauge, 0);

    private static string Snake(string s) =>
        string.Concat(s.Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));

    private static string Plain(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>A side as typed: 0 the captain's, 1 the first officer's, null for a word that is neither.</summary>
    public static int? SideOf(string side) => Plain(side) switch
    {
        "cpt" or "capt" or "captain" or "left" or "1" => 0,
        "fo" or "firstofficer" or "right" or "2" => 1,
        _ => null,
    };

    public static CaptureAsk Parse(string what, string? sideWord)
    {
        static CaptureAsk No(string why) => new(null, Array.Empty<A350Screen>(), why);
        static CaptureAsk Screen(params A350Screen[] screens) => new(null, screens, null);
        static CaptureAsk One(CaptureTarget t) => new(t, Array.Empty<A350Screen>(), null);

        string plain = Plain(what);
        if (Units.FirstOrDefault(u => Plain(u.Unit.ToString()!) == plain || Plain(u.Name) == plain) is { } unit) return One(unit);
        if (what.Split('#') is [var gauge, var number]   // any gauge of the component, as it names it: "REFUEL_PANEL#0"
            && int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index))
            return One(new CaptureTarget(gauge.ToLowerInvariant() + "_" + number, what, null, gauge.ToUpperInvariant(), index));
        if (Gauges.FirstOrDefault(g => Plain(g.Name) == plain) is { } named && sideWord is null) return One(named);
        if (plain == "rmp")
            return Plain(sideWord ?? "1") is "1" or "2" or "3" && Gauges.First(g => g.Name == "rmp" + Plain(sideWord ?? "1")) is { } rmp
                ? One(rmp) : No("an RMP is 1, 2 or 3");
        if (plain == "isis") return One(Gauges.First(g => g.Name == "isis1"));

        if ((sideWord is null ? 0 : SideOf(sideWord)) is not { } side) return No($"no side \"{sideWord}\": cpt or fo");
        return plain switch
        {
            "hud" => One(Gauges.First(g => g.Gauge == "HUD" && g.Index == side)),
            "pfd" => Screen(side == 0 ? A350Screen.CaptainPfd : A350Screen.FirstOfficerPfd),
            "nd" => Screen(side == 0 ? A350Screen.CaptainNd : A350Screen.FirstOfficerNd),
            "mfd" => side == 0 ? Screen(A350Screen.CaptainMfd, A350Screen.CaptainOuterMfd) : Screen(A350Screen.FirstOfficerMfd, A350Screen.FirstOfficerOuterMfd),
            "ewd" or "wd" => Screen(A350Screen.EngineWarning),
            "sd" or "mailbox" => Screen(A350Screen.SystemDisplay),
            "ois" => No("the OIS is a web page, not a drawn display: tools/a350-ois-test says how its pages are captured"),
            _ => Gauges.FirstOrDefault(g => Plain(g.Name) == plain) is { } gaugeWithSide ? One(gaugeWithSide)
                : No($"nothing called \"{what}\": a display (PFD, ND, MFD, EWD, SD), a unit ({string.Join(", ", Units.Select(u => u.Name["unit_".Length..]))}), "
                    + $"a gauge ({string.Join(", ", Gauges.Select(g => g.Name))}), or GAUGE#INDEX"),
        };
    }

    /// <summary>A name as given, made fit for a fixture's name: lowercase letters, digits and underscores, without the "v2_" every
    /// file gets. Null when nothing is left.</summary>
    public static string? CleanName(string name)
    {
        var s = string.Concat(name.Trim().ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')).Trim('_');
        if (s.EndsWith("_json", StringComparison.Ordinal)) s = s[..^"_json".Length];
        if (s == "v2") return null;
        if (s.StartsWith("v2_", StringComparison.Ordinal)) s = s["v2_".Length..].Trim('_');
        return s.Length == 0 ? null : s;
    }

    /// <summary>The fixture's file name: "v2_" (A350NoOldVersionTests) and the cleaned name.</summary>
    public static string FileName(string cleaned) => "v2_" + cleaned + ".json";

    /// <summary>The file of one target in a set: the kind first and the prefix after it, as the fixtures are named
    /// ("v2_unit_center_upper_ground", "v2_rmp1_vhf").</summary>
    public static string FileName(CaptureTarget target, string cleanedPrefix) => FileName(target.Name + "_" + cleanedPrefix);

    /// <summary>The file of the units' own states: the tests tell it from a draw by "v2_units_".</summary>
    public static string UnitsFileName(string cleanedPrefix) => FileName("units_" + cleanedPrefix);
}
