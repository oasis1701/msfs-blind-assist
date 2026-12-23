using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The 2.0.0 MFD captures (plan v2-03): each <c>v2_mfd_&lt;page&gt;.json</c> is the center lower unit's whole capture,
/// both MFDs in it (the captain's on the left half, the first officer's on the right). A test takes the MFD it needs out of it as the display service does: through the unit split
/// (<see cref="A350UnitSplit"/>), each display in its own coordinates, never by hand-cut coordinates.
/// </summary>
internal static class A350MfdFixtures
{
    /// <summary>The side's MFD reading of <paramref name="fixture"/> (its name without ".json"; 0 the captain's, 1 the first
    /// officer's), as the display service gives it for the center lower unit: the side's FMGS display, its half of the unit.</summary>
    public static A350ScreenReading Reading(string fixture, int side = 0)
    {
        var split = A350UnitSplit.Split(A350Fixtures.Capture(fixture + ".json"));
        var screen = side == 0 ? A350Screen.CaptainMfd : A350Screen.FirstOfficerMfd;
        var half = side == 0 ? A350Half.Left : A350Half.Right;
        if (split.Count <= side)
            return new A350ScreenReading(screen, null, A350UnitState.Off, true, null);   // the unit drew no display: dark
        var (display, own) = split[side];
        if (display.Class != "FMGS")
            throw new InvalidOperationException($"{fixture}'s {half} half is a {display.Class}, not an MFD");
        var shown = new A350ShownDisplay(screen, A350Unit.CenterLower, half, own, display.OriginX, display.OriginY, display.Scale);
        return new A350ScreenReading(screen, shown, A350UnitState.On, A350UnitSplit.DrewNothing(own), null);
    }

    /// <summary>The side's MFD's own capture in <paramref name="fixture"/> (<see cref="Reading"/>).</summary>
    public static A350DrawCapture Own(string fixture, int side = 0) =>
        Reading(fixture, side).Shown?.Capture ?? throw new InvalidOperationException($"{fixture} shows no MFD");

    /// <summary>The side's MFD lines in <paramref name="fixture"/>, as the MFD window reads them.</summary>
    public static IReadOnlyList<MfdLine> Lines(string fixture, int side = 0) => A350MfdShapes.ReadCapture(Own(fixture, side));

    /// <summary>What each line says (<see cref="Lines"/>).</summary>
    public static IReadOnlyList<string> Spoken(string fixture, int side = 0) => Lines(fixture, side).Select(l => l.Spoken).ToList();

    /// <summary>The side's MFD as its screen model (<see cref="A350MfdShapes.ToScreen"/>).</summary>
    public static MfdScreen Screen(string fixture, int side = 0) => A350MfdShapes.ToScreen(Own(fixture, side), side);

    /// <summary>Every 2.0.0 MFD capture's name (without ".json"), <c>v2_mfd_dark</c> (no display) among them.</summary>
    public static IReadOnlyList<string> All() =>
        Directory.GetFiles(A350Fixtures.Dir, "v2_mfd_*.json").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal).ToList()!;
}
