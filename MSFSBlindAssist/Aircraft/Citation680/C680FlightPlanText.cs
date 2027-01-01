using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The MFD map pane's Flight Plan Text inset as Alt+S lines, from the MFD agent's pane() reply
/// (its <c>fpl</c> part). The values are the screen's own text; this only words them, one line per
/// row in the screen's column order: name, course (DTK), distance, altitude, fuel, time (ETE),
/// arrival (ETA). Pure, so it is testable without the aircraft.
/// </summary>
public static class C680FlightPlanText
{
    /// <summary>The agent's reading of the inset (JSON names as the agent writes them).</summary>
    public sealed class Inset
    {
        public bool inset { get; set; }
        public bool cum { get; set; }
        public bool offroute { get; set; }
        public List<Row>? rows { get; set; }
    }

    public sealed class Row
    {
        public string? kind { get; set; }
        public string? name { get; set; }
        public bool active { get; set; }
        public bool heading { get; set; }
        public string? dtk { get; set; }
        public string? dis { get; set; }
        public string? fuel { get; set; }
        public string? ete { get; set; }
        public string? eta { get; set; }
        public Altitude? alt { get; set; }
    }

    public sealed class Altitude
    {
        public string? kind { get; set; }
        public string? l1 { get; set; }
        public string? l2 { get; set; }
        public bool cyan { get; set; }
        public bool edited { get; set; }
        public bool invalid { get; set; }
    }

    /// <summary>
    /// What Alt+S says when the map shows and its inset is not Flight Plan Text. With the map already on
    /// the pane, MFD Home's map button reads "Map Settings" (measured 2026-12-11, GTC 2).
    /// </summary>
    public const string OffLine =
        "Flight Plan Text is off. To turn it on, on the MFD touchscreen press Home, Map Settings, the Inset Window tab, then Flight Plan Text.";

    /// <summary>The inset's lines: a heading, an offroute line when shown, then one line per row.</summary>
    public static List<string> Compose(Inset? fpl)
    {
        if (fpl == null || !fpl.inset) return new List<string> { OffLine };
        var lines = new List<string>
        {
            fpl.cum ? "Flight Plan Text, cumulative distance and time" : "Flight Plan Text, leg distance and time"
        };
        if (fpl.offroute) lines.Add("Offroute direct to");
        int before = lines.Count;
        foreach (var row in fpl.rows ?? new List<Row>())
        {
            string line = RowLine(row, fpl.cum);
            if (line.Length > 0) lines.Add(line);
        }
        if (lines.Count == before) lines.Add("No flight plan legs");
        return lines;
    }

    /// <summary>
    /// The inset's lines Enter may expand or collapse: its segment rows (an airway, "Airway – V611.CIM (collapsed)";
    /// Enroute), as <see cref="RowLine"/> words them. The touchscreen's Flight Plan page lists the same segment by
    /// the same text, and pressing it opens its options; whether those hold an Expand option is the options' own
    /// answer (an airway's do, Enroute's do not).
    /// </summary>
    public static List<string> ExpandableLines(Inset? fpl)
    {
        if (fpl == null || !fpl.inset) return new List<string>();
        return (fpl.rows ?? new List<Row>())
            .Where(r => r.kind == "segment")
            .Select(r => RowLine(r, fpl.cum)).Where(s => s.Length > 0).ToList();
    }

    /// <summary>"KEKAD, active leg: course 214°, distance 12.3 NM, altitude at 5000 feet, fuel 2300 LB, time 04:12, arrival 14:05".</summary>
    public static string RowLine(Row row, bool cumulative)
    {
        string name = Value(row.name);
        if (row.kind != "leg") return name;   // a segment (Enroute, an airway) or approach heading row has no data
        var fields = new List<string>();
        Add(fields, row.heading ? "heading" : "course", row.dtk);
        Add(fields, cumulative ? "total distance" : "distance", row.dis);
        string alt = AltitudeWords(row.alt);
        if (alt.Length > 0) fields.Add("altitude " + alt);
        Add(fields, "fuel", row.fuel);
        Add(fields, cumulative ? "total time" : "time", row.ete);
        Add(fields, "arrival", row.eta);
        string head = name.Length > 0 ? name : "Leg";
        if (row.active) head += ", active leg";
        return fields.Count == 0 ? head : head + ": " + string.Join(", ", fields);
    }

    /// <summary>
    /// A leg's altitude as the WT G3000 v2 source means it ([C680-29]): at / at or above / at or below /
    /// between (line 2 the lower bound) are constraints, a number with no constraint is VNAV's
    /// prediction; a constraint not cyan is published but not designated.
    /// </summary>
    public static string AltitudeWords(Altitude? alt)
    {
        if (alt == null) return "";
        string l1 = AltitudeValue(alt.l1), l2 = AltitudeValue(alt.l2);
        if (l1.Length == 0) return "";
        string words = alt.kind switch
        {
            "at" => "at " + l1,
            "atorabove" => "at or above " + l1,
            "atorbelow" => "at or below " + l1,
            "between" => "between " + (l2.Length > 0 ? l2 : "unknown") + " and " + l1,
            _ => "predicted " + l1,
        };
        bool constraint = alt.kind is "at" or "atorabove" or "atorbelow" or "between";
        if (constraint && !alt.cyan) words += ", not designated";
        if (alt.edited) words += ", edited";
        if (alt.invalid) words += ", invalid";
        return words;
    }

    /// <summary>"5000FT" / "5000 FT" → "5000 feet", "FL250" → "flight level 250", blank underscores → "".</summary>
    public static string AltitudeValue(string? text)
    {
        string t = Value(text);
        t = Regex.Replace(t, @"\s*FT$", "").Trim();
        if (t.Length == 0) return "";
        var fl = Regex.Match(t, @"^FL\s*(\d+)$");
        if (fl.Success) return "flight level " + fl.Groups[1].Value;
        return Regex.IsMatch(t, @"^FL\b") ? "" : t + " feet";
    }

    private static void Add(List<string> fields, string label, string? value)
    {
        string v = Value(value);
        if (v.Length > 0) fields.Add(label + " " + v);
    }

    /// <summary>
    /// The screen's text with its blank-field underscores ("____ NM", "__:__") taken as no value and the
    /// G3000's slashed zero (a combining U+0338 after each 0, "RW0̸1L", measured 2026-12-11) as a plain 0.
    /// </summary>
    private static string Value(string? text)
    {
        string t = Regex.Replace((text ?? "").Replace("̸", ""), @"\s+", " ").Trim();
        if (t.Length == 0 || t.Contains('_')) return "";
        return t;
    }
}
