using static MSFSBlindAssist.Aircraft.A220.A220Afdx;
using static MSFSBlindAssist.Aircraft.A220.A220DisplayParsing;

namespace MSFSBlindAssist.Aircraft.A220;

/// <summary>
/// The A220's FMA composed from the aircraft's own autoflight store ("A22X.Autoflight
/// Data"), the way its PFD composes it (src/avionics/instruments-msfs/PFD/FMA/index.tsx).
///
/// WHY NOT THE SCREEN: the PFD draws one annunciation as several text nodes ("V" then
/// "PATH", "APPR" then "LOC1", the mode then "CAP"), so a screen read gives pieces and
/// can catch a half-drawn strip. The store is what those nodes are drawn FROM, so a
/// token built here is the whole annunciation ("VPATH", "APPR LOC1", "ALTS CAP") with
/// its armed/active state known rather than inferred from a colour.
///
/// Token colours keep the screen's own meaning so one diff serves both sources:
/// green = active, white = armed, amber = the aircraft's own caution colour (LIM on the
/// autothrottle, an armed vertical mode while VPATH is invalid, VNAV while VNAV is invalid).
/// Pure; pinned by A220FmaTests.
/// </summary>
internal static class A220Fma
{
    /// <summary>Approach status annunciator (PFD/ADI/Approach.tsx).</summary>
    internal static readonly string[] ApproachStatus = { "APPR 1", "APPR 2", "LAND 2", "LAND 3" };

    internal static string? ApproachStatusName(int? status)
        => status is >= 0 && status < ApproachStatus.Length ? ApproachStatus[status.Value] : null;

    /// <summary>The FMA left to right: autothrottle, lateral, vertical, approach status.</summary>
    internal static List<DisplayToken> Tokens(AutoflightBlock af)
    {
        var t = new List<DisplayToken>();

        // Autothrottle: the active mode, and the armed one only when it differs.
        if (AutothrottleModeName(af.at_mode) is { } at)
            t.Add(new DisplayToken(at, af.at_mode == 6 ? "amber" : "green"));
        if (af.at_mode_armed != null && af.at_mode_armed != af.at_mode && AutothrottleModeName(af.at_mode_armed) is { } atArm)
            t.Add(new DisplayToken(atArm, "white"));

        // Lateral: "APPR" is its own flag beside the mode, active and armed alike.
        if (LateralModeName(af.lateral) is { } lat)
            t.Add(new DisplayToken(af.lateral_appr == true ? "APPR " + lat : lat, "green"));
        else if (af.lateral_appr == true)
            t.Add(new DisplayToken("APPR", "green"));
        if (LateralModeName(af.lateral_arm) is { } latArm)
            t.Add(new DisplayToken(af.lateral_arm_appr == true ? "APPR " + latArm : latArm, "white"));
        else if (af.lateral_arm_appr == true)
            t.Add(new DisplayToken("APPR", "white"));
        if (af.dead_reckoning == true) t.Add(new DisplayToken("DR", "white"));

        // Vertical: the V prefix is VNAV owning the mode; CAP is the capture flag.
        if (VerticalModeName(af.vertical) is { } vert)
            t.Add(new DisplayToken((af.vertical_vnav == true ? "V" : "") + vert + (af.vertical_capture == true ? " CAP" : ""), "green"));
        if (VerticalModeName(af.vertical_arm_hold) is { } hold)
            t.Add(new DisplayToken((af.vertical_arm_hold_vnav == true ? "V" : "") + hold, "white"));
        if (VerticalModeName(af.vertical_arm_vert) is { } armVert)
            t.Add(new DisplayToken((af.vertical_arm_vert_vnav == true ? "V" : "") + armVert, af.vpath_invalid == true ? "amber" : "white"));
        if (af.vnav_invalid == true) t.Add(new DisplayToken("VNAV", "amber"));
        if (VerticalModeName(af.vertical_arm_appr) is { } armAppr)
            t.Add(new DisplayToken((af.vertical_arm_appr_vnav == true ? "V" : "") + armAppr, "white"));

        if (ApproachStatusName(af.approach_status) is { } asa) t.Add(new DisplayToken(asa, "green"));
        return t;
    }

