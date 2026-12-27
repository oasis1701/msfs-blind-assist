using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// One runway the route meets. Indices are NODE indices into the node list the classifier was
/// given (<see cref="RunwayRouteClassifier.NodesFrom"/>).
/// </summary>
/// <param name="EntryIndex">The last node clear of the runway before it.</param>
/// <param name="FirstOnIndex">The first node on the runway, or -1 when one edge jumped across it.</param>
/// <param name="ExitIndex">The first clear node after the runway, or -1 when the route ends on it.</param>
/// <param name="MeetLat">The first node on the runway, or where a jumping edge meets the centerline.</param>
/// <param name="Designator">The designator of the runway end nearer the meet point.</param>
public sealed record RunwayPassage(
    TaxiGraph.RunwayCenterline Runway,
    RunwayShape Shape,
    RunwayEventKind Kind,
    int EntryIndex,
    int FirstOnIndex,
    int ExitIndex,
    double MeetLat,
    double MeetLon,
    string Designator)
{
    /// <summary>The first node at or past the runway; orders passages along the route.</summary>
    public int ReachIndex => FirstOnIndex >= 0 ? FirstOnIndex : EntryIndex + 1;

    /// <summary>
    /// A crossing round the runway's END between two of its own hold lines, never on the pavement ([HLD-27]):
    /// reported only to a caller that asked for them (<c>holdLineEndCrossings</c>).
    /// </summary>
    public bool RoundTheEnd { get; init; }
}

/// <summary>
/// Decides, per runway, whether a route ENTERS it (onto the pavement and back off the same side,
/// or ends on it) or CROSSES it (off the other side), from which side of the runway the route is
/// on before and after. A route that starts on a runway and leaves it meets nothing.
///
/// <para>Replaces the strict per-edge intersection, whose verdict at a node on or centimetres from
/// the centerline was decided by float placement: it lost real crossings (a node exactly on a
/// north-south line), invented them along the runway (ESMX) and at end exits (KORD W5).
/// Detection uses the half-width alone; hold placement adds the 10 m clear margin. Rules and
/// cases: docs/taxi-guidance.md, "Runway crossings and entries".</para>
///
/// <para>Asked to (<c>holdLineEndCrossings</c>: the hold pass and the pilot's runway picks only), it
/// also reports a runway passed round its END between two of its own hold lines as a crossing
/// ([HLD-27], <see cref="AddHoldLineEndCrossings"/>). Every other caller keeps the pavement-only
/// reading.</para>
/// </summary>
public static class RunwayRouteClassifier
{
    public static IReadOnlyList<TaxiNode?> NodesFrom(IReadOnlyList<TaxiRouteSegment>? segments, int fromSegmentIndex)
    {
        var nodes = new List<TaxiNode?>();
        if (segments is null || fromSegmentIndex < 0 || fromSegmentIndex >= segments.Count) return nodes;
        nodes.Add(segments[fromSegmentIndex]?.FromNode);
        for (int i = fromSegmentIndex; i < segments.Count; i++)
            nodes.Add(segments[i]?.ToNode);
        return nodes;
    }

    /// <summary>
    /// The nodes to classify with the AIRCRAFT prepended while it is still the route's first point
    /// — it has not rolled more than <see cref="RouteRunwayCrossings.StopPassedToleranceMetres"/>
    /// along the segments being judged.
    ///
    /// <para>ONE definition of that rule, for both callers. The hold pass had it privately
    /// (<c>RouteRunwayCrossings.ClassificationNodes</c>) while
    /// <see cref="RolloutRunwayReCrossing.RouteReCrossesRunway"/> had none, and the classifier
    /// emits NO passage when the first node it judges is already on the runway ("the route started
    /// on the runway and vacated"). A handoff route whose A* anchor node sits on the pavement — the
    /// normal case while the aircraft is still on or beside the landing runway — therefore opened
    /// its run with no preceding clear node, so a first edge straight to the far side produced no
    /// passage at all and the handoff back across the landing runway was ACCEPTED.</para>
    ///
    /// <para>Progress is measured from <paramref name="fromSegmentIndex"/>, not from the whole
    /// route: the landing guard judges from the live segment cursor, and an aircraft standing at
    /// that node is the first point of what it is about to fly however far it has already
    /// taxied.</para>
    /// </summary>
    /// <param name="aircraftPrepended">
    /// True when the returned list carries the aircraft as node 0 — the caller must shift the
    /// classified indices back into the route's own numbering.
    /// </param>
    public static IReadOnlyList<TaxiNode?> NodesFrom(
        IReadOnlyList<TaxiRouteSegment>? segments, int fromSegmentIndex,
        RouteRunwayCrossings.AircraftPosition? aircraft, out bool aircraftPrepended)
    {
        var nodes = NodesFrom(segments, fromSegmentIndex);
        aircraftPrepended = false;
        if (segments is null || nodes.Count == 0 || aircraft is not { } position) return nodes;

        var judged = fromSegmentIndex <= 0 ? segments : Tail(segments, fromSegmentIndex);
        if (RouteRunwayCrossings.RouteProgressMeters(judged, position.Lat, position.Lon)
            > RouteRunwayCrossings.StopPassedToleranceMetres)
            return nodes;

        aircraftPrepended = true;
        // Node id 0 is the graph's "not set" sentinel: right for a point that never enters a graph.
        var withAircraft = new List<TaxiNode?>(nodes.Count + 1)
        {
            new TaxiNode { NodeId = 0, Latitude = position.Lat, Longitude = position.Lon },
        };
        withAircraft.AddRange(nodes);
        return withAircraft;
    }

