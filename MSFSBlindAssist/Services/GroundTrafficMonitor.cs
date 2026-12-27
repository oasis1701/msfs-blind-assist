using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Services;

/// <summary>
/// Monitors AI and multiplayer aircraft while taxiing and speaks what the pilot would otherwise see:
/// <list type="bullet">
/// <item>proximity ("Traffic" / "Slow down" / "Stop"), naming the aircraft the way ATC does;</item>
/// <item>traffic ON the taxi route ahead, and traffic on a converging track (closest point of approach);</item>
/// <item>the runway watch — while holding short of, crossing, backtracking on, lining up on or waiting
///       on a runway: aircraft on it, on final to it, and landing on it;</item>
/// <item>the pilot's position in the queue (the "departure queue" only at the runway hold);</item>
/// <item>"… ahead is moving." while stopped in a queue, and a tightly gated "Move up."</item>
/// </list>
/// Every rule is a pure, tested unit (<see cref="GroundTrafficLogic"/>, <see cref="RunwayWatchScopes"/>,
/// <see cref="QueueMovementPolicy"/>, <see cref="TrafficSpeechPolicy"/>, <see cref="GroundTrafficSuppression"/>);
/// this class gathers inputs, calls them, and speaks and logs the result (ground_traffic.log).
/// It ticks every second and sweeps its OWN small-radius traffic request (never TCAS's) every second
/// while something can change an answer, every third second otherwise, and never with one of its
/// sweeps still outstanding.
/// </summary>
public sealed class GroundTrafficMonitor : IDisposable
{
    // Alert zone thresholds in feet of GAP: the distance between the two aircraft's nearest points
    // (GroundTrafficLogic.HullGapM over each one's AircraftHull), nose to tail, tail to nose or wingtip
    // to wingtip, never centre to centre. Until 2026-11 the zones were centre distances of 600, 400 and
    // 250 ft, "the wanted gap plus about 200 ft for two 787s' half-fuselages": right for two widebodies
    // in line and wrong for everything else ("Stop, BE58 very close, 75 metres", with a Baron 9 m long).
    // An aircraft of unknown size is still taken as that widebody (AircraftHull.Default).
    // These are the MINIMUM (stopped-aircraft) thresholds; a speed-based lead allowance is
    // added so the pilot is actually stopped at these distances. See ZONE_LEAD_SEC.
    private const double AWARENESS_GAP_FT = 400.0;
    private const double CAUTION_GAP_FT   = 200.0;
    private const double WARNING_GAP_FT   = 50.0;
    // "Stop" for an aircraft IN THE WAY (on or near the route ahead, or within the queue cone of the
    // direction of travel) is given for 100 ft of clear space, 30 m: about the distance pilots keep
    // behind a jet at taxi thrust, where 50 ft left a widebody's nose in the idle exhaust of the one
    // ahead (owner, 2026-11-26). What is in the way, and what "very close" means beside the path, is
    // GroundTrafficLogic.PassClearanceM ([TRF-17]).
    private const double STOP_BEHIND_GAP_FT = 100.0;

    // Lead time (seconds) added to each zone boundary for reaction + braking + poll lag: sized for the
    // 3 s worst-case poll lag, which the slow cadence still has. The boundary is the fixed gap plus
    // GroundTrafficLogic.ZoneLeadFt, which is these seconds of travel or the braking distance, whichever
    // is more.
    private const double ZONE_LEAD_SEC = 7.0;

    /// <summary>The speed lead added to every zone boundary at <paramref name="ownGsKts"/>: the evaluation's and the fast poll's.</summary>
    private static double ZoneLeadFt(double ownGsKts) => GroundTrafficLogic.ZoneLeadFt(ownGsKts, ZONE_LEAD_SEC);

    // Minimum own GS before a caution-zone alert becomes "Slow down" rather than an awareness ping.
    private const double SLOW_DOWN_GS_KTS = 2.0;

    // Age out aircraft not seen for this long; evaluation ignores samples older than FRESH_MS (L10),
    // the runway watch older than RUNWAY_FRESH_MS.
    private const int PRUNE_AGE_MS = 12000;
    private const int FRESH_MS = 5000;
    private const int RUNWAY_FRESH_MS = 4000;

    // Route awareness
    private const double ON_ROUTE_LATERAL_M = 30.0;      // on the route
    private const double OFF_ROUTE_REARM_M = 50.0;       // clearly off it again → re-arm
    private const double NEAR_ROUTE_SCAN_M = 150.0;      // nearer the route than this, an outline is measured against it
    private const double ROUTE_ALERT_MIN_AHEAD_M = 15.0;
    private const double ROUTE_ALERT_MAX_AHEAD_M = 600.0;
    private const double OWN_ROUTE_MAX_LATERAL_M = 40.0; // own aircraft must be on its route for route maths

    // Converging (closest point of approach). "Moving" traffic is GroundTrafficLogic.MovingTrafficKts; the
    // route threat test's own closest-approach limits live with it (GroundTrafficLogic.IsRouteThreat).
    // The distance at closest approach is the GAP the two outlines would have then ([TRF-12]), each on
    // its present track and heading: 15 and 60 m of gap where the two reported points had to pass within
    // 45 and 90 m, which for the reference widebodies was one half-length or half-span less.
    private const double CONFLICT_DCPA_M = 15.0;
    private const double CONFLICT_REARM_DCPA_M = 60.0;
    private const double CONFLICT_MIN_TCPA_S = 5.0;
    private const double CONFLICT_MAX_TCPA_S = 40.0;

    // Queue position must read the same on this many evaluations before it is spoken.
    private const int QUEUE_CONFIRM_EVALS = 2;

    // Runway watch
    private const double SHORT_FINAL_NM = 2.0;
    private const double ROLLING_KTS = 30.0;
    // A watch's first status waits at most this long for an aircraft whose climb rate is not known yet
    // (RunwayTrafficKind.LandingPending) to be decided.
    private const int FIRST_STATUS_MAX_DEFER_MS = 3000;

    // Hotkey summary
    private const int SUMMARY_MAX_AIRCRAFT = 3;
    private const int SUMMARY_SWEEP_TIMEOUT_MS = 1500;

    // Polling: 1 s tick; the sweep runs every tick when fast, every third otherwise, and a new one is
    // only requested when none of ours is outstanding (or the outstanding one is older than this — lost).
    private const int POLL_INTERVAL_MS = 1000;
    private const int SLOW_POLL_EVERY_TICKS = 3;
    private const int SWEEP_STALE_MS = 3000;

    private const double NM_TO_FEET = 6076.12;
    private const double FEET_PER_METRE = GroundTrafficLogic.FeetPerMetre;

    private static readonly LogChannel _log = Log.Channel("ground_traffic");

    /// <summary>Proximity gate: while it returns true, proximity, route, queue and nudge callouts are silent.</summary>
    public Func<bool>? SuppressCheck { get; set; }

    /// <summary>Runway-watch gate (<see cref="GroundTrafficSuppression.SuppressRunwayWatch"/>). Unset → follows <see cref="SuppressCheck"/>.</summary>
    public Func<bool>? RunwayWatchSuppressCheck { get; set; }

    /// <summary>
    /// While it returns true (<see cref="GroundTrafficSuppression.LandingExitWarningsOnly"/>: the landing exit
    /// above taxi speed) the monitor keeps evaluating as usual but speaks only
    /// <see cref="TrafficSpeechPolicy.SpeaksOnFastLandingExit"/> lines; the rest are neither spoken nor latched.
    /// </summary>
    public Func<bool>? LandingExitWarningsOnlyCheck { get; set; }
    private bool _exitFilterActive;
    private int _exitFilterDropped;

    /// <summary>
    /// True while the simulator is paused by the pilot (the Esc menu or active pause). The monitor keeps
    /// evaluating, but nothing it says by itself is spoken, nor latched: the aircraft stands still, so every
    /// reminder would come round again and again. What still holds is said after the pause.
    /// </summary>
    public Func<bool>? PausedCheck { get; set; }
    private bool _pauseHoldActive;
    private int _pauseHoldDropped;
    private DateTime _lastPausedUtc = DateTime.MinValue;

    /// <summary>The taxi route in progress (route ahead, runways, hold facts), or null.</summary>
    public Func<GroundTrafficRouteContext?>? RouteContextProvider { get; set; }

    /// <summary>
    /// True when <see cref="SuppressCheck"/> holds the callouts back only because taxi guidance is not
    /// engaged (<see cref="GroundTrafficSuppression.IdleOnly"/>). Then, and only then, the monitor still
    /// runs for a pushback and for an aircraft the pilot asked to be told about, speaking only
    /// <see cref="TrafficSpeechPolicy.SpeaksWhileIdle"/> lines.
    /// </summary>
    public Func<bool>? IdleCheck { get; set; }

    /// <summary>
    /// The airport's parking stands (centre and radius in metres), by ICAO: an aircraft standing on one is
    /// PARKED, and earns no awareness line. Called at most once per airport; unset, no aircraft is taken
    /// as parked.
    /// </summary>
    public Func<string, IReadOnlyList<(double Lat, double Lon, double RadiusM)>>? StandSupplier { get; set; }

    /// <summary>Takeoff assist's runway and airport while it is active, else null (the line-up wait).</summary>
    public Func<(string RunwayId, string AirportIcao)?>? TakeoffRunwayProvider { get; set; }

    /// <summary>
    /// The measured outlines of the installed aircraft models, by title (<see cref="GroundTrafficModelCatalog"/>).
    /// Unset (the tests), or for a model it cannot measure, an aircraft is sized by its type
    /// (<see cref="GroundTrafficAircraftSizes"/>). Disposed with the monitor.
    /// </summary>
    public GroundTrafficModelCatalog? ModelOutlines { get; set; }

    /// <summary>
    /// Sizes every traffic aircraft as the reference widebody (<see cref="AircraftHull.Default"/>) whatever
    /// its type. For the headless scenario tests only: they were measured against that one size, in line,
    /// where its gap is the old centre distance less 200 ft, so each still pins the rule it was written
    /// for. Sizes have their own tests.
    /// </summary>
    internal bool SizeAllTrafficAsReference { get; set; }

    /// <summary>
    /// The pilot's own aircraft: its model title, its ICAO type and the wing span the simulator reports
    /// (feet). Unset, the own aircraft is <see cref="AircraftHull.Default"/>.
    /// </summary>
    public Func<(string Title, string IcaoType, double WingSpanFt)>? OwnAircraftProvider { get; set; }

    /// <summary>
    /// The airport's runway centerlines by ICAO, for a takeoff-assist runway with no taxi route (a
    /// departure that starts on the runway). Called at most once per airport; the result is cached.
    /// </summary>
    public Func<string, IReadOnlyList<TaxiGraph.RunwayCenterline>>? RunwaySupplier { get; set; }

    private readonly ScreenReaderAnnouncer _announcer;
    private readonly IGroundTrafficSimSource _sim;
    // Null in the headless constructor (GroundTrafficMonitorHeadlessTests), which drives ticks itself.
    private readonly System.Windows.Forms.Timer? _timer;
    // The monitor's ONE clock: SimClock.UtcNow in the app (so tools/VirtualPilot's override applies); the headless tests pass a simulated one, so
    // the time-based rules (the speech policy's spacing, the escalation window, the runway watch's
    // grace and deferral timers) run as they would a second apart in the sim.
    private readonly Func<DateTime> _utcNow;
    private readonly object _lock = new();
    private readonly Dictionary<uint, TrackedGroundAircraft> _tracked = new();

    // Own-position snapshot (written on the UI thread, read under _lock)
    private double _ownLat, _ownLon, _ownHeadingTrue, _ownGS, _ownAltFt;
    private bool _positionValid;

    // The own aircraft's recent positions and when the current one was taken: its direction of travel
    // when it moves tail-first (OwnDirection).
    private readonly List<PositionFix> _ownHistory = new();
    private DateTime _ownFixUtc;
    // The own aircraft last moved tail-first (OwnDirection): held while it is stopped.
    private bool _ownReversed;
    // When it last MOVED tail-first: a pushback is in progress for PushbackHoldSec after that.
    private DateTime _ownReversedMoveUtc = DateTime.MinValue;

    // The one aircraft the pilot asked to be told about (WatchUntilPassed), or null.
    private TrafficWatch? _watched;
    // The monitor runs only for a pushback or the watched aircraft, with taxi guidance not engaged.
    private bool _idleMode;

    // The stands of the airport the route is at (StandSupplier), fetched once per airport.
    private string _standsIcao = "";
    private IReadOnlyList<(double Lat, double Lon, double RadiusM)> _stands = Array.Empty<(double, double, double)>();

    // The own aircraft's outline, and what it was resolved from (OwnHull).
    private AircraftHull _ownHull = AircraftHull.Default;
    private (string Title, string IcaoType, double WingSpanFt) _ownHullKey;
    private bool _ownHullResolved;

    // Intake gates, read by OnAiTrafficReceived under _lock
    private bool _runwayWatchActive;
    private bool _queueScanActive;

    // Poll bookkeeping (UI thread)
    private int _tickCount;
    private DateTime _sweepRequestedUtc = DateTime.MinValue;             // our outstanding sweep; MinValue = none
    private uint _sweepRequestId;                                       // its request id; 0 = none
    private DateTime _lastCompletedSweepRequestedUtc = DateTime.MinValue;
    private uint _lastRadius;

    /// <summary>
    /// What the tick that requested the outstanding sweep saw. The completion evaluates exactly this,
    /// so the watch key, the scope and the evaluation can never disagree (PR #247 review L9).
    /// </summary>
    private sealed record Cycle(GroundTrafficRouteContext? Ctx, RunwayWatch Watch, bool Proximity, bool WatchGate);
    private Cycle? _cycle;

    // The ONE runway cache: the last local context's runways and airport, or — for a takeoff-assist
    // runway with no local context — RunwaySupplier's for that airport. StopGuidance nulls the taxi
    // graph when takeoff assist takes over; the line-up wait still needs the runway's geometry.
    private IReadOnlyList<TaxiGraph.RunwayCenterline> _cachedRunways = Array.Empty<TaxiGraph.RunwayCenterline>();
    private string _cachedRunwaysIcao = "";

    // Runway watch (UI thread)
    private RunwayWatch _currentWatch = RunwayWatch.None;
    private string _watchKey = "";
    private RunwayWatchMode _loggedWatchMode = RunwayWatchMode.None;
    private DateTime _watchStartedUtc = DateTime.MinValue;
    private bool _watchSummaryDone;
    // The same watch moving from a queuing mode (Holding, Vacating) into an interrupting one (OnRunway,
    // LiningUp, TakeoffWait) re-arms the first status ONCE per watch
    // (RunwayWatchScopes.ShouldRearmOnModeChange): a status already handed to the announcer may have
    // been cut off by the very instruction that moved the pilot — from Holding only when the hold was
    // released within RunwayWatchScopes.RearmAfterHoldWindowMs of that hand-over
    // (_firstStatusHandedOverUtc, _holdReleasedUtc; PR #247 re-review M4, focused re-review N1), from
    // Vacating at any time. The re-armed status is CRITICAL-ONLY (_rearmCriticalOnly) — spoken,
    // interrupting, only when something is on the runway or on short final, otherwise completed
    // silently (PR #247 final review H2, replacing B4's full-status Vacating -> OnRunway re-arm). All
    // of them reset alongside _watchSummaryDone in ResetRunwayWatch.
    private bool _firstStatusRearmed;
    private bool _rearmCriticalOnly;
    // When the watch's first status was handed to the announcer (its OnEmitted); MinValue = not yet.
    private DateTime _firstStatusHandedOverUtc = DateTime.MinValue;
    // When the HOLD was released: the moment a linger began from a Holding watch (ApplyLinger) — at a
    // crossing, about when Continue was pressed. Continue ends the hold source there, but the watch then
    // LINGERS in Holding until the aircraft reaches the pavement and the watch becomes OnRunway, 11-15 s
    // later from a median hold line, so a re-arm window measured to that mode change almost never
    // admitted the crossing whose "Continuing." had cut the hold status off (PR #247 focused re-review
    // N1). It outlives the EndLinger("resumed") ApplyLinger runs at the runway entry, so SetWatch's
    // re-arm check at that change still reads it; SetWatch drops it once a watch is adopted with no
    // linger in progress, and ResetRunwayWatch clears it. Null = no such release pending.
    private DateTime? _holdReleasedUtc;
    // When the first status was first held back for a pending aircraft; MinValue = not deferred.
    private DateTime _firstStatusDeferredSinceUtc = DateTime.MinValue;
    // The runways (by KEY) whose "no traffic seen on the runway now" line is due: queued when the LAST
    // known occupant recorded under that key is forgotten by the grace timer (never by the scope purge —
    // GroundTrafficLogic.EmptiedRunwayKeys), removed when its line is handed over or when an aircraft is
    // seen on that runway again (PR #247 re-review M2).
    private readonly HashSet<string> _runwayEmptiedPendingKeys = new(StringComparer.Ordinal);
    // A single-runway watch whose sources all ended, kept while the aircraft is still crossing (ApplyLinger).
    private RunwayWatchLinger.Anchor? _linger;
    // A watch the watch GATE closed on is SUSPENDED, not ended (SuspendWatch; PR #247 final review H5):
    // its key and when; "" = none suspended. While suspended _watchKey is "" and nothing is watched,
    // but every per-watch field (known sets, first-status state, _loggedWatchMode) is kept, and SetWatch
    // RESUMES it — no new first status — when the same key comes back within
    // RunwayWatchScopes.WatchResumeGraceMs. _watchStartedUtc is the one exception: SetWatch re-arms it to
    // the resume moment (PR #247 integration review R2), so the readiness gate (EvaluateRunwayWatch,
    // AnnounceNearestTrafficSummary) only credits a sweep requested from the resume onward — a sweep still
    // in flight from before the suspension had its entries delivered while unwatched. Any other watch
    // adopted meanwhile, an airport or database change, or the grace lapsing (checked at the top of each
    // tick) ends it as a stopped watch (EndSuspendedWatch). At most one watch is suspended: adopting an
    // active watch always consumes it.
    private string _suspendedKey = "";
    private DateTime _suspendedUtc = DateTime.MinValue;
    private readonly HashSet<uint> _knownOccupants = new();
    private readonly HashSet<uint> _knownFinals = new();
    private readonly HashSet<uint> _shortFinalAnnounced = new();
    // When each known occupant / known final was first missed (GroundTrafficLogic.ForgetAbsent): a
    // one-evaluation classification drop neither re-announces it nor empties the runway. The finals map
    // also covers _shortFinalAnnounced, which is only ever a subset of _knownFinals.
    private readonly Dictionary<uint, DateTime> _occupantAbsentSince = new();
    private readonly Dictionary<uint, DateTime> _finalAbsentSince = new();
    // The runway KEY (WatchedRunway.Key, both ends — never the spoken designator, which for a
    // position-only watch names the nearer end and flips at mid-runway) each known occupant was last
    // seen under, and — in a SEPARATE map — each known final. An id CAN be both: a landing aircraft is
    // a known occupant from touchdown while still a known final until KnownAbsenceGraceMs later, so the
    // final's cleanup must never touch the occupant's record (PR #247 re-review Critical 1: one shared
    // map lost the occupant's entry with the final's, and every landing aircraft was announced twice).
    // Each map is written only for its own kind — when an id becomes known, and refreshed for every id
    // seen under that kind each evaluation — and cleaned only with its own set: an occupant forgotten or
    // purged loses its occupant entry, a final its final entry. Only a known id's entry is ever read. A
    // runway that merely left the watch's widened scan (H3) is told apart from one that genuinely
    // emptied by these keys (GroundTrafficLogic.IdsOutOfScope): the former is purged silently (K3).
    private readonly Dictionary<uint, string> _knownOccupantRunway = new();
    private readonly Dictionary<uint, string> _knownFinalRunway = new();

