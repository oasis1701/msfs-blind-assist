namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The display reconfiguration call-out (plan v2-06 Task 2): a display that moved to another unit nobody asked for, and a unit that
/// failed or went off, said once. It compares successive readings of the six units (<see cref="A350DisplayService.UnitsRead"/>):
/// the baseline is the last AGREED reading, and a reading becomes the new agreed one only when two in a row are equal (each unit's
/// state and its two display types, and the OIS fact the service read them with), so a unit restarting or a display cycling says nothing; a sentence is said for the difference
/// between the two agreed readings. Silent on the first reading, for a change whose first sight was within
/// <see cref="OwnPressSilence"/> of a display key pressed through MSFSBA (its own echo, <see cref="A350DisplayKeyPress"/>), and when
/// more than <see cref="MostUnitsSpeaking"/> units changed state in one agreed reading (the aircraft powering up or down). Pure
/// apart from its remembered readings; the one lock covers the worker thread that feeds it and the UI thread that resets it.
/// </summary>
public sealed class A350UnitChangeCallout
{
    /// <summary>How long after a display key pressed through MSFSBA a change is its echo and silent, measured from when the change was
    /// first seen.</summary>
    public static readonly TimeSpan OwnPressSilence = TimeSpan.FromSeconds(5);

    /// <summary>The most units that may change state in one agreed reading and still be said: more is the aircraft powering up or down.</summary>
    public const int MostUnitsSpeaking = 3;

    /// <summary>One unit as the comparison sees it: its state and its two display types.</summary>
    private readonly record struct Seen(int State, int Left, int Right);

    private sealed class Reading
    {
        private readonly IReadOnlyList<A350UnitFacts> _facts;

        public Reading(IReadOnlyList<A350UnitFacts> facts)
        {
            _facts = facts.ToList();
            CenterLowerShowsOis = A350UnitsReading.CenterLowerShowsOisIn(facts);
            foreach (var f in facts)
                if (A350UnitTables.UnitOf(f.Type) is { } unit)
                    Units.TryAdd(unit, new Seen(f.State, f.LeftType, f.RightType));
        }

        public Dictionary<A350Unit, Seen> Units { get; } = new();

        /// <summary>The OIS fact the display service read the units with [A350-36]: part of what two readings agree on.</summary>
        public bool CenterLowerShowsOis { get; }

        public bool SameAs(Reading other) =>
            CenterLowerShowsOis == other.CenterLowerShowsOis
            && Units.Count == other.Units.Count && Units.All(u => other.Units.TryGetValue(u.Key, out var seen) && seen == u.Value);

        public A350UnitState StateOf(A350Unit unit) =>
            Units.TryGetValue(unit, out var seen) ? A350UnitTables.StateOf(seen.State) : A350UnitState.Unknown;

        /// <summary>The unit that shows a screen by the one place rule the display service places it by (<see cref="A350Placement"/>,
        /// with the OIS fact of this reading); the service then holds each half to its class.</summary>
        public A350Unit? UnitShowing(A350Screen screen) => A350Placement.Place(screen, _facts, CenterLowerShowsOis)?.Unit;
    }

    private readonly Func<DateTime?> _lastPress = () => null;
    private readonly Func<string, bool> _muted = _ => false;
    private readonly Action<string> _say = _ => { };
    private readonly object _gate = new();
    private Reading? _agreed, _pending;
    private DateTime _pendingSince;
    private readonly HashSet<A350Unit> _failed = new();   // units that failed and have not come back on yet
    private bool _rebaseline;
    private DateTime? _settleUntil;
    private DateTime? _chainUntil;   // the press window's renewed end: an agreed change inside the window renews it (see Observe)

    /// <summary>A call-out with nothing wired: <see cref="Observe"/> only (the tests', and the comparer on its own).</summary>
    public A350UnitChangeCallout() { }

    /// <summary>A wired call-out: <see cref="Feed"/> reads <paramref name="lastPress"/> (the display keys' latest press), asks
    /// <paramref name="muted"/> by the row's key, and queues each sentence through <paramref name="say"/> (never an interrupt, [A350-27]).</summary>
    public A350UnitChangeCallout(Func<DateTime?> lastPress, Func<string, bool> muted, Action<string> say)
    {
        _lastPress = lastPress;
        _muted = muted;
        _say = say;
    }

