using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// Works out, for each exit on a runway, whether the taxiways it leads to actually take the
/// aircraft CLEAR of that runway — the flag the Landing Exit Planner shows as "no taxiway mapped
/// clear of the runway" and refuses to default to.
///
/// <para>ONE owner, because two places now choose an exit. The planner dialog does it while the
/// pilot is reading the list; the touchdown re-plan does it with nobody watching, at landing speed,
/// on a runway the pilot never selected — and there the fresh exits carry
/// <see cref="LandingExit.VacatesRunway"/>'s optimistic default, so nothing had ever asked the
/// question. The dialog's own reasoning applies with more force on the rollout: "better to learn
/// while choosing than at 60 knots on the rollout."</para>
///
/// <para>Marking is only a PREFERENCE — <see cref="LandingExitReplan.ChooseExit"/> still offers a
/// flagged exit when it is all there is, exactly as the dialog keeps them in its list. At some
/// airports they are the only exits mapped.</para>
/// </summary>
public static class LandingExitVacateScreen
{
    public static void Mark(TaxiGraph? graph, IReadOnlyList<LandingExit>? exits, Runway? runway)
    {
        if (graph == null || exits == null || runway == null) return;

        foreach (var exit in exits)
        {
            if (exit == null) continue;
            int resolvedDest = LandingExitDestination.Resolve(
                graph, exit, exits, runway, runway.Heading,
                out _, out double endLateralM, out _);
            // Two-part verdict, the same as the handoff's _landingExitOffPavement: off the landing
            // runway's pavement AND clear of every other runway — a stop point on a CROSSING runway
            // (KDTW 04R exits resolving onto 09L) is not a vacate.
            exit.VacatesRunway = RunwayVacateResolver.IsOffPavement(endLateralM, runway)
                && RunwayVacateResolver.IsClearOfOtherRunways(graph, resolvedDest, runway, runway.Heading);
            // "(sharp turn back)" in the list and "Sharp turn back, slow down early." on the rollout —
            // marked here so an exit chosen by the touchdown re-plan carries it as well.
            exit.RequiresTurnBack = LandingExitDestination.RequiresTurnBack(
                graph, exit, runway, runway.Heading, resolvedDest);
            exit.MarkedClosed = IsMarkedClosed(graph, exit, runway, resolvedDest);
        }
    }

    /// <summary>Only the closing crosses, for the list a roll-out picks from (<see cref="OpenFirst"/>). Costs nothing at an
    /// airport without one.</summary>
    public static void MarkClosed(TaxiGraph? graph, IReadOnlyList<LandingExit>? exits, Runway? runway)
    {
        if (graph == null || exits == null || runway == null) return;
        if (!graph.Adjacency.Values.Any(edges => edges.Any(e => e.MarkedClosed))) return;
        foreach (var exit in exits)
            exit.MarkedClosed = IsMarkedClosed(graph, exit, runway,
                LandingExitDestination.Resolve(graph, exit, exits, runway, runway.Heading, out _, out _, out _));
    }

    /// <summary>What BA itself moves the pilot to: never from an exit without a closing cross to one with a cross while
    /// <paramref name="pick"/> finds another. A pilot whose own exit has one keeps every exit to choose from
    /// ([AUG-6]).</summary>
    public static LandingExit? OpenFirst(LandingExit? from, IReadOnlyList<LandingExit>? exits,
        Func<IReadOnlyList<LandingExit>?, LandingExit?> pick)
    {
        if (exits == null || from is { MarkedClosed: true } || !exits.Any(e => e is { MarkedClosed: true })) return pick(exits);
        return pick(exits.Where(e => e is { MarkedClosed: false }).ToList()) ?? pick(exits);
    }

    /// <summary>How far from the exit's node, along its own taxiway, a closing cross still belongs to the exit. The
    /// crosses at Cloudsurf's Singapore lie 60 to 130 m from the centreline.</summary>
    private const double ClosedReachMetres = 250;

    /// <summary>A closing cross on the exit's own taxiway, on the way from the runway to the side it is left on
    /// (that of <paramref name="leadsTo"/>, where the exit ends) ([AUG-6]). Unnamed pieces are followed only while
    /// there is one way on: two of them need not be the same taxiway.</summary>
    internal static bool IsMarkedClosed(TaxiGraph graph, LandingExit exit, Runway runway, int leadsTo)
    {
        if (!graph.Nodes.ContainsKey(exit.NodeId) || !graph.Nodes.ContainsKey(leadsTo)) return false;
        var frame = RunwayFrame.For(runway, runway.StartLat);
        double Off(int id) => frame.SignedCrossTrack(graph.Nodes[id].Latitude, graph.Nodes[id].Longitude);
        int side = Math.Sign(Off(leadsTo));

        var reached = new Dictionary<int, double> { [exit.NodeId] = 0 };
        var open = new Queue<int>();
        open.Enqueue(exit.NodeId);
        while (open.TryDequeue(out int node))
        {
            if (!graph.Adjacency.TryGetValue(node, out var edges)) continue;
            var onward = edges.Where(e => e.TaxiwayName.Equals(exit.TaxiwayName, StringComparison.OrdinalIgnoreCase)
                                          && !reached.ContainsKey(e.ToNodeId) && side * Off(e.ToNodeId) > side * Off(node) - 1).ToList();   // out, or along: a rapid exit leaves the centreline slowly
            if (exit.TaxiwayName.Length == 0 && onward.Count > 1) continue;
            foreach (var edge in onward)
            {
                if (edge.MarkedClosed) return true;
                double metres = reached[node] + edge.DistanceMeters;
                if (metres > ClosedReachMetres) continue;
                reached[edge.ToNodeId] = metres;
                open.Enqueue(edge.ToNodeId);
            }
        }
        return false;
    }
}
