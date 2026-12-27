using System.Collections.Concurrent;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

public enum A350DisplayState { Idle, Preparing, Ready, Unavailable }

/// <summary>What one screen showed in one reading (<see cref="A350DisplayService.ReadAsync"/>):
/// <list type="bullet">
/// <item>an On unit hosts it (its home unit first, else the first in unit order): <see cref="Shown"/> set, <see cref="Dark"/>
/// when the display's own capture drew nothing, <see cref="Said"/> "On the center lower screen." away from its home unit;</item>
/// <item>no On unit hosts it and its home unit is Off or Failed: Shown null, Dark;</item>
/// <item>no On unit hosts it and its home unit is Starting: Shown null, Said the unit's own texts joined by a space;</item>
/// <item>no On unit hosts it and its home unit is On: Shown null, Said <see cref="NotShown"/>;</item>
/// <item>the units' facts unreadable, a unit or state number unknown, or the unit's draw failed: Shown null, Said
/// <see cref="Unreadable"/>.</item>
/// </list>
/// The OIS screens are never a unit's display: they answer from their home outer unit's state alone (On: Shown and Said null).
/// <see cref="State"/> is the state of the unit that shows it, else of its home unit.</summary>
public sealed record A350ScreenReading(A350Screen Screen, A350ShownDisplay? Shown, A350UnitState State, bool Dark, string? Said)
{
    public const string NotShown = "Not shown on any screen.";
    public const string Unreadable = "The A350's display units could not be read.";

    /// <summary>True for a reading that could not be made (<see cref="Unreadable"/>): a failed read of the screen, as the read
    /// health counts it. A dark, starting or unshown screen is a good read.</summary>
    public bool Failed => Said == Unreadable;
}

/// <summary>What one tick of the display monitor read at one moment (<see cref="A350DisplayService.ReadAsync(A350Screen[], (string Gauge, int Index)[])"/>):
/// the asked screens' readings, as <see cref="A350DisplayService.ReadAsync(A350Screen[])"/> gives them, and the asked gauges' draws,
/// in the order asked, as <see cref="A350DisplayService.DrawAsync"/> gives them (null in its place for a draw that failed).</summary>
public sealed record A350TickRead(IReadOnlyList<A350ScreenReading>? Screens, IReadOnlyList<A350DrawCapture?> Gauges);

/// <summary>
/// The A350 display reader for the rest of MSFSBA: one worker thread owns the display component
/// (<see cref="IA350DisplayEngine"/>, a closed component; a build without it says the displays are not available). Start prepares
/// in the background, which takes a while the first time per A350 version (spoken: "A350 displays getting ready", then "ready").
/// The six display units' screens are read by screen (<see cref="ReadAsync"/>): one fresh reading, the units' facts, and a draw of
/// only the units that show a screen asked for. A draw request (<see cref="DrawAsync"/>, the gauges that are no unit) takes one
/// fresh reading for all the gauges it names, and hands on the FMS's take-off speeds it holds (<see cref="TakeoffSpeedsRead"/>);
/// a reading that caught the aircraft mid-change is taken once more [A350-2]; the A350 is looked for again when it is no longer
/// there (a reload). When a display's draws keep failing the pilot is
/// told, and told again when they read (<see cref="A350ReadHealth"/>); when nothing can be drawn at all (no A350 found
/// in an A350 flight, no access to the sim, an error in the reader), told once why (<see cref="A350ReaderStatus"/>).
/// </summary>
public sealed class A350DisplayService : IDisposable
{
    private readonly BlockingCollection<Action> _work = new();
    private readonly Thread _thread;
    private IA350DisplayEngine? _engine;
    private Func<string, double?> _aVar = _ => null;
    private Func<string, string?> _calcString = _ => null;
    private readonly A350ReadHealth _health = new();
    private readonly A350ReaderStatus _status = new();
    private readonly A350ReaderStats _stats = new();
    private static readonly LogChannel Diagnostics = Log.Channel("a350_display");

    /// <summary>Whether a call-out's Ctrl+M row is unticked (the low memory warning's).</summary>
    public Func<string, bool> Muted { get; set; } = _ => false;

    /// <summary>Whether the sim runs a flight with the A350 loaded: why nothing can be read is said only then (the menu
    /// or another aircraft finds no A350, and that is no news). Asked on the worker thread.</summary>
    public Func<bool> A350Flight { get; set; } = () => true;

    /// <summary>Where the display component comes from (tests give their own); throws <see cref="A350EngineException"/> when there is
    /// none to use.</summary>
    internal Func<IA350DisplayEngine> CreateEngine { get; init; } = InstalledEngine;

    private static IA350DisplayEngine InstalledEngine() =>
        A350EngineLoader.Load(A350EngineLoader.DefaultFolder).Create(new A350EngineHost(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            () => MsfsPackagesLocator.TryGetInstalledPackagesPath("FS2024") is { } root ? MsfsPackageLayout.PackageFolders(root) : Array.Empty<string>(),
            line => Log.Info("A350Display", line), line => Log.Warn("A350Display", line)));

    /// <summary>MSFSBA's cached value of an L:var it streams, by name without "L:"; null when not streamed or not yet read.
    /// With <see cref="StreamedLVars"/>, what the component holds its readings against [A350-15].</summary>
    public Func<string, double?>? LVarCached { get; set; }

    private IReadOnlySet<string> _streamed = new HashSet<string>();

