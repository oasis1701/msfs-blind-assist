namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// A value read from a draw, taken only when two reads in a row agree: a reading can catch the aircraft
/// mid-change [A350-2], so a single read may show a half-updated screen, and that must never be announced.
/// </summary>
public sealed class A350StableValue<T>
{
    private T? _pending;
    private bool _hasPending;

    public T? Current { get; private set; }
    public bool HasValue { get; private set; }

    /// <summary>Offers a fresh read; true (with the value) when it is confirmed and differs from what was taken.</summary>
    public bool Offer(T value, out T taken)
    {
        taken = value;
        if (_hasPending && EqualityComparer<T>.Default.Equals(value, _pending))
        {
            if (HasValue && EqualityComparer<T>.Default.Equals(value, Current)) return false;
            Current = value;
            HasValue = true;
            return true;
        }
        _pending = value;
        _hasPending = true;
        return false;
    }

    public void Reset()
    {
        _pending = default; _hasPending = false;
        Current = default; HasValue = false;
    }
}

/// <summary>What the display reader says about itself.</summary>
public static class A350DisplayStatus
{
    public const string GettingReady = "A350 displays getting ready";

    /// <summary>What a display reads before its first good draw (none yet, or none young enough).</summary>
    public const string NotAvailableYet = "The A350 displays are not available yet.";

    /// <summary>What a display reads when a good draw shows nothing on it.</summary>
    public const string Blank = "Off: no power, or nothing shown.";
    public const string Ready = "A350 displays ready";
    public static string NotAvailable(string reason) => "A350 displays not available: " + reason;
    public static string Unreadable(string gauge, int index) => $"A350 {NameOf(gauge, index)} cannot be read at the moment";
    public static string Readable(string gauge, int index) => $"A350 {NameOf(gauge, index)} readable again";
    public static string Unreadable(A350Screen screen) => $"A350 {NameOf(screen)} cannot be read at the moment";
    public static string Readable(A350Screen screen) => $"A350 {NameOf(screen)} readable again";
    /// <summary>What every screen of one read failing together says (<see cref="A350ReadHealth.ReportScreens"/>).</summary>
    public const string ScreensUnreadable = "A350 displays cannot be read at the moment";
    public const string ReadableAgain = "A350 displays readable again";

    /// <summary>What the display component reads disagrees with the A350's own L:vars (<see cref="IA350DisplayEngine.Check"/>): what goes
    /// without.</summary>
    public static string FactsMismatch(bool pause, bool values) => "MSFSBA does not match this A350 version yet: "
        + string.Join(", ", new[] { pause ? "pause alerts off" : null, values ? "display values may be wrong" : null }.Where(w => w != null));

    /// <summary>Why no display can be read (<see cref="A350ReaderStatus"/>).</summary>
    public static string CannotRead(A350ReaderFailure why) => "A350 displays cannot be read: " + why switch
    {
        A350ReaderFailure.NoSim => "the simulator is not running",
        A350ReaderFailure.AccessDenied => "MSFSBA may not read the simulator; is MSFS running as administrator?",
        A350ReaderFailure.NotFound => "the A350 is not found in the simulator",
        _ => "an error in the reader, written to the log",
    };

    /// <summary>A drawn gauge as the pilot knows it: the displays that are no display unit (EFIS, CTR and MFD are the units'
    /// screens now, named by <see cref="NameOf(A350Screen)"/>).</summary>
    public static string NameOf(string gauge, int index) => (gauge, index) switch
    {
        ("FCU", _) => "FCU display",
        ("RMP", _) => $"RMP {index + 1} display",
        ("ISIS", _) => "standby instrument display",   // the ISIS or the SND: the index does not tell which ([A350-69])
        ("SFD", _) => "standby flight display",
        ("SND", _) => "standby navigation display",
        ("BAT", _) => "BAT display",
        ("REFUEL_PANEL", _) => "refuel panel display",
        ("HUD", 0) => "captain HUD",
        ("HUD", 1) => "first officer HUD",
        _ => gauge,
    };

    /// <summary>A display unit's screen as the pilot knows it.</summary>
    public static string NameOf(A350Screen screen) => screen switch
    {
        A350Screen.CaptainPfd => "captain PFD",
        A350Screen.CaptainNd => "captain ND",
        A350Screen.FirstOfficerPfd => "first officer PFD",
        A350Screen.FirstOfficerNd => "first officer ND",
        A350Screen.EngineWarning => "E/WD",
        A350Screen.SystemDisplay => "SD",
        A350Screen.CaptainMfd => "captain MFD",
        A350Screen.FirstOfficerMfd => "first officer MFD",
        A350Screen.CaptainOis => "captain OIS",
        A350Screen.FirstOfficerOis => "first officer OIS",
        A350Screen.CaptainOuterMfd => "captain outer MFD",
        A350Screen.FirstOfficerOuterMfd => "first officer outer MFD",
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };
}
