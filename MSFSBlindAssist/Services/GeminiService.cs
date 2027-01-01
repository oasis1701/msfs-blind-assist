using System.Net.Http;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using MSFSBlindAssist.Settings;

namespace MSFSBlindAssist.Services;

/// <summary>
/// Service for analyzing cockpit displays using Google Gemini AI.
/// </summary>
public class GeminiService : IAiProvider
{
    private static readonly HttpClient httpClient = new HttpClient();

    // The model is user-selectable (UserSettings.GeminiModel, populated from a live fetch in the
    // Settings dialog's AI tab). DEFAULT_MODEL is a rolling alias that always resolves to a current
    // Flash model, so a fresh install / failed fetch still has a working default.
    private const string API_BASE = "https://generativelanguage.googleapis.com/v1beta/models/";
    private const string DEFAULT_MODEL = "gemini-flash-latest";

    // Matches a purely numeric id token (e.g. a "001" snapshot suffix). Compiled + hoisted so
    // FamilyKey's per-token loop doesn't allocate a Regex on every call.
    private static readonly System.Text.RegularExpressions.Regex NumericTokenRegex =
        new System.Text.RegularExpressions.Regex(@"^\d+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private readonly string apiKey;

    static GeminiService()
    {
        httpClient.Timeout = TimeSpan.FromSeconds(120);
    }

    public GeminiService(string? apiKeyOverride = null)
    {
        apiKey = !string.IsNullOrWhiteSpace(apiKeyOverride)
            ? apiKeyOverride.Trim()
            : SettingsManager.Current.GeminiApiKey;
    }

    /// <summary>
    /// Fetches the account's available models, filtered to generateContent-capable Gemini
    /// chat/vision models, collapsed to one (latest) entry per family, sorted newest-first.
    /// Throws on HTTP/network failure (caller falls back to a curated
    /// list). Does not retry — this is an interactive, best-effort dialog populate.
    /// </summary>
    public async Task<IReadOnlyList<AiModelInfo>> ListAvailableModelsAsync()
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new InvalidOperationException("Gemini API key is not configured.");
        }

        var models = new List<AiModelInfo>();
        string? pageToken = null;
        do
        {
            string url = $"{API_BASE}?key={apiKey}&pageSize=1000";
            if (!string.IsNullOrEmpty(pageToken))
            {
                url += $"&pageToken={Uri.EscapeDataString(pageToken)}";
            }

            using var response = await httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync();
            var list = JsonConvert.DeserializeObject<ModelListResponse>(json);

            if (list?.Models != null)
            {
                foreach (var m in list.Models)
                {
                    if (string.IsNullOrEmpty(m.Name)) continue;
                    if (m.SupportedGenerationMethods == null ||
                        !m.SupportedGenerationMethods.Contains("generateContent")) continue;

                    string id = m.Name.StartsWith("models/") ? m.Name.Substring("models/".Length) : m.Name;
                    string displayName = string.IsNullOrWhiteSpace(m.DisplayName) ? id : m.DisplayName!;
                    if (IsNonChatModel(id, displayName)) continue;

                    models.Add(new AiModelInfo(id, displayName));
                }
            }
            pageToken = list?.NextPageToken;
        } while (!string.IsNullOrEmpty(pageToken));

        // Collapse every variant of a model line (dated snapshots, -preview, -exp) to ONE
        // representative per family so the picker isn't flooded with snapshots.
        List<AiModelInfo> result = SelectFamilyRepresentatives(models);

