using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services.SceneryIndex;

namespace MSFSBlindAssist.Services.TaxiAugment;

/// <summary>
/// What <see cref="SceneryTaxiwayCompleter"/> found missing: the taxiways to add, and the points where a
/// navdata row is cut in two so that they join it, or for a holding point it lacks (the cut's type).
/// <see cref="ApplyTo"/> leaves every other row as it was.
/// </summary>
public sealed record TaxiCompletion(
    IReadOnlyList<TaxiPath> Added,
    IReadOnlyDictionary<int, IReadOnlyList<(double Lat, double Lon, string Type)>> Cuts,
    double AddedMetres, int AddedHolds)
{
    /// <summary>The airport's rows with the missing taxiways in. The indexes in <see cref="Cuts"/> are the
    /// navdata provider's own order, as for the online names.</summary>
    public List<TaxiPath> ApplyTo(IReadOnlyList<TaxiPath> nav)
    {
        var all = new List<TaxiPath>(nav.Count + Added.Count + Cuts.Count);
        for (int i = 0; i < nav.Count; i++)
        {
            if (!Cuts.TryGetValue(i, out var cuts)) { all.Add(nav[i]); continue; }
            var (row, lat, lon, type, dir) = (nav[i], nav[i].StartLat, nav[i].StartLon, nav[i].StartType, nav[i].StartDir);
            foreach (var (cutLat, cutLon, cutType) in cuts)
            {
                all.Add(Piece(row, lat, lon, type, dir, cutLat, cutLon, cutType, ""));
                (lat, lon, type, dir) = (cutLat, cutLon, cutType, "");
            }
            all.Add(Piece(row, lat, lon, type, dir, row.EndLat, row.EndLon, row.EndType, row.EndDir));
        }
        all.AddRange(Added.Select(a => Piece(a, a.StartLat, a.StartLon, a.StartType, a.StartDir, a.EndLat, a.EndLon, a.EndType, a.EndDir)));
        return all;
    }

    /// <summary>The navdata's word for an ordinary point.</summary>
    internal const string Plain = "N";

    private static TaxiPath Piece(TaxiPath of, double lat1, double lon1, string type1, string dir1, double lat2, double lon2, string type2, string dir2) => new()
    {
        TaxiPathId = of.TaxiPathId, AirportId = of.AirportId, Type = of.Type, Surface = of.Surface, Width = of.Width,
        Name = of.Name, Aliases = new List<string>(of.Aliases), NameFromOnlineSource = of.NameFromOnlineSource, MarkedClosed = of.MarkedClosed, FromScenery = of.FromScenery,
        StartLat = lat1, StartLon = lon1, StartType = type1, StartDir = dir1,
        EndLat = lat2, EndLon = lon2, EndType = type2, EndDir = dir2,
    };
}

/// <summary>
/// Adds the taxiways an installed scenery PAINTS but its own data leaves out (measured at Singapore, 2026-12-29:
/// 65 of 152 km, taxiways A, B, E, MY and all round runway 02R/20L; standing on them, the aircraft was on painted
/// asphalt while navdata, and so the route planner, had nothing there).
/// <para>The online map only says WHERE to look and what it is called. A stretch is added only where a painted
/// line of the installed scenery follows it or its pavement carries it, and it is laid ON the painted line where
/// there is one: Singapore's MA taxiway is on the online map and sand in the scenery, and stays out ([AUG-5]). Navdata rows are
/// never moved, renamed or removed; a stretch that does not lead from navdata to navdata or to a runway is
/// left out.</para>
/// <para>Pure geometry in metres round the airport; no I/O.</para>
/// </summary>
public static partial class SceneryTaxiwayCompleter
{
    internal const double
        StepMetres = 5,                 // how finely an online taxiway is looked at
        PaintReachMetres = 6,           // the online line may lie this far off the painted one (90 % of matched points: 4 m)
        PaintAngleDeg = 25,
        CoveredMetres = 8,              // navdata this close to the painted line, along it, IS this taxiway
        CoveredUnpaintedMetres = 20,    // the same measured from the online line, which is less exact
        CoveredAngleDeg = 40,
        MaxPaintGapMetres = 45,         // paint may stop this long (a crossing) between two painted parts
        MaxJunctionGapMetres = 60,      // … or at a junction, where the paint curves away from the straight line
        MinProvenShare = 0.6,
        PaintHoldsMetres = 60,          // how far beyond the paint its offset from the online line is trusted
        JoinMetres = 30,                // how far an open end may be from the navdata it joins
        BackToJoinMetres = 60,
        JoinTurnDeg = 75,               // a join is reached going forward, within 15 m of points left out for it
        RunwayEdgeMetres = 15,
        OnCentrelineMetres = 4,         // an entry is followed down to here, then the runway itself goes on
        SpikeDeg = 120,
        TwinMetres = 1,
        TwinDeg = 20,
        CrossRunwayMetres = 60,
        CrossTurnDeg = 100,             // a way across the runway never turns back on itself
        CrossingAngleDeg = 50,          // an entry this square to the runway is one side of a way across, a rapid exit is not
        JunctionReachMetres = 10,       // how far a junction may be moved to where the painted lines meet
        BlendMetres = 25,               // … and over how much of each line the move is spread
        DeadEndMetres = 150,            // a taxiway that ends at an apron is one; a shorter loose end is a scrap
        HoldNearRunwayMetres = 160,
        HoldPaintMetres = 12,
        NoHoldWithinMetres = 200,       // navdata gets a holding point only where it has none this near
        HoldFromRowEndMetres = 1.6,     // … and this far from a row's own end: TaxiGraph makes one point of two within 1.5 m
        CrossReachMetres = 8;           // a closing cross this near the added line lies on it (WSSS: 1 to 4 m)

    private readonly record struct P(double X, double Y)
    {
        public static P operator +(P a, P b) => new(a.X + b.X, a.Y + b.Y);
        public static P operator -(P a, P b) => new(a.X - b.X, a.Y - b.Y);
        public static P operator *(P a, double k) => new(a.X * k, a.Y * k);
        public double Length => Math.Sqrt(X * X + Y * Y);
    }

    private readonly record struct Seg(P A, P B, int Id)
    {
        public double AngleTo(P direction)
        {
            var d = B - A;
            double cross = Math.Abs(d.X * direction.Y - d.Y * direction.X), dot = Math.Abs(d.X * direction.X + d.Y * direction.Y);
            return Math.Atan2(cross, dot) * 180 / Math.PI;      // 0 along, 90 across, whichever way either is drawn
        }

        public P Nearest(P p)
        {
            var d = B - A;
            double len2 = d.X * d.X + d.Y * d.Y, t = len2 < 1e-9 ? 0 : Math.Clamp(((p.X - A.X) * d.X + (p.Y - A.Y) * d.Y) / len2, 0, 1);
            return A + d * t;
        }
    }

    /// <summary>Segments by 60 m cell, for "what is near here".</summary>
    private sealed class Grid
    {
        private const double Cell = 60;
        private readonly Dictionary<(int, int), List<Seg>> _cells = new();

        public void Add(Seg s)
        {
            int n = (int)((s.B - s.A).Length / (Cell / 2)) + 1;
            (int, int) last = (int.MinValue, 0);
            for (int i = 0; i <= n; i++)
            {
                var at = s.A + (s.B - s.A) * ((double)i / n);
                var key = ((int)Math.Floor(at.X / Cell), (int)Math.Floor(at.Y / Cell));
                if (key == last) continue;
                last = key;
                if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new();
                list.Add(s);
            }
        }