    // Queue position (UI thread)
    private int _queueCandidate, _queueConfirm, _queueAnnounced;
    // A queue has been announced on this route ("Number 3 in the..."): only then is the pilot's place at
    // its head a place in a queue. With nobody ahead and never anybody ahead there is no queue to be in.
    private bool _queueWasAnnounced;
    // The pilot's line has stood at the runway hold on this route: it is the departure queue from then
    // on (GroundTrafficLogic.ReadQueue's inDepartureQueue).
    private bool _departureQueue;
    // The destination the queue state above was read for (GroundTrafficRouteContext.DestinationName).
    private string? _queueDestination;
    private GroundTrafficLogic.QueueReading? _queueReadingForSummary;

    // "Move up" nudge (UI thread). _nudgeLeaderId is the aircraft whose announced departure armed it:
    // while it is still moving it is not "something else ahead" that disarms the nudge (PR #247 final
    // review H1) — though while it is still within 250 ft the nudge stays silent (focused re-review
    // N3); stopped again, it counts like any other aircraft (re-review M3). Null whenever the nudge is
    // disarmed.
    private NudgeState _nudge = NudgeState.Disarmed;
    private uint? _nudgeLeaderId;

    // Speech bookkeeping (UI thread)
    private DateTime _lastAlertLineUtc = DateTime.MinValue;
    private TrafficCalloutKind? _lastInterruptKind;
    private DateTime _lastInterruptUtc = DateTime.MinValue;

    // Change-only logging (UI thread)
    private string _lastGateLog = "", _lastQueueLog = "";
    private bool _contextDroppedLogged;

    // True while a hotkey summary is waiting for its requested traffic sweep to complete.
    private bool _summaryPending;
    private readonly System.Windows.Forms.Timer? _summaryTimeout;

    public GroundTrafficMonitor(ScreenReaderAnnouncer announcer, SimConnectManager sim)
        : this(announcer, new SimConnectGroundTrafficSource(sim), startTimers: true) { }

    /// <summary>
    /// Headless constructor (GroundTrafficMonitorHeadlessTests): a simulated traffic source and NO WinForms
    /// timers — the caller runs each poll tick with <see cref="TickForHarness"/> and completes the sweep a
    /// tick requested through the source's own <see cref="IGroundTrafficSimSource.GroundTrafficSweepCompleted"/>,
    /// exactly as SimConnect does — and <paramref name="utcNow"/>, the clock every rule reads (null =
    /// <see cref="DateTime.UtcNow"/>, which is what the app uses).
    /// </summary>
    internal GroundTrafficMonitor(ScreenReaderAnnouncer announcer, IGroundTrafficSimSource source, bool startTimers,
        Func<DateTime>? utcNow = null)
    {
        _announcer = announcer;
        _sim = source;
        _utcNow = utcNow ?? (() => MSFSBlindAssist.Utils.SimClock.UtcNow);
        _sim.AiTrafficReceived += OnAiTrafficReceived;
        _sim.GroundTrafficSweepCompleted += OnGroundTrafficSweepCompleted;
        if (!startTimers) return;

        _timer = new System.Windows.Forms.Timer { Interval = POLL_INTERVAL_MS };
        _timer.Tick += OnTick;
        _timer.Start();

        _summaryTimeout = new System.Windows.Forms.Timer { Interval = SUMMARY_SWEEP_TIMEOUT_MS };
        _summaryTimeout.Tick += (_, _) => CompleteSummaryAnnounce();
    }

    /// <summary>One poll tick, for the headless harness (the app's timer calls the same method).</summary>
    internal void TickForHarness() => OnTick(null, EventArgs.Empty);

    // ──────────────────────────────────────────────────────────────────────────
    // Gates

    private bool Live() => (_sim.LastKnownOnGround ?? false) && _sim.IsConnected;

    private bool ProximityGateOpen()
    {
        if (SuppressCheck?.Invoke() != true) { _idleMode = false; return true; }
        // Taxi guidance not being engaged is the one reason that yields: to a pushback (the pilot has no
        // route yet and is moved toward whatever is behind) and to an aircraft the pilot asked about.
        bool idle = IdleCheck?.Invoke() == true;
        lock (_lock) _idleMode = idle && (_watched != null || PushbackInProgress(_utcNow()));
        return _idleMode;
    }

    // Caller holds _lock.
    private bool PushbackInProgress(DateTime now)
        => _ownReversed && (now - _ownReversedMoveUtc).TotalSeconds <= GroundTrafficLogic.PushbackHoldSec;

    private bool WatchGateOpen() => RunwayWatchSuppressCheck != null
        ? RunwayWatchSuppressCheck() != true
        : ProximityGateOpen();

    // ──────────────────────────────────────────────────────────────────────────
    // Timer

    private void OnTick(object? sender, EventArgs e)
    {
        bool live = Live();
        // The own position is kept current, and the own track with it, whenever the aircraft is on the
        // ground: a pushback has to be noticed while every gate is still closed (no route, no guidance).
        var pos = live ? _sim.LastKnownPosition : null;
        if (live) _sim.RequestAircraftPosition();
        if (pos is { } own)
            lock (_lock)
            {
                StoreOwnPosition(own.Latitude, own.Longitude,
                    RelativeDirection.Normalize360(own.HeadingMagnetic + own.MagneticVariation), own.GroundSpeedKnots, own.Altitude);
                OwnDirection();
            }
        bool proximity = live && ProximityGateOpen();
        bool watchGate = live && WatchGateOpen();
        LogGates(proximity, watchGate);
        // A suspended watch whose key has not come back within the grace ends here, as a stopped watch.
        EndLapsedSuspension(_utcNow());

        if (!proximity) ResetProximityState();
        // The watch gate closing SUSPENDS the watch in progress rather than ending it (H5); the linger is
        // still cleared.
        if (!watchGate) { ClearLinger("gate"); SuspendWatch(); }
        if (!proximity && !watchGate)
        {
            lock (_lock) { _runwayWatchActive = false; _queueScanActive = false; }
            return;
        }

        if (pos == null) return;
        var p = pos.Value;

        // Decide the watch BEFORE requesting the sweep, so the intake keeps the airborne/far runway
        // aircraft this very sweep returns.
        var ctx = LocalContext(p.Latitude, p.Longitude);
        // A clock read of its own, not the `now` below: that must stay AFTER SetWatch — the first-status gate
        // compares the completed sweep's REQUEST time against _watchStartedUtc (set inside SetWatch),
        // so the sweep requested later in this tick must carry a time no earlier than the watch start.
        // ApplyLinger's time feeds the linger's 60 s ceiling and, for a linger begun from a hold, the
        // hold's release time (_holdReleasedUtc) that SetWatch measures a re-arm to.
        var watch = watchGate
            ? ApplyLinger(ResolveWatch(ctx, p.Latitude, p.Longitude, p.GroundSpeedKnots), ctx, p.Latitude, p.Longitude, _utcNow())
            : ClearLinger("gate");
        SetWatch(watch);
        bool queueScan = proximity && ctx is { IsQueueRoute: true };
        lock (_lock) { _runwayWatchActive = watch.IsActive; _queueScanActive = queueScan; }

        _tickCount++;
        var now = _utcNow();
        bool outstanding = _sweepRequestedUtc != DateTime.MinValue
                           && (now - _sweepRequestedUtc).TotalMilliseconds < SWEEP_STALE_MS;
        bool fast;
        lock (_lock)
            fast = _watched != null         // the aircraft the pilot asked about is read every second
                || GroundTrafficLogic.NeedsFastPoll(watch.IsActive,
                    _ownGS <= QueueMovementPolicy.OwnQueueGsKts, _ownGS, CAUTION_GAP_FT + ZoneLeadFt(_ownGS),
                    GroundGeometryForPoll(now));
        if (!outstanding && (fast || _tickCount % SLOW_POLL_EVERY_TICKS == 0))
        {
            _cycle = new Cycle(ctx, watch, proximity, watchGate);
            RequestSweep(now, GroundTrafficLogic.SweepRadiusMeters(watch.IsActive, queueScan));
        }
        PruneStaleAircraft();
    }

    private GroundTrafficRouteContext? SafeContext()
    {
        try { return RouteContextProvider?.Invoke(); }
        catch (Exception ex)
        {
            _log.Debug($"Route context error: {ex.Message}");
            return null;
        }
    }

    /// <summary>The route context, unless it belongs to another airport (L6: a Progressive hold left over from a hand-flown departure).</summary>
    private GroundTrafficRouteContext? LocalContext(double lat, double lon)
    {
        var ctx = SafeContext();
        if (ctx == null) { _contextDroppedLogged = false; return null; }
        if (!RunwayWatchScopes.IsLocal(ctx.RouteAhead, ctx.Runways, lat, lon))
        {
            if (!_contextDroppedLogged)
            {
                _log.Info($"ev=context dropped reason=not-local icao={ctx.AirportIcao}");
                _contextDroppedLogged = true;
            }
            return null;
        }
        _contextDroppedLogged = false;
        if (ctx.Runways.Count > 0) CacheRunways(ctx.Runways, ctx.AirportIcao);
        return ctx;
    }

    /// <summary>
    /// Adopts <paramref name="runways"/> as the runway cache. Another airport ends the watch — a
    /// suspended one too — and any linger: all belong to the previous airport's runways, a watch
    /// surviving into the new airport could begin a linger against a same-named runway there (PR #247
    /// B2 review), and a suspended one could resume there. The same holds after
    /// <see cref="ClearRunwayCache"/>, which forgets which airport the cache held.
    /// </summary>
    private void CacheRunways(IReadOnlyList<TaxiGraph.RunwayCenterline> runways, string icao)
    {
        if (!string.Equals(icao, _cachedRunwaysIcao, StringComparison.OrdinalIgnoreCase))
        {
            ClearLinger("airport-change");
            EndSuspendedWatch();
            SetWatch(RunwayWatch.None);
        }
        _cachedRunways = runways;
        _cachedRunwaysIcao = icao;
    }

    /// <summary>
    /// Loads <paramref name="icao"/>'s runways from <see cref="RunwaySupplier"/> into the cache — kept
    /// even when empty, so an airport the database lacks is not queried again every tick.
    /// </summary>
    private void LoadSuppliedRunways(string icao)
    {
        IReadOnlyList<TaxiGraph.RunwayCenterline> runways = Array.Empty<TaxiGraph.RunwayCenterline>();
        try
        {
            runways = RunwaySupplier?.Invoke(icao) ?? runways;
            _log.Info($"ev=runways source=supplier icao={icao} count={runways.Count}");
        }
        catch (Exception ex)
        {
            runways = Array.Empty<TaxiGraph.RunwayCenterline>();
            _log.Warn($"ev=runways source=supplier icao={icao} count=0 error=\"{Q(ex.Message)}\"");
        }
        CacheRunways(runways, icao);
    }

    /// <summary>
    /// Clears the runway cache and the stands — a database switch, after which the same airport can carry different
    /// runway names and geometry — and any linger measured against it. The next local route context or
    /// takeoff-assist runway loads the runways again, and — like an airport change — ends the watch, so
    /// one in progress restarts on the new database's runways.
    /// </summary>
    public void ClearRunwayCache()
    {
        _cachedRunways = Array.Empty<TaxiGraph.RunwayCenterline>();
        _cachedRunwaysIcao = "";
        ClearLinger("runways-cleared");
        // The stands come from the same database: asked for again at the next evaluation ([TRF-20]).
        lock (_lock)
        {
            _standsIcao = "";
            _stands = Array.Empty<(double, double, double)>();
        }
    }

    /// <summary>
    /// The runways a watch is resolved and scanned against: a (local) route context's OWN list whenever
    /// there is one — even an empty one, never the cache, which may hold another airport's runways — and
    /// the cache only when there is no local context (the takeoff-wait / <see cref="RunwaySupplier"/>
    /// path). PR #247 final review H6.
    /// </summary>
    private IReadOnlyList<TaxiGraph.RunwayCenterline> RunwaysFor(GroundTrafficRouteContext? ctx)
        => ctx != null ? ctx.Runways : _cachedRunways;

    /// <summary>
    /// This tick's watch (<see cref="RunwayWatchScopes.Resolve"/>). <paramref name="ownGsKts"/> is the
    /// tick's own ground speed: on a landing-exit route, the runway just landed on
    /// (<see cref="GroundTrafficRouteContext.LandingRunway"/> — no other runway under the aircraft) is
    /// Vacating (queued) while the pilot is still moving and OnRunway (interrupting) once stopped on it.
    /// <see cref="_currentWatch"/>'s mode and key — the PREVIOUS evaluation's, since this runs before
    /// <see cref="SetWatch"/> adopts this tick's watch — feed <see cref="RunwayWatchInputs.VacatingRunwayKey"/>
    /// (the key of the runway that was Vacating, or null when the previous watch was not Vacating, or was
    /// a multi-runway watch whose joined key matches no single runway) so Vacating holds down to
    /// <see cref="RunwayWatchScopes.VacatingHoldGsKts"/> for THAT runway only, instead of flipping to
    /// OnRunway tick by tick as the pilot decelerates through the turn — and never leaking onto a
    /// different runway entered right after the exit (PR #247 B4 review Important 2).
    /// </summary>
    private RunwayWatch ResolveWatch(GroundTrafficRouteContext? ctx, double lat, double lon, double ownGsKts)
    {
        // With no local route context, a takeoff-assist runway at an airport the cache does not hold (a
        // departure that starts on the runway: a teleport, takeoff assist seeded from the dialog) loads
        // that airport's runways once. A blank ICAO names no airport and leaves the cache alone.
        var takeoff = TakeoffRunwayProvider?.Invoke();
        if (ctx == null && RunwaySupplier != null && takeoff is { } t && !string.IsNullOrWhiteSpace(t.AirportIcao)
            && !string.Equals(t.AirportIcao, _cachedRunwaysIcao, StringComparison.OrdinalIgnoreCase))
            LoadSuppliedRunways(t.AirportIcao);

        var runways = RunwaysFor(ctx);
        if (runways.Count == 0) return RunwayWatch.None;

        string? takeoffRunway = null;
        if (takeoff is { } ta
            && (ctx != null || string.Equals(ta.AirportIcao, _cachedRunwaysIcao, StringComparison.OrdinalIgnoreCase)))
            takeoffRunway = ta.RunwayId;

        return RunwayWatchScopes.Resolve(new RunwayWatchInputs(
            ctx?.State ?? TaxiGuidanceState.Inactive,
            ctx?.HeldRunwayLabel,
            ctx?.ProgressiveRunway,
            ctx?.DestinationName,
            ctx?.IsRunwayDestination ?? false,
            RunwayWatchScopes.RunwaysUnder(runways, lat, lon),
            takeoffRunway,
            runways,
            ctx?.IsLandingExit ?? false,
            ownGsKts,
            VacatingRunwayKey: _currentWatch.Mode == RunwayWatchMode.Vacating ? _currentWatch.Key : null,
            LandingRunway: ctx?.LandingRunway));
    }

