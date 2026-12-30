using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// Parses a GSX profile .ini (under %APPDATA%\Virtuali\GSX\MSFS) into parking
/// positions. Tolerant: unknown sections/keys are ignored; malformed lines are
/// skipped, never thrown.
/// </summary>
public static class GsxProfileParser
{
    // "none" is the GSX parking-name enum 0 (real, unnamed stands — ~543 across profiles).
    private static readonly string[] ParkingCategories =
        { "gate", "parking", "none", "ramp", "stand", "dock", "cargo", "tie", "hangar", "mil" };

    public static List<GsxGate> Parse(string iniPath) => ParseLines(File.ReadAllLines(iniPath));

    public static List<GsxGate> ParseLines(IEnumerable<string> lines)
    {
        var gates = new List<GsxGate>();
        GsxGate? current = null;
        bool currentIsRecognized = false; // true = section header parsed as a gate/parking category
        // GSX 4.1.3's stop tables ([DCK-49]): number -> the section's lines. They usually follow the stands that name them.
        var tables = new Dictionary<int, Dictionary<string, string>>();
        Dictionary<string, string>? table = null;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;

            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                CommitSection(gates, current, currentIsRecognized);
                string header = line.Substring(1, line.Length - 2).Trim();
                table = null;
                if (header.StartsWith(StopTablePrefix, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(header.AsSpan(StopTablePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                {
                    tables[n] = table = new Dictionary<string, string>();
                    current = null;
                }
                else if (TryParseSectionHeader(header, out var g))
                {
                    current = g;
                    currentIsRecognized = true;
                }
                else
                {
                    // Unknown header — create a tentative gate in case is_deicearea = 1 appears
                    current = new GsxGate { RawSectionName = header };
                    currentIsRecognized = false;
                }
                continue;
            }

            if (current == null && table == null) continue;

            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string val = line.Substring(eq + 1).Trim();
            if (table != null) table[key] = val;
            else ApplyKey(current!, key, val);
        }
        CommitSection(gates, current, currentIsRecognized);
        AttachStopTables(gates, tables);
        return gates;
    }

    private const string StopTablePrefix = "stop_table_";
    private const int UnreadableTable = -1; // the stand names a table, and not by a number

    // One table for all the stands that name it; a stand that names a missing one has a stop nobody can tell ([DCK-48]).
    private static void AttachStopTables(List<GsxGate> gates, Dictionary<int, Dictionary<string, string>> sections)
    {
        var read = sections.ToDictionary(s => s.Key, s => GsxStopTable.Parse(
            s.Value.GetValueOrDefault("marks"), s.Value.GetValueOrDefault("others"), s.Value.GetValueOrDefault("unrecognised")));
        foreach (var gate in gates)
            if (gate.StopTableNumber != 0) gate.StopTable = read.GetValueOrDefault(gate.StopTableNumber, GsxStopTable.Unreadable);
    }

    // Decides whether a completed section should be added to the list.
    // Recognized gate/parking sections are always added (existing behaviour).
    // Unrecognized sections are added only when is_deicearea = 1 was seen.
    // For deice areas the display label is ALWAYS derived from uiname (preferred)
    // or a cleaned-up raw section name — regardless of what the header parse set in
    // Concourse. This ensures that headers like "[deicing -medium- - taxiway s- abeam
    // stand 177m -entry face south-]" (which match the "stand" token and would
    // otherwise produce Concourse = "STAND" for every pad) get unique, human-readable
    // labels. Normal gate/parking sections are completely unaffected.
    private static void CommitSection(List<GsxGate> gates, GsxGate? g, bool recognized)
    {
        if (g == null) return;
        if (!recognized && !g.IsDeiceArea) return;

        // Skip anonymous [none 0] placeholder sections — GSX uses these as filler entries
        // with no real identity. They are NOT deice areas and have: category "none" (or empty),
        // Number==0, empty Concourse, no Suffix, and no uiname. Multiple such placeholders
        // can appear in one profile and would otherwise collide in the gate list.
        // Conservative: only drop when ALL identity fields are absent. Any section with a
        // real concourse, non-zero number, suffix, or uiname is kept unchanged.
        if (!g.IsDeiceArea
            && (string.IsNullOrEmpty(g.Category) || g.Category == "none")
            && g.Number == 0
            && string.IsNullOrEmpty(g.Concourse)
            && string.IsNullOrEmpty(g.Suffix)
            && string.IsNullOrEmpty(g.Uiname))
        {
            return;
        }

        if (g.IsDeiceArea)
        {
            // Prefer the explicit uiname when the profile supplies one (e.g. EGLL "DeIcing-Vader South").
            // Fall back to a cleaned version of the raw section header so each pad is still unique.
            string label = !string.IsNullOrWhiteSpace(g.Uiname)
                ? g.Uiname.Trim()
                : CleanSectionName(g.RawSectionName);
            g.Concourse = label;
        }

        gates.Add(g);
    }

    // Strip surrounding brackets/dashes, collapse interior runs of dashes/spaces.
    // e.g. "deicing -medium- - taxiway s- abeam stand 177m -entry face south-"
    //   -> "deicing medium taxiway s abeam stand 177m entry face south"
    private static string CleanSectionName(string raw)
    {
        // Replace runs of dashes (with optional surrounding spaces) with a single space.
        string s = System.Text.RegularExpressions.Regex.Replace(raw, @"\s*-+\s*", " ");
        // Collapse multiple spaces.
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s{2,}", " ");
        return s.Trim();
    }

    // Handles every real-world shape seen across profiles (verified vs OMDB/EGLL/EIDW):
    //   "gate c 18"      -> concourse C, number 18
    //   "gate c 18 l"    -> concourse C, number 18, suffix L  (separate suffix token)
    //   "gate 218l"      -> concourse "", number 218, suffix L  (suffix attached to number)
    //   "gate 209"       -> concourse "" (pure-numeric gate, e.g. EGLL)
    //   "gate t 1a"      -> concourse T, number 1, suffix A  (terminal stand, non-L/R suffix)
    //   "parking 120c"   -> concourse P, number 120, suffix C
    //   "w parking 4"    -> concourse W (direction prefix before the category), number 4
    private static bool TryParseSectionHeader(string header, out GsxGate gate)
    {
        gate = new GsxGate { RawSectionName = header };
        var tokens = header.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return false;

        // The category token (gate/parking/...) may be preceded by a direction prefix
        // (e.g. "w parking 4", "ne parking 7"), so scan for it rather than assuming index 0.
        int catIdx = -1;
        for (int i = 0; i < tokens.Length; i++)
            if (Array.IndexOf(ParkingCategories, tokens[i].ToLowerInvariant()) >= 0) { catIdx = i; break; }
        if (catIdx < 0) return false;

        string category = tokens[catIdx].ToLowerInvariant();
        string directionPrefix = string.Join(" ", tokens.Take(catIdx)).ToUpperInvariant(); // "" or "W"/"NE"

        var concourse = new System.Text.StringBuilder();
        int number = 0; bool numberSet = false; string suffix = "";

        for (int i = catIdx + 1; i < tokens.Length; i++)
        {
            string t = tokens[i];
            if (!numberSet)
            {
                // number, optionally with a trailing alpha suffix glued on: "218l", "1a", "120c"
                var m = Regex.Match(t, "^(\\d+)([A-Za-z]*)$");
                if (m.Success)
                {
                    number = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    numberSet = true;
                    if (m.Groups[2].Value.Length > 0) suffix = m.Groups[2].Value.ToUpperInvariant();
                }
                else if (IsAllLetters(t)) // concourse letter(s) before the number: "c", "t", "l"
                {
                    if (concourse.Length > 0) concourse.Append(' ');
                    concourse.Append(t.ToUpperInvariant());
                }
                // else: unrecognized token, ignore
            }
            else if (suffix.Length == 0 && IsAllLetters(t)) // standalone suffix after the number: "gate 537 l"
            {
                suffix = t.ToUpperInvariant();
            }
        }

        // Fallback: if no number was found yet, scan tokens for one that begins with digits
        // followed by an underscore — e.g. "15_mars_c15" in "[gate c 15_mars_c15]" (EDDF MARS gates).
        // Only fires when numberSet is still false; already-parsed headers are unaffected.
        if (!numberSet)
        {
            for (int i = catIdx + 1; i < tokens.Length; i++)
            {
                var mFallback = Regex.Match(tokens[i], "^(\\d+)_");
                if (mFallback.Success)
                {
                    number = int.Parse(mFallback.Groups[1].Value, CultureInfo.InvariantCulture);
                    numberSet = true;
                    break;
                }
            }
        }

        if (concourse.Length > 0)                          gate.Concourse = concourse.ToString();
        else if (directionPrefix.Length > 0)               gate.Concourse = directionPrefix;   // "W", "NE"
        else if (category == "parking")                    gate.Concourse = "P";
        else if (category == "gate" || category == "none") gate.Concourse = "";                // -> "Spot N - …"
        else                                               gate.Concourse = category.ToUpperInvariant();

        // GSX's own name for the group, as a .py profile's "parkings" lists it.
        string letters = concourse.Replace(" ", "").ToString();
        gate.ParkingGroup = category switch
        {
            "gate" => letters.Length > 0 ? "GATE_" + letters : "GATE",
            "none" => "0",
            _ when directionPrefix.Length > 0 => directionPrefix.Replace(' ', '_') + "_" + category.ToUpperInvariant(),
            _ => category.ToUpperInvariant(),
        };
        gate.Category = category;
        gate.Number = number;
        gate.Suffix = suffix;
        // Never emit an empty identity (no number AND no concourse).
        return numberSet || gate.Concourse.Length > 0;
    }

    private static bool IsAllLetters(string s)
    {
        if (s.Length == 0) return false;
        foreach (char c in s) if (!char.IsLetter(c)) return false;
        return true;
    }

    private static void ApplyKey(GsxGate g, string key, string val)
    {
        switch (key)
        {
            case "this_parking_pos":
                if (TryParseTriple(val, out double la, out double lo, out double hd))
                { g.Latitude = la; g.Longitude = lo; g.Heading = NormalizeHeading(hd); g.HasParkingPos = true; }
                break;
            case "parkingsystem_stopposition":
                if (TryParseTriple(val, out double sla, out double slo, out double shd))
                { g.StopLatitude = sla; g.StopLongitude = slo; g.StopHeading = NormalizeHeading(shd); }
                break;
            case "stoptable":
                g.StopTableNumber = val.Length == 0 || val.Equals("none", StringComparison.OrdinalIgnoreCase) ? 0
                    : int.TryParse(val, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int table) ? Math.Max(table, 0)
                    : UnreadableTable;
                break;
            case "hasjetway":
                g.HasJetway = val.Trim() == "1";
                break;
            case "ignorepreferredexit":
                g.IgnorePreferredExit = val.Trim() == "1";
                break;
            case "type":
                if (int.TryParse(val.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int t))
                    g.GsxType = t;
                break;
            case "maxwingspan":
                if (double.TryParse(val.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double mw))
                    g.MaxWingspanMeters = mw;
                break;
            case "parkingsystem":
                g.VdgsType = val.Trim();
                break;
            case "airlinecodes":
                g.AirlineCodes = val.Trim();
                break;
            case "gatedistancethreshold":
                if (double.TryParse(val.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double gdt)
                    && gdt > 0)
                    g.GateDistanceThreshold = gdt;
                break;
            case "rectlength":
                if (double.TryParse(val.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double rl)) g.RectLength = rl;
                break;
            case "rectwidth":
                if (double.TryParse(val.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double rw)) g.RectWidth = rw;
                break;
            case "is_deicearea":
                if (val.Trim() == "1") g.IsDeiceArea = true;
                break;
            case "uiname":
                // Always capture uiname so CommitSection can use it for deice-area display labels
                // regardless of whether the section header was parsed as a gate/parking category.
                // For normal gate/parking sections Category != "" and Concourse is already set from
                // the header — we don't overwrite Concourse here; CommitSection reads g.Uiname only
                // for deice areas where the override is safe and intentional.
                g.Uiname = val.Trim();
                // Legacy: also set Concourse for unrecognised-header sections (Category == "") so
                // existing code paths (non-deice sections that happen to have a uiname) still work.
                if (string.IsNullOrEmpty(g.Category))
                    g.Concourse = val.Trim();
                break;
        }
    }

    private static bool TryParseTriple(string val, out double a, out double b, out double c)
    {
        a = b = c = 0;
        var parts = val.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        // Non-short-circuit `&` on purpose: attempt BOTH parses so `b` is populated even
        // when `a` fails (out params are pre-zeroed above, so `&&` would also compile —
        // this is about always running both side effects, not definite assignment).
        bool ok = double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a)
                & double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b);
        if (parts.Length >= 3)
            double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out c);
        return ok;
    }

    /// <summary>
    /// Folds a heading into 0-360. GSX publishes SIGNED headings — 37 of 68 live ENGM
    /// parkings and 122 of 231 in the committed KJFK capture are negative — and a pilot
    /// cannot reconcile "heading -90" with a heading indicator, so every GSX heading is
    /// normalized on the way in regardless of which transport carried it.
    /// <para>
    /// <b>Internal, and shared on purpose.</b> <c>GsxRemoteParkingReader</c> (the Remote API
    /// transport) calls this same helper rather than carrying a second copy of the maths:
    /// the same GSX data must not read differently depending on how it arrived.
    /// </para>
    /// <para>
    /// <see cref="double.NaN"/> passes through UNCHANGED (<c>NaN % 360</c> is NaN and
    /// <c>NaN &lt; 0</c> is false). That is load-bearing, not incidental —
    /// <c>GsxRemoteParkingReader</c> uses NaN as its "GSX published no heading" sentinel and
    /// <c>HasUsableHeading</c> tests for it; normalizing NaN into a real bearing would point
    /// docking due north at a stand nobody has a heading for.
    /// </para>
    /// </summary>
    internal static double NormalizeHeading(double h)
    {
        h %= 360.0;
        if (h < 0) h += 360.0;
        return h;
    }
}
