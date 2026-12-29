namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The A350's E/WD call-outs, window open or closed: from each reading of the center upper unit the display monitor's tick
/// makes, first (<see cref="A350PfdMonitor.EcamDrawn"/>), each new warning-display line spoken with its colours
/// (A350EcamAnnouncer) unless its row (warnings, cautions, memos: <see cref="Rows"/>) is unticked in Ctrl+M; a warning or caution
/// that ends is said "cleared" under the row it was said under. Ctrl+E flips the three together, as on the A380. It keeps the
/// latest capture for the Alt+E window. Muted, it still follows the display, so unmuting never replays old lines. A line with red
/// in it goes to speakNow (the tick's first interrupts, A350TickSpeech), amber, the rest and every "cleared" are queued.
/// </summary>
public sealed class A350EcamMonitor : IDisposable
{
    /// <summary>The E/WD's three Ctrl+M rows (plan 28, D12: as on the Fenix).</summary>
    public const string WarningsKey = "A350_ECAM_WARNINGS", CautionsKey = "A350_ECAM_CAUTIONS", MemosKey = "A350_ECAM_MEMOS";

    public static readonly IReadOnlyList<(string Key, string Label)> Rows = new[]
    {
        (WarningsKey, "E/WD warnings"), (CautionsKey, "E/WD cautions"), (MemosKey, "E/WD memos"),
    };

    /// <summary>The one row the three replaced; until <see cref="SplitOldMute"/> has run, unticked it still mutes all three.</summary>
    public const string OldMuteKey = "A350_ECAM_WD";

    /// <summary>In the disabled list once the old row's mute has been carried to the three.</summary>
    public const string SplitDone = "A350_ECAM_WD_SPLIT";

    /// <summary>Once: with the old row unticked, the three start unticked and the old row goes; a row ticked back later stays so.</summary>
    public static void SplitOldMute(ICollection<string> disabled)
    {
        if (disabled.Contains(SplitDone)) return;
        if (disabled.Remove(OldMuteKey))
            foreach (var (key, _) in Rows.Where(r => !disabled.Contains(r.Key)))
                disabled.Add(key);
        disabled.Add(SplitDone);
    }

    public static string KeyFor(EcamRow row) => row switch
    {
        EcamRow.Warning => WarningsKey,
        EcamRow.Caution => CautionsKey,
        _ => MemosKey,
    };

    /// <summary>Whether a row is muted: by its own key, or, for the E/WD's three rows until the split has run, by the old row (never
    /// the reversers', which the old row never held).</summary>
    private bool RowMuted(string key) =>
        _muted(key) || Rows.Any(r => r.Key == key) && _muted(OldMuteKey) && !_muted(SplitDone);

    /// <summary>The reverser call-outs' own Ctrl+M row (<see cref="A350CalloutRows.Ecam"/>).</summary>
    public const string ReverserKey = "A350_ECAM_REVERSERS", ReverserLabel = "Reverser call-outs";

    private readonly A350ReverserCallout _reversers = new();

    /// <summary>How long after a flight load (<see cref="Rebaseline"/>) the display call-outs follow the new flight
    /// silently, from its first draw: what it shows as it loads is its baseline, never news (review 2026-10-29: each line
    /// flight B showed that flight A lacked was spoken as new).</summary>
    public static readonly TimeSpan SettleAfterLoad = TimeSpan.FromSeconds(10);

    private volatile bool _rebaseline;
    private DateTime? _settleUntil;   // the reading loop's own

    private readonly Func<string, bool> _muted;
    private readonly Action<string> _speak;
    private readonly Action<string>? _speakNow;
    private readonly A350EcamAnnouncer _announcer;
    private readonly Func<DateTime> _now;
    private sealed record Kept(A350DrawCapture Capture, DateTime At);
    private volatile Kept? _latest;   // one reference, written by the display tick, read by the windows