    /// <summary>
    /// Adopts this tick's watch. A different key (the runway itself — unchanged from hold through
    /// backtrack, lineup and takeoff wait, and through another runway's pavement, which only widens
    /// <see cref="RunwayWatch.Runways"/>: <see cref="RunwayWatch.Key"/>) restarts the watch; the same
    /// key never does. A SUSPENDED watch (<see cref="SuspendWatch"/>) resumes when its own key comes
    /// back within <see cref="RunwayWatchScopes.WatchResumeGraceMs"/> — same known sets, same
    /// first-status state, no new first status, but the READINESS reference (<see cref="_watchStartedUtc"/>)
    /// is re-armed to the resume moment (PR #247 integration review R2): a sweep requested BEFORE the
    /// suspension began, whose entries then arrived DURING it — unwatched, so an aircraft on final was
    /// dropped — could otherwise complete AFTER the resume and pass the readiness gate on its original,
    /// pre-suspension request time, reporting a false "no traffic seen … or on final" with the dropped
    /// final still genuinely there. Only a sweep requested from the resume onward is now evaluated,
    /// exactly as at a fresh watch START; any other active watch adopted meanwhile ends the suspension
    /// first, as a stopped watch (PR #247 final review H5). Adopting no watch leaves a suspension as it is.
    /// </summary>
    private void SetWatch(RunwayWatch watch)
    {
        _currentWatch = watch;
        if (watch.IsActive && _suspendedKey.Length > 0)
        {
            if (RunwayWatchScopes.ShouldResumeSuspended(_suspendedKey, _suspendedUtc, watch.Key, _utcNow()))
            {
                _watchKey = _suspendedKey;
                _suspendedKey = "";
                _suspendedUtc = DateTime.MinValue;
                // Re-arm the readiness gate (R2): a sweep in flight since before the suspension must not
                // be evaluated against the resumed watch — its answer was already decided unwatched.
                _watchStartedUtc = _utcNow();
                _log.Info($"ev=watch resume key={_watchKey}");
            }
            else
                EndSuspendedWatch();
        }
        if (watch.Key == _watchKey)
        {
            // The same watch in another mode (hold → backtrack → lineup → takeoff wait, a crossing's
            // linger): logged once per change, so the sim session can see it stayed one watch.
            if (watch.IsActive && watch.Mode != _loggedWatchMode)
            {
                _log.Info($"ev=watch mode key={watch.Key} mode={watch.Mode}");
                // From a queuing mode into an interrupting one under this same key (_loggedWatchMode is
                // the mode last adopted for it): Continue at a hold ("Continuing.", "Entering Runway
                // 27L…", the backtrack instruction) or stopping on the runway after a landing exit. A
                // first status already handed to the announcer may have been cut off by exactly that
                // AnnounceImmediate, and its latches marked every occupant and final known — so re-arm
                // it ONCE per watch, critical-only (PR #247 final review H2). From Holding only while a
                // PROMPT Continue could have cut the queued hold status off (the hold released within
                // RearmAfterHoldWindowMs of its hand-over); later, the re-armed status would interrupt
                // the Continue instruction with a status the pilot has most likely already heard (M4).
                // The window runs from the hand-over to the moment the HOLD WAS RELEASED, not to this
                // change: at a crossing the watch lingers in Holding from Continue until the pavement
                // makes it OnRunway, 11-15 s later from a median hold line, so the start of that linger
                // (_holdReleasedUtc) is the release; with no linger (a destination hold goes straight
                // to LiningUp or the backtrack) it is this change itself (PR #247 focused re-review N1).
                // Vacating has no window.
                var changeUtc = _utcNow();
                DateTime measuredTo = _loggedWatchMode == RunwayWatchMode.Holding ? _holdReleasedUtc ?? changeUtc : changeUtc;
                double sinceHandedOverMs = (measuredTo - _firstStatusHandedOverUtc).TotalMilliseconds;
                if (RunwayWatchScopes.ShouldRearmOnModeChange(_loggedWatchMode, watch.Mode, sinceHandedOverMs)
                    && _watchSummaryDone && !_firstStatusRearmed)
                {
                    _watchSummaryDone = false;
                    _firstStatusRearmed = true;
                    _rearmCriticalOnly = true;
                    _firstStatusDeferredSinceUtc = DateTime.MinValue;
                    string reason = _loggedWatchMode == RunwayWatchMode.Holding ? "entered-runway" : "stopped-on-runway";
                    _log.Info($"ev=watch status-rearmed key={watch.Key} reason={reason}");
                }
                _loggedWatchMode = watch.Mode;
            }
            // A release time belongs to the change that ends ITS linger, read just above: once a watch is
            // adopted with no linger in progress it is dropped, so a later change straight from a hold —
            // a hold taken up again under this key, then Continue to the lineup — is measured to itself,
            // never to an old linger's start (N1).
            if (watch.IsActive && _linger == null) _holdReleasedUtc = null;
            return;
        }
        if (_watchKey.Length > 0) _log.Info($"ev=watch stop key={_watchKey}");
        ResetRunwayWatch();
        _watchKey = watch.Key;
        _watchStartedUtc = _utcNow();
        _loggedWatchMode = watch.Mode;
        if (watch.IsActive)
            _log.Info($"ev=watch start key={watch.Key} des={string.Join("+", watch.Runways.Select(r => r.Designator))} mode={watch.Mode}");
    }

    /// <summary>
    /// A single-runway watch whose sources all ended lingers while the aircraft is still crossing that
    /// runway (<see cref="RunwayWatchLinger"/>) — same key, Holding mode — instead of stopping and
    /// restarting with a second full first status. Any active resolution replaces it at once.
    /// </summary>
    private RunwayWatch ApplyLinger(RunwayWatch resolved, GroundTrafficRouteContext? ctx, double lat, double lon, DateTime now)
    {
        if (resolved.IsActive) { if (_linger != null) EndLinger(resolved.Key == _watchKey ? "resumed" : "new-watch"); return resolved; }
        if (!_currentWatch.IsActive || _currentWatch.Runways.Count != 1) { if (_linger != null) EndLinger("no-watch"); return RunwayWatch.None; }

        var runways = RunwaysFor(ctx);
        var cl = runways.FirstOrDefault(r => RouteRunwayCrossings.CenterlineHasDesignator(r, _currentWatch.Runways[0].Designator));
        if (cl == null) { if (_linger != null) EndLinger("no-runway"); return RunwayWatch.None; }
        var shape = RunwayShape.For(cl);
        var (along, lateral) = shape.Project(lat, lon);

        if (_linger == null)
        {
            if (!RunwayWatchLinger.CanBegin(lateral, along, shape.ExtentMinMeters, shape.ExtentMaxMeters))
                return RunwayWatch.None;
            _linger = new RunwayWatchLinger.Anchor(lateral, now);
            // A linger begun from a HOLD: the hold has just been released (Continue ended its source),
            // the moment SetWatch measures a from-Holding re-arm to (N1). Kept, not overwritten, if a
            // linger begins again before any watch is adopted without one (only after ClearRunwayCache
            // ended the first): that hold was still released when the first began.
            if (_currentWatch.Mode == RunwayWatchMode.Holding) _holdReleasedUtc ??= now;
            _log.Info(FormattableString.Invariant($"ev=watch linger key={_watchKey} lateral={lateral:0}"));
        }
        var verdict = RunwayWatchLinger.Evaluate(_linger.Value, lateral, shape.HalfWidthMeters, now);
        if (verdict == RunwayLingerVerdict.Keep)
            return _currentWatch with { Mode = RunwayWatchMode.Holding };
        EndLinger(verdict switch
        {
            RunwayLingerVerdict.ClearFarSide => "clear",
            RunwayLingerVerdict.TurnedAway => "turned-away",
            _ => "timeout",
        });
        return RunwayWatch.None;
    }

    private void EndLinger(string reason)
    {
        _log.Info($"ev=watch linger-end key={_watchKey} reason={reason}");
        _linger = null;
    }

    private RunwayWatch ClearLinger(string reason)
    {
        if (_linger != null) EndLinger(reason);
        return RunwayWatch.None;
    }

    /// <summary>
    /// The watch gate is closed: nothing is watched, but the watch in progress is SUSPENDED, not ended
    /// (PR #247 final review H5) — in a landing rollout the gate follows <c>Suppress</c>'s rolling line
    /// (about 3 kt), so creeping at about that speed flipped it, and every reopening restarted the
    /// watch with a full first status. Every per-watch field is kept for <see cref="SetWatch"/> to
    /// resume; the caller has already cleared any linger. Logs <c>ev=watch suspend</c> once.
    /// </summary>
    private void SuspendWatch()
    {
        _currentWatch = RunwayWatch.None;
        if (_watchKey.Length == 0) return;   // no watch in progress, or it is already suspended
        _suspendedKey = _watchKey;
        _suspendedUtc = _utcNow();
        _watchKey = "";
        _log.Info($"ev=watch suspend key={_suspendedKey}");
    }

    /// <summary>A suspended watch whose key has not come back within the grace ends as a stopped watch.</summary>
    private void EndLapsedSuspension(DateTime now)
    {
        if (_suspendedKey.Length > 0
            && !RunwayWatchScopes.ShouldResumeSuspended(_suspendedKey, _suspendedUtc, _suspendedKey, now))
            EndSuspendedWatch();
    }

    /// <summary>Ends the suspended watch, if any, exactly as a stopped watch: <c>ev=watch stop</c> and a reset.</summary>
    private void EndSuspendedWatch()
    {
        if (_suspendedKey.Length == 0) return;
        _log.Info($"ev=watch stop key={_suspendedKey}");
        _suspendedKey = "";
        _suspendedUtc = DateTime.MinValue;
        ResetRunwayWatch();
        _loggedWatchMode = RunwayWatchMode.None;
    }

    private void ResetRunwayWatch()
    {
        _watchKey = "";
        _watchSummaryDone = false;
        _firstStatusRearmed = false;
        _rearmCriticalOnly = false;
        _firstStatusHandedOverUtc = DateTime.MinValue;
        _holdReleasedUtc = null;
        _firstStatusDeferredSinceUtc = DateTime.MinValue;
        _runwayEmptiedPendingKeys.Clear();
        _knownOccupants.Clear();
        _knownFinals.Clear();
        _shortFinalAnnounced.Clear();
        _occupantAbsentSince.Clear();
        _finalAbsentSince.Clear();
        _knownOccupantRunway.Clear();
        _knownFinalRunway.Clear();
    }

    private void ResetQueue()
    {
        _queueCandidate = 0;
        _queueConfirm = 0;
        _queueAnnounced = 0;
        _queueWasAnnounced = false;
        _departureQueue = false;
        _queueReadingForSummary = null;
        _lastQueueLog = "";
    }

    /// <summary>Proximity gate closed: the queue, the nudge, every mover state and every held "Stop" stop describing anything.</summary>
    private void ResetProximityState()
    {
        ResetQueue();
        if (_nudge.Armed) _log.Info("ev=nudge reset reason=gate");
        _nudge = NudgeState.Disarmed;
        _nudgeLeaderId = null;
        lock (_lock)
        {
            foreach (var ac in _tracked.Values)
            {
                ac.QueueMember = false;
                ac.StopSpokenUtc = null;
                ac.Mover = QueueMoverState.Initial;
                SetStopHeld(ac, false, "gate");
            }
            // The takeoff roll, the landing rollout: whatever the pilot asked about is behind them now.
            if (_watched != null) { _log.Info($"ev=watched end id={_watched.ObjectId} reason=gate"); _watched = null; }
        }
    }

    // Caller holds _lock.
    private List<(double DistFt, double GsKts, double RelBearingDeg)> GroundGeometryForPoll(DateTime now)
    {
        var fresh = now.AddMilliseconds(-FRESH_MS);
        var ownHull = OwnHull();
        double ownDirection = OwnDirection();
        var list = new List<(double, double, double)>();
        foreach (var ac in _tracked.Values)
        {
            if (!ac.OnGround || ac.LastSeenTime < fresh) continue;
            // Only what is near enough to change the answer is measured outline to outline: the fast poll
            // looks no further than FastPollRangeFt of gap, and no outline reaches 500 ft from its point.
            if (NavigationCalculator.CalculateDistance(_ownLat, _ownLon, ac.Lat, ac.Lon) * NM_TO_FEET > GroundTrafficLogic.TrackRangeFt) continue;
            double gapFt = GapFt(ownHull, _ownLat, _ownLon, _ownHeadingTrue, ac);
            // Relative to the direction of travel: pushed back, what matters is behind the tail.
            double rel = RelativeDirection.Normalize360(NavigationCalculator.CalculateBearing(_ownLat, _ownLon, ac.Lat, ac.Lon) - ownDirection);
            list.Add((gapFt, ac.GS, rel));
        }
        return list;
    }

