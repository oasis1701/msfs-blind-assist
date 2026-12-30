using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services.SceneryIndex;

namespace MSFSBlindAssist.Services.TaxiAugment;

public static partial class SceneryTaxiwayCompleter
{
    internal const double
        WheelMetres = 7,                // pavement must reach this far to either side (A350-1000 main gear: 6.4 m)
        BesideRunwayFrom = 65, BesideRunwayTo = 90,   // where the ground beside a runway is grass
        NoTaxiwayMetres = 45,
        MinUnderTaxiways = 0.02, MaxOnGrass = 0.10,
        DetourTimes = 2, DetourMetres = 150, NewGroundMetres = 60;

    /// <summary>
    /// The paved ground of a scenery. A file's ground shapes are pavement, grass and dirt alike, so WHICH
    /// materials are pavement is learned from this airport: those lying under its known taxiways and not on
    /// the ground beside its runways (measured 2026-12-29 at 60 airports: the kept materials cover 95-100 % of the known
    /// taxiways at most of them, and 0-4 % of the grass).
    /// </summary>
    private sealed class Pavement
    {
        private const double Cell = 100;
        private readonly record struct Tri(P A, P B, P C, int Material);
        private readonly Dictionary<(int, int), List<Tri>> _cells = new();
        private readonly HashSet<int> _paved = new();

        public Pavement(IReadOnlyList<GroundShape> shapes, Func<double, double, P> local, IReadOnlyList<P> onTaxiways, IReadOnlyList<P> onGrass)
        {
            var ids = new Dictionary<Guid, int>();
            foreach (var shape in shapes)
            {
                if (!ids.TryGetValue(shape.Material, out int id)) ids[shape.Material] = id = ids.Count;
                var corners = shape.Corners.Select(c => local(c.Lat, c.Lon)).ToArray();
                for (int i = 0; i + 2 < shape.Triangles.Count; i += 3) Add(new Tri(corners[shape.Triangles[i]], corners[shape.Triangles[i + 1]], corners[shape.Triangles[i + 2]], id));
            }
            if (onTaxiways.Count == 0) return;
            var under = Count(onTaxiways);
            var grass = Count(onGrass);
            foreach (var (id, n) in under)
            {
                double taxiways = (double)n / onTaxiways.Count, beside = onGrass.Count == 0 ? 0 : (double)grass.GetValueOrDefault(id) / onGrass.Count;
                if (taxiways >= MinUnderTaxiways && beside <= MaxOnGrass && beside <= taxiways / 4) _paved.Add(id);
            }
        }

        private Dictionary<int, int> Count(IReadOnlyList<P> points)
        {
            var n = new Dictionary<int, int>();
            foreach (var p in points)
                foreach (int m in At(p).Select(t => t.Material).Distinct()) n[m] = n.GetValueOrDefault(m) + 1;
            return n;
        }