    /// <summary>The latest capture of the center upper unit (<see cref="A350Ewd.Pair"/>'s) that was read whole, or null when there is none younger than
    /// <see cref="A350PfdMonitor.MaxAge"/> (review 2026-10-29: Alt+E read the last capture whatever its age).</summary>
    public A350DrawCapture? LatestCapture => _latest is { } kept && _now() - kept.At <= A350PfdMonitor.MaxAge ? kept.Capture : null;

    /// <param name="muted">Whether a Ctrl+M row is unticked, asked by its key (the E/WD's are <see cref="Rows"/>).</param>
    /// <param name="now">The time a draw arrives and is read (tests replace it).</param>
    /// <param name="speakNow">Says a line that should interrupt: every line spoken with red in it goes here, every other to
    /// <paramref name="speak"/> (plan 28, D11). Null: everything is queued through <paramref name="speak"/>.</param>
    public A350EcamMonitor(Func<string, bool> muted, Action<string> speak, Func<DateTime>? now = null, Action<string>? speakNow = null)
    {
        _muted = muted;
        _speak = speak;
        _speakNow = speakNow;
        _now = now ?? (() => DateTime.UtcNow);
        _announcer = new A350EcamAnnouncer(_now);
    }

    /// <summary>One draw of the center upper unit read (<see cref="A350Ewd.Read"/>: the unit's capture, or its two screens' own readings
    /// paired): speak what appeared; nothing for no reading or a failed one.</summary>
    public void Observe(A350DrawCapture? cap)
    {
        if (cap == null || !cap.Ok) return;
        var now = _now();
        _latest = new Kept(cap, now);
        if (_rebaseline)
        {
            _rebaseline = false;
            _announcer.Reset();
            _settleUntil = now + SettleAfterLoad;
        }
        if (_clearPressed)
        {
            _clearPressed = false;
            _announcer.NoteClearPress();   // at this read: a line it first sees gone is the press's
        }
        var view = A350Ewd.Read(cap);
        // A display of the center upper unit dark or shown nowhere is unread by its own readers, as a dark ND is: what was known is
        // kept, so no warning is called cleared and none said again when it returns; the other display reads on (plan v2-01 fix round
        // 1). The system display (class SD) draws the warning display and the mailbox, the engine and warning display (class EWD) the
        // engine block. Both dark is a dark E/WD, read as one always was (fix round 2): the announcer takes the unpowered view as its
        // baseline, so a power-up speaks the whole list (plan v2-05 Task 9: A_dark_ewd_clears_nothing).
        bool warningDark = view.WarningDark && !view.EngineDark;
        bool engineDark = view.EngineDark && !view.WarningDark;
        IReadOnlyList<EcamSaid> lines = warningDark ? Array.Empty<EcamSaid>() : _announcer.Observe(view);
        IReadOnlyList<string> reverse = engineDark ? Array.Empty<string>() : _reversers.Observe(A350Ewd.Reversers(view), now);
        if (_disposed) return;
        bool settling = _settleUntil is { } until && now < until;
        if (settling) _announcer.ForgetAlerts();   // never heard, so its going is no news
        foreach (var line in lines)
            Speak(line.Text, line.Red, settling, KeyFor(line.Row));
        foreach (var line in reverse)
            Speak(line, A350InterruptGate.HoldsRed(line), settling, ReverserKey);
        // Last, so a mailbox read that throws costs the E/WD nothing it would have said.
        UnitRead?.Invoke(cap, view.Powered && !warningDark, settling);
    }

    /// <summary>Handed each draw of the center upper unit that read, after the E/WD's own call-outs: the capture (the unit's, or its
    /// two screens' own readings paired, <see cref="A350Ewd.Pair"/>), whether the system display is powered and whether the call-outs
    /// are settling after a flight load (plan 28, D14: the ATC mailbox's uplink call-out). Called on the display monitor's pool
    /// thread.</summary>
    public Action<A350DrawCapture, bool, bool>? UnitRead { get; set; }