    /// <summary>The L:vars MSFSBA streams.</summary>
    public IReadOnlyCollection<string> StreamedLVars
    {
        get => (IReadOnlyCollection<string>)_streamed;
        set => _streamed = new HashSet<string>(value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The time the readings and the retries go by (tests replace it).</summary>
    internal Func<DateTime> Clock { get; init; } = () => DateTime.UtcNow;

    private bool _pauseWithheld;   // the pause was found to disagree: it is not read this session

    private volatile bool _disposed;

    /// <summary>A status sentence to speak (getting ready, ready, not available).</summary>
    public event Action<string>? Spoken;

    /// <summary>The FMS's take-off speeds in each reading a draw request takes (<see cref="A350TakeoffSpeeds"/>), raised on the
    /// worker thread; never when this A350 version does not say where they are (logged as it is prepared).</summary>
    public event Action<A350TakeoffSpeeds>? TakeoffSpeedsRead;

    /// <summary>The FMS's approach minimums in each reading a draw request takes (<see cref="A350Minimums"/>), the same way.</summary>
    public event Action<A350Minimums>? MinimumsRead;

    /// <summary>BTV's rollout in each reading a draw request takes (<see cref="A350BtvRollout"/>), the same way.</summary>
    public event Action<A350BtvRollout>? BtvRead;

    /// <summary>Whether the sim is paused and why in each reading a draw request takes (<see cref="A350SimPause"/>), the same way.</summary>
    public event Action<A350SimPause>? PauseRead;

    /// <summary>The six units' facts after every reading of the units (<see cref="ReadAsync"/>, <see cref="UnitsAsync"/>), with the
    /// time of the reading, also when it then fails to draw; raised on the worker thread. The list is an
    /// <see cref="A350UnitsReading"/>, carrying the OIS fact the service placed by (the call-out places by it too). A subscriber
    /// that throws is logged and costs the reading nothing. A subscriber must never wait on <see cref="ReadAsync"/>,
    /// <see cref="UnitsAsync"/> or <see cref="DrawAsync"/>: it runs on the service's one worker, which would then wait on itself.</summary>
    public event Action<IReadOnlyList<A350UnitFacts>, DateTime>? UnitsRead;

    /// <summary>Whether the center lower screen shows an OIS now (either side's OIS ON CENTER, its place variable at 3), asked on the
    /// worker thread once per reading of the units, and handed on with it (<see cref="A350UnitsReading"/>): while it does, the center
    /// lower unit hosts no display, whatever the unit itself answers [A350-36]. Default false (not covered: today's reading); the
    /// definition supplies it from the place variables it streams.</summary>
    public Func<bool> CenterLowerShowsOis { get; set; } = () => false;

    /// <summary>Where a number the unit tables do not know is said, once a session for each (tests replace it).</summary>
    internal Action<string> Warned { get; init; } = line => Log.Warn("A350Display", line);

    public A350DisplayState State { get; private set; } = A350DisplayState.Idle;

    /// <summary>Why the displays are not available after a start that failed (an A350 older than version 2, one that could not be read,
    /// not installed, no display component in this build), else null: kept through a retry (the state is
    /// <see cref="A350DisplayState.Preparing"/> a moment then), cleared once ready. The display windows, status displays and readout
    /// keys say it in place of "not available yet" (final review I1).</summary>
    public string? Reason { get; private set; }

    /// <summary>The A: vars the displays ask the sim for ("KOHLSMAN SETTING HG:1|inches of mercury").</summary>
    public Func<string, double?> AVarAnswer
    {
        set { _aVar = value; TryQueue(() => { if (_engine != null) _engine.AVarAnswer = value; }); }
    }

    /// <summary>The strings the displays ask through calculator code ("(A:NAV IDENT:2, String)").</summary>
    public Func<string, string?> CalcStringAnswer
    {
        set { _calcString = value; TryQueue(() => { if (_engine != null) _engine.CalcStringAnswer = value; }); }
    }

    public A350DisplayService()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "A350 displays" };
    }

    /// <summary>A service already prepared, on a component a test owns.</summary>
    internal A350DisplayService(IA350DisplayEngine prepared) : this()
    {
        _engine = prepared;
        State = A350DisplayState.Ready;
        _thread.Start();
    }

    private void Loop()
    {
        foreach (var job in _work.GetConsumingEnumerable())
        {
            try { job(); }
            catch (Exception ex) { Log.Error("A350Display", "worker: " + ex); }
        }
    }

    /// <summary>Starts preparing in the background; idempotent.</summary>
    public void Start()
    {
        if (_thread.IsAlive || _disposed) return;
        _thread.Start();
        State = A350DisplayState.Preparing;
        TryQueue(Prepare);
    }

