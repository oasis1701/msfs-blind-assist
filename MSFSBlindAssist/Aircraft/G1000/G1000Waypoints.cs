using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.G1000;

/// <summary>
/// "Report passing WAYPOINT", and the Ctrl+W, D and Shift+D readouts, for every aircraft on the
/// stock G1000.
///
/// ⚠️ A G1000 aircraft must answer <c>HotkeyAction.ReadNDWaypoint</c> (Ctrl+W) from here: the
/// shared service behind that action reads <c>A32NX_EFIS_L_TO_WPT_*</c>, FlyByWire variables
/// that do not exist on it, so the key would do nothing at all.
///
/// WHAT FILLS THEM is the aeroplane's own navigator. The Working Title G1000 carries a
/// <c>GpsSynchronizer</c> that writes the stock GPS SimVars from its active flight plan — read
/// live out of the running instrument rather than taken from documentation — so the TO-waypoint,
/// the waypoint just passed, the distance, the bearing and the time are all published already
/// (SimConnectManager's GPS waypoint frame, once a second, for every aircraft). Nothing needed to
/// be inferred and nothing needed a Coherent socket, except the leg NAMES (below).
///
/// ⚠️ MSFSBA announces the passing and never makes the call: which report to make, and when,
/// is the pilot's job. See <see cref="GpsWaypointSequencer"/> for why "the ident changed" is
/// not the test.
///
/// THE AIRCRAFT SUPPLIES what is its own: the PFD socket the leg names ride (its CAS watcher's,
/// <see cref="G1000CasWatcher.InvokeAsync"/>), the Ctrl+M mute of the passing call, how a distance
/// is spoken (the DA40 follows the G1000's unit settings), and the keys of the two VNAV readouts.
/// </summary>
internal sealed class G1000Waypoints
{
    private readonly string _logCategory;
    private readonly Func<string, Task<string>> _invokeOnPfd;
    private readonly Func<bool> _passingMuted;
    private readonly Func<double, string> _distanceText;
    private readonly string _todDistanceKey;
    private readonly string _todLegKey;

    /// <param name="logCategory">The aircraft's debug.log category.</param>
    /// <param name="invokeOnPfd">One expression on the AS1000_PFD socket, or empty (the CAS watcher's).</param>
    /// <param name="passingMuted">True while the passing call's Ctrl+M row is unticked.</param>
    /// <param name="distanceText">A distance in nautical miles, as the aircraft speaks it.</param>
    /// <param name="todDistanceKey">The key <see cref="AddVnavReadouts"/> registered the TOD distance under.</param>
    /// <param name="todLegKey">The key it registered the TOD leg index under.</param>
    public G1000Waypoints(string logCategory, Func<string, Task<string>> invokeOnPfd, Func<bool> passingMuted,
        Func<double, string> distanceText, string todDistanceKey, string todLegKey)
    {
        _logCategory = logCategory;
        _invokeOnPfd = invokeOnPfd;
        _passingMuted = passingMuted;
        _distanceText = distanceText;
        _todDistanceKey = todDistanceKey;
        _todLegKey = todLegKey;
    }

    /// <summary>
    /// The Ctrl+M row, and nothing else. A monitor row needs a real variable behind it, so this
    /// one rides GPS IS ACTIVE FLIGHT PLAN — a genuine reading (is there a plan at all), cheap,
    /// and ⚠️ NOT a SimVar name any other key of the aircraft may already carry: the continuous
    /// batch sorts by SimVar NAME, so a second key on a name already in the batch shifts every later
    /// variable's slot and corrupts unrelated readouts (VAR-7). The aircraft silences it in
    /// ProcessSimVarUpdate; the passing call is spoken from the SimConnect callback below, which
    /// checks this row's mute itself.
    /// </summary>
    internal static void AddMonitorRow(Dictionary<string, SimVarDefinition> v, string key) =>
        AddMonitorRow(v, key, "GPS IS ACTIVE FLIGHT PLAN", "Waypoint Passing Call");

    /// <summary>The Ctrl+M row of the turn alert (<see cref="G1000TurnAlert"/>), as the passing call's: a genuine
    /// reading, on a SimVar name no other key has. The watcher checks its mute before it speaks.</summary>
    internal static void AddTurnAlertRow(Dictionary<string, SimVarDefinition> v, string key) =>
        AddMonitorRow(v, key, "GPS IS DIRECTTO FLIGHTPLAN", "Turn Alert");

