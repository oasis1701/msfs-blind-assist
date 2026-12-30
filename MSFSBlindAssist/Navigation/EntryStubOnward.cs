using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// The way on from the end of a runway-destination route to the runway's pavement, for the entry
/// stub (<see cref="TaxiRoute.RunwayEntryStub"/>) of a route whose cut-off tail does not reach it.
///
/// <para>The stub is what <c>TaxiGuidanceManager.TruncateToHoldShort</c> cuts off behind the hold,
/// up to the route's destination node: the node nearest the runway's lineup point, which need not
/// be ON the runway. OTHH 34R via A (2026-12-26) ends at a node of A 7 m beside the pavement, 88 m
/// past the hold; that tail "never reached" the runway, was dropped, and after Continue the lineup
/// tone cut 50 degrees left across the grass inside A's curve. Where the destination node is the
/// hold itself there is no tail at all. The taxiway goes on to the runway in the graph, and this
/// finds it. The caller keeps the result only when its own reach test agrees ([STR-19]).</para>
/// </summary>
public static class EntryStubOnward
{
    /// <summary>
    /// The longest stub, from the hold line on: the measured distance a hold line still leads onto
    /// its runway within. KVPS 12's node 900 m to the side stays out of reach.
    /// </summary>
    public const double MaxStubMeters = RunwayReachGate.MaxWalkMeters;

    /// <summary>
    /// How much farther down the runway than the route's destination node the way on may come onto it.
    /// Beyond that it is another entry than the one the pilot was given, and lining up there would
    /// give away runway without a word.
    /// </summary>
    public const double MaxDownRunwayMeters = 150.0;

    /// <summary>
    /// How far inside the pavement's edge the stub ends at least: the lineup tone hands over within
    /// 8 m of the stub's end, and a handover before the edge cuts the corner ([STR-19]).
    /// </summary>
    public const double InsideEdgeMeters = 10.0;

    /// <summary>A turn sharper than this at one node goes back the way it came; no runway entry does.</summary>
    private const double MaxTurnDeg = 120.0;

    private const double SampleMeters = 5.0;