    /// <summary>Queues a job for the worker; false once the service is disposed (the queue takes no more: a draw asked or an
    /// answer set as the aircraft is switched away is dropped, never thrown at its caller).</summary>
    private bool TryQueue(Action job)
    {
        try
        {
            _work.Add(job);
            return true;
        }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>How long after a start that failed the next draw asked tries again: the A350 was being replaced by an update, or
    /// was installed since (whole-branch review 2026-11-13: a failed start was final for the session).</summary>
    internal static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private long _failedAtTicks;        // when the last start failed (the worker writes, a draw's caller reads)
    private int _retryQueued;           // 1 while a retry waits in the queue: one at a time, whoever asks
    private string? _saidUnavailable;   // the reason last said, so a retry failing the same way says nothing (the worker's own)

    private void Prepare()
    {
        Interlocked.Exchange(ref _retryQueued, 0);
        try
        {
            _pauseWithheld = false;
            Log.Info("A350Display", $"MSFSBA's control map measured on A350 {A350ControlMap.Load().PackageVersion}");
            if (_engine == null)
            {
                _engine = CreateEngine();
                _engine.AVarAnswer = _aVar;
                _engine.CalcStringAnswer = _calcString;
            }
            bool built = _engine.Prepare(() => Say(A350DisplayStatus.GettingReady));
            // A refusal no longer holds once ready: the windows say it while it does, through a retry too (final review I1).
            Reason = null;
            State = A350DisplayState.Ready;
            // "Ready" after a preparation that took its time, and after a start that had failed and was said so.
            if (built || _saidUnavailable != null) Say(A350DisplayStatus.Ready);
            _saidUnavailable = null;
            Log.Info("A350Display", "ready");
        }
        catch (Exception ex)
        {
            // Any failure leaves the displays unavailable and says why (review 2026-10-29: one past the types caught here left
            // "Preparing" for good).
            Reason = ex is A350EngineException ? ex.Message : "an error in the display component, written to the log";
            Interlocked.Exchange(ref _failedAtTicks, Clock().Ticks);
            State = A350DisplayState.Unavailable;
            // Tried again later (RetryAfter): the same reason is said and logged once.
            if (Reason != _saidUnavailable)
            {
                Log.Warn("A350Display", "not available: " + (ex is A350EngineException { InnerException: null } ? ex.Message : ex.ToString()));
                Say(A350DisplayStatus.NotAvailable(Reason));
                _saidUnavailable = Reason;
            }
        }
    }

    /// <summary>Whether the A350 is there, looking for it again once it is not (a reload); after a
    /// look that found nothing, the next waits (<see cref="A350ReaderStatus.MayLocate"/>).</summary>
    private bool EnsureAttached()
    {
        if (_engine == null) return false;
        var now = DateTime.UtcNow;
        if (_engine.Attached)
        {
            if (!LookAgainForMissing()) return true;
        }
        else if (!_status.MayLocate(now)) return false;
        var failure = _engine.Attach();
        if (failure == null && _engine.AircraftChanged)
        {
            // An A350 update while MSFSBA stayed open (review 2026-10-29): what was prepared was for the old version. Prepared
            // again, and looked for again.
            Log.Info("A350Display", "the installed A350 changed: preparing it again");
            Reprepare();
            return false;
        }
        if (failure is { } why)
        {
            Log.Debug("A350Display", "A350 not found: " + why);
            Say(_status.Report(why, A350Flight(), now));
        }
        return failure == null;
    }

    // The component finds the A350's displays once, as it finds the A350, and keeps what there was. A flight load builds them one after
    // another: found a second too early (live 2026-12-26), one display unit of six was all it knew, and no screen read again until
    // MSFSBA was restarted. So while a unit or a gauge is missing in a flight, the A350 is looked for again (about 0.3 s a look).
    private static readonly TimeSpan FirstLookAgain = TimeSpan.FromSeconds(3), LastLookAgain = TimeSpan.FromSeconds(30);
    private static readonly int UnitCount = Enum.GetValues<A350Unit>().Length;

    /// <summary>The looks a gauge is given, over some three minutes: one still missing then is one this A350 is built without (the first
    /// officer's standby display is an option), and the looks for it would go on all flight. The display units are every A350's.</summary>
    internal const int GaugeLooks = 8;

    // The worker thread's own.
    private bool _unitMissing;
    private readonly Dictionary<(string Gauge, int Index), int> _gaugesMissing = new();   // with the looks that did not bring it
    private DateTime? _nextLook;     // null: the next request looks
    private TimeSpan _lookAgain = FirstLookAgain;

    /// <summary>Whether a request looks for the A350 once more although it is there: some of its displays are missing, in a flight, and the
    /// last look for them was long enough ago (each wait twice the one before, up to <see cref="LastLookAgain"/>). A gauge is looked for
    /// <see cref="GaugeLooks"/> times a flight.</summary>
    private bool LookAgainForMissing()
    {
        bool flight = !_unitMissing && _gaugesMissing.Count == 0 || A350Flight();
        if (!flight) _gaugesMissing.Clear();   // the next flight's A350 may have them
        var gauges = _gaugesMissing.Where(g => g.Value < GaugeLooks).Select(g => g.Key).ToList();
        if (!flight || !_unitMissing && gauges.Count == 0)
        {
            _nextLook = null;
            _lookAgain = FirstLookAgain;
            return false;
        }
        var now = Clock();
        if (now < _nextLook) return false;
        Log.Info("A350Display", "some displays are missing (" + (_unitMissing ? "display units" : string.Join(", ", gauges.Select(g => $"{g.Gauge}#{g.Index}")))
            + "): looking for the A350 again");
        foreach (var gauge in gauges) _gaugesMissing[gauge]++;
        _nextLook = now + _lookAgain;
        _lookAgain = _lookAgain * 2 < LastLookAgain ? _lookAgain * 2 : LastLookAgain;
        return true;
    }

    /// <summary>Speaks a status sentence, never once the service is disposed: a preparation or a draw queued before it ends
    /// after the pilot switched aircraft, and its "ready" would be said over the next aircraft (review 2026-10-29).</summary>
    private void Say(string? line)
    {
        if (line == null || _disposed) return;
        Log.Info("A350Display", "said: " + line);
        Spoken?.Invoke(line);
    }

    /// <summary>Prepares for the installed A350 again (on the worker thread).</summary>
    private void Reprepare()
    {
        State = A350DisplayState.Preparing;
        Prepare();
    }

    private readonly HashSet<string> _failuresLogged = new();   // the worker thread's own

    /// <summary>Asks the component one question of a fresh reading, on the worker thread; the default (null) while the service is not
    /// ready, with no A350 in the sim, and when it throws.</summary>
    private Task<T?> AskAsync<T>(string what, Func<IA350DisplayEngine, T?> ask)
    {
        var tcs = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed || State != A350DisplayState.Ready) { tcs.SetResult(default); return tcs.Task; }
        bool queued = TryQueue(() =>
        {
            try
            {
                if (State != A350DisplayState.Ready || !EnsureAttached()) { tcs.SetResult(default); return; }
                _engine!.Take();
                tcs.SetResult(ask(_engine));
            }
            catch (Exception ex)
            {
                Log.Warn("A350Display", what + " not read: " + ex.Message);
                tcs.TrySetResult(default);
            }
        });
        if (!queued) tcs.TrySetResult(default);
        return tcs.Task;
    }