    private void RequestSweep(DateTime now, uint radius)
    {
        if (radius != _lastRadius)
        {
            _log.Info($"ev=sweep radius={radius}");
            _lastRadius = radius;
        }
        // Each sweep has its own request id (SimConnectManager rotates over eight), and only the answer
        // to this one is credited. Nothing sent (0): nothing is outstanding, and no cycle waits for it.
        _sweepRequestId = _sim.RequestGroundTrafficData(radius);
        _sweepRequestedUtc = _sweepRequestId != 0 ? now : DateTime.MinValue;
        if (_sweepRequestId == 0) _cycle = null;
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Intake

    private void OnAiTrafficReceived(object? sender, AiTrafficDataEventArgs e)
    {
        var pos = _sim.LastKnownPosition;
        double distM = double.MaxValue;
        double ownAlt = 0;
        if (pos != null)
        {
            distM = NavigationCalculator.CalculateDistance(
                pos.Value.Latitude, pos.Value.Longitude, e.Latitude, e.Longitude) * GroundTrafficLogic.MetresPerNm;
            ownAlt = pos.Value.Altitude;
        }

        // SimConnect sometimes flags an airborne aircraft on-ground; > 500 ft above us is airborne.
        bool onGround = e.OnGround && (pos == null || e.AltitudeFt - ownAlt <= 500.0);
        bool watch, queue;
        lock (_lock) { watch = _runwayWatchActive; queue = _queueScanActive; }
        if (!GroundTrafficLogic.KeepInIntake(onGround, distM, e.GroundSpeedKnots, watch, queue)) return;

        double magVar = pos?.MagneticVariation ?? 0.0;
        var now = _utcNow();
        string? dataQuality = null, sizeLog = null;
        lock (_lock)
        {
            if (!_tracked.TryGetValue(e.ObjectId, out var ac))
            {
                ac = new TrackedGroundAircraft { ObjectId = e.ObjectId };
                _tracked[e.ObjectId] = ac;
            }
            if (ac.HasFix && now > ac.LastSeenTime)
                GroundTrafficLogic.AddToHistory(ac.History, new PositionFix(ac.Lat, ac.Lon, ac.LastSeenTime, ac.AltitudeFt));
            ac.Lat = e.Latitude;
            ac.Lon = e.Longitude;
            ac.AltitudeFt = e.AltitudeFt;
            ac.HeadingTrue = RelativeDirection.Normalize360(e.HeadingMagnetic + magVar);
            ac.OnGround = onGround;
            if (onGround) ac.LastOnGroundUtc = now;
            ac.GS = e.GroundSpeedKnots;
            ac.HasFix = true;

            // Name: rebuilt when the callsign changes, once a missing type becomes known (L3), and when the
            // installed packages have been read (again): what they declare names the type and the airline.
            bool callsignChanged = ac.Callsign != e.Callsign || ac.Name.Length == 0;
            int declaredVersion = ModelOutlines?.IndexVersion ?? 0;
            bool declaredChanged = ac.NameDeclaredVersion != declaredVersion;
            if (callsignChanged || declaredChanged || !ac.NameHasType)
            {
                string received = string.IsNullOrEmpty(e.AircraftType)
                    ? VatsimPilotDataService.GetAircraftType(e.Callsign)
                    : e.AircraftType;
                // AIG's ATC type and model are a maker and a family ("$$:Boeing", "$$:Triple 7"), which
                // spoke as "Emirates $$:Boeing": the type its title names is the one to say.
                var declared = ModelOutlines?.Declared(e.Title) ?? ("", "");
                string type = GroundTrafficLogic.NamingType(received, e.AtcModel, e.Title, declared.Icao);
                if (callsignChanged || declaredChanged || GroundTrafficLogic.NameNeedsRefresh(ac.NameHasType, type))
                {
                    string airline = GroundTrafficLogic.SpokenAirline(e.Airline, declared.AirlineCode, e.Callsign,
                        ModelOutlines != null ? ModelOutlines.AirlineName : null);
                    ac.Callsign = e.Callsign;
                    ac.Airline = airline;
                    ac.RawType = type;
                    ac.Name = GroundTrafficLogic.SpokenName(airline, e.Callsign, type);
                    ac.NameHasType = GroundTrafficLogic.SpokenType(type).Length > 0;
                    ac.NameDeclaredVersion = declaredVersion;
                }
            }
            sizeLog = ResolveHull(ac, e);
            dataQuality = CheckDataQuality(ac, now);
            ac.LastSeenTime = now;
        }
        if (sizeLog != null) _log.Info(sizeLog);
        if (dataQuality != null) _log.Info(dataQuality);
    }

    /// <summary>
    /// The aircraft's outline: measured from its installed model when the catalog has it (asked on every
    /// sample, since a model is measured in the background the first time it is seen), else from its type.
    /// Returns the log line of a change, null when nothing changed. Caller holds _lock.
    /// </summary>
    private string? ResolveHull(TrackedGroundAircraft ac, AiTrafficDataEventArgs e)
    {
        if (SizeAllTrafficAsReference) return null;
        var outline = ModelOutlines?.TryGet(e.Title);
        if (outline != null && !GroundTrafficAircraftSizes.Agrees(outline,
                GroundTrafficAircraftSizes.Resolve(string.IsNullOrEmpty(e.AircraftType) ? ac.RawType : e.AircraftType, e.AtcModel, e.Title, 0.0)))
            outline = null;
        if (outline != null)
        {
            if (ReferenceEquals(ac.Outline, outline)) return null;
            ac.Outline = outline;
            ac.Hull = AircraftHull.FromOutline(outline);
        }
        else
        {
            string type = string.IsNullOrEmpty(e.AircraftType) ? ac.RawType : e.AircraftType;
            var key = (type, e.AtcModel, e.Title, e.WingSpanFt);
            if (ac.Outline == null && ac.HullKey == key) return null;
            ac.Outline = null;
            ac.HullKey = key;
            ac.Hull = AircraftHull.FromSize(GroundTrafficAircraftSizes.Resolve(type, e.AtcModel, e.Title, e.WingSpanFt * 0.3048));
        }
        return FormattableString.Invariant(
            $"ev=size id={ac.ObjectId} name=\"{Q(ac.Name)}\" src={ac.Hull.Source} icao={ac.Hull.Icao} nose={ac.Hull.NoseM:0.0} tail={ac.Hull.TailM:0.0} halfSpan={ac.Hull.HalfSpanM:0.0} title=\"{Q(e.Title)}\"");
    }

    /// <summary>The own aircraft's outline as the rules see it (tests).</summary>
    internal AircraftHull OwnHullForHarness() { lock (_lock) return OwnHull(); }

    /// <summary>The own aircraft's outline, resolved again when its title, type or wing span changes and until its model is measured.</summary>
    private AircraftHull OwnHull()
    {
        (string Title, string IcaoType, double WingSpanFt) key;
        try { key = OwnAircraftProvider?.Invoke() ?? default; }
        catch (Exception) { key = default; }
        key = (key.Title ?? "", key.IcaoType ?? "", key.WingSpanFt);
        if (_ownHullResolved && key == _ownHullKey && _ownHull.Source == AircraftHullSource.Model) return _ownHull;
        var outline = key.Title.Length > 0 ? ModelOutlines?.TryGet(key.Title) : null;
        // Held against the type's PUBLISHED size, never the span the flight model reports: that figure is
        // a number its author typed (the PMDG 777's says 62.7 m for a wing of 64.7), and a measured
        // outline is the better evidence of the two.
        if (outline != null && !GroundTrafficAircraftSizes.Agrees(outline,
                GroundTrafficAircraftSizes.Resolve(key.IcaoType, null, key.Title, 0.0)))
            outline = null;
        if (outline == null && _ownHullResolved && key == _ownHullKey) return _ownHull;
        var hull = outline != null
            ? AircraftHull.FromOutline(outline)
            : key == default ? AircraftHull.Default
            : AircraftHull.FromSize(GroundTrafficAircraftSizes.ResolveOwn(key.IcaoType, key.Title, key.WingSpanFt * 0.3048));
        _ownHullKey = key;
        _ownHullResolved = true;
        _ownHull = hull;
        _log.Info(FormattableString.Invariant(
            $"ev=own-size src={hull.Source} icao={hull.Icao} nose={hull.NoseM:0.0} tail={hull.TailM:0.0} halfSpan={hull.HalfSpanM:0.0} title=\"{Q(key.Title)}\""));
        return hull;
    }

    /// <summary>
    /// The gap to an aircraft in feet: between its nearest point and the own aircraft's
    /// (<see cref="GroundTrafficLogic.HullGapM"/>). What every spoken distance and the zones read.
    /// </summary>
    private static double GapFt(AircraftHull ownHull, double ownLat, double ownLon, double ownHeadingTrue, TrackedGroundAircraft ac)
    {
        var (rx, ry) = GroundTrafficLogic.ToLocal(ownLat, ownLon, ac.Lat, ac.Lon);
        return GroundTrafficLogic.HullGapM(ownHull, ownHeadingTrue, ac.Hull, ac.HeadingTrue, rx, ry) * FEET_PER_METRE;
    }

    /// <summary>
    /// Once per aircraft: its REPORTED ground speed disagrees with the speed its positions imply by
    /// more than 5 kt on three consecutive samples. This is the sim-session check for traffic injected
    /// by other programs (e.g. SayIntentions) whose speed data may not be the sim's own — every speed
    /// rule (queue, "is moving", converging, "rolling") trusts it. Caller holds _lock.
    /// </summary>
    private static string? CheckDataQuality(TrackedGroundAircraft ac, DateTime now)
    {
        if (ac.DataQualityLogged
            || GroundTrafficLogic.NewestSampleAged(ac.History, now, 0.5, 5.0) is not { } p) return null;
        double dt = (now - p.Utc).TotalSeconds;
        var (dx, dy) = GroundTrafficLogic.ToLocal(p.Lat, p.Lon, ac.Lat, ac.Lon);
        double derivedKts = Math.Sqrt(dx * dx + dy * dy) / dt / 0.514444;
        ac.SpeedMismatchCount = Math.Abs(derivedKts - ac.GS) > 5.0 ? ac.SpeedMismatchCount + 1 : 0;
        if (ac.SpeedMismatchCount < 3) return null;
        ac.DataQualityLogged = true;
        return FormattableString.Invariant(
            $"ev=data-quality id={ac.ObjectId} name=\"{Q(ac.Name)}\" reportedGs={ac.GS:0.0} derivedGs={derivedKts:0.0} onGround={(ac.OnGround ? 1 : 0)}");
    }

    // Caller holds _lock. The previous position goes into the own track before the new one replaces it.
    private void StoreOwnPosition(double lat, double lon, double headingTrue, double gsKts, double altFt)
    {
        var now = _utcNow();
        if (_positionValid && now > _ownFixUtc)
            GroundTrafficLogic.AddToHistory(_ownHistory, new PositionFix(_ownLat, _ownLon, _ownFixUtc));
        _ownLat = lat;
        _ownLon = lon;
        _ownHeadingTrue = headingTrue;
        _ownGS = gsKts;
        _ownAltFt = altFt;
        _ownFixUtc = now;
        _positionValid = true;
    }

    /// <summary>
    /// The direction the own aircraft is travelling: its nose heading, unless its track shows it moving
    /// tail-first (a pushback, a tug), when it is the track (<see cref="GroundTrafficLogic.EffectiveDirection"/>,
    /// the rule a traffic aircraft's own pushback is read by). The simulator gives the monitor only a
    /// heading and an unsigned ground speed: read nose-first, an aircraft pushed back toward traffic was
    /// "moving away" from it, and what it was backing into lay outside the arc "Slow down" and "Stop"
    /// are given for. Caller holds _lock.
    /// </summary>
    private double OwnDirection()
    {
        var cur = new PositionFix(_ownLat, _ownLon, _ownFixUtc);
        const double min = GroundTrafficLogic.OwnReversingMinMoveM;
        var anchor = GroundTrafficLogic.TrackAnchor(_ownHistory, cur, min);
        double direction = GroundTrafficLogic.EffectiveDirection(_ownHeadingTrue, _ownGS, anchor, cur, min);
        // Stopped, the aircraft keeps the direction it last moved in: a pushback that has stopped is still
        // a pushback, and what is behind the tail is still what is in its way. Read as nose-first the
        // moment it stopped, the 777 it had just been told to stop for was "clear" (OMDB, 2026-11-26).
        bool moving = anchor != null && _ownGS >= GroundTrafficLogic.ReversingMinGsKts;
        if (moving)
        {
            bool reversed = direction != _ownHeadingTrue;
            if (reversed) _ownReversedMoveUtc = _ownFixUtc;
            if (reversed != _ownReversed)
            {
                _ownReversed = reversed;
                // The way the pilot is going has changed: a "Stop" given for the other way is over, unanswered.
                foreach (var ac in _tracked.Values) ac.StopSpokenUtc = null;
            }
            return direction;
        }
        return _ownReversed ? RelativeDirection.Normalize360(_ownHeadingTrue + 180.0) : _ownHeadingTrue;
    }

    // Caller holds _lock.
    private static PositionFix CurrentFix(TrackedGroundAircraft ac) => new(ac.Lat, ac.Lon, ac.LastSeenTime, ac.AltitudeFt);

    // Caller holds _lock.
    private static double Direction(TrackedGroundAircraft ac)
    {
        var cur = CurrentFix(ac);
        return GroundTrafficLogic.EffectiveDirection(ac.HeadingTrue, ac.GS, GroundTrafficLogic.TrackAnchor(ac.History, cur), cur);
    }

    private void PruneStaleAircraft()
    {
        lock (_lock)
        {
            var now = _utcNow();
            var cutoff = now.AddMilliseconds(-PRUNE_AGE_MS);
            // A "Stop" is answered once [TRF-14], and in a pause nothing is: an aircraft it was said for is kept until the
            // pause has been over for as long as any other is kept unseen.
            if (PausedCheck?.Invoke() == true) _lastPausedUtc = now;
            bool keepStopped = _lastPausedUtc >= cutoff;
            var stale = _tracked.Where(kv => kv.Value.LastSeenTime < cutoff && !(keepStopped && kv.Value.StopSpokenUtc != null))
                                 .Select(kv => kv.Key).ToList();
            foreach (var id in stale) _tracked.Remove(id);
        }
    }

    private void OnGroundTrafficSweepCompleted(object? sender, GroundTrafficSweepEventArgs e)
    {
        // This event is raised ONLY for our own sweeps (PR #247 review L5), each under its own request
        // id. A sweep given up as lost (SWEEP_STALE_MS) can still complete later: its radius, intake and
        // cycle were an older tick's, so it credits no readiness, evaluates nothing and completes no
        // summary (the Alt+G summary has its own timeout). Only the outstanding one, requested at
        // _sweepRequestedUtc, counts.
        if (e.RequestId != _sweepRequestId)
        {
            _log.Info($"ev=sweep stale id={e.RequestId}");
            return;
        }
        _sweepRequestId = 0;
        if (_sweepRequestedUtc != DateTime.MinValue) _lastCompletedSweepRequestedUtc = _sweepRequestedUtc;
        _sweepRequestedUtc = DateTime.MinValue;
        var cycle = _cycle;
        _cycle = null;

        // The pilot-requested summary wins this completion; the alerts are re-evaluated on the next
        // sweep, and only a safety callout may interrupt the summary (TrafficSpeechPolicy).
        if (CompleteSummaryAnnounce()) return;
        if (cycle == null) return;

        bool live = Live();
        bool proximity = cycle.Proximity && live && ProximityGateOpen();
        bool watchGate = cycle.WatchGate && live && WatchGateOpen();
        if (!proximity && !watchGate) return;
        try { EvaluateAlerts(cycle.Ctx, cycle.Watch, proximity, watchGate && cycle.Watch.Key == _watchKey); }
        catch (Exception ex) { _log.Warn($"Evaluate error: {ex}"); }
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Evaluation (UI thread)

    private void EvaluateAlerts(GroundTrafficRouteContext? ctx, RunwayWatch watch, bool proximity, bool runwayWatch)
    {
        var candidates = new List<TrafficCallout>();
        var now = _utcNow();
        lock (_lock)
        {
            if (!_positionValid) return;
            bool useMetres = SettingsManager.Current.GroundTrafficUseMetres;
            if (proximity) EvaluateProximity(ctx, useMetres, now, candidates);
            if (runwayWatch && watch.IsActive) EvaluateRunwayWatch(ctx, watch, useMetres, now, candidates);
        }
        FilterForFastLandingExit(candidates);
        if (_idleMode) candidates.RemoveAll(c => !TrafficSpeechPolicy.SpeaksWhileIdle(c.Kind));
        HoldWhilePaused(candidates);
        Speak(candidates, now);
    }

    /// <summary>
    /// While the simulator is paused, drops every candidate but the answer to the pilot's own request, unspoken and so not
    /// latched. Logged once when it starts and once, with the number of lines it held back, when it ends.
    /// </summary>
    private void HoldWhilePaused(List<TrafficCallout> candidates)
    {
        bool paused = PausedCheck?.Invoke() == true;
        if (paused != _pauseHoldActive)
        {
            _log.Info(paused ? "ev=pause-hold start" : $"ev=pause-hold end held={_pauseHoldDropped}");
            _pauseHoldActive = paused;
            _pauseHoldDropped = 0;
        }
        if (paused) _pauseHoldDropped += candidates.RemoveAll(c => !c.Answers);
    }

    /// <summary>
    /// On the landing exit above taxi speed, drops every candidate but <see cref="TrafficSpeechPolicy.SpeaksOnFastLandingExit"/>
    /// lines before planning - unspoken, so not latched. Logged once when the filter starts and once, with
    /// the number of lines it held back, when it ends: never per evaluation.
    /// </summary>
    private void FilterForFastLandingExit(List<TrafficCallout> candidates)
    {
        bool active = LandingExitWarningsOnlyCheck?.Invoke() == true;
        if (active != _exitFilterActive)
        {
            _log.Info(active
                ? "ev=exit-filter start"
                : $"ev=exit-filter end held={_exitFilterDropped}");
            _exitFilterActive = active;
            _exitFilterDropped = 0;
        }
        if (active)
            _exitFilterDropped += candidates.RemoveAll(c => !TrafficSpeechPolicy.SpeaksOnFastLandingExit(c.Kind));
    }

    /// <summary>
    /// Speaks what <see cref="TrafficSpeechPolicy"/> plans: at most one interrupt (safety callouts
    /// only), at most one alert line, every informational line — and commits each line's one-shot
    /// state ONLY when it is actually spoken.
    /// </summary>
    private void Speak(List<TrafficCallout> candidates, DateTime now)
    {
        var plan = TrafficSpeechPolicy.Plan(candidates, now, _lastAlertLineUtc, _announcer.Suppressed,
            _lastInterruptKind, _lastInterruptUtc);
        if (plan.Interrupt is { } interrupt)
        {
            lock (_lock) interrupt.OnEmitted();
            _announcer.AnnounceImmediate(interrupt.Message);
            _lastInterruptKind = interrupt.Kind;
            _lastInterruptUtc = now;
            _log.Info($"ev=speak kind={interrupt.Kind} interrupt=1 text=\"{Q(interrupt.Message)}\"");
        }
        if (plan.Alert is { } alert)
        {
            lock (_lock) alert.OnEmitted();
            _announcer.Announce(alert.Message);
            _lastAlertLineUtc = now;
            _log.Info($"ev=speak kind={alert.Kind} interrupt=0 text=\"{Q(alert.Message)}\"");
        }
        foreach (var info in plan.Info)
        {
            lock (_lock) info.OnEmitted();
            _announcer.Announce(info.Message);
            _log.Info($"ev=speak kind={info.Kind} interrupt=0 text=\"{Q(info.Message)}\"");
        }
    }

    // Caller holds _lock.
    private void EvaluateProximity(GroundTrafficRouteContext? ctx, bool useMetres, DateTime now, List<TrafficCallout> candidates)
    {
        double ownLat = _ownLat, ownLon = _ownLon, ownHdg = _ownHeadingTrue, ownGS = _ownGS;
        // Where the aircraft is GOING, which is not where its nose points while it is pushed back: the
        // closing speeds, the closest approach and the arc "Slow down" and "Stop" are given for all follow
        // the direction of travel. What is SPOKEN stays relative to the nose ("behind", "to the left").
        double ownDir = OwnDirection();
        bool reversing = ownDir != ownHdg;
        var (ownVx, ownVy) = GroundTrafficLogic.Velocity(ownDir, ownGS);
        var ownHull = OwnHull();

        // Own aircraft's place on its route (null when off it or no route).
        var route = ctx?.RouteAhead ?? Array.Empty<GroundTrafficRoutePoint>();
        var ownProj = GroundTrafficLogic.ProjectOntoRoute(route, ownLat, ownLon);
        bool haveRoute = ownProj is { } op && op.LateralMetres <= OWN_ROUTE_MAX_LATERAL_M;
        double ownRouteM = haveRoute ? ownProj!.Value.RouteMetres : 0.0;
        bool queueRoute = ctx is { IsQueueRoute: true };

        var fresh = now.AddMilliseconds(-FRESH_MS);
        var views = new List<TrafficView>();
        // The queue's own inputs, built directly (no placeholder views with a fake "dead ahead").
        var queueCandidates = new List<GroundTrafficLogic.QueueCandidate>();
        foreach (var ac in _tracked.Values)
        {
            if (!ac.OnGround || ac.LastSeenTime < fresh || ac.GS > GroundTrafficLogic.MaxTaxiGsKts) continue;
            double distFt = NavigationCalculator.CalculateDistance(ownLat, ownLon, ac.Lat, ac.Lon) * NM_TO_FEET;
            double direction = Direction(ac);
            RouteProjection? proj = haveRoute ? GroundTrafficLogic.ProjectOntoRoute(route, ac.Lat, ac.Lon) : null;
            double aheadM = proj is { } pj ? pj.RouteMetres - ownRouteM : double.NaN;

            if (queueRoute && proj is { } qp && distFt / FEET_PER_METRE <= GroundTrafficLogic.QueueScanM)
            {
                var candidate = new GroundTrafficLogic.QueueCandidate(
                    aheadM, qp.LateralMetres, ac.GS, direction, qp.SegmentBearingDeg, ac.QueueMember);
                ac.QueueMember = GroundTrafficLogic.QualifiesForQueue(candidate);
                queueCandidates.Add(candidate);
            }
            else ac.QueueMember = false;

            if (distFt > GroundTrafficLogic.TrackRangeFt)
            {
                ac.CurrentZone = GroundZone.None;
                ac.PreviousDistance = double.MaxValue;
                ac.PreviousAheadM = double.NaN;
                ac.AheadSamples.Clear();
                SetStopHeld(ac, false, "far");
                continue;
            }

            double rel = RelativeDirection.Normalize360(NavigationCalculator.CalculateBearing(ownLat, ownLon, ac.Lat, ac.Lon) - ownHdg);
            var (rx, ry) = GroundTrafficLogic.ToLocal(ownLat, ownLon, ac.Lat, ac.Lon);
            var (tvx, tvy) = GroundTrafficLogic.Velocity(direction, ac.GS);
            var (tcpa, _) = GroundTrafficLogic.ClosestApproach(rx, ry, tvx - ownVx, tvy - ownVy);
            // What matters at closest approach is the gap between the two outlines there, not between
            // the two reported points.
            double dcpa = GroundTrafficLogic.HullGapM(ownHull, ownHdg, ac.Hull, ac.HeadingTrue,
                rx + (tvx - ownVx) * tcpa, ry + (tvy - ownVy) * tcpa);
            double openingMps = GroundTrafficLogic.OpeningSpeedMps(rx, ry, tvx - ownVx, tvy - ownVy);
            var motion = GroundTrafficLogic.ClassifyMotion(ownHdg, direction, ac.GS, rel);
            bool onRouteAhead = proj is { } p2 && p2.LateralMetres <= ON_ROUTE_LATERAL_M && aheadM >= ROUTE_ALERT_MIN_AHEAD_M;
            // Near the route: its OUTLINE comes within the pass clearance of the strip the own wings sweep
            // along it. Until 2026-11-26 its reported point within 60 m of the route line, whatever the two
            // aircraft measured: an A320 on a parallel taxiway 44 m away was in an A320's way, and the
            // nose of one holding 36 m from the line was not in an A350's.
            double passClearanceM = GroundTrafficLogic.PassClearanceM(ownHull.HalfSpanM * 2.0, ac.Hull.HalfSpanM * 2.0);
            double routeClearanceM = proj is { } p3 && p3.LateralMetres <= NEAR_ROUTE_SCAN_M
                ? GroundTrafficLogic.RouteClearanceM(route, ac.Hull, ac.HeadingTrue, ac.Lat, ac.Lon, p3.RouteMetres, ownHull.HalfSpanM)
                : double.MaxValue;
            // That strip is measured along the route LINE. A pilot who is off the line toward this aircraft
            // sweeps one that much nearer it, so what the wing would then REACH is in the way too: the
            // clearance used up, not merely reduced, or a pilot a metre off the line had every stand in it.
            double towardM = proj is { } p6 && ownProj is { } mine ? GroundTrafficLogic.OwnOffsetTowardM(mine, ownDir, p6) : 0.0;
            bool nearRoute = aheadM >= -20.0 && (routeClearanceM < passClearanceM || routeClearanceM - towardM < 0.0);
            RouteRelativeMotion? routeMotion = proj is { } p4
                ? GroundTrafficLogic.ClassifyAlongRoute(direction, ac.GS, p4.SegmentBearingDeg)
                : null;
            double gapFt = GapFt(ownHull, ownLat, ownLon, ownHdg, ac);
            double relTravel = reversing ? RelativeDirection.Normalize360(rel + ownHdg - ownDir) : rel;
            // How fast the traffic itself is coming at the pilot (m/s along the line between them, never
            // negative): what its own motion takes off the gap, whatever the pilot does.
            double range = Math.Sqrt(rx * rx + ry * ry);
            double itsAlongMps = range < 1.0 ? 0.0 : (rx * tvx + ry * tvy) / range;      // + away from the pilot
            double itsClosingMps = Math.Max(0.0, -itsAlongMps);
            double itsRecedingKts = ac.GS >= GroundTrafficLogic.MovingTrafficKts ? Math.Max(0.0, itsAlongMps) / GroundTrafficLogic.KtsToMps : 0.0;
            // With a route to follow the path is the route: what will be reached is what is near it, and
            // traffic passes clear when it moves along the route's own line, clear of the swept strip.
            // With none (pushed back, or off the route) the path is the straight line of travel, and the
            // closest approach along it is the pass.
            bool straight = reversing || !haveRoute;
            bool inPath = straight ? tcpa > 0.0 && dcpa < passClearanceM : nearRoute;
            bool passesClear = straight
                ? GroundTrafficLogic.PassesClear(ac.GS, direction - ownDir, dcpa, passClearanceM)
                : proj is { } p5 && GroundTrafficLogic.PassesClear(ac.GS, direction - p5.SegmentBearingDeg, routeClearanceM, passClearanceM);
            // "Head-on" is traffic coming AT the pilot; one that passes clear on the parallel taxiway is
            // "opposite direction", off to one side.
            if (passesClear && motion == TrafficMotion.HeadOn) motion = TrafficMotion.OppositeDirection;
            views.Add(new TrafficView(ac, distFt, rel, tcpa, dcpa, motion, proj, aheadM, onRouteAhead, routeMotion,
                openingMps, gapFt, relTravel, itsClosingMps, inPath, passesClear, passClearanceM, itsRecedingKts));
        }

        // Speed-based zone boundaries, in feet of gap.
        double lead = ZoneLeadFt(ownGS);
        double warnGapFt  = WARNING_GAP_FT  + lead;
        double cautGapFt  = CAUTION_GAP_FT  + lead;
        double awareGapFt = Math.Max(AWARENESS_GAP_FT, cautGapFt + 150.0);

        EvaluateQueueMovement(ctx, views, ownLat, ownLon, ownGS, useMetres, now, candidates);

        // The traffic the pilot would reach FIRST on the route ahead. Aircraft queued beyond it cannot be
        // reached without passing it, so they are not called on their own — only "Stop" still speaks for
        // one — and the queue position covers them (PR #247 author's fix: a three-aircraft queue was
        // announced as three "on your route" calls, then three "Slow down"s, each cutting off the last).
        // Only traffic stopped on the route or moving along it can be the first — one merely crossing it
        // hid the stopped aircraft beyond it — and head-on traffic is never queued behind it (PR #247
        // integration review Q3).
        double? firstOnRouteM = GroundTrafficLogic.FirstOnRouteAheadM(views.Select(v => (v.OnRouteAhead, v.AheadM, v.RouteMotion)));
        // The aircraft "Slow down" or "Stop" is due for in this evaluation (EvaluateWatched).
        var alarmed = new HashSet<uint>();

        foreach (var v in views)
        {
            var ac = v.Ac;
            string name = Capitalise(ac.Name);
            string distStr = FormatDistance(v.GapFt, useMetres);
            string dir = GroundTrafficLogic.DescribeDirection(v.Rel);
            bool behindFirst = GroundTrafficLogic.IsQueuedBehindFirst(v.OnRouteAhead, v.AheadM, firstOnRouteM, v.RouteMotion);

            // ── Converging (closest point of approach) ──
            bool movingTraffic = ac.GS >= GroundTrafficLogic.MovingTrafficKts;
            bool conflict = movingTraffic && !v.PassesClear && v.Dcpa < CONFLICT_DCPA_M
                            && v.Tcpa >= CONFLICT_MIN_TCPA_S && v.Tcpa <= CONFLICT_MAX_TCPA_S;
            if (!conflict && (v.Dcpa > CONFLICT_REARM_DCPA_M || v.Tcpa <= 0.0))
                ac.ConflictAlertArmed = true;
            if (conflict && ac.ConflictAlertArmed && !v.OnRouteAhead
                && ac.CurrentZone < GroundZone.Caution
                && GroundTrafficLogic.ConvergingAllowed(v.RelTravel, ownGS))
            {
                int secs = Math.Max(5, (int)(Math.Round(v.Tcpa / 5.0) * 5));
                candidates.Add(new TrafficCallout(TrafficCalloutKind.Converging, v.GapFt,
                    $"{name} converging {GroundTrafficLogic.DescribeSide(v.Rel)}, about {secs} seconds.",
                    () => { ac.ConflictAlertArmed = false; ac.LastAlertTime = now; }));
            }

            // ── On the route ahead ──
            if (v.Proj is { } proj && (proj.LateralMetres > OFF_ROUTE_REARM_M || v.AheadM < 0))
                ac.RouteAlertArmed = true;
            bool pullingAway = v.RouteMotion == RouteRelativeMotion.Along && ac.GS >= ownGS + 3.0;
            bool comingAtUs = v.RouteMotion == RouteRelativeMotion.Toward;
            if (v.OnRouteAhead && !behindFirst && ac.RouteAlertArmed && !pullingAway
                && v.AheadM <= ROUTE_ALERT_MAX_AHEAD_M
                && (ownGS >= SLOW_DOWN_GS_KTS || comingAtUs)
                && ac.CurrentZone < GroundZone.Caution
                && ac.ObjectId != _watched?.ObjectId)        // the aircraft the pilot asked about has its own lines
            {
                string taxiway = v.Proj!.Value.Taxiway;
                string on = string.IsNullOrWhiteSpace(taxiway) ? "" : $", taxiway {taxiway}";
                string motion = v.RouteMotion switch
                {
                    RouteRelativeMotion.Stopped => "stopped",
                    RouteRelativeMotion.Along => "same direction",
                    RouteRelativeMotion.Toward => "coming toward you",
                    _ => "crossing",
                };
                // Along the route, from the own nose to the part of it that faces back down the route.
                double aheadGapM = Math.Max(0.0, v.AheadM - ownHull.NoseM
                    - ac.Hull.ExtentToward(v.Proj!.Value.SegmentBearingDeg + 180.0 - ac.HeadingTrue));
                candidates.Add(new TrafficCallout(TrafficCalloutKind.OnRoute, v.GapFt,
                    $"{name} on your route{on}, {FormatDistance(aheadGapM * FEET_PER_METRE, useMetres)} ahead, {motion}.",
                    () => { ac.RouteAlertArmed = false; ac.LastAlertTime = now; }));
            }

            // ── Proximity zones ──
            double prevDist = ac.PreviousDistance;
            DateTime prevUtc = ac.PreviousDistanceUtc;
            ac.PreviousDistance = v.DistFt;
            ac.PreviousDistanceUtc = now;
            // Its lead along the route at the previous evaluation, kept only while it was on the route ahead.
            double prevAheadM = ac.PreviousAheadM;
            DateTime prevAheadUtc = ac.PreviousAheadUtc;
            ac.PreviousAheadM = v.OnRouteAhead ? v.AheadM : double.NaN;
            ac.PreviousAheadUtc = now;
            // The lead's rate over a few seconds rides over the pilot's own one-sample projection jitter in a
            // turn (GroundTrafficLogic.LeadRateMps); null until it spans enough, and off the route ahead.
            if (v.OnRouteAhead) GroundTrafficLogic.AddLeadSample(ac.AheadSamples, now, v.AheadM);
            else ac.AheadSamples.Clear();
            double? leadRateMps = GroundTrafficLogic.LeadRateMps(ac.AheadSamples);
            // Opening is judged from the distance between two evaluations (a RATE, R8) and — PR #247
            // author's fix — from motion: the relative velocity, and for traffic on the route ahead its
            // growing lead ALONG the route (through a bend the straight-line gap is the wrong measure). The
            // rate needs a previous evaluation, so a pilot creeping up behind a departing aircraft heard
            // "Stop, … very close" on the first evaluation that saw it pulling away.
            bool leadGrowing = (v.OnRouteAhead && GroundTrafficLogic.IsLeadGrowing(prevAheadM, prevAheadUtc, v.AheadM, now))
                               || leadRateMps >= GroundTrafficLogic.MovingAwayMinOpeningMps;
            bool openingNow = GroundTrafficLogic.IsMovingAway(prevDist, prevUtc, v.DistFt, now)
                              || GroundTrafficLogic.IsOpeningByMotion(ac.GS, v.OpeningMps, leadGrowing);
            // A "Stop" withheld because the traffic was opening stays HELD while it keeps moving and is not
            // closing on the pilot (PR #247 integration review Q2): following a departing leader, catching up
            // to its speed brought the opening under 1 m/s and drew "Stop" with the gap still growing. Never
            // inside GroundTrafficLogic.StopHoldFloorFt, though (PR #247 integration review R1): a pilot
            // closing more slowly than the release speed on a leader still moving at 3 kt or more was
            // otherwise never warned, however close it got.
            // For traffic on the route ahead a held "Stop" is released only when BOTH the straight-line gap
            // AND its lead along the route (over a few seconds) are closing: round a bend the straight-line
            // gap closes while the leader pulls away along the route, and a leader that has run past the end
            // of our route reads a shrinking lead while the real gap opens. A pilot genuinely catching it up
            // closes on both, and the StopHoldFloorFt floor still releases the hold whatever either says.
            double holdOpeningMps = leadRateMps is double lr ? Math.Max(lr, v.OpeningMps) : v.OpeningMps;
            bool movingAway = GroundTrafficLogic.IsMovingAwayOrHeld(openingNow, ac.StopHeldWhileOpening, ac.GS, holdOpeningMps, v.GapFt);
            if (!movingAway)
                SetStopHeld(ac, false, v.GapFt <= GroundTrafficLogic.StopHoldFloorFt ? "close"
                    : ac.GS < GroundTrafficLogic.MovingTrafficKts ? "stopped" : "closing");

            // ── "Clear of …": the aircraft "Stop" was said for is out of the way ──
            // Every "Stop" is answered once: by this, or by "… ahead is moving" for the aircraft ahead in a
            // line. Until 2026-11 a pilot stopped for crossing traffic, or pushed back toward an aircraft
            // that then taxied on, heard nothing more and had to ask (Alt+G) whether it had gone.
            if (ac.StopSpokenUtc is { } stopUtc)
            {
                bool inArc = v.RelTravel <= GroundTrafficLogic.ForwardArcDeg || v.RelTravel >= 360.0 - GroundTrafficLogic.ForwardArcDeg;
                // Not while it is dead ahead within the queue watch's reach: there "… ahead is moving" is
                // its answer, and the two said the same thing three seconds apart.
                if ((now - stopUtc).TotalSeconds >= GroundTrafficLogic.ClearMinSecondsAfterStop
                    && !GroundTrafficLogic.IsInQueueCone(v.GapFt, v.Rel)
                    && GroundTrafficLogic.IsClearOf(inArc, ac.GS, v.OpeningMps, v.GapFt, cautGapFt))
                    candidates.Add(new TrafficCallout(TrafficCalloutKind.Clear, v.GapFt, $"Clear of {GroundTrafficLogic.ClearOfName(ac.Name)}.",
                        () => { ac.StopSpokenUtc = null; ac.LastAlertTime = now; }));
            }

            bool deadAhead = v.RelTravel <= GroundTrafficLogic.QueueAheadConeDeg || v.RelTravel >= 360.0 - GroundTrafficLogic.QueueAheadConeDeg;
            bool inTheWay = v.InPath || deadAhead;
            // The lead is worked out from the pilot's own speed, as against a parked aircraft. The traffic's
            // own motion changes the room needed ([TRF-15]):
            // - coming at the pilot (head-on along the taxiway, or closing from the side) it takes room off
            //   the gap as well, so the seconds of lead are given for ITS closing speed too: two aircraft
            //   meeting at 10 kt each had "Stop" with half the time a parked aircraft leaves. Only for one
            //   whose closest approach is a near one (ThreatDcpaM) and that does not simply pass beside;
            // - moving away (the aircraft being followed) it needs less: the lead against it is the
            //   following distance, so "follow the 737" at 80 m and 15 kt is not "Stop".
            bool comingAtThePilot = ac.GS >= GroundTrafficLogic.MovingTrafficKts && v.Tcpa > 0.0
                && !v.PassesClear && v.Dcpa <= GroundTrafficLogic.ThreatDcpaM;
            double itsLeadFt = v.ItsRecedingKts > 0.0 ? GroundTrafficLogic.ZoneLeadFt(ownGS, ZONE_LEAD_SEC, v.ItsRecedingKts) - lead
                             : comingAtThePilot ? v.ItsClosingMps * ZONE_LEAD_SEC * FEET_PER_METRE
                             : 0.0;
            double warnGapHere = (inTheWay ? STOP_BEHIND_GAP_FT + lead : warnGapFt) + itsLeadFt;
            GroundZone newZone;
            if (v.GapFt > awareGapFt + itsLeadFt)        newZone = GroundZone.None;
            else if (v.GapFt <= warnGapHere)             newZone = GroundZone.Warning;
            else if (v.GapFt <= cautGapFt + itsLeadFt)   newZone = GroundZone.Caution;
            else                                         newZone = GroundZone.Awareness;

            if (newZone == GroundZone.None) { ac.CurrentZone = GroundZone.None; SetStopHeld(ac, false, "far"); continue; }

            // Queued beyond the first aircraft on the route: silent unless it is very close — "Stop" still
            // speaks, never withheld (GroundTrafficLogic.WithholdsZoneBehindFirst). The zone is recorded, as
            // every withheld non-Warning zone is.
            if (GroundTrafficLogic.WithholdsZoneBehindFirst(behindFirst, newZone)) { ac.CurrentZone = newZone; continue; }

            // Caution/Warning only for traffic in the forward arc. The withheld zone is recorded by the same rule
            // as every other withheld escalation — never a WARNING (PR #247 integration review Q5): recorded,
            // "Stop" for an aircraft very close behind the pilot was swallowed for good once the pilot turned
            // to face it, since Warning was no longer an escalation.
            // "Forward" is the direction of travel: pushed back, it is the arc behind the tail.
            bool inForwardArc = v.RelTravel <= GroundTrafficLogic.ForwardArcDeg || v.RelTravel >= 360.0 - GroundTrafficLogic.ForwardArcDeg;
            if (!inForwardArc && newZone >= GroundZone.Caution)
            {
                ac.CurrentZone = GroundTrafficLogic.ZoneToRecordWhenWithheld(newZone, ac.CurrentZone);
                continue;
            }

            // "Slow down"/"Stop" need a real threat (GroundTrafficLogic.IsRouteThreat): traffic in the path,
            // closer than aircraft are ever meant to pass (PassClearanceM), or MOVING on a predicted
            // collision course. With a route the path is the route — a parked aircraft's straight-line
            // closest approach assumes the pilot keeps going straight, which the route may not (PR #247
            // author's fix). Pushed back or off the route, the aircraft follows no route and the path is the
            // straight line it moves along. Traffic merely beside the path drops to an awareness ping — it
            // can still escalate later if it becomes a threat.
            // Very close: nearer than aircraft are meant to pass; or, straight in front of the way the
            // aircraft moves, inside the fixed Warning gap whatever the route says (a pilot who misses a
            // bend rolls at the aircraft parked beyond it, PR #247 integration review P5).
            bool veryClose = v.GapFt < v.PassClearanceM * FEET_PER_METRE || (deadAhead && v.GapFt <= WARNING_GAP_FT);
            if (newZone >= GroundZone.Caution
                && !GroundTrafficLogic.IsRouteThreat(v.InPath || (reversing && deadAhead), v.Dcpa, v.Tcpa, ac.GS, veryClose, v.PassesClear))
                newZone = GroundZone.Awareness;

            // Moving away: nothing is said, and the zone is recorded by the same rule as any other withheld
            // escalation — a withheld WARNING is not recorded. Recorded, a "Stop" withheld while the traffic
            // pulled away inside the Warning distance was swallowed for good if it then stopped there, since
            // Warning would no longer be an escalation; with the motion signals above moving-away fires on
            // the first evaluation that sees traffic opening, which made that the common case. A withheld
            // Warning escalation is HELD until the traffic stops, the pilot closes on it or the gap reaches
            // StopHoldFloorFt (above); here, a zone below Warning releases it, since no "Stop" is due there.
            if (movingAway)
            {
                SetStopHeld(ac, GroundTrafficLogic.StopHeldAfterMovingAway(newZone, ac.CurrentZone, ac.StopHeldWhileOpening),
                    "zone", v.GapFt);
                ac.CurrentZone = GroundTrafficLogic.ZoneToRecordWhenWithheld(newZone, ac.CurrentZone);
                continue;
            }
            if (!GroundTrafficLogic.ShouldAnnounceEscalation(newZone, ac.CurrentZone, ac.LastSpokenZone,
                    ac.LastAlertTime, now, v.GapFt, ac.LastSpokenZoneDistFt))
            {
                // A withheld WARNING escalation is not recorded: it is judged again next evaluation, so
                // "Stop" speaks once the aircraft has closed by EscalationReclosureFt or the window has
                // passed, instead of being swallowed for good (PR #247 B1 review I3). Everything else
                // withheld — a de-escalation, a Caution re-entry, an Awareness ping — is recorded
                // silently (R8; PR #247 B2 review).
                ac.CurrentZone = GroundTrafficLogic.ZoneToRecordWhenWithheld(newZone, ac.CurrentZone);
                continue;
            }

            string motionPart = v.Motion == TrafficMotion.Stopped
                ? ", stopped" : $", {GroundTrafficLogic.DescribeMotion(v.Motion)}";
            TrafficCalloutKind kind;
            string announcement;
            if (newZone == GroundZone.Warning)
            {
                kind = TrafficCalloutKind.Warning;
                announcement = $"Stop, {ac.Name} very close, {dir}, {distStr}.";
            }
            else if (newZone == GroundZone.Caution && ownGS >= SLOW_DOWN_GS_KTS)
            {
                kind = TrafficCalloutKind.Caution;
                announcement = $"Slow down, {ac.Name} {dir}, {distStr}.";
            }
            else
            {
                // An aircraft parked on a stand is scenery to a taxiing pilot, as it is to one who can see
                // it: no awareness line (it is in the Alt+G summary, and it is "Slow down" and "Stop" above
                // the moment it is in the way). The aircraft the pilot asked about has its own lines.
                if (ParkedOnStand(ac, ctx) || ac.ObjectId == _watched?.ObjectId)
                {
                    // Recorded as Awareness at most. A pilot below SLOW_DOWN_GS_KTS gets this line for a
                    // Caution too; recorded as Caution with nothing said, "Slow down" was no longer an
                    // escalation once the pilot rolled at a tail in the way ([TRF-20]).
                    ac.CurrentZone = GroundZone.Awareness;
                    continue;
                }
                kind = TrafficCalloutKind.Awareness;
                announcement = $"{name}, {dir}, {distStr}{motionPart}.";
            }
            if (kind != TrafficCalloutKind.Awareness) alarmed.Add(ac.ObjectId);
            var zone = newZone;
            double zoneDistFt = v.GapFt;
            candidates.Add(new TrafficCallout(kind, v.GapFt, announcement,
                () =>
                {
                    ac.CurrentZone = zone;
                    ac.LastSpokenZone = zone;
                    ac.LastSpokenZoneDistFt = zoneDistFt;
                    ac.LastAlertTime = now;
                    if (zone == GroundZone.Warning) ac.StopSpokenUtc = now;
                }));
        }

        // ── "Clear of …" for an aircraft that is no longer there to be judged ──
        // Every "Stop" is answered ([TRF-14]), also when the aircraft it was said for has left what is
        // evaluated above: removed by the traffic injector (not seen for FRESH_MS), airborne, at runway
        // speed, or beyond the tracking range. Until 2026-11-27 its "Stop" stayed unanswered until the
        // record was pruned, and a pilot stopped for an aircraft that then vanished heard nothing more.
        if (views.Count < _tracked.Count)
        {
            var evaluated = new HashSet<uint>();
            foreach (var v in views) evaluated.Add(v.Ac.ObjectId);
            foreach (var gone in _tracked.Values)
            {
                if (gone.StopSpokenUtc is not { } stopUtc || evaluated.Contains(gone.ObjectId)
                    || (now - stopUtc).TotalSeconds < GroundTrafficLogic.ClearMinSecondsAfterStop) continue;
                candidates.Add(new TrafficCallout(TrafficCalloutKind.Clear, GroundTrafficLogic.TrackRangeFt, $"Clear of {GroundTrafficLogic.ClearOfName(gone.Name)}.",
                    () => { gone.StopSpokenUtc = null; gone.LastAlertTime = now; }));
            }
        }

        EvaluateWatched(views, alarmed, useMetres, candidates);

        // Pushed back, the pilot is not in a line: nothing is read or said about a queue, and what was
        // read at the stand is no longer Alt+G's to repeat.
        if (!reversing) EvaluateQueuePosition(ctx, queueCandidates, haveRoute, ownRouteM, ownGS, candidates);
        else { _queueConfirm = 0; _queueReadingForSummary = null; }
    }

    // ── The aircraft the pilot asked about ───────────────────────────────────────

    /// <summary>What is kept about the one aircraft the pilot asked to be told about. Under _lock.</summary>
    private sealed class TrafficWatch
    {
        public uint ObjectId;
        /// <summary>What the traffic window called it, for a line about an aircraft the monitor never saw.</summary>
        public string Label = "";
        /// <summary>Its opening line has been spoken: everything else follows it.</summary>
        public bool Announced;
        /// <summary>Evaluations in a row without it.</summary>
        public int Missing;
        /// <summary>It was moving when the pilot was last told, null before the opening line.</summary>
        public bool? Moving;
        /// <summary>The nearest it has been since the pilot asked (feet of gap).</summary>
        public double MinGapFt = double.MaxValue;
    }

    /// <summary>The aircraft the pilot asked about (its SimConnect object id), or null.</summary>
    public uint? WatchedObjectId
    {
        get { lock (_lock) return _watched?.ObjectId; }
    }

    /// <summary>
    /// "After the A321 passing behind, push approved": the pilot is told when this aircraft has PASSED
    /// (<see cref="GroundTrafficLogic.HasPassed"/>), and if it stops or moves on meanwhile; then the watch
    /// ends. Its opening line ("Watching …") is spoken by the next evaluation that sees it. Replaces
    /// whatever was asked before. <paramref name="label"/> is what the traffic window called it.
    /// <para>Returns null when the watch has begun, else why it cannot, for the caller to say: with the
    /// simulator not connected, the own aircraft in the air, or the callouts held back for the takeoff
    /// roll or a landing rollout ([TRF-19]) the monitor does not run, and a watch begun then was ended
    /// by the next tick with nothing said.</para>
    /// </summary>
    public string? WatchUntilPassed(uint objectId, string label)
    {
        if (!_sim.IsConnected) return "Ground traffic monitor not connected to the simulator.";
        if (_sim.LastKnownOnGround != true) return "Ground traffic monitor not active in flight.";
        if (SuppressCheck?.Invoke() == true && IdleCheck?.Invoke() != true)
            return $"Cannot watch {label}: ground traffic is quiet during takeoff and the landing rollout.";
        lock (_lock) _watched = new TrafficWatch { ObjectId = objectId, Label = label ?? "" };
        _log.Info($"ev=watched start id={objectId} label=\"{Q(label ?? "")}\"");
        return null;
    }

    /// <summary>Ends what the pilot asked for, saying so. False (and nothing said) when nothing was asked.</summary>
    public bool StopWatching()
    {
        string text;
        lock (_lock)
        {
            if (_watched is not { } w) return false;
            text = $"Stopped watching {(_tracked.TryGetValue(w.ObjectId, out var ac) ? ac.Name : w.Label)}.";
            _watched = null;
            _log.Info($"ev=watched end id={w.ObjectId} reason=pilot");
        }
        _announcer.AnnounceImmediate(text);
        return true;
    }

    // Caller holds _lock. One line at most is spoken per evaluation (the alert slot); the others are
    // judged again at the next one, since nothing is recorded until a line is spoken.
    private void EvaluateWatched(List<TrafficView> views, HashSet<uint> alarmed, bool useMetres, List<TrafficCallout> candidates)
    {
        if (_watched is not { } w) return;
        void End(string reason) { if (ReferenceEquals(_watched, w)) _watched = null; _log.Info($"ev=watched end id={w.ObjectId} reason={reason}"); }
        void Say(string text, Action onEmitted, double gapFt = 0.0)
            => candidates.Add(new TrafficCallout(TrafficCalloutKind.Watched, gapFt, text, onEmitted, Answers: !w.Announced));

        var v = views.FirstOrDefault(x => x.Ac.ObjectId == w.ObjectId);
        if (v == null)
        {
            _tracked.TryGetValue(w.ObjectId, out var known);
            w.Missing++;
            string? why = known is { OnGround: false } ? "it is airborne"
                : known != null && known.GS > GroundTrafficLogic.MaxTaxiGsKts ? "it is on a runway roll"
                : w.Missing >= GroundTrafficLogic.WatchLostEvaluations ? (w.Announced ? "out of range" : "not found on the ground nearby")
                : null;
            if (why == null) return;
            string who = known?.Name is { Length: > 0 } n ? n : w.Label;
            Say(w.Announced ? $"No longer watching {who}: {why}." : $"Cannot watch {who}: {why}.", () => End("lost"));
            return;
        }
        w.Missing = 0;

        var ac = v.Ac;
        string name = Capitalise(ac.Name), dir = GroundTrafficLogic.DescribeDirection(v.Rel), dist = FormatDistance(v.GapFt, useMetres);
        // Moving, with a little hysteresis: it stops below 1 kt and has moved off at MovingTrafficKts.
        bool moving = w.Moving == true ? ac.GS >= 1.0 : ac.GS >= GroundTrafficLogic.MovingTrafficKts;
        w.MinGapFt = Math.Min(w.MinGapFt, v.GapFt);

        if (!w.Announced)
        {
            Say($"Watching {ac.Name}: {dir}, {dist}, {GroundTrafficLogic.DescribeMotion(v.Motion)}.",
                () => { w.Announced = true; w.Moving = moving; }, v.GapFt);
            return;
        }

        // It has stopped (it has NOT gone), it is moving again. "Stop" and "… ahead is moving" already say
        // so when they are due for it: then the change is only recorded.
        if (w.Moving == true && !moving)
        {
            if (alarmed.Contains(ac.ObjectId)) w.Moving = false;
            else Say($"{name} has stopped, {dir}, {dist}.", () => w.Moving = false, v.GapFt);
        }
        else if (w.Moving == false && moving)
        {
            if (GroundTrafficLogic.IsInQueueCone(v.GapFt, v.Rel)) w.Moving = true;
            else Say($"{name} is moving, {dir}, {dist}.", () => w.Moving = true, v.GapFt);
        }

        if (GroundTrafficLogic.HasPassed(v.GapFt, w.MinGapFt, ac.GS, v.OpeningMps))
            Say($"Clear of {GroundTrafficLogic.ClearOfName(ac.Name)}: {dir}, {dist}, moving away.", () => { ac.StopSpokenUtc = null; End("passed"); }, v.GapFt);
    }

    // Caller holds _lock. Standing on a stand of the route's airport (StandSupplier): looked up again only when it has moved.
    private bool ParkedOnStand(TrackedGroundAircraft ac, GroundTrafficRouteContext? ctx)
    {
        if (StandSupplier == null || ctx == null || string.IsNullOrWhiteSpace(ctx.AirportIcao)) return false;
        if (ac.GS >= 1.0) { ac.StandCheckLat = double.NaN; return false; }
        if (!string.Equals(ctx.AirportIcao, _standsIcao, StringComparison.OrdinalIgnoreCase))
        {
            _standsIcao = ctx.AirportIcao;
            try { _stands = StandSupplier(ctx.AirportIcao) ?? Array.Empty<(double, double, double)>(); }
            catch (Exception ex) { _stands = Array.Empty<(double, double, double)>(); _log.Warn($"ev=stands icao={ctx.AirportIcao} error=\"{Q(ex.Message)}\""); }
            _log.Info($"ev=stands icao={ctx.AirportIcao} count={_stands.Count}");
            foreach (var other in _tracked.Values) other.StandCheckLat = double.NaN;
        }
        if (ac.StandCheckLat == ac.Lat && ac.StandCheckLon == ac.Lon) return ac.OnStand;
        ac.StandCheckLat = ac.Lat;
        ac.StandCheckLon = ac.Lon;
        ac.OnStand = false;
        foreach (var (lat, lon, radiusM) in _stands)
        {
            var (dx, dy) = GroundTrafficLogic.ToLocal(lat, lon, ac.Lat, ac.Lon);
            if (!GroundTrafficLogic.IsOnStand(Math.Sqrt(dx * dx + dy * dy), radiusM)) continue;
            ac.OnStand = true;
            break;
        }
        return ac.OnStand;
    }

    /// <summary>
    /// "… ahead is moving." for the NEAREST aircraft directly ahead once its departure has latched,
    /// then the gated "Move up." (<see cref="QueueMovementPolicy"/>): disarmed by the nearest aircraft
    /// directly ahead OTHER than the one whose departure armed it while that one is still moving
    /// (<see cref="QueueMovementPolicy.NearestOtherAheadFt"/> — each aircraft's ground speed rides
    /// along; M3), but spoken naming the plain nearest aircraft directly ahead — the leader included,
    /// since it is still the traffic the pilot will close on (K1) — and not spoken at all while that
    /// one is still within <see cref="QueueMovementPolicy.NudgeMinGapFt"/> (N3). Caller holds _lock.
    /// </summary>
    private void EvaluateQueueMovement(GroundTrafficRouteContext? ctx, List<TrafficView> views,
        double ownLat, double ownLon, double ownGS, bool useMetres, DateTime now, List<TrafficCallout> candidates)
    {
        var byId = views.ToDictionary(v => v.Ac.ObjectId);
        TrafficView? nearestAhead = null;
        var directlyAhead = new List<(uint Id, double DistFt, double GsKts)>();
        foreach (var v in views)
        {
            if (!GroundTrafficLogic.IsDirectlyAhead(v.Rel)) continue;
            directlyAhead.Add((v.Ac.ObjectId, v.GapFt, v.Ac.GS));
            if (nearestAhead == null || v.GapFt < nearestAhead.GapFt) nearestAhead = v;
        }

        foreach (var ac in _tracked.Values)
        {
            var obs = byId.TryGetValue(ac.ObjectId, out var view)
                ? new QueueMoverObservation(GroundTrafficLogic.IsInQueueCone(view.GapFt, view.Rel), view.GapFt, ac.GS)
                : new QueueMoverObservation(false, double.MaxValue, ac.GS);
            ac.Mover = QueueMovementPolicy.Step(ac.Mover, obs, ownGS);
        }

        if (nearestAhead is { } mover
            && mover.Ac.Mover.Phase == QueueMoverPhase.Departed
            && GroundTrafficLogic.IsInQueueCone(mover.GapFt, mover.Rel))
        {
            var ac = mover.Ac;
            bool? along = mover.RouteMotion is { } rm ? rm == RouteRelativeMotion.Along : null;
            double gap = ac.Mover.StoppedGapFt, dist = mover.GapFt;
            candidates.Add(new TrafficCallout(TrafficCalloutKind.QueueMoving, mover.GapFt,
                $"{Capitalise(ac.Name)} ahead is moving.",
                () =>
                {
                    ac.StopSpokenUtc = null;            // "ahead is moving" is this aircraft's answer to "Stop"
                    ac.Mover = QueueMovementPolicy.MarkAnnounced(ac.Mover);
                    if (QueueMovementPolicy.ShouldArmNudge(along, dist, gap))
                    {
                        _nudge = NudgeState.ArmedAt(now);
                        // The aircraft just announced as moving — the one ShouldArmNudge judged — is
                        // the reason to move up, not "something else ahead" while it keeps moving (H1, M3).
                        _nudgeLeaderId = ac.ObjectId;
                        _log.Info("ev=nudge armed");
                    }
                }));
            return;   // the nudge never rides the same evaluation as the call that arms it
        }

        bool onRunway = ctx != null && RunwayWatchScopes.RunwaysUnder(ctx.Runways, ownLat, ownLon).Count > 0;
        bool allowsPrompt = ctx is { AllowsQueuePrompt: true } && !onRunway;
        double? nearestOtherFt = QueueMovementPolicy.NearestOtherAheadFt(directlyAhead, _nudgeLeaderId);
        // The disarm rule leaves the leader out only while it is still moving (M3); the spoken text
        // names whichever aircraft is nearest ahead, the leader included (K1) — the traffic to close on —
        // and waits, armed, while that one is still within NudgeMinGapFt (N3).
        var decision = QueueMovementPolicy.EvaluateNudge(_nudge, allowsPrompt, ownGS, nearestOtherFt,
            nearestAhead?.GapFt, now, ft => FormatDistance(ft, useMetres));
        switch (decision.Action)
        {
            case NudgeAction.Disarm:
                _nudge = NudgeState.Disarmed;
                _nudgeLeaderId = null;
                // NudgeDecision carries no reason of its own (it is Action + Text), so this is the
                // policy's disarm, told apart from the gate path's reason=gate.
                _log.Info("ev=nudge reset reason=disarmed");
                break;
            case NudgeAction.Speak:
                candidates.Add(new TrafficCallout(TrafficCalloutKind.MoveUp, nearestOtherFt ?? AWARENESS_GAP_FT,
                    decision.Text, () => _nudge = QueueMovementPolicy.AfterSpoken(_nudge, now)));
                break;
        }
    }

    /// <summary>The (departure) queue position (<see cref="GroundTrafficLogic.ReadQueue"/>). Caller holds _lock.</summary>
    private void EvaluateQueuePosition(GroundTrafficRouteContext? ctx, List<GroundTrafficLogic.QueueCandidate> queueCandidates,
        bool haveRoute, double ownRouteM, double ownGS, List<TrafficCallout> candidates)
    {
        if (ctx is not { IsQueueRoute: true }) { ResetQueue(); _queueDestination = null; return; }
        // Another destination is another line: what was read and latched for the first runway (the
        // departure queue most of all) says nothing about the second. A pilot re-routed from the hold of
        // one runway heard "Number 4 in the departure queue" 1.5 km short of the other.
        if (!string.Equals(_queueDestination, ctx.DestinationName, StringComparison.Ordinal))
        {
            if (_queueDestination != null) ResetQueue();
            _queueDestination = ctx.DestinationName;
        }
        if (!haveRoute || ownGS > QueueMovementPolicy.OwnQueueGsKts)
        {
            // Off the route (including lined up: no route ahead) or moving: the last reading no
            // longer describes anything — clear what Alt+G reads too (L1).
            _queueConfirm = 0;
            _queueReadingForSummary = null;
            return;
        }

        // Both distances from the AIRCRAFT (R10): the context measures the route end from the
        // start of the current segment.
        double? endAheadM = ctx.RouteEndMetres is double end ? end - ownRouteM : null;
        var reading = GroundTrafficLogic.ReadQueue(queueCandidates, endAheadM, ctx.IsRunwayDestination, _departureQueue);
        if (reading.AtRunwayHold && reading.Position >= 2) _departureQueue = true;
        _queueReadingForSummary = reading;
        LogQueue(reading, endAheadM);

        if (reading.Position == _queueCandidate) _queueConfirm++;
        else { _queueCandidate = reading.Position; _queueConfirm = 1; }
        if (_queueConfirm < QUEUE_CONFIRM_EVALS || reading.Position == _queueAnnounced) return;

        string beyond = reading.MoreBeyond ? " More traffic holding further ahead." : "";
        int position = reading.Position;
        // "Number 1", as a controller says it, never "first"; and only once there has been a queue.
        string? text = position >= 2 ? $"Number {position} in the {reading.Wording}.{beyond}"
                     : _queueAnnounced >= 2 ? $"Number 1 in the {reading.Wording}.{beyond}"
                     : null;
        if (text == null) { _queueAnnounced = position; return; }
        candidates.Add(new TrafficCallout(TrafficCalloutKind.QueuePosition, 0, text, () =>
        {
            _queueAnnounced = position;
            _queueWasAnnounced = true;
        }));
    }

    // ── Runway watch ─────────────────────────────────────────────────────────────

    /// <summary>
    /// One watched runway's traffic. <see cref="Designator"/> is the end the watch names (what is
    /// spoken); <see cref="Key"/> is the runway itself (<see cref="WatchedRunway.Key"/>, both ends) —
    /// what the known-traffic records are kept by. <see cref="Pending"/>: aircraft over its pavement
    /// whose climb rate is not known yet (<see cref="RunwayTrafficKind.LandingPending"/>) — neither
    /// occupants nor finals, never spoken; they only hold back the watch's first status.
    /// </summary>
    private sealed record RunwayStatus(string Designator, string Key, List<RunwayOccupant> Occupants, List<RunwayFinal> Finals,
        List<TrackedGroundAircraft> Pending);
    private sealed record RunwayOccupant(TrackedGroundAircraft Ac, double DistFt, double Rel, TrafficMotion Motion, double GapFt);
    private sealed record RunwayFinal(TrackedGroundAircraft Ac, RunwayTrafficFix Fix);

    private static bool IsShortFinal(RunwayFinal f)
        => f.Fix.Kind == RunwayTrafficKind.Landing || f.Fix.DistanceNm <= SHORT_FINAL_NM;

    /// <summary>Caller holds _lock.</summary>
    private void EvaluateRunwayWatch(GroundTrafficRouteContext? ctx, RunwayWatch watch, bool useMetres,
        DateTime now, List<TrafficCallout> candidates)
    {
        // The watch's airborne / far aircraft only arrive from a sweep requested after it started.
        if (_lastCompletedSweepRequestedUtc < _watchStartedUtc) return;

        var status = ScanRunways(RunwaysFor(ctx), watch, now);
        if (status.Count == 0) return;
        // Every runway line that can interrupt — the first status, re-armed or not, and every new occupant, new
        // final or final turning short ("no traffic seen on the runway now" never can: it is always queued) —
        // takes its CHANNEL from the watch ADOPTED THIS TICK (_currentWatch): where the pilot
        // is NOW, never the mode of the tick that REQUESTED this sweep (`watch`, the evaluated cycle). Runway
        // traffic interrupts while the pilot is ON the runway, and a runway line never cuts off taxi guidance's
        // exit instructions (Vacating) — both facts about now: a sweep requested at a hold and answered once
        // the pilot was on the runway queued a short final, and one requested while stopped after landing and
        // answered once the pilot was vacating interrupted the exit instructions (PR #247 focused re-review
        // S7). The scan and the words stay the evaluated cycle's, so what is said can be up to one sweep old.
        // The caller evaluates only a cycle whose key is _watchKey, and outside a tick _currentWatch always
        // carries _watchKey (SetWatch adopts both, SuspendWatch clears both; a crossing's linger is the same
        // key in Holding mode), so here the two watches differ at most in mode, in the runways scanned and in
        // the name each runway is spoken by.
        bool interrupts = _currentWatch.RunwayEventsInterrupt;
        // The requesting tick's own mode: read ONLY by the re-armed status's wait below (M5).
        bool cycleInterrupts = watch.RunwayEventsInterrupt;

        if (!_watchSummaryDone)
        {
            // An aircraft over the pavement whose climb rate is not known yet (its first sample — the
            // intake keeps airborne traffic only while a runway is watched) would be missing from the
            // most important sentence of the watch; wait for its next sample (G1), but never longer
            // than FIRST_STATUS_MAX_DEFER_MS.
            int pending = status.Sum(s => s.Pending.Count);
            if (pending > 0)
            {
                if (_firstStatusDeferredSinceUtc == DateTime.MinValue)
                {
                    _firstStatusDeferredSinceUtc = now;
                    _log.Info($"ev=watch first-status-deferred key={_watchKey} pending={pending}");
                }
                if ((now - _firstStatusDeferredSinceUtc).TotalMilliseconds < FIRST_STATUS_MAX_DEFER_MS) return;
            }

            // The first status is ALWAYS spoken (R3). The key is the runway itself, so hold →
            // backtrack → lineup → takeoff wait never restarts the watch; one that starts fresh on the
            // runway has not been heard, and must be — interrupting when something is on the runway or
            // on short final and the pilot is on it (RunwayEventsInterrupt). Turning off after landing
            // on the landing-exit route (Vacating) it waits its turn while taxi guidance speaks the exit
            // (PR #247 B2 review).
            // Each id carries the KEY of the runway it was seen under, so the first status also seeds
            // _knownOccupantRunway / _knownFinalRunway exactly as the event path does — never just an
            // id list (K3; keyed by runway since PR #247 re-review Critical 1).
            var occ = status.SelectMany(s => s.Occupants.Select(o => (Id: o.Ac.ObjectId, s.Key))).ToList();
            var fin = status.SelectMany(s => s.Finals.Select(f => (Id: f.Ac.ObjectId, s.Key))).ToList();
            var shortFin = status.SelectMany(s => s.Finals.Where(IsShortFinal).Select(f => f.Ac.ObjectId)).ToList();
            bool onRunwayOrShortFinal = occ.Count > 0 || shortFin.Count > 0;
            // Whether a first status is CRITICAL is the adopted watch's (`interrupts`, above) — for a RE-ARMED
            // status (SetWatch, H2) since PR #247 focused re-review N2 (re-armed on stopping after landing, the
            // OnRunway cycle's sweep completing once Vacating had been adopted again interrupted the exit
            // instructions, replay X3), for the ordinary one since S7. A RE-ARMED status also WAITS while the
            // evaluated cycle's own mode (`cycleInterrupts`) is a queuing one and the adopted watch interrupts
            // (PR #247 re-review M5): a sweep requested before the mode change was taken in the OLD mode, and
            // completing the once-per-watch re-arm on it would judge the pilot's new situation on that old sweep,
            // so it waits for a sweep requested in the interrupting mode — but only while the adopted watch still
            // interrupts. Waiting on the stale cycle's own mode alone never ended once the pilot went back to a
            // queuing mode before any evaluation in the interrupting one completed: every later sweep failed the
            // same test and the whole runway watch was muted for the rest of the session (PR #247 re-review
            // follow-up, concern 1 — replay G).
            if (_rearmCriticalOnly && !cycleInterrupts && interrupts) return;
            bool critical = interrupts && onRunwayOrShortFinal;
            // The one exception: a status RE-ARMED on entering the runway (SetWatch, H2) is critical-only.
            // With nothing on the runway or on short final — or once the adopted watch no longer interrupts
            // — it completes silently, and marks NOTHING as known (PR #247 B5 follow-up K2): nothing was
            // spoken, so an occupant or a final that showed up since the last (already-spoken) status must
            // still reach the ordinary event path below as a fresh occupant/final once _watchSummaryDone
            // flips true, rather than being absorbed here with no callout at all.
            if (_rearmCriticalOnly && !critical)
            {
                _watchSummaryDone = true;
                _rearmCriticalOnly = false;
                return;
            }
            string key = _watchKey;
            candidates.Add(new TrafficCallout(
                critical ? TrafficCalloutKind.RunwayCritical : TrafficCalloutKind.RunwayInfo, 0,
                ComposeRunwayStatus(status, useMetres),
                () =>
                {
                    _watchSummaryDone = true;
                    _rearmCriticalOnly = false;
                    _firstStatusHandedOverUtc = now;
                    foreach (var (id, runwayKey) in occ) { _knownOccupants.Add(id); _knownOccupantRunway[id] = runwayKey; }
                    foreach (var (id, runwayKey) in fin) { _knownFinals.Add(id); _knownFinalRunway[id] = runwayKey; }
                    _shortFinalAnnounced.UnionWith(shortFin);
                    _log.Info($"ev=watch status-spoken key={key}");
                }));
            return;
        }

        var seenOccupants = new HashSet<uint>();
        var seenFinals = new HashSet<uint>();
        foreach (var s in status)
        {
            string runwayKey = s.Key;
            // An aircraft on this runway again: its "no traffic seen" line, if still due, is no longer true.
            if (s.Occupants.Count > 0) _runwayEmptiedPendingKeys.Remove(runwayKey);
            foreach (var o in s.Occupants)
            {
                seenOccupants.Add(o.Ac.ObjectId);
                // Refreshed for every seen occupant, known or not (K3): an already-known id that
                // continues below without a new candidate must still keep its recorded runway current.
                _knownOccupantRunway[o.Ac.ObjectId] = runwayKey;
                if (_knownOccupants.Contains(o.Ac.ObjectId)) continue;
                uint id = o.Ac.ObjectId;
                candidates.Add(new TrafficCallout(
                    interrupts ? TrafficCalloutKind.RunwayCritical : TrafficCalloutKind.RunwayInfo, o.GapFt,
                    $"{Capitalise(o.Ac.Name)} on runway {s.Designator}, {DescribeRunwayMovement(o)}, " +
                    $"{GroundTrafficLogic.DescribeDirection(o.Rel)}, {FormatDistance(o.GapFt, useMetres)}.",
                    () => { _knownOccupants.Add(id); _knownOccupantRunway[id] = runwayKey; }));
            }
            foreach (var f in s.Finals)
            {
                seenFinals.Add(f.Ac.ObjectId);
                _knownFinalRunway[f.Ac.ObjectId] = runwayKey;
                uint id = f.Ac.ObjectId;
                bool isShort = IsShortFinal(f);
                if (!_knownFinals.Contains(id))
                {
                    candidates.Add(new TrafficCallout(
                        interrupts && isShort ? TrafficCalloutKind.RunwayCritical : TrafficCalloutKind.RunwayInfo, 0,
                        DescribeFinal(f, shortWord: false),
                        () => { _knownFinals.Add(id); _knownFinalRunway[id] = runwayKey; if (isShort) _shortFinalAnnounced.Add(id); }));
                }
                else if (isShort && !_shortFinalAnnounced.Contains(id))
                {
                    candidates.Add(new TrafficCallout(
                        interrupts ? TrafficCalloutKind.RunwayCritical : TrafficCalloutKind.RunwayInfo, 0,
                        DescribeFinal(f, shortWord: true),
                        () => _shortFinalAnnounced.Add(id)));
                }
            }
        }

        // A known occupant/final whose recorded runway KEY is no longer among this evaluation's scanned
        // keys is forgotten SILENTLY: the watch widened its scan for a runway the aircraft was merely on
        // (H3) and has since narrowed back down, so that runway simply left the scan — it never emptied.
        // Occupants are judged by _knownOccupantRunway and finals by _knownFinalRunway, never one by
        // the other's record (PR #247 re-review Critical 1); keys, not spoken designators, so the nearer
        // end flipping at mid-runway is no purge (Important 2); an id with no recorded key is left to
        // the grace timer below. A purged occupant never reaches EmptiedRunwayKeys below, so the purge
        // itself can never be read as "the runway emptied" (PR #247 B5 follow-up K3).
        // Run AFTER the scan loop above, never before it: the loop just refreshed every id it SAW this
        // evaluation to whichever runway key it is standing on now, so an occupant parked inside an
        // intersection — recorded last under the intersecting runway's key — is reclassified onto the
        // still-watched runway's key before this test ever runs, and reads as in scope. Purging first (the
        // old order) tested that occupant's STALE, pre-refresh key against the narrowed scope, read it out
        // of scope, removed it — and then the very same scan loop, finding it no longer known, announced
        // it again as new, in the evaluation that had just purged it (PR #247 re-review follow-up, concern
        // 3). An id the loop never saw this evaluation is untouched by it, so its recorded key is exactly
        // as stale as before and the purge still drops it precisely as it did before this reordering — the
        // K3 "runway left the scan" case above is unaffected. Placed here, before ForgetAbsent, the purge
        // still runs — and both known sets still reflect it — exactly where it always has relative to the
        // grace-timed absence and the per-runway "emptied" bookkeeping below: silently, and never feeding
        // EmptiedRunwayKeys.
        var scopeKeys = new HashSet<string>(status.Select(s => s.Key), StringComparer.Ordinal);
        foreach (uint id in GroundTrafficLogic.IdsOutOfScope(_knownOccupants, _knownOccupantRunway, scopeKeys))
        {
            _knownOccupants.Remove(id);
            _occupantAbsentSince.Remove(id);
            _knownOccupantRunway.Remove(id);
        }
        foreach (uint id in GroundTrafficLogic.IdsOutOfScope(_knownFinals, _knownFinalRunway, scopeKeys))
        {
            _knownFinals.Remove(id);
            _shortFinalAnnounced.Remove(id);
            _finalAbsentSince.Remove(id);
            _knownFinalRunway.Remove(id);
        }

        // A known occupant or final is forgotten only once it has been unseen for KnownAbsenceGraceMs:
        // one evaluation's classification drop (a climb-rate sample over the line, an on-ground flag
        // flicker, a lateral boundary) must neither announce it again nor call the runway empty while
        // it is still there (PR #247 B2 review Minor 7). A forgotten final takes its short-final latch
        // with it.
        var forgottenOccupants = GroundTrafficLogic.ForgetAbsent(_knownOccupants, seenOccupants, _occupantAbsentSince, now);
        // A runway is empty once the LAST known occupant recorded under ITS key has been gone for the
        // grace period — judged per runway, before the forgotten ids' entries are removed, and never
        // while an aircraft is seen on it this evaluation (PR #247 re-review M2).
        var keysWithOccupantsSeen = new HashSet<string>(
            status.Where(s => s.Occupants.Count > 0).Select(s => s.Key), StringComparer.Ordinal);
        _runwayEmptiedPendingKeys.UnionWith(GroundTrafficLogic.EmptiedRunwayKeys(
            forgottenOccupants, _knownOccupantRunway, _knownOccupants, keysWithOccupantsSeen));
        foreach (uint id in forgottenOccupants) _knownOccupantRunway.Remove(id);
        foreach (uint id in GroundTrafficLogic.ForgetAbsent(_knownFinals, seenFinals, _finalAbsentSince, now))
        {
            _shortFinalAnnounced.Remove(id);
            _knownFinalRunway.Remove(id);
        }
        // One line per emptied runway, named by this evaluation's designator for its key — never every
        // runway the watch scans (K3) — adding "Traffic still on final." only when THAT runway has a
        // final now. A due runway this evaluation does not scan has no designator to be named by; its
        // line stays due until it is scanned again.
        foreach (var s in status)
        {
            if (!_runwayEmptiedPendingKeys.Contains(s.Key)) continue;
            string emptiedKey = s.Key;
            string label = GroundTrafficLogic.RunwayLabel(new[] { s.Designator });
            candidates.Add(new TrafficCallout(TrafficCalloutKind.RunwayInfo, 0,
                s.Finals.Count > 0
                    ? $"{label}: no traffic seen on the runway now. Traffic still on final."
                    : $"{label}: no traffic seen on the runway now.",
                () => _runwayEmptiedPendingKeys.Remove(emptiedKey)));
        }
    }

    /// <summary>
    /// Every fresh aircraft on a watched runway, on final to it, or landing on it. Airborne traffic is
    /// attributed to its best-fitting runway among ALL runways first (R4), so a parallel runway's
    /// arrival is never reported against this one. Caller holds _lock.
    /// </summary>
    private List<RunwayStatus> ScanRunways(IReadOnlyList<TaxiGraph.RunwayCenterline> runways, RunwayWatch watch, DateTime now)
    {
        var result = new List<RunwayStatus>();
        if (runways.Count == 0) return result;
        var shapes = runways.Select(RunwayShape.For).ToList();

        var buckets = new Dictionary<int, RunwayStatus>();
        foreach (var w in watch.Runways)
        {
            for (int i = 0; i < runways.Count; i++)
            {
                if (!RouteRunwayCrossings.CenterlineHasDesignator(runways[i], w.Designator)) continue;
                if (!buckets.ContainsKey(i))
                {
                    var st = new RunwayStatus(w.Designator, w.Key, new List<RunwayOccupant>(), new List<RunwayFinal>(),
                        new List<TrackedGroundAircraft>());
                    buckets[i] = st;
                    result.Add(st);
                }
                break;
            }
        }
        if (buckets.Count == 0) return result;

        var fresh = now.AddMilliseconds(-RUNWAY_FRESH_MS);
        var ownHull = OwnHull();
        foreach (var ac in _tracked.Values)
        {
            if (ac.LastSeenTime < fresh) continue;
            var assignments = GroundTrafficLogic.ClassifyAgainstRunways(shapes, ac.Lat, ac.Lon, ac.OnGround,
                ac.HeadingTrue, ac.AltitudeFt - _ownAltFt, GroundTrafficLogic.ClimbFpm(ac.History, CurrentFix(ac)),
                recentlyOnGround: (now - ac.LastOnGroundUtc).TotalSeconds <= GroundTrafficLogic.LandingGroundMemorySec);
            foreach (var a in assignments)
            {
                if (!buckets.TryGetValue(a.ShapeIndex, out var st)) continue;
                switch (a.Fix.Kind)
                {
                    case RunwayTrafficKind.OnRunway:
                    {
                        double distFt = NavigationCalculator.CalculateDistance(_ownLat, _ownLon, ac.Lat, ac.Lon) * NM_TO_FEET;
                        double rel = RelativeDirection.Normalize360(NavigationCalculator.CalculateBearing(_ownLat, _ownLon, ac.Lat, ac.Lon) - _ownHeadingTrue);
                        double direction = Direction(ac);
                        st.Occupants.Add(new RunwayOccupant(ac, distFt, rel,
                            GroundTrafficLogic.ClassifyMotion(_ownHeadingTrue, direction, ac.GS, rel),
                            GapFt(ownHull, _ownLat, _ownLon, _ownHeadingTrue, ac)));
                        break;
                    }
                    case RunwayTrafficKind.OnFinal:
                    case RunwayTrafficKind.Landing:
                        st.Finals.Add(new RunwayFinal(ac, a.Fix));
                        break;
                    case RunwayTrafficKind.LandingPending:
                        // Neither an occupant nor a final, and never spoken: it only holds back the
                        // watch's first status until its next sample decides it (G1).
                        st.Pending.Add(ac);
                        break;
                }
                LogRunwayFix(ac, a.Fix, st.Designator);
            }
        }
        foreach (var st in result)
        {
            st.Occupants.Sort((x, y) => x.GapFt.CompareTo(y.GapFt));
            st.Finals.Sort((x, y) => x.Fix.DistanceNm.CompareTo(y.Fix.DistanceNm));
        }
        return result;
    }

    private static string DescribeRunwayMovement(RunwayOccupant o)
    {
        if (o.Ac.GS < 3.0) return "stopped";
        string speed = o.Ac.GS >= ROLLING_KTS ? "rolling" : "taxiing";
        string way = o.Motion switch
        {
            TrafficMotion.HeadOn => "coming toward you",
            TrafficMotion.OppositeDirection => "opposite direction",
            TrafficMotion.SameDirection => "same direction as you",
            TrafficMotion.CrossingLeftToRight => "moving left to right",
            TrafficMotion.CrossingRightToLeft => "moving right to left",
            _ => "",
        };
        return way.Length > 0 ? $"{speed}, {way}" : speed;
    }

    private static string DescribeFinal(RunwayFinal f, bool shortWord)
    {
        string name = Capitalise(f.Ac.Name);
        if (f.Fix.Kind == RunwayTrafficKind.Landing) return $"{name} landing runway {f.Fix.Designator}.";
        string nm = f.Fix.DistanceNm.ToString("0.0", CultureInfo.InvariantCulture);
        return shortWord
            ? $"{name} short final runway {f.Fix.Designator}, {nm} miles."
            : $"{name} on final runway {f.Fix.Designator}, {nm} miles.";
    }

    private static string ComposeRunwayStatus(List<RunwayStatus> status, bool useMetres)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var s in status)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append($"Runway {s.Designator}: ");
            if (s.Occupants.Count == 0 && s.Finals.Count == 0)
            {
                sb.Append("no traffic seen on the runway or on final.");
                continue;
            }
            if (s.Occupants.Count == 0) sb.Append("no traffic seen on the runway. ");
            foreach (var o in s.Occupants)
                sb.Append($"{Capitalise(o.Ac.Name)} on the runway, {DescribeRunwayMovement(o)}, " +
                          $"{GroundTrafficLogic.DescribeDirection(o.Rel)}, {FormatDistance(o.GapFt, useMetres)}. ");
            if (s.Finals.Count == 0) sb.Append("No traffic seen on final.");
            foreach (var f in s.Finals)
                sb.Append(DescribeFinal(f, shortWord: false)).Append(' ');
        }
        return sb.ToString().TrimEnd();
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Hotkey summary (Alt+G in output mode)