    private static void AddMonitorRow(Dictionary<string, SimVarDefinition> v, string key, string simVar, string label)
    {
        v[key] = new SimVarDefinition
        {
            Name = simVar,
            DisplayName = label,
            Type = SimVarType.SimVar,
            Units = "Bool",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsReadOnlyStatus = true
        };
    }

    /// <summary>
    /// The G1000's own VNAV output, for the top-of-descent readout.
    ///
    /// The Working Title autopilot publishes exactly two VNAV variables (its `vNavPublisher` table,
    /// and a grep of the whole installed DA40 package, binary files included):
    ///
    ///     WTAP_VNav_Distance_To_TOD
    ///     WTAP_VNav_TOD_Leg_Index
    ///
    /// ⚠️ There is no WTAP_VNav_Path_Available. A missing L:var reads as zero, so a readout gated
    /// on it would say "No vertical path computed." every time. The leg index IS the flag: it is
    /// -1 when there is no top of descent and the index of the leg carrying it otherwise (measured
    /// live: -1 with no descent planned, on the DA40 and on the C172).
    ///
    /// The distance is in metres: read in flight on 2026-12-30, 88,310 is 47.7 NM, against the 48 of
    /// the flight plan.
    ///
    /// Registered `Units = "number"` because they are L:VARS: a converting unit makes SimConnect
    /// convert from a base unit the variable does not have. Announced only to reach the batch
    /// cache, and silenced by the aircraft in ProcessSimVarUpdate.
    /// </summary>
    internal static void AddVnavReadouts(Dictionary<string, SimVarDefinition> v, string distanceKey, string legKey)
    {
        Add(distanceKey, "WTAP_VNav_Distance_To_TOD", "Distance to Top of Descent");
        Add(legKey, "WTAP_VNav_TOD_Leg_Index", "Top of Descent Leg");

        void Add(string key, string lvar, string label)
        {
            v[key] = new SimVarDefinition
            {
                Name = lvar,
                DisplayName = label,
                Type = SimVarType.LVar,
                Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous,
                IsAnnounced = true,
                ExcludeFromMonitorManager = true,
                RenderAsReadOnlyStatus = true
            };
        }
    }

    /// <summary>A distance in nautical miles, as the G1000 shows it by default ("4.5 miles", "14 miles").</summary>
    internal static string NauticalMilesText(double nm) => nm < 10
        ? FormattableString.Invariant($"{nm:0.0} miles")
        : FormattableString.Invariant($"{nm:0} miles");

    /// <summary>
    /// The active leg's name and the one before it, read from the FLIGHT PLAN rather than from
    /// the stock GPS SimVars.
    ///
    /// ⚠️ The SimVar idents are empty on every procedure, which is most of IFR flying.
    /// `GPS WP NEXT ID` and `GPS WP PREV ID` are written by the G1000's GpsSynchronizer from
    /// `plan.getLeg(plan.activeLateralLeg).name`, off a plan-change event that does NOT fire as
    /// a procedure sequences. Measured live on a hand-built ANUT1D departure: both SimVars were
    /// empty strings while the flight plan's own getLeg(5).name returned "BI583".
    ///
    /// Distance, bearing and time are correct throughout, because those ride continuous LNAV
    /// events. Only the IDENT is missing, so only the ident is fetched here; everything else
    /// still comes from the standing SimConnect frame and needs no socket at all.
    ///
    /// ⚠️ Best-effort by design. The socket belongs to the CAS watcher and the PFD window can
    /// take it, so a failed or absent read leaves the names as they were rather than clearing
    /// them - a momentarily stale ident is worth far more than a passing call that vanishes
    /// whenever the pilot opens a display.
    /// </summary>
    /// <param name="Segment">The part of the flight plan the active leg is in, "ILS 08" or "V263"
    /// (<c>A.M.segmentName</c>): "" for one the G1000 gives no name, null while it cannot be told.</param>
    /// <remarks>One object per read, so that a waypoint is never given the segment of another moment.</remarks>
    private sealed record Legs(string Prev, string Next, string? Segment, DateTime ReadAt);

    private volatile Legs? _legs;
    private DateTime _legAskedAt = DateTime.MinValue;

    /// <summary>The leg read running, or the last one.</summary>
    internal Task LegRead { get; private set; } = Task.CompletedTask;
    private int _attached;

    internal Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;
    internal Func<int, Task> Wait { get; set; } = Task.Delay;

    /// <summary>How often to ask the display for the leg names. They change on sequencing only.</summary>
    private const int LegPollMs = 1500;

