#if !OLDAPP
using System.Globalization;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

// Mode `outback`: the router alone, each clearance routed with and without the out-and-back rules of 2026-12-24
// (TaxiRouter.LegacyOutAndBackForHarness), and every route that differs compared. Nothing is flown, so it covers
// many clearances per airport; `outbackfly` also flies every changed route to a stand, before and after. The clearances:
//   short   the shortest route's own taxiway names (runway exit side -> gate, and gate -> runway node)
//   beyond  short + one more taxiway that meets its last one (CYVR's "INNER, JB": a last taxiway past the stand)
//   detour  the names of a route by way of a random taxiway node, as ATC often sends you
//   skip    short without one of its middle names
internal static class OutbackSweep
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static int Tried, Changed, Worse;
    /// <summary>Mode `outbackfly`: flies a changed route to a stand (legacy or not, as the hook is set) and files its CODES line.</summary>
    public static Action<TaxiPlan, string>? Fly;

    public static void Run(World w, int plans, TextWriter output)
    {
        int seed = 41; foreach (char ch in w.Icao) seed = seed * 31 + ch;
        var rnd = new Random(seed);
        var g = w.Graph;
        var router = new TaxiRouter(g);
        var gates = w.Parking.Select(p => (p, n: w.NodeNear(p.Latitude, p.Longitude, 60))).Where(x => x.n != null)
            .OrderBy(x => x.p.ToString(), StringComparer.Ordinal).ThenBy(x => x.n!.NodeId).ToList();
        var named = g.Nodes.Values.Where(n => n.TaxiwayNames.Any(t => t.Length > 0)).OrderBy(n => n.NodeId).ToList();
        if (gates.Count == 0 || named.Count < 20) return;
        for (int k = 0; k < plans; k++)
        {
            var (gate, gateNode) = gates[rnd.Next(gates.Count)];
            var other = named[rnd.Next(named.Count)];
            var via = named[rnd.Next(named.Count)];
            // One in four goes from the stand to a node on a runway; the rest, and one whose node is not on a runway, to the stand.
            bool toRunway = k % 4 == 3 && RouteRunwayCrossings.RunwayUnder(g.RunwayCenterlines, other.Latitude, other.Longitude) != null;
            int from = toRunway ? gateNode!.NodeId : other.NodeId, to = toRunway ? other.NodeId : gateNode!.NodeId;
            var plain = router.FindShortestPath(from, to);
            if (plain == null || plain.Segments.Count < 4) continue;
            var names = Names(plain);
            if (names.Count == 0) continue;
            string what = $"{(toRunway ? "to runway" : "to")} {(toRunway ? "node" : gate.ToString())} n{from}->n{to}";
            Compare(w, router, from, to, names, toRunway, "short", what, toRunway ? null : gate, output);
            var last = names[^1];
            var meets = g.Nodes.Values.Where(n => n.TaxiwayNames.Contains(last)).SelectMany(n => n.TaxiwayNames)
                .Where(t => t.Length > 0 && !names.Contains(t)).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
            if (meets.Count > 0) Compare(w, router, from, to, names.Append(meets[rnd.Next(meets.Count)]).ToList(), toRunway, "beyond", what, toRunway ? null : gate, output);
            if (names.Count > 2)
            {
                var skip = names.ToList(); skip.RemoveAt(1 + rnd.Next(names.Count - 2));
                Compare(w, router, from, to, skip, toRunway, "skip", what, toRunway ? null : gate, output);
            }
            var a = router.FindShortestPath(from, via.NodeId);
            var b = router.FindShortestPath(via.NodeId, to);
            if (a == null || b == null || a.TotalDistanceMeters + b.TotalDistanceMeters > 2 * plain.TotalDistanceMeters + 500) continue;
            var detour = Names(a);
            foreach (var n in Names(b)) if (detour.Count == 0 || detour[^1] != n) detour.Add(n);
            if (detour.Count > 0) Compare(w, router, from, to, detour, toRunway, "detour", what, toRunway ? null : gate, output);
        }
    }

    private static List<string> Names(TaxiRoute r)
    {
        var l = new List<string>();
        foreach (var s in r.Segments) if (s.TaxiwayName.Length > 0 && (l.Count == 0 || l[^1] != s.TaxiwayName)) l.Add(s.TaxiwayName);
        return l;
    }

    private static void Compare(World w, TaxiRouter router, int from, int to, List<string> clearance, bool toRunway, string kind, string what, ParkingSpot? gate, TextWriter o)
    {
        Tried++;
        TaxiRouter.LegacyOutAndBackForHarness = true;
        var old = router.FindConstrainedPath(from, to, clearance, toRunway);
        TaxiRouter.LegacyOutAndBackForHarness = false;
        var now = router.FindConstrainedPath(from, to, clearance, toRunway);
        if (old == null && now == null) return;
        if (old != null && now != null && Ids(old).SequenceEqual(Ids(now))) return;
        Changed++;
        var bad = new List<string>();
        if (old == null || now == null) bad.Add("NULL");
        else
        {
            if (now.TotalDistanceMeters > old.TotalDistanceMeters + 1) bad.Add("LONGER");
            if ((old.ConstrainedFallbackReason == null) != (now.ConstrainedFallbackReason == null)) bad.Add(now.ConstrainedFallbackReason != null ? "FELL_BACK" : "no-longer-falls-back");
            if (old.Segments[^1].ToNode.NodeId != now.Segments[^1].ToNode.NodeId) bad.Add("OTHER_END");
            var lost = clearance.Distinct().Where(c => old.Segments.Any(s => s.TaxiwayName == c) && now.Segments.All(s => s.TaxiwayName != c)).ToList();
            if (lost.Count > 0) bad.Add("LOST:" + string.Join("+", lost));
            var added = now.Segments.Select(s => s.TaxiwayName).Distinct().Where(c => c.Length > 0 && !clearance.Contains(c) && old.Segments.All(s => s.TaxiwayName != c)).ToList();
            if (added.Count > 0) bad.Add("UNCLEARED:" + string.Join("+", added));
            if (Runways(w, now) > Runways(w, old)) bad.Add("MORE_RUNWAYS");
            if (Sharp(now) > Sharp(old)) bad.Add("MORE_SHARP");
        }
        if (bad.Any(b => b != "no-longer-falls-back")) Worse++;
        if (Fly != null && !toRunway && old != null && now != null && gate != null)
        {
            var a = old.Segments[0].FromNode; var b = old.Segments.FirstOrDefault(s => s.DistanceMeters >= 3)?.ToNode ?? old.Segments[0].ToNode;
            double hdg = TaxiPlan.Bearing(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
            foreach (bool legacy in new[] { true, false })
            {
                TaxiRouter.LegacyOutAndBackForHarness = legacy;
                var plan = TaxiPlan.FromPosition(w, a.Latitude, a.Longitude, hdg, gate, clearance);
                plan.Describe = $"{kind} {what} via {string.Join(",", clearance)}";
                Fly(plan, legacy ? "OUTBACK_BEFORE" : "OUTBACK_AFTER");
            }
            TaxiRouter.LegacyOutAndBackForHarness = false;
            if (kind == "beyond")   // the same taxi without the extra taxiway: what the stand's own turn does anyway
            {
                var plan = TaxiPlan.FromPosition(w, a.Latitude, a.Longitude, hdg, gate, clearance.SkipLast(1).ToList());
                plan.Describe = $"{kind} {what} via {string.Join(",", clearance)}";
                Fly(plan, "OUTBACK_WITHOUT");
            }
        }
        o.WriteLine(string.Format(Inv, "{0} {1} {2} via {3} | {4:F0} -> {5:F0} m, sharp {6} -> {7} | {8}", w.Icao, kind, what, string.Join(",", clearance),
            old?.TotalDistanceMeters ?? 0, now?.TotalDistanceMeters ?? 0, old == null ? 0 : Sharp(old), now == null ? 0 : Sharp(now), bad.Count == 0 ? "better" : string.Join(" ", bad)));
    }

    private static List<int> Ids(TaxiRoute r) => r.Segments.Select(s => s.ToNode.NodeId).Prepend(r.Segments.Count == 0 ? -1 : r.Segments[0].FromNode.NodeId).ToList();

    private static int Runways(World w, TaxiRoute r) => RunwayRouteClassifier.ClassifyAll(
        r.Segments.Select(s => (TaxiNode?)s.ToNode).Prepend(r.Segments[0].FromNode).ToList(), w.Graph.RunwayCenterlines.Where(c => c != null)).Count;

    /// <summary>Turns of more than 135 degrees between consecutive legs.</summary>
    private static int Sharp(TaxiRoute r)
    {
        int n = 0;
        for (int i = 1; i < r.Segments.Count; i++)
        {
            var a = r.Segments[i - 1]; var b = r.Segments[i];
            if (a.DistanceMeters < 1 || b.DistanceMeters < 1) continue;
            double t = Math.Abs((TaxiPlan.Bearing(b.FromNode.Latitude, b.FromNode.Longitude, b.ToNode.Latitude, b.ToNode.Longitude)
                - TaxiPlan.Bearing(a.FromNode.Latitude, a.FromNode.Longitude, a.ToNode.Latitude, a.ToNode.Longitude) + 540) % 360 - 180);
            if (t > 135) n++;
        }
        return n;
    }
}
#endif