    /// <summary>
    /// Spoken summary of the nearest on-ground aircraft (named with their callsign, direction,
    /// distance and movement), plus the queue position and the watched runway's status when known.
    /// </summary>
    public string GetNearestTrafficSummary()
    {
        bool onGround = _sim.LastKnownOnGround ?? false;
        var pos = _sim.LastKnownPosition;

        if (!onGround || pos == null)
            return "Ground traffic monitor not active in flight.";

        double hdgTrue = RelativeDirection.Normalize360(pos.Value.HeadingMagnetic + pos.Value.MagneticVariation);
        double ownLat = pos.Value.Latitude;
        double ownLon = pos.Value.Longitude;
        bool useMetres = SettingsManager.Current.GroundTrafficUseMetres;
        // The same local-filtered context the tick uses: a leftover route at another airport never
        // shapes the summary (PR #247 final review H6).
        var ctx = LocalContext(ownLat, ownLon);
        var now = _utcNow();
        var fresh = now.AddMilliseconds(-FRESH_MS);

        var sb = new System.Text.StringBuilder();
        lock (_lock)
        {
            // The nearest are the nearest by GAP ([TRF-12]): a widebody 100 m behind, centre to centre, has
            // its nose 25 m from the tail and comes before a light jet 65 m away with 45 m of clear space.
            var ownHull = OwnHull();
            var list = _tracked.Values
                .Where(ac => ac.OnGround && ac.LastSeenTime >= fresh)
                .Where(ac => NavigationCalculator.CalculateDistance(ownLat, ownLon, ac.Lat, ac.Lon) * NM_TO_FEET <= GroundTrafficLogic.TrackRangeFt)
                .Select(ac => (d: GapFt(ownHull, ownLat, ownLon, hdgTrue, ac),
                               ac,
                               rel: RelativeDirection.Normalize360(NavigationCalculator.CalculateBearing(ownLat, ownLon, ac.Lat, ac.Lon) - hdgTrue)))
                .OrderBy(t => t.d)
                .Take(SUMMARY_MAX_AIRCRAFT)
                .ToList();

            if (list.Count == 0)
                sb.Append("No ground traffic nearby.");
            else
            {
                // The aircraft the pilot asked about comes first, with its speed.
                if (_watched is { Announced: true } w && _tracked.TryGetValue(w.ObjectId, out var asked) && asked.OnGround)
                {
                    double askedRel = RelativeDirection.Normalize360(NavigationCalculator.CalculateBearing(ownLat, ownLon, asked.Lat, asked.Lon) - hdgTrue);
                    string doing = asked.GS < 1.0 ? "stopped" : FormattableString.Invariant($"{Math.Round(asked.GS):0} knots");
                    sb.Append($"Watching {asked.Name}: " +
                              $"{GroundTrafficLogic.DescribeDirection(askedRel)}, {FormatDistance(GapFt(ownHull, ownLat, ownLon, hdgTrue, asked), useMetres)}, {doing}. ");
                }
                sb.Append(list.Count == 1 ? "1 aircraft nearby. " : $"{list.Count} aircraft nearby. ");
                foreach (var (distFt, ac, rel) in list)
                {
                    double direction = Direction(ac);
                    var motion = GroundTrafficLogic.ClassifyMotion(hdgTrue, direction, ac.GS, rel);
                    string name = Capitalise(GroundTrafficLogic.SpokenNameWithCallsign(ac.Airline, ac.Callsign, ac.RawType));
                    sb.Append($"{name}, {GroundTrafficLogic.DescribeDirection(rel)}, " +
                              $"{FormatDistance(distFt, useMetres)}, {GroundTrafficLogic.DescribeMotion(motion)}. ");
                }
            }

            // The queue is named when there is one: aircraft ahead in it, or the pilot at the head of one
            // that was announced. Alone on a route with nobody ahead there is no queue, and "First in the
            // queue" after a list of aircraft read as if one of THEM were first (owner, 2026-11-26).
            if (_queueReadingForSummary is { } q && _ownGS <= QueueMovementPolicy.OwnQueueGsKts)
            {
                if (q.Position >= 2 || _queueWasAnnounced) sb.Append($" Number {q.Position} in the {q.Wording}.");
                if (q.MoreBeyond) sb.Append(" More traffic holding further ahead.");
            }

            if (_currentWatch.IsActive && _currentWatch.Key == _watchKey
                && _lastCompletedSweepRequestedUtc >= _watchStartedUtc)
            {
                var status = ScanRunways(RunwaysFor(ctx), _currentWatch, now);
                if (status.Count > 0) sb.Append(' ').Append(ComposeRunwayStatus(status, useMetres));
            }
        }
        return sb.ToString().Trim();
    }

