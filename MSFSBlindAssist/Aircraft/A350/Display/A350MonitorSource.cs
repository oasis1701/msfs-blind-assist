namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Which PFD and ND the background call-outs and the Output read-outs follow (plan v2-06 Task 1): the captain's while its PFD is
/// shown on a unit, else the first officer's, else none. On 2.0.0 a display moves to another unit, or is shown nowhere, when a
/// unit is off or failed. Pure: no clock and no service.
/// </summary>
public static class A350MonitorSource
{
    /// <summary>The Ctrl+M row of the source sentence, and of the reconfiguration call-out of plan v2-06 Task 2: on by default.</summary>
    public const string RowKey = "A350_DISPLAY_RECONFIGURATION", RowLabel = "Display reconfiguration call-out";

    public const string FirstOfficers = "Call-outs from the first officer's PFD.", Captains = "Call-outs from the captain's PFD.";

    /// <summary>The screen the call-outs read: the captain's while it is shown (a unit hosts it, dark or not), else the first
    /// officer's while it is, else none. A captain's reading that could not be made is no evidence that its PFD is shown nowhere:
    /// it picks none, never the first officer's (a first officer's that could not be made is simply not shown). A missing captain's
    /// reading (null) is one not asked for: the first officer's is taken if shown.</summary>
    public static A350Screen? Pick(A350ScreenReading? captain, A350ScreenReading? firstOfficer) =>
        captain is { Failed: true } ? null
        : captain is { Shown: not null } ? captain.Screen
        : firstOfficer is { Shown: not null } ? firstOfficer.Screen
        : null;

    /// <summary>The sentence for a source that changed from <paramref name="before"/> to <paramref name="now"/>: said when the
    /// call-outs move to the other side's screens, null when unchanged, first, or to or from none.</summary>
    public static string? Said(A350Screen? before, A350Screen? now)
    {
        if (before is not { } from || now is not { } to) return null;
        bool fromFo = IsFirstOfficers(from), toFo = IsFirstOfficers(to);
        if (fromFo == toFo) return null;
        return toFo ? FirstOfficers : Captains;
    }

    /// <summary>Whether a screen is the first officer's side.</summary>
    public static bool IsFirstOfficers(A350Screen screen) => screen is A350Screen.FirstOfficerPfd or A350Screen.FirstOfficerNd
        or A350Screen.FirstOfficerMfd or A350Screen.FirstOfficerOis or A350Screen.FirstOfficerOuterMfd;
}

/// <summary>
/// The flap filter in front of <see cref="A350MonitorSource.Said"/>: a source change counts once it has been the same for
/// <see cref="Agreeing"/> reads in a row, so a unit restarting or a display cycling (A, B, A) says nothing, and the first read is
/// the baseline. Pure; the monitor feeds it one pick per tick.
/// </summary>
public sealed class A350SourceFilter
{
    public const int Agreeing = 2;

    private bool _started;
    private A350Screen? _settled, _candidate, _lastSide;
    private int _count;

    /// <summary>The source that has settled (null: none, or nothing read yet): the one the call-outs are observed from.</summary>
    public A350Screen? Settled => _settled;

    /// <summary>Forget everything: the next read is a baseline again, and so is the first side that settles (a flight was loaded,
    /// the service started, the aircraft switched).</summary>
    public void Reset()
    {
        _started = false;
        _settled = _candidate = _lastSide = null;
        _count = 0;
    }

    /// <summary>The source of this read; the sentence once a change has settled, else null. The last settled SIDE is remembered
    /// through a spell of none: a side settling that differs from it is said, whatever lay between; the first side after a
    /// <see cref="Reset"/> is the baseline and says nothing.</summary>
    public string? Feed(A350Screen? source)
    {
        if (!_started)
        {
            _started = true;
            _settled = _lastSide = source;
            return null;
        }
        if (source == _settled)
        {
            _count = 0;
            _candidate = null;
            return null;
        }
        if (_count > 0 && source == _candidate) _count++;
        else
        {
            _candidate = source;
            _count = 1;
        }
        if (_count < Agreeing) return null;
        var said = A350MonitorSource.Said(_lastSide, source);
        _settled = source;
        if (source != null) _lastSide = source;
        _candidate = null;
        _count = 0;
        return said;
    }
}
