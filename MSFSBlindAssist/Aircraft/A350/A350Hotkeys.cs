using System.Globalization;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The A350's own hotkeys, the A380's set (FBW_A380_Hotkeys.txt): what each press drives and what each read-out says.
/// A press drives the same FCU row the panel offers, so a hotkey acts exactly as that row; a read-out says what the
/// cockpit shows in the words the A350's typed entries use ("FCU altitude 40000, managed"). Pure; numbers invariant
/// ([VAR-5]).
/// </summary>
public static class A350Hotkeys
{
    /// <summary>The display keys and the window each opens (plan 26, the Fenix's and the PMDG 737's keys): a live window of the
    /// display with the controls that change it, in place of a one-shot read.</summary>
    public static readonly IReadOnlyDictionary<HotkeyAction, string> DisplayWindows = new Dictionary<HotkeyAction, string>
    {
        [HotkeyAction.ReadDisplayPFD] = "PFD",
        [HotkeyAction.ReadDisplayND] = "ND",
        [HotkeyAction.ReadDisplayUpperECAM] = "E/WD",
        [HotkeyAction.ReadDisplayLowerECAM] = "SD",
        [HotkeyAction.ReadDisplayISIS] = "ISIS",
        // The owner's key for the SND (2026-11-13): the ND is Alt+N, the standby navigation display beside it.
        [HotkeyAction.ShowStandbyNavDisplay] = "SND",
    };

    /// <summary>The panel row each press hotkey drives: the AP, A/THR, LOC and APPR pushbuttons (input Shift+A, Ctrl+O,
    /// Ctrl+J, Ctrl+L, Shift+P) and the four FCU knobs pushed or pulled (input Shift+1 to 4, Ctrl+1 to 4).</summary>
    public static readonly IReadOnlyDictionary<HotkeyAction, string> PressRows = new Dictionary<HotkeyAction, string>
    {
        [HotkeyAction.ToggleAutopilot1] = "A350_FCU_AP_1",
        [HotkeyAction.ToggleAutopilot2] = "A350_FCU_AP_2",
        [HotkeyAction.ToggleAutothrust] = "A350_FCU_ATHR",
        [HotkeyAction.ToggleLocalizer] = "A350_FCU_LOC",
        [HotkeyAction.ToggleApproachMode] = "A350_FCU_APPR",
        [HotkeyAction.FCUHeadingPush] = "A350_FCU_HDG_KNOB_PUSH",
        [HotkeyAction.FCUHeadingPull] = "A350_FCU_HDG_KNOB_PULL",
        [HotkeyAction.FCUAltitudePush] = "A350_FCU_ALT_KNOB_PUSH",
        [HotkeyAction.FCUAltitudePull] = "A350_FCU_ALT_KNOB_PULL",
        [HotkeyAction.FCUSpeedPush] = "A350_FCU_SPD_KNOB_PUSH",
        [HotkeyAction.FCUSpeedPull] = "A350_FCU_SPD_KNOB_PULL",
        [HotkeyAction.FCUVSPush] = "A350_FCU_VS_KNOB_PUSH",
        [HotkeyAction.FCUVSPull] = "A350_FCU_VS_KNOB_PULL",
    };

    /// <summary>The press hotkeys that say the button's state after the press (AP 1, AP 2, A/THR, LOC, APPR), as the A380 and the FBW
    /// A320 read a button back. The knob hotkeys are not here: their word is the FMA-style mode call-out ("Speed Mode: Managed").</summary>
    internal static readonly IReadOnlySet<HotkeyAction> ReadBackActions = new HashSet<HotkeyAction>
    {
        HotkeyAction.ToggleAutopilot1, HotkeyAction.ToggleAutopilot2, HotkeyAction.ToggleAutothrust,
        HotkeyAction.ToggleLocalizer, HotkeyAction.ToggleApproachMode,
    };