    public void AnnounceNearestTrafficSummary()
    {
        if (!_sim.IsConnected)
        {
            _announcer.AnnounceImmediate("Ground traffic monitor not connected to the simulator.");
            return;
        }

        _sim.RequestAircraftPositionAsync(position =>
        {
            bool onGround = position.SimOnGround >= 0.5;
            _sim.LastKnownOnGround = onGround;

            if (!onGround)
            {
                _announcer.AnnounceImmediate("Ground traffic monitor not active in flight.");
                return;
            }

            double hdgTrue = RelativeDirection.Normalize360(position.HeadingMagnetic + position.MagneticVariation);
            lock (_lock) StoreOwnPosition(position.Latitude, position.Longitude, hdgTrue, position.GroundSpeedKnots, position.Altitude);

            // Defer the announcement until a sweep of ours completes. The poll is suppressed while
            // taxi guidance is idle, so this request is often the ONLY thing populating the
            // dictionary. Only one sweep of ours is ever outstanding: if one already is, its
            // completion speaks the summary. The timeout is a safety net.
            _summaryPending = true;
            _summaryTimeout?.Stop();
            _summaryTimeout?.Start();
            var now = _utcNow();
            bool outstanding = _sweepRequestedUtc != DateTime.MinValue
                               && (now - _sweepRequestedUtc).TotalMilliseconds < SWEEP_STALE_MS;
            if (!outstanding)
            {
                bool watch, queue;
                lock (_lock) { watch = _runwayWatchActive; queue = _queueScanActive; }
                RequestSweep(now, GroundTrafficLogic.SweepRadiusMeters(watch, queue));
            }
        });
    }