    /// <summary>
    /// The points after the route's last one, up to the first node that brings the way onto the
    /// destination runway's pavement (and on to <see cref="InsideEdgeMeters"/> inside its edge); null
    /// when there is no such way.
    ///
    /// <para>The shortest way that stays on the entry's taxiway (the route's last named one, or
    /// unnamed pavement), never over a node the route already used, never turning back, never onto a
    /// stand lead-in, never past a hold line that names only other runways, and never over another
    /// runway and off it again, on the cut-off tail before it either: one is touched only where it runs
    /// into the destination's own pavement (intersecting runways at a threshold), which the caller then
    /// names at the hold. Where the taxiway meets the runway through two curves, one that arrives facing
    /// back against the takeoff heading (<see cref="RunwayEntryDirection"/>) is taken only when there
    /// is no other.</para>
    /// </summary>
    /// <param name="route">The whole route, before anything is cut off it.</param>
    /// <param name="holdIndex">The segment that ends at the hold; what follows it is the cut-off tail.</param>
    /// <param name="entry">The route's destination node, which its entry onto the runway is measured from; the
    /// route's own end when the route never comes to that node (one ended on the last cleared taxiway, N2 600 m
    /// down the runway): that is the entry the pilot asked for.</param>
    public static IReadOnlyList<(double Lat, double Lon)>? Find(TaxiGraph graph, TaxiRoute route, int holdIndex,
        string destDesignator, double takeoffHeadingTrue, TaxiNode? entry)
    {
        if (holdIndex < 0 || holdIndex >= route.Segments.Count) return null;
        var last = route.Segments[^1];
        if (last.FromNode == null || last.ToNode == null) return null;

        string taxiway = route.Segments.LastOrDefault(s => !string.IsNullOrEmpty(s.TaxiwayName))?.TaxiwayName ?? "";
        var used = new HashSet<int>();
        foreach (var s in route.Segments)
        {
            if (s.FromNode != null) used.Add(s.FromNode.NodeId);
            if (s.ToNode != null) used.Add(s.ToNode.NodeId);
        }
        if (entry != null && !used.Contains(entry.NodeId)) entry = last.ToNode;

        var destination = new List<RunwayShape>();
        var others = new List<RunwayShape>();
        foreach (var line in graph.RunwayCenterlines)
        {
            if (line == null) continue;
            (RouteRunwayCrossings.CenterlineHasDesignator(line, destDesignator) ? destination : others).Add(RunwayShape.For(line));
        }
        if (destination.Count == 0) return null;

        // The cut-off tail first: what it uses of the length, and the runway it may be on at its end.
        bool onOtherAtEnd = route.Segments[holdIndex].ToNode is { } hold && others.Any(s => s.Contains(hold.Latitude, hold.Longitude, 0.0));
        double tailMeters = 0.0;
        for (int i = holdIndex + 1; i < route.Segments.Count; i++)
        {
            var s = route.Segments[i];
            tailMeters += s.DistanceMeters;
            if (s.FromNode == null || s.ToNode == null) continue;
            if (ReachesPavement(s.FromNode, s.ToNode, destination, others, ref onOtherAtEnd, out _) == null) return null;
        }

        // Dijkstra over (node, the node it was entered from), as a turn depends on both.
        IReadOnlyList<(double Lat, double Lon)>? reversed = null;
        var queue = new PriorityQueue<Step, double>();
        queue.Enqueue(new Step(last.ToNode, last.FromNode, null, onOtherAtEnd, 0.0), 0.0);
        var settled = new HashSet<(int Node, int From, bool OnOther)>();
        while (queue.TryDequeue(out var step, out _))
        {
            if (step.Edge is { } edgePoint)
            {
                if (entry != null && DownRunway(entry, edgePoint, takeoffHeadingTrue) > MaxDownRunwayMeters) continue;
                var points = PointsOf(step);
                var arrival = new List<(double Lat, double Lon)> { (last.FromNode.Latitude, last.FromNode.Longitude), (last.ToNode.Latitude, last.ToNode.Longitude) };
                arrival.AddRange(points);
                EndInside(points, step, edgePoint, destination);
                if (!RunwayEntryDirection.IsReversed(RunwayEntryDirection.ArrivalBearing(arrival), takeoffHeadingTrue)) return points;
                reversed ??= points;
                continue;
            }
            if (!settled.Add((step.Node.NodeId, step.From.NodeId, step.OnOtherRunway))) continue;
            if (!graph.Adjacency.TryGetValue(step.Node.NodeId, out var edges)) continue;
            double inBearing = Bearing(step.From, step.Node);
            foreach (var edge in edges)
            {
                int nextId = edge.FromNodeId == step.Node.NodeId ? edge.ToNodeId : edge.FromNodeId;
                if (used.Contains(nextId) || !graph.Nodes.TryGetValue(nextId, out var next)) continue;
                if (next.Type == TaxiNodeType.Parking || TaxiGraph.IsStandBridge(edge) || TaxiGraph.IsParkingLeadIn(edge)) continue;
                if (!string.IsNullOrEmpty(edge.TaxiwayName)
                    && !string.Equals(edge.TaxiwayName, taxiway, StringComparison.OrdinalIgnoreCase)) continue;
                double meters = step.Meters + edge.DistanceMeters;
                if (tailMeters + meters > MaxStubMeters) continue;
                if (Math.Abs(TaxiGraph.NormalizeAngle(Bearing(step.Node, next) - inBearing)) > MaxTurnDeg) continue;

                bool onOther = step.OnOtherRunway;
                bool? reached = ReachesPavement(step.Node, next, destination, others, ref onOther, out var at);
                if (reached == null) continue;
                if (reached == false && GuardsOnlyOtherRunways(next, destDesignator)) continue;
                queue.Enqueue(new Step(next, step.Node, step, onOther, meters) { Edge = reached == true ? at : null }, meters);
            }
        }
        return reversed;
    }

    /// <summary>
    /// Whether an entry stub comes onto the destination runway's pavement no more than
    /// <see cref="MaxDownRunwayMeters"/> farther down it than the route's destination node: only then does having one
    /// settle that the route reaches its runway (<see cref="RunwayReachGate.WithEntryStub"/>). A cut-off tail can touch
    /// the runway far down it on its way to a node beside it, and that route's warning must stand.
    /// </summary>
    /// <param name="stub">From the hold on; one that never touches the recorded pavement (it ends just before the
    /// runway's recorded end, [STR-20]) is measured to its last point.</param>
    public static bool MeetsRunwayNearEntry(TaxiGraph? graph, IReadOnlyList<(double Lat, double Lon)>? stub,
        string? destDesignator, double takeoffHeadingTrue, TaxiNode? entry)
    {
        if (graph == null || stub is not { Count: >= 2 } || string.IsNullOrEmpty(destDesignator)) return false;
        if (entry == null) return true;
        var destination = graph.RunwayCenterlines
            .Where(line => line != null && RouteRunwayCrossings.CenterlineHasDesignator(line, destDesignator))
            .Select(line => RunwayShape.For(line)).ToList();
        for (int i = 1; i < stub.Count; i++)
        {
            var (a, b) = (stub[i - 1], stub[i]);
            int steps = Math.Max(1, (int)Math.Ceiling(TaxiGraph.FastDistanceMeters(a.Lat, a.Lon, b.Lat, b.Lon) / SampleMeters));
            for (int k = 1; k <= steps; k++)
            {
                double t = (double)k / steps;
                var p = (Lat: a.Lat + (b.Lat - a.Lat) * t, Lon: a.Lon + (b.Lon - a.Lon) * t);
                if (destination.Any(s => s.Contains(p.Lat, p.Lon, 0.0)))
                    return DownRunway(entry, p, takeoffHeadingTrue) <= MaxDownRunwayMeters;
            }
        }
        return DownRunway(entry, stub[^1], takeoffHeadingTrue) <= MaxDownRunwayMeters;
    }

