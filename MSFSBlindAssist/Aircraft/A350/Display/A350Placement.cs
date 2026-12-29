using System.Collections;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>One reading of the six units' facts (in the order the component gives them), with whether an OIS covered the center
/// lower screen when it was read [A350-36]: the display service samples that fact once per reading, places by it and hands it on
/// with the facts (<see cref="A350DisplayService.UnitsRead"/>, <see cref="A350DisplayService.UnitsAsync"/>), so every reader of the
/// reading places a screen by the same fact the service did.</summary>
public sealed class A350UnitsReading : IReadOnlyList<A350UnitFacts>
{
    private readonly IReadOnlyList<A350UnitFacts> _facts;

    public A350UnitsReading(IReadOnlyList<A350UnitFacts> facts, bool centerLowerShowsOis)
    {
        _facts = facts;
        CenterLowerShowsOis = centerLowerShowsOis;
    }

    /// <summary>Whether either side's OIS was on the center lower screen at this reading.</summary>
    public bool CenterLowerShowsOis { get; }

    public A350UnitFacts this[int index] => _facts[index];
    public int Count => _facts.Count;
    public IEnumerator<A350UnitFacts> GetEnumerator() => _facts.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The OIS fact a list of facts carries: a service's reading its own, a plain list (one built with no OIS
    /// place to read) none: no OIS on center.</summary>
    public static bool CenterLowerShowsOisIn(IReadOnlyList<A350UnitFacts> facts) => facts is A350UnitsReading { CenterLowerShowsOis: true };
}

/// <summary>A half of a unit that may host a display: its unit, the unit's index in the facts (the order <c>Draw("DU_A350", n)</c>
/// takes), the half, and the display type and the display's id there.</summary>
public readonly record struct A350Host(A350Unit Unit, int Index, A350Half Half, int Type, int Display);

/// <summary>
/// The one place rule of the A350's screens, from the units' facts alone: only an On unit hosts its displays, whatever types
/// it answers, and the center lower unit hosts none while an OIS covers its screen [A350-36]; a screen is placed on its home
/// unit when that is among the units showing it, else on the first in unit order, a unit's left half before its right. The display
/// service (<see cref="A350DisplayService"/>, which then checks each half's class) and the reconfiguration call-out
/// (<see cref="A350UnitChangeCallout"/>) both place through it: no second copy of the rule.
/// </summary>
public static class A350Placement
{
    /// <summary>The halves that may host a display, in unit order (outer left to outer right), each unit's left half first: the halves
    /// of the On units, never of the center lower unit while <paramref name="centerLowerShowsOis"/>. A unit answered twice
    /// counts its first; a unit or state number the tables do not know hosts nothing.</summary>
    public static IReadOnlyList<A350Host> Hosts(IReadOnlyList<A350UnitFacts> facts, bool centerLowerShowsOis)
    {
        var byUnit = new Dictionary<A350Unit, (A350UnitFacts Facts, int Index)>();
        for (int n = 0; n < facts.Count; n++)
            if (A350UnitTables.UnitOf(facts[n].Type) is { } unit) byUnit.TryAdd(unit, (facts[n], n));
        var hosts = new List<A350Host>();
        foreach (var unit in Enum.GetValues<A350Unit>())
        {
            if (!byUnit.TryGetValue(unit, out var u) || A350UnitTables.StateOf(u.Facts.State) != A350UnitState.On) continue;
            if (centerLowerShowsOis && unit == A350Unit.CenterLower) continue;
            hosts.Add(new A350Host(unit, u.Index, A350Half.Left, u.Facts.LeftType, u.Facts.LeftDisplay));
            hosts.Add(new A350Host(unit, u.Index, A350Half.Right, u.Facts.RightType, u.Facts.RightDisplay));
        }
        return hosts;
    }

    /// <summary>Where <paramref name="screen"/> is placed among <paramref name="hosts"/> (in <see cref="Hosts"/>' order): of the halves
    /// whose display type names it, its home unit's first, else the first. Null when none does, and always for the two OIS screens
    /// (no unit's display).</summary>
    public static A350Host? Place(A350Screen screen, IEnumerable<A350Host> hosts)
    {
        if (screen is A350Screen.CaptainOis or A350Screen.FirstOfficerOis) return null;
        var home = A350UnitTables.HomeOf(screen);
        A350Host? first = null;
        foreach (var host in hosts)
        {
            if (A350UnitTables.ScreenOfType(host.Type) != screen) continue;
            if (host.Unit == home) return host;
            first ??= host;
        }
        return first;
    }

    /// <summary>Where <paramref name="screen"/> is placed by the units' facts alone (<see cref="Hosts"/>, then <see cref="Place(A350Screen, IEnumerable{A350Host})"/>).</summary>
    public static A350Host? Place(A350Screen screen, IReadOnlyList<A350UnitFacts> facts, bool centerLowerShowsOis) =>
        Place(screen, Hosts(facts, centerLowerShowsOis));
}
