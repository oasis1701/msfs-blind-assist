using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The A350's displays in the background, asked of the display service by screen (plan v2-01 Task 8): the captain's side
/// (<see cref="CaptainsSide"/>: the PFD, the ND, the E/WD, the SD and the MFD) in one read each tick, the engine and warning display
/// and the system display handed to the E/WD monitor (<see cref="EcamDrawn"/>); the captain's PFD's FMA changes spoken with
/// colours (A350FmaAnnouncer), each behind its column's Ctrl+M row, and the flags it raises (A350PfdFlagAnnouncer), behind
/// their one row, and the PFD and ND handed on to the aircraft definition (<see cref="SourceDrawn"/>), the captain's while the captain's
/// PFD is shown on a unit, else the first officer's (<see cref="A350MonitorSource"/>), read in the same tick's one read; the captain's MFD, for
/// the FMS messages (A350FmsMessageAnnouncer) heard with the MFD window closed, behind their own Ctrl+M row; the first
/// officer's screens (<see cref="QuietScreens"/>) while someone reads them, else now and then; and, as gauges (the displays that
/// are no display unit), RMP 1 and the SFD in turn (<see cref="Others"/>) and the ones only a status display or a window reads
/// (<see cref="Quiet"/>). A tick's screens and gauges are read together, in one reading.
/// Each screen's latest reading and each gauge's latest draw is kept for its status display. Muted, it still follows the FMA,
/// so unmuting never replays old modes.
/// </summary>
public sealed class A350PfdMonitor : IDisposable
{
    public const int PeriodMs = 500;

    /// <summary>How old a display's latest draw or reading may be and still be read as its display (review 2026-10-29: kept for
    /// ever, the last flight's displays were read as live after the reader stopped). A display drawn in turn comes round every
    /// few seconds, up to about half a minute on a slow PC; an older draw is no draw.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);

    /// <summary>The screens read every tick: what the background speaks from (the E/WD's warnings, the FMA, the flags, the FMS
    /// messages) and the ND's reads. Read in this order, in one read.</summary>
    public static readonly IReadOnlyList<A350Screen> CaptainsSide = new[]
    {
        A350Screen.CaptainPfd, A350Screen.CaptainNd, A350Screen.EngineWarning, A350Screen.SystemDisplay, A350Screen.CaptainMfd,
    };

    /// <summary>Screens only a status display or a window reads: asked for, one a tick in turn, while one was asked in the last
    /// <see cref="WantedFor"/> (all of those at once), and otherwise again after <see cref="QuietEvery"/>, so a window opening
    /// on one finds a reading younger than <see cref="MaxAge"/>. (Any other screen is read while it is asked for or pressed.)</summary>
    public static readonly IReadOnlyList<A350Screen> QuietScreens = new[]
    {
        A350Screen.FirstOfficerPfd, A350Screen.FirstOfficerNd, A350Screen.FirstOfficerMfd,
    };

    /// <summary>Gauges (the displays that are no display unit) a hotkey reads at once, drawn in turn every tick: RMP 1 (X, the
    /// squawk) and the SFD (Alt+I). The captain's side screens are read besides: the background speaks from them.</summary>
    public static readonly IReadOnlyList<(string Gauge, int Index)> Others = new[] { ("RMP", 0), ("SFD", 0) };

    /// <summary>Gauges only a status display or a window reads: one a tick, in turn, while one was read in the last
    /// <see cref="WantedFor"/>, and otherwise again after <see cref="QuietEvery"/>, so its latest draw is never older than
    /// <see cref="MaxAge"/> when a status display opens on it (perf review 2026-10-30: each was drawn every fourth tick,
    /// read or not).</summary>
    public static readonly IReadOnlyList<(string Gauge, int Index)> Quiet = new[]
    {
        ("REFUEL_PANEL", 0),
        ("FCU", 0), ("RMP", 1), ("RMP", 2), ("SND", 0), ("BAT", 0), ("HUD", 0), ("HUD", 1),
        ("ISIS", 0), ("ISIS", 1),   // the two standby units, in either order (IniBuildsA350Definition.StandbyUnit)
    };

