namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The latest facts of the six display units, as the display service reads them (<see cref="A350DisplayService.UnitsRead"/>):
/// what the display power keys show (a key shows its unit's state). Where a display is: <see cref="A350Placement"/>. Thread-safe: the
/// service notes a reading on its worker thread, the UI thread asks; a reading replaces the last as one immutable snapshot.
/// Touches no control.
/// </summary>
public sealed class A350UnitStates
{
    private sealed record Snapshot(IReadOnlyDictionary<A350Unit, A350UnitFacts> Units, DateTime At);

    private Snapshot? _latest;   // written by Interlocked.Exchange, read by Volatile.Read

    /// <summary>Each display power key (its control-map key) and the unit it powers: 2.0.0's INI_DU_OUTER_L_PWR, INI_DU_INNER_L_PWR,
    /// INI_DU_CENTER_UPPER_PWR, INI_DU_CENTER_LOWER_PWR, INI_DU_INNER_R_PWR and INI_DU_OUTER_R_PWR.</summary>
    public static readonly IReadOnlyDictionary<string, A350Unit> PowerKeys = new Dictionary<string, A350Unit>(StringComparer.Ordinal)
    {
        ["A350_DISPLAY_OIS_LEFT_PWR"] = A350Unit.OuterLeft,
        ["A350_DISPLAY_EFIS_LEFT_PWR"] = A350Unit.InnerLeft,
        ["A350_DISPLAY_SD_PWR"] = A350Unit.CenterUpper,
        ["A350_DISPLAY_PFDND_MFD_PWR"] = A350Unit.CenterLower,
        ["A350_DISPLAY_EFIS_RIGHT_PWR"] = A350Unit.InnerRight,
        ["A350_DISPLAY_OIS_RIGHT_PWR"] = A350Unit.OuterRight,
    };

    /// <summary>A reading of the units replaces the last: a unit the list lacks has no state until a reading names it. A null list
    /// is no reading and changes nothing; a unit number the tables do not know is left out, as is a second answer for a unit.</summary>
    public void Note(IReadOnlyList<A350UnitFacts> facts, DateTime at)
    {
        if (facts is null) return;
        var units = new Dictionary<A350Unit, A350UnitFacts>();
        foreach (var f in facts)
            if (A350UnitTables.UnitOf(f.Type) is { } unit)
                units.TryAdd(unit, f);
        var now = new Snapshot(units, at);
        var before = Interlocked.Exchange(ref _latest, now);
        if (Changed is not { } handlers) return;
        var changed = PowerKeys.Where(k => StateIn(before, k.Value) != StateIn(now, k.Value)).Select(k => k.Key).ToList();
        if (changed.Count > 0) handlers(changed);
    }

    /// <summary>The power keys whose unit's state a reading changed (the first reading names every key that has a state), raised on
    /// the thread that noted it, after the reading is stored; a handler that touches a control marshals to the UI thread itself.</summary>
    public event Action<IReadOnlyList<string>>? Changed;

    private static A350UnitState? StateIn(Snapshot? snapshot, A350Unit unit)
    {
        if (snapshot is null || !snapshot.Units.TryGetValue(unit, out var facts)) return null;
        var state = A350UnitTables.StateOf(facts.State);
        return state == A350UnitState.Unknown ? null : state;
    }

    /// <summary>A unit's state in the latest reading; null before the first reading, for a unit it did not name, and for a state
    /// number the tables do not know (never a guess).</summary>
    public A350UnitState? StateOf(A350Unit unit)
    {
        return StateIn(Volatile.Read(ref _latest), unit);
    }
}
