namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// WHEEL's three gears and their doors, put right from the aircraft's own variables, as <see cref="A350CondPacks"/> does COND's packs: the
/// display component answers INI_GEARn_POSITION and INI_GEARn_DOOR_RATIO from a copy the aircraft no longer writes. On the A350-1000's
/// flight to Vienna (2026-12-28) its draw had both main doors open from the climb to the stand, and the right gear in transit after the
/// landing, while the cockpit showed the doors closed and all three gears down. The same variables as the sim streams them are right.
/// </summary>
public static class A350WheelGears
{
    /// <summary>WHEEL's gears by their place in the names, the aircraft's own numbers: 0 the nose, 1 the left, 2 the right.</summary>
    private static readonly string[] Gears = { "Nose gear", "Left main gear", "Right main gear" };

    private static string Position(int gear) => $"INI_GEAR{gear}_POSITION";
    private static string DoorRatio(int gear) => $"INI_GEAR{gear}_DOOR_RATIO";

    /// <summary>The variables the gears are told from.</summary>
    public static readonly IReadOnlyList<string> Inputs = new[] { 0, 1, 2 }.SelectMany(g => new[] { Position(g), DoorRatio(g) }).ToArray();

    /// <summary>The page's symbols with each gear's state as its variables say it, by the page's own limits: the triangle stands from a
    /// position of 50, a door leaves its closed place at any ratio over 0. As drawn: a gear whose variables are not read yet, one "not
    /// locked" (the triangle's red or amber is a fault's, not a position's), and doors the page draws none of.</summary>
    internal static IReadOnlyList<A350Symbol> Righted(IReadOnlyList<A350Symbol> symbols, Func<string, double?> value) =>
        symbols.Select(s => s.Kind == A350SymbolKind.Gear && Array.IndexOf(Gears, s.Name) is >= 0 and var gear
            && value(Position(gear)) is double position && value(DoorRatio(gear)) is double doors ? s with { State = State(s.State, position, doors) } : s).ToList();

    private static string State(string drawn, double position, double doors)
    {
        const double Down = 50;
        int split = drawn.IndexOf(';');
        string gear = split < 0 ? drawn : drawn[..split];
        if (!gear.StartsWith("not locked", StringComparison.Ordinal)) gear = position >= Down ? "down, green" : position > 0 || doors > 0 ? "in transit" : "up";
        if (split < 0) return gear;
        string door = drawn[(split + 2)..];
        // "one door not read", or the nose's two doors told apart: the colour is the last word either way.
        int comma = door.LastIndexOf(',');
        if (comma < 0) return $"{gear}; {door}";
        string noun = door.StartsWith("door ", StringComparison.Ordinal) ? "door" : "doors";
        return $"{gear}; {noun} {(doors > 0 ? "open" : "closed")}{door[comma..]}";
    }
}
