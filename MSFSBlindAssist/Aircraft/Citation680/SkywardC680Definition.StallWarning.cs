using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The aircraft's own stall warning, spoken as it starts and ends (C680-BUGS "BA says nothing for the aircraft's stall
/// warning", ESSA-EDDF 2026-12-11).
/// <para>
/// What the aircraft warns with: its stick shakers and their sound. sound.xml plays its "shaker" event on
/// <c>L:SW_SOV_HANDLING_STICKSHAKER_L</c> and <c>_R</c>, and has no other stall aural. SovereignMfdPlugins.js sets those
/// from its two stall-warning computers (LH and RH STALL WARNING COMPUTER): on MSFS 2020 straight from the computer's
/// output, on MSFS 2024 from the SHAKER circuits the computers switch. The computers follow the SDK's
/// StallWarningPublisher at 0.8: the angle of attack at or above 80% of the sim's STALL ALPHA for 500 ms, airborne. So
/// the sim's own STALL WARNING (on at a lower angle in the clean test at FL250) is not what the pilot hears.
/// </para>
/// </summary>
public partial class SkywardC680Definition
{
    /// <summary>The two shaker L:vars, left and right.</summary>
    internal static readonly string[] StallWarningKeys = { "C680_SHAKER_L", "C680_SHAKER_R" };

    internal const string StallWarningOnLine = "Stall warning", StallWarningOffLine = "Stall warning off";

    /// <summary>The one Ctrl+M row "Stall Warning": never fed by the sim, it carries the line's mute, like the Gear row.</summary>
    internal const string StallWarningMuteKey = "C680_STALL_WARNING";

    // Whether the stall warning was last said as on.
    private bool _stallWarningSaid;

    /// <summary>
    /// A shaker flag read on its own subscription every frame it changes (SIM_FRAME with the CHANGED flag), so a
    /// half-second warning is never missed between two 1 Hz batches. Its panel row reads "--" until its first change.
    /// No Ctrl+M row of its own: both shakers speak one line, muted by the "Stall Warning" row (VAR-9).
    /// </summary>
    private static void ReadEveryFrame(Dictionary<string, SimVarDefinition> v, string key)
    {
        v[key].UpdateFrequency = UpdateFrequency.Continuous;
        v[key].IsAnnounced = true;
        v[key].ExcludeFromBatch = true;
        v[key].HighFrequency = true;
        v[key].ExcludeFromMonitorManager = true;
    }

    /// <summary>
    /// Says the stall warning starting and ending, interrupting, as the warning it is: one line for either shaker
    /// starting, "off" once both have stopped. The immediate line passes MainForm's mute wrap, so it checks the
    /// "Stall Warning" row itself; a muted change still moves the state, so unmuting says only what follows.
    /// Called before the re-baseline after a flight load or a reconnect silences the rest (<see cref="C680LoadSettle"/>).
    /// </summary>
    private bool AnnounceStallWarning(string key, ScreenReaderAnnouncer announcer)
    {
        if (Array.IndexOf(StallWarningKeys, key) < 0) return false;
        bool on = StallWarningKeys.Any(k => Live(k) >= 0.5);
        if (StallWarningLine(_stallWarningSaid, on) is { } line && !IsMuted(StallWarningMuteKey)) announcer.AnnounceImmediate(line);
        _stallWarningSaid = on;
        return true;
    }

    /// <summary>The line for the warning now <paramref name="on"/>, after it was last said as <paramref name="wasOn"/>; null for no change. Pure.</summary>
    internal static string? StallWarningLine(bool wasOn, bool on)
        => on == wasOn ? null : on ? StallWarningOnLine : StallWarningOffLine;
}