    /// <summary>Overload for callers that do not need to shift indices back (the landing guard).</summary>
    public static IReadOnlyList<TaxiNode?> NodesFrom(
        IReadOnlyList<TaxiRouteSegment>? segments, int fromSegmentIndex,
        RouteRunwayCrossings.AircraftPosition? aircraft)
        => NodesFrom(segments, fromSegmentIndex, aircraft, out _);

    private static List<TaxiRouteSegment> Tail(IReadOnlyList<TaxiRouteSegment> segments, int from)
    {
        var tail = new List<TaxiRouteSegment>(Math.Max(0, segments.Count - from));
        for (int i = from; i < segments.Count; i++) tail.Add(segments[i]);
        return tail;
    }

    public static List<RunwayPassage> ClassifyAll(
        IReadOnlyList<TaxiNode?> nodes, IEnumerable<TaxiGraph.RunwayCenterline> runways,
        bool holdLineEndCrossings = false)
    {
        var all = new List<RunwayPassage>();
        if (nodes is null || runways is null) return all;
        foreach (var runway in runways)
        {
            if (runway is null) continue;
            all.AddRange(Classify(nodes, RunwayShape.For(runway), holdLineEndCrossings));
        }
        return MergeDuplicateRunways(all.OrderBy(p => p.ReachIndex).ThenBy(p => p.EntryIndex));
    }

    /// <summary>
    /// Whether <paramref name="route"/> enters or crosses any one runway more often than <paramref name="other"/>
    /// does. Passages are counted, not nodes: a longer stretch of the same crossing is no second one.
    /// </summary>
    public static bool MeetsMoreRunways(
        IReadOnlyList<TaxiNode?> route, IReadOnlyList<TaxiNode?> other, IEnumerable<TaxiGraph.RunwayCenterline> runways)
    {
        var all = runways.ToList();
        var met = ClassifyAll(route, all);
        if (met.Count == 0) return false;
        var before = ClassifyAll(other, all);
        return met.Any(p => met.Count(q => SameRunway(q.Runway, p.Runway)) > before.Count(q => SameRunway(q.Runway, p.Runway)));
    }

    /// <summary>
    /// One passage per physical runway meeting. An airport whose navdata carries two sets of
    /// `start` rows (KBOS: two scenery layers, two rows per runway end) builds TWO centerlines for
    /// every runway, so each crossing was classified twice and the summary said "crossing runways
    /// 22R twice and 15R twice" for a route that crosses each once. Two passages are the same
    /// meeting when their centerlines carry the same pair of designators and their node ranges
    /// overlap; a genuine second crossing of one runway (KSFO Q) comes back after the first has
    /// ended, so it never overlaps. Where the copies disagree, a Crossing wins over an Entry —
    /// the verdict that keeps the stop.
    /// </summary>
    private static List<RunwayPassage> MergeDuplicateRunways(IEnumerable<RunwayPassage> ordered)
    {
        var kept = new List<RunwayPassage>();
        foreach (var p in ordered)
        {
            int dup = kept.FindIndex(k => SameRunway(k.Runway, p.Runway) && RangesOverlap(k, p));
            if (dup < 0) { kept.Add(p); continue; }
            if (p.Kind == RunwayEventKind.Crossing && kept[dup].Kind == RunwayEventKind.Entry)
                kept[dup] = p;
        }
        return kept;
    }