    /// <summary>How many metres farther down the runway, in the takeoff direction, the point is than the entry.</summary>
    private static double DownRunway(TaxiNode entry, (double Lat, double Lon) p, double takeoffHeadingTrue)
    {
        double off = NavigationCalculator.CalculateBearing(entry.Latitude, entry.Longitude, p.Lat, p.Lon) - takeoffHeadingTrue;
        return TaxiGraph.FastDistanceMeters(entry.Latitude, entry.Longitude, p.Lat, p.Lon) * Math.Cos(off * Math.PI / 180.0);
    }

    private sealed record Step(TaxiNode Node, TaxiNode From, Step? Previous, bool OnOtherRunway, double Meters)
    {
        /// <summary>Where the leg to this node comes onto the destination runway's pavement; null while it does not.</summary>
        public (double Lat, double Lon)? Edge { get; init; }
    }

    private static List<(double Lat, double Lon)> PointsOf(Step end)
    {
        var points = new List<(double Lat, double Lon)>();
        for (var s = end; s.Previous != null; s = s.Previous) points.Add((s.Node.Latitude, s.Node.Longitude));
        points.Reverse();
        return points;
    }

    /// <summary>Adds a point straight on from the last leg where that ends less than <see cref="InsideEdgeMeters"/> past the edge.</summary>
    private static void EndInside(List<(double Lat, double Lon)> points, Step end, (double Lat, double Lon) edge, List<RunwayShape> destination)
    {
        double inside = TaxiGraph.FastDistanceMeters(edge.Lat, edge.Lon, end.Node.Latitude, end.Node.Longitude);
        double leg = TaxiGraph.FastDistanceMeters(end.From.Latitude, end.From.Longitude, end.Node.Latitude, end.Node.Longitude);
        if (inside >= InsideEdgeMeters || leg < 1.0) return;
        double t = (InsideEdgeMeters - inside) / leg;
        var p = (Lat: end.Node.Latitude + (end.Node.Latitude - end.From.Latitude) * t,
                 Lon: end.Node.Longitude + (end.Node.Longitude - end.From.Longitude) * t);
        if (destination.Any(s => s.Contains(p.Lat, p.Lon, 0.0))) points.Add(p);
    }

    /// <summary>
    /// Whether the edge comes onto the destination runway's pavement, and where; null when it leaves another
    /// runway's pavement first (that runway would be crossed after the one stop).
    /// </summary>
    private static bool? ReachesPavement(TaxiNode a, TaxiNode b, List<RunwayShape> destination, List<RunwayShape> others,
        ref bool onOther, out (double Lat, double Lon) at)
    {
        double length = TaxiGraph.FastDistanceMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
        int steps = Math.Max(1, (int)Math.Ceiling(length / SampleMeters));
        at = default;
        for (int k = 1; k <= steps; k++)
        {
            double t = (double)k / steps;
            double lat = a.Latitude + (b.Latitude - a.Latitude) * t;
            double lon = a.Longitude + (b.Longitude - a.Longitude) * t;
            at = (lat, lon);
            if (destination.Any(s => s.Contains(lat, lon, 0.0))) return true;
            bool on = others.Any(s => s.Contains(lat, lon, 0.0));
            if (onOther && !on) return null;
            onOther = on;
        }
        return false;
    }

    private static bool GuardsOnlyOtherRunways(TaxiNode node, string destDesignator)
    {
        if (node.Type != TaxiNodeType.HoldShort && node.Type != TaxiNodeType.ILSHoldShort) return false;
        var named = RouteRunwayCrossings.HoldNodeDesignators(null, node.HoldShortName);
        string own = RouteRunwayCrossings.NormalizeDesignator(destDesignator);
        string reciprocal = RouteRunwayCrossings.NormalizeDesignator(RouteRunwayCrossings.Reciprocal(own));
        return named.Count > 0 && !named.Any(d => d == own || d == reciprocal);
    }

    private static double Bearing(TaxiNode a, TaxiNode b)
        => NavigationCalculator.CalculateBearing(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
}
