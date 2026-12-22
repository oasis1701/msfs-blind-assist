using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MSFSBlindAssist.Aircraft.A220;

/// <summary>
/// The A220's flight plan as the FMS itself holds it: the display agent's <c>plan()</c>
/// answer, built from the aircraft's "A220.Flight Plan Update" store (the data the ROUTE
/// pages draw from). It carries the WHOLE route — the screen shows eight legs a page —
/// and, while a modification is pending, the active plan and the modified one side by
/// side, which is what lets the app say what an edit removes before EXEC.
///
/// Read-only: every edit still goes through the FMS's own handlers. A copy that is not
/// whole (<see cref="Snapshot.whole"/> false) or stale is never shown as a route.
/// Leg <c>i</c> is the aircraft's own leg index. Pure; pinned by A220FlightPlanTests on
/// plans captured live (EGLL to EGCC, 2026-12-06).
/// </summary>
internal static class A220FlightPlan
{
    internal sealed class Snapshot
    {
        public bool ok { get; set; }
        public bool whole { get; set; }
        public double ageMs { get; set; } = -1;
        /// <summary>The plan the FMS pages show: 0 active, 1 secondary, 2 modified.</summary>
        public int? selected { get; set; }
        public Plan? active { get; set; }
        public Plan? secondary { get; set; }
        public Plan? modified { get; set; }

        /// <summary>Usable: whole, and heard from within the last five seconds.</summary>
        [JsonIgnore] public bool Usable => ok && whole && ageMs >= 0 && ageMs < 5000;
    }

    internal sealed class Plan
    {
        public string? callsign { get; set; }
        public string? origin { get; set; }
        public string? destination { get; set; }
        public string? alternate { get; set; }
        public string? rwy { get; set; }
        public string? sid { get; set; }
        public string? star { get; set; }
        public string? appr { get; set; }
        public double? cruise { get; set; }
        public string? from { get; set; }
        public List<Leg> legs { get; set; } = new();
        public List<Segment> segs { get; set; } = new();
    }

    internal sealed class Leg
    {
        public int i { get; set; }
        public string? id { get; set; }
        public bool disco { get; set; }
        public AltitudeConstraint? alt { get; set; }
        public SpeedConstraint? spd { get; set; }
        public bool ovf { get; set; }
        public bool faf { get; set; }
        public bool hold { get; set; }
        public bool dto { get; set; }
        public double? dist { get; set; }
        public double? crs { get; set; }
    }

    internal sealed class AltitudeConstraint
    {
        public string? type { get; set; }
        public double? altitude1 { get; set; }
        public double? altitude2 { get; set; }
    }

    internal sealed class SpeedConstraint
    {
        public string? type { get; set; }
        public double? value { get; set; }
    }