    /// <summary>Whether a side's MFD takes the mouse, from one fresh reading (<see cref="IA350DisplayEngine.MfdMouseOn"/>): false
    /// while a text box of the side has the focus [A350-18]. Null, never "off", while the service is not ready, with no A350 in the
    /// sim, or when this version does not say where the switch is.</summary>
    public Task<bool?> MfdMouseOnAsync(int side) => AskAsync<bool?>("MFD mouse switch", engine => engine.MfdMouseOn(side));

    /// <summary>The landing runway's exits as the aircraft has them, from one fresh reading (<see cref="IA350DisplayEngine.LandingExits"/>)
    /// [A350-23]. Null while the service is not ready, with no A350 in the sim, while BTV has no runway or no loaded airport map
    /// holds a line on it, or when this version does not say where they are.</summary>
    public Task<A350LandingExits?> LandingExitsAsync() => AskAsync("airport map exit lines", engine => engine.LandingExits());

    /// <summary>The runways of the flight plan's arrival airport as the aircraft has them, from one fresh reading
    /// (<see cref="IA350DisplayEngine.ArrivalRunways"/>): the ND window's Landing runway box. Null while the service is not ready,
    /// with no A350 in the sim, while the flight plan has no arrival airport or the aircraft has not loaded its map, or when this
    /// version does not say where they are.</summary>
    public Task<A350ArrivalRunways?> ArrivalRunwaysAsync() => AskAsync("airport map runways", engine => engine.ArrivalRunways());

    /// <summary>The 1.2.8 gauges whose displays are now the display units' screens: read them with <see cref="ReadAsync"/>.</summary>
    internal static readonly IReadOnlySet<string> UnitGauges = new HashSet<string>(StringComparer.Ordinal) { "EFIS", "CTR", "MFD" };

    /// <summary>A start that failed is tried again by the first read asked once RetryAfter has passed: that read answers null.</summary>
    private void RetryStartIfDue()
    {
        if (!_disposed && State == A350DisplayState.Unavailable
            && Clock().Ticks - Interlocked.Read(ref _failedAtTicks) >= RetryAfter.Ticks
            && Interlocked.CompareExchange(ref _retryQueued, 1, 0) == 0)
        {
            State = A350DisplayState.Preparing;
            if (!TryQueue(Reprepare)) Interlocked.Exchange(ref _retryQueued, 0);
        }
    }

    /// <summary>Draws the named gauges from one fresh reading; null while not ready or with no A350 in the sim. The gauges are those
    /// that are no display unit ("FCU", "HUD", "ISIS", "RMP", "BAT", "SFD", "SND"): "EFIS", "CTR" and
    /// "MFD" throw <see cref="ArgumentException"/>, their screens are read with <see cref="ReadAsync"/>.</summary>
    public Task<IReadOnlyList<A350DrawCapture>?> DrawAsync(params (string Gauge, int Index)[] gauges)
    {
        foreach (var (gauge, _) in gauges)
            if (UnitGauges.Contains(gauge))
                throw new ArgumentException($"{gauge} is no gauge of the A350 2.0.0: read its screens with ReadAsync", nameof(gauges));
        var tcs = new TaskCompletionSource<IReadOnlyList<A350DrawCapture>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        RetryStartIfDue();
        if (_disposed || State != A350DisplayState.Ready && State != A350DisplayState.Preparing) { tcs.SetResult(null); return tcs.Task; }
        bool queued = TryQueue(() =>
        {
            var started = Clock();
            try
            {
                if (State != A350DisplayState.Ready || !EnsureAttached()) { tcs.SetResult(null); return; }
                var engine = _engine!;
                Take(engine, retry: false);
                RaiseReads(engine);
                var caps = new List<A350DrawCapture>(gauges.Length);
                bool retried = false;
                foreach (var (g, i) in gauges)
                {
                    var cap = engine.Draw(g, i);
                    bool retry = cap.Torn && !retried;
                    NoteDraw(g, i, cap, retry);
                    if (retry)
                    {
                        retried = true;
                        Take(engine, retry: true);
                        cap = engine.Draw(g, i);
                        NoteDraw(g, i, cap, retrying: false);
                        if (cap.Ok) _stats.RetryDrew();
                    }
                    caps.Add(cap);
                }
                if (!retried) CheckFacts(engine);   // what the draws asked is this reading's; a retry took another
                var ended = Clock();
                Say(_status.Report(null, true, ended));
                ReportGaugeHealth(gauges, caps.Select(c => c.Ok).ToList(), started, ended);
                _failuresLogged.Clear();   // read again: a failure that comes back later is logged again
                ReportStats(engine, DateTime.UtcNow);
                tcs.SetResult(caps);
            }
            catch (Exception ex)
            {
                // Each distinct failure once, with its trace: the monitor asks twice a second (cleanup review 2026-10-30).
                if (_failuresLogged.Add(ex.GetType().Name + ": " + ex.Message)) Log.Warn("A350Display", "draw: " + ex);
                try { Say(_status.Report(A350ReaderFailure.Error, A350Flight(), DateTime.UtcNow)); }
                catch (Exception) { /* the status is best-effort; the request still answers */ }
                tcs.SetResult(null);
            }
        });
        if (!queued) tcs.TrySetResult(null);   // disposed meanwhile
        return tcs.Task;
    }