    /// <summary>Says one line a call-out found, its row asked only when there is something to say: a line holding red to speakNow
    /// when there is one (which one interrupts is the tick's, A350TickSpeech, final review M5), every other queued.</summary>
    private void Speak(string line, bool red, bool settling, string rowKey)
    {
        string? quiet = settling ? "settling after a load" : RowMuted(rowKey) ? "muted" : null;
        if (quiet != null) A350SpeechLog.Quiet("E/WD", quiet, line);
        else if (_speakNow != null && red) _speakNow(line);
        else _speak(line);
    }

    private volatile bool _clearPressed;

    /// <summary>A CLR or EMER CANCEL press MSFSBA sent (any thread): noted at the next read, so a line that goes then is not said cleared.</summary>
    public void NoteClearPress() => _clearPressed = true;

    /// <summary>A flight was loaded: the last flight's E/WD is dropped, and the new one's, from its first draw, is followed
    /// silently for <see cref="SettleAfterLoad"/> (the reading loop resets the announcer itself, which only it touches).</summary>
    public void Rebaseline()
    {
        _latest = null;
        _rebaseline = true;
    }

    /// <summary>Flips the E/WD's three rows together in a Ctrl+M disabled list (after <see cref="SplitOldMute"/>): all three unticked
    /// are ticked again, true; otherwise the missing ones are unticked, false.</summary>
    public static bool Toggle(ICollection<string> disabled)
    {
        SplitOldMute(disabled);
        if (Rows.All(r => disabled.Contains(r.Key)))
        {
            foreach (var (key, _) in Rows) disabled.Remove(key);
            return true;
        }
        foreach (var (key, _) in Rows.Where(r => !disabled.Contains(r.Key)))
            disabled.Add(key);
        return false;
    }

    public static string ToggleSpoken(bool enabled) => enabled ? "E W D monitoring enabled" : "E W D monitoring disabled";

    /// <summary>Set by <see cref="Dispose"/>: a tick that ends after it (an aircraft switch mid-draw) says nothing (review
    /// 2026-10-29).</summary>
    private volatile bool _disposed;

    public void Dispose()
    {
        _disposed = true;
    }
}

/// <summary>
/// The thrust reversers called as a pilot monitoring calls them (plan 04, from the landing of 2026-11-02 on 1.2.8), from the E/WD's
/// "REV" over each engine: "Reverse green" once every engine showing REV reads green (two reads in a row agreeing, [A350-2]), the
/// engine named when only one shows it; an engine whose REV stays amber past <see cref="AmberHold"/> named once ("Reverse 2 amber").
/// Stowed, it starts again. Pure; the levers' own sentences are A350LeverSpeech's.
/// </summary>
public sealed class A350ReverserCallout
{
    public static readonly TimeSpan AmberHold = TimeSpan.FromSeconds(3);

    private string? _previous;              // the last read, as one key
    private bool _greenSaid;
    private readonly Dictionary<int, DateTime> _amberSince = new();
    private readonly HashSet<int> _amberSaid = new();

    public IReadOnlyList<string> Observe(IReadOnlyList<(int Engine, string Colour)> reversers, DateTime now)
    {
        string key = string.Join(";", reversers.Select(r => r.Engine + r.Colour));
        bool agreed = key == _previous;
        _previous = key;
        if (reversers.Count == 0)
        {
            _greenSaid = false;
            _amberSince.Clear();
            _amberSaid.Clear();
            return Array.Empty<string>();
        }
        var said = new List<string>();
        foreach (var (engine, colour) in reversers)
        {
            if (colour != "amber")
            {
                _amberSince.Remove(engine);
                _amberSaid.Remove(engine);   // an amber that comes back (hanging as it stows) is said again
                continue;
            }
            if (!_amberSince.TryGetValue(engine, out var since))
                _amberSince[engine] = since = now;
            if (now - since >= AmberHold && _amberSaid.Add(engine))
                said.Add($"Reverse {engine} amber");
        }
        if (agreed && !_greenSaid && reversers.All(r => r.Colour == "green"))
        {
            _greenSaid = true;
            said.Add(reversers.Count == 1 ? $"Reverse {reversers[0].Engine} green" : "Reverse green");
        }
        return said;
    }
}
