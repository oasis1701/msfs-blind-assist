using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// The start of a route calculated where the aircraft already waits for the runway it goes to. The node nearest to it is the stop's own,
/// and a route that starts there has the stop behind its first segment: only a segment's END can be the destination stop
/// (<c>TaxiGuidanceManager.TruncateToHoldShort</c>), so the stop came at the next place the route offered, or nowhere: OTHH 34L on L,
/// 2026-12-27, at another taxiway's hold after a way round; on a drawn-out entry, 53 m from the centreline. Starting one node back makes
/// the stop the end of the first segment again, where it is placed and called as on the way there.
/// </summary>
public static class RouteStartAtHold
{
    /// <summary>
    /// The node to start from instead of <paramref name="start"/>, when that is a stop of <paramref name="destDesignator"/>'s runway or
    /// lies just inside one: the next node out from the runway. It stays <paramref name="start"/> with the aircraft on a runway's
    /// pavement or past the stop by more than <see cref="RouteRunwayCrossings.StopPassedToleranceMetres"/>, as for every other stop.
    /// The stops are of the kinds <c>TruncateToHoldShort</c> chooses from: a scenery hold line, the picked holding point, and, at an entry
    /// with neither, the last node far enough back. Its limit of 1,000 m from the entry is not asked here: such a line only sets the start.
    /// </summary>
    /// <param name="entry">The runway entry the route goes to.</param>
    /// <param name="pickedHoldNodeId">The node of the holding point the pilot picked, 0 for none.</param>
    /// <param name="firstCleared">The first taxiway of the clearance: a stop on another one is not on the way.</param>
    public static TaxiNode Find(TaxiGraph graph, TaxiNode start, string? destDesignator, TaxiNode? entry, int pickedHoldNodeId,
        string? firstCleared, double aircraftLat, double aircraftLon, double aircraftHeadingTrue)
    {
        var centerline = string.IsNullOrWhiteSpace(destDesignator) ? null
            : graph.RunwayCenterlines.FirstOrDefault(c => c != null && RouteRunwayCrossings.CenterlineHasDesignator(c, destDesignator));
        if (centerline == null || RouteRunwayCrossings.RunwayUnder(graph.RunwayCenterlines, aircraftLat, aircraftLon) != null)
            return start;

        var shape = RunwayShape.For(centerline);
        double Out(TaxiNode n) => Math.Abs(shape.Project(n.Latitude, n.Longitude).Lateral);
        double FromAircraft(TaxiNode n) => TaxiGraph.FastDistanceMeters(n.Latitude, n.Longitude, aircraftLat, aircraftLon);
        double FromEntry(TaxiNode n) => entry == null ? double.MaxValue
            : TaxiGraph.FastDistanceMeters(n.Latitude, n.Longitude, entry.Latitude, entry.Longitude);

        bool IsScenerysLine(TaxiNode n)
        {
            if (n.Type is not (TaxiNodeType.HoldShort or TaxiNodeType.ILSHoldShort)) return false;
            var named = RouteRunwayCrossings.HoldNodeDesignators(null, n.HoldShortName);
            return named.Count == 0 || FromEntry(n) <= DestinationHoldNearMetres
                || named.Any(d => RouteRunwayCrossings.CenterlineHasDesignator(centerline, d));
        }
        // Only for a taxiway without a line of its own there: the last node that is far enough from the entry and clear of every runway.
        bool FarEnoughBack(TaxiNode n) => FromEntry(n) >= SyntheticBackoffMetres
            && RouteRunwayCrossings.RunwayWithinClearMargin(graph.RunwayCenterlines, n.Latitude, n.Longitude) == null;
        bool IsLastNodeFarEnoughBack(TaxiNode n)
            => entry != null && FarEnoughBack(n)
               && Neighbours(graph, n).Any(x => FromEntry(x) < FromEntry(n) && !FarEnoughBack(x))
               && !graph.Nodes.Values.Any(x => FromEntry(x) <= DestinationHoldNearMetres && IsScenerysLine(x)
                                               && x.TaxiwayNames.Overlaps(n.TaxiwayNames));

        // Further out: from the runway's line, or from an entry that lies along it or across another runway.
        bool IsFurtherOut(TaxiNode n, TaxiNode than, double byMetres)
            => Out(n) > Out(than) + byMetres || (entry != null && FromEntry(n) > FromEntry(than) + byMetres);

        TaxiNode? best = null;
        double bestAway = double.MaxValue;
        foreach (var stop in AroundTheAircraft(graph, start, IsFurtherOut, FromAircraft))
        {
            if (stop.NodeId != start.NodeId && !string.IsNullOrEmpty(firstCleared) && !stop.TaxiwayNames.Contains(firstCleared)) continue;
            if (!IsScenerysLine(stop) && (pickedHoldNodeId == 0 || stop.NodeId != pickedHoldNodeId) && !IsLastNodeFarEnoughBack(stop)) continue;
            double away = FromAircraft(stop);
            if (away >= bestAway || BehindTheStop(graph, stop, IsFurtherOut, aircraftLat, aircraftLon, aircraftHeadingTrue) is not { } back) continue;
            best = back;
            bestAway = away;
        }
        return best ?? start;
    }

