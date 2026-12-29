namespace MSFSBlindAssist.Aircraft.A350;

internal static partial class A350CalloutRows
{
    /// <summary>The display reconfiguration call-out's row (plan v2-06): the source sentence of the background call-outs, and the
    /// moves of a display from one screen to another.</summary>
    public static readonly IReadOnlyList<(string Key, string Label)> Reconfiguration = new[]
    {
        (Display.A350MonitorSource.RowKey, Display.A350MonitorSource.RowLabel),
    };
}