    internal static bool SameRunway(TaxiGraph.RunwayCenterline a, TaxiGraph.RunwayCenterline b)
    {
        if (ReferenceEquals(a, b)) return true;
        string a1 = Norm(a.Name1), a2 = Norm(a.Name2), b1 = Norm(b.Name1), b2 = Norm(b.Name2);
        if (a1.Length == 0 || a2.Length == 0) return false;
        return (a1 == b1 && a2 == b2) || (a1 == b2 && a2 == b1);

        static string Norm(string? s) => s?.Trim().ToUpperInvariant() ?? "";
    }

    private static bool RangesOverlap(RunwayPassage a, RunwayPassage b)
    {
        int aEnd = a.ExitIndex < 0 ? int.MaxValue : a.ExitIndex;
        int bEnd = b.ExitIndex < 0 ? int.MaxValue : b.ExitIndex;
        // [HLD-27] An end crossing and a passage over the pavement that only SHARE a node are two meetings: the
        // far hold line the route then enters the runway from, or the near one it has just left the runway at.
        // Two copies reading one meeting differently (one as an end crossing, one over its longer pavement)
        // cover the same stretch of route, so they still overlap.
        if (a.RoundTheEnd != b.RoundTheEnd) return a.EntryIndex < bEnd && b.EntryIndex < aEnd;
        return a.EntryIndex <= bEnd && b.EntryIndex <= aEnd;
    }

    public static List<RunwayPassage> Classify(
        IReadOnlyList<TaxiNode?> nodes, RunwayShape shape, bool holdLineEndCrossings = false)
    {
        var passages = new List<RunwayPassage>();
        if (nodes is null || shape is null || shape.IsDegenerate) return passages;

        int lastClear = -1;
        int lastClearSide = 0;
        bool runOpen = false;
        int runEntry = -1;
        int runEntrySide = 0;
        int runFirstOn = -1;
        double runMeetLat = 0.0, runMeetLon = 0.0, runMeetAlong = 0.0;

        for (int k = 0; k < nodes.Count; k++)
        {
            var node = nodes[k];
            if (node is null) continue;
            var (along, lateral) = shape.Project(node.Latitude, node.Longitude);

            if (shape.ContainsAlongLateral(along, lateral, 0.0))
            {
                if (!runOpen)
                {
                    runOpen = true;
                    runEntry = lastClear;
                    runEntrySide = lastClearSide;
                    runFirstOn = k;
                    runMeetLat = node.Latitude;
                    runMeetLon = node.Longitude;
                    runMeetAlong = along;
                }
                continue;
            }

            int side = Math.Sign(lateral);
            if (side == 0) continue;   // on the extended axis beyond the extent: no side

            if (runOpen)
            {
                if (runEntry >= 0)
                {
                    var kind = side == runEntrySide ? RunwayEventKind.Entry : RunwayEventKind.Crossing;
                    passages.Add(new RunwayPassage(shape.Centerline, shape, kind, runEntry, runFirstOn, k,
                        runMeetLat, runMeetLon, shape.NameAt(runMeetAlong)));
                }
                runOpen = false;   // no entry: the route started on the runway and vacated
            }
            else if (lastClear >= 0 && side != lastClearSide &&
                     TryFindCrossingPoint(nodes, lastClear, k, shape, out double meetLat, out double meetLon, out double meetAlong))
            {
                passages.Add(new RunwayPassage(shape.Centerline, shape, RunwayEventKind.Crossing, lastClear, -1, k,
                    meetLat, meetLon, shape.NameAt(meetAlong)));
            }

            lastClear = k;
            lastClearSide = side;
        }

        if (runOpen && runEntry >= 0)
            passages.Add(new RunwayPassage(shape.Centerline, shape, RunwayEventKind.Entry, runEntry, runFirstOn, -1,
                runMeetLat, runMeetLon, shape.NameAt(runMeetAlong)));

        if (holdLineEndCrossings) AddHoldLineEndCrossings(nodes, shape, passages);

        return passages;
    }