    public static readonly TimeSpan WantedFor = TimeSpan.FromSeconds(10), QuietEvery = TimeSpan.FromSeconds(15);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), DateTime> _askedAt = new(), _triedAt = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<A350Screen, DateTime> _askedScreenAt = new(), _triedScreenAt = new();

    private readonly Func<A350Screen[], (string Gauge, int Index)[], Task<A350TickRead?>> _read;
    private readonly Func<string, bool> _muted;
    private readonly Action<string> _speak;
    private readonly Action<string>? _speakNow;
    private readonly A350FmaAnnouncer _fma = new();
    private readonly A350PfdFlagAnnouncer _flags = new();
    private readonly A350FmsMessageAnnouncer _messages = new();
    private readonly A350FmsNotices _notices = new();   // the FMS page's top line (D-ATIS RECEIVED), said with a window open too
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), (A350DrawCapture Capture, DateTime At, DateTime Taken)> _latest = new();   // Taken: its tick's start
    private readonly System.Collections.Concurrent.ConcurrentDictionary<A350Screen, (A350ScreenReading Reading, DateTime At, DateTime Taken)> _latestScreen = new();
    private readonly Func<DateTime> _now;
    private int _other, _quiet, _quietScreen;
    private CancellationTokenSource? _cts;
    private volatile bool _rebaseline, _rebaselineMessages;
    private DateTime? _settleUntil;   // the reading loop's own
    private readonly A350SourceFilter _sourceFilter = new();   // the reading loop's own
    private volatile bool _captainNotShown;   // the last read showed no captain's PFD: the first officer's are read with the next tick's
    private volatile int _sourceCode = -1;   // the picked screen, -1 for none
    private readonly object _messageGate = new();   // the message line's reads, and an MFD window opening or closing
    private readonly HashSet<string> _failing = new();   // the readers whose last read threw (the reading loop's own)

    /// <summary>A flight was loaded: the last flight's draws are dropped, and the new flight's FMA, from its first reading, is
    /// followed silently for <see cref="A350EcamMonitor.SettleAfterLoad"/> (review 2026-10-29: each column flight B
    /// showed differently from flight A was spoken); the reading loop resets the announcer itself, which only it touches.</summary>
    public void Rebaseline()
    {
        Log.Info("A350Display", "a flight was loaded: the displays' call-outs follow it silently at first");
        _latest.Clear();
        _latestScreen.Clear();
        _captainNotShown = false;
        _sourceCode = -1;
        _triedAt.Clear();   // the quiet displays are drawn again at once for the new flight
        _triedScreenAt.Clear();
        _rebaseline = true;
        _rebaselineMessages = true;   // the new flight's message line is its baseline, whichever read comes first
    }

    /// <summary>True while an MFD window is open: it says the FMS messages itself, so they are followed silently here. The
    /// window marks itself open and closed through <see cref="MfdWindowOpening"/> and <see cref="MfdWindowClosed"/>.</summary>
    public Func<bool>? MfdWindowOpen { get; set; }

    /// <summary>True while the MFD is dark: it shows no message, so its draw decides nothing.</summary>
    public Func<bool>? MfdDark { get; set; }

    /// <summary>An MFD window opens: <paramref name="markOpen"/> marks it open, and the background's agreed read of the
    /// captain's message line comes back as the window's last read (<see cref="A350MfdWindowMessages"/>), so a message the
    /// background has read only once is the window's to say, and one it said is not said again. Under the lock of the
    /// background's reads: an agreement either sees the window open or is in the read the window starts from.</summary>
    public string? MfdWindowOpening(Action markOpen)
    {
        lock (_messageGate)
        {
            markOpen();
            return _messages.Agreed;
        }
    }

    /// <summary>An MFD window has closed, <paramref name="captainRead"/> its last read of the captain's message line (null:
    /// it read none): that read becomes the background's agreed one, so what the window said is not said again and what it
    /// never saw is (final review 2026-10-29: the background's second read of a message the window had said spoke it again
    /// once the window closed). <paramref name="markClosed"/> marks it closed under the same lock.</summary>
    public void MfdWindowClosed(string? captainRead, Action markClosed)
    {
        lock (_messageGate)
        {
            if (captainRead != null) _messages.Baseline(captainRead);
            markClosed();
        }
    }

    /// <param name="read">Reads the screens asked for and draws the gauges asked for (the displays that are no display unit) in ONE
    /// reading: a reading for each screen in order (one that could not be made is <see cref="A350ScreenReading.Failed"/>), a
    /// capture (or null) for each gauge in order; null for all while the reader cannot read.</param>
    /// <param name="now">The time a draw arrives and is read (tests replace it).</param>
    /// <param name="speakNow">Says a flag that should interrupt: every flag spoken with red in it goes here, every other line to
    /// <paramref name="speak"/> (plan 28, D11; an FMA change is no flag and is queued whatever its color). Null:
    /// everything is queued through <paramref name="speak"/>.</param>
    public A350PfdMonitor(Func<A350Screen[], (string Gauge, int Index)[], Task<A350TickRead?>> read, Func<string, bool> muted, Action<string> speak,
        Func<DateTime>? now = null, Action<string>? speakNow = null)
    {
        _read = read;
        _muted = muted;
        _speak = speak;
        _speakNow = speakNow;
        _now = now ?? (() => DateTime.UtcNow);
    }

    /// <summary>The E/WD's reader (<see cref="A350EcamMonitor.Observe"/>): when set, each tick hands over the engine and warning
    /// display and the system display it read, first, so the E/WD monitor makes no reading of its own (review 2026-10-29: one of
    /// its own every cycle cost about 650 ms). A screen that could not be read this tick is null. Called on the
    /// monitor's pool thread, behind a guard of its own.</summary>
    // MainForm (MainForm.AircraftSwitch.cs) sets it to the E/WD monitor's Observe of the two readings paired (A350Ewd.Pair): each
    // screen is read from the unit that hosts it, no 1.2.8 composed gauge (plan v2-05 Task 9).
    public Action<A350ScreenReading?, A350ScreenReading?>? EcamDrawn { get; set; }

    /// <summary>The aircraft definition's reader of the PFD and ND the call-outs follow (IniBuildsA350Definition.Hooks.cs), so the ND
    /// can be read in the background in a file of its own and this one needs no edit: each tick's PFD reading (dark ones too), once,
    /// the ND's beside it (null when it could not be read), the time of the tick, and whether the flight was just loaded, so the
    /// call-outs are still settling (<see cref="Rebaseline"/>). The screens are the captain's while the captain's PFD is shown on a
    /// unit, else the first officer's, read with this tick's (<see cref="A350MonitorSource.Pick"/>); a tick with neither shown hands
    /// nothing on. Handed on after the FMA read, which starts that settling, and behind a guard of its own (a tick whose PFD could
    /// not be read hands nothing on; one that throws costs that read only). Called on the monitor's pool thread.</summary>
    // Plan v2-01 Task 9 wires it in MainForm; since plan v2-04 Task 5 the definition's ND reader takes the ND's own capture.
    public Action<A350ScreenReading, A350ScreenReading?, DateTime, bool>? SourceDrawn { get; set; }

    /// <summary>The PFD screen the call-outs follow as of the last tick that could tell (<see cref="A350MonitorSource.Pick"/>): the
    /// captain's, the first officer's, or null when neither is shown (or none was read yet). The Output read-outs read this side.</summary>
    public A350Screen? Source => _sourceCode < 0 ? null : (A350Screen)_sourceCode;

    /// <summary>A screen's latest reading that could be made, or null when there is none younger than <see cref="MaxAge"/>.</summary>
    public A350ScreenReading? Latest(A350Screen screen)
    {
        var now = _now();
        _askedScreenAt[screen] = now;   // a screen read is read every tick while it is asked for
        return _latestScreen.TryGetValue(screen, out var kept) && now - kept.At <= MaxAge ? kept.Reading : null;
    }

    /// <summary>A gauge's latest draw that did not fail, or null when there is none younger than <see cref="MaxAge"/>.</summary>
    public A350DrawCapture? Latest(string gauge, int index)
    {
        var now = _now();
        _askedAt[(gauge, index)] = now;   // a quiet display read is drawn every tick while it is read
        return _latest.TryGetValue((gauge, index), out var kept) && now - kept.At <= MaxAge ? kept.Capture : null;
    }

    /// <summary>How long after a key's press a display's draw is taken to show it, counted to the moment the reading shows (its tick's start,
    /// review 2026-11-17: a tick draws four or five displays after it): the press lands in a frame or two; A350ShownCapture's 600 ms.</summary>
    public static readonly TimeSpan PressSettle = TimeSpan.FromMilliseconds(600);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), DateTime> _pressedAt = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<A350Screen, DateTime> _pressedScreenAt = new();

    /// <summary>How long after a press its display is drawn every tick while no draw since is in (a display that cannot be drawn, dark
    /// or failing, is not asked for every tick for ever).</summary>
    public static readonly TimeSpan PressForceFor = TimeSpan.FromSeconds(10);

    /// <summary>A key that changes a display was pressed: until a draw kept <see cref="PressSettle"/> after it, <see cref="LatestSincePress(string, int)"/>
    /// has none (review 2026-11-17: the ISIS's STD, read only from its draw).</summary>
    public void Pressed(string gauge, int index) => _pressedAt[(gauge, index)] = _now();

    /// <summary>A key that changes a screen was pressed: until a reading kept <see cref="PressSettle"/> after it,
    /// <see cref="LatestSincePress(A350Screen)"/> has none.</summary>
    public void Pressed(A350Screen screen) => _pressedScreenAt[screen] = _now();

    /// <summary>The display's latest draw (<see cref="Latest(string, int)"/>) when its reading was taken at least <see cref="PressSettle"/> after the
    /// last <see cref="Pressed(string, int)"/>, else null.</summary>
    public A350DrawCapture? LatestSincePress(string gauge, int index)
    {
        var now = _now();
        _askedAt[(gauge, index)] = now;
        if (!_latest.TryGetValue((gauge, index), out var kept) || now - kept.At > MaxAge) return null;
        return _pressedAt.TryGetValue((gauge, index), out var pressed) && kept.Taken < pressed + PressSettle ? null : kept.Capture;
    }

    /// <summary>The screen's latest reading (<see cref="Latest(A350Screen)"/>) when it was taken at least <see cref="PressSettle"/> after
    /// the last <see cref="Pressed(A350Screen)"/>, else null.</summary>
    public A350ScreenReading? LatestSincePress(A350Screen screen)
    {
        var now = _now();
        _askedScreenAt[screen] = now;
        if (!_latestScreen.TryGetValue(screen, out var kept) || now - kept.At > MaxAge) return null;
        return _pressedScreenAt.TryGetValue(screen, out var pressed) && kept.Taken < pressed + PressSettle ? null : kept.Reading;
    }

    /// <summary>One tick: the captain's side screens (<see cref="CaptainsSide"/>), those of the others asked for or pressed and at
    /// most one of <see cref="QuietScreens"/>, together with one of <see cref="Others"/>, the pressed gauges and at most one of
    /// <see cref="Quiet"/>, in ONE read (live 2026-10-28: a reading can take 650 ms, and a tick asking display by display made three
    /// or four; two a tick put the next tick's E/WD read a reading later); the
    /// screens' readers run and the tick's speech is flushed (<see cref="TickEnded"/>), and the gauges, which speak nothing, are kept
    /// after.</summary>
    public async Task TickAsync()
    {
        var due = _now();
        var screens = new List<A350Screen>(CaptainsSide);
        // The captain's PFD was last shown nowhere: the first officer's PFD and ND are read in this tick's one read too, so the
        // call-outs can follow them (no second reading).
        if (_captainNotShown)
        {
            screens.Add(A350Screen.FirstOfficerPfd);
            screens.Add(A350Screen.FirstOfficerNd);
        }
        // A screen a press waits on is read every tick until a reading taken since (review 2026-11-17, 3), for PressForceFor at
        // most; one asked for is read every tick for WantedFor, so a window or status display reading it finds it fresh.
        foreach (var screen in Enum.GetValues<A350Screen>())
        {
            if (screens.Contains(screen)) continue;
            bool pressWaits = _pressedScreenAt.TryGetValue(screen, out var pressed) && due - pressed < PressForceFor
                && !(_latestScreen.TryGetValue(screen, out var since) && since.Taken >= pressed + PressSettle);
            bool wanted = _askedScreenAt.TryGetValue(screen, out var asked) && due - asked < WantedFor;
            if (pressWaits || wanted) screens.Add(screen);
        }
        for (int n = 0; n < QuietScreens.Count; n++)
        {
            var q = QuietScreens[_quietScreen++ % QuietScreens.Count];
            if (screens.Contains(q)) continue;
            if (!_triedScreenAt.TryGetValue(q, out var tried) || due - tried >= QuietEvery)
            {
                screens.Add(q);
                break;
            }
        }
        var (gauges, quiet) = ChooseGauges(due);
        if (await _read(screens.ToArray(), gauges.ToArray()).ConfigureAwait(false) is not { } tick) return;
        // Marked read only when the reader could read: a tick while it prepares, or while a flight loads, reads nothing (final
        // review 2026-10-30: the quiet displays then waited 15 s for a first draw).
        foreach (var screen in screens)
            if (!CaptainsSide.Contains(screen)) _triedScreenAt[screen] = due;
        if (quiet is { } drawn) _triedAt[drawn] = due;
        var at = _now();
        var readings = tick.Screens ?? Array.Empty<A350ScreenReading>();
        var read = new Dictionary<A350Screen, A350ScreenReading>();
        for (int n = 0; n < screens.Count && n < readings.Count; n++)
            if (!readings[n].Failed)
            {
                read[screens[n]] = readings[n];
                _latestScreen[screens[n]] = (readings[n], at, due);
            }
        A350ScreenReading? Got(A350Screen screen) => read.TryGetValue(screen, out var reading) ? reading : null;
        // Each reader reads its own screens, the E/WD's first (its warnings matter most), and one that throws costs that read
        // only (final review 2026-10-29: a message-line read that threw ended the tick before the E/WD had its screens).
        if (EcamDrawn is { } ecam)
        {
            var ewd = Got(A350Screen.EngineWarning);
            var sd = Got(A350Screen.SystemDisplay);
            Read("E/WD", () => ecam(ewd, sd));
        }
        if (Got(A350Screen.CaptainPfd) is { } captainPfd)
        {
            _captainNotShown = captainPfd.Shown == null;
            // A flight just loaded starts its settling and forgets the source before anything is read from it.
            StartSettling(at);
            // The captain's PFD, else the first officer's (read with this tick's screens): none when neither is shown. A reading
            // that could not be made is never in the read (Got is null for it): a captain's that failed skips the tick altogether, and
            // a first officer's that failed or was not asked for leaves the source undecided, never "none".
            var foPfd = Got(A350Screen.FirstOfficerPfd);
            bool decided = captainPfd.Shown != null || foPfd != null;
            // The source sentence first, once a change has settled (through its own row, silent while a load settles), so it is
            // spoken before any call-out from the new side; the call-outs below are observed from the SETTLED source only.
            if (decided) Read("source", () => ObserveSource(A350MonitorSource.Pick(captainPfd, foPfd), at));
            var settled = _sourceFilter.Settled;
            _sourceCode = settled is { } side ? (int)side : -1;
            // The settled first officer's PFD and ND, else the captain's (also with none shown or a change pending: its dark reading
            // is handed on as it always was, so the ND's reader knows its screen went dark). A settled first officer's PFD that was
            // not read this tick is no reading: nothing is observed.
            A350ScreenReading? pfd, nd;
            if (settled == A350Screen.FirstOfficerPfd) (pfd, nd) = (foPfd, Got(A350Screen.FirstOfficerNd));
            else (pfd, nd) = (captainPfd, Got(A350Screen.CaptainNd));
            if (pfd != null)
            {
                Read("FMA", () => ObserveFma(pfd, at));
                // The definition's ND reader is handed the same reading once the FMA read has seen it. Not once disposed: like the
                // readers that speak here, it says nothing after.
                if (SourceDrawn is { } handOn && !_disposed) Read("ND", () => handOn(pfd, nd, at, Settling(at)));
            }
        }
        // A dark MFD of either kind shows no message line: it feeds the message reader nothing.
        if (Got(A350Screen.CaptainMfd) is { Dark: false, Shown.Capture: { Ok: true } mfd })
            Read("FMS message", () => ObserveMessages(mfd, at));
        // What the tick's readers said is spoken now, the interrupting line first (A350TickSpeech): every reader has run, each
        // behind its own guard, so this is reached also when one threw. Not once disposed (final review M9): a tick that
        // straddled an aircraft switch would speak its first half after it.
        if (TickEnded is { } ended && !_disposed) Read("tick end", ended);
        // The gauges of the same reading are kept after the speech: a gauge's draw speaks nothing.
        for (int n = 0; n < gauges.Count && n < tick.Gauges.Count; n++)
            if (tick.Gauges[n] is { Ok: true } cap) _latest[gauges[n]] = (cap, at, due);
    }

    /// <summary>The tick's gauges: one of <see cref="Others"/>, those a press waits on, and at most one of <see cref="Quiet"/> (the
    /// one chosen, or null), asked for with the tick's screens so they come in one reading.</summary>
    private (List<(string Gauge, int Index)> Gauges, (string Gauge, int Index)? Quiet) ChooseGauges(DateTime due)
    {
        var gauges = new List<(string Gauge, int Index)> { Others[_other++ % Others.Count] };
        // A display a press waits on is drawn every tick until a draw taken since (review 2026-11-17, 3: the SFD comes round every
        // other tick, so an entry waiting for it waited up to two of them), for PressForceFor at most.
        foreach (var (pressedKey, pressed) in _pressedAt)
            if (due - pressed < PressForceFor && !gauges.Contains(pressedKey)
                && !(_latest.TryGetValue(pressedKey, out var since) && since.Taken >= pressed + PressSettle))
                gauges.Add(pressedKey);
        (string Gauge, int Index)? quiet = null;
        for (int n = 0; n < Quiet.Count; n++)
        {
            var q = Quiet[_quiet++ % Quiet.Count];
            bool read = _askedAt.TryGetValue(q, out var asked) && due - asked < WantedFor;
            if (read || !_triedAt.TryGetValue(q, out var tried) || due - tried >= QuietEvery)
            {
                quiet = q;
                if (!gauges.Contains(q)) gauges.Add(q);
                break;
            }
        }
        return (gauges, quiet);
    }

    /// <summary>Called at the end of every tick that read, after the E/WD, FMA, flag, ND and FMS message reads (plan 28, R6:
    /// MainForm flushes the tick's speech here). Called on the monitor's pool thread.</summary>
    public Action? TickEnded { get; set; }

    /// <summary>Runs one reader on its reading. A reading it cannot read (a torn one can still draw and
    /// be no page) is logged once, until that reader reads again.</summary>
    private void Read(string reader, Action read)
    {
        try
        {
            read();
            _failing.Remove(reader);
        }
        catch (Exception ex)
        {
            if (_failing.Add(reader)) Log.Warn("A350Display", $"display monitor: the {reader} reader: {ex.Message}");
        }
    }

    /// <summary>Whether the call-outs are still settling after a flight load at <paramref name="at"/>: the window the FMA read
    /// opens (<see cref="StartSettling"/>), which the reading loop alone sets.</summary>
    private bool Settling(DateTime at) => _settleUntil is { } until && at < until;

    /// <summary>A flight was loaded (<see cref="Rebaseline"/>): the call-outs' state is reset, the source forgotten, and the settling
    /// window opened, on the first captain's PFD reading of the new flight, before any of it is observed.</summary>
    private void StartSettling(DateTime at)
    {
        if (!_rebaseline) return;
        _rebaseline = false;
        _fma.Reset();
        _flags.Reset();
        _sourceFilter.Reset();
        _settleUntil = at + A350EcamMonitor.SettleAfterLoad;
    }

    /// <summary>The source of this tick: a change that has settled is said, unless muted or settling after a load.</summary>
    private void ObserveSource(A350Screen? source, DateTime at)
    {
        if (_sourceFilter.Feed(source) is not { } line || _disposed) return;
        if (Settling(at)) A350SpeechLog.Quiet("Display source", "settling after a load", line);
        else if (_muted(A350MonitorSource.RowKey)) A350SpeechLog.Quiet("Display source", "muted", line);
        else _speak(line);
    }

    /// <summary>The PFD read (the source's): each FMA column's change is said, unless muted or settling after a load. A dark PFD shows
    /// nothing to follow (but a load's settling still starts with it). The PFD's own capture is read as it is: its texts are in
    /// the display's own coordinates, on either side and whichever unit and half it is on.</summary>
    private void ObserveFma(A350ScreenReading reading, DateTime at)
    {
        // A dark PFD (no capture, or a capture that drew nothing) feeds nothing: the last state is kept, and nothing is "clear"
        // because a screen went dark.
        if (reading.Dark || reading.Shown?.Capture is not { Ok: true } cpt) return;
        bool settling = Settling(at);
        var pfd = A350Pfd.ReadParts(cpt);
        foreach (var (key, line) in _fma.Observe(pfd.Lines))
        {
            if (_disposed) return;
            if (settling) A350SpeechLog.Quiet("FMA", "settling after a load", line);
            else if (_muted(key)) A350SpeechLog.Quiet("FMA", "muted", line);
            else _speak(line);
        }
        // Every red flag goes to speakNow: which one interrupts is the tick's (A350TickSpeech, final review M5) and the gate's.
        foreach (var line in _flags.Observe(pfd.Rest))
        {
            if (_disposed) return;
            if (settling) A350SpeechLog.Quiet("PFD flag", "settling after a load", line);
            else if (A350PfdFlagAnnouncer.IsMuted(line, _muted)) A350SpeechLog.Quiet("PFD flag", "muted", line);
            else if (_speakNow != null && A350InterruptGate.HoldsRed(line)) _speakNow(line);
            else _speak(line);
        }
    }

    // ---- plan 07: the message line read from the draw's screen (one change, marked). ----
    /// <summary>The captain's MFD read: its own capture, as <see cref="ObserveMessages(MfdScreen, DateTime)"/> reads a screen.</summary>
    private void ObserveMessages(A350DrawCapture mfd, DateTime at) => ObserveMessages(A350MfdShapes.ToScreen(mfd), at);

    /// <summary>The captain's MFD screen (its own capture's, through <see cref="A350MfdShapes.ToScreen"/>): a message the FMS just
    /// posted is said, unless muted, settling after a load, or an open MFD window says it. Two reads must agree before a
    /// message is said (<see cref="A350FmsMessageAnnouncer"/>).</summary>
    internal void ObserveMessages(MfdScreen screen, DateTime at)
    {
        var lines = A350MfdPage.Read(screen);
        // ---- end of plan 07's change ----
        string? message, notice;
        bool windowOpen;
        lock (_messageGate)
        {
            if (_rebaselineMessages)
            {
                _rebaselineMessages = false;
                _messages.Reset();
                _notices.Reset();
            }
            if (MfdDark?.Invoke() == true)
                return;
            message = _messages.Observe(lines);
            notice = _notices.Observe(lines);
            windowOpen = MfdWindowOpen?.Invoke() == true;
        }
        bool settling = Settling(at);
        if (notice != null && !_disposed)
        {
            if (settling) A350SpeechLog.Quiet("FMS notice", "settling after a load", notice);
            else if (_muted(A350FmsMessageAnnouncer.MuteKey)) A350SpeechLog.Quiet("FMS notice", "muted", notice);
            else _speak(notice);
        }
        if (message == null || _disposed) return;
        if (settling) A350SpeechLog.Quiet("FMS message", "settling after a load", message);
        else if (windowOpen) A350SpeechLog.Quiet("FMS message", "the MFD window says it", message);
        else if (_muted(A350FmsMessageAnnouncer.MuteKey)) A350SpeechLog.Quiet("FMS message", "muted", message);
        else _speak(message);
    }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await TickAsync().ConfigureAwait(false); }
                catch (Exception ex) { Log.Warn("A350Display", "display monitor: " + ex.Message); }
                try { await Task.Delay(PeriodMs, ct).ConfigureAwait(false); } catch (TaskCanceledException) { }
            }
        }, ct);
    }

    /// <summary>Set by <see cref="Dispose"/>: a tick that ends after it (an aircraft switch mid-draw) says nothing (review
    /// 2026-10-29).</summary>
    private volatile bool _disposed;

    public void Dispose()
    {
        _disposed = true;
        _cts?.Cancel();
        _cts = null;
    }
}