    /// <summary>
    /// How long a plan-sourced name may outrank the live SimVar.
    ///
    /// ⚠️ Without this bound Ctrl+W keeps naming the old waypoint after a Direct-To. The plan
    /// name is written only on a successful read, so anything that stops the reads freezes it,
    /// and that is routine: the names are fetched on the CAS watcher's PFD socket, Coherent GT
    /// allows exactly ONE inspector per view, and opening the PFD display window takes it.
    ///
    /// Letting a stale name lapse is safe for a Direct-To, which DOES populate the ident SimVars
    /// (unlike a SID or STAR, which is why the plan path exists at all).
    ///
    /// Sized at three poll intervals, so an answer survives a couple of missed reads, the
    /// best-effort behaviour the passing call needs.
    /// </summary>
    private const int LegFreshMs = LegPollMs * 3;

    /// <summary>
    /// Null once the plan-sourced names are too old to outrank the live SimVar, which
    /// <see cref="GpsWaypointSequencer.Read"/> takes as "fall back".
    /// </summary>
    private Legs? FreshLegs => _legs is { } legs && (Now() - legs.ReadAt).TotalMilliseconds <= LegFreshMs ? legs : null;

    /// <summary>On the UI thread, as the GPS frames and the keys are.</summary>
    private void RequestActiveLegNames(bool force = false)
    {
        if (!force && (Now() - _legAskedAt).TotalMilliseconds < LegPollMs) return;
        if (!LegRead.IsCompleted) return;
        _legAskedAt = Now();
        int attached = _attached;

        LegRead = Task.Run(async () =>
        {
            try
            {
                string r = await _invokeOnPfd(
                    // ⚠️ The full global, never a bare "A". The agent keeps its namespace in a
                    // closure and publishes only window.__MSFSBA_DA40G1000, so "A.M.x()" is a
                    // ReferenceError that a catch swallows: the leg names never arrive and
                    // every readout on a procedure says "Unnamed leg".
                    "window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.M.activeLeg()");
                if (!string.IsNullOrEmpty(r) && r.IndexOf('|') >= 0 && attached == Volatile.Read(ref _attached))
                {
                    var parts = r.Split('|');
                    string? segment = parts.Length > 2 && parts[2].Trim() is var s && s != "?" ? s : null;
                    // ⚠️ Stamped only here, on a read that actually answered. A stamp moved
                    // when the request was ISSUED would call a permanently failing socket
                    // fresh and freeze the ident (see LegFreshMs).
                    _legs = new Legs(parts[0].Trim(), parts[1].Trim(), segment, Now());
                }
            }
            catch (Exception ex) { Utils.Logging.Log.Debug(_logCategory, $"Active leg read: {ex.Message}"); }
        });
    }

    /// <summary>One frame with the plan's names, and the segment of the waypoint it names. The segment is null when it is not
    /// known, and when the name is the SimVar's: that one may be from before the leg changed.</summary>
    private (GpsWaypointSequencer.Reading Reading, string? Segment) ReadFrame(SimConnectManager.GpsWaypointData data)
    {
        var legs = FreshLegs;
        var reading = GpsWaypointSequencer.Read(data, _lastNextId, legs?.Next, legs?.Prev);
        return (reading, legs != null && (legs.Next.Length > 0 || reading.NextId.Length == 0) ? legs.Segment : null);
    }

    /// <summary>
    /// The segment the aeroplane is in, and whether a passing call has said it. ⚠️ Any change starts it unsaid, not only one
    /// at a passing: a Direct-To or an activated approach moves the flight into another segment with nothing passed and nothing
    /// said, and the next passing call then says where it is, once.
    /// </summary>
    private string _segment = "";
    private bool _segmentSaid;

    private ScreenReaderAnnouncer? _announcer;
    private SimConnectManager? _simConnect;
    private string? _lastNextId;

    public void Attach(SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        Stop();
        _simConnect = simConnect;
        _announcer = announcer;
        simConnect.GpsWaypointReceived += OnGpsWaypoint;
    }

    public void Stop()
    {
        if (_simConnect != null) _simConnect.GpsWaypointReceived -= OnGpsWaypoint;
        _simConnect = null;
        _announcer = null;
        _lastNextId = null;
        // An aircraft switch or a reconnect must leave no old name to outrank the SimVar, nor a read
        // still on its way to bring one.
        Interlocked.Increment(ref _attached);
        _legs = null;
        _legAskedAt = DateTime.MinValue;
        _segment = "";
        _segmentSaid = false;
        _nextFrame.TrySetResult();
    }

