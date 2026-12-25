using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// The taxiways at the front of a clearance that a route from the aircraft's own position can only
/// reach by turning straight back. VTBS 02R, 2026-11-18: cleared E7, E8, D6 after landing, but the
/// aircraft vacated one exit early, at E10. The router met E7 only at its junction with E8, so the
/// route ran up the parallel, out along E8 to that junction and straight back.
/// </summary>
public static class UndrivenClearanceStart
{
    /// <summary>
    /// How many leading taxiways to leave out so that the route from <paramref name="entryNodeId"/>
    /// no longer doubles back at a cleared taxiway it never drives. Zero when the router cannot
    /// honour the clearance, with or without them. The last cleared taxiway decides where a runway
    /// route ends [RTE-17] and always stays.
    /// </summary>
    /// <param name="route">The route built for the clearance with that many taxiways left out, so the
    /// caller need not build it again. When the router cannot honour the full clearance, its answer
    /// for the full clearance (a shortest-path fallback, or null).</param>
    /// <param name="fullClearanceRoute">The route the caller already built from this node for the full
    /// clearance (choosing a runway start builds it), taken as the first answer instead of asking the
    /// router again; null to build it here.</param>
    public static int Count(TaxiRouter router, int entryNodeId, int destinationNodeId,
        IReadOnlyList<string> taxiwaySequence, bool destinationIsRunway, out TaxiRoute? route,
        TaxiRoute? fullClearanceRoute = null)
    {
        var remaining = taxiwaySequence.ToList();
        int confirmed = 0;
        route = null;
        while (true)
        {
            var trial = remaining.Count == taxiwaySequence.Count && fullClearanceRoute != null
                ? fullClearanceRoute
                : router.FindConstrainedPath(entryNodeId, destinationNodeId, remaining, destinationIsRunway);
            if (trial is not { Segments.Count: > 0 } || trial.ConstrainedFallbackReason != null)
            {
                if (remaining.Count == taxiwaySequence.Count) route = trial;
                return confirmed;
            }
            confirmed = taxiwaySequence.Count - remaining.Count;
            route = trial;

            if (remaining.Count == 1 || !TaxiLeadIn.DoublesBackAtUndrivenStart(trial, remaining[0])) return confirmed;
            remaining.RemoveAt(0);
        }
    }

    /// <summary>VirtualPilot A/B only (VP_LEGACY_UNJOINEDSTART): an unjoined first taxiway drops the whole clearance. Inert in the app.</summary>
    internal static bool LegacyUnjoinedStartForHarness;

    /// <summary>
    /// How many leading taxiways to leave out because each never meets the next one cleared and the aircraft
    /// is not on it. CYVR stand 12 to 08R, 2026-12-25: cleared E, L, but the lane from the stand to L is INNER
    /// in that scenery and E ends 430 m away without meeting L, so the whole clearance was dropped and the
    /// shortest path started on E. Zero unless the router honours what is left from
    /// <paramref name="entryNodeId"/> and reaches it without a dead-end detour.
    /// </summary>
    /// <param name="fullClearanceRoute">The router's answer for the full clearance from this node.</param>
    /// <param name="route">The route for what is left, when the count is above zero.</param>
    public static int CountUnjoined(TaxiRouter router, TaxiGraph graph, int entryNodeId, int destinationNodeId,
        IReadOnlyList<string> taxiwaySequence, bool destinationIsRunway, TaxiRoute? fullClearanceRoute, out TaxiRoute? route)
    {
        route = null;
        if (LegacyUnjoinedStartForHarness) return 0;
        var trial = fullClearanceRoute;
        for (int count = 1; count < taxiwaySequence.Count; count++)
        {
            if (!TaxiRouter.FirstTaxiwayMeetsNoSecond(trial?.ConstrainedFallbackReason)) return 0;
            var remaining = taxiwaySequence.Skip(count).ToList();
            trial = router.FindConstrainedPath(entryNodeId, destinationNodeId, remaining, destinationIsRunway);
            if (trial is not { Segments.Count: > 0 }) return 0;
            if (trial.ConstrainedFallbackReason != null) continue;

            var entry = graph.Nodes[entryNodeId];
            var nearest = graph.FindNearestNodeOnTaxiway(entry.Latitude, entry.Longitude, remaining[0]);
            if (nearest == null) return 0;
            double gap = TaxiGraph.FastDistanceMeters(entry.Latitude, entry.Longitude, nearest.Latitude, nearest.Longitude);
            if (!TaxiLeadIn.IsAcceptable(TaxiLeadIn.Extract(trial, remaining[0]).DistanceMeters, gap, null)
                || TaxiLeadIn.DoublesBackAtUndrivenStart(trial, remaining[0])) return 0;
            route = trial;
            return count;
        }
        return 0;
    }

    /// <summary>What the pilot hears about the taxiways left out because they never meet the rest.</summary>
    public static string UnjoinedNote(IReadOnlyList<string> dropped, string next)
        => dropped.Count == 1
            ? $"Taxiway {dropped[0]} does not join {next} in this scenery and was left out."
            : $"Taxiways {string.Join(", ", dropped.Take(dropped.Count - 1))} and {dropped[^1]} do not join {next} in this scenery and were left out.";

    /// <summary>
    /// False when a Turn pick is keyed to one of the first <paramref name="count"/> taxiways or to the
    /// first one that stays. A Turn pick names the turn ONTO its row's taxiway from the row before; on
    /// the first taxiway that stays, that row is one being left out, and from wherever the route now
    /// arrives the same turn can be the other way round. Only a Turn pick keeps a taxiway in: a stop a
    /// step entered is kept with no row (<c>ClearanceRows.WithoutKeepingStops</c>).
    /// </summary>
    public static bool TurnPicksAllow(int count, IEnumerable<int>? turnPickRows)
        => turnPickRows == null || !turnPickRows.Any(row => row <= count);

    /// <summary>
    /// What the pilot hears when the route still turns straight back at the first cleared taxiway:
    /// it could not be left out (a Turn pick keyed to it or to the first taxiway that would stay,
    /// the only cleared taxiway, a clearance the router cannot honour
    /// without it, or a runway start whose shorter route comes back onto the runway). The route is
    /// kept, on the pavement, and said.
    /// </summary>
    public static string TurnBackNote(string taxiway)
        => $"Taxiway {taxiway} is not on the way from here. The route goes out to it and turns back the way it came.";

    /// <summary>What the pilot hears about the taxiways left out.</summary>
    public static string Note(IReadOnlyList<string> dropped)
    {
        if (dropped.Count == 1) return $"Taxiway {dropped[0]} is not on the way from here and was left out.";
        string list = string.Join(", ", dropped.Take(dropped.Count - 1)) + " and " + dropped[^1];
        return $"Taxiways {list} are not on the way from here and were left out.";
    }
}