    /// <summary>What a fresh reading tells besides its displays, said to whoever listens: the FMS's take-off speeds, the approach
    /// minimums, BTV's rollout and the sim's pause.</summary>
    private void RaiseReads(IA350DisplayEngine engine)
    {
        if (TakeoffSpeedsRead is { } speedsRead && engine.TakeoffSpeeds is { } speeds) speedsRead(speeds);
        if (MinimumsRead is { } minimumsRead && engine.Minimums is { } minimums) minimumsRead(minimums);
        if (BtvRead is { } btvRead && engine.BtvRollout is { } btv) btvRead(btv);
        if (!_pauseWithheld && PauseRead is { } pauseRead && engine.Pause is { } pause) pauseRead(pause);
    }

    /// <summary>The reader's statistics line once a minute, with the machine's memory. For the log only: nothing is said of it.</summary>
    private void ReportStats(IA350DisplayEngine engine, DateTime ended)
    {
        if (!_stats.IsDue(ended)) return;
        var machine = A350MachineMemory.Read();
        Diagnostics.Info(_stats.Due(ended, machine, engine.MinuteWords())!);
    }

    private const string UnitClass = "DU_A350";
    private const int BlankType = 9;   // BLANK: no screen

    private readonly HashSet<string> _unknownWarned = new();   // the worker thread's own: each unknown number once a session

    /// <summary>What each asked screen shows, from one fresh reading: the six units' facts, then a draw of only the units that show
    /// an asked screen (and of a Starting home unit, for its own texts). A reading that caught the aircraft mid-change is taken again
    /// and the whole request read from the new one, once [A350-2]. Null while not ready or with no A350 in the sim.</summary>
    public Task<IReadOnlyList<A350ScreenReading>?> ReadAsync(params A350Screen[] screens) =>
        OnWorker("screens", engine =>
        {
            var started = Clock();
            var readings = ReadScreens(engine, screens);
            ReportScreenHealth(readings, started, Clock());
            return readings;
        });

    /// <summary>Each screen's read is reported to the read health as a gauge's draw is: one that could not be read counts as failed,
    /// a dark, starting or unshown one as read, and a screen unreadable for long enough is said once (all screens of one read
    /// failing together: one sentence).</summary>
    private void ReportScreenHealth(IReadOnlyList<A350ScreenReading> readings, DateTime started, DateTime ended)
    {
        if (!HealthCounts()) return;
        foreach (var said in _health.ReportScreens(readings.Select(r => (r.Screen, !r.Failed)).ToList(), started, ended)) Say(said);
    }

    /// <summary>Each gauge's draw, with whether it was read, reported to the read health.</summary>
    private void ReportGaugeHealth((string Gauge, int Index)[] gauges, IReadOnlyList<bool> ok, DateTime started, DateTime ended)
    {
        if (!HealthCounts()) return;
        for (int n = 0; n < gauges.Length; n++)
            if (_health.Report(gauges[n].Gauge, gauges[n].Index, ok[n], started, ended) is { } said) Say(said);
    }

    /// <summary>Whether a display that cannot be read is news: only in a flight of the A350. While one is left for the menu its
    /// displays go away one after the other, some of them ten seconds before the A350 itself.</summary>
    private bool HealthCounts()
    {
        if (A350Flight()) return true;
        _health.Forget();
        return false;
    }

