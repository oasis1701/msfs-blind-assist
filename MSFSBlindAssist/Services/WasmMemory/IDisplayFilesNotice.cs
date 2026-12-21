namespace MSFSBlindAssist.Services.WasmMemory;

/// <summary>
/// An aircraft's once-per-module-session "display files could not be loaded" line, as a
/// <see cref="DisplayMonitor{TLayout, TReading}"/> reaches it through <see cref="IDisplayEnvironment.FilesNotice"/>:
/// each aircraft words and latches its own.
/// </summary>
public interface IDisplayFilesNotice
{
    /// <summary>Says the line through <paramref name="speak"/> unless this notice said it already or the asking reader
    /// is <paramref name="muted"/>; a muted reader does not use it up.</summary>
    void Say(bool muted, Action<string> speak);
}