    internal sealed class Segment
    {
        public int typ { get; set; }
        public string? via { get; set; }
        public int len { get; set; }
    }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal static Snapshot? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<Snapshot>(json); }
        catch (JsonException) { return null; }
    }

    /// <summary>The plan the FMS is showing: a pending modification first (the pages show
    /// it), else the secondary when that is selected, else the active plan.</summary>
    internal static (Plan? plan, string name) Shown(Snapshot s)
        => s.modified != null ? (s.modified, "Modified plan, not executed yet")
         : s.selected == 1 ? (s.secondary, "Secondary plan")
         : (s.active, "Active plan");

    private static string Name(Leg l) => l.disco ? "discontinuity" : (l.id ?? "unnamed leg");

    private static string Feet(double ft) => Math.Round(ft).ToString("0", Inv);

    internal static string? Constraint(Leg l)
    {
        var parts = new List<string>();
        if (l.alt is { altitude1: { } a1 } alt)
            parts.Add(alt.type switch
            {
                "AtOrAbove" => $"at or above {Feet(a1)} feet",
                "AtOrBelow" => $"at or below {Feet(a1)} feet",
                "Between" when alt.altitude2 is { } a2 => $"between {Feet(Math.Min(a1, a2))} and {Feet(Math.Max(a1, a2))} feet",
                _ => $"at {Feet(a1)} feet"
            });
        if (l.spd is { value: { } v } spd)
            parts.Add(spd.type == "Mach" ? $"Mach {v.ToString("0.00", Inv)}" : $"{Feet(v)} knots");
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>One leg as one row: number, name, track and distance of the leg INTO it,
    /// constraint, and what kind of point it is.</summary>
    internal static string DescribeLeg(Leg l, int number)
    {
        if (l.disco) return $"{number}. Discontinuity";
        var parts = new List<string> { $"{number}. {l.id ?? "unnamed leg"}" };
        if (l.dto) parts.Add("direct to");
        if (l.crs is { } crs && l.dist is { } dist && dist > 0)
        {
            int h = (int)Math.Round(crs) % 360;
            if (h <= 0) h += 360;
            parts.Add($"track {h.ToString("000", Inv)}, {dist.ToString("0.0", Inv)} nautical miles");
        }
        else if (l.dist is { } d2 && d2 > 0) parts.Add($"{d2.ToString("0.0", Inv)} nautical miles");
        if (Constraint(l) is { } c) parts.Add(c);
        if (l.hold) parts.Add("hold");
        if (l.ovf) parts.Add("fly over");
        if (l.faf) parts.Add("final approach fix");
        return string.Join(", ", parts);
    }

    /// <summary>The route's parts by the FMS's own segment types; a type this table does not
    /// know is headed by its own name, never guessed.</summary>
    private static string SegmentHeading(Segment sg) => sg.typ switch
    {
        0 => "En route",
        1 => $"Departure {sg.via}".TrimEnd(),
        4 => $"Arrival {sg.via}".TrimEnd(),
        5 => $"Approach {Squeeze(sg.via)}".TrimEnd(),
        6 => "Missed approach",
        _ => string.IsNullOrWhiteSpace(sg.via) ? "Route" : Squeeze(sg.via)!
    };

    private static string? Squeeze(string? s)
        => s == null ? null : string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The whole route as rows: what the plan is, then every leg under its part of
    /// the route. An empty plan says so in one row.</summary>
    internal static List<string> RouteRows(Plan? p, string planName)
    {
        var rows = new List<string>();
        if (p == null || (p.legs.Count == 0 && p.origin == null && p.destination == null))
        {
            rows.Add($"{planName}: empty");
            return rows;
        }
        double total = p.legs.Where(l => !l.disco).Sum(l => l.dist ?? 0);
        int discos = p.legs.Count(l => l.disco);
        string head = $"{planName}: {p.origin ?? "no origin"} to {p.destination ?? "no destination"}, {p.legs.Count} legs";
        if (total > 0) head += $", {total.ToString("0", Inv)} nautical miles";
        if (discos > 0) head += discos == 1 ? ", 1 discontinuity" : $", {discos} discontinuities";
        rows.Add(head);

        var setup = new List<string>();
        if (p.rwy != null) setup.Add($"runway {p.rwy}");
        if (p.sid != null) setup.Add($"departure {p.sid}");
        if (p.star != null) setup.Add($"arrival {p.star}");
        if (p.appr != null) setup.Add($"approach {Squeeze(p.appr)}");
        if (p.cruise is { } crz) setup.Add($"cruise {Feet(crz)} feet");
        if (p.alternate != null) setup.Add($"alternate {p.alternate}");
        if (setup.Count > 0) rows.Add(char.ToUpperInvariant(setup[0][0]) + string.Join(", ", setup)[1..]);

        // Segment lengths tile the leg list in order. If they do not add up to it, the
        // headings would sit on the wrong legs: leave them out and list the legs alone.
        bool tiles = p.segs.Count > 0 && p.segs.Sum(sg => sg.len) == p.legs.Count;
        int n = 0;
        if (tiles)
        {
            string? last = null;
            foreach (var sg in p.segs)
            {
                if (sg.len <= 0) continue;
                string h = SegmentHeading(sg);
                if (h != last) rows.Add(h);
                last = h;
                for (int k = 0; k < sg.len; k++, n++) rows.Add(DescribeLeg(p.legs[n], n + 1));
            }
        }
        else
            foreach (var l in p.legs) rows.Add(DescribeLeg(l, ++n));
        return rows;
    }

    /// <summary>
    /// What a pending modification does to the active route, in the route's own order:
    /// "removes TNT, QUSHI and a discontinuity; adds LAM". Null when there is nothing
    /// pending. Names are compared as SEQUENCES (longest common run), so a waypoint that
    /// appears twice is counted right. A change that moves no waypoint (a constraint, a
    /// procedure with the same legs) says so rather than nothing.
    /// </summary>
    internal static string? ModificationSummary(Plan? active, Plan? modified)
    {
        if (modified == null) return null;
        var a = (active?.legs ?? new()).Select(Key).ToList();
        var m = modified.legs.Select(Key).ToList();
        // Longest common subsequence table.
        var t = new int[a.Count + 1, m.Count + 1];
        for (int i = a.Count - 1; i >= 0; i--)
            for (int j = m.Count - 1; j >= 0; j--)
                t[i, j] = a[i] == m[j] ? t[i + 1, j + 1] + 1 : Math.Max(t[i + 1, j], t[i, j + 1]);
        var removed = new List<string>(); var added = new List<string>();
        int x = 0, y = 0;
        while (x < a.Count && y < m.Count)
        {
            if (a[x] == m[y]) { x++; y++; }
            else if (t[x + 1, y] >= t[x, y + 1]) removed.Add(Name(active!.legs[x++]));
            else added.Add(Name(modified.legs[y++]));
        }
        while (x < a.Count) removed.Add(Name(active!.legs[x++]));
        while (y < m.Count) added.Add(Name(modified.legs[y++]));

        var parts = new List<string>();
        if (removed.Count > 0) parts.Add("removes " + NameList(removed));
        if (added.Count > 0) parts.Add("adds " + NameList(added));
        if (parts.Count == 0)
        {
            bool sameDetail = (active?.legs.Count ?? 0) == modified.legs.Count
                && active!.legs.Zip(modified.legs).All(z => DescribeLeg(z.First, 0) == DescribeLeg(z.Second, 0));
            return sameDetail ? "The modification changes no waypoints" : "The modification keeps every waypoint and changes leg details";
        }
        return "The modification " + string.Join("; ", parts);
    }

    private static string Key(Leg l) => l.disco ? "\u0001disco" : (l.id ?? "\u0001unnamed");

    /// <summary>Up to eight names in order, discontinuities counted in words; beyond eight,
    /// the first six and how many more — a recital of thirty names is not information.</summary>
    private static string NameList(List<string> names)
    {
        var shown = names.Count > 8 ? names.Take(6).ToList() : names;
        var words = shown.Select(n => n == "discontinuity" ? "a discontinuity" : n).ToList();
        string joined = words.Count == 1 ? words[0] : string.Join(", ", words.Take(words.Count - 1)) + " and " + words[^1];
        return names.Count > 8 ? $"{string.Join(", ", words)} and {names.Count - 6} more" : joined;
    }
}