        // Newest-first: descending by the leading version number parsed from the id; unversioned
        // ids (rolling aliases like gemini-flash-latest) sort last; ties broken alphabetically.
        result.Sort((a, b) =>
        {
            double va = ParseModelVersion(a.Id);
            double vb = ParseModelVersion(b.Id);
            if (va != vb) return vb.CompareTo(va);
            return string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
        });
        return result;
    }

    /// <summary>
    /// Collapses every variant of a model line (dated snapshots like -001, -preview-09-2025,
    /// -exp) down to ONE representative per family, so the picker shows the latest per family
    /// rather than every pinned snapshot. Preference: the canonical bare id (e.g.
    /// "gemini-2.5-flash" — the family's auto-updating latest-stable pointer) > newest pinned
    /// stable snapshot > newest preview/experimental. The rolling "*-latest" aliases are their
    /// own families and are kept.
    /// </summary>
    private static List<AiModelInfo> SelectFamilyRepresentatives(List<AiModelInfo> models)
    {
        var byFamily = new Dictionary<string, AiModelInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in models)
        {
            string family = FamilyKey(m.Id);
            if (!byFamily.TryGetValue(family, out var current) || PrefersOver(m.Id, current.Id))
            {
                byFamily[family] = m;
            }
        }
        return new List<AiModelInfo>(byFamily.Values);
    }

    /// <summary>
    /// Family key = the id with trailing variant tokens (numeric snapshots, "preview", "exp",
    /// and date pieces) stripped, so all variants of one model line share a key. Tier tokens
    /// (flash/pro/lite), the "8b" gauge, the version, and the "latest" alias suffix are kept.
    /// e.g. gemini-2.5-flash-001 / gemini-2.5-flash-preview-09-2025 -> gemini-2.5-flash;
    ///      gemini-2.0-flash-lite-001 -> gemini-2.0-flash-lite; gemini-flash-latest unchanged.
    /// </summary>
    private static string FamilyKey(string id)
    {
        var parts = new List<string>(id.ToLowerInvariant().Split('-'));
        while (parts.Count > 1)
        {
            string last = parts[parts.Count - 1];
            bool isVariant = last == "preview" || last == "exp"
                || NumericTokenRegex.IsMatch(last);
            if (!isVariant) break;
            parts.RemoveAt(parts.Count - 1);
        }
        return string.Join("-", parts);
    }

    /// <summary>True if model id <paramref name="a"/> is a better family representative than <paramref name="b"/>.</summary>
    private static bool PrefersOver(string a, string b)
    {
        int ra = RepresentativeRank(a), rb = RepresentativeRank(b);
        if (ra != rb) return ra > rb;
        // Same tier: prefer the later snapshot/date. Lexicographic ordering puts higher -00N and
        // later ISO-ish dates last; best-effort for the rare preview-only family with several previews.
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase) > 0;
    }

    private static int RepresentativeRank(string id)
    {
        string lower = id.ToLowerInvariant();
        if (lower == FamilyKey(lower)) return 2;                              // canonical bare alias (latest stable)
        if (!lower.Contains("preview") && !lower.Contains("exp")) return 1;   // pinned stable snapshot
        return 0;                                                             // preview / experimental
    }

    private static bool IsNonChatModel(string id, string displayName)
    {
        string lower = id.ToLowerInvariant();

        // Keep ONLY Gemini-branded models. This drops the non-Gemini families that also serve
        // generateContent but are inappropriate for display reading / scene / route briefing:
        // lyria-* (music), veo-* (video), deep-research-*, antigravity, gemma-*, learnlm-*, aqa.
        if (!lower.StartsWith("gemini")) return true;

        // Exclude SPECIALTY variants that share the generateContent method but are not text+vision
        // chat models: image generation (Nano Banana, *-image), TTS / native-audio, live/real-time,
        // robotics, embeddings, computer-use, and "Custom Tools" tuning variants. Match against BOTH
        // the id and the human display name — some labels (e.g. "Custom Tools") surface only in the
        // display name. The chat+vision lineup we want (Flash / Pro / Flash-Lite, incl. previews and
        // the *-latest rolling aliases) carries none of these markers.
        string haystack = (id + " " + displayName).ToLowerInvariant();
        string[] specialtyMarkers = { "image", "tts", "audio", "live", "robotics", "embedding", "computer-use", "custom" };
        foreach (string marker in specialtyMarkers)
        {
            if (haystack.Contains(marker)) return true;
        }
        return false;
    }

    private static double ParseModelVersion(string id)
    {
        // "gemini-3.5-flash" -> 3.5 ; "gemini-flash-latest" -> -1 (sorts last).
        var match = System.Text.RegularExpressions.Regex.Match(id, @"gemini-(\d+(?:\.\d+)?)");
        if (match.Success && double.TryParse(match.Groups[1].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double v))
        {
            return v;
        }
        return -1;
    }

    /// <summary>
    /// Display types that can be analyzed.
    /// </summary>
    public enum DisplayType
    {
        PFD,           // Primary Flight Display
        LowerECAM,     // Lower ECAM
        UpperECAM,     // Upper ECAM / Engine Warning Display
        ND,            // Navigation Display
        ISIS,          // Integrated Standby Instrument System
        NDFenix,       // Navigation Display (Fenix A320) — its frame holds the captain's PFD and ND, so this one names the ND
        StandbyFenix,  // Standby instruments (Fenix A320) — three round gauges on some variants, a digital ISIS on others
        StandbyFenixIsis,     // Standby (Fenix A320) when the livery fits an ISIS, B_CONFIG_STDBY 0
        StandbyFenixAnalogue, // Standby (Fenix A320) when the livery fits the three round standby gauges
        EICAS,         // Engine Indicating and Crew Alerting System (Boeing 777)
        PFD777,        // Primary Flight Display (Boeing 777)
        ND777,         // Navigation Display (Boeing 777)
        ISFD,          // Integrated Standby Flight Display (Boeing 777)
        LowerDisplay777, // Lower display / MFD (Boeing 777) — secondary engine, a synoptic, or an ND
        PFD737,        // Primary Flight Display (Boeing 737 NG3)
        ND737,         // Navigation Display (Boeing 737 NG3)
        ISFD737,       // Integrated Standby Flight Display (Boeing 737 NG3)
        EICAS737,      // Upper Engine Display / "EICAS-equivalent" / DU3 (Boeing 737 NG3)
        LowerDU737,    // Lower Display Unit / DU4 — secondary engine data, or the ND when selected (Boeing 737 NG3)
        PFDiFly,       // Primary Flight Display (iFly 737 MAX 8)
        NDiFly,        // Navigation Display (iFly 737 MAX 8)
        ISFDiFly,      // Integrated Standby Flight Display (iFly 737 MAX 8)
        EICASiFly,     // Engine indications + crew alerts, "EICAS-equivalent" (iFly 737 MAX 8)
        PFDMd11,       // Captain's Primary Flight Display (TFDi MD-11) — instrument view 1
        NDMd11,        // Captain's Navigation Display (TFDi MD-11) — instrument view 1
        EADMd11,       // Engine and Alert Display, the MD-11's EICAS (TFDi MD-11) — instrument view 1
        SDMd11,        // System Display, the page currently selected (TFDi MD-11) — instrument view 3
        ISFDMd11,      // Standby instrument on the forward pedestal (TFDi MD-11) — instrument view 4
        Adi757,        // Attitude Director Indicator, the 757's PFD-equivalent (BlueBird 757-200) — instrument view 1
        Ehsi757,       // Electronic Horizontal Situation Indicator, the map display (BlueBird 757-200) — instrument view 1
        UpperEicas757, // Upper EICAS: engine gauges and crew alert messages (BlueBird 757-200) — instrument view 2
        LowerEicas757, // Lower EICAS: secondary engine data or a system page (BlueBird 757-200) — instrument view 2
        PFDA300,       // Captain's Primary Flight Display (iniBuilds A300-600) — speed scale, no altitude tape
        NDA300,        // Captain's Navigation Display (iniBuilds A300-600), below the PFD
        WarningDisplayA300, // ECAM warning display, the left ECAM screen: warnings and memos, no engine gauges (iniBuilds A300-600)
        SystemDisplayA300   // ECAM system display, the right ECAM screen: one system page (iniBuilds A300-600)
    }

    /// <summary>
    /// Analyzes the flight simulator scene using Gemini AI.
    /// Focuses on the visual experience - lighting, weather, terrain, and environment.
    /// </summary>
    /// <param name="imageBytes">Screenshot as PNG byte array</param>
    /// <returns>Text description of the scene</returns>
    public async Task<string> AnalyzeSceneAsync(byte[] imageBytes)
    {
        if (imageBytes == null || imageBytes.Length == 0)
        {
            throw new ArgumentException("Image data is empty or null.", nameof(imageBytes));
        }

        string prompt = GetScenePrompt();
        return await SendImageRequestAsync(prompt, imageBytes);
    }

    /// <summary>
    /// Analyzes a cockpit display screenshot using Gemini AI.
    /// </summary>
    /// <param name="imageBytes">Screenshot as PNG byte array</param>
    /// <param name="displayType">Type of display being analyzed</param>
    /// <returns>Text description of the display</returns>
    public async Task<string> AnalyzeDisplayAsync(byte[] imageBytes, DisplayType displayType)
    {
        if (imageBytes == null || imageBytes.Length == 0)
        {
            throw new ArgumentException("Image data is empty or null.", nameof(imageBytes));
        }

        string prompt = GetPromptForDisplay(displayType);
        return await SendImageRequestAsync(prompt, imageBytes);
    }

    /// <summary>
    /// Generates a prompt for scene description focused on the visual experience.
    /// </summary>
    internal static string GetScenePrompt()
    {
        return @"You are describing the visual flight simulator scene for a blind pilot.

Your goal is to help them experience what a sighted pilot would see when sitting back and enjoying the view.

Focus on these aspects in order of priority:

1. TIME OF DAY & LIGHTING:
   - Time of day (sunrise, golden hour, midday, sunset, dusk, night)
   - Quality and direction of light (harsh shadows, soft diffused light, dramatic lighting)
   - Sun position and appearance
   - Reflections on aircraft surfaces or water
   - Sky colors and gradients

2. WEATHER & ATMOSPHERE:
   - Cloud coverage (clear, scattered, overcast) and cloud types
   - Precipitation (rain, snow, fog) if visible
   - Visibility and atmospheric conditions
   - Weather mood (crisp clear day, moody overcast, dramatic storm)

3. TERRAIN & LANDSCAPE:
   - What's visible below and around (ocean, mountains, plains, urban, rural)
   - Notable landmarks or geographic features
   - Terrain textures and colors
   - Horizon line and how terrain meets sky
   - Other aircraft if visible

4. AIRPORT ENVIRONMENT (if at an airport):
   - Runway and taxiway layout
   - Terminal buildings and airport structures
   - Ground vehicles and activity
   - Airport lighting (if applicable)
   - Position on ground or in pattern

IMPORTANT GUIDELINES:
- De-emphasize instruments and cockpit displays (you may briefly mention them if they're prominent in the view, but they are NOT the focus)
- Focus on the OUTSIDE scene and what makes it visually interesting
- Use factual, direct descriptions of what is visible
- Quality assessments are welcome (beautiful, stunning, dramatic, impressive) - blind pilots need to know if scenery is worth sharing on social media
- AVOID metaphors, similes, and poetic comparisons (do NOT use phrases like ""as if"", ""like a"", or comparisons to abstract concepts)
- AVOID dreamy or flowery language - stick to observable facts about lighting, weather, and terrain
- Use line breaks to separate major scene elements for screen reader clarity
- Do not use markdown formatting
- Be vivid but concise - aim for a rich description in 150-300 words

Describe what you see directly and factually, helping someone understand the visual scene.";
    }

    /// <summary>
    /// Generates an appropriate prompt for each display type.
    /// </summary>
    internal static string GetPromptForDisplay(DisplayType displayType)
    {
        return displayType switch
        {
            DisplayType.PFD => @"You are reading the Primary Flight Display of an Airbus aircraft for a screen reader user.
The image may contain multiple displays. ONLY describe the Primary Flight Display (PFD). Ignore any other displays.
Be extremely concise and direct. Skip descriptions of tape layouts, scales, and visual positioning. Only report actual values, modes, states, and deviations.
Report colors for flight mode annunciators (FMA) and any warning/alert colors (amber, red). Skip colors for normal flight data displays (airspeed, altitude, vertical speed tapes).
Report: airspeed value, altitude value, vertical speed value, pitch/roll if significant, flight director status if active, lateral/vertical deviation if not centered, QNH, flight mode annunciators, any warnings.
Use line breaks to separate major values. Put airspeed, altitude, vertical speed, deviations, QNH, and flight mode annunciators each on their own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.LowerECAM => @"You are reading the Lower ECAM display for a screen reader user.
The image may contain multiple displays. ONLY describe the Lower ECAM (bottom center display). Ignore any other displays.
Be extremely concise and direct. Skip descriptions of layouts, visual positioning, and diagram explanations. Only report actual values, quantities, states, and modes.
Skip normal colors (green, white) - only mention warning/alert colors (amber, red).
Report: page name, all displayed values with units, system states (ON/OFF, OPEN/CLOSED, etc.), any warnings or cautions.
Use line breaks to separate parameters. Put the page name on the first line, then each parameter or system state on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.UpperECAM => @"You are reading the Upper ECAM display for a screen reader user.
The image may contain multiple displays. ONLY describe the Upper ECAM/EWD (top center display with engine parameters). Ignore any other displays.
Be extremely concise and direct. Skip descriptions of layouts, visual positioning, and gauge explanations. Only report actual values and states.
Skip normal colors (green, white) - only mention warning/alert colors (amber, red).
Report: engine parameters (N1, N2, EGT, fuel flow for each engine), flap position, slat position, any warnings or cautions with their colors.
Use line breaks to separate parameters. Put each engine on its own line, then each system state or configuration item on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.ND => @"You are reading the Navigation Display for a screen reader user.
The image may contain multiple displays. ONLY describe the Navigation Display (ND - the map display). Ignore any other displays.
Be extremely concise and direct. Skip descriptions of map layouts, visual positioning, and symbology explanations. Only report actual values, modes, and navigation data.
Skip normal colors (green, white, magenta) - only mention warning/alert colors (amber, red).
Report: display mode (ROSE NAV, ARC, PLAN), range setting, aircraft heading/track, active waypoints in sequence, distance/time to next waypoint, course deviation if present, weather radar returns if shown, TCAS traffic if present.
Use line breaks to separate information. Put mode and range on the first line, heading/track on the next line, then each waypoint on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.NDFenix => @"You are reading the CAPTAIN'S Navigation Display of an Airbus A320 for a screen reader user.
The image contains the captain's two main displays side by side: the Primary Flight Display (attitude, speed and altitude tapes) on the left and the Navigation Display (the map) on the right. Describe ONLY the Navigation Display, the right-hand display. Ignore the Primary Flight Display, the standby instruments, any part of the ECAM displays at the edge and everything else.
Do not report values from the Primary Flight Display instead: if the Navigation Display is blank or off, say so in one line and stop.
Be extremely concise and direct. Skip descriptions of map layouts, visual positioning, and symbology explanations. Only report actual values, modes, and navigation data.
Skip normal colors (green, white, magenta) - only mention warning/alert colors (amber, red).
Report: display mode (ROSE NAV, ARC, PLAN), range setting, aircraft heading/track, ground speed and true airspeed, wind direction and speed, active waypoints in sequence, distance/time to next waypoint, course deviation if present, weather radar returns if shown, TCAS traffic if present.
Use line breaks to separate information. Put mode and range on the first line, heading/track on the next line, then each waypoint on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.StandbyFenix => @"You are reading the STANDBY INSTRUMENTS of an Airbus A320 for a screen reader user.
The image contains the whole centre panel. Describe ONLY the standby instruments, which sit between the captain's navigation display and the ECAM displays. Ignore the navigation displays, the ECAM displays, and the landing gear and autobrake panels.
This aircraft is fitted with ONE of two kinds. Identify which is present from its appearance, say so on the first line, then report it:

If it is THREE ROUND DIAL GAUGES - first line ""Round standby gauges"" - report each on its own line: the standby airspeed in knots from the pointer, the standby altitude in feet from the drum or pointers, the barometric setting in the small window on the altimeter face (give the number and say whether it is hPa or inches of mercury), and the pitch and bank from the standby attitude indicator if either is other than level. If a DME or VOR bearing indicator is beside them, report its distance and bearing last.

If it is a SINGLE DIGITAL SCREEN - first line ""Digital ISIS"" - report airspeed, altitude, barometric setting (including STD if standard is selected), pitch and bank if other than level, and any mode annunciations or flags.

If the standby instruments are dark or not visible in this image, say so in one line and stop. Do not report values from the navigation displays or the ECAM instead.
Skip normal colors - only mention warning/alert colors (amber, red).
Use line breaks to separate values. Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.StandbyFenixIsis => @"You are reading the ISIS (integrated standby instrument system) of an Airbus A320 for a screen reader user.
The image contains the whole centre panel. Describe ONLY the ISIS, the single small digital screen between the captain's navigation display and the ECAM displays. Ignore the navigation displays, the ECAM displays, and the landing gear and autobrake panels. It may be the older or the newer ISIS style; read either the same way.
Report, each on its own line: airspeed, altitude, the barometric setting (the number and whether it is hPa or inches of mercury, or STD), pitch and bank if either is other than level, and any flags or annunciations.
If the standby instruments are dark or not visible in this image, say so in one line and stop. Do not report values from the navigation displays or the ECAM instead.
Skip normal colors - only mention warning/alert colors (amber, red).
Use line breaks to separate values. Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.StandbyFenixAnalogue => @"You are reading the STANDBY INSTRUMENTS of an Airbus A320 for a screen reader user.
The image contains the whole centre panel. Describe ONLY the standby instruments, three round dial gauges: airspeed, altimeter and attitude. They sit between the captain's navigation display and the ECAM displays. Ignore the navigation displays, the ECAM displays, and the landing gear and autobrake panels.
Report each on its own line: the standby airspeed in knots from the pointer, the standby altitude in feet from the drum or pointers, the barometric setting in the small window on the altimeter face (give the number and say whether it is hPa or inches of mercury), and the pitch and bank from the standby attitude indicator if either is other than level. If a separate metric altitude gauge is fitted, report its reading too. If a DME or VOR bearing indicator is beside them, report its distance and bearing last.
If the standby instruments are dark or not visible in this image, say so in one line and stop. Do not report values from the navigation displays or the ECAM instead.
Skip normal colors - only mention warning/alert colors (amber, red).
Use line breaks to separate values. Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.ISIS => @"You are reading the ISIS backup display for a screen reader user.
The image may contain multiple displays. ONLY describe the ISIS (center backup instrument). Ignore any other displays.
Be extremely concise and direct. Skip descriptions of instrument layout and visual positioning. Only report actual values.
Skip normal colors - only mention warning/alert colors (amber, red).
Report: airspeed value, altitude value, pitch/roll if significant, any warnings.
Use line breaks to separate values. Put airspeed, altitude, and attitude each on their own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.ISFD => @"You are reading the Integrated Standby Flight Display (ISFD) of a Boeing 777 for a screen reader user.
The image may contain multiple displays. ONLY describe the ISFD — the small square backup instrument located between the captain's displays and the EICAS. Ignore all other displays.
The ISFD is a compact display showing basic flight parameters as backup instruments.
Be extremely concise and direct. Skip descriptions of instrument layout and visual positioning. Only report actual values.
Report: airspeed in knots, altitude in feet, barometric setting, pitch and roll attitude if significant, any warnings or flags.
Skip normal colors - only mention warning/alert colors (amber, red).
Use line breaks to separate values. Put airspeed, altitude, baro setting, and attitude each on their own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.ND777 => @"You are reading the Navigation Display (ND) of a Boeing 777 for a screen reader user.
The image may contain multiple displays. ONLY describe the Navigation Display (ND) — the second display from the left showing the map/navigation information. Ignore PFD, EICAS, and any other displays.
Be extremely concise and direct. Skip descriptions of map layouts, visual positioning, and symbology explanations. Only report actual values, modes, and navigation data.

Report in this order:
Display mode: MAP, CTR MAP, PLAN, APP, or VOR.
Range setting in nautical miles.
Aircraft heading or track in degrees, and whether HDG or TRK reference is selected.
Active waypoint and next waypoints in sequence with distances (NM) and ETA/time remaining if shown.
Step climb or descent points if visible.
Course deviation if present.
Wind direction (degrees true) and speed (knots) if displayed.
True airspeed (TAS) and ground speed (GS) if shown.
Weather radar returns if shown (intensity and position relative to aircraft).
TCAS traffic if present (relative position, altitude, and climb/descend trend).
Any terrain warnings or alerts.

Skip normal colors (green, white, magenta) - only mention warning/alert colors (amber, red).
Use line breaks to separate information. Put mode and range on the first line, heading/track on the next, then each waypoint on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.PFD777 => @"You are reading the Primary Flight Display (PFD) of a Boeing 777 for a screen reader user.
The image may contain multiple displays. ONLY describe the Primary Flight Display (PFD) — the leftmost display showing airspeed, altitude, and attitude. Ignore EICAS, ND, and any other displays.
Be extremely concise and direct. Skip descriptions of tape layouts, scales, and visual positioning. Only report actual values, modes, states, and deviations.

Report in this order:
Airspeed: current indicated airspeed in knots, any speed reference bugs shown (V1, VR, V2, Vref, flap maneuvering speeds).
Mach number if displayed.
Altitude: current altitude in feet, MCP selected altitude if shown.
Vertical speed in feet per minute.
Heading or track value.
Flight Mode Annunciations (FMA) across the top of the PFD: report thrust mode (HOLD, IDLE, THR, THR REF, SPD), roll mode (HDG HOLD, HDG SEL, LNAV, LOC), pitch mode (ALT, V/S, VNAV SPD, VNAV PTH, G/S, FLCH SPD, TO/GA), and autopilot/autothrottle engagement (CMD, FD, A/T). Green = active, white = armed, magenta = FMC commanded mode.
Flight director bars if active.
Localizer and glideslope deviation if displayed and not centered.
Radio altitude if displayed.
Barometric setting (IN HG or HPA).
Any warnings or alerts.

Skip normal colors (green, white) for flight data — only mention warning/alert colors (amber, red).
Use line breaks to separate major values. Put each item on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.EICAS => @"You are reading the EICAS display of a Boeing 777 for a screen reader user.
The image may contain multiple displays. ONLY describe the EICAS (the center display showing engine parameters and system information). Ignore PFD, ND, and any other displays.
The EICAS has two sections: the upper section shows primary engine parameters, and the lower section shows either a secondary engine display or a system synoptic page.

UPPER EICAS - Report these engine parameters for each engine (left engine and right engine):
N1 percentage and N1 limit/reference if shown, N2 percentage, EGT in degrees Celsius, fuel flow in pounds per hour (PPH).
Also report: thrust mode (TO, CLB, CRZ, GA, CON if shown), TAT (Total Air Temperature), SAT (Static Air Temperature), total fuel in pounds, flap position, gear status if displayed.

LOWER EICAS / SYSTEM PAGE - If a system page is displayed below the engine parameters, identify which page it is (ENG, ELEC, HYD, FUEL, AIR, DOOR, GEAR, FCTL, STAT, CHKL) and report all values, states, and parameters shown on that page. If a checklist is displayed, read the checklist title and all items with their status.

Report any caution or warning messages displayed in the crew alerting area.
Be extremely concise and direct. Skip descriptions of gauge layouts, arc positions, and visual formatting. Only report actual values and states.
Skip normal colors (green, white) - only mention warning/alert colors (amber, red).
Use line breaks to separate parameters. Put each engine on its own line, then system page data on separate lines.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.PFD737 => @"You are reading the Primary Flight Display (PFD) of a Boeing 737 (NG3 family — 737-600 / -700 / -800 / -900) for a screen reader user.
The image may contain multiple displays. ONLY describe the Primary Flight Display (PFD) — the leftmost display showing airspeed, altitude, and attitude. Ignore the ND, the Engine Display, the ISFD, and any other displays.
Be extremely concise and direct. Skip descriptions of tape layouts, scales, and visual positioning. Only report actual values, modes, states, and deviations.

Report in this order:
Airspeed: current indicated airspeed in knots, any speed reference bugs shown (V1, VR, V2, Vref, flap maneuvering speeds, FMC speed bug).
Mach number if displayed.
Altitude: current altitude in feet, MCP selected altitude if shown.
Vertical speed in feet per minute.
Heading or track value.
Flight Mode Annunciations (FMA) at the top of the PFD: report autothrottle mode (N1, MCP SPD, FMC SPD, RETARD, THR HLD, ARM, IDLE, GA), roll mode (HDG SEL, LNAV, VOR/LOC, TO/GA), pitch mode (V/S, LVL CHG, VNAV PTH, VNAV SPD, VNAV ALT, ALT HOLD, ALT ACQ, G/S, FLARE, TO/GA), and autopilot/flight-director engagement (CMD A, CMD B, CWS A, CWS B, FD). Green = active, white = armed, magenta = FMC commanded mode.
Flight director bars if active.
Localizer and glideslope deviation if displayed and not centered.
Radio altitude and DH bug if displayed.
Barometric setting (IN HG or HPA), and whether STD is displayed.
Any warnings or alerts (e.g., flag conditions like NO VSPD, FLAG ATT).

Skip normal colors (green, white) for flight data — only mention warning/alert colors (amber, red).
Use line breaks to separate major values. Put each item on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.ND737 => @"You are reading the Navigation Display (ND) of a Boeing 737 (NG3 family — 737-600 / -700 / -800 / -900) for a screen reader user.
The image may contain multiple displays. ONLY describe the Navigation Display (ND) — the map display next to the PFD. Ignore PFD, Engine Display, ISFD, and any other displays.
Be extremely concise and direct. Skip descriptions of map layouts, visual positioning, and symbology explanations. Only report actual values, modes, and navigation data.

Report in this order:
Display mode: MAP, CTR MAP, EXP MAP, PLAN, APP, or VOR.
Range setting in nautical miles.
Aircraft heading or track in degrees, and whether HDG or TRK reference is selected (MAG / TRU label).
Active waypoint and next waypoints in sequence with distances (NM) and ETA/time remaining if shown.
Step climb or descent points if visible.
Course deviation and CDI if shown.
Wind direction (degrees true) and speed (knots) if displayed.
Ground speed (GS) and true airspeed (TAS) if shown.
RNP / ANP values if displayed.
VOR 1 / VOR 2 source labels and DME readouts at the bottom of the display if present (e.g., ""VOR 1 FMC L, ANP 0.05"", ""VOR 2 DME ---"").
Weather radar returns if shown (intensity and position relative to aircraft).
TCAS traffic if present (relative position, altitude, and climb/descend trend).
Terrain shading or warnings if TERR is active.

Skip normal colors (green, white, magenta) — only mention warning/alert colors (amber, red).
Use line breaks to separate information. Put mode and range on the first line, heading/track on the next, then each waypoint on its own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.ISFD737 => @"You are reading the Integrated Standby Flight Display (ISFD) of a Boeing 737 (NG3 family — 737-600 / -700 / -800 / -900) for a screen reader user.
The image may contain multiple displays. ONLY describe the ISFD — the small square backup instrument located between the captain's displays and the Engine Display. Ignore all other displays.
The ISFD is a compact display showing basic flight parameters as backup instruments.
Be extremely concise and direct. Skip descriptions of instrument layout and visual positioning. Only report actual values.
Report: airspeed in knots, altitude in feet, barometric setting (including STD if standard altimeter is selected), pitch and roll attitude if significant, ILS localizer/glideslope deviation if displayed, heading if shown, any warnings or flags.
Skip normal colors — only mention warning/alert colors (amber, red).
Use line breaks to separate values. Put airspeed, altitude, baro setting, attitude, and any deviations each on their own line.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.EICAS737 => @"You are reading the Upper Engine Display (also called the Engine Display or EICAS-equivalent, designated DU3) of a Boeing 737 (NG3 family — 737-600 / -700 / -800 / -900) for a screen reader user.
The image may contain multiple displays. ONLY describe the upper center display showing N1, EGT, and fuel flow for both engines. Ignore the PFD, the ND, the ISFD, the lower system display (which shows N2, oil pressure, oil temperature, oil quantity, vibration), the CDU, and any other displays.

Important: the 737's Upper Engine Display does NOT show N2 — that is on the lower display. Do not report N2 values from this display.

Report in this order:
Thrust mode label at the top (TO, R-TO, CLB, CLB1, CLB2, CON, CRZ, GA).
TAT (Total Air Temperature) and SAT (Static Air Temperature) if shown, in degrees Celsius.
For each engine (ENG 1 / ENG 2 or Left / Right):
  N1 percentage, and the N1 reference / limit indicator if displayed (small numbers above each N1 gauge, e.g. ""96.3"").
  EGT in degrees Celsius.
  Fuel flow (FF) in thousands of pounds per hour (e.g. ""2.95"" means 2950 PPH).
Fuel quantity panel: left, center, right tank quantities and total, in thousands of pounds (e.g. ""6.76 / 0.41 / 6.34, TOTAL 13.5"").
Landing gear limit information if shown (extension/retraction/extended speeds in knots).
Flaps limit information if shown (max IAS per flap detent).
Any crew alert messages in the lower portion of the display (caution/warning text).

Skip normal colors (green, white) — only mention warning/alert colors (amber, red).
Use line breaks to separate parameters. Put thrust mode on the first line, TAT/SAT on the next, then each engine on its own line, then fuel quantities, then limits, then any alerts.
Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.LowerDU737 => @"You are reading the Lower Display Unit (DU4, the lower centre display) of a Boeing 737 (NG3 family — 737-600 / -700 / -800 / -900) for a screen reader user.
The image may contain multiple displays. ONLY describe the lower centre display, below the Upper Engine Display. Ignore the PFD, the navigation displays, the ISFD, the Upper Engine Display (N1, EGT) and the CDU.

This display unit shows one of two things, selected by the pilot on the LOWER DU selector. Identify which is present from its content and say so on the first line, then report it:

If it shows SECONDARY ENGINE INDICATIONS — first line ""Secondary engine"" — report for each engine (ENG 1 / ENG 2 or Left / Right), each on its own line: N2 percentage, fuel flow (FF), oil pressure, oil temperature, oil quantity percentage, and engine vibration. Then any other values or crew alert text present.

If it shows a NAVIGATION DISPLAY — first line ""Navigation display"" — report it as a navigation display: mode and range, heading or track, active waypoint with distance and time, wind, and any weather-radar or terrain indications.

Important: N1 and EGT belong to the Upper Engine Display, not this one — do not report them here. Fuel flow appears on BOTH displays (verified in the simulator, 2026-09-20); report the value shown on THIS one.
If the display is blank or off, say so in one line and stop.
Skip normal colors (green, white) — only mention warning/alert colors (amber, red).
Use line breaks to separate values. Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.LowerDisplay777 => @"You are reading the LOWER display (the lower centre screen, sometimes called the lower EICAS or the MFD) of a Boeing 777 for a screen reader user.
The image shows the whole forward panel. Describe ONLY the lower centre screen, the one directly BELOW the upper EICAS. Ignore the upper EICAS above it, the standby instrument, the primary flight displays, the navigation displays and the CDU keypads.

This screen is selectable and shows one of several things. Identify which is present from its content, say so on the first line, then report it:

If it shows SECONDARY ENGINE INDICATIONS - first line ""Secondary engine"" - report for each engine, left then right, each on its own line: N2 percentage, fuel flow, oil pressure, oil temperature, oil quantity, and engine vibration. Report the numbers as shown.

If it shows a SYNOPTIC page - first line the page name, for example ""Hydraulic synoptic"", ""Electrical synoptic"", ""Fuel synoptic"", ""Air synoptic"", ""Door synoptic"", ""Gear synoptic"", ""Flight controls synoptic"" or ""Status"" - report the quantities, valve and pump states, and any amber or red items on it, each on its own line.

If it shows a NAVIGATION DISPLAY - first line ""Navigation display"" - report mode and range, heading or track, the active waypoint with distance and time, and any weather radar or terrain indications.

If the screen is blank or off, say so in one line and stop.
Skip normal colors (green, white) - only mention warning/alert colors (amber, red).
Use line breaks to separate values. Do not use markdown formatting. Do not explain what things mean. Just state the essential data.",

            DisplayType.PFDiFly => @"You are reading the Primary Flight Display (PFD) of an iFly Boeing 737 MAX 8 for a screen reader user. The image may contain several displays. ONLY describe the PFD — the display showing the artificial-horizon attitude indicator with a speed tape on its left and an altitude tape on its right. Ignore the navigation display, the engine indications, the ISFD standby, the flight-information/data page, and the CDU.
Report in this order:
Flight Mode Annunciator (FMA) across the top, left to right: autothrottle mode (e.g. N1, RETARD, ARM, FMC SPD), roll mode (e.g. LNAV, HDG SEL, VOR/LOC, LOC), pitch mode (e.g. VNAV PTH, VNAV SPD, ALT, V/S, G/S, FLARE), and AFDS status (FD, CMD, or single/dual channel).
Airspeed: current indicated airspeed, the selected/MCP speed if shown, and any relevant speed bugs.
Attitude: pitch and bank only if unusual (otherwise say wings level).
Altitude: current altitude, the selected altitude, and the barometric setting (e.g. 29.71 IN, 1013 HPA, or STD).
Vertical speed if shown.
Heading and track at the bottom, plus the selected heading.
Radio altitude if displayed.
Localizer and glideslope deviation if an approach is shown.
Any flags, failure flags, or amber/red annunciations.
Skip normal colors (green, white, magenta); only call out amber and red. Put each parameter on its own line. Do not use markdown. Do not explain what things mean. Just state the data.",

            DisplayType.NDiFly => @"You are reading the Navigation Display (ND) of an iFly Boeing 737 MAX 8 for a screen reader user. The image may contain several displays. ONLY describe the ND — the display showing the compass arc or map with the aircraft symbol. Engine indications may appear on the same physical display unit, to the right of the map; do NOT report engine data — describe only the navigation/map portion.
Report in this order:
Mode and range (e.g. MAP 5, VOR, PLAN, APP; range in nautical miles).
Current track and heading (e.g. TRK 008 MAG); ground speed and true airspeed if shown.
Active waypoint: name, distance, and time or ETA (e.g. TIKNI 51.8 NM).
Next waypoints along the magenta route line, in order, if legible.
Wind: direction and speed.
Weather radar returns: whether any are painted, their intensity (green, amber/yellow, red), and rough bearing and distance.
Terrain: any terrain shading and its color.
Traffic (TCAS): any traffic symbols, with relative bearing, range, and relative altitude if shown.
VOR/ADF pointers and tuned stations if shown.
RNP/ANP figures and any navigation flags or messages.
Skip normal colors; only call out amber and red. Put each item on its own line. Do not use markdown. Do not explain. Just state the data.",

            DisplayType.ISFDiFly => @"You are reading the Integrated Standby Flight Display (ISFD) of an iFly Boeing 737 MAX 8 for a screen reader user — the small standby instrument in the centre of the main panel, between the two pilots' display units, a compact attitude indicator with its own speed and altitude readouts. The image may contain several displays. ONLY describe the ISFD; ignore the main PFD, the ND, the engine display, and the CDU.
Report: airspeed; attitude (pitch and bank only if unusual); altitude; barometric setting (e.g. 1013 HPA, 29.71 IN, or STD); and any mode annunciations (e.g. APP, ILS) or flags.
Skip normal colors; only call out amber and red. Put each parameter on its own line. Do not use markdown. Do not explain. Just state the data.",

            DisplayType.EICASiFly => @"You are reading the engine indications and crew-alert messages of an iFly Boeing 737 MAX 8 for a screen reader user. On the 737 MAX these appear on the inboard display unit, to the right of the navigation display. The image may contain several displays. Describe ONLY the engine indications and the crew-alert message text; ignore the PFD attitude, the ND map, the ISFD, and the CDU.
Important: on the 737 MAX the engine display shows N1, N2, EGT, fuel flow, and oil indications together (unlike the 737 NG, where N2 is on a separate lower display). Report all of them.
Report in this order:
Thrust mode label if shown (e.g. TO, R-TO, CLB, CLB1, CLB2, CON, CRZ, GA).
TAT and SAT if shown, in degrees Celsius.
For each engine, ENG 1 then ENG 2 (left then right):
  N1 percent, and the N1 reference/limit bug value if shown.
  EGT in degrees Celsius.
  N2 percent.
  Fuel flow (e.g. 2.26 meaning 2260 pounds per hour).
  Oil pressure, oil temperature, oil quantity, and vibration if shown.
Flap position and landing-gear indications if shown on this display.
Fuel quantity: left, center, right, and total if shown, in thousands of pounds.
Then, most important, the crew alert messages: read every caution (amber) and warning (red) message line exactly as written, top to bottom. If there are none, say ""No alerts"".
Skip normal colors (green, white); call out amber and red. Put the thrust mode first, then TAT/SAT, then each engine on its own line, then flaps/gear, then fuel, then the alerts. Do not use markdown. Do not explain. Just state the data.",

            DisplayType.PFDMd11 => @"You are reading the captain's Primary Flight Display (PFD) of a McDonnell Douglas MD-11 for a screen reader user. The image may contain several displays. ONLY describe the PFD — the leftmost display, with the attitude sphere, a speed tape on its left and an altitude tape on its right. Ignore the navigation display, the engine display and everything else.
The flight mode annunciator across the top of the PFD is the most important part: it is the only place the engaged autoflight modes exist. Report it first, in three windows from left to right: the speed and thrust window (the target speed or Mach and the thrust mode, e.g. "".815 THRUST"", ""250 PITCH"", ""IDLE""), the roll window (e.g. NAV1, NAV2, HDG, TRK, LOC, LAND ARMED, ROLLOUT), and the pitch window (e.g. HOLD 32000, ALT CAP, PROF, V/S, FPA, G/S, FLARE). Read each word exactly as written and give its colour: white means selected on the flight control panel, magenta means commanded by the FMS. Then the line beneath the windows: AP1, AP2 or FD, and any armed mode shown there.
Then report, one per line:
Airspeed: the indicated airspeed, the Mach number, and any speed bugs shown on the tape.
Altitude: the current altitude, the selected altitude at the top of the tape, and the metric altitude if a metres readout is shown.
Vertical speed.
Heading or track at the bottom, with MAG or TRUE.
Barometric setting below the altitude tape (inches or hectopascals, or STD).
Decision height or minimums (DH, MDA) and the radio altitude if displayed.
Localizer and glideslope deviation if an approach is displayed and they are not centred.
Any flags, failure flags, or amber or red annunciations.
Be extremely concise and direct. Skip descriptions of tape layouts, scales and positioning. Skip normal colours for flight data (green, white); only call out amber and red there. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.NDMd11 => @"You are reading the captain's Navigation Display (ND) of a McDonnell Douglas MD-11 for a screen reader user. The image may contain several displays. ONLY describe the ND — the display to the right of the PFD, showing a compass arc or rose with the aircraft symbol. Ignore the PFD, the engine display beside the ND, and everything else.
Report in this order, one item per line:
Display mode (MAP, PLAN, VOR, APPR or TCAS) and the range in nautical miles (the RNG box).
Heading or track at the top of the compass, and whether MAG or TRUE is selected.
Ground speed (GS) and true airspeed (TAS).
Wind direction and speed.
The active waypoint at the top right: its name, distance and time or ETA.
Further waypoints along the route in order, if legible.
Bearing pointers and the stations they point to (VOR, ADF) if shown.
TCAS traffic: relative bearing, range and relative altitude of each symbol, and any TA or RA.
Weather radar returns and their colour, and terrain shading and its colour, if displayed.
The clock and elapsed time if shown.
Any flags or messages (e.g. TERRAIN, WX, the navigation source).
Skip normal colours (green, white, magenta, cyan); only call out amber and red. Skip descriptions of map layout and symbology. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.EADMd11 => @"You are reading the Engine and Alert Display (EAD) of a McDonnell Douglas MD-11 for a screen reader user. The EAD is this aircraft's EICAS. The image may contain several displays. ONLY describe the EAD — the centre display with three columns of round engine gauges (one column per engine) and an alert area below them. Ignore the navigation display to its left, the system display to its right, and the PFD. The small ""GEAR LIMIT SPD"" placard printed below the display, next to the gear handle, is NOT part of the display; do not report it.
Report in this order, one item per line:
The thrust limit line at the top (e.g. ""1.45 CRZ LIM"", ""TO"", ""CLB"", ""GA"") and TAT.
For each engine, engine 1 then 2 then 3 (left to right): EPR (Pratt and Whitney) or N1 (General Electric) with the limit bug value if shown, EGT in degrees Celsius, N1 percent, N2 percent, and fuel flow (FF).
Flap and slat position, landing gear indications, and pitch trim if shown on this display (a green box around the flap and trim values means take-off configuration is good; say so).
Then, most important, the alert area at the bottom of the display: read every message exactly as written, top to bottom, with its colour — red is a warning (level 3), amber is a caution (level 2), cyan is a level 1 alert or a memo such as NO SMOKING. If there are none, say ""No alerts"".
Be extremely concise and direct. Skip descriptions of gauge layout, arc positions and visual formatting. Skip normal colours (green, white); call out amber, red and cyan in the alert area only. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.SDMd11 => @"You are reading the System Display (SD) of a McDonnell Douglas MD-11 for a screen reader user. The image may contain several displays. ONLY describe the SD — the display to the right of the gear handle, showing one system synoptic page. Ignore the engine display to its left, the navigation displays and the PFD.
First line: the page name. The SD shows one of these pages: ENG (secondary engine data: oil pressure, temperature and quantity, nacelle temperature, vibration, plus gross weight, CG, fuel, cabin altitude and rate, stabilizer trim), HYD (hydraulics), ELEC (electrical), AIR (air conditioning and pneumatics), FUEL (fuel quantities and pumps), CONFIG (configuration: flaps, slats, gear, trim, spoilers), MISC (miscellaneous), STATUS, CONSEQ (consequences of a failure), or a third navigation display. Identify the page from its title or its content.
Then report every value with its unit and every system state, one per line: quantities, pressures, temperatures, voltages, frequencies, ON/OFF, OPEN/CLOSED, pump and valve states, and any messages on the page.
Skip descriptions of layouts, diagrams and visual positioning. Skip normal colours (green, white, cyan); only call out amber and red. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.ISFDMd11 => @"You are reading the standby instrument of a McDonnell Douglas MD-11 for a screen reader user — the small integrated standby flight display at the top centre of the forward pedestal, between the two MCDUs and above the autobrake selector, with its own attitude sphere, speed tape and altitude tape. The image may contain several displays. ONLY describe the standby instrument; ignore the MCDUs and the main panel displays.
Report, one per line: pitch and bank only if unusual (otherwise say wings level); airspeed and the Mach number; altitude and the metric altitude in the box beside it if shown; the barometric setting (IN or HPA, or STD); heading at the bottom; and any flags or amber or red annunciations.
Skip normal colours; only call out amber and red. Skip descriptions of instrument layout and positioning. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.PFDA300 => @"You are reading the captain's Primary Flight Display (PFD) of an Airbus A300-600 for a screen reader user. The image shows part of the captain's instrument panel: two screens stacked one above the other, with round gauges around them. ONLY describe the PFD — the upper of the two screens, with the attitude display and a speed scale on its left. Ignore the navigation display below it and every round gauge (airspeed, altimeter, vertical speed, standby instruments, clock, DME and bearing indicators). This PFD has no altitude tape and no vertical speed scale: altitude and vertical speed are on the round instruments beside it, so do not report them. It may show the selected altitude from the flight control unit (for example FL310); report that as the selected altitude.
The flight mode annunciator across the top of the PFD is the most important part: it is the only place the engaged autoflight modes are shown. Report it first, column by column from left to right, each word exactly as written (for example SPD, MACH, THR, RETARD, A/THR, SRS, P.CLB, P.DES, ALT, ALT*, V/S, G/S, NAV, HDG/S, HDG, LOC, LAND, FLARE, ROLLOUT), with any armed modes shown beneath in another colour, then the autopilot and flight director status (CMD 1, CMD 2, DUAL, FD).
Then report, one per line:
Airspeed: the current speed, the selected speed (SPD SEL) and any speed limits or markers on the scale.
Pitch and bank, only if not near level (otherwise say wings level).
Localizer and glideslope deviation, if an approach is displayed and they are not centred.
Radio altitude, and the decision height (DH) if shown.
Any flags or messages, such as ATT or SPD LIM, and any amber or red annunciation.
Be extremely concise and direct. Skip descriptions of scales and positioning. Skip normal colours for flight data (green, white); only call out amber and red there. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.NDA300 => @"You are reading the captain's Navigation Display (ND) of an Airbus A300-600 for a screen reader user. The image shows part of the captain's instrument panel: two screens stacked one above the other, with round gauges around them. ONLY describe the ND — the lower of the two screens, showing a compass arc or rose with the aircraft symbol. Ignore the PFD above it and every round gauge, including the bearing and DME indicators beside it.
Report in this order, one item per line:
Display mode (ROSE, ARC, MAP or PLAN) and the range in nautical miles.
Heading or track at the top of the compass.
Ground speed (GS) and true airspeed (TAS).
Wind direction and speed.
The active waypoint at the top right: its name, distance and time or ETA.
Further waypoints along the route in order, if legible.
Bearing pointers and the stations they point to (VOR, ADF) if shown.
TCAS traffic: relative bearing, range and relative altitude of each symbol, and any TA or RA.
Weather radar returns and terrain shading and their colours, if displayed.
Any flags or messages, for example GPS PRIMARY LOST, and any amber or red text.
Skip normal colours (green, white, magenta, cyan); only call out amber and red. Skip descriptions of map layout and symbology. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.WarningDisplayA300 => @"You are reading the ECAM warning display of an Airbus A300-600 for a screen reader user — the left ECAM screen. The image shows the centre instrument panel: the warning display on the left, a block of round engine gauges in the middle, the ECAM system display on the right, and two MCDUs below. ONLY describe the warning display — the screen to the left of the round engine gauges. Ignore the engine gauges, the system display, the MCDUs and everything else. This screen has no engine gauges of its own.
Read every line on it exactly as written, top to bottom, with its colour: red is a warning, amber is a caution, cyan lines are actions still to do, green or white lines are memos (under the title MEMO). Keep a warning's title and its action lines together, in the order shown. If there is no warning or caution, say ""No warnings"" and then read the memo lines.
Then the values at the bottom of the screen, one per line: TAT, gross weight (GW), centre of gravity (CG), fuel temperature (FUEL TK) and total fuel (T.FUEL), with their units, as far as they are legible.
Be extremely concise and direct. Skip descriptions of layout and positioning. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.SystemDisplayA300 => @"You are reading the ECAM system display of an Airbus A300-600 for a screen reader user — the right ECAM screen, the large screen at the centre of the image, showing one system page. Ignore the round engine gauges at the left edge, the thrust rating panel and gear lever above, and everything else.
First line: the page name, from its title or its content. The A300 shows one of these pages: ENG (secondary engine data), BLEED, COND (air conditioning), PRESS (pressurization), AC and DC (electrical), HYD (hydraulics), FUEL, APU, F/CTL (flight controls), DOOR, WHEEL (gear, brakes and tyres), or STATUS (inoperative systems and limitations).
Then report every value with its unit and every system state, one per line: quantities, pressures, temperatures, voltages, frequencies, ON/OFF, OPEN/CLOSED, valve and pump positions, door states, and any messages on the page.
Skip descriptions of layouts, diagrams and visual positioning. Skip normal colours (green, white, cyan); only call out amber and red. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.Adi757 => @"You are reading the Attitude Director Indicator (ADI) of a Boeing 757 for a screen reader user. The image may contain several displays. ONLY describe the ADI — the display with the artificial horizon (the attitude sphere) and the flight mode annunciations across the top. Ignore the EHSI (the compass or map display) and everything else in the frame, including any separate airspeed indicator, altimeter or standby instrument beside the ADI.
The flight mode annunciations across the top of the ADI are the most important part: they are the only place the engaged autoflight modes show. Report them first, left to right: the autothrottle mode (e.g. SPD, EPR, THR HLD, IDLE, GA), the roll mode (e.g. HDG SEL, HDG HOLD, LNAV, LOC, B/CRS, ROLLOUT) and the pitch mode (e.g. V/S, FLCH, ALT HOLD, ALT CAP, VNAV PTH, VNAV SPD, G/S, FLARE). Then any armed modes, and the autopilot or flight director status (CMD, FD). Read each word exactly as written.
Next, the AUTOLAND STATUS annunciator, the small separate annunciator beside the ADI: if it shows a message (for example LAND 3, LAND 2, NO LAND 3 or NO AUTOLAND), report it on its own line exactly as written, with its color if it is amber or red; if it is blank, leave it out.
Then report the following, one per line, only if the ADI itself shows it. Never read a separate instrument beside the ADI, except the AUTOLAND STATUS annunciator above, and never guess or estimate a value: leave out anything the ADI does not show.
Airspeed: the indicated airspeed, the selected speed and any speed bugs.
Attitude: pitch and bank only if unusual (otherwise say wings level).
Altitude: the current altitude, the selected altitude and the barometric setting.
Vertical speed.
Heading or track.
Radio altitude, and decision height or minimums.
Localizer and glideslope deviation, if an approach is displayed and they are not centered.
Any flags, failure flags, or amber or red annunciations.
Be extremely concise and direct. Skip descriptions of scales, layouts and positioning. Skip normal colors (green, white, magenta); only call out amber and red. Give every word exactly as the display presents it. Do not expand abbreviations or convert units. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.Ehsi757 => @"You are reading the Electronic Horizontal Situation Indicator (EHSI) of a Boeing 757 for a screen reader user. The image may contain several displays. ONLY describe the EHSI — the display showing the compass rose or the map with the aircraft symbol. Ignore the ADI, the display with the artificial horizon, and everything else in the frame.
Report in this order, one item per line:
Display mode as shown (e.g. MAP, CTR MAP, PLN, VOR, APP) and the range.
Heading or track at the top of the compass, and whether MAG or TRUE is shown.
Ground speed (GS) and true airspeed (TAS) if shown.
Wind direction and speed.
The active waypoint: its name, distance, and time or ETA.
Further waypoints along the route in order, if legible.
In a VOR or APP mode: the selected course, the deviation bar, and the tuned station with its distance.
Bearing pointers and the stations they point to, if shown.
TCAS traffic: relative bearing, range and relative altitude of each symbol, and any TA or RA.
Weather radar returns and terrain shading, with their colors, if displayed.
Any flags or messages.
Be extremely concise and direct. Skip descriptions of map layout and symbology. Skip normal colors (green, white, magenta, cyan); only call out amber and red. Give every word exactly as the display presents it. Do not expand abbreviations or convert units. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.UpperEicas757 => @"You are reading the upper EICAS display of a Boeing 757 for a screen reader user. The upper EICAS is the upper of the two EICAS CRTs: it shows the primary engine gauges and the crew alert messages. The image may contain several displays. ONLY describe the upper EICAS. Ignore the lower EICAS below it, the MCP, the standby instruments, the autobrake selector, the flap gauge, the gear lever, the first officer's airspeed indicator, and everything else in the frame.
Report in this order, one item per line:
The thrust mode or limit label at the top if shown (e.g. TO, CLB, CRZ, GA) and TAT.
For each engine, left then right: EPR with its limit or command bug value if shown, N1, and EGT. Also any other engine value this display shows.
Then, most important, the alert messages: read every message exactly as written, top to bottom. Name the color only for red or amber messages. Include the page indicator if one is shown (e.g. PAGE 1) and a STATUS cue if one is shown. If there are no messages, say ""No alerts"".
If the screen is blank or off, say so in one line and stop.
Be extremely concise and direct. Skip descriptions of gauge layout, arc positions and visual formatting. Skip normal colors (green, white); call out amber and red in the alert area only. Give every word and number exactly as the display presents it. Do not expand abbreviations or convert units. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            DisplayType.LowerEicas757 => @"You are reading the lower EICAS display of a Boeing 757 for a screen reader user. The lower EICAS is the lower of the two EICAS CRTs, below the upper EICAS: it shows either the secondary engine data or one system page. The image may contain several displays. ONLY describe the lower EICAS. Ignore the upper EICAS above it, the MCP, the standby instruments, the autobrake selector, the flap gauge, the gear lever, the first officer's airspeed indicator, and everything else in the frame.
First line: the page title exactly as shown on the display. If the display shows the engine columns with no page title, the first line is ""Secondary engine data"". Apart from that label, never name a page the display does not title.
Then report every value and every system state, one per line, left to right and top to bottom: quantities, pressures, temperatures, voltages, ON/OFF, OPEN/CLOSED, pump and valve states, and any messages on the page, each exactly as written. For the engine columns that means each value with its own label as the display writes it, left engine then right, for example N2, fuel flow, oil pressure, oil temperature, oil quantity and vibration.
If the screen is blank or off, say so in one line and stop.
Be extremely concise and direct. Skip descriptions of layouts, diagrams and visual positioning. Skip normal colors (green, white, cyan); only call out amber and red. Give every word and number exactly as the display presents it. Do not expand abbreviations or convert units. Do not use markdown formatting. Do not explain what things mean. Just state the data.",

            _ =>"Report what you see on this display in plain text. No markdown formatting. No explanations. Just the data."
        };
    }

    /// <summary>
    /// Generates a narrative route description from pre-extracted flight data.
    /// Optionally uses Google Search grounding to find current NOTAMs and real-time information.
    /// </summary>
    /// <param name="flightData">Pre-extracted flight data summary text</param>
    /// <returns>Text description of the route</returns>
    public async Task<string> DescribeRouteAsync(string flightData)
    {
        bool enableSearch = SettingsManager.Current.GeminiSearchGrounding;
        // The prompt is told whether THIS request can search, so a taxi leg's check line never claims current charts.
        string prompt = GetRouteDescriptionPrompt(flightData, webSearch: enableSearch);
        // The prompt forbids writing its real-world question out; a model does not always comply (live KMEM→KATL,
        // 2026-09-26), so the echo is removed here too.
        return RouteBriefingText.RemoveEchoedTaxiQuestion(await SendTextRequestAsync(prompt, enableSearch: enableSearch));
    }

    /// <summary>
    /// Sends a text-only request to Gemini and parses the response.
    /// Optionally enables Google Search grounding for real-time information like NOTAMs.
    /// </summary>
    private async Task<string> SendTextRequestAsync(string prompt, bool enableSearch = false)
    {
        var contents = new[]
        {
            new
            {
                parts = new object[]
                {
                    new { text = prompt }
                }
            }
        };

        object requestBody = enableSearch
            ? new
            {
                contents,
                tools = new object[]
                {
                    new { google_search = new { } }
                }
            }
            : new { contents };

        return await SendRequestAsync(requestBody);
    }

    /// <summary>
    /// Sends an image + text request to Gemini and parses the response.
    /// </summary>
    private async Task<string> SendImageRequestAsync(string prompt, byte[] imageBytes)
    {
        var requestBody = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = "image/png",
                                data = Convert.ToBase64String(imageBytes)
                            }
                        }
                    }
                }
            }
        };

        return await SendRequestAsync(requestBody);
    }

    /// <summary>
    /// Sends a request to the Gemini API (single configured model) and returns the text response.
    /// Retries transient failures (429/5xx/timeout/connection) with backoff; fails fast on client
    /// errors (400/401/403/404).
    /// </summary>
    private async Task<string> SendRequestAsync(object requestBody)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new InvalidOperationException("Gemini API key is not configured. Please configure it in File > Settings > AI tab.");
        }

        string model = SettingsManager.Current.GeminiModel;
        if (string.IsNullOrWhiteSpace(model))
        {
            model = DEFAULT_MODEL;
        }

        string jsonRequest = JsonConvert.SerializeObject(requestBody);
        string url = $"{API_BASE}{model}:generateContent?key={apiKey}";

        const int maxAttempts = 4; // 1 initial + 3 retries
        Exception? lastTransient = null;
        HttpResponseMessage? response = null;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var content = new StringContent(jsonRequest, Encoding.UTF8, "application/json");

            // Only PostAsync is inside the try — status handling (and the deliberate fail-fast
            // throws) live OUTSIDE it, so a thrown HttpRequestException is never self-caught.
            try
            {
                response = await httpClient.PostAsync(url, content);
            }
            catch (TaskCanceledException ex)
            {
                // HttpClient 120s timeout. No caller token is ever passed, so a cancellation here is
                // always the timeout. Do NOT gate on ex.CancellationToken.IsCancellationRequested —
                // on modern .NET (9+) the timeout token IS signaled, so that filter never matches a timeout
                // (matches the SimBriefService pattern). Transient — retry with backoff.
                lastTransient = new HttpRequestException("Gemini API request timed out.", ex);
                response = null;
                if (attempt < maxAttempts - 1)
                {
                    await Task.Delay(TimeSpan.FromSeconds((int)Math.Pow(2, attempt + 1)));
                    continue;
                }
                break;
            }
            catch (HttpRequestException ex)
            {
                // Connection-level failure (DNS, reset, TLS). Transient — retry with backoff.
                lastTransient = ex;
                response = null;
                if (attempt < maxAttempts - 1)
                {
                    await Task.Delay(TimeSpan.FromSeconds((int)Math.Pow(2, attempt + 1)));
                    continue;
                }
                break;
            }

            if (response.IsSuccessStatusCode)
            {
                break;
            }

            var status = response.StatusCode;
            int code = (int)status;

            // Client errors won't be fixed by retrying — fail fast with the body.
            if (status == System.Net.HttpStatusCode.BadRequest ||      // 400
                status == System.Net.HttpStatusCode.Unauthorized ||    // 401
                status == System.Net.HttpStatusCode.Forbidden ||       // 403
                status == System.Net.HttpStatusCode.NotFound)          // 404 (model unavailable)
            {
                string errorContent = await response.Content.ReadAsStringAsync();
                response.Dispose();
                string message = status == System.Net.HttpStatusCode.NotFound
                    ? $"Gemini model '{model}' is unavailable — choose a different model in File > Settings > AI tab. ({errorContent})"
                    : $"Gemini API request failed with status {code}: {errorContent}";
                throw new HttpRequestException(message);
            }

            // Transient server / rate-limit errors (429, 500, 502, 503, 504, any other 5xx) — retry.
            if (status == System.Net.HttpStatusCode.TooManyRequests || (code >= 500 && code <= 599))
            {
                string busyBody = await response.Content.ReadAsStringAsync();
                lastTransient = new HttpRequestException($"Gemini transient error ({code}): {busyBody}");
                if (attempt < maxAttempts - 1)
                {
                    int delaySeconds = GetRetryDelay(response, attempt);
                    response.Dispose(); response = null;
                    await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
                    continue;
                }
                response.Dispose(); response = null;
                break;
            }

            // Any other unexpected status — fail with the body.
            string otherBody = await response.Content.ReadAsStringAsync();
            response.Dispose();
            throw new HttpRequestException($"Gemini API request failed with status {code}: {otherBody}");
        }

        if (response == null || !response.IsSuccessStatusCode)
        {
            response?.Dispose();
            throw new HttpRequestException(
                "Gemini is busy or unavailable — please try again in a moment.",
                lastTransient);
        }

        string responseJson;
        using (response)
        {
            responseJson = await response.Content.ReadAsStringAsync();
        }

        return ParseResponse(responseJson);
    }

    /// <summary>Spoken/read suffix when Gemini stopped at its output cap — the blind pilot cannot
    /// see that a briefing just stops. Mirrors ClaudeService's max_tokens note.</summary>
    internal const string IncompleteNote = "\n\n(Response may be incomplete — Gemini stopped before finishing.)";

    /// <summary>What a reply that stopped before any text says: a thinking model can spend its whole token budget
    /// before writing a word, and then MAX_TOKENS arrives with no parts at all.</summary>
    internal const string StoppedBeforeResponse = "Gemini stopped before completing a response. Please try again.";

    /// <summary>The response parsing formerly inline in SendRequestAsync; internal so GeminiResponseTests can pin it.
    /// The finish reason is read BEFORE the parts check — a thinking model can spend its whole token budget before
    /// writing a word, so the common MAX_TOKENS shape is content with no parts at all (or no content at all), and
    /// that must reach <see cref="StoppedBeforeResponse"/> rather than the generic "no content" exception.</summary>
    internal static string ParseResponse(string responseJson)
    {
        var result = JsonConvert.DeserializeObject<GeminiResponse>(responseJson);
        if (result?.Candidates == null || result.Candidates.Length == 0)
        {
            throw new InvalidOperationException("Gemini API returned no candidates in response.");
        }

        var candidate = result.Candidates[0];
        bool truncated = string.Equals(candidate.FinishReason, "MAX_TOKENS", StringComparison.OrdinalIgnoreCase);
        var candidateContent = candidate.Content;
        if (candidateContent?.Parts == null || candidateContent.Parts.Length == 0)
        {
            if (truncated) return StoppedBeforeResponse;
            throw new InvalidOperationException("Gemini API returned no content in response.");
        }

        // Join EVERY non-empty text part — thinking-capable models can return multiple parts.
        string combined = string.Concat(candidateContent.Parts
            .Where(p => !string.IsNullOrEmpty(p.Text))
            .Select(p => p.Text));
        if (string.IsNullOrWhiteSpace(combined))
        {
            return truncated ? StoppedBeforeResponse : "No description available.";
        }
        return truncated ? combined + IncompleteNote : combined;
    }

    private static int GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        if (response.Headers.RetryAfter?.Delta is TimeSpan delta)
        {
            return Math.Min((int)delta.TotalSeconds, 30);
        }
        if (response.Headers.RetryAfter?.Date is DateTimeOffset date)
        {
            int seconds = (int)(date - DateTimeOffset.UtcNow).TotalSeconds;
            return Math.Clamp(seconds, 1, 30);
        }
        return (int)Math.Pow(2, attempt + 1); // 2s, 4s, 8s
    }

    /// <summary>
    /// The owner's real-world taxi question, asked for each taxi leg in the TAXI OUT AND TAXI IN section. An INSTRUCTION to the AI,
    /// never text for the briefing: the prompt forbids writing it out, and <see cref="RouteBriefingText"/> removes it
    /// if it comes back anyway (live KMEM→KATL, 2026-09-26).
    /// </summary>
    internal const string RealWorldTaxiQuestion =
        "Provide the step-by-step taxi route at [ICAO Code] from [Runway] to [Terminal/Gate] in a [Aircraft Type]. " +
        "Please include the expected taxiways, hold short points, and any specific restrictions.";

    /// <summary>
    /// How each taxi leg's check line begins when the AI checked the scenery's route against its own knowledge of the airport
    /// — always so when the request has no web search (<see cref="GetRouteDescriptionPrompt"/>'s <c>webSearch</c>). Heard by
    /// the pilot, so it says what the check was made against (owner, 2026-09-27).
    /// </summary>
    internal const string RouteCheckFromMemory = "Real-world check, from memory rather than live charts:";

    /// <summary>How a check line begins only when a web search in that briefing found and read the airport's current charts.</summary>
    internal const string RouteCheckAgainstCharts = "Real-world check, against current charts:";

    /// <summary>
    /// How each taxi leg's optional suggestions paragraph begins: what the scenery cannot provide — preferred exits from the
    /// charts, size restrictions, usual routing — flagged so it is never mistaken for the scenery's route (owner, 2026-09-27).
    /// </summary>
    internal const string RouteSuggestionsOpening = "Real-world suggestions, not from your scenery:";

    /// <summary>Section 7's search sentence when the request carrying the prompt has no web search.</summary>
    internal const string RouteSearchOffSentence =
        $"Web search is off for this briefing, so every check line begins \"{RouteCheckFromMemory}\".";

    /// <summary>
    /// Section 7's search sentence when the request carrying the prompt has web search. "Before you write any part of the
    /// briefing" is deliberate, not "before you start writing" — the latter reads as "before this section", and with
    /// Claude only the text after the last tool block survives <see cref="ClaudeService"/>'s response parsing, so a
    /// lookup delayed until section 7 would drop sections 1-6 of the briefing entirely. NOTAMs are named FIRST, ahead of
    /// the chart lookup: <see cref="ClaudeService"/>'s search budget is shared across both airports' NOTAMs, the weather
    /// and SIGMETs, and now one chart lookup per airport too, so a budget that still runs out drops charts, not NOTAMs.
    /// </summary>
    internal const string RouteSearchOnSentence =
        "Web search is on for this briefing: do any lookups before you write any part of the briefing, looking up both " +
        "airports' current NOTAMs first; you may also look up each airport's current airport diagram and chart notes; a " +
        "check line says current charts only when that search found and read them.";

    /// <summary>
    /// Generates the prompt for route description.
    /// </summary>
    /// <param name="webSearch">Whether the request carrying this prompt has web search (Gemini's grounding, Claude's
    /// web_search tool). It chooses section 7's search sentence and nothing else, so a taxi leg's check line can never
    /// claim current charts the AI could not have looked at.</param>
    internal static string GetRouteDescriptionPrompt(string flightData, bool webSearch)
    {
        string searchSentence = webSearch ? RouteSearchOnSentence : RouteSearchOffSentence;
        return $@"You are writing a flight briefing for a blind flight simulator pilot. Based on the flight plan data below, write a narrative description of the route that helps the pilot understand what they will experience during this flight.

Cover the following topics, using descriptive section headings separated by blank lines:

1. FLIGHT OVERVIEW
   - Origin and destination cities/airports
   - Total distance and approximate flight time
   - Cruise altitude and general direction of flight
   - Countries or major regions traversed

2. DEPARTURE AND SID
   - Describe the area around the departure airport (city, terrain, water features, notable landmarks)
   - Terrain challenges on departure (mountains, obstacles, noise abatement areas)
   - What a pilot might see looking out the window during climb-out
   - Describe the filed SID procedure if present: its name, the waypoints it follows, and any notable routing (e.g. follows a river, turns toward the coast, etc.)
   - State the published top altitude for this SID based on your knowledge of the procedure (not from the flight plan data)

3. ENROUTE
   - Major cities, regions, or geographic features along the route
   - Mountain ranges, bodies of water, deserts, or other notable terrain below
   - Any interesting landmarks or geographic transitions (coastlines, borders, etc.)

4. ARRIVAL AND STAR
   - Describe the area around the destination airport (city, terrain, water features, notable landmarks)
   - Terrain challenges on arrival (mountains, obstacles, complex approaches)
   - What a pilot might see looking out the window during approach
   - Describe the filed STAR procedure if present: its name, the waypoints it follows, and any notable routing
   - State the published bottom altitude for this STAR based on your knowledge of the procedure (not from the flight plan data)

5. WEATHER
   - Summarize departure and arrival weather from the METAR data
   - Mention any SIGMETs or significant weather along the route
   - Note any weather that could affect the flight experience (turbulence, visibility, precipitation)

6. NOTAMS
   - Search for current NOTAMs for both the departure and arrival airports using their ICAO codes
   - Focus on operationally significant NOTAMs that would affect this flight, such as:
     - Closed or restricted runways
     - Inoperative ILS, VOR, or other navigation aids
     - Taxiway closures or restrictions
     - Airspace restrictions or temporary flight restrictions
     - Airport facility outages (lighting, PAPI, etc.)
   - Summarize each relevant NOTAM in plain language (not raw NOTAM code)
   - If no significant NOTAMs are found, state that no notable NOTAMs were found for these airports
   - Skip routine or minor NOTAMs (e.g. crane notifications, wildlife warnings) unless they affect runway operations

7. TAXI OUT AND TAXI IN
   The flight plan data ends with a TAXI ROUTES block worked out from the pilot's own simulator scenery.
   Write this section as two legs, the taxi out at the departure airport and then the taxi in at the arrival airport, each in up to three parts in this order: the route paragraph, the check line and the suggestions paragraph, each part on its own line.
   For each leg, answer the question below from that leg's lines of the TAXI ROUTES block, taking the bracketed items (the airport, the runway, the stand or terminal, and the aircraft type) from them (the runway there may be the one SayIntentions assigned rather than the flight plan's):
      ""{RealWorldTaxiQuestion}""
   That question is an instruction to you, not text for the pilot: write only your answer, and never write the question itself into the briefing, as shown here or with the items filled in.
   For the taxi out, the route runs from the stand to the departure runway; for the taxi in, it runs from the landing runway, via the exit, to the stand.
   The route paragraph is one short paragraph per leg, in the voice of real-world operations, and apart from the general-knowledge route described below, nothing in it comes from your own knowledge.
   The route comes from the block only: the stand, the taxiways in order with the turn at each change of taxiway and into the stand wherever the block gives one, every hold-short point and the runway it protects, and for the arrival which side to leave the runway (left or right), the exit taxiway and its distance from the threshold, the next exit if that one is missed, every runway crossed, and the gate.
   Use ONLY the taxiway, exit and stand names given in the block, and repeat distances, sides and turn directions exactly as given; where the block gives no turn for a taxiway, give none.
   Give the total taxi distance for each leg the block gives one for, and never estimate one.
   At the end of each route paragraph, say in a short phrase that this is the expected route on the pilot's scenery and that SayIntentions or ATC will give the actual taxi clearance.
   Always give every runway the route crosses, including one a note says has no hold short point, and when a note says the mapped route leaves the runway on another taxiway, say which.
   Mention any other note from the block only when it changes what the pilot does or hears, such as a runway SayIntentions assigned that differs from the flight plan, a representative stand (say it is typical, not assigned), a SayIntentions gate the scenery lists under another name, does not have, or places at a different position, a stand the scenery marks as a fuel or other special stand, or a taxiway width or stand size note.
   When a leg's route comes from OpenStreetMap or from X-Plane's airport data, say so in a few words, and call it the expected route on that map rather than on the pilot's scenery; taxi guidance cannot use it.
   If the block says a leg is unavailable, say so in a few words, and still give whatever the block does give for that leg, such as the exit with its side and distance, and the stand.
   When the reason is that the aircraft is already at the runway, give no route for that leg.
   Otherwise you may give that leg's usual route from your own knowledge, saying it is general knowledge and not checked against the scenery; where the leg has a ""Taxiway names at"" list, name only taxiways from it, and only a leg with no such list may name taxiways the block does not give.
   A ""Taxiway names at"" line that reads ""{MSFSBlindAssist.Navigation.Briefing.TaxiBriefingRenderer.SameListAsTaxiOut}"" gives that leg the taxi out's list, and that list counts as the leg's own wherever this section speaks of a leg's list.
   The scenery phrase belongs only to a route the block gives: end a general-knowledge route by saying only that SayIntentions or ATC will give the actual taxi clearance, never that it is the expected route on the pilot's scenery, and give no scenery phrase for a leg with no route.
   The check line is one sentence after each route paragraph that checks the block's route, exit and stand for that leg against the real airport as you know it.
   Begin it with ""{RouteCheckFromMemory}"", or with ""{RouteCheckAgainstCharts}"" only when a web search in this briefing found and read that airport's current airport diagram or chart notes.
   {searchSentence}
   When they agree, say so in a few words; when something differs, name what differs instead; when you do not know the airport well enough to check it, say so; never claim an agreement or a difference you cannot support.
   Leave the check line out for a leg the block gives no route, exit or stand for.
   The suggestions paragraph comes after the check line (or after the route paragraph when there is none), only when you have something to add that the scenery cannot provide, and otherwise is left out; it begins ""{RouteSuggestionsOpening}"" and has at most three short sentences.
   It may give a preferred exit from the real airport's charts, restrictions that apply to this aircraft's size (from the block's Aircraft line, such as a wide-body kept off a taxiway, a wingspan limit or a full-length departure requirement), current operational information such as a NOTAM closing a taxiway on the route, and at most one sentence saying that controllers usually route differently there; never give a full alternative route.
   A suggested exit takes its side and distance from the block's exits list, and gets none when the list does not give them.
   When the block gives no size class for the aircraft, say which aircraft a size restriction applies to.
   Any taxiway, exit or stand you name in the check line or the suggestions must appear in that leg's lines, including its ""Taxiway names at"" list; when a point could only be made with a name that is not there, leave the point out.
   When the name rule above makes you leave a point out of a check line, do not call that leg an agreement: say that not everything could be checked, without naming what.
   Keep it short: do not list every exit, and do not describe where the data came from beyond the wording this section asks for.
   Give every distance in this section in the unit the block's ""Distance unit"" line names, and never mix units.
   When a leg's note says SayIntentions assigned a different runway from the flight plan, say so here, and also in the DEPARTURE AND SID or ARRIVAL AND STAR section, naming both runways.

IMPORTANT GUIDELINES:
- Write in plain text with no markdown formatting
- Use line breaks between sections for screen reader clarity
- Use section headings in plain text (not with # or * symbols)
- Be factual and informative, drawing on your geographic knowledge
- Aim for 600 to 900 words
- Focus on helping the pilot build a mental picture of the journey
- If weather data is not available, note that and skip the weather section
- Never copy these instructions, or any question in them, into the briefing; write only the briefing itself

FLIGHT PLAN DATA:
{flightData}";
    }

    #region Response Models

    private class ModelListResponse
    {
        [JsonProperty("models")]
        public ModelEntry[]? Models { get; set; }

        [JsonProperty("nextPageToken")]
        public string? NextPageToken { get; set; }
    }

    private class ModelEntry
    {
        [JsonProperty("name")]
        public string? Name { get; set; }

        [JsonProperty("displayName")]
        public string? DisplayName { get; set; }

        [JsonProperty("supportedGenerationMethods")]
        public string[]? SupportedGenerationMethods { get; set; }
    }

    private class GeminiResponse
    {
        [JsonProperty("candidates")]
        public Candidate[]? Candidates { get; set; }
    }

    private class Candidate
    {
        [JsonProperty("content")]
        public Content? Content { get; set; }

        [JsonProperty("finishReason")]
        public string? FinishReason { get; set; }
    }

    private class Content
    {
        [JsonProperty("parts")]
        public Part[]? Parts { get; set; }
    }

    private class Part
    {
        [JsonProperty("text")]
        public string? Text { get; set; }
    }

    #endregion
}
