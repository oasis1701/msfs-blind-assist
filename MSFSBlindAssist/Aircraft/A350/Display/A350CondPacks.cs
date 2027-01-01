namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The colour of COND's pack numbers, put right from the aircraft's own variables. The page draws a pack's number green while the pack
/// is on and without a fault, else amber. The aircraft keeps two objects for some of its variables, one of them never written after the
/// start, and the display component answers INI_AIR_PACKn_FAULT from that one: with both packs on and green in the cockpit, the draw came
/// back amber (OTHH, 2026-12-25). The same variable as the sim streams it is right. BLEED draws its packs from values of its own.
/// </summary>
public static class A350CondPacks
{
    /// <summary>COND's page number.</summary>
    internal const int Page = 6;

    /// <summary>Where the page draws each pack's number (own coordinates).</summary>
    private static readonly (float X, float Y)[] Numbers = { (326, 914), (447, 914) };

    private static string Fault(int pack) => $"INI_AIR_PACK{pack}_FAULT";
    private static string Button(int pack) => $"INI_AIR_PACK{pack}_BUTTON";
    private static string Flow(int pack) => $"INI_AIR_PACK{pack}_FLOW";

    /// <summary>The variables <see cref="Colour"/> is told from.</summary>
    public static readonly IReadOnlyList<string> Inputs = new[] { 1, 2 }.SelectMany(p => new[] { Fault(p), Button(p), Flow(p) }).ToArray();

    /// <summary>The colour the cockpit shows pack <paramref name="pack"/> in: amber with its fault; green with none while its button is in
    /// and its flow is up (the pack off, the flow falls off at once). Null where the variables do not say: as drawn.</summary>
    public static string? Colour(int pack, Func<string, double?> value)
    {
        const double FlowUp = 0.95;
        if (value(Fault(pack)) is not double fault || value(Button(pack)) is not double button || value(Flow(pack)) is not double flow) return null;
        return fault != 0 ? "amber" : button >= 0.5 && flow >= FlowUp ? "green" : null;
    }

    /// <summary>The page's rows with each pack's number in <paramref name="colour"/>'s colour.</summary>
    internal static IReadOnlyList<IReadOnlyList<DrawnCell>> Coloured(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, Func<int, string?> colour) =>
        rows.Select(row => (IReadOnlyList<DrawnCell>)row.Select(c =>
        {
            int i = Array.FindIndex(Numbers, n => Math.Abs(c.X - n.X) <= 10 && Math.Abs(c.Y - n.Y) <= 10);
            return i >= 0 && c.Text.Trim() == $"{i + 1}" && c.Colour is "amber" or "green" && colour(i + 1) is { } right ? c with { Colour = right } : c;
        }).ToList()).ToList();
}