        /// <summary>The nearest segment within <paramref name="reach"/> (at most 30 m) that <paramref name="fits"/>.</summary>
        public (Seg Seg, P At, double Metres)? Nearest(P p, double reach, Func<Seg, bool>? fits = null)
        {
            (Seg, P, double)? best = null;
            foreach (var s in Around(p))
            {
                var at = s.Nearest(p);
                double d = (at - p).Length;
                if (d > reach || (best is { } b && d >= b.Item3) || (fits != null && !fits(s))) continue;
                best = (s, at, d);
            }
            return best;
        }

        public IEnumerable<Seg> Around(P p)
        {
            int x = (int)Math.Floor(p.X / Cell), y = (int)Math.Floor(p.Y / Cell);
            for (int i = x - 1; i <= x + 1; i++)
                for (int j = y - 1; j <= y + 1; j++)
                    if (_cells.TryGetValue((i, j), out var list))
                        foreach (var s in list) yield return s;
        }
    }

    private readonly record struct Strip(Seg Line, double HalfWidth)
    {
        public double Metres(P p) => (Line.Nearest(p) - p).Length;
        /// <summary>Beside the runway or on it, not beyond its ends.</summary>
        public bool Within(P p, double metres)
        {
            var d = Line.B - Line.A;
            double t = ((p.X - Line.A.X) * d.X + (p.Y - Line.A.Y) * d.Y) / Math.Max(1, d.X * d.X + d.Y * d.Y);
            return t is >= -0.02 and <= 1.02 && Metres(p) <= metres;
        }
    }

    /// <summary>One look at an online taxiway: where it is, the painted line there if any.</summary>
    private struct Sample
    {
        public P At, Direction, Laid;
        public int Vertex;               // index in the online taxiway's own points, or -1
        public bool Painted, Proven, OnRunway, Covered;
    }

    /// <summary>The added network while it is built: points, and named links between them.</summary>
    private sealed class Net
    {
        public readonly List<P> At = new();
        public readonly List<string> Type = new();
        public readonly HashSet<int> Anchors = new(), NavAnchors = new();
        public readonly Dictionary<int, Dictionary<int, string>> Links = new();

        public int Add(P p, string type = TaxiCompletion.Plain) { At.Add(p); Type.Add(type); return At.Count - 1; }

        public void Link(int a, int b, string name)
        {
            if (a == b) return;
            (Links.TryGetValue(a, out var la) ? la : Links[a] = new())[b] = name;
            (Links.TryGetValue(b, out var lb) ? lb : Links[b] = new())[a] = name;
        }

        public void Unlink(int a, int b)
        {
            foreach (var (n, m) in new[] { (a, b), (b, a) })
                if (Links.TryGetValue(n, out var to) && to.Remove(m) && to.Count == 0) Links.Remove(n);
        }

        public void Remove(int n)
        {
            if (!Links.Remove(n, out var to)) return;
            foreach (int m in to.Keys) if (Links.TryGetValue(m, out var back)) { back.Remove(n); if (back.Count == 0) Links.Remove(m); }
        }
    }

    /// <summary>Null when nothing is missing, or nothing missing can be proven.</summary>
    public static TaxiCompletion? Complete(IReadOnlyList<TaxiPath> nav, IReadOnlyList<Runway> runways,
        IReadOnlyList<OnlineTaxiway> online, IReadOnlyList<(double Lat, double Lon, string Kind)> onlineHolds, AirportGround ground)
    {
        var paint = ground.Lines;
        if (nav.Count == 0 || online.Count == 0 || (paint.Count == 0 && ground.Shapes.Count == 0)) return null;

        double lat0 = nav[0].StartLat, lon0 = nav[0].StartLon, perLat = 110574, perLon = 111320 * Math.Cos(lat0 * Math.PI / 180);
        P Local(double lat, double lon) => new(TaxiGeo.WrapDeltaDeg(lon - lon0) * perLon, (lat - lat0) * perLat);
        (double Lat, double Lon) World(P p) => (lat0 + p.Y / perLat, TaxiGeo.WrapDeltaDeg(lon0 + p.X / perLon));

        var navGrid = new Grid();
        for (int i = 0; i < nav.Count; i++)
            if (nav[i].Type != "P") navGrid.Add(new Seg(Local(nav[i].StartLat, nav[i].StartLon), Local(nav[i].EndLat, nav[i].EndLon), i));

        var paintGrid = new Grid();
        for (int l = 0; l < paint.Count; l++)
            for (int i = 0; i + 1 < paint[l].Points.Count; i++)
            {
                var s = new Seg(Local(paint[l].Points[i].Lat, paint[l].Points[i].Lon), Local(paint[l].Points[i + 1].Lat, paint[l].Points[i + 1].Lon), l);
                if ((s.B - s.A).Length < 3000) paintGrid.Add(s);
            }

        // one strip for a runway, whose two ends are a row each
        var strips = runways.Where(r => !r.IsClosed)
            .Select(r => new Strip(new Seg(Local(r.StartLat, r.StartLon), Local(r.EndLat, r.EndLon), -1), Math.Max(10, r.Width * 0.3048 / 2)))
            .DistinctBy(s => (s.Line.A.X, s.Line.A.Y).CompareTo((s.Line.B.X, s.Line.B.Y)) < 0 ? (s.Line.A, s.Line.B) : (s.Line.B, s.Line.A)).ToList();

        var (onTaxiways, onGrass) = KnownGround(nav, Local, navGrid, strips);
        var pavement = new Pavement(ground.Shapes, Local, onTaxiways, onGrass);
        var shift = OnlineShift(online, Local, navGrid);

        var net = new Net();
        var cuts = new Dictionary<int, List<P>>();
        var junctions = SharedVertices(online);
        var stretches = new List<Stretch>();
        foreach (var way in online)
        {
            if (way.Name.Contains("closed", StringComparison.OrdinalIgnoreCase)) continue;      // FAOR: "(CLOSED)"
            var samples = Look(way, (lat, lon) => Local(lat, lon) + shift, nav, navGrid, paintGrid, pavement, strips);
            (double, double)? JunctionAt(int i) => samples[i].Vertex >= 0 && junctions.Contains(way.Points[samples[i].Vertex]) ? way.Points[samples[i].Vertex] : null;
            foreach (var (from, to) in ProvenStretches(samples, i => JunctionAt(i) != null))
                stretches.Add(new Stretch(way.Name, samples, from, to, OnThePaint(samples, from, to), JunctionAt));
        }
        var meeting = MeetingPoints(stretches);
        var junctionNodes = new Dictionary<(double, double), int>();
        var alone = stretches.SelectMany(s => Enumerable.Range(s.From, s.To - s.From + 1).Select(s.Junction).OfType<(double, double)>().Distinct())
            .GroupBy(at => at).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet();
        foreach (var stretch in stretches) Lay(stretch, meeting, net, navGrid, strips, cuts, junctionNodes, alone);

        LinkAcrossRunways(net, strips, navGrid, cuts);
        Prune(net);
        DropWhatNavdataHas(net, nav, Local, navGrid);
        JoinTwins(net, stretches);
        Prune(net);
        TakeOutSpikes(net);
        DropWhatStaysOnRunways(net, strips);
        ForgetUnusedCuts(net, cuts);

        var runwayHolds = onlineHolds.Where(h => !h.Kind.Equals("intermediate", StringComparison.OrdinalIgnoreCase))
            .Select(h => (Local(h.Lat, h.Lon) + shift, h.Kind)).ToList();
        var holdPaint = HoldPaint(nav, Local, paintGrid, paint);
        var navHolds = NavHolds(nav, Local, navGrid, paintGrid, paint, holdPaint, strips, runwayHolds, cuts);
        int holds = navHolds.Count + AddHolds(net, holdPaint, paintGrid, paint, strips, runwayHolds);
        var crosses = ground.Shapes.Select(PaintedCross.CentreOf).OfType<(double Lat, double Lon)>().Select(c => Local(c.Lat, c.Lon)).ToList();
        return Result(net, nav, cuts, navHolds, Local, World, holds, crosses, navGrid);
    }