    /// <summary>
    /// [HLD-27] A runway passed round its END between two of its own hold lines is a crossing of it for the
    /// hold pass, although the route never touches the pavement: the taxiway runs inside the runway's hold
    /// lines, so the pilot needs a clearance to pass the near one (owner ruling 2026-12-05; KBOS, taxiway N
    /// meets the axis of 15L/33R 27 m beyond the pavement end between two "runway 15L at N" lines).
    ///
    /// <para>The evidence is the two hold lines, never a distance from the runway end: over the whole fs2024
    /// navdata the taxiways that change side beyond an end with a line on both sides do so anywhere from 0 to
    /// 150 m out, with no gap to put a threshold in, and most taxiways round an end carry no such lines at all
    /// (docs/invariants/runway-end-crossings.md, HLD-27). So: two consecutive hold lines of this runway on the route
    /// (<see cref="IsHoldLineBesideRunway"/>), on opposite sides of it, the route between them never on the
    /// pavement and changing side only beyond the extent, the near line at most
    /// <see cref="RouteRunwayCrossings.CrossingHoldLookbackMetres"/> of route before that change (so
    /// <see cref="RouteRunwayCrossings.ResolveHoldStop"/> finds the same line) and the far line at most as far
    /// after it. One passage per pair of lines, however often the route wavers over the extended axis.</para>
    ///
    /// <para>Opt-in: only the hold pass and the pilot's runway picks ask. The router, the landing re-crossing
    /// guard, the route start and the briefing keep the pavement-only reading.</para>
    /// </summary>
    private static void AddHoldLineEndCrossings(
        IReadOnlyList<TaxiNode?> nodes, RunwayShape shape, List<RunwayPassage> passages)
    {
        int count = nodes.Count;
        var along = new double[count];
        var lateral = new double[count];
        var routeMetres = new double[count];
        TaxiNode? previous = null;
        double run = 0.0;
        for (int k = 0; k < count; k++)
        {
            var node = nodes[k];
            if (node is not null)
            {
                if (previous is not null)
                    run += TaxiGraph.FastDistanceMeters(previous.Latitude, previous.Longitude, node.Latitude, node.Longitude);
                (along[k], lateral[k]) = shape.Project(node.Latitude, node.Longitude);
                previous = node;
            }
            routeMetres[k] = run;
        }

        int found = 0;
        int nearLine = -1;   // the latest hold line of this runway the route has passed
        for (int k = 0; k < count; k++)
        {
            if (!IsHoldLineBesideRunway(nodes[k], shape, along[k], lateral[k])) continue;
            if (nearLine >= 0 && Math.Sign(lateral[nearLine]) != Math.Sign(lateral[k])
                && EndCrossingBetween(nodes, nearLine, k, shape, along, lateral, routeMetres) is { } passage)
            {
                passages.Add(passage);
                found++;
            }
            nearLine = k;
        }
        if (found == 0) return;

        var ordered = passages.OrderBy(p => p.ReachIndex).ThenBy(p => p.EntryIndex).ToList();
        passages.Clear();
        passages.AddRange(ordered);
    }

    /// <summary>How far from the runway's centerline a hold line may stand and still bracket an end crossing: the
    /// reach <c>TaxiGraph.MatchHoldShortRunwayName</c> names a hold node for a runway by, so a line named for the
    /// runway only as the nearest threshold (KLAX B17, 240 m beyond the end) is not one.</summary>
    public const double EndCrossingHoldLineReachMetres = TaxiGraph.HOLDSHORT_RUNWAY_MATCH_M;

    /// <summary>
    /// A scenery hold line of this runway (either end named) standing BESIDE it: off the pavement's width, so it
    /// has a side, and within <see cref="EndCrossingHoldLineReachMetres"/> of the centerline. A line on the
    /// extended axis (LIED 16R) stands on neither side and brackets nothing.
    /// </summary>
    private static bool IsHoldLineBesideRunway(TaxiNode? node, RunwayShape shape, double along, double lateral)
    {
        if (node is null || node.Type is not (TaxiNodeType.HoldShort or TaxiNodeType.ILSHoldShort)) return false;
        if (Math.Abs(lateral) <= shape.HalfWidthMeters) return false;
        double beyond = Math.Max(0.0, Math.Max(shape.ExtentMinMeters - along, along - shape.ExtentMaxMeters));
        if (Math.Sqrt(beyond * beyond + lateral * lateral) > EndCrossingHoldLineReachMetres) return false;
        foreach (string designator in RouteRunwayCrossings.ExtractRunwayDesignators(node.HoldShortName))
            if (RouteRunwayCrossings.CenterlineHasDesignator(shape.Centerline, designator)) return true;
        return false;
    }