    /// <summary>Forget the readings: the next reading is a baseline again, and says nothing (the service started, the aircraft was switched).</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _agreed = _pending = null;
            _failed.Clear();
            _rebaseline = false;
            _settleUntil = _chainUntil = null;
        }
    }

    /// <summary>A flight was loaded: the readings are forgotten, and the new flight's units are followed silently for
    /// <see cref="A350EcamMonitor.SettleAfterLoad"/> from its first reading, as the other call-outs follow it.</summary>
    public void Rebaseline()
    {
        lock (_gate)
        {
            _agreed = _pending = null;
            _failed.Clear();
            _settleUntil = _chainUntil = null;
            _rebaseline = true;
        }
    }

    /// <summary>The sentences for the displays that moved and the units that went off or failed since the last agreed reading, at the
    /// reading <paramref name="at"/> (empty: nothing to say). Failed units first, then units that are off, then the displays that moved,
    /// each in the units' cockpit order. The baseline always moves on an agreed reading, whether or not anything is said.</summary>
    public IReadOnlyList<string> Observe(IReadOnlyList<A350UnitFacts> facts, DateTime at, Func<DateTime?> lastDisplayKeyPress) =>
        Observe(facts, at, lastDisplayKeyPress, out _);

    /// <summary>As <see cref="Observe(IReadOnlyList{A350UnitFacts}, DateTime, Func{DateTime?})"/>, with whether a flight load was still settling
    /// at the reading, decided under the same lock (a load resetting the call-out between the two cannot let a pre-load sentence through).
    /// The press window chains: a display key's press opens it for <see cref="OwnPressSilence"/>; an agreed change first seen inside it is
    /// the press's own and renews it to that agreement's time plus <see cref="OwnPressSilence"/>, and while a unit reads Starting it stays
    /// open (a unit's start is the echo of the press that started it). Inside it the displays' moves and a unit that went off are silent;
    /// a unit that failed is still said (no display key makes one fail). A unit starting on its own opens no window.</summary>
    private IReadOnlyList<string> Observe(IReadOnlyList<A350UnitFacts> facts, DateTime at, Func<DateTime?> lastDisplayKeyPress, out bool settling)
    {
        var now = new Reading(facts);
        lock (_gate)
        {
            settling = _settleUntil is { } until && at < until;
            if (_chainUntil is { } open && at < open && _agreed is { } held && Enum.GetValues<A350Unit>().Any(u => held.StateOf(u) == A350UnitState.Starting))
                _chainUntil = at + OwnPressSilence;
            if (_agreed is null)
            {
                _agreed = now;
                Recovered(now);
                _pending = null;
                if (_rebaseline)
                {
                    _rebaseline = false;
                    _settleUntil = at + A350EcamMonitor.SettleAfterLoad;
                }
                return Array.Empty<string>();
            }
            if (now.SameAs(_agreed))
            {
                _pending = null;
                return Array.Empty<string>();
            }
            if (_pending is null || !now.SameAs(_pending))
            {
                _pending = now;
                _pendingSince = at;
                return Array.Empty<string>();
            }
            var before = _agreed;
            _agreed = now;
            _pending = null;
            var windowEnd = _chainUntil;
            if (lastDisplayKeyPress() is { } press && (windowEnd is null || press + OwnPressSilence > windowEnd)) windowEnd = press + OwnPressSilence;
            bool echo = windowEnd is { } end && _pendingSince < end;
            if (echo) _chainUntil = at + OwnPressSilence;
            return Said(before, now, echo, Recovered(now));
        }
    }

    /// <summary>One reading of the units, said: the sentences <see cref="Observe"/> found, dropped (and logged as quiet) while the row is
    /// muted or a flight load settles. The baseline is kept current either way.</summary>
    public void Feed(IReadOnlyList<A350UnitFacts> facts, DateTime at)
    {
        var lines = Observe(facts, at, _lastPress, out bool settling);
        foreach (var line in lines)
        {
            if (settling) A350SpeechLog.Quiet("Display reconfiguration", "settling after a load", line);
            else if (_muted(A350MonitorSource.RowKey)) A350SpeechLog.Quiet("Display reconfiguration", "muted", line);
            else _say(line);
        }
    }

    /// <summary>The units that failed and are on again at <paramref name="now"/>, once each; and the units that read failed, remembered until then:
    /// a unit comes back through Off and Starting, after the crew switched it off for 5 s and on (the ECAM's "DU: OFF 5 S THEN ON").</summary>
    private List<A350Unit> Recovered(Reading now)
    {
        foreach (var unit in Enum.GetValues<A350Unit>())
            if (now.StateOf(unit) == A350UnitState.Failed) _failed.Add(unit);
        var back = _failed.Where(u => now.StateOf(u) == A350UnitState.On).Order().ToList();
        _failed.ExceptWith(back);
        return back;
    }

    private static IReadOnlyList<string> Said(Reading before, Reading now, bool pressEcho, IReadOnlyList<A350Unit> recovered)
    {
        var units = Enum.GetValues<A350Unit>();
        // A state the tables do not know, or a unit one reading lacks, is no change.
        var changed = units.Where(u =>
        {
            var was = before.StateOf(u);
            var became = now.StateOf(u);
            return was != A350UnitState.Unknown && became != A350UnitState.Unknown && was != became;
        }).ToList();
        // The answer to the ECAM's "DU RESET SUCCESSFUL?", which a sighted pilot sees: said after the pilot's own press too, and however many
        // come back at once (OTHH, 2026-12-25: five units failed on the stand and restarted, not a word when they lit up again).
        var again = recovered.Select(unit => $"{Capital(A350UnitTables.Name(unit))} screen working again.").ToList();
        if (changed.Count > MostUnitsSpeaking) return again;

        var lines = new List<string>();
        bool Lit(A350UnitState s) => s is A350UnitState.On or A350UnitState.Starting;
        // Inside a press's window a unit going off and the moves are its echo; a failure is the aircraft's own (no display key makes one).
        foreach (var (word, state) in new[] { ("failed", A350UnitState.Failed), ("off", A350UnitState.Off) })
        {
            if (pressEcho && state == A350UnitState.Off) continue;
            foreach (var unit in changed.Where(u => now.StateOf(u) == state && Lit(before.StateOf(u))))
                lines.Add($"{Capital(A350UnitTables.Name(unit))} screen {word}.");
        }
        lines.AddRange(again);
        if (pressEcho) return lines;

        // A display that was on a lit unit and is on another one now; a display on no lit unit before or after has no "now on" sentence.
        // Each in the new unit's cockpit order, its left half before its right; a display once.
        var said = new HashSet<A350Screen>();
        foreach (var unit in units)
        {
            if (now.StateOf(unit) != A350UnitState.On) continue;
            var seen = now.Units[unit];
            foreach (var type in new[] { seen.Left, seen.Right })
            {
                if (A350UnitTables.ScreenOfType(type) is not { } screen || DisplayName(screen) is not { } name) continue;
                if (now.UnitShowing(screen) != unit) continue;   // placed on another unit (its home first), or on none (an OIS covers this one)
                if (before.UnitShowing(screen) is not { } was || was == unit) continue;
                if (said.Add(screen)) lines.Add(NowOn(screen, unit)!);
            }
        }
        return lines;
    }

    /// <summary>The sentence for a display that moved to <paramref name="unit"/> ("Captain's MFD now on the captain's outer screen."); null
    /// for a display with no name here (<see cref="DisplayName"/>).</summary>
    internal static string? NowOn(A350Screen screen, A350Unit unit) =>
        DisplayName(screen) is { } name ? $"{name} now on the {A350UnitTables.Name(unit)} screen." : null;

    /// <summary>The unit the call-out places <paramref name="screen"/> on in one reading of the units.</summary>
    internal static A350Unit? UnitShowing(IReadOnlyList<A350UnitFacts> facts, A350Screen screen) => new Reading(facts).UnitShowing(screen);

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>What the pilot calls a display, as the plan words it. The OIS names are unused here: the OIS's place is not in the unit
    /// facts, and a later task measures it and adds its sentences (plan 07 Task 10); display types 10 and 11 (the outer MFD displays) stay
    /// unnamed (null, never said) until then.</summary>
    internal static string? DisplayName(A350Screen screen) => screen switch
    {
        A350Screen.CaptainPfd => "Captain's PFD",
        A350Screen.CaptainNd => "Captain's ND",
        A350Screen.FirstOfficerPfd => "First officer's PFD",
        A350Screen.FirstOfficerNd => "First officer's ND",
        A350Screen.EngineWarning => "Engine and warning display",
        A350Screen.SystemDisplay => "System display",
        A350Screen.CaptainMfd => "Captain's MFD",
        A350Screen.FirstOfficerMfd => "First officer's MFD",
        A350Screen.CaptainOis => "Captain's OIS",
        A350Screen.FirstOfficerOis => "First officer's OIS",
        _ => null,
    };
}

