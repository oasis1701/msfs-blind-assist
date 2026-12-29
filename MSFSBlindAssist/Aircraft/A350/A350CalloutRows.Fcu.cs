namespace MSFSBlindAssist.Aircraft.A350;

internal static partial class A350CalloutRows
{
    /// <summary>The FCU mode call-outs' rows: speed, heading and altitude, managed or selected.</summary>
    public static readonly IReadOnlyList<(string Key, string Label)> Fcu =
        A350ModeCallouts.Modes.Select(m => (m.Key, m.Label)).ToList();
}
