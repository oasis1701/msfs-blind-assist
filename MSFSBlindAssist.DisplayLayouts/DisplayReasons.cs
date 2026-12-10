using MSFSBlindAssist.Services.PMDG;

namespace MSFSBlindAssist.Services.WasmMemory;

/// <summary>The spoken reasons a 757 display reader is unavailable or stopped (the 757's own list; the PMDG
/// reader has its own). "BlueBird file not recognised" is the one a missing layout always gives.</summary>
public static class DisplayReasons
{
    public const string FileNotRecognised = "BlueBird file not recognised";
    public const string FilesNotFound = "BlueBird 757 files not found";
    public const string MemoryNotFound = "aircraft memory not found";
    public const string NoAccess = "no access to the simulator";
    public const string UnexpectedValues = "unexpected values";
    public const string InternalError = "internal error, see the log";

    /// <summary>The 757's reason for a failure the shared module session gave. The session words its reasons for the PMDG
    /// 737 (<see cref="FmaReasons"/>) whatever the module, so a 757 reader passing one on as it is would tell the pilot
    /// "PMDG file not recognised" (found 2026-11-07). A reason worded alike in both lists passes through.</summary>
    public static string FromSession(string failure) => failure switch
    {
        FmaReasons.FileNotRecognised => FileNotRecognised,
        FmaReasons.FilesNotFound => FilesNotFound,
        _ => failure,
    };
}
