using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Services;

/// <summary>
/// Pure text builders for the ActiveSky readouts. Everything here is a static
/// function of its inputs — no I/O, no settings reads — so the whole class is
/// directly characterization-tested in CI (ActiveSkyFormattingTests).
/// </summary>
public static class ActiveSkyFormatting
{
    /// <summary>All builder output is invariant-formatted — pinned tests and screen-reader
    /// wording must not change with the OS locale (matches FeetWord/BuildLocationPhrase).</summary>
    private static string Inv(FormattableString f) => FormattableString.Invariant(f);
    /// <summary>
    /// Parses the /GetMode body, e.g. "Live Real time mode (Active) (2026/7/10 1935z)"
    /// → ("Live Real time mode", "2026/7/10 1935z"). Unknown strings pass through
    /// verbatim as the mode name (never crash, never hide); empty → "unknown".
    /// </summary>
    internal static (string ModeName, string? WeatherTimeZ) ParseModeText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ("unknown", null);
        string s = raw.Trim();

        // The trailing "(...z)" group is the AS weather clock.
        string? time = null;
        var m = Regex.Match(s, @"\(([^()]*z)\)\s*$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            time = m.Groups[1].Value.Trim();
            s = s[..m.Index].Trim();
        }

        // Drop a trailing "(Active)" / "(Inactive)" marker.
        s = Regex.Replace(s, @"\s*\((?:In)?active\)\s*$", "", RegexOptions.IgnoreCase).Trim();
        return (s.Length > 0 ? s : "unknown", time);
    }

    /// <summary>Weather Radar status line: "ActiveSky: Live Real time mode, weather time 1935Z".</summary>
    internal static string FormatModeLine(string? raw)
    {
        var (mode, time) = ParseModeText(raw);
        if (time == null) return $"ActiveSky: {mode}";
        string clock = time.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1].ToUpperInvariant();
        return $"ActiveSky: {mode}, weather time {clock}";
    }

    /// <summary>
    /// "Temperature/dew point: 36 / 12°C" from the AS position METAR — the dew
    /// point exists nowhere else (no SimConnect dew SimVar; the AS JSON ambient
    /// block has no dew field). Null when the METAR has no temperature group.
    /// DecodeMetar yields temperature and dew point strictly together (both or
    /// neither), so there is deliberately no temperature-only rendering path; if
    /// the decoder ever gains a temp-without-dew path, this method needs revisiting.
    /// </summary>
    internal static string? BuildTempDewLine(string? positionMetar)
    {
        if (string.IsNullOrWhiteSpace(positionMetar)) return null;
        var d = ActiveSkyWeatherMonitor.DecodeMetar(positionMetar);
        if (d.TemperatureC.HasValue && d.DewPointC.HasValue)
            return Inv($"Temperature/dew point: {d.TemperatureC} / {d.DewPointC}°C");
        return null;
    }

    /// <summary>
    /// Caveat line for the Nearby Advisories box, which is aviationweather.gov-sourced
    /// (live real-world data): when ActiveSky runs a non-Live mode (historic/custom),
    /// the sim's weather diverges from live data, so nearby advisories may not match
    /// what AS renders (live-verified 2026-07-13: in Live mode the two sources carried
    /// identical SIGMET content). Null — no caveat — in Live mode or when the mode is
    /// unknown/unreadable. Unrecognized mode text passes through verbatim, matching
    /// FormatModeLine's never-hide philosophy.
    /// </summary>
    internal static string? BuildNearbyAdvisoriesModeCaveat(string? rawModeText)
    {
        string mode = ParseModeText(rawModeText).ModeName;
        if (mode == "unknown") return null;
        if (mode.StartsWith("Live", StringComparison.OrdinalIgnoreCase)) return null;
        return $"Note: nearby advisories are live real-world data; ActiveSky is in {mode}.";
    }

    /// <summary>Forecast offsets for the METAR form's combo. AS synthesizes a
    /// forecast METAR from current METAR + TAF at the given offset (live-verified:
    /// distinct output at +4h/+12h/+24h).</summary>
    internal static readonly (string Label, int OffsetSeconds)[] ForecastPresets =
    {
        ("Now", 0),
        ("+1 hour", 3600),
        ("+2 hours", 7200),
        ("+3 hours", 10800),
        ("+4 hours", 14400),
        ("+5 hours", 18000),
        ("+6 hours", 21600),
    };

    /// <summary>Caption for the AS METAR box stating which offset it shows.</summary>
    internal static string BuildAsMetarCaption(int presetIndex)
    {
        var p = ForecastPresets[Math.Clamp(presetIndex, 0, ForecastPresets.Length - 1)];
        return p.OffsetSeconds == 0 ? "ActiveSky METAR:" : $"ActiveSky METAR ({p.Label}):";
    }

    /// <summary>AccessibleName for the AS METAR box — carries the offset so a screen
    /// reader hears WHICH forecast time the box shows. The caption Label states it too,
    /// but a Label has no tab stop and is unreachable by keyboard.</summary>
    internal static string BuildAsMetarAccessibleName(int presetIndex)
    {
        var p = ForecastPresets[Math.Clamp(presetIndex, 0, ForecastPresets.Length - 1)];
        return p.OffsetSeconds == 0 ? "ActiveSky METAR" : $"ActiveSky METAR, {p.Label}";
    }

    /// <summary>The Winds Aloft box's altitude set: ±5000 ft of the aircraft in
    /// 1000-ft steps, clamped at 0 — kept identical to the Open-Meteo path's
    /// window (WeatherService.ParseWindsAloft) so switching source never
    /// changes which levels the pilot hears.</summary>
    internal static int[] WindsAloftAltitudes(int aircraftAltFt)
    {
        int lowAlt = (int)Math.Max(0, Math.Round((aircraftAltFt - 5000) / 1000.0) * 1000);
        int highAlt = (int)Math.Round((aircraftAltFt + 5000) / 1000.0) * 1000;
        var list = new List<int>();
        for (int a = lowAlt; a <= highAlt; a += 1000) list.Add(a);
        return list.ToArray();
    }

    /// <summary>AS-sourced Winds Aloft text — same layout as the Open-Meteo path
    /// plus per-level temperature and the source tag line.</summary>
    internal static string BuildWindsAloftText(int aircraftAltFt, IReadOnlyList<ActiveSkyClient.AtmosphereLevel> levels)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(Inv($"Aircraft: {aircraftAltFt:N0} ft  |  current winds:"));
        sb.AppendLine(new string('─', 36));
        foreach (var w in levels)
        {
            string marker = Math.Abs(w.AltitudeFt - aircraftAltFt) < 500 ? " (nearest)" : "";
            sb.AppendLine(Inv($"{w.AltitudeFt:N0} ft:  {w.WindDirection:F0}° / {w.WindSpeed:F0} kts, {w.TemperatureC:F0}°C{marker}"));
        }
        sb.AppendLine("Source: ActiveSky");
        return sb.ToString().TrimEnd();
    }

    /// <summary>A genuine /GetWeatherInfoXml response always carries the full 13-level
    /// wind ladder (live-verified 2026-07-13); a well-formed but empty/schema-drifted
    /// document parses to 0 wind layers. Callers must treat that as "unavailable" —
    /// never render it as a positive "no cloud layers" clear-sky claim.</summary>
    internal static bool ProfileLooksValid(ActiveSkyClient.VerticalProfile p) => p.WindLayers.Count > 0;

    /// <summary>A layer whose Coverage is out of vocabulary but which carries a hazard
    /// phrase must still be rendered — dropping a severe-icing layer over a bad
    /// Coverage attribute hides the one thing the briefing exists to say.</summary>
    private static bool HasHazardPhrase(ActiveSkyClient.ProfileCloudLayer c)
        => SeverityWord(c.IcingEnum) != null || PrecipWord(c.PrecipType) != null
           || SeverityWord(c.TurbulenceEnum) != null;

    /// <summary>
    /// Curated vertical-profile briefing (design doc 2026-07-10 §3.2): every cloud
    /// layer with base/top/coverage plus icing/precip/turbulence phrases only when
    /// present; winds/temps at the layers nearest the standard levels (surface,
    /// 5,000, 10,000, 18,000, 24,000, 34,000 ft) plus the layer nearest the
    /// aircraft, deduplicated, ascending. Unknown enum values render as no phrase.
    /// </summary>
    internal static string BuildProfileNarrative(ActiveSkyClient.VerticalProfile p, int aircraftAltFt)
    {
        var sb = new System.Text.StringBuilder();

        var realClouds = p.CloudLayers.Where(c => CoverageWord(c.CoverageOktas) != null || HasHazardPhrase(c))
                                      .OrderBy(c => c.BaseFt).ToList();
        if (realClouds.Count == 0)
        {
            sb.AppendLine("No cloud layers reported below FL560.");
        }
        else
        {
            sb.AppendLine("Cloud layers:");
            foreach (var c in realClouds)
            {
                var line = new System.Text.StringBuilder(
                    Inv($"{CoverageWord(c.CoverageOktas) ?? "Unknown coverage"}, {c.BaseFt:N0} to {c.TopFt:N0} feet"));
                if (SeverityWord(c.IcingEnum) is { } icing) line.Append($", {icing} icing");
                if (PrecipWord(c.PrecipType) is { } precip) line.Append($", {precip}");
                if (SeverityWord(c.TurbulenceEnum) is { } turb) line.Append($", {turb} turbulence");
                sb.AppendLine(line.ToString());
            }
        }

        var curated = SelectCuratedLevels(p.WindLayers, aircraftAltFt);
        if (curated.Count > 0)
        {
            sb.AppendLine("Winds and temperatures aloft:");
            foreach (var w in curated)
            {
                string label = w.IsSurface ? "Surface" : Inv($"{w.AltitudeFt:N0} feet");
                var line = new System.Text.StringBuilder(
                    Inv($"{label}: {(int)Math.Round(w.DirectionDeg):000} at {w.SpeedKts:F0}"));
                if (w.IsSurface && w.GustKts > 0) line.Append(Inv($", gusting {w.GustKts:F0}"));
                line.Append($", {TempWord(w.TemperatureC)}");
                if (SeverityWord(w.TurbulenceEnum) is { } turb) line.Append($", {turb} turbulence");
                sb.AppendLine(line.ToString());
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Oktas → METAR coverage word; null = not a reportable layer.</summary>
    internal static string? CoverageWord(int oktas) => oktas switch
    {
        1 or 2 => "Few",
        3 or 4 => "Scattered",
        >= 5 and <= 7 => "Broken",
        8 => "Overcast",
        _ => null,
    };

    /// <summary>FSX-style severity enum (0-4) → word; null = none/unknown (omit).</summary>
    internal static string? SeverityWord(int e) => e switch
    {
        1 => "light",
        2 => "moderate",
        3 => "heavy",
        4 => "severe",
        _ => null,
    };

    /// <summary>PrecipType enum → word; null = none/unknown (omit).</summary>
    internal static string? PrecipWord(int t) => t switch
    {
        1 => "rain",
        2 => "snow",
        _ => null,
    };

    /// <summary>Spoken-friendly whole-degree temperature ("minus 37" / "15").</summary>
    internal static string TempWord(double c)
    {
        int r = (int)Math.Round(c);
        return r < 0 ? $"minus {-r}" : $"{r}";
    }

    /// <summary>Nearest layer to each standard level + the aircraft's level, deduped, ascending.</summary>
    internal static List<ActiveSkyClient.ProfileWindLayer> SelectCuratedLevels(
        IReadOnlyList<ActiveSkyClient.ProfileWindLayer> layers, int aircraftAltFt)
    {
        var result = new List<ActiveSkyClient.ProfileWindLayer>();
        if (layers.Count == 0) return result;
        int[] targets = { 0, 5000, 10000, 18000, 24000, 34000 };
        foreach (int t in targets)
        {
            var nearest = layers.OrderBy(l => Math.Abs(l.AltitudeFt - t)).First();
            if (!result.Contains(nearest)) result.Add(nearest);
        }
        var nearCurrent = layers.OrderBy(l => Math.Abs(l.AltitudeFt - aircraftAltFt)).First();
        if (!result.Contains(nearCurrent)) result.Add(nearCurrent);
        return result.OrderBy(l => l.AltitudeFt).ToList();
    }

    /// <summary>One advisory block from /GetActiveSigmetsAt. Key = first trimmed line
    /// (dedup identity for the announce tracker — NEVER derived from decoded fields).
    /// The decoded fields are null when the corresponding tokens weren't recognized;
    /// a block where nothing decodes renders verbatim everywhere.</summary>
    internal sealed class RouteAdvisory
    {
        public string Key = "";
        public List<string> Lines = new();

        // Decoded fields (design 2026-07-12-route-advisory-decoding §3.2).
        public string? Identity;        // "MHTG SIGMET J5"
        public string? FirName;         // "Central American FIR" (body's leading FIR declaration)
        public string? Hazard;          // "embedded thunderstorms"
        public string? ObsFcst;         // "observed at 1830Z" / "forecast"
        public string? VerticalExtent;  // "tops FL520" / "surface to 8,000 feet"
        public string? Movement;        // "moving west at 5 knots" / "stationary"
        public string? Trend;           // "no change expected" / "intensifying" / "weakening"
        public string? ValidUntil;      // "2200Z"
    }

    /// <summary>A line that begins an advisory block in the /GetActiveSigmetsAt
    /// response, e.g. "MHTG SIGMET J5 EMBD TS" (live capture 2026-07-12). Also matches
    /// the US "CONVECTIVE SIGMET 18E" header shape (observed on the positional
    /// endpoint) so consecutive US advisories split instead of merging into one
    /// announce key.</summary>
    private static readonly Regex AdvisoryHeaderLine = new(
        @"^(\S{3,4}\s+(SIGMET|AIRMET)|CONVECTIVE\s+SIGMET)\s+\S+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>True for ActiveSky's own error sentence ("Error: A flight plan is not loaded in Active sky …", its answer
    /// until it has loaded a plan). The radar box shows it; it is no advisory to announce ([WX-17]).</summary>
    internal static bool IsErrorAnswer(string raw) => raw.TrimStart().StartsWith("Error:", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Parses the route-advisories response. The REAL hit format (live capture
    /// 2026-07-12) is consecutive 3-line advisories — header / "Valid until:" / body —
    /// separated by single CRLF with NO blank lines, and ActiveSky repeats the same
    /// advisory once per route-segment intersection, so blocks are split on header
    /// lines and DEDUPLICATED by key (first line, case-insensitive, first-seen order).
    /// Defensive fallbacks stay: a truly-blank line still splits (the previously
    /// assumed format), text before the first header — or a response with no header
    /// lines at all — stays one verbatim block, and nothing is ever dropped or thrown.
    /// The known no-hit sentence (any response starting "No airmet/sigmet",
    /// case-insensitive) parses to an empty list.
    /// </summary>
    internal static List<RouteAdvisory> ParseRouteAdvisories(string raw)
    {
        var result = new List<RouteAdvisory>();
        if (string.IsNullOrWhiteSpace(raw)) return result;
        string trimmed = raw.Trim();
        if (trimmed.StartsWith("No airmet/sigmet", StringComparison.OrdinalIgnoreCase))
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string>? current = null;

        void CloseCurrent()
        {
            if (current == null || current.Count == 0) { current = null; return; }
            var adv = new RouteAdvisory { Key = current[0].Trim(), Lines = current };
            DecodeFields(adv);
            if (seen.Add(adv.Key)) result.Add(adv);
            current = null;
        }

        foreach (var rawLine in trimmed.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            string line = rawLine.TrimEnd();
            if (line.Length == 0)
            {
                // Truly-empty line = block separator (the previously assumed format).
                // A spaces-only line is dropped WITHOUT splitting (pinned by
                // Whitespace_only_separator_line_does_not_split_the_block).
                if (rawLine.Length == 0) CloseCurrent();
                continue;
            }
            if (AdvisoryHeaderLine.IsMatch(line)) CloseCurrent();
            current ??= new List<string>();
            current.Add(line);
        }
        CloseCurrent();
        return result;
    }

    /// <summary>Radar-box text: blocks separated by one blank row; empty list reads
    /// "No advisories on route." With decode=true (the "Decode advisories into plain
    /// English" checkbox) each advisory renders as its rebuilt plain-English summary —
    /// the WI lat/lon polygon is dropped (noise when read aloud) — falling back to the
    /// verbatim block when nothing was recognized, so decoding never hides data.
    /// <paramref name="locations"/> is an optional Key → location-phrase map (design
    /// 2026-07-13 route-advisory-location); when a block's key is present, a
    /// "Location: {phrase}" line is appended as the block's FINAL line in both raw and
    /// decoded modes. Missing entries render exactly as before (no location line).</summary>
    internal static string BuildRouteAdvisoriesText(IReadOnlyList<RouteAdvisory> advisories, bool decode,
        IReadOnlyDictionary<string, string>? locations = null)
    {
        if (advisories.Count == 0) return "No advisories on route.";
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < advisories.Count; i++)
        {
            var a = advisories[i];
            if (i > 0) sb.AppendLine();
            if (decode && HasDecodedContent(a))
            {
                sb.AppendLine($"{a.Identity ?? a.Key}: {JoinDecodedFields(a)}.");
                if (a.ValidUntil != null) sb.AppendLine($"Valid until {a.ValidUntil}.");
            }
            else
            {
                foreach (var line in a.Lines) sb.AppendLine(line);
            }
            if (locations != null && locations.TryGetValue(a.Key, out string? loc))
                sb.AppendLine($"Location: {loc}");
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>The decoded-summary path requires a decoded HAZARD — the phenomenon is
    /// the one field the summary must never drop. An advisory whose hazard is out of
    /// vocabulary renders verbatim even when decoding is on (other decoded fields alone
    /// would produce a summary that hides what the SIGMET is FOR — e.g. a tropical
    /// cyclone body decoding only tops/movement/trend). Identity/ValidUntil alone never
    /// count either — they'd render a degenerate "KEY: ." line.</summary>
    private static bool HasDecodedContent(RouteAdvisory a) => a.Hazard != null;

    private static string JoinDecodedFields(RouteAdvisory a)
    {
        var fields = new List<string>();
        if (a.FirName != null) fields.Add(a.FirName);
        if (a.Hazard != null) fields.Add(a.Hazard);
        if (a.ObsFcst != null) fields.Add(a.ObsFcst);
        if (a.VerticalExtent != null) fields.Add(a.VerticalExtent);
        if (a.Movement != null) fields.Add(a.Movement);
        if (a.Trend != null) fields.Add(a.Trend);
        return string.Join(", ", fields);
    }

    /// <summary>Both header shapes AdvisoryHeaderLine splits on: ICAO
    /// "&lt;FIR&gt; SIGMET|AIRMET &lt;id&gt;" and US "CONVECTIVE SIGMET &lt;id&gt;".</summary>
    private static readonly Regex IdentityPattern = new(
        @"^(\S{3,4}\s+(?:SIGMET|AIRMET)|CONVECTIVE\s+SIGMET)\s+(\S+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Ordered most-specific-first; first match wins. ICAO SIGMET hazard
    /// vocabulary (qualifier × phenomenon) per the design §3.2 table.</summary>
    private static readonly (string Pattern, string Phrase)[] HazardPatterns =
    {
        (@"\bEMBD TSGR\b", "embedded thunderstorms with hail"),
        (@"\bEMBD TS\b", "embedded thunderstorms"),
        (@"\bOCNL TSGR\b", "occasional thunderstorms with hail"),
        (@"\bOCNL TS\b", "occasional thunderstorms"),
        (@"\bFRQ TSGR\b", "frequent thunderstorms with hail"),
        (@"\bFRQ TS\b", "frequent thunderstorms"),
        (@"\bSQL TSGR\b", "squall-line thunderstorms with hail"),
        (@"\bSQL TS\b", "squall-line thunderstorms"),
        (@"\bISOL TS\b", "isolated thunderstorms"),
        (@"\bOBSC TS\b", "obscured thunderstorms"),
        (@"\bTSGR\b", "thunderstorms with hail"),
        (@"\bSEV TURB\b", "severe turbulence"),
        (@"\bMOD TURB\b", "moderate turbulence"),
        (@"\bSEV ICE \(FZRA\)", "severe icing from freezing rain"),
        (@"\bSEV ICE\b", "severe icing"),
        (@"\bMOD ICE\b", "moderate icing"),
        (@"\bSEV MTW\b", "severe mountain waves"),
        (@"\bMOD MTW\b", "moderate mountain waves"),
        (@"\bHVY DS\b", "heavy dust storm"),
        (@"\bHVY SS\b", "heavy sandstorm"),
        (@"\bSEV DS\b", "severe dust storm"),
        (@"\bSEV SS\b", "severe sandstorm"),
        (@"\bTC\b", "tropical cyclone"),
        (@"\bVA CLD\b", "volcanic ash cloud"),
        (@"\bVA ERUPTION\b", "volcanic ash eruption"),
        (@"\bRDOACT CLD\b", "radioactive cloud"),
        (@"\bTURB\b", "turbulence"),
        (@"\bTS\b", "thunderstorms"),
    };

    private static readonly Dictionary<string, string> CompassWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["N"] = "north", ["NNE"] = "north-northeast", ["NE"] = "northeast", ["ENE"] = "east-northeast",
        ["E"] = "east", ["ESE"] = "east-southeast", ["SE"] = "southeast", ["SSE"] = "south-southeast",
        ["S"] = "south", ["SSW"] = "south-southwest", ["SW"] = "southwest", ["WSW"] = "west-southwest",
        ["W"] = "west", ["WNW"] = "west-northwest", ["NW"] = "northwest", ["NNW"] = "north-northwest",
    };

    /// <summary>Extracts the §3.2 fields from a parsed block. Pure; every field is
    /// independently optional and unknown tokens are simply ignored (the WI lat/lon
    /// polygon is never extracted — dropping it from decoded output is implicit in
    /// rebuilding from fields). Hazard searches the BODY first, then the header's
    /// trailing tokens.</summary>
    private static void DecodeFields(RouteAdvisory a)
    {
        var idm = IdentityPattern.Match(a.Key);
        if (idm.Success)
            a.Identity = Regex.Replace(idm.Groups[1].Value, @"\s+", " ").ToUpperInvariant()
                + " " + idm.Groups[2].Value.ToUpperInvariant();

        foreach (var line in a.Lines)
        {
            var vm = Regex.Match(line, @"^Valid until:\s*(\S+)", RegexOptions.IgnoreCase);
            if (vm.Success) { a.ValidUntil = vm.Groups[1].Value.ToUpperInvariant(); break; }
        }

        // Body = everything except the header line and the "Valid until:" line.
        string body = string.Join(" ", a.Lines.Skip(1)
            .Where(l => !l.StartsWith("Valid until:", StringComparison.OrdinalIgnoreCase)));

        // FIR name — the body's leading "<FIR code> <NAME> FIR" declaration
        // ("MHCC CENTRAL AMERICAN FIR …"). The 4-letter code is dropped in favor of
        // the title-cased human name: "Central American FIR" is geographic context a
        // blind pilot can actually use; "MHCC" is not (Robin's 2026-07-13 feedback).
        var fir = Regex.Match(body, @"^\S{3,4}\s+([A-Z][A-Z ]{0,40}?)\s+FIR\b");
        if (fir.Success)
            a.FirName = $"{TitleCaseWords(fir.Groups[1].Value)} FIR";

        a.Hazard = MatchHazard(body) ?? (idm.Success ? MatchHazard(a.Key) : null);

        var obs = Regex.Match(body, @"\bOBS(?:\s+AT\s+(\d{4})Z)?\b", RegexOptions.IgnoreCase);
        var fcst = Regex.Match(body, @"\bFCST(?:\s+AT\s+(\d{4})Z)?\b", RegexOptions.IgnoreCase);
        if (obs.Success)
            a.ObsFcst = obs.Groups[1].Success ? $"observed at {obs.Groups[1].Value}Z" : "observed";
        else if (fcst.Success)
            a.ObsFcst = fcst.Groups[1].Success ? $"forecast at {fcst.Groups[1].Value}Z" : "forecast";

        a.VerticalExtent = MatchVerticalExtent(body);

        var mov = Regex.Match(body, @"\bMOV\s+([NSEW]{1,3})\s*(\d{1,3})\s*KT\b", RegexOptions.IgnoreCase);
        var movFrom = Regex.Match(body, @"\bMOV\s+FROM\s+(\d{3})(\d{2,3})KT\b", RegexOptions.IgnoreCase);
        if (mov.Success && CompassWords.TryGetValue(mov.Groups[1].Value, out string? dir))
            a.Movement = $"moving {dir} at {int.Parse(mov.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)} knots";
        else if (movFrom.Success)
            // US convective wind-style movement ("MOV FROM 27010KT" = from 270° at 10 kt,
            // live-captured 2026-07-13). Spoken as-is — no from→toward compass conversion,
            // which would just add a translation error risk.
            a.Movement = $"moving from {int.Parse(movFrom.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture):000} degrees"
                + $" at {int.Parse(movFrom.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)} knots";
        else if (Regex.IsMatch(body, @"\bSTNR\b", RegexOptions.IgnoreCase))
            a.Movement = "stationary";

        if (Regex.IsMatch(body, @"\bNC\b")) a.Trend = "no change expected";
        else if (Regex.IsMatch(body, @"\bINTSF\b", RegexOptions.IgnoreCase)) a.Trend = "intensifying";
        else if (Regex.IsMatch(body, @"\bWKN\b", RegexOptions.IgnoreCase)) a.Trend = "weakening";
    }

    /// <summary>Hazard/vertical-extent patterns, the FIR-name declaration, and the
    /// <c>\bNC\b</c> trend check are deliberately case-SENSITIVE (no
    /// <c>RegexOptions.IgnoreCase</c>) — SIGMET vocabulary is uppercase, and
    /// case-sensitivity keeps bare fallbacks like <c>\bTS\b</c>/<c>\bNC\b</c> from
    /// false-matching lowercase free text. The identity/valid-until/OBS/FCST/MOV/STNR/
    /// INTSF/WKN regexes are IgnoreCase because their shapes are unambiguous.</summary>
    private static string? MatchHazard(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var (pattern, phrase) in HazardPatterns)
            if (Regex.IsMatch(text, pattern)) return phrase;
        return null;
    }

    private static string? MatchVerticalExtent(string body)
    {
        Match m;
        if ((m = Regex.Match(body, @"\bTOPS?\s+ABV\s+FL(\d{3})\b")).Success)
            return $"tops above FL{m.Groups[1].Value}";
        if ((m = Regex.Match(body, @"\bTOPS?\s+BLW\s+FL(\d{3})\b")).Success)
            return $"tops below FL{m.Groups[1].Value}";
        if ((m = Regex.Match(body, @"\bTOPS?\s+FL(\d{3})\b")).Success)
            return $"tops FL{m.Groups[1].Value}";
        if ((m = Regex.Match(body, @"\bSFC/FL(\d{3})\b")).Success)
            return $"surface to FL{m.Groups[1].Value}";
        if ((m = Regex.Match(body, @"\bSFC/(\d{3,5})FT\b")).Success)
            return $"surface to {FeetWord(m.Groups[1].Value)}";
        if ((m = Regex.Match(body, @"\b(\d{3,5})FT/FL(\d{3})\b")).Success)
            return $"{FeetWord(m.Groups[1].Value)} to FL{m.Groups[2].Value}";
        if ((m = Regex.Match(body, @"\bFL(\d{3})/(\d{3})\b")).Success)
            return $"FL{m.Groups[1].Value} to FL{m.Groups[2].Value}";
        if ((m = Regex.Match(body, @"\b(\d{4,5})/(\d{4,5})FT\b")).Success)
            return $"{FeetWord(m.Groups[1].Value)} to {FeetWord(m.Groups[2].Value)}";
        return null;
    }

    private static string FeetWord(string digits)
        => int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture)
            .ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " feet";

    /// <summary>Uppercase SIGMET words → spoken-friendly title case
    /// ("CENTRAL AMERICAN" → "Central American").</summary>
    private static string TitleCaseWords(string upperWords)
        => string.Join(" ", upperWords.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Length == 1 ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));

    /// <summary>Spec 2026-07-13 §3 wording. Inside wins over distance. Box form
    /// abbreviates ("123 nm ahead"); spoken form spells the unit — singular at
    /// exactly 1 ("1 nautical mile ahead") — and drops the parenthetical. Rounding
    /// is explicit AwayFromZero (0.5 → 1, never banker's) and the whole number is
    /// invariant "N0" (like FeetWord) so 1234 reads "1,234 nm ahead". Null = no
    /// location resolved (caller renders nothing).</summary>
    internal static string? BuildLocationPhrase(double? distanceNm, bool inside, bool behind, bool spoken)
    {
        // Box form says "Inside" (Robin 2026-07-14 — terse row in a listbox); the spoken
        // form keeps the natural "at your position". Same split for behind: the box says
        // "…nm behind", speech says "…behind you".
        if (inside) return spoken ? "at your position" : "Inside";
        if (distanceNm is not double d) return null;
        string dir = behind ? (spoken ? "behind you" : "behind") : "ahead";
        int whole = (int)Math.Round(d, MidpointRounding.AwayFromZero);
        if (whole < 1) return $"less than one nautical mile {dir}";
        string n = whole.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        if (!spoken) return $"{n} nm {dir}";
        return whole == 1 ? $"{n} nautical mile {dir}" : $"{n} nautical miles {dir}";
    }

    /// <summary>The always-decoded announce phrase (design §3.4): identity + FIR name
    /// (+ hazard, + vertical extent). Falls back to the raw Key when the essentials
    /// didn't decode — a spoken announcement never goes blank. Movement/trend/validity
    /// are deliberately box-only: announcements are interruptions, the box is the
    /// briefing. The location phrase, when provided, is appended last on both paths.</summary>
    internal static string BuildRouteAdvisoryAnnouncement(RouteAdvisory a, string? locationPhrase = null)
    {
        string core;
        if (a.Identity == null || a.Hazard == null) core = a.Key;
        else
        {
            var parts = new List<string> { a.Identity };
            if (a.FirName != null) parts.Add(a.FirName);
            parts.Add(a.Hazard);
            if (a.VerticalExtent != null) parts.Add(a.VerticalExtent);
            core = string.Join(", ", parts);
        }
        return locationPhrase == null ? core : $"{core}, {locationPhrase}";
    }

    /// <summary>Spoken wording for a proximity event (design 2026-07-14 §2). The core is
    /// the existing <see cref="BuildRouteAdvisoryAnnouncement"/> decoded summary (raw-key
    /// fallback preserved). Approach embeds the ahead distance through the spoken
    /// <see cref="BuildLocationPhrase"/> path ("87 nautical miles ahead"); Leave stays brief
    /// (identity or raw key only — a Leave is an interruption, not a re-briefing).</summary>
    internal static string BuildProximityAnnouncement(RouteAdvisoryEvent e, RouteAdvisory a, double? distanceNm)
    {
        string core = BuildRouteAdvisoryAnnouncement(a);
        return e switch
        {
            RouteAdvisoryEvent.AnnounceOnce => $"Route advisory: {core}.",
            RouteAdvisoryEvent.Approach =>
                $"Route advisory, {BuildLocationPhrase(distanceNm, inside: false, behind: false, spoken: true)}: {core}.",
            RouteAdvisoryEvent.AtPosition => $"Route advisory at your position: {core}.",
            RouteAdvisoryEvent.Enter => $"Entering advisory area: {core}.",
            RouteAdvisoryEvent.Leave => $"Left advisory area: {a.Identity ?? a.Key}.",
            _ => $"Route advisory: {core}.",
        };
    }
}