    /// <summary>Points two online taxiways have in common (the online map's own junctions).</summary>
    private static HashSet<(double, double)> SharedVertices(IReadOnlyList<OnlineTaxiway> online)
    {
        var seen = new HashSet<(double, double)>();
        var shared = new HashSet<(double, double)>();
        foreach (var way in online)
            foreach (var p in way.Points.Distinct())
                if (!seen.Add(p)) shared.Add(p);
        return shared;
    }

    private static List<Sample> Look(OnlineTaxiway way, Func<double, double, P> local, IReadOnlyList<TaxiPath> rows, Grid nav, Grid paint, Pavement pavement, List<Strip> strips)
    {
        var points = way.Points.Select(p => local(p.Lat, p.Lon)).ToList();
        var samples = new List<Sample>();
        for (int i = 0; i + 1 < points.Count; i++)
        {
            var d = points[i + 1] - points[i];
            int n = Math.Max(1, (int)Math.Ceiling(d.Length / StepMetres));
            for (int k = 0; k < n; k++) samples.Add(new Sample { At = points[i] + d * ((double)k / n), Direction = d, Vertex = k == 0 ? i : -1 });
        }
        samples.Add(new Sample { At = points[^1], Direction = points[^1] - points[^2], Vertex = points.Count - 1 });

        for (int i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            var line = paint.Nearest(s.At, PaintReachMetres, p => p.AngleTo(s.Direction) <= PaintAngleDeg);
            s.Painted = line != null;
            s.Laid = line?.At ?? s.At;
            s.OnRunway = strips.Any(r => r.Within(s.At, r.HalfWidth + RunwayEdgeMetres));
            s.Proven = s.Painted || pavement.Carries(s.At, s.Direction);
            s.Covered = nav.Nearest(s.Laid, s.Painted ? CoveredMetres : CoveredUnpaintedMetres, n => n.AngleTo(s.Direction) <= CoveredAngleDeg) != null
                // navdata is not always exact either: VIDP's K5 lies 12 m off its paint. One of the same name beside it is it.
                || (way.Name.Length > 0 && nav.Nearest(s.Laid, CoveredUnpaintedMetres, n => n.AngleTo(s.Direction) <= PaintAngleDeg
                        && way.Name.Equals(rows[n.Id].Name, StringComparison.OrdinalIgnoreCase)) != null)
                || strips.Any(r => r.Within(s.At, OnCentrelineMetres) && r.Line.AngleTo(s.Direction) < 20);
            samples[i] = s;
        }
        return samples;
    }

    /// <summary>The parts navdata does not have and the scenery does, as first and last sample.</summary>
    private static IEnumerable<(int From, int To)> ProvenStretches(List<Sample> samples, Func<int, bool> atJunction)
    {
        int i = 0;
        while (i < samples.Count)
        {
            if (samples[i].Covered) { i++; continue; }
            int end = i;
            while (end + 1 < samples.Count && !samples[end + 1].Covered) end++;

            // within [i, end]: join proven parts over short gaps; let an end run on to a junction or to navdata
            int from = -1, last = -1;
            for (int k = i; k <= end + 1; k++)
            {
                bool good = k <= end && (samples[k].Proven || samples[k].OnRunway);
                if (good)
                {
                    if (from < 0) from = k - i <= Steps(MaxJunctionGapMetres) && (i > 0 || atJunction(i)) ? i : k;
                    last = k;
                    continue;
                }
                bool over = k > end || k - last > Steps(MaxPaintGapMetres);
                if (from < 0 || !over) continue;
                int to = end - last <= Steps(MaxJunctionGapMetres) && (end + 1 < samples.Count || atJunction(end)) ? end : last;
                if (Proven(samples, from, to)) yield return (from, to);
                from = -1;
                if (to == end) break;
            }
            i = end + 1;
        }

        static int Steps(double metres) => (int)(metres / StepMetres);
    }

    private static bool Proven(List<Sample> samples, int from, int to)
    {
        int proven = 0, off = 0;
        for (int k = from; k <= to; k++)
            if (samples[k].Proven) proven++;
            else if (!samples[k].OnRunway) off++;
        return to > from && proven > 0 && proven >= MinProvenShare * (proven + off);
    }

    /// <summary>One proven stretch of an online taxiway: its samples and where each is laid; Junction gives the online
    /// map's own point where a sample is one.</summary>
    private sealed record Stretch(string Name, List<Sample> Samples, int From, int To, P[] Laid, Func<int, (double, double)?> Junction);

    /// <summary>Where a stretch lies: on the paint, and between painted parts as far off the online line as they are.</summary>
    private static P[] OnThePaint(List<Sample> samples, int from, int to)
    {
        // near the paint an unpainted sample keeps the offset the paint had there, so the line never jumps
        var laid = new P[to - from + 1];
        double Trust(int samplesAway) => Math.Max(0, 1 - samplesAway * StepMetres / PaintHoldsMetres);
        for (int k = from; k <= to; k++)
        {
            if (samples[k].Painted) { laid[k - from] = samples[k].Laid; continue; }
            int before = k, after = k;
            while (before >= from && !samples[before].Painted) before--;
            while (after <= to && !samples[after].Painted) after++;
            P b = before >= from ? (samples[before].Laid - samples[before].At) * Trust(k - before) : default;
            P a = after <= to ? (samples[after].Laid - samples[after].At) * Trust(after - k) : default;
            double share = before < from ? 1 : after > to ? 0 : (double)(k - before) / (after - before);
            laid[k - from] = samples[k].At + b * (1 - share) + a * share;
        }
        return laid;
    }

    /// <summary>
    /// Where the taxiways of each junction meet: the point nearest to all their laid lines. The online map's own point
    /// is up to 6 m off each of them, so laying the first and bending the rest to it gave a step to the side.
    /// </summary>
    private static Dictionary<(double, double), P> MeetingPoints(List<Stretch> stretches)
    {
        var lines = new Dictionary<(double, double), List<(P At, P Direction, double Weight)>>();
        foreach (var s in stretches)
            for (int k = s.From; k <= s.To; k++)
                if (s.Junction(k) is { } key)
                    (lines.TryGetValue(key, out var list) ? list : lines[key] = new())
                        .Add((s.Laid[k - s.From], s.Samples[k].Direction, s.Samples[k].Painted ? 1 : 0.1));

        return lines.ToDictionary(l => l.Key, l =>
        {
            double all = l.Value.Sum(v => v.Weight), xx = 0, xy = 0, yy = 0, x = 0, y = 0;
            var middle = l.Value.Aggregate(default(P), (sum, v) => sum + v.At * (v.Weight / all));
            foreach (var (at, direction, weight) in l.Value)
            {
                if (direction.Length < 0.01) continue;
                var c = new P(-direction.Y, direction.X) * (1 / direction.Length);
                double off = c.X * (at.X - middle.X) + c.Y * (at.Y - middle.Y);
                xx += weight * c.X * c.X; xy += weight * c.X * c.Y; yy += weight * c.Y * c.Y; x += weight * c.X * off; y += weight * c.Y * off;
            }
            double det = xx * yy - xy * xy;
            if (det < 0.01 * all * all) return middle;                         // all in one line
            var move = new P((x * yy - y * xy) / det, (y * xx - x * xy) / det);
            return move.Length <= JunctionReachMetres ? middle + move : middle;
        });
    }

