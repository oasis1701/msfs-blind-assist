namespace MSFSBlindAssist.Services.WasmMemory;

/// <summary>
/// The app's side of a display monitor, so it runs against fakes: the clock, the readers' simulator inputs, the Ctrl+M
/// mutes, speech, the named logs and the shared module session's analysis and memory search. The monitor calls every
/// member on the UI thread except <see cref="Log"/>, which an abandoned job's clean-up may call from a pool thread.
/// In its own file, apart from the reading, sampler and reader types, so a tool that links a sampler never takes the
/// files notice and the session types with it.
/// </summary>
public interface IDisplayEnvironment
{
    long NowMs { get; }

    /// <summary>The values of the reader inputs whose <see cref="DisplaySimInput.Key"/>s are <paramref name="keys"/>, each
    /// under its key, or null while the simulator is disconnected, no flight runs or another aircraft is loaded (the
    /// monitor then waits, silently): with no keys at all, too.</summary>
    DisplaySimValues? ReadSimulator(IReadOnlyList<string> keys);

    bool IsMuted(string muteKey);

    /// <summary>The module session's one "display files could not be loaded" line, shared by every reader of the
    /// module (S14).</summary>
    IDisplayFilesNotice FilesNotice { get; }

    /// <summary>The non-interrupting announce (S5).</summary>
    void Speak(string text);

    void Log(string channel, string line);

    Task<ModuleAnalysis> AnalyseAsync();

    Task<ModuleLocation> LocateAsync();
}
