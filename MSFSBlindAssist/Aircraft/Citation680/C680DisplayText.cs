using System.Text.Json;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// What a touchscreen window's Display and Top strip stops read, worded from the MFD and PFD agents' replies
/// (coherent-c680-mfd-agent.js <c>navBar()</c> and <c>pane()</c>, coherent-c680-pfd-agent.js <c>extras()</c>)
/// and the GTC agent's <c>displayPane()</c>. The values are the screen's own text; this only cleans and words
/// them. Pure, so it is testable without the aircraft.
/// </summary>
public static class C680DisplayText
{
    /// <summary>One read of a display: its lines, the part a touchscreen page can scroll (the MFD agent's
    /// <c>scroll</c>, "FlightPlanTextInset"; "" when nothing on it scrolls), that part's own lines (what a
    /// scroll reads back), and the lines Enter can expand (an airway), by their text.</summary>
    public sealed record Read(List<string> Rows, string ScrollPart, List<string> ScrollRows, List<string> Expandable)
    {
        /// <summary>The range the pane shows ("Range rings: 6 NM, 12 NM"), "" with none: what a map knob turn changes.</summary>
        public string Range { get; init; } = "";

        public static Read Empty { get; } = new(new List<string>(), "", new List<string>(), new List<string>());
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed class BarReply
    {
        public bool ok { get; set; }
        public List<Field>? fields { get; set; }
    }

    private sealed class Field
    {
        public string? title { get; set; }
        public string? value { get; set; }
    }

    private sealed class RowsReply
    {
        public bool ok { get; set; }
        public List<string>? rows { get; set; }
    }

    private sealed class PfdReply
    {
        public bool ok { get; set; }
        public List<string>? rows { get; set; }
        public bool? preselectSet { get; set; }
        public string? metricAlt { get; set; }
        public string? metricPreselect { get; set; }
    }

    private sealed class PaneReply
    {
        public bool ok { get; set; }
        public string? pane { get; set; }
    }

    /// <summary>The value said for a field the screen shows blank (a run of underscores).</summary>
    public const string Blank = "none";

    /// <summary>The top strip's lines: "GS: 0 KT", "DTK: none", "ETA: 14:05 UTC". Empty when the MFD did not answer.</summary>
    public static List<string> TopStrip(string? agentJson)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(agentJson)) return lines;
        try
        {
            var r = JsonSerializer.Deserialize<BarReply>(agentJson, Json);
            if (r is not { ok: true }) return lines;
            foreach (var f in r.fields ?? new List<Field>())
            {
                string title = Clean(f.title);
                if (title.Length == 0) continue;
                string value = Clean(f.value);
                lines.Add($"{title}: {(value.Length == 0 ? Blank : value)}");
            }
        }
        catch (JsonException) { }
        return lines;
    }

    /// <summary>The PFD agent's lines, cleaned. Empty when the PFD did not answer.</summary>
    public static List<string> PfdExtras(string? agentJson)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(agentJson)) return lines;
        try
        {
            var r = JsonSerializer.Deserialize<RowsReply>(agentJson, Json);
            if (r is not { ok: true }) return lines;
            foreach (var row in r.rows ?? new List<string>())
            {
                string t = Clean(row);
                if (t.Length > 0) lines.Add(t);
            }
        }
        catch (JsonException) { }
        return lines;
    }

    /// <summary>
    /// A PFD Display stop: the readout's rows, then the PFD agent's lines. While the PFD draws dashes in its preselect
    /// box (the agent's <c>preselectSet</c> false: no preselect since power-up, the SimVar still 0) the readout's
    /// preselect row says <see cref="C680PfdReadout.PreselectNotSet"/>, as the screen. While the PFD's Meters Overlay
    /// shows the altitude and the preselect in metres (the agent's <c>metricAlt</c>, <c>metricPreselect</c>: the
    /// screen's own text, "13108 M"), each follows its row: "Metric altitude: 13108 M", "Metric preselect: 13106 M".
    /// </summary>
    public static List<string> PfdDisplay(IEnumerable<string> readoutRows, string? agentJson)
    {
        PfdReply? reply = null;
        if (!string.IsNullOrWhiteSpace(agentJson))
        {
            try { reply = JsonSerializer.Deserialize<PfdReply>(agentJson, Json); }
            catch (JsonException) { }
            if (reply is not { ok: true }) reply = null;
        }
        bool notSet = reply?.preselectSet == false;
        string metricAlt = Clean(reply?.metricAlt), metricPreselect = Clean(reply?.metricPreselect);
        var lines = new List<string>();
        foreach (string r in readoutRows)
        {
            bool preselect = C680PfdReadout.IsPreselectRow(r);
            lines.Add(notSet && preselect ? C680PfdReadout.PreselectNotSet : r);
            if (metricAlt.Length > 0 && C680PfdReadout.IsAltitudeRow(r)) lines.Add(MetricAltitudePrefix + metricAlt);
            if (metricPreselect.Length > 0 && preselect) lines.Add(MetricPreselectPrefix + metricPreselect);
        }
        lines.AddRange(PfdExtras(agentJson));
        return lines;
    }

    /// <summary>The Meters Overlay's indicated altitude row, before the screen's text.</summary>
    public const string MetricAltitudePrefix = "Metric altitude: ";

    /// <summary>The Meters Overlay's selected altitude row, before the screen's text.</summary>
    public const string MetricPreselectPrefix = "Metric preselect: ";

    /// <summary>
    /// Which MFD half a touchscreen drives, from the GTC agent's <c>displayPane()</c> ("LeftMfd" → "left",
    /// "RightMfd" → "right"); null when it drives no MFD half or did not answer.
    /// </summary>
    public static string? MfdSide(string? agentJson)
    {
        if (string.IsNullOrWhiteSpace(agentJson)) return null;
        try
        {
            var r = JsonSerializer.Deserialize<PaneReply>(agentJson, Json);
            string pane = r is { ok: true } ? r.pane ?? "" : "";
            if (pane.IndexOf("Mfd", StringComparison.OrdinalIgnoreCase) < 0) return null;
            if (pane.StartsWith("Left", StringComparison.OrdinalIgnoreCase)) return "left";
            if (pane.StartsWith("Right", StringComparison.OrdinalIgnoreCase)) return "right";
        }
        catch (JsonException) { }
        return null;
    }

    /// <summary>
    /// The screen's text as said: the G3000's slashed zero (U+0338 after a 0) as a plain 0, a blank field (a run
    /// of underscores, "__:__", "__._ NM", "___°") as "none", a time's split pieces ("14 : 05") joined.
    /// </summary>
    public static string Clean(string? text)
    {
        string t = (text ?? "").Replace("̸", "");
        t = Regex.Replace(t, @"_+(?:\s*[.:]\s*_+)*(?:\s*(?:NM|KT|FT|UTC|LCL|°))?", Blank);
        t = Regex.Replace(t, @"(\d)\s+:\s*(\d)", "$1:$2");
        t = Regex.Replace(t, @"\s+°", "°");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    /// <summary>What a scroll that changed nothing says, by why (the window's Page Up / Page Down).</summary>
    public static string NothingScrolls => "Nothing on this display scrolls";

    /// <summary>The list was already at that end: the arrow is shown but disabled.</summary>
    public static string AtEnd(int dir) => dir < 0 ? "Already at the top" : "Already at the bottom";
}