    /// <summary>Speaks the pending Alt+G summary; true when it actually spoke.</summary>
    private bool CompleteSummaryAnnounce()
    {
        if (!_summaryPending) return false;
        _summaryPending = false;
        _summaryTimeout?.Stop();
        PruneStaleAircraft();
        string summary = GetNearestTrafficSummary();
        _announcer.AnnounceImmediate(summary);
        // The one ground-traffic line that does not go through Speak: logged the same way, so a
        // distance the pilot questions can be read back.
        _log.Info($"ev=speak kind=Summary interrupt=1 text=\"{Q(summary)}\"");
        return true;
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Helpers

    /// <summary>
    /// Change-only. <c>reason=</c> says why a gate is closed: <c>disconnected</c> (SimConnect is not
    /// connected), <c>airborne</c> (not on the ground), <c>suppressed</c> (live, but a gate's suppress
    /// check closed it) — or <c>none</c> when both gates are open.
    /// </summary>
    private void LogGates(bool proximity, bool watchGate)
    {
        string reason = !_sim.IsConnected ? "disconnected"
            : !(_sim.LastKnownOnGround ?? false) ? "airborne"
            : proximity && watchGate ? "none"
            : "suppressed";
        string line = $"ev=gate proximity={(proximity ? "on" : "off")} watch={(watchGate ? "on" : "off")} reason={reason}";
        if (line == _lastGateLog) return;
        _lastGateLog = line;
        _log.Info(line);
    }

    /// <summary>
    /// Change-only on the SPOKEN reading (position, at-the-runway-hold, more beyond). <c>end=</c> rides
    /// along in the line but never makes an unchanged reading log again — it moves every second while
    /// the pilot creeps.
    /// </summary>
    private void LogQueue(GroundTrafficLogic.QueueReading r, double? endAheadM)
    {
        string reading = $"pos={r.Position} atHold={(r.AtRunwayHold ? 1 : 0)} more={(r.MoreBeyond ? 1 : 0)}";
        if (reading == _lastQueueLog) return;
        _lastQueueLog = reading;
        string end = endAheadM is double e ? e.ToString("0", CultureInfo.InvariantCulture) : "none";
        _log.Info($"ev=queue {reading} end={end}");
    }

    /// <summary>
    /// Holds or releases <paramref name="ac"/>'s withheld "Stop" (<see cref="TrackedGroundAircraft.StopHeldWhileOpening"/>),
    /// logging only a change: <c>ev=stop-hold … state=on gapFt=…</c> when a "Stop" withheld as moving away
    /// starts being held, <c>state=off reason=…</c> when the hold ends — <c>close</c> (the gap has reached
    /// <see cref="GroundTrafficLogic.StopHoldFloorFt"/>, 15 ft, whatever the speeds: PR #247 integration
    /// follow-up R1), else <c>stopped</c> (the traffic is below 3 kt), else <c>closing</c> (the pilot closes on
    /// it), after which the same evaluation judges the "Stop"; <c>zone</c> (still moving away, but outside the
    /// Warning distance, or not a route threat), <c>far</c> (beyond the Awareness distance or the tracking
    /// range) or <c>gate</c> (the proximity gate closed). <paramref name="releaseReason"/> is used only for a
    /// release. Caller holds _lock.
    /// </summary>
    private static void SetStopHeld(TrackedGroundAircraft ac, bool held, string releaseReason, double distFt = double.NaN)
    {
        if (ac.StopHeldWhileOpening == held) return;
        ac.StopHeldWhileOpening = held;
        _log.Info(held
            ? FormattableString.Invariant($"ev=stop-hold id={ac.ObjectId} name=\"{Q(ac.Name)}\" state=on gapFt={distFt:0}")
            : FormattableString.Invariant($"ev=stop-hold id={ac.ObjectId} name=\"{Q(ac.Name)}\" state=off reason={releaseReason}"));
    }

    // Caller holds _lock.
    private void LogRunwayFix(TrackedGroundAircraft ac, RunwayTrafficFix fix, string watchedDesignator)
    {
        string rwy = fix.Designator.Length > 0 ? fix.Designator : watchedDesignator;
        string tag = $"{fix.Kind}/{rwy}";
        if (tag == ac.LastRunwayTag) return;
        ac.LastRunwayTag = tag;
        _log.Info(FormattableString.Invariant(
            $"ev=runway id={ac.ObjectId} name=\"{Q(ac.Name)}\" kind={fix.Kind} rwy={rwy} nm={fix.DistanceNm:0.0}"));
    }

    private static string FormatDistance(double feet, bool useMetres)
    {
        if (useMetres)
        {
            double metres = feet * 0.3048;
            double step = metres < 100.0 ? 5.0 : 10.0;
            int rounded = (int)(Math.Round(metres / step) * step);
            return $"{rounded} metres";
        }
        return $"{RoundFeet(feet)} feet";
    }

    private static int RoundFeet(double feet)
    {
        double step = feet > 200.0 ? 50.0 : 25.0;
        return (int)(Math.Round(feet / step) * step);
    }

    private static string Capitalise(string s)
        => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];