    /// <summary>What the display monitor reads in a tick, from ONE fresh reading: the asked screens as <see cref="ReadAsync(A350Screen[])"/>
    /// reads them, and the asked gauges as <see cref="DrawAsync"/> draws them, from the reading the screens' final answer used (one
    /// taken again for the screens was taken again for the gauges too: two at most, normally one). A gauge whose draw failed is
    /// null in its place (a torn one is tried once more on a fresh reading only when the screens took the one). "EFIS", "CTR" and "MFD" throw
    /// <see cref="ArgumentException"/> as in <see cref="DrawAsync"/>. Null while not ready or with no A350 in the sim.</summary>
    public Task<A350TickRead?> ReadAsync(A350Screen[] screens, (string Gauge, int Index)[] gauges)
    {
        foreach (var (gauge, _) in gauges)
            if (UnitGauges.Contains(gauge))
                throw new ArgumentException($"{gauge} is no gauge of the A350 2.0.0: read its screens with ReadAsync", nameof(gauges));
        return OnWorker("tick", engine =>
        {
            var started = Clock();
            _taken = 0;
            var readings = ReadScreens(engine, screens);
            RaiseReads(engine);
            var caps = new List<A350DrawCapture?>(gauges.Length);
            var ok = new List<bool>(gauges.Length);
            bool retried = false;
            foreach (var (g, i) in gauges)
            {
                var cap = engine.Draw(g, i);
                bool retry = cap.Torn && !retried && _taken == 1;
                NoteDraw(g, i, cap, retry);
                if (retry)
                {
                    retried = true;
                    Take(engine, retry: true);
                    cap = engine.Draw(g, i);
                    NoteDraw(g, i, cap, retrying: false);
                    if (cap.Ok) _stats.RetryDrew();
                }
                caps.Add(cap.Ok ? cap : null);
                ok.Add(cap.Ok);
            }
            if (_taken == 1 && !retried) CheckFacts(engine);   // what the draws asked is this reading's
            var ended = Clock();
            ReportScreenHealth(readings, started, ended);
            ReportGaugeHealth(gauges, ok, started, ended);
            ReportStats(engine, DateTime.UtcNow);
            return new A350TickRead(readings, caps);
        });
    }

    /// <summary>The six units' facts from one fresh reading, in the component's own order (never the unit's: that is
    /// <see cref="A350UnitFacts.Type"/>), a torn one taken again once. Null while not ready, with no A350 in the sim, or
    /// when both were torn. The list is an <see cref="A350UnitsReading"/>: it carries the OIS fact the service places by.</summary>
    public Task<IReadOnlyList<A350UnitFacts>?> UnitsAsync() =>
        OnWorker<IReadOnlyList<A350UnitFacts>>("units", engine =>
        {
            for (int attempt = 0; attempt < 2; attempt++)
                if (ReadUnitFacts(engine, attempt) is { } facts) return facts;
            return null;
        });

    /// <summary>Runs a units' read on the worker thread with the A350 there; null when it cannot run, and when it throws (each
    /// distinct failure logged once).</summary>
    private Task<T?> OnWorker<T>(string what, Func<IA350DisplayEngine, T?> read) where T : class
    {
        var tcs = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        RetryStartIfDue();
        if (_disposed || State != A350DisplayState.Ready && State != A350DisplayState.Preparing) { tcs.SetResult(null); return tcs.Task; }
        bool queued = TryQueue(() =>
        {
            try
            {
                if (State != A350DisplayState.Ready || !EnsureAttached()) { tcs.SetResult(null); return; }
                var result = read(_engine!);
                Say(_status.Report(null, true, DateTime.UtcNow));
                _failuresLogged.Clear();
                tcs.SetResult(result);
            }
            catch (Exception ex)
            {
                if (_failuresLogged.Add(ex.GetType().Name + ": " + ex.Message)) Log.Warn("A350Display", what + ": " + ex);
                try { Say(_status.Report(A350ReaderFailure.Error, A350Flight(), DateTime.UtcNow)); }
                catch (Exception) { /* the status is best-effort; the request still answers */ }
                tcs.TrySetResult(null);
            }
        });
        if (!queued) tcs.TrySetResult(null);
        return tcs.Task;
    }

    /// <summary>Takes a fresh reading, counted; the time it was taken.</summary>
    private DateTime Take(IA350DisplayEngine engine, bool retry)
    {
        var started = DateTime.UtcNow;
        var at = Clock();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        engine.Take();
        _stats.Taken(started, clock.Elapsed.TotalMilliseconds);
        if (retry) _stats.Retried();
        _taken++;
        return at;
    }

    private int _taken;   // the worker thread's own: readings taken since a tick's read began

    /// <summary>The facts of every unit from a fresh reading, with whether an OIS covers the center lower screen sampled once for
    /// them (<see cref="CenterLowerShowsOis"/>: the placement and every reader of the reading take that one fact), <see cref="UnitsRead"/>
    /// raised with them; null when the reading was torn (logged, each error at most once a minute).</summary>
    private A350UnitsReading? ReadUnitFacts(IA350DisplayEngine engine, int attempt)
    {
        var at = Take(engine, attempt > 0);
        bool covered = CenterLowerShowsOis();
        A350UnitsReading facts;
        try { facts = new A350UnitsReading(engine.Units(), covered); }
        catch (A350TornReadingException ex)
        {
            if (_stats.LogFailure(UnitClass, 0, ex.Message, DateTime.UtcNow))
                Diagnostics.Warn($"{UnitClass}: {ex.Message}{(attempt == 0 ? ", retried" : "")}" + (ex.Detail == null ? "" : Environment.NewLine + ex.Detail));
            return null;
        }
        _unitMissing = facts.Count < UnitCount;
        if (UnitsRead is { } handlers)
            foreach (var handler in handlers.GetInvocationList().Cast<Action<IReadOnlyList<A350UnitFacts>, DateTime>>())
            {
                try { handler(facts, at); }
                catch (Exception ex) { Log.Warn("A350Display", "a reader of the units' facts threw: " + ex); }
            }
        return facts;
    }

    /// <summary>One request's screens: from one reading, and once more from a fresh one when it was torn.</summary>
    private IReadOnlyList<A350ScreenReading> ReadScreens(IA350DisplayEngine engine, A350Screen[] screens)
    {
        for (int attempt = 0; ; attempt++)
        {
            bool last = attempt == 1;
            if (ReadUnitFacts(engine, attempt) is not { } facts)
            {
                if (last) return screens.Select(s => Unreadable(s, A350UnitState.Unknown)).ToList();
                continue;
            }
            if (Resolve(engine, facts, screens, retryIfTorn: !last, out bool drewAll) is { } readings)
            {
                if (attempt > 0 && drewAll) _stats.RetryDrew();   // a retry whose draw failed too drew nothing
                return readings;
            }
        }
    }