    /// <summary>Another aircraft's window key the A350 has a page for: its MFD window opens on that page, pressed with the
    /// KCCU's own page key (parity, 2026-10-29): the NAV radios (input Ctrl+N, the PMDG 737's and the iFly's window) on
    /// RAD NAV, the checklists (output Ctrl+Shift+C, the A380's live ECL) on C/L MENU. Input Ctrl+Shift+D, the A32NX's DCDU,
    /// is no page: it opens the mailbox window, where the A350 shows the messages a DCDU would.</summary>
    public static readonly IReadOnlyDictionary<HotkeyAction, string> MfdPages = new Dictionary<HotkeyAction, string>
    {
        [HotkeyAction.SetNavRadios] = "RADNAV",
        [HotkeyAction.ShowChecklistECL] = "CL_MENU",
    };

    /// <summary>The A350's own characteristic speeds the read-outs say (Shift+4 VLS, Shift+6 VFE next; live in a clean climb: VLS 166,
    /// VFE 255, VMAX 340), streamed for them. The alpha speeds (Shift+5) have no variable on 2.0.0: they are the PFD's
    /// (<see cref="AlphaSpeeds"/>).</summary>
    public const string Vls = "INI_VLS_SPEED", VfeNext = "INI_VFE_SPEED", Vmax = "INI_VMAX_SPEED";

    public static readonly IReadOnlyList<string> ReadoutVars = new[]
    {
        Vls, VfeNext, Vmax, A350RouteDistances.DestinationVar, A350RouteDistances.TopOfDescentVar,
    };