    // Completed by the next frame, for a key that waits for one.
    private TaskCompletionSource _nextFrame = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _passings;

    internal void OnGpsWaypoint(object? sender, SimConnectManager.GpsWaypointData data)
    {
        try
        {
            RequestActiveLegNames();

            var (reading, segment) = ReadFrame(data);
            _lastNextId = reading.NextId;
            if (segment != null && segment != _segment) (_segment, _segmentSaid) = (segment, false);

            if (reading.PassedId.Length == 0) return;

            // ⚠️ This speaks from a SimConnect callback, OUTSIDE the wrap MainForm puts around
            // ProcessSimVarUpdate, so it must check the mute itself — the same rule the baro
            // settle timer and the A32NX armed-altitude flush follow.
            if (_passingMuted()) return;

            // Immediate, not queued: a controller expects the report within seconds, and a
            // passing that arrives behind a queue of scan chatter is a passing the pilot
            // reports late. Same reasoning as the settled altimeter value.
            bool say = segment is { Length: > 0 } && !_segmentSaid;
            _segmentSaid |= say;
            _passings++;
            _announcer?.AnnounceImmediate(GpsWaypointSequencer.ComposePassing(
                reading with { Segment = say ? segment : null }, _distanceText));
        }
        catch (Exception ex)
        {
            Utils.Logging.Log.Debug(_logCategory, $"Waypoint sequencer: {ex.Message}");
        }
        finally
        {
            var waiting = _nextFrame;
            _nextFrame = new(TaskCreationOptions.RunContinuationsAsynchronously);
            waiting.TrySetResult();
        }
    }

    /// <summary>How long Ctrl+W waits for the leg to be read (about 12 ms with the display there), and then, only when it
    /// is another leg than the last one read, for the once-a-second frame that has its distance.</summary>
    private const int LegWaitMs = 400, FrameWaitMs = 1500;

    /// <summary>
    /// Answers Ctrl+W: the leg read now, so a Direct-To or an approach just activated is named by
    /// this press, with the last DELIVERED frame's distance, bearing and time. Never a fresh
    /// request for the frame: it is a standing once-a-second subscription, and re-issuing its id
    /// as a one-shot would cancel it outright.
    /// </summary>
    public async Task SayWaypointAsync(ScreenReaderAnnouncer announcer)
    {
        try
        {
            int attached = _attached, passings = _passings;
            var before = _legs;
            RequestActiveLegNames(force: true);
            await Task.WhenAny(LegRead, Wait(LegWaitMs));
            // ⚠️ The last frame's distance is still the old leg's.
            if (_legs is { } now && before != null && (now.Next, now.Prev) != (before.Next, before.Prev))
                await Task.WhenAny(_nextFrame.Task, Wait(FrameWaitMs));
            if (attached != _attached) return;     // another aircraft

            string said = ComposeWaypointReadout();
            // A passing called while this waited is not cut off.
            if (passings != _passings) announcer.Announce(said);
            else announcer.AnnounceImmediate(said);
        }
        catch (Exception ex) { Utils.Logging.Log.Debug(_logCategory, $"Waypoint readout: {ex.Message}"); }
    }

    private string ComposeWaypointReadout()
    {
        if (_simConnect?.LastGpsWaypoint is not { } last) return "Waypoint information not available yet.";
        var (reading, segment) = ReadFrame(last);
        return GpsWaypointSequencer.ComposeReadout(reading with { Segment = segment }, _distanceText);
    }

    /// <summary>Answers D — distance and time to the destination, from the standing GPS frame.</summary>
    public string ComposeDestinationReadout()
    {
        var last = _simConnect?.LastGpsWaypoint;
        return last == null
            ? "Destination information not available yet."
            : GpsWaypointSequencer.ComposeDestination(last.Value, _distanceText);
    }

    /// <summary>Answers Shift+D — top of descent, from the G1000's own VNAV, with the time at the
    /// ground speed of the standing GPS frame.</summary>
    public string ComposeTopOfDescentReadout(SimConnectManager simConnect)
    {
        // A leg index of -1 means the navigator has no top of descent; anything from 0 up is
        // the leg that carries it. See AddVnavReadouts for why this is not a flag.
        double leg = simConnect.GetCachedVariableValue(_todLegKey) ?? -1;
        double tod = simConnect.GetCachedVariableValue(_todDistanceKey) ?? 0;
        return GpsWaypointSequencer.ComposeTopOfDescent(leg >= 0, tod, _distanceText,
            _simConnect?.LastGpsWaypoint?.GroundSpeedKnots);
    }
}
