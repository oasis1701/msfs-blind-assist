namespace MSFSBlindAssist.Aircraft.A350;

internal static partial class A350CalloutRows
{
    /// <summary>The datalink call-outs' rows.</summary>
    public static readonly IReadOnlyList<(string Key, string Label)> Datalink = new[]
    {
        (A350UplinkCallout.Key, A350UplinkCallout.Label),
    };
}