    /// <summary>A value safe inside a quoted log field.</summary>
    private static string Q(string s) => (s ?? "").Replace('"', '\'');

    private sealed record TrafficView(
        TrackedGroundAircraft Ac, double DistFt, double Rel, double Tcpa, double Dcpa,
        TrafficMotion Motion, RouteProjection? Proj, double AheadM, bool OnRouteAhead,
        RouteRelativeMotion? RouteMotion, double OpeningMps, double GapFt, double RelTravel, double ItsClosingMps,
        bool InPath, bool PassesClear, double PassClearanceM, double ItsRecedingKts);

    public void Dispose()
    {
        _sim.AiTrafficReceived -= OnAiTrafficReceived;
        _sim.GroundTrafficSweepCompleted -= OnGroundTrafficSweepCompleted;
        _timer?.Stop();
        _timer?.Dispose();
        _summaryTimeout?.Stop();
        _summaryTimeout?.Dispose();
        _linger = null;
        ModelOutlines?.Dispose();
    }
}

internal enum GroundZone { None = 0, Awareness = 1, Caution = 2, Warning = 3 }

internal sealed class TrackedGroundAircraft
{
    public uint ObjectId;
    public double Lat, Lon;
    public double AltitudeFt;
    public double HeadingTrue;
    public bool OnGround = true;
    public bool HasFix;
    /// <summary>
    /// Recent samples, oldest first (<c>GroundTrafficLogic.AddToHistory</c>) — the motion model's track
    /// baseline, the climb rate and the data-quality check.
    /// </summary>
    public readonly List<PositionFix> History = new();
    /// <summary>When the intake last saw it on the ground (MinValue = never): a departure is not "landing" for a minute after.</summary>
    public DateTime LastOnGroundUtc = DateTime.MinValue;
    public double GS = -1;        // sentinel: -1 means no data received yet
    public string Callsign = "";
    public string Airline = "";
    public string RawType = "";
    public string Name = "";      // spoken name: "Delta A320", "DAL 123, A320", "A320", "traffic"
    /// <summary>Where it stood when it was last looked for on a stand (<c>GroundTrafficMonitor.ParkedOnStand</c>), and the answer.</summary>
    public double StandCheckLat = double.NaN, StandCheckLon = double.NaN;
    public bool OnStand;
    /// <summary><c>GroundTrafficModelCatalog.IndexVersion</c> as it was when <see cref="Name"/> was built.</summary>
    public int NameDeclaredVersion;
    public bool NameHasType;
    /// <summary>Its outline: what every distance to it is measured to (<c>GroundTrafficMonitor.ResolveHull</c>).</summary>
    public AircraftHull Hull = AircraftHull.Default;
    /// <summary>The measured model outline <see cref="Hull"/> was built from, null while it is sized by type.</summary>
    public AircraftOutline? Outline;
    /// <summary>What a type-sized <see cref="Hull"/> was resolved from.</summary>
    public (string Type, string AtcModel, string Title, double WingSpanFt) HullKey;
    public GroundZone CurrentZone      = GroundZone.None;
    /// <summary>The zone of the last zone callout actually spoken for this aircraft.</summary>
    public GroundZone LastSpokenZone   = GroundZone.None;
    /// <summary>The gap (feet) of that callout; NaN until one is spoken.</summary>
    public double LastSpokenZoneDistFt = double.NaN;
    /// <summary>When any callout for this aircraft was last spoken.</summary>
    public DateTime LastAlertTime      = DateTime.MinValue;
    public DateTime LastSeenTime       = MSFSBlindAssist.Utils.SimClock.UtcNow;
    public double PreviousDistance     = double.MaxValue;
    public DateTime PreviousDistanceUtc = DateTime.MinValue;
    /// <summary>Its lead along OUR route at the previous evaluation; NaN when it was not on the route ahead then.</summary>
    public double PreviousAheadM       = double.NaN;
    public DateTime PreviousAheadUtc   = DateTime.MinValue;
    /// <summary>Its lead along OUR route over the last few seconds (GroundTrafficLogic.AddLeadSample); empty off the route ahead.</summary>
    public readonly List<(DateTime Utc, double AheadM)> AheadSamples = new();
    /// <summary>
    /// A "Stop" withheld because it was opening is HELD — still unrecorded — while it keeps moving, is not
    /// closing and is still farther than <c>GroundTrafficLogic.StopHoldFloorFt</c> (a 15 ft gap; at the floor the
    /// hold is released whatever the speeds, PR #247 integration follow-up R1)
    /// (<c>GroundTrafficLogic.IsMovingAwayOrHeld</c>); set and cleared only through
    /// <c>GroundTrafficMonitor.SetStopHeld</c>, which logs the change.
    /// </summary>
    public bool StopHeldWhileOpening;
    public QueueMoverState Mover       = QueueMoverState.Initial;
    /// <summary>Queued on the route ahead at the last evaluation (<c>GroundTrafficLogic.QualifiesForQueue</c>): still queued while it moves up.</summary>
    public bool QueueMember;
    /// <summary>When "Stop" was last said for it and not yet answered by "Clear of …" or "… ahead is moving"; null otherwise.</summary>
    public DateTime? StopSpokenUtc;
    // One-shot per episode: re-armed when the aircraft leaves the route / stops converging.
    public bool RouteAlertArmed        = true;
    public bool ConflictAlertArmed     = true;
    public int SpeedMismatchCount;
    public bool DataQualityLogged;
    public string LastRunwayTag        = "";
}