        private void Add(Tri t)
        {
            double x1 = Math.Min(t.A.X, Math.Min(t.B.X, t.C.X)), x2 = Math.Max(t.A.X, Math.Max(t.B.X, t.C.X));
            double y1 = Math.Min(t.A.Y, Math.Min(t.B.Y, t.C.Y)), y2 = Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y));
            if (!(x2 - x1 < 8000 && y2 - y1 < 8000)) return;           // not a shape of this airport
            for (int x = (int)Math.Floor(x1 / Cell); x <= (int)Math.Floor(x2 / Cell); x++)
                for (int y = (int)Math.Floor(y1 / Cell); y <= (int)Math.Floor(y2 / Cell); y++)
                    (_cells.TryGetValue((x, y), out var list) ? list : _cells[(x, y)] = new()).Add(t);
        }

        private IEnumerable<Tri> At(P p)
        {
            if (!_cells.TryGetValue(((int)Math.Floor(p.X / Cell), (int)Math.Floor(p.Y / Cell)), out var list)) yield break;
            foreach (var t in list) if (Inside(p, t)) yield return t;
        }

        private static bool Inside(P p, Tri t)
        {
            double Side(P a, P b) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            double u = Side(t.A, t.B), v = Side(t.B, t.C), w = Side(t.C, t.A);
            return (u >= 0 && v >= 0 && w >= 0) || (u <= 0 && v <= 0 && w <= 0);
        }

        private bool Paved(P p) => At(p).Any(t => _paved.Contains(t.Material));

        /// <summary>Whether an aircraft's wheels are on pavement here, taxiing along <paramref name="direction"/>.</summary>
        public bool Carries(P p, P direction)
        {
            if (_paved.Count == 0) return false;
            var across = new P(-direction.Y, direction.X) * (WheelMetres / Math.Max(1e-6, direction.Length));
            return Paved(p) && Paved(p + across) && Paved(p - across);
        }
    }

    /// <summary>Points on navdata's taxiways, and points beside the runways with no taxiway near.</summary>
    private static (List<P> OnTaxiways, List<P> OnGrass) KnownGround(IReadOnlyList<TaxiPath> nav, Func<double, double, P> local, Grid navGrid, List<Strip> strips)
    {
        var known = nav.Where(n => n.Type != "P").Select(n => (local(n.StartLat, n.StartLon) + local(n.EndLat, n.EndLon)) * 0.5).ToList();
        int every = Math.Max(1, known.Count / 1500);
        var grass = new List<P>();
        foreach (var strip in strips)
        {
            var along = strip.Line.B - strip.Line.A;
            if (along.Length < 100) continue;
            var across = new P(-along.Y, along.X) * (1 / along.Length);
            for (int k = 1; k < 40; k++)
                foreach (double off in new[] { -BesideRunwayTo, -BesideRunwayFrom, BesideRunwayFrom, BesideRunwayTo })
                {
                    var p = strip.Line.A + along * (k / 40.0) + across * off;
                    if (navGrid.Nearest(p, NoTaxiwayMetres) == null && !strips.Any(s => s.Metres(p) < BesideRunwayFrom - 1)) grass.Add(p);
                }
        }
        return (known.Where((_, i) => i % every == 0).ToList(), grass);
    }

    /// <summary>
    /// How far the online map as a whole lies off navdata here: the move that brings its taxiways onto the ones
    /// navdata has. Each pair only tells how far it is off ACROSS the taxiway, so all of them are solved together.
    /// </summary>
    private static P OnlineShift(IReadOnlyList<OnlineTaxiway> online, Func<double, double, P> local, Grid nav)
    {
        var seen = new List<(P Across, double Off)>();
        foreach (var way in online)
            for (int i = 0; i + 1 < way.Points.Count; i++)
            {
                P a = local(way.Points[i].Lat, way.Points[i].Lon), d = local(way.Points[i + 1].Lat, way.Points[i + 1].Lon) - a;
                if (d.Length < 20) continue;
                var mid = a + d * 0.5;
                if (nav.Nearest(mid, 8, s => s.AngleTo(d) < 5) is not { } n) continue;
                var across = new P(-d.Y, d.X) * (1 / d.Length);
                var off = n.At - mid;
                seen.Add((across, off.X * across.X + off.Y * across.Y));
            }
        P shift = default;
        for (int round = 0; round < 2; round++)
        {
            double xx = 0, xy = 0, yy = 0, x = 0, y = 0; int n = 0;
            foreach (var (c, off) in seen)
            {
                if (round > 0 && Math.Abs(c.X * shift.X + c.Y * shift.Y - off) > 3) continue;
                xx += c.X * c.X; xy += c.X * c.Y; yy += c.Y * c.Y; x += c.X * off; y += c.Y * off; n++;
            }
            double det = xx * yy - xy * xy;
            if (n < 20 || det < 0.01 * n * n) return default;           // too little, or all in one direction
            shift = new P((x * yy - y * xy) / det, (y * xx - x * xy) / det);
        }
        return shift.Length <= 8 ? shift : default;
    }

    /// <summary>
    /// Takes out every added piece navdata has no need of: one that stays near known taxiways the whole way and
    /// saves little against them (another drawing of a bend). Without this each junction would get a
    /// second set of lines, and today's routes with them.
    /// </summary>
    private static void DropWhatNavdataHas(Net net, IReadOnlyList<TaxiPath> nav, Func<double, double, P> local, Grid navGrid)
    {
        var known = new KnownNetwork(nav, local, navGrid);
        var seen = new HashSet<int>();
        foreach (int start in net.Links.Keys.ToList())
        {
            if (net.Anchors.Contains(start) || !seen.Add(start)) continue;
            // one piece: what hangs together without passing an anchor
            var piece = new List<int> { start };
            var ends = new HashSet<int>();
            for (int i = 0; i < piece.Count; i++)
                if (net.Links.TryGetValue(piece[i], out var to))
                    foreach (int m in to.Keys) if (net.Anchors.Contains(m)) ends.Add(m); else if (seen.Add(m)) piece.Add(m);
            if (piece.Any(n => navGrid.Nearest(net.At[n], NewGroundMetres) == null)) continue;
            if (!SavesTheWay(net, piece, ends, known)) foreach (int n in piece) net.Remove(n);
        }
        // links straight from anchor to anchor have no point of their own to be found by
        foreach (int a in net.Anchors.Where(net.Links.ContainsKey).ToList())
            foreach (int b in net.Links.TryGetValue(a, out var to) ? to.Keys.Where(b => b > a && net.Anchors.Contains(b)).ToList() : new())
            {
                double way = (net.At[a] - net.At[b]).Length;
                if (known.Metres(net.At[a], net.At[b], DetourTimes * way + DetourMetres) != null) net.Unlink(a, b);
            }
    }

    /// <summary>
    /// Takes out what lies on a runway from end to end and so leads to no added taxiway: navdata's own exits joined
    /// to each other in the middle of the runway. At Mexico City 19 m between B1 and B2 sent a pilot vacating at B2 to the
    /// far side of the runway, to cross it again twice.
    /// </summary>
    private static void DropWhatStaysOnRunways(Net net, List<Strip> strips)
    {
        foreach (var strip in strips)
        {
            var on = net.Links.Keys.Where(n => strip.Within(net.At[n], strip.HalfWidth)).ToHashSet();
            var seen = new HashSet<int>();
            foreach (int start in on)
            {
                if (!seen.Add(start)) continue;
                var part = new List<int> { start };
                bool leaves = false;
                for (int i = 0; i < part.Count; i++)
                    foreach (int m in net.Links[part[i]].Keys)
                        if (!on.Contains(m)) leaves = true;
                        else if (seen.Add(m)) part.Add(m);
                if (!leaves) foreach (int n in part) net.Remove(n);
            }
        }
    }

    private static bool SavesTheWay(Net net, List<int> piece, HashSet<int> ends, KnownNetwork known)
    {
        var inside = piece.Concat(ends).ToHashSet();
        foreach (int a in ends)
        {
            var metres = Distances(a, n => net.Links.TryGetValue(n, out var to) && (n == a || !ends.Contains(n))
                ? to.Keys.Where(inside.Contains).Select(m => (m, (net.At[n] - net.At[m]).Length)) : Array.Empty<(int, double)>(), double.MaxValue);
            foreach (int b in ends)
                if (b > a && metres.TryGetValue(b, out double way) && known.Metres(net.At[a], net.At[b], DetourTimes * way + DetourMetres) == null) return true;
        }
        return false;
    }

    private static Dictionary<int, double> Distances(int from, Func<int, IEnumerable<(int To, double Metres)>> links, double limit)
    {
        var done = new Dictionary<int, double>();
        var open = new PriorityQueue<int, double>();
        open.Enqueue(from, 0);
        while (open.TryDequeue(out int n, out double d))
        {
            if (d > limit || !done.TryAdd(n, d)) continue;
            foreach (var (to, metres) in links(n)) if (!done.ContainsKey(to)) open.Enqueue(to, d + metres);
        }
        return done;
    }

    /// <summary>Navdata's taxiways as a network, to ask how far it is between two points on them.</summary>
    private sealed class KnownNetwork
    {
        private const double Same = 1.5;
        private readonly List<P> _at = new();
        private readonly List<List<(int, double)>> _links = new();
        private readonly Dictionary<(int, int), List<int>> _cells = new();

        private readonly Grid _grid;

        public KnownNetwork(IReadOnlyList<TaxiPath> nav, Func<double, double, P> local, Grid grid)
        {
            _grid = grid;
            foreach (var row in nav)
            {
                if (row.Type == "P") continue;
                int a = Node(local(row.StartLat, row.StartLon)), b = Node(local(row.EndLat, row.EndLon));
                double d = (_at[a] - _at[b]).Length;
                _links[a].Add((b, d)); _links[b].Add((a, d));
            }
        }

        private static (int, int) Cell(P p) => ((int)Math.Floor(p.X / 50), (int)Math.Floor(p.Y / 50));

        private int Node(P p)
        {
            foreach (var (n, d) in Near(p, Same)) return n;
            _at.Add(p); _links.Add(new());
            (_cells.TryGetValue(Cell(p), out var list) ? list : _cells[Cell(p)] = new()).Add(_at.Count - 1);
            return _at.Count - 1;
        }

        private IEnumerable<(int Node, double Metres)> Near(P p, double reach)
        {
            var (x, y) = Cell(p);
            int r = (int)Math.Ceiling(reach / 50);
            for (int i = x - r; i <= x + r; i++)
                for (int j = y - r; j <= y + r; j++)
                    if (_cells.TryGetValue((i, j), out var list))
                        foreach (int n in list) if ((_at[n] - p).Length is var d && d <= reach) yield return (n, d);
        }

        /// <summary>The row a join lies on and the way to both its ends; for a point on a runway, the taxiway points near it.</summary>
        private (int Row, List<(int Node, double Metres)>) Ways(P p)
        {
            if (_grid.Nearest(p, 3.5) is { } on)
                return (on.Seg.Id, new() { (Node(on.Seg.A), (on.Seg.A - p).Length), (Node(on.Seg.B), (on.Seg.B - p).Length) });
            return (-1, Near(p, NewGroundMetres).ToList());
        }

        /// <summary>Metres from <paramref name="a"/> to <paramref name="b"/> on known taxiways, or null when farther
        /// than <paramref name="limit"/>.</summary>
        public double? Metres(P a, P b, double limit)
        {
            var (rowA, from) = Ways(a);
            var (rowB, ends) = Ways(b);
            if (rowA >= 0 && rowA == rowB) return (a - b).Length;
            if (from.Count == 0 || ends.Count == 0) return null;
            var to = ends.GroupBy(n => n.Node).ToDictionary(n => n.Key, n => n.Min(e => e.Metres));
            var done = Distances(-1, n => n < 0 ? from : _links[n], limit);
            double best = to.Where(t => done.ContainsKey(t.Key)).Select(t => done[t.Key] + t.Value).DefaultIfEmpty(double.MaxValue).Min();
            return best <= limit ? best : null;
        }
    }
}