    /// <summary>Shift+5: the alpha protection and alpha max speeds as the PFD's speed scale shows them (the top of its amber-and-black
    /// band and of its red band, <see cref="Display.A350Pfd.AlphaSpeeds"/>), in whole knots. 2.0.0 keeps no variable for them.
    /// An unread speed, or one of 1 kt or less, is never said as a speed: "Alpha
    /// protection not available", the alpha max beside it only where it is read.</summary>
    public static string AlphaSpeeds(double? protection, double? max)
    {
        static string Knots(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " knots";
        bool protectionRead = protection > 1, maxRead = max > 1;
        string said = protectionRead ? "Alpha protection speed " + Knots(protection!.Value) : "Alpha protection not available";
        return maxRead ? said + ", alpha max " + Knots(max!.Value)
            : protectionRead ? said + ", alpha max not available" : said;
    }

    /// <summary>An FCU window's line (<see cref="A350FcuWindows"/>) as the Shift+S, H, A and V read-outs say it. A speed, heading or
    /// altitude window showing its value with no managed dot is selected, and says so, as the FlyByWire A320 and A380 and the Fenix
    /// read-outs and the A350's own dial call-outs and typed entries do (the owner, 2026-11-21: a selected window read only its
    /// value); managed ("FCU speed managed", never the dashes: the owner, 2026-11-25), dashes and a preset stay as shown. The V/S
    /// window, managed or a value, is said as the typed entry says it.</summary>
    public static string FcuReadout(string window, string shown) => Readout(window,
        window is "Speed window" or "Heading window" or "Altitude window" && IsSelected(shown) ? shown + ", selected" : shown);

    private static bool IsSelected(string shown) =>
        shown is not ("Dashes" or "Managed") && !shown.EndsWith(", managed", StringComparison.Ordinal)
        && !shown.EndsWith(", preset", StringComparison.Ordinal);

    private static string Readout(string window, string shown) => window switch
    {
        "Speed window" => "FCU speed " + LowerFirst(shown),
        "Heading window" => shown.StartsWith("Heading ", StringComparison.Ordinal) || shown.StartsWith("Track ", StringComparison.Ordinal)
            ? "FCU " + LowerFirst(shown) : "FCU heading " + LowerFirst(shown),
        "Altitude window" => "FCU altitude " + LowerFirst(shown),
        "V/S window" => shown.StartsWith("FPA ", StringComparison.Ordinal) ? "FCU flight path angle " + shown[4..]
            : shown.StartsWith("V/S ", StringComparison.Ordinal) ? "FCU vertical speed " + shown[4..]
            : "FCU vertical speed " + LowerFirst(shown),
        _ => shown,
    };

    /// <summary>The captain's altimeter as the A380's B read-out says it: standard while the baro knob is pushed
    /// (<c>XMLVAR_Baro1_Mode</c> 3), else the setting in both units, its hectopascals as the PFD draws them.</summary>
    public static string Altimeter(double mode, double millibars) =>
        Math.Abs(mode - 3) < 0.5
            ? "Altimeter standard"
            : "Altimeter: " + A350FcuWindows.Hectopascals(millibars) + ", "
              + (millibars / AltimeterPhrase.HpaPerInHg).ToString("0.00", CultureInfo.InvariantCulture);

    private static readonly string[] FlapDetents = { "Up", "1", "2", "3", "Full" };

    /// <summary>The flaps handle (the A350_FLAPS row, 0 up to 4 full) in the A380's words: "Flaps Up", "Flaps 2".</summary>
    public static string Flaps(double handle)
    {
        int i = (int)Math.Round(handle);
        return "Flaps " + (i >= 0 && i < FlapDetents.Length ? FlapDetents[i] : handle.ToString("0", CultureInfo.InvariantCulture));
    }

    /// <summary>The gear lever (the A350_LDG_LEVER row: 0 up, 1 down).</summary>
    public static string Gear(double lever) => lever >= 0.5 ? "Gear down" : "Gear up";

    /// <summary>A characteristic speed the A350 publishes (INI_VLS_SPEED and its kin), in whole knots; 0 means the aircraft
    /// computes none now.</summary>
    public static string Speed(string name, double knots) =>
        knots > 1 ? name + " " + Math.Round(knots).ToString("0", CultureInfo.InvariantCulture) + " knots" : name + " not shown";

    /// <summary>Green dot, S or F (Shift+1 to 3) as the captain's speed tape shows its symbol: its value, or above or below the scale;
    /// where the tape draws none (on the ground), the A350's own variable as the MFD's PERF page shows it, whole knots cut, not rounded
    /// (live 2026-11-02: 173.6 on the page as 173); "not shown" only when neither has one (the owner's answer to question 15).</summary>
    public static string TapeSpeed(string name, (double Knots, int OffScale)? shown, double? variable) =>
        shown is { } s
            ? s.OffScale != 0 ? $"{name} {(s.OffScale > 0 ? "above" : "below")} the speed scale"
                : $"{name} {s.Knots.ToString("0", CultureInfo.InvariantCulture)} knots"
            : variable is double v && v > 1
                ? $"{name} {Math.Floor(v).ToString("0", CultureInfo.InvariantCulture)} knots"
                : name + " not shown";

    /// <summary>The gross weight and its CG as the SD's permanent data line shows them ("Gross weight: 199400 KG, green",
    /// "Gross weight CG: 30.1 %, green", in the aircraft's unit), spoken in the asked unit, as the A380's W and Shift+W.</summary>
    public static string GrossWeight(IEnumerable<string> permanentData, bool pounds)
    {
        var lines = permanentData.ToList();
        var gw = Figure(lines, "Gross weight");
        if (gw is not (double value, string unit) || value <= 0) return "Gross weight not available";
        double kg = unit == "LBS" ? value / PoundsPerKilogram : value;
        string weight = pounds
            ? Math.Round(kg * PoundsPerKilogram / 100) * 100 is var lb ? lb.ToString("0", CultureInfo.InvariantCulture) + " pounds" : ""
            : Math.Round(kg / 100) * 100 is var k ? k.ToString("0", CultureInfo.InvariantCulture) + " kilograms" : "";
        string cg = Figure(lines, "Gross weight CG") is (double c, _) && c > 5 && c < 60
            ? ", center of gravity " + c.ToString("0.0", CultureInfo.InvariantCulture) + " percent MAC" : "";
        return "Gross weight " + weight + cg;
    }

    internal const double PoundsPerKilogram = 2.204625;

    /// <summary>A permanent data figure ("Label: 199400 KG, green") as its number and unit, or null when it shows dashes.</summary>
    private static (double Value, string Unit)? Figure(List<string> lines, string label)
    {
        var line = lines.FirstOrDefault(l => l.StartsWith(label + ": ", StringComparison.Ordinal));
        if (line == null) return null;
        var parts = line[(label.Length + 2)..].Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 1 && MSFSBlindAssist.Utils.NumberParsing.TryParseExternal(parts[0], out var v)
            ? (v, parts.Length >= 2 ? parts[1] : "") : null;
    }

    /// <summary>The landing system as the PFD shows it, for Output N: it is the FMS's NAV 3, which the generic read-out leaves out.</summary>
    public static string LandingSystem(IEnumerable<string> pfdLines)
    {
        var lines = pfdLines.Where(l => l.StartsWith("LS: ", StringComparison.Ordinal) || l.StartsWith("LS course: ", StringComparison.Ordinal)
            || Display.A350PfdDeviation.IsLocalizer(l) || Display.A350PfdDeviation.IsGlideslope(l)).ToList();
        return lines.Count == 0 ? "LS not shown" : string.Join(". ", lines.Select(Plain));
    }

    private static readonly HashSet<string> ColourWords = new(StringComparer.Ordinal)
        { "green", "amber", "cyan", "magenta", "white", "red", "yellow", "grey", "black" };

    /// <summary>A display part as a hotkey says it (the owner, plan 28): a trailing ", &lt;color&gt;" goes, unless the color is amber
    /// or red, which a pilot is told. The text is the display's own, never parsed.</summary>
    internal static string Plain(string part)
    {
        int i = part.LastIndexOf(", ", StringComparison.Ordinal);
        if (i < 0) return part;
        string colour = part[(i + 2)..];
        return ColourWords.Contains(colour) && colour is not ("amber" or "red") ? part[..i] : part;
    }

    /// <summary>Ctrl+W: the ND reader's line ("To waypoint: 53N030W, white; track 102°, green; 283 NM, green; ETA 14:47, green") in
    /// the Fenix's form with the ND's items ("53N030W, 102 degrees, 283 nautical miles, 14:47"); a part the ND does not draw is
    /// left out, an amber or red one keeps its color, and then the parts are joined by "; " ("RIKAL; 102 degrees, amber; 80
    /// nautical miles, red"). Digits are the display's text, never reformatted.</summary>
    internal static string ToWaypoint(string ndLine) => ToWaypointWords(ndLine, withTrack: true);

    /// <summary>The next waypoint call-out (the owner, 2026-11-25): "Next waypoint {name}, {distance} nautical miles, {ETA}", Ctrl+W's
    /// words for the same box with the track left out ("Next waypoint NOLRU" when the ND draws only the name).</summary>
    internal static string NextWaypoint(string ndLine) => "Next waypoint " + ToWaypointWords(ndLine, withTrack: false);

    private static string ToWaypointWords(string ndLine, bool withTrack)
    {
        const string prefix = "To waypoint: ";
        string body = ndLine.StartsWith(prefix, StringComparison.Ordinal) ? ndLine[prefix.Length..] : ndLine;
        var spoken = new List<string>();
        bool kept = false;
        foreach (var raw in body.Split("; ", StringSplitOptions.RemoveEmptyEntries))
        {
            string part = Plain(raw), colour = "";
            int i = part.LastIndexOf(", ", StringComparison.Ordinal);
            if (i >= 0 && ColourWords.Contains(part[(i + 2)..])) { colour = part[i..]; part = part[..i]; }
            if (!withTrack && spoken.Count > 0 && part.StartsWith("track ", StringComparison.Ordinal)) continue;
            if (part.StartsWith("track ", StringComparison.Ordinal) && part.EndsWith('°')) part = part[6..^1] + " degrees";
            else if (part.EndsWith(" NM", StringComparison.Ordinal)) part = part[..^3] + " nautical miles";
            else if (part.StartsWith("ETA ", StringComparison.Ordinal)) part = part[4..];
            spoken.Add(part + colour);
            kept |= colour.Length > 0;
        }
        // A part that kept a color is joined by "; " so the color word stays with its own part (final review M8, as R8 for Ctrl+0).
        return string.Join(kept ? "; " : ", ", spoken);
    }

    /// <summary>Ctrl+0: the PFD's line "FMA approach: LAND3; DUAL, white" as "Approach capability LAND3 DUAL"; a part drawn amber or
    /// red keeps its color.</summary>
    internal static string ApproachCapability(string fmaApproachLine)
    {
        const string prefix = "FMA approach:";
        string body = fmaApproachLine.StartsWith(prefix, StringComparison.Ordinal) ? fmaApproachLine[prefix.Length..] : fmaApproachLine;
        var parts = body.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Plain).ToList();
        // A part that kept a color is joined by "; " so the color word stays with its own part.
        bool coloured = parts.Any(p => p.EndsWith(", amber", StringComparison.Ordinal) || p.EndsWith(", red", StringComparison.Ordinal));
        return ("Approach capability " + string.Join(coloured ? "; " : " ", parts)).TrimEnd();
    }