    private static A350ScreenReading Unreadable(A350Screen screen, A350UnitState state) =>
        new(screen, null, state, false, A350ScreenReading.Unreadable);

    private static bool IsOis(A350Screen screen) => screen is A350Screen.CaptainOis or A350Screen.FirstOfficerOis;

    /// <summary>The class a display type's display has (the tables' own pairs, <see cref="A350UnitTables.ScreenOf"/>); "BLANK" for 9,
    /// null for a number the tables do not know.</summary>
    private static string? ClassOfType(int type) =>
        type == BlankType ? "BLANK" : DisplayClasses.FirstOrDefault(c => A350UnitTables.ScreenOf(type, c) != null);

    private static string[] DisplayClasses => A350UnitTables.DisplayClasses;

    /// <summary>Where each screen is, from the units' facts, and what it shows, from the draws of the units needed; null when a
    /// needed draw was torn, or an asked screen's type sits on a display of another class (a torn or half-loaded reading), and
    /// <paramref name="retryIfTorn"/> asks for another reading. <paramref name="drewAll"/>: every needed draw drew.</summary>
    private IReadOnlyList<A350ScreenReading>? Resolve(IA350DisplayEngine engine, A350UnitsReading facts, A350Screen[] screens, bool retryIfTorn,
        out bool drewAll)
    {
        drewAll = true;
        // A unit or state number the tables do not know leaves every screen's place undecidable: any unit may host it.
        bool unknown = false;
        foreach (var f in facts)
        {
            if (A350UnitTables.UnitOf(f.Type) == null)
            {
                unknown = true;
                WarnUnknown($"unit {f.Type}", $"a display unit answers type {f.Type}, a number MSFSBA does not know: the units' screens are not read");
            }
            if (A350UnitTables.StateOf(f.State) == A350UnitState.Unknown)
            {
                unknown = true;
                WarnUnknown($"state {f.State}", $"a display unit answers state {f.State}, a number MSFSBA does not know: the units' screens are not read");
            }
        }
        if (unknown) return screens.Select(s => Unreadable(s, A350UnitState.Unknown)).ToList();

        var byUnit = new Dictionary<A350Unit, (A350UnitFacts Facts, int Index, A350UnitState State)>();
        for (int n = 0; n < facts.Count; n++)
            byUnit.TryAdd(A350UnitTables.UnitOf(facts[n].Type)!.Value, (facts[n], n, A350UnitTables.StateOf(facts[n].State)));

        // The halves that may host, by the one place rule (A350Placement: an On unit only, whatever types it answers, measured:
        // the center upper unit switched off still answers 5 / 6 while the center lower unit shows both; never the center lower unit
        // while an OIS covers its screen, measured: it still answers 7 / 8 under the captain's OIS ON CENTER [A350-36]), each
        // then held to its class here.
        var hosts = new List<A350Host>();
        var torn = new HashSet<A350Screen>();   // a screen whose type sits on a display of another class, or of none
        foreach (var host in A350Placement.Hosts(facts, facts.CenterLowerShowsOis))
        {
            var (unit, half, type, display) = (host.Unit, host.Half, host.Type, host.Display);
            string? cls = engine.DisplayClassOf(display);
            string? expected = ClassOfType(type);
            if (expected == null)
            {
                WarnUnknown($"display type {type} {cls}", FormattableString.Invariant(
                    $"the {A350UnitTables.Name(unit)} unit's {half.ToString().ToLowerInvariant()} half answers display type {type} ({cls ?? "an unnamed class"}), which MSFSBA does not know: not read"));
                continue;
            }
            if (cls != expected)
            {
                // A torn or half-loaded reading, never a number to guess from: the type's screen is read again from a fresh one.
                WarnUnknown($"mismatch {type} {cls}", FormattableString.Invariant(
                    $"the {A350UnitTables.Name(unit)} unit's {half.ToString().ToLowerInvariant()} half answers display type {type} on {(cls == null ? "no class" : "class " + cls)}, not the {expected} that type has: a torn or half-loaded reading"));
                if (type != BlankType) torn.Add(A350UnitTables.ScreenOf(type, expected)!.Value);
                continue;
            }
            if (type != BlankType) hosts.Add(host);
        }

        // Each screen's place among the halves that passed (A350Placement.Place: home first, else the first in unit order). A screen
        // whose type sat on a wrong class and that no other On unit shows with its own class cannot be placed.
        var places = new Dictionary<A350Screen, A350Host?>();
        var unplaced = new HashSet<A350Screen>();
        foreach (var screen in screens.Distinct())
        {
            places[screen] = A350Placement.Place(screen, hosts);
            if (places[screen] is null && !IsOis(screen) && torn.Contains(screen)) unplaced.Add(screen);
        }
        if (unplaced.Count > 0 && retryIfTorn) return null;

        // The units to draw: those showing an asked screen, and a Starting home unit for its own texts.
        var toDraw = new SortedSet<int>();
        foreach (var (screen, place) in places)
        {
            if (unplaced.Contains(screen)) continue;
            if (place is { } p) toDraw.Add(p.Index);
            else if (byUnit.TryGetValue(A350UnitTables.HomeOf(screen), out var home) && home.State == A350UnitState.Starting) toDraw.Add(home.Index);
        }
        var drawn = new Dictionary<int, A350DrawCapture>();
        foreach (int n in toDraw)
        {
            var cap = engine.Draw(UnitClass, n);
            NoteDraw(UnitClass, n, cap, retrying: cap.Torn && retryIfTorn);
            if (cap.Torn && retryIfTorn) return null;
            if (!cap.Ok) drewAll = false;
            drawn[n] = cap;
        }

        var readings = new List<A350ScreenReading>(screens.Length);
        foreach (var screen in screens)
        {
            if (unplaced.Contains(screen))
            {
                readings.Add(Unreadable(screen, byUnit.TryGetValue(A350UnitTables.HomeOf(screen), out var at) ? at.State : A350UnitState.Unknown));
                continue;
            }
            if (places[screen] is { } place)
            {
                readings.Add(Shown(screen, place, drawn[place.Index]));
                continue;
            }
            if (!byUnit.TryGetValue(A350UnitTables.HomeOf(screen), out var home))
            {
                readings.Add(Unreadable(screen, A350UnitState.Unknown));   // its home unit is not in the reading
                continue;
            }
            readings.Add(home.State switch
            {
                A350UnitState.Off or A350UnitState.Failed => new A350ScreenReading(screen, null, home.State, true, null),
                A350UnitState.Starting => Starting(screen, drawn[home.Index]),
                _ => new A350ScreenReading(screen, null, home.State, false, IsOis(screen) ? null : A350ScreenReading.NotShown),
            });
        }
        return readings;
    }