    /// <summary>
    /// The end crossing between two hold lines on opposite sides (<see cref="AddHoldLineEndCrossings"/>), or null:
    /// a node on the pavement, or a change of side inside the extent, is a passage <see cref="Classify"/> already
    /// reports. Entry: the last node before the route first changes side; exit: the first node after it.
    /// </summary>
    private static RunwayPassage? EndCrossingBetween(
        IReadOnlyList<TaxiNode?> nodes, int nearLine, int farLine, RunwayShape shape,
        double[] along, double[] lateral, double[] routeMetres)
    {
        int entry = -1, exit = -1;
        double meetLat = 0.0, meetLon = 0.0, meetAlong = 0.0;
        int last = nearLine;   // the last node with a side
        for (int k = nearLine + 1; k <= farLine; k++)
        {
            var node = nodes[k];
            if (node is null) continue;
            if (shape.ContainsAlongLateral(along[k], lateral[k], 0.0)) return null;
            int side = Math.Sign(lateral[k]);
            if (side == 0) continue;   // exactly on the extended axis: no side
            if (side != Math.Sign(lateral[last]))
            {
                // Where this stretch meets the axis: at the node standing on it, else between the two nodes.
                int onAxis = -1;
                for (int m = last + 1; m < k && onAxis < 0; m++)
                    if (nodes[m] is not null) onAxis = m;
                double lat, lon, a;
                if (onAxis >= 0)
                {
                    (lat, lon, a) = (nodes[onAxis]!.Latitude, nodes[onAxis]!.Longitude, along[onAxis]);
                }
                else
                {
                    var from = nodes[last]!;
                    double t = lateral[last] / (lateral[last] - lateral[k]);
                    lat = from.Latitude + t * (node.Latitude - from.Latitude);
                    lon = from.Longitude + t * (node.Longitude - from.Longitude);
                    a = along[last] + t * (along[k] - along[last]);
                }
                if (a >= shape.ExtentMinMeters && a <= shape.ExtentMaxMeters) return null;
                if (exit < 0)
                {
                    (entry, exit) = (last, k);
                    (meetLat, meetLon, meetAlong) = (lat, lon, a);
                }
            }
            last = k;
        }
        if (exit < 0) return null;
        if (routeMetres[entry] - routeMetres[nearLine] > RouteRunwayCrossings.CrossingHoldLookbackMetres) return null;
        if (routeMetres[farLine] - routeMetres[exit] > RouteRunwayCrossings.CrossingHoldLookbackMetres) return null;

        return new RunwayPassage(shape.Centerline, shape, RunwayEventKind.Crossing, entry, -1, exit,
            meetLat, meetLon, shape.NameAt(meetAlong)) { RoundTheEnd = true };
    }

    /// <summary>
    /// Where the stretch between two clear nodes on opposite sides meets the centerline inside the
    /// runway's extent (the first such point), if anywhere. A stretch that changes side only beyond
    /// a runway end is a taxiway looping round it, not a crossing (for the hold pass it is one when
    /// it runs between the runway's own hold lines: <see cref="AddHoldLineEndCrossings"/>).
    /// </summary>
    private static bool TryFindCrossingPoint(
        IReadOnlyList<TaxiNode?> nodes, int from, int to, RunwayShape shape,
        out double meetLat, out double meetLon, out double meetAlong)
    {
        meetLat = meetLon = meetAlong = 0.0;
        TaxiNode? previous = null;
        double prevAlong = 0.0, prevLateral = 0.0;
        for (int k = from; k <= to; k++)
        {
            var node = nodes[k];
            if (node is null) continue;
            var (along, lateral) = shape.Project(node.Latitude, node.Longitude);
            if (previous is not null && prevLateral * lateral < 0.0)
            {
                double t = prevLateral / (prevLateral - lateral);
                double a = prevAlong + t * (along - prevAlong);
                if (a >= shape.ExtentMinMeters && a <= shape.ExtentMaxMeters)
                {
                    meetLat = previous.Latitude + t * (node.Latitude - previous.Latitude);
                    meetLon = previous.Longitude + t * (node.Longitude - previous.Longitude);
                    meetAlong = a;
                    return true;
                }
            }
            previous = node;
            prevAlong = along;
            prevLateral = lateral;
        }
        return false;
    }
}