/// <summary>The cockpit keys that reconfigure or power the displays: a press of one through MSFSBA is what moves a display next, so the
/// call-out leaves that move to the pilot's own press. The six display power keys, and the keys of the two sides' display switching
/// panel: OIS ON CENTER, DISPLAY CYCLE and VIEW OFFSIDE. 2.0.0
/// has no control for the 1.2.8 PFD/ND or ND/MFD transfer: no key of them is listed.</summary>
public static class A350DisplayKeys
{
    public static readonly IReadOnlyList<string> Keys = A350UnitStates.PowerKeys.Keys.Concat(new[]
    {
        "A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT", "A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_RIGHT",
        "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT", "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_RIGHT",
        "A350_OIS_VIEW_OFFSIDE_LEFT", "A350_OIS_VIEW_OFFSIDE_RIGHT",
    }).ToList();

    private static readonly HashSet<string> Set = new(Keys, StringComparer.Ordinal);

    public static bool Contains(string key) => Set.Contains(key);
}

/// <summary>The time of the latest display key pressed through MSFSBA (<see cref="A350DisplayKeys"/>), as a thread-safe value: the
/// definition's write path notes it on the UI thread (a panel press, a hotkey and the First Officer all pass there), the call-out reads it
/// on the display service's worker thread.</summary>
public sealed class A350DisplayKeyPress
{
    private long _ticks;   // 0: none

    /// <summary>The time of the latest display key's press, or null when none was pressed.</summary>
    public DateTime? Last => Interlocked.Read(ref _ticks) is var ticks and not 0 ? new DateTime(ticks, DateTimeKind.Utc) : null;

    /// <summary>Notes a press of <paramref name="key"/> at <paramref name="at"/> (UTC) when it is a display key; whether it was one.</summary>
    public bool Note(string key, DateTime at)
    {
        if (!A350DisplayKeys.Contains(key)) return false;
        Interlocked.Exchange(ref _ticks, at.ToUniversalTime().Ticks);
        return true;
    }

    public void Reset() => Interlocked.Exchange(ref _ticks, 0);
}
