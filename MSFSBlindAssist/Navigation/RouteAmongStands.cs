using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// How far each taxiway edge runs among parking stands, which the free route search counts twice (<see cref="TaxiEdge.AmongStandsMeters"/>,
/// <see cref="TaxiRouter"/>). A scenery can draw a line straight through a row of stands beside the taxilane that serves them. At Vienna the
/// line through E 41 to E 47, 26 m from the stands' middles, was the shorter way to F 23 than the taxilane 50 m beside it: the wing of an
/// A350-1000 met the lamp mast between two of the stands (2026-12-28), and with aircraft parked there it would have met them.
/// </summary>
internal static class RouteAmongStands
{
    /// <summary>Clear of a stand's own circle by the half span of the smallest airliners: nearer than that an edge is no taxilane for them,
    /// so for no larger aircraft either.</summary>
    internal const double ClearOfStandMeters = 15.0;

    /// <summary>Writes <see cref="TaxiEdge.AmongStandsMeters"/> on every edge of <paramref name="graph"/>. A stand's own lead-in counts like
    /// any other edge: every route to that stand drives it.</summary>
    /// <param name="spots">Navdata's stands, whose radius is in feet.</param>
    internal static void Mark(TaxiGraph graph, IReadOnlyList<ParkingSpot> spots)
    {
        if (spots.Count == 0) return;
        foreach (var edges in graph.Adjacency.Values)
            foreach (var edge in edges)
            {
                if (!graph.Nodes.TryGetValue(edge.FromNodeId, out var a) || !graph.Nodes.TryGetValue(edge.ToNodeId, out var b)) continue;
                double among = 0;
                foreach (var spot in spots)
                    if (spot.Radius > 0) among += ChordMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude, spot);
                edge.AmongStandsMeters = Math.Min(among, edge.DistanceMeters);
            }
    }

    /// <summary>The length of the edge inside the stand's circle widened by <see cref="ClearOfStandMeters"/>.</summary>
    private static double ChordMeters(double lat1, double lon1, double lat2, double lon2, ParkingSpot spot)
    {
        const double MetersPerDegree = 111195.0;
        double radius = spot.Radius * 0.3048 + ClearOfStandMeters;
        double y1 = (lat1 - spot.Latitude) * MetersPerDegree, y2 = (lat2 - spot.Latitude) * MetersPerDegree;
        if (Math.Min(y1, y2) > radius || Math.Max(y1, y2) < -radius) return 0;
        double k = Math.Cos(spot.Latitude * Math.PI / 180.0) * MetersPerDegree;
        double x1 = (lon1 - spot.Longitude) * k, x2 = (lon2 - spot.Longitude) * k;
        if (Math.Min(x1, x2) > radius || Math.Max(x1, x2) < -radius) return 0;
        double dx = x2 - x1, dy = y2 - y1, length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.01) return 0;
        double nearest = -(x1 * dx + y1 * dy) / length;                 // along the edge, from its start
        double off = Math.Abs(x1 * dy - y1 * dx) / length;
        if (off >= radius) return 0;
        double half = Math.Sqrt(radius * radius - off * off);
        return Math.Max(0, Math.Min(length, nearest + half) - Math.Max(0, nearest - half));
    }
}
