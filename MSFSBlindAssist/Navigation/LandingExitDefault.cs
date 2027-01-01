namespace MSFSBlindAssist.Navigation;

/// <summary>
/// Which exit the Landing Exit planner pre-selects: the first one that gets clear of the runway
/// (<see cref="LandingExit.VacatesRunway"/>) and is not a turnaround (angle ≤
/// <see cref="RolloutExitGate.MaxUsableExitTurnDeg"/>); else the first that is not a turnaround; else the
/// first that gets clear; else the first. A turnaround is never pre-selected while a forward exit exists -
/// the touchdown re-plan never guides to one (<c>LandingExitReplan.IsUsable</c>), and a pilot who accepts
/// the default takes what it names. KMEM 36L lists M3 first — an 18R high-speed exit that is a 130°
/// turnaround for 36L at 1,400 ft.
/// </summary>
public static class LandingExitDefault
{
    public static int Index(IReadOnlyList<LandingExit> exits)
    {
        if (exits == null || exits.Count == 0) return -1;
        // An exit flagged "(sharp turn back)" (LandingExitDestination.RequiresTurnBack) stays offered
        // but is not the default while an unflagged one gets clear.
        for (int i = 0; i < exits.Count; i++)
            if (exits[i].VacatesRunway && IsForward(exits[i]) && !exits[i].RequiresTurnBack) return i;
        for (int i = 0; i < exits.Count; i++)
            if (exits[i].VacatesRunway && IsForward(exits[i])) return i;
        for (int i = 0; i < exits.Count; i++)
            if (IsForward(exits[i])) return i;
        for (int i = 0; i < exits.Count; i++)
            if (exits[i].VacatesRunway) return i;
        return 0;
    }

    /// <summary>
    /// Where the pilot's pick <paramref name="previous"/> sits in a rebuilt list (the online refresh can insert
    /// exits ahead of it): the same exit (<see cref="SameExitIndex"/>); else the same-named exit of the same kind -
    /// forward, or turnaround - and side nearest the pick's distance from the threshold; else -1. The first entry
    /// of that name used to win, which in hold-short mode moved a pick of the forward C@3281 onto the C@2231
    /// turnaround listed ahead of it, with nothing said.
    /// </summary>
    public static int RestoreIndex(IReadOnlyList<LandingExit> exits, LandingExit? previous)
    {
        if (exits == null || previous == null) return -1;
        int same = SameExitIndex(exits, previous);
        if (same >= 0 || string.IsNullOrEmpty(previous.TaxiwayName)) return same;
        return Nearest(exits, previous, e => SameName(e, previous) && IsForward(e) == IsForward(previous), double.MaxValue);
    }

    /// <summary>
    /// Where the very same exit sits in a list measured from the same threshold, read off another graph of the
    /// airport: its place on the runway, its side and its name (a pick without a name may have got one since); else
    /// -1. Never its node number: taxiways added to the airport number its nodes anew, and WSSS 20C's T9 became T8.
    /// </summary>
    public static int SameExitIndex(IReadOnlyList<LandingExit> exits, LandingExit exit)
    {
        // Without a name only the place counts: its own exit may have a name by now and a neighbour still have none.
        bool unnamed = string.IsNullOrEmpty(exit.TaxiwayName);
        return Nearest(exits, exit, e => unnamed || SameName(e, exit), SameExitFeet);
    }

    /// <summary>
    /// Where the pilot's pick sits in the list a rollout measured at touchdown, which is the OLDER one: its taxiway may
    /// have got its name, or another one, since then (LIPZ 04L's D, EDDF's W3), so the very same point on the runway
    /// counts too, never to the other side; else -1.
    /// </summary>
    public static int IndexInOlderList(IReadOnlyList<LandingExit> older, LandingExit pick)
    {
        int same = SameExitIndex(older, pick);
        return same >= 0 ? same : Nearest(older, pick,
            e => TaxiGraph.FastDistanceMeters(e.Latitude, e.Longitude, pick.Latitude, pick.Longitude) < 1, SameExitFeet);
    }

    /// <summary>
    /// What to say when a rebuilt list no longer holds the pilot's pick where it was, or "" when it does: the
    /// planner then stands on another exit, which nothing else would tell.
    /// </summary>
    public static string DescribeMovedPick(LandingExit? previous, LandingExit? now)
    {
        if (previous == null || now == null || SameExitIndex(new[] { now }, previous) >= 0) return "";
        string name = string.IsNullOrEmpty(previous.TaxiwayName) ? "The chosen exit" : $"Exit {previous.TaxiwayName}";
        return $"{name} is no longer there. Now selected: {now}.";
    }

    private const double SameExitFeet = 150;

    private static int Nearest(IReadOnlyList<LandingExit> exits, LandingExit to, Func<LandingExit, bool> fits, double withinFeet)
    {
        int best = -1;
        double bestFeet = withinFeet;
        for (int i = 0; i < exits.Count; i++)
        {
            var e = exits[i];
            if (!fits(e) || (e.ExitSide.Length > 0 && to.ExitSide.Length > 0 && e.ExitSide != to.ExitSide)) continue;
            double feet = Math.Abs(e.DistanceFromThresholdFeet - to.DistanceFromThresholdFeet);
            if (feet < bestFeet) { best = i; bestFeet = feet; }
        }
        return best;
    }

    private static bool SameName(LandingExit a, LandingExit b)
        => string.Equals(a.TaxiwayName, b.TaxiwayName, StringComparison.OrdinalIgnoreCase);

    private static bool IsForward(LandingExit e) => e.ExitAngleDegrees <= RolloutExitGate.MaxUsableExitTurnDeg;
}