    /// <summary>
    /// <paramref name="start"/>, and what lies outward of it round the aircraft: the start can be the next node AHEAD, or one further on,
    /// with the stop just under the nose.
    /// </summary>
    private static IEnumerable<TaxiNode> AroundTheAircraft(TaxiGraph graph, TaxiNode start,
        Func<TaxiNode, TaxiNode, double, bool> isFurtherOut, Func<TaxiNode, double> fromAircraft)
    {
        var seen = new HashSet<int> { start.NodeId };
        var next = new Queue<TaxiNode>();
        next.Enqueue(start);
        while (next.Count > 0)
        {
            var node = next.Dequeue();
            yield return node;
            foreach (var n in Neighbours(graph, node))
                if (isFurtherOut(n, node, 0.5) && fromAircraft(n) <= RouteRunwayCrossings.RouteJoinMaxCrossTrackMetres
                    && seen.Add(n.NodeId))
                    next.Enqueue(n);
        }
    }

    /// <summary>
    /// The node a way in to <paramref name="stop"/> comes from, the one most in line with the aircraft's heading; null when the aircraft
    /// is past the stop. One facing away (pushed there tail first, or just off the runway) has to turn round, but the stop is the same.
    /// </summary>
    private static TaxiNode? BehindTheStop(TaxiGraph graph, TaxiNode stop, Func<TaxiNode, TaxiNode, double, bool> isFurtherOut,
        double lat, double lon, double headingTrue)
    {
        TaxiNode? best = null;
        double bestOff = double.MaxValue;
        foreach (var back in Neighbours(graph, stop))
        {
            if (!isFurtherOut(back, stop, -0.5)) continue;
            double inward = NavigationCalculator.CalculateBearing(back.Latitude, back.Longitude, stop.Latitude, stop.Longitude);
            double off = DegreesApart(inward, headingTrue);
            if (off >= bestOff || MetresPast(stop, inward, lat, lon) > RouteRunwayCrossings.StopPassedToleranceMetres) continue;
            best = back;
            bestOff = off;
        }
        return best;
    }

    /// <summary>The nodes joined to <paramref name="node"/>, stands left out.</summary>
    private static IEnumerable<TaxiNode> Neighbours(TaxiGraph graph, TaxiNode node)
    {
        if (!graph.Adjacency.TryGetValue(node.NodeId, out var edges)) yield break;
        foreach (var edge in edges)
            if (graph.Nodes.TryGetValue(edge.ToNodeId, out var n) && n.Type != TaxiNodeType.Parking)
                yield return n;
    }

    /// <summary>A hold this close to the runway entry is its hold line whatever it is labelled.</summary>
    public const double DestinationHoldNearMetres = 200.0;

    /// <summary>Where no line is drawn, the stop is the last node at least this far from the runway entry.</summary>
    public const double SyntheticBackoffMetres = 60.0;

    /// <summary>
    /// The aircraft is on the segment to within <see cref="RouteRunwayCrossings.RouteJoinMaxCrossTrackMetres"/>, so a first node far
    /// behind it is nothing to warn of. On an apron further off, the route does begin far from it.
    /// </summary>
    public static bool IsOnSegment(TaxiNode from, TaxiNode to, double lat, double lon)
    {
        double inward = NavigationCalculator.CalculateBearing(from.Latitude, from.Longitude, to.Latitude, to.Longitude);
        double past = MetresPast(to, inward, lat, lon);
        double metres = TaxiGraph.FastDistanceMeters(to.Latitude, to.Longitude, lat, lon);
        double sideways = Math.Sqrt(Math.Max(0.0, metres * metres - past * past));
        return sideways <= RouteRunwayCrossings.RouteJoinMaxCrossTrackMetres
               && past <= RouteRunwayCrossings.StopPassedToleranceMetres
               && -past <= TaxiGraph.FastDistanceMeters(from.Latitude, from.Longitude, to.Latitude, to.Longitude);
    }

    /// <summary>The aircraft faces along the segment rather than back along it.</summary>
    public static bool IsFacingAlong(TaxiNode from, TaxiNode to, double headingTrue)
        => DegreesApart(NavigationCalculator.CalculateBearing(from.Latitude, from.Longitude, to.Latitude, to.Longitude), headingTrue) <= 90.0;

    private static double DegreesApart(double a, double b) => Math.Abs(((a - b) % 360.0 + 540.0) % 360.0 - 180.0);

    /// <summary>How far past the stop the aircraft is, along the way in; negative short of it.</summary>
    private static double MetresPast(TaxiNode stop, double inwardBearing, double lat, double lon)
    {
        double metres = TaxiGraph.FastDistanceMeters(stop.Latitude, stop.Longitude, lat, lon);
        if (metres < 0.5) return 0.0;
        double bearing = NavigationCalculator.CalculateBearing(stop.Latitude, stop.Longitude, lat, lon);
        return metres * Math.Cos((bearing - inwardBearing) * Math.PI / 180.0);
    }
}