    /// <summary>Bends a stretch gently to the meeting points of its junctions.</summary>
    private static P[] ToTheJunctions(Stretch s, Dictionary<(double, double), P> meeting)
    {
        var laid = (P[])s.Laid.Clone();
        int before = -1, reach = (int)(BlendMetres / StepMetres);
        for (int k = 0; k < laid.Length; k++)
        {
            if (s.Junction(s.From + k) is not { } key) continue;
            var move = meeting[key] - s.Laid[k];
            // full at the junction, nothing at the one before or after it or BlendMetres away
            for (int i = Math.Max(k - reach, before + 1); i < k; i++) laid[i] += move * Math.Min(1 - (k - i) / (double)reach, before < 0 ? 1 : (i - before) / (double)(k - before));
            int next = k + 1;
            while (next < laid.Length && s.Junction(s.From + next) == null) next++;
            for (int i = k; i < Math.Min(next, k + reach); i++) laid[i] += move * Math.Min(1 - (i - k) / (double)reach, next == laid.Length ? 1 : (next - i) / (double)(next - k));
            before = k;
        }
        WithoutSteps(laid, k => s.Junction(s.From + k) != null);
        return laid;
    }

    /// <summary>Takes the steps to the side out of a line: two turns of 20 degrees or more one way and back within three
    /// points, where the paint of another line lay nearer. The points round it are drawn together; a true corner turns
    /// one way only and stays.</summary>
    private static void WithoutSteps(P[] line, Func<int, bool> stays)
    {
        double Signed(int k)
        {
            P a = line[k] - line[k - 1], b = line[k + 1] - line[k];
            return a.Length < 0.1 || b.Length < 0.1 ? 0 : Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y) * 180 / Math.PI;
        }
        for (int round = 0; round < 12; round++)
        {
            var draw = new HashSet<int>();
            for (int k = 1; k + 1 < line.Length; k++)
                for (int m = k + 1; m <= k + 3 && m + 1 < line.Length; m++)
                    if (Signed(k) is var one && Signed(m) is var two && Math.Abs(one) >= 20 && Math.Abs(two) >= 20 && one * two < 0)
                        for (int i = Math.Max(1, k - 3); i <= Math.Min(line.Length - 2, m + 3); i++) if (!stays(i)) draw.Add(i);
            if (draw.Count == 0) return;
            var old = (P[])line.Clone();
            foreach (int i in draw) line[i] = old[i] * 0.5 + (old[i - 1] + old[i + 1]) * 0.25;
        }
    }

    /// <summary>Lays one stretch and joins its ends, and every navdata taxiway it crosses.</summary>
    private static void Lay(Stretch stretch, Dictionary<(double, double), P> meeting, Net net, Grid nav, List<Strip> strips,
        Dictionary<int, List<P>> cuts, Dictionary<(double, double), int> junctionNodes, HashSet<(double, double)> alone)
    {
        var (name, samples, from, to, _, junction) = stretch;
        var laid = ToTheJunctions(stretch, meeting);
        // Only where the online map itself stops is a long gap bridged. At a junction the line must be right there, or,
        // where nothing else is laid from it, as near as the taxiway it ends at may lie off its own paint.
        double Reach(int end, int outward) => junction(end) is { } at ? alone.Contains(at) ? CoveredUnpaintedMetres : CoveredMetres
            : end + outward < 0 || end + outward >= samples.Count ? JoinMetres : CoveredMetres;
        int previous = Join(samples, from, -1, Reach(from, -1), net, nav, cuts), end = Join(samples, to, +1, Reach(to, +1), net, nav, cuts);
        // The join may lie abeam a later point: the ones before it would lead back and out again.
        while (previous >= 0 && to - from > 1 && from - stretch.From < 3 && junction(from) == null && Turn(laid[from - stretch.From] - net.At[previous], laid[from + 1 - stretch.From] - laid[from - stretch.From]) > JoinTurnDeg) from++;
        while (end >= 0 && to - from > 1 && stretch.To - to < 3 && junction(to) == null && Turn(laid[to - stretch.From] - laid[to - 1 - stretch.From], net.At[end] - laid[to - stretch.From]) > JoinTurnDeg) to--;
        P last = default;
        for (int k = from; k <= to; k++)
        {
            var at = laid[k - stretch.From];
            int node;
            if (junction(k) is { } key)
            {
                if (!junctionNodes.TryGetValue(key, out node)) junctionNodes[key] = node = net.Add(meeting[key]);
                at = net.At[node];
            }
            else node = net.Add(at);

            if (strips.Any(r => r.Within(at, r.HalfWidth))) net.Anchors.Add(node);
            if (k > from)
                foreach (int crossing in Crossings(last, at, net, nav, cuts)) { net.Link(previous, crossing, name); previous = crossing; }
            if (previous >= 0) net.Link(previous, node, name);
            (previous, last) = (node, at);
        }
        if (end >= 0) net.Link(previous, end, name);
    }

    /// <summary>Takes out the points a line goes back from: two bends the online map draws as one line meet in a tip,
    /// and a join can lie a little behind the point before it. Laid every 5 m, a real bend turns a few degrees a point.</summary>
    private static void TakeOutSpikes(Net net)
    {
        bool Free(int n) => !net.Anchors.Contains(n) && net.Links[n].Count == 2;
        var open = new Queue<int>(net.Links.Keys);
        while (open.TryDequeue(out int n))
        {
            if (!net.Links.TryGetValue(n, out var links) || links.Count != 2) continue;
            int a = links.Keys.First(), b = links.Keys.Last();
            if (Turn(net.At[n] - net.At[a], net.At[b] - net.At[n]) < SpikeDeg) continue;
            int near = (net.At[a] - net.At[n]).Length < (net.At[b] - net.At[n]).Length ? a : b, tip = Free(n) ? n : near;
            // Two taxiways may leave one navdata point close together: that is a fork, not a spike, and each goes on.
            if (!Free(tip) || (net.At[n] - net.At[near]).Length > 2 * StepMetres) continue;
            var (from, to) = (net.Links[tip].First(), net.Links[tip].Last());
            net.Remove(tip);
            net.Link(from.Key, to.Key, from.Value);
            open.Enqueue(n); open.Enqueue(from.Key); open.Enqueue(to.Key);
        }
    }

    /// <summary>
    /// Points of two lines in one place become one, and a piece two taxiways then share is there once, called after the
    /// longer one: a bend is laid on the same paint as the taxiway it runs into, and a route read "A, A10, A".
    /// </summary>
    private static void JoinTwins(Net net, List<Stretch> stretches)
    {
        var metres = stretches.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.Key.Length == 0 ? -1 : g.Sum(s => s.To - s.From));
        void LinkOnce(int a, int b, string name)
        {
            if (!(net.Links.TryGetValue(a, out var has) && has.TryGetValue(b, out string? other) && metres.GetValueOrDefault(other) >= metres.GetValueOrDefault(name)))
                net.Link(a, b, name);
        }

        const double cell = 2 * StepMetres;             // no piece laid along a line is longer
        (int X, int Y) CellOf(int n) => ((int)Math.Floor(net.At[n].X / cell), (int)Math.Floor(net.At[n].Y / cell));
        var kept = new Dictionary<(int, int), List<int>>();
        IEnumerable<int> Near(int n)
        {
            var (x, y) = CellOf(n);
            for (int i = x - 1; i <= x + 1; i++)
                for (int j = y - 1; j <= y + 1; j++)
                    if (kept.TryGetValue((i, j), out var there)) foreach (int m in there) if (m != n) yield return m;
        }

        foreach (int n in net.Links.Keys.OrderBy(n => !net.NavAnchors.Contains(n)).ThenBy(n => n).ToList())
        {
            int twin = net.NavAnchors.Contains(n) || !net.Links.ContainsKey(n) ? -1 : Near(n).Where(m => (net.At[m] - net.At[n]).Length < TwinMetres).DefaultIfEmpty(-1).First();
            if (twin < 0)
            {
                (kept.TryGetValue(CellOf(n), out var list) ? list : kept[CellOf(n)] = new()).Add(n);
                continue;
            }
            var own = net.Links[n].ToList();
            net.Remove(n);
            foreach (var (to, name) in own) LinkOnce(twin, to, name);
            if (net.Anchors.Contains(n)) net.Anchors.Add(twin);
        }

        // Laid 5 m apart, the points of one line lie between those of the other: each goes into the piece it lies on.
        foreach (int n in kept.Values.SelectMany(list => list).Where(n => !net.NavAnchors.Contains(n)).ToList())
            foreach (int a in Near(n).ToList())
                foreach (var (b, name) in net.Links.TryGetValue(a, out var links) ? links.ToList() : new())
                {
                    if (b < a || b == n || !net.Links.TryGetValue(n, out var ways)) continue;
                    var piece = new Seg(net.At[a], net.At[b], 0);
                    var on = piece.Nearest(net.At[n]);
                    if ((on - net.At[n]).Length >= TwinMetres || (on - piece.A).Length < 0.1 || (on - piece.B).Length < 0.1) continue;
                    if (!ways.Keys.Any(m => piece.AngleTo(net.At[m] - net.At[n]) < TwinDeg)) continue;     // one line crossing another
                    net.Unlink(a, b);
                    LinkOnce(a, n, name);
                    LinkOnce(n, b, name);
                }
    }

    /// <summary>
    /// The navdata point the end of a stretch joins, or -1. Where the online taxiway goes on along navdata,
    /// the point where the two lines have come together; else the nearest navdata line at the open end.
    /// </summary>
    private static int Join(List<Sample> samples, int end, int outward, double reach, Net net, Grid nav, Dictionary<int, List<P>> cuts)
    {
        (Seg Seg, P At, double Metres)? best = null;
        for (int k = end + outward, steps = 0; k >= 0 && k < samples.Count && samples[k].Covered && steps * StepMetres <= BackToJoinMetres; k += outward, steps++)
        {
            if (nav.Nearest(samples[k].Laid, CoveredUnpaintedMetres, s => s.AngleTo(samples[k].Direction) <= CoveredAngleDeg) is not { } here) break;
            if (best == null || here.Metres < best.Value.Metres - 0.5) best = here;
            if (here.Metres < 1.5) break;
        }
        best ??= nav.Nearest(samples[end].Laid, reach);
        return best is { } found ? NavNode(net, found.Seg, found.At, cuts) : -1;
    }

    private static IEnumerable<int> Crossings(P a, P b, Net net, Grid nav, Dictionary<int, List<P>> cuts)
    {
        var d = b - a;
        var found = new List<(double T, Seg Seg, P At)>();
        foreach (var s in nav.Around(a).Distinct())
        {
            var e = s.B - s.A;
            double det = d.X * e.Y - d.Y * e.X;
            if (Math.Abs(det) < 1e-6 || s.AngleTo(d) < 15) continue;
            var o = s.A - a;
            double t = (o.X * e.Y - o.Y * e.X) / det, u = (o.X * d.Y - o.Y * d.X) / det;
            if (t is > 0 and <= 1 && u is >= 0 and <= 1) found.Add((t, s, a + d * t));
        }
        foreach (var (_, seg, at) in found.OrderBy(f => f.T).ToList()) yield return NavNode(net, seg, at, cuts);
    }

    /// <summary>The node for a point on a navdata row: its own end when that is as near as makes no
    /// difference, else a cut in the row.</summary>
    private static int NavNode(Net net, Seg row, P at, Dictionary<int, List<P>> cuts)
    {
        const double same = 3.0;
        if ((at - row.A).Length < same) at = row.A;
        else if ((at - row.B).Length < same) at = row.B;
        else
        {
            if (!cuts.TryGetValue(row.Id, out var list)) cuts[row.Id] = list = new();
            int near = list.FindIndex(c => (c - at).Length < same);
            if (near >= 0) at = list[near];
            else list.Add(at);
        }
        foreach (int n in net.NavAnchors) if (net.At[n] == at) return n;
        int node = net.Add(at);
        net.Anchors.Add(node);
        net.NavAnchors.Add(node);
        return node;
    }

    /// <summary>
    /// The online map ends the taxiways of both sides ON the runway, each at a point of its own. Two opposite each
    /// other are one way across; without it everything beyond a runway would hang on nothing. They are linked where
    /// they come nearest without turning back, not at their ends: an entry curves along the runway, away from the
    /// one opposite. The pavement there is the runway itself, so no other proof is needed. A rapid exit is a way across
    /// only for a part that hangs on nothing else: Singapore's A7 so became an exit to both sides.
    /// </summary>
    private static void LinkAcrossRunways(Net net, List<Strip> strips, Grid nav, Dictionary<int, List<P>> cuts)
    {
        foreach (var strip in strips)
        {
            var along = strip.Line.B - strip.Line.A;
            double Side(P p) => along.X * (p.Y - strip.Line.A.Y) - along.Y * (p.X - strip.Line.A.X);
            // An entry ends on the runway: at a loose end, or in one point with others of its side (WSSS A1 and A2), its
            // branches then all leading away from the centreline and off the runway. Every way starts with that end.
            var entries = net.Links.Where(l => !net.NavAnchors.Contains(l.Key) && strip.Within(net.At[l.Key], strip.HalfWidth)
                                               && (l.Value.Count == 1 ? net.Anchors.Contains(l.Key) : l.Value.Keys.All(m => strip.Metres(net.At[m]) > strip.Metres(net.At[l.Key]))))
                .Select(l => (Loose: l.Value.Count == 1, Ways: l.Value.Keys.Select(m => OnRunway(net, l.Key, m, strip))
                    .Select(way => (Way: way, Side: Math.Sign(Side(net.At[way[^1]])))).ToList()))
                .Where(e => e.Loose || (e.Ways.All(w => strip.Metres(net.At[w.Way[^1]]) >= strip.HalfWidth) && e.Ways.Select(w => w.Side).Distinct().Count() == 1))
                .SelectMany(e => e.Ways).ToList();
            // How the aircraft comes to point i of an entry from outside, the other way round how it leaves there.
            P Inward(List<int> way, int i) => net.At[way[i]] - net.At[way[i + 1]];

            bool Square(List<int> way) => strip.Line.AngleTo(Inward(way, way.Count - 2)) >= CrossingAngleDeg;

            var ways = new List<(double Cost, int From, List<int> A, List<int>? B, int To, (Seg Seg, P At)? Nav)>();
            foreach (var a in entries)
                for (int i = 0; i + 1 < a.Way.Count; i++)
                {
                    var at = net.At[a.Way[i]];
                    foreach (var b in entries.Where(b => a.Side < b.Side))
                        for (int j = 0; j + 1 < b.Way.Count; j++)
                            if (net.At[b.Way[j]] - at is var step && step.Length <= CrossRunwayMetres)
                                ways.Add((CrossingCost(Inward(a.Way, i), step, Inward(b.Way, j) * -1), a.Way[i], a.Way, b.Way, b.Way[j], null));
                    // … and one with nothing added opposite may still have a taxiway of navdata there
                    P Out(Seg s) => strip.Metres(s.A) > strip.Metres(s.B) ? s.A : s.B;
                    if (nav.Nearest(at, CrossRunwayMetres, s => strip.Metres(s.A) < strip.HalfWidth + RunwayEdgeMetres != strip.Metres(s.B) < strip.HalfWidth + RunwayEdgeMetres
                            && Math.Sign(Side(Out(s))) == -a.Side) is { } opposite)
                        ways.Add((CrossingCost(Inward(a.Way, i), opposite.At - at, Out(opposite.Seg) - opposite.At), a.Way[i], a.Way, null, -1, (opposite.Seg, opposite.At)));
                }
            ways.RemoveAll(w => w.Cost == double.MaxValue);

            var done = new HashSet<int>();
            foreach (bool square in new[] { true, false })
                foreach (var w in ways.OrderBy(w => w.B == null).ThenBy(w => w.Cost))
                {
                    if (done.Contains(w.A[0]) || (w.B != null && done.Contains(w.B[0]))) continue;
                    if (square ? !Square(w.A) || (w.B != null && !Square(w.B)) : HangsOnNavdata(net, w.A[0]) && (w.B == null || HangsOnNavdata(net, w.B[0]))) continue;
                    string name = net.Links[w.From].Values.First();
                    net.Link(w.From, w.Nav is { } there ? NavNode(net, there.Seg, there.At, cuts) : w.To, name);
                    done.Add(w.A[0]);
                    if (w.B == null) continue;
                    done.Add(w.B[0]);
                    // One may come onto the centreline further along than the other: also down the runway from end to end,
                    // where the aircraft lines up, not only across to a point beyond it and back.
                    var apart = net.At[w.B[0]] - net.At[w.A[0]];
                    if (apart.Length <= CrossRunwayMetres && strip.Metres(net.At[w.A[0]]) <= OnCentrelineMetres && strip.Metres(net.At[w.B[0]]) <= OnCentrelineMetres
                        && (Turn(Inward(w.A, 0), apart) <= CrossTurnDeg || Turn(Inward(w.B, 0), apart * -1) <= CrossTurnDeg))
                        net.Link(w.A[0], w.B[0], name);
                }
        }
    }

    private static bool HangsOnNavdata(Net net, int start)
    {
        var part = new List<int> { start };
        var seen = new HashSet<int> { start };
        for (int i = 0; i < part.Count; i++)
        {
            if (net.NavAnchors.Contains(part[i])) return true;
            foreach (int m in net.Links[part[i]].Keys) if (seen.Add(m)) part.Add(m);
        }
        return false;
    }

    /// <summary>What a link across a runway costs: its length and, at 0.3 m a degree, the turns onto and off it. A few
    /// metres more on the runway are better than two square corners there.</summary>
    private static double CrossingCost(P come, P link, P go)
    {
        double onto = Turn(come, link), off = Turn(link, go);
        return onto > CrossTurnDeg || off > CrossTurnDeg ? double.MaxValue : link.Length + 0.3 * (onto + off);
    }

    /// <summary>Degrees between two directions, 0 straight on, 180 back.</summary>
    private static double Turn(P from, P to) => Math.Abs(Math.Atan2(from.X * to.Y - from.Y * to.X, from.X * to.X + from.Y * to.Y)) * 180 / Math.PI;

    /// <summary>The points of an entry from its end on the runway, by one of its branches, to the first one off it.</summary>
    private static List<int> OnRunway(Net net, int node, int next, Strip strip)
    {
        var way = new List<int> { node, next };
        while (strip.Metres(net.At[way[^1]]) < strip.HalfWidth)
        {
            var on = net.Links[way[^1]].Keys.Where(m => m != way[^2]).ToList();
            if (on.Count != 1 || way.Contains(on[0])) break;
            way.Add(on[0]);
        }
        return way;
    }

    /// <summary>Takes out every short loose end, then every part that never reaches navdata.</summary>
    private static void Prune(Net net)
    {
        var loose = new Queue<int>(net.Links.Where(l => l.Value.Count == 1 && !net.Anchors.Contains(l.Key)).Select(l => l.Key));
        while (loose.Count > 0)
        {
            int n = loose.Dequeue(), before = -1;
            if (!net.Links.TryGetValue(n, out var first) || first.Count > 1) continue;
            var branch = new List<int>();
            double metres = 0;
            while (!net.Anchors.Contains(n) && net.Links[n].Count <= 2 && net.Links[n].Keys.Where(m => m != before).Take(1).ToList() is { Count: 1 } next)
            {
                branch.Add(n);
                metres += (net.At[n] - net.At[next[0]]).Length;
                (before, n) = (n, next[0]);
            }
            if (metres >= DeadEndMetres) continue;
            foreach (int b in branch) net.Remove(b);
            if (!net.Anchors.Contains(n) && net.Links.TryGetValue(n, out var left) && left.Count == 1) loose.Enqueue(n);
        }

        var seen = new HashSet<int>();
        foreach (int start in net.Links.Keys.ToList())
        {
            if (!seen.Add(start)) continue;
            var part = new List<int> { start };
            for (int i = 0; i < part.Count; i++)
                if (net.Links.TryGetValue(part[i], out var to))
                    foreach (int m in to.Keys) if (seen.Add(m)) part.Add(m);
            if (!part.Any(net.NavAnchors.Contains))
                foreach (int n in part) net.Remove(n);
        }
    }

    /// <summary>Forgets the cuts nothing joins any more.</summary>
    private static void ForgetUnusedCuts(Net net, Dictionary<int, List<P>> cuts)
    {
        var used = net.NavAnchors.Where(net.Links.ContainsKey).Select(n => net.At[n]).ToHashSet();
        foreach (int row in cuts.Keys.ToList())
        {
            cuts[row].RemoveAll(c => !used.Contains(c));
            if (cuts[row].Count == 0) cuts.Remove(row);
        }
    }

    /// <summary>
    /// Runway holding points on the added taxiways, each ON a painted line across the taxiway: a line of the
    /// paint this scenery uses at the holding points navdata has, or, where that paint cannot be told from
    /// the rest, any line across at a holding point of the online map. Where neither is there none is made up; the
    /// route's own stop before a runway needs no such point.
    /// </summary>
    private static int AddHolds(Net net, Guid? holdPaint, Grid paintGrid, IReadOnlyList<PaintedLine> paint,
        List<Strip> strips, List<(P At, string Kind)> online)
    {
        int added = 0;
        foreach (var strip in strips)
        {
            var found = new List<(int A, int B, P At, string Name, string Type)>();
            foreach (var (a, to) in net.Links)
                foreach (var (b, name) in to)
                {
                    if (a > b) continue;
                    P from = net.At[a], step = net.At[b] - from;
                    if (!strip.Within(from, HoldNearRunwayMetres) || strip.Metres(from) < strip.HalfWidth + RunwayEdgeMetres || strip.Line.AngleTo(step) < 15) continue;
                    foreach (var s in paintGrid.Around(from))
                    {
                        if (s.AngleTo(step) < 55 || Crossing(from, step, s) is not { } at) continue;
                        var hold = online.Where(h => (h.At - at).Length < HoldPaintMetres).Select(h => h.Kind).FirstOrDefault();
                        if (holdPaint is { } own ? paint[s.Id].Material != own : hold == null) continue;
                        found.Add((a, b, at, name, string.Equals(hold, "ILS", StringComparison.OrdinalIgnoreCase) ? "IHS" : "HS"));
                    }
                }
            // the line nearest the runway is the runway's; one farther out counts only as the online map's ILS hold
            var kept = new HashSet<int>();
            foreach (var h in found.OrderBy(f => strip.Metres(f.At)))
            {
                if (kept.Any(k => (net.At[k] - h.At).Length < (h.Type == "IHS" ? HoldPaintMetres : 5))
                    || (h.Type != "IHS" && HoldNearerTheRunway(net, strip.Metres(net.At[h.A]) < strip.Metres(net.At[h.B]) ? h.A : h.B, h.At, strip, kept))
                    || !net.Links.TryGetValue(h.A, out var links) || !links.Remove(h.B)) continue;
                net.Links[h.B].Remove(h.A);
                int node = net.Add(h.At, h.Type);
                net.Link(h.A, node, h.Name);
                net.Link(node, h.B, h.Name);
                kept.Add(node);
                added++;
            }
        }
        return added;
    }

    /// <summary>Whether the way from a painted line on to the runway already has a holding point. Followed point by
    /// point, always nearer the runway: the line on the runway's other side, or on the next entry, is not on it,
    /// however near it lies and whatever it is called.</summary>
    private static bool HoldNearerTheRunway(Net net, int start, P from, Strip strip, HashSet<int> kept)
    {
        var seen = new HashSet<int> { start };
        var open = new Queue<int>();
        open.Enqueue(start);
        while (open.TryDequeue(out int n))
        {
            if (kept.Contains(n)) return true;
            double metres = strip.Metres(net.At[n]);
            if (metres < strip.HalfWidth || !net.Links.TryGetValue(n, out var to)) continue;
            foreach (int m in to.Keys)
                if (strip.Metres(net.At[m]) < metres && (net.At[m] - from).Length < HoldNearRunwayMetres && seen.Add(m)) open.Enqueue(m);
        }
        return false;
    }

    /// <summary>
    /// Holding points on navdata's OWN taxiways, where navdata has none within <see cref="NoHoldWithinMetres"/> (at ORBI,
    /// LIRA and OERS it has not one at the whole airport). Here a painted line across the taxiway AND a runway holding
    /// position of the online map at it are both needed. Each becomes a cut of its row, returned with its type.
    /// </summary>
    private static Dictionary<P, string> NavHolds(IReadOnlyList<TaxiPath> nav, Func<double, double, P> local, Grid navGrid, Grid paintGrid,
        IReadOnlyList<PaintedLine> paint, Guid? holdPaint, List<Strip> strips, List<(P At, string Kind)> online, Dictionary<int, List<P>> cuts)
    {
        var known = new List<P>();
        foreach (var row in nav)
        {
            if (row.StartType.Contains("HS", StringComparison.Ordinal)) known.Add(local(row.StartLat, row.StartLon));
            if (row.EndType.Contains("HS", StringComparison.Ordinal)) known.Add(local(row.EndLat, row.EndLon));
        }

        var found = new List<(string Kind, List<(int Row, P At, Guid Paint, double Metres, double Off, double FromRunway)> Places)>();
        foreach (var hold in online)
        {
            if (!strips.Any(s => s.Within(hold.At, HoldNearRunwayMetres)) || strips.Any(s => s.Within(hold.At, s.HalfWidth + RunwayEdgeMetres))
                || known.Any(k => (k - hold.At).Length < NoHoldWithinMetres)) continue;
            var places = new List<(int Row, P At, Guid Paint, double Metres, double Off, double FromRunway)>();
            foreach (var row in navGrid.Around(hold.At).Distinct())
            {
                var step = row.B - row.A;
                if (step.Length < 4 * HoldFromRowEndMetres || (row.Nearest(hold.At) - hold.At).Length > HoldPaintMetres
                    || strips.Any(s => s.Within(hold.At, HoldNearRunwayMetres) && s.Line.AngleTo(step) < 15)) continue;
                var lines = paintGrid.Around(hold.At).Distinct().Where(s => s.AngleTo(step) >= 55 && (holdPaint is not { } own || paint[s.Id].Material == own))
                    .Select(s => (At: Crossing(row.A, step, s), paint[s.Id].Material));
                foreach (var (line, material) in lines)
                {
                    if (line is not { } on || (on - hold.At).Length >= HoldPaintMetres || strips.Any(s => s.Within(on, s.HalfWidth + RunwayEdgeMetres))) continue;
                    double along = Math.Clamp((on - row.A).Length, HoldFromRowEndMetres, step.Length - HoldFromRowEndMetres);
                    var at = row.A + step * (along / step.Length);
                    places.Add((row.Id, at, material, (on - hold.At).Length, (row.Nearest(hold.At) - hold.At).Length, strips.Min(s => s.Metres(at))));
                }
            }
            if (places.Count > 0) found.Add((hold.Kind, places));
        }

        // What the bars are painted with: the paint nearest the holding positions of the whole airport. At LIRA another
        // line crosses each taxiway some 10 m before the bar and one as far after it, both of one other paint.
        var likely = found.SelectMany(f => f.Places.GroupBy(p => p.Paint).Select(g => (Paint: g.Key, Close: HoldPaintMetres - g.Min(p => p.Metres))))
            .GroupBy(p => p.Paint).OrderByDescending(g => g.Sum(p => p.Close)).Select(g => g.Key).ToList();
        var holds = new Dictionary<P, string>();
        foreach (var (kind, places) in found)
        {
            // One point for one holding position: LIRA AF got a second 12 m on, on the next row. Of several bars on the
            // taxiway it is at, the one farthest from the runway: a stop past the first would be on the wrong side of it.
            string taxiway = nav[places.MinBy(p => p.Off).Row].Name;
            var on = places.Where(p => nav[p.Row].Name == taxiway).ToList();
            var bar = likely.First(m => on.Any(p => p.Paint == m));
            var place = on.Where(p => p.Paint == bar).MaxBy(p => p.FromRunway);
            if (holds.Keys.Any(h => (h - place.At).Length < 2 * HoldPaintMetres)) continue;
            holds[place.At] = string.Equals(kind, "ILS", StringComparison.OrdinalIgnoreCase) ? "IHS" : "HS";
            (cuts.TryGetValue(place.Row, out var list) ? list : cuts[place.Row] = new()).Add(place.At);
        }
        return holds;
    }

    private static P? Crossing(P from, P step, Seg s)
    {
        var e = s.B - s.A;
        double det = step.X * e.Y - step.Y * e.X;
        if (Math.Abs(det) < 1e-6) return null;
        var o = s.A - from;
        double t = (o.X * e.Y - o.Y * e.X) / det, u = (o.X * step.Y - o.Y * step.X) / det;
        return t is > 0 and <= 1 && u is >= 0 and <= 1 ? from + step * t : null;      // … or right on its far point: that is every 5 m
    }

    /// <summary>The paint lying across the taxiway at most of navdata's own holding points, when it is not
    /// also what the centrelines are painted with; else null.</summary>
    private static Guid? HoldPaint(IReadOnlyList<TaxiPath> nav, Func<double, double, P> local, Grid paintGrid, IReadOnlyList<PaintedLine> paint)
    {
        var holds = new Dictionary<P, P>();
        var across = new Dictionary<Guid, int>();
        var along = new Dictionary<Guid, int>();
        int looked = 0;
        foreach (var row in nav)
        {
            if (row.Type == "P") continue;
            P a = local(row.StartLat, row.StartLon), b = local(row.EndLat, row.EndLon);
            if (row.StartType.Contains("HS", StringComparison.Ordinal)) holds[a] = b - a;
            if (row.EndType.Contains("HS", StringComparison.Ordinal)) holds[b] = b - a;
            looked++;
            foreach (var m in paintGrid.Around((a + b) * 0.5).Where(s => s.AngleTo(b - a) < 20 && (s.Nearest((a + b) * 0.5) - (a + b) * 0.5).Length < 3).Select(s => paint[s.Id].Material).Distinct())
                along[m] = along.GetValueOrDefault(m) + 1;
        }
        if (holds.Count < 4) return null;
        foreach (var (at, direction) in holds)
            foreach (var m in paintGrid.Around(at).Where(s => s.AngleTo(direction) > 55 && (s.Nearest(at) - at).Length < HoldPaintMetres).Select(s => paint[s.Id].Material).Distinct())
                across[m] = across.GetValueOrDefault(m) + 1;
        var best = across.OrderByDescending(m => m.Value).FirstOrDefault();
        return best.Value >= 0.6 * holds.Count && along.GetValueOrDefault(best.Key) < 0.1 * looked ? best.Key : null;
    }

    private static TaxiCompletion? Result(Net net, IReadOnlyList<TaxiPath> nav, Dictionary<int, List<P>> cuts,
        Dictionary<P, string> navHolds, Func<double, double, P> local, Func<P, (double Lat, double Lon)> world, int holds, List<P> crosses, Grid navGrid)
    {
        double usual = Median(nav.Where(n => n.Type != "P" && n.Width > 0).Select(n => n.Width));
        var widths = nav.Where(n => n.Type != "P" && n.Width > 0 && n.Name.Length > 0).GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => Median(g.Select(n => n.Width)), StringComparer.OrdinalIgnoreCase);

        var added = new List<TaxiPath>();
        var lines = new List<Seg>();                    // the same pieces in metres
        double metres = 0;
        foreach (var chain in Chains(net))
        {
            var kept = Simplify(chain.Nodes.Select(n => net.At[n]).ToList());
            for (int i = 0; i + 1 < kept.Count; i++)
            {
                int a = chain.Nodes[kept[i]], b = chain.Nodes[kept[i + 1]];
                var (lat1, lon1) = world(net.At[a]);
                var (lat2, lon2) = world(net.At[b]);
                metres += (net.At[a] - net.At[b]).Length;
                lines.Add(new Seg(net.At[a], net.At[b], added.Count));
                added.Add(new TaxiPath
                {
                    TaxiPathId = -1 - added.Count, AirportId = nav[0].AirportId, Type = "T", Name = chain.Name, NameFromOnlineSource = true, FromScenery = true,
                    Width = widths.TryGetValue(chain.Name, out double w) ? w : usual,
                    StartLat = lat1, StartLon = lon1, StartType = net.Type[a], EndLat = lat2, EndLon = lon2, EndType = net.Type[b],
                });
            }
        }
        if (added.Count == 0 && navHolds.Count == 0) return null;

        // Each cross closes the one piece it lies on, not every piece that touches there, and none when it lies on a
        // taxiway of navdata's own.
        foreach (var c in crosses)
        {
            var near = lines.Select(l => (l.Id, Metres: (l.Nearest(c) - c).Length)).Where(l => l.Metres <= CrossReachMetres).ToList();
            if (near.Count > 0 && !(navGrid.Nearest(c, CrossReachMetres)?.Metres < near.Min(l => l.Metres))) added[near.OrderBy(l => Math.Round(l.Metres, 1)).ThenBy(l => added[l.Id].Name.Length == 0).First().Id].MarkedClosed = true;
        }

        var ordered = cuts.ToDictionary(c => c.Key, c =>
        {
            var start = local(nav[c.Key].StartLat, nav[c.Key].StartLon);
            return (IReadOnlyList<(double, double, string)>)c.Value.OrderBy(p => (p - start).Length)
                .Select(p => (world(p).Lat, world(p).Lon, navHolds.GetValueOrDefault(p, TaxiCompletion.Plain))).ToList();
        });
        return new TaxiCompletion(added, ordered, metres, holds);
    }

    /// <summary>The network as lines between its junctions, holding points, joins and changes of name.</summary>
    private static IEnumerable<(string Name, List<int> Nodes)> Chains(Net net)
    {
        bool Ends(int n) => net.Links[n].Count != 2 || net.NavAnchors.Contains(n) || net.Type[n] != TaxiCompletion.Plain
                            || net.Links[n].Values.Distinct().Count() > 1;
        var done = new HashSet<(int, int)>();
        foreach (bool ends in new[] { true, false })                    // the second round takes what is left: closed rings
            foreach (int start in net.Links.Keys.OrderBy(n => n).ToList())
            {
                if (Ends(start) != ends) continue;
                foreach (var (first, name) in net.Links[start].OrderBy(l => l.Key).ToList())
                {
                    if (done.Contains((start, first))) continue;
                    var nodes = new List<int> { start, first };
                    done.Add((start, first)); done.Add((first, start));
                    while (!Ends(nodes[^1]) && nodes[^1] != start)
                    {
                        int next = net.Links[nodes[^1]].Keys.First(m => m != nodes[^2]);
                        if (!done.Add((nodes[^1], next))) break;
                        done.Add((next, nodes[^1]));
                        nodes.Add(next);
                    }
                    yield return (name, nodes);
                }
            }
    }

    /// <summary>Which points a line needs to stay within half a metre of itself (Douglas-Peucker).</summary>
    private static List<int> Simplify(List<P> line)
    {
        var keep = new SortedSet<int> { 0, line.Count - 1 };
        var open = new Stack<(int, int)>();
        open.Push((0, line.Count - 1));
        while (open.Count > 0)
        {
            var (a, b) = open.Pop();
            var s = new Seg(line[a], line[b], 0);
            int worst = -1; double most = 0.5;
            for (int i = a + 1; i < b; i++)
            {
                double d = (s.Nearest(line[i]) - line[i]).Length;
                if (d > most) (worst, most) = (i, d);
            }
            if (worst < 0) continue;
            keep.Add(worst);
            open.Push((a, worst)); open.Push((worst, b));
        }
        return keep.ToList();
    }

    private static double Median(IEnumerable<double> values)
    {
        var v = values.OrderBy(x => x).ToList();
        return v.Count == 0 ? 75 : v[v.Count / 2];
    }
}