    /// <summary>
    /// The downgrade the PFD flashes when the approach status drops (Approach.tsx, same
    /// rule): only at or above 50 ft radio height, and named for the status lost. Null
    /// when nothing is flashed — below 50 ft the status falls away on every landing.
    /// </summary>
    internal static string? Degradation(int? previous, int? current, double? radioHeightFt)
    {
        if (radioHeightFt is not { } ra || ra < 50 || previous is not { } prev) return null;
        bool below(int level) => current == null || current < level;
        return prev switch
        {
            3 when below(3) => "NO LAND 3",
            2 when below(2) => "NO AUTOLAND",
            1 when below(1) => "NO APPR 2",
            0 when current == null => "NO APPR 1",
            _ => null
        };
    }

    /// <summary>One row per FMA column for the PFD window: what is active, then what is armed.</summary>
    internal static List<string> Rows(AutoflightBlock af)
    {
        var rows = new List<string>();
        static string Join(IEnumerable<string> parts) => string.Join(", ", parts.Where(p => p.Length > 0));

        string at = AutothrottleModeName(af.at_mode) ?? "";
        string atArm = af.at_mode_armed != null && af.at_mode_armed != af.at_mode ? AutothrottleModeName(af.at_mode_armed) ?? "" : "";
        rows.Add("Autothrottle: " + (at.Length + atArm.Length == 0
            ? (af.at_master == true ? "on, no mode" : "off")
            : Join(new[] { at + (af.at_mode == 6 ? " (amber)" : ""), atArm.Length > 0 ? atArm + " armed" : "" })));

        string lat = LateralModeName(af.lateral) is { } l ? (af.lateral_appr == true ? "APPR " + l : l) : "";
        string latArm = LateralModeName(af.lateral_arm) is { } la ? (af.lateral_arm_appr == true ? "APPR " + la : la)
            : af.lateral_arm_appr == true ? "APPR" : "";
        rows.Add("Lateral: " + (lat.Length + latArm.Length == 0 ? "no mode"
            : Join(new[] { lat, latArm.Length > 0 ? latArm + " armed" : "", af.dead_reckoning == true ? "dead reckoning" : "" })));

        string vert = VerticalModeName(af.vertical) is { } v
            ? (af.vertical_vnav == true ? "V" : "") + v + (af.vertical_capture == true ? " CAP" : "") : "";
        var armed = new List<string>();
        if (VerticalModeName(af.vertical_arm_hold) is { } h) armed.Add((af.vertical_arm_hold_vnav == true ? "V" : "") + h + " armed");
        if (VerticalModeName(af.vertical_arm_vert) is { } av)
            armed.Add((af.vertical_arm_vert_vnav == true ? "V" : "") + av + (af.vpath_invalid == true ? " armed, path invalid (amber)" : " armed"));
        if (VerticalModeName(af.vertical_arm_appr) is { } aa) armed.Add((af.vertical_arm_appr_vnav == true ? "V" : "") + aa + " armed");
        if (af.vnav_invalid == true) armed.Add("VNAV invalid (amber)");
        rows.Add("Vertical: " + (vert.Length == 0 && armed.Count == 0 ? "no mode" : Join(new[] { vert }.Concat(armed))));

        rows.Add("Autopilot: " + (af.ap_master == true ? "engaged" : "off")
            + (af.l_fd == true || af.r_fd == true ? ", flight director on" : ", flight director off"));
        rows.Add("Approach status: " + (ApproachStatusName(af.approach_status) ?? "none"));

        // What VNAV is steering to: the magenta targets the PFD shows beside the tapes.
        var vnav = new List<string>();
        if (af.vnav_target_alt_ft is { } alt) vnav.Add($"altitude {alt:0} feet");
        if (af.vnav_target_vs_fpm is { } vs) vnav.Add($"vertical speed {vs:0} feet per minute");
        if (af.vnav_target_spd_in_mach == true && af.vnav_target_spd_mach is { } m) vnav.Add(FormattableString.Invariant($"speed Mach {m:0.00}"));
        else if (af.vnav_target_spd_ias is { } ias) vnav.Add($"speed {ias:0} knots");
        if (vnav.Count > 0) rows.Add("VNAV target: " + string.Join(", ", vnav));
        return rows;
    }
}