    /// <summary>A screen an On unit shows: its display's own capture, dark when it drew nothing or when the unit's draw started
    /// no display at that place.</summary>
    private static A350ScreenReading Shown(A350Screen screen, A350Host place, A350DrawCapture unit)
    {
        if (!unit.Ok) return Unreadable(screen, A350UnitState.On);
        var said = A350UnitTables.Elsewhere(screen, place.Unit);
        // The split's entries are in draw order, the left half first; matched by the display the unit names, never 0 (a
        // display numbered 0 would collect the unit's own records).
        var split = A350UnitSplit.Split(unit);
        int half = place.Half == A350Half.Left ? 0 : 1;
        var match = place.Display != 0 && half < split.Count && split[half].Display.Ptr == place.Display ? split[half]
            : split.FirstOrDefault(s => place.Display != 0 && s.Display.Ptr == place.Display);
        if (match.Own is null) return new A350ScreenReading(screen, null, A350UnitState.On, true, said);
        var d = match.Display;
        var shown = new A350ShownDisplay(screen, place.Unit, place.Half, match.Own, d.OriginX, d.OriginY, d.Scale);
        return new A350ScreenReading(screen, shown, A350UnitState.On, A350UnitSplit.DrewNothing(match.Own), said);
    }

    /// <summary>A screen whose home unit is starting: the unit's own texts (its self test), in draw order, joined by a space.</summary>
    private static A350ScreenReading Starting(A350Screen screen, A350DrawCapture unit)
    {
        if (!unit.Ok) return Unreadable(screen, A350UnitState.Starting);
        var said = string.Join(" ", unit.Texts.Where(t => t.Display == 0).Select(t => t.Text.Trim()).Where(t => t.Length > 0));
        return said.Length == 0
            ? new A350ScreenReading(screen, null, A350UnitState.Starting, true, null)
            : new A350ScreenReading(screen, null, A350UnitState.Starting, false, said);
    }

    private void WarnUnknown(string key, string line)
    {
        if (_unknownWarned.Add(key)) Warned(line);
    }

    /// <summary>The component's own check of a reading against the A350's L:vars [A350-15]: a disagreement withholds what it
    /// disproves and is said once; one of the display values keeps the displays reading.</summary>
    private void CheckFacts(IA350DisplayEngine engine)
    {
        if (LVarCached is not { } cached) return;
        var found = engine.Check(_streamed, cached, Clock());
        if (found == A350Mismatch.None) return;
        bool pause = found.HasFlag(A350Mismatch.Pause);
        if (pause) _pauseWithheld = true;
        Say(A350DisplayStatus.FactsMismatch(pause, found.HasFlag(A350Mismatch.Values)));
    }

    /// <summary>One draw's numbers for the minute's line, and a failure's text with its detail, each
    /// display's each error at most once a minute (<see cref="A350ReaderStats.LogFailure"/>).</summary>
    private void NoteDraw(string gauge, int index, A350DrawCapture cap, bool retrying)
    {
        // Failed and not torn: the component knows no such gauge, or not yet (LookAgainForMissing).
        if (gauge != UnitClass && !cap.Ok && !cap.Torn) _gaugesMissing.TryAdd((gauge, index), 0);
        else _gaugesMissing.Remove((gauge, index));
        _stats.Drew(gauge, index, cap.Milliseconds, cap.Ok, cap.Texts.Count(t => t.Text.Any(char.IsControl)));
        if (!cap.Ok && _stats.LogFailure(gauge, index, cap.Error!, DateTime.UtcNow))
            Diagnostics.Warn($"{gauge}#{index}: {cap.Error}{(retrying ? ", retried" : "")}" + (cap.Detail == null ? "" : Environment.NewLine + cap.Detail));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        TryQueue(() => _engine?.Dispose());
        _work.CompleteAdding();
    }
}