    /// <summary>Output N: the FMS tunes VOR 1 on the stock NAV 1 and VOR 2 on NAV 2 (live 2026-10-30), with the landing system beside them.</summary>
    public static string NavRadios(SimConnect.SimConnectManager.NavRadioData? radios, string landingSystem)
    {
        if (radios is not { } d)
            return "NAV radio data unavailable. " + landingSystem;
        string vor1 = Services.NavRadioFormat.Single("VOR 1", d.Nav1Freq, d.Nav1HasNav, d.Nav1HasLocalizer, d.Nav1HasGlideSlope, d.Nav1HasDME, d.Nav1DME, d.Nav1Localizer, d.Nav1GlideSlope, d.Nav1Ident, d.Nav1Name);
        string vor2 = Services.NavRadioFormat.Single("VOR 2", d.Nav2Freq, d.Nav2HasNav, d.Nav2HasLocalizer, d.Nav2HasGlideSlope, d.Nav2HasDME, d.Nav2DME, d.Nav2Localizer, d.Nav2GlideSlope, d.Nav2Ident, d.Nav2Name);
        return $"{vor1}. {vor2}. {landingSystem}";
    }

    /// <summary>The X key: the stock transponder code (<paramref name="bcd"/>, BCO16), the squawk call-out's own source
    /// (<see cref="A350RadioCallouts.Squawk"/>; the owner, 2026-12-20), then the mode an RMP shows beside its squawk ("SQUAWK : 2000 -
    /// STBY, white") while that line is up. The code is never taken from the line: an RMP gives it to a message ("VHF1 RECEPTION NOT
    /// SELECTED"), and X said "Squawk not shown" for a whole flight.</summary>
    public static string Squawk(int bcd, IEnumerable<string>? rmpLines)
    {
        string code = A350RadioCallouts.Squawk(bcd);
        var line = rmpLines?.FirstOrDefault(l => l.StartsWith("SQUAWK", StringComparison.Ordinal));
        if (line == null) return code;
        string shown = line[(line.IndexOf(':') + 1)..];
        int colour = shown.LastIndexOf(", ", StringComparison.Ordinal);
        if (colour > 0) shown = shown[..colour];
        var parts = shown.Split('-', 2, StringSplitOptions.TrimEntries);
        string mode = parts.Length > 1 ? parts[1] switch { "STBY" => "standby", var m => m.ToLowerInvariant() } : "";
        return code + (mode.Length > 0 ? ", " + mode : "");
    }

    private static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
