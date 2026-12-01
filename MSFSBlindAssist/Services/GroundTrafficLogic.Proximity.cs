namespace MSFSBlindAssist.Services;

internal static partial class GroundTrafficLogic
{
    /// <summary>Opening faster than this is "moving away": 20 ft per 3 s, the rule the 3 s poll had.</summary>
    public const double MovingAwayFtPerSec = 20.0 / 3.0;
    /// <summary>A same-or-lower zone re-entry within this of the last callout for that aircraft is not re-announced.</summary>
    public const int EscalationRepeatWindowMs = 15000;
    /// <summary>Caution/Warning — and now converging — are for traffic within ±this of the nose.</summary>
    public const double ForwardArcDeg = 120.0;
    /// <summary>A pilot moving at least this fast can act on traffic from any direction.</summary>
    public const double ConvergingOwnMovingKts = 3.0;
    /// <summary>
    /// Inside the repeat window, a WARNING re-entry is spoken again once the aircraft is this much closer
    /// than when "Stop" was last spoken — the pilot resumed closing on it. Caution keeps R8: complying
    /// with "Slow down" never earns another one inside the window.
    /// </summary>
    public const double EscalationReclosureFt = 50.0;

    /// <summary>
    /// Is the aircraft opening from us? Judged as a RATE (PR #247 review R8): the old per-evaluation
    /// 20 ft threshold was sized for a 3 s cycle and became three times stricter at 1 s.
    /// </summary>
    public static bool IsMovingAway(double previousDistFt, DateTime previousUtc, double distFt, DateTime nowUtc)
    {
        if (double.IsNaN(previousDistFt) || previousDistFt >= double.MaxValue) return false;
        double dt = (nowUtc - previousUtc).TotalSeconds;
        if (dt <= 0.0) return false;
        return (distFt - previousDistFt) / dt >= MovingAwayFtPerSec;
    }

    // ── Moving away judged from MOTION (PR #247 author's fix, 9190e869) ─────────────────────────────
    // IsMovingAway needs two evaluations, so traffic pulling away was still "Stop, … very close" on the
    // first evaluation that saw it — a pilot creeping up behind a departing aircraft, in the author's
    // simulated traffic. These are OR'd with it.

    /// <summary>Opening this fast (m/s, about 2 kt) is moving away: <see cref="IsOpeningByMotion"/>, <see cref="IsLeadGrowing"/>.</summary>
    public const double MovingAwayMinOpeningMps = 1.0;

    /// <summary>
    /// How fast the gap is opening NOW, in m/s — negative when closing: the traffic's velocity relative to
    /// ours (<paramref name="relVx"/>, <paramref name="relVy"/>, m/s east and north) along the line of sight
    /// to it (<paramref name="rx"/>, <paramref name="ry"/>, its offset in metres, <see cref="ToLocal"/>).
    /// 0 when the two are within a metre.
    /// </summary>
    public static double OpeningSpeedMps(double rx, double ry, double relVx, double relVy)
    {
        double r = Math.Sqrt(rx * rx + ry * ry);
        return r < 1.0 ? 0.0 : (rx * relVx + ry * relVy) / r;
    }

    // ── The lead's rate over a few seconds (VirtualPilot traffic A/B, 2026-09-24) ──────────────────────
    // One second is not enough to judge the lead. The pilot's own position on the route jitters as they
    // turn (a projection snapping between segments), so a leader pulling away round a bend can read a
    // lead that SHRINKS for one sample (KPHX 08 → A8: 181 → 177 m with the leader 10 m/s faster), while
    // the straight-line gap is genuinely closing there because the leader moves sideways. That one sample
    // released a held "Stop" and spoke "Stop, … very close" about an aircraft pulling away along the
    // route: 138 such calls over 3,478 simulated taxis. A rate across LeadRateWindowSeconds rides over it.

    /// <summary>The span (seconds) the lead's rate is measured across: <see cref="LeadRateMps"/>.</summary>
    public const double LeadRateWindowSeconds = 2.0;

    /// <summary>Samples spanning less than this (seconds) give no rate: <see cref="LeadRateMps"/>.</summary>
    public const double LeadRateMinSpanSeconds = 1.5;

    /// <summary>
    /// Appends the traffic's lead along the route (<paramref name="aheadM"/>) at <paramref name="nowUtc"/>
    /// and drops samples older than the window. A gap of 10 s or more since the last sample restarts the
    /// history, as <see cref="IsLeadGrowing"/> refuses a rate across one.
    /// </summary>
    public static void AddLeadSample(List<(DateTime Utc, double AheadM)> samples, DateTime nowUtc, double aheadM)
    {
        if (samples.Count > 0 && (nowUtc - samples[^1].Utc).TotalSeconds >= 10.0) samples.Clear();
        samples.Add((nowUtc, aheadM));
        while (samples.Count > 1 && (nowUtc - samples[0].Utc).TotalSeconds > LeadRateWindowSeconds + 0.05)
            samples.RemoveAt(0);
    }

    /// <summary>
    /// How fast the traffic's lead along the route is changing (m/s, negative when the pilot is closing
    /// on it) across the oldest and newest samples of <see cref="AddLeadSample"/>'s window; null when they
    /// span less than <see cref="LeadRateMinSpanSeconds"/>.
    /// </summary>
    public static double? LeadRateMps(IReadOnlyList<(DateTime Utc, double AheadM)> samples)
    {
        if (samples.Count < 2) return null;
        double dt = (samples[^1].Utc - samples[0].Utc).TotalSeconds;
        if (dt < LeadRateMinSpanSeconds) return null;
        return (samples[^1].AheadM - samples[0].AheadM) / dt;
    }

    /// <summary>
    /// Is the traffic's lead ALONG THE ROUTE growing at <see cref="MovingAwayMinOpeningMps"/> or more? For
    /// traffic on the route ahead the straight-line gap is the wrong measure through a bend: an aircraft
    /// rounding a corner ahead moves sideways to the line of sight while pulling away along the route.
    /// <paramref name="previousAheadM"/> is its lead at the previous evaluation (NaN when it was not on the
    /// route ahead then); two leads less than 0.2 s or 10 s or more apart are no basis for a rate.
    /// </summary>
    public static bool IsLeadGrowing(double previousAheadM, DateTime previousUtc, double aheadM, DateTime nowUtc)
    {
        if (double.IsNaN(previousAheadM) || double.IsNaN(aheadM)) return false;
        double dt = (nowUtc - previousUtc).TotalSeconds;
        if (dt <= 0.2 || dt >= 10.0) return false;
        return (aheadM - previousAheadM) / dt >= MovingAwayMinOpeningMps;
    }

    /// <summary>
    /// Moving away judged from motion: MOVING traffic (at least <see cref="MovingTrafficKts"/>) whose
    /// relative velocity opens the gap at <see cref="MovingAwayMinOpeningMps"/> or more
    /// (<paramref name="openingMps"/>, <see cref="OpeningSpeedMps"/>), or whose lead along the route is
    /// growing that fast (<paramref name="leadGrowing"/>, <see cref="IsLeadGrowing"/>). The monitor ORs it
    /// with <see cref="IsMovingAway"/>. A parked aircraft never moves away by this test.
    /// </summary>
    public static bool IsOpeningByMotion(double trafficGsKts, double openingMps, bool leadGrowing)
        => trafficGsKts >= MovingTrafficKts && (openingMps >= MovingAwayMinOpeningMps || leadGrowing);

    // ── A "Stop" withheld while the traffic opens stays withheld while it keeps pulling away ──────────
    // (PR #247 integration review Q2.) A withheld Warning is never recorded, so once the traffic stops
    // opening the next evaluation says "Stop" — which closed the swallowed "Stop" of a leader that pulls
    // away and stops again ahead. But "stops opening" also comes while it is still pulling away slowly: a
    // pilot following a departing leader out of a queue, catching up to its speed, brought the opening
    // below MovingAwayMinOpeningMps and heard "Stop" with the gap still growing. So once a "Stop" has been
    // withheld BECAUSE the traffic was opening, it is HELD — still unrecorded — until the traffic stops or
    // closes on the pilot. Never "recorded until the traffic stops": a leader that slows to 4 kt without
    // stopping would then never earn "Stop" as the pilot closes on it.

    /// <summary>
    /// A held "Stop" (<see cref="IsMovingAwayOrHeld"/>) is released once the pilot closes on the traffic at
    /// this speed (m/s) or faster.
    /// </summary>
    public const double HeldStopReleaseClosingMps = 0.5;

    /// <summary>
    /// Below this GAP (feet, [TRF-12]; it was 200 ft centre to centre, which for the reference widebodies is
    /// nose to tail: about to touch) the HELD branch of <see cref="IsMovingAwayOrHeld"/> is never held back,
    /// whatever the speeds say (PR #247 integration review R1): that branch otherwise leaves a pilot closing
    /// on a leader that is still moving at <see cref="MovingTrafficKts"/> or more, at under
    /// <see cref="HeldStopReleaseClosingMps"/>, unwarned at ANY gap until the leader stops or closes faster.
    /// Sized like the zone thresholds themselves — roughly two widebodies' combined half-length (the Warning
    /// zone's own sizing works out to about 203 ft for two 787s). Scoped to the held branch only — traffic
    /// that is GENUINELY opening right now (<paramref name="openingNow"/> below) is still never given a
    /// "Stop" this close in either; a leader accelerating away from inside the floor is not a threat.
    /// </summary>
    public const double StopHoldFloorFt = 15.0;

    /// <summary>
    /// Is the traffic moving away, for its zone callouts — withheld, as traffic pulling away is? Yes while it
    /// is opening now (<paramref name="openingNow"/>: <see cref="IsMovingAway"/> or
    /// <see cref="IsOpeningByMotion"/>) — this half is unconditional, however close the gap: traffic actually
    /// accelerating away is not a threat regardless of distance. And while a "Stop" withheld because it was
    /// opening is held (<paramref name="stopHeld"/>, <see cref="StopHeldAfterMovingAway"/>), still yes as long
    /// as the traffic is MOVING (at least <see cref="MovingTrafficKts"/>), not closing at
    /// <see cref="HeldStopReleaseClosingMps"/> or more (<paramref name="openingMps"/>,
    /// <see cref="OpeningSpeedMps"/>, negative when closing), and the gap (<paramref name="distFt"/>) is still
    /// outside <see cref="StopHoldFloorFt"/> (PR #247 integration review R1) — that HELD half releases at the
    /// floor whatever the speeds say, because it is no longer evidence the traffic is opening, only that it
    /// once was. It speaks once the traffic stops, closes, or the gap shrinks to the floor.
    /// </summary>
    public static bool IsMovingAwayOrHeld(bool openingNow, bool stopHeld, double trafficGsKts, double openingMps,
        double distFt = double.PositiveInfinity)
        => openingNow
           || (stopHeld && trafficGsKts >= MovingTrafficKts && openingMps > -HeldStopReleaseClosingMps
               && distFt > StopHoldFloorFt);

    /// <summary>A pilot told to stop takes this long (seconds) to hear it and start braking.</summary>
    public const double StopReactionSec = 3.0;
    /// <summary>Braking a pilot applies without throwing the cabin forward, m/s².</summary>
    public const double GentleBrakingMps2 = 1.0;

    /// <summary>
    /// The distance (feet) added to every zone boundary at <paramref name="ownGsKts"/>, so that a pilot who
    /// acts on the callout is stopped AT the boundary and not past it: <paramref name="linearSec"/> seconds
    /// of travel, or the distance a <see cref="StopReactionSec"/> reaction and braking at
    /// <see cref="GentleBrakingMps2"/> take, whichever is more. Braking distance grows with the SQUARE of
    /// the speed: the seven seconds alone are generous at 10 kt (36 m against 29) and short from about
    /// 16 kt up (at 30 kt 108 m against 165). Every pilot brakes differently; this is the gentle one, and
    /// a pilot who brakes harder simply stops with more room. The braking term is that of
    /// <see cref="GentleBrakingMaxKts"/> at most: faster than a taxi (a landing exit at 45 kt) nobody is
    /// braking gently, and gentle braking from there would put "Stop" 370 m out.
    /// <para>Against traffic that is itself MOVING AWAY at <paramref name="recedingKts"/> (the aircraft
    /// being followed) the boundary is the following distance: the worst it can do is brake, and braking
    /// as gently it still rolls its own braking distance on, so that much is not needed; and the seconds
    /// of travel are those of the speed the gap closes at. Followed at its own speed that leaves the
    /// reaction time alone (23 m at 15 kt), where the lead for a parked aircraft (54 m) said "Stop" to
    /// every pilot following another at 80 m.</para>
    /// </summary>
    public static double ZoneLeadFt(double ownGsKts, double linearSec, double recedingKts = 0.0)
    {
        double v = Math.Max(0.0, ownGsKts) * KtsToMps, braking = Math.Min(v, GentleBrakingMaxKts * KtsToMps);
        double its = Math.Min(Math.Max(0.0, recedingKts) * KtsToMps, braking);
        double stoppingM = braking * StopReactionSec + (braking * braking - its * its) / (2.0 * GentleBrakingMps2);
        return Math.Max(Math.Max(0.0, v - its) * linearSec, stoppingM) * FeetPerMetre;
    }

    /// <summary>The fastest taxi the gentle-braking lead is worked out for (knots).</summary>
    public const double GentleBrakingMaxKts = 30.0;

    /// <summary>
    /// Is the aircraft "Stop" was said for out of the way? Either it is no longer in the arc the pilot
    /// travels into (it has gone by, or the pilot has passed it), or it is MOVING, the gap to it is
    /// opening at <see cref="MovingAwayMinOpeningMps"/> or more and is beyond the "Slow down" distance
    /// (<paramref name="cautionGapFt"/>). Never for a stopped aircraft still in that arc, however far
    /// back the pilot stopped: at 30 kt "Stop" comes with 195 m to go, and the aircraft ahead is no
    /// clearer for the pilot having braked early.
    /// </summary>
    public static bool IsClearOf(bool inArcOfTravel, double trafficGsKts, double openingMps, double gapFt, double cautionGapFt)
        => !inArcOfTravel
           || (trafficGsKts >= MovingTrafficKts && openingMps >= MovingAwayMinOpeningMps && gapFt > cautionGapFt);

    /// <summary>"Clear of …" waits this long after its "Stop": never the two in one breath.</summary>
    public const double ClearMinSecondsAfterStop = 3.0;

    /// <summary>
    /// After a zone callout was withheld as moving away (<see cref="IsMovingAwayOrHeld"/>): is a "Stop" held
    /// now? Yes when what was withheld is a Warning ESCALATION (<paramref name="newZone"/> Warning, above
    /// <paramref name="currentZone"/> — left unrecorded by <see cref="ZoneToRecordWhenWithheld"/>); no once
    /// the zone is below Warning, where no "Stop" is due; otherwise (a Warning already recorded, so no
    /// escalation) as it was (<paramref name="stopHeld"/>).
    /// </summary>
    public static bool StopHeldAfterMovingAway(GroundZone newZone, GroundZone currentZone, bool stopHeld)
        => newZone == GroundZone.Warning && (currentZone < GroundZone.Warning || stopHeld);

    /// <summary>
    /// Announce this zone change? Only an escalation (<paramref name="newZone"/> above
    /// <paramref name="currentZone"/>). Awareness needs <see cref="EscalationRepeatWindowMs"/> since the
    /// last callout for this aircraft. Caution/Warning need a zone ABOVE the last one spoken for it, or
    /// the window — so complying with "Slow down" (which moves the speed-scaled boundary and silently
    /// drops the zone) does not earn another "Slow down" seconds later, while Caution → Warning is
    /// never suppressed (R8). A WARNING re-entry inside the window is also spoken once the aircraft is
    /// <see cref="EscalationReclosureFt"/> closer (<paramref name="distFt"/>) than when "Stop" was last
    /// spoken (<paramref name="lastSpokenDistFt"/>): the pilot resumed closing on it, and a "Stop" must
    /// not be swallowed (PR #247 B1 review I3). Without both distances (NaN) that rule does not apply;
    /// it never applies to Caution (PR #247 B2 review: it reversed R8 for a pilot who COMPLIED with
    /// "Slow down") or to Awareness.
    /// </summary>
    public static bool ShouldAnnounceEscalation(GroundZone newZone, GroundZone currentZone,
        GroundZone lastSpokenZone, DateTime lastSpokenUtc, DateTime nowUtc,
        double distFt = double.NaN, double lastSpokenDistFt = double.NaN)
    {
        if (newZone == GroundZone.None || newZone <= currentZone) return false;
        bool windowElapsed = (nowUtc - lastSpokenUtc).TotalMilliseconds >= EscalationRepeatWindowMs;
        if (newZone == GroundZone.Awareness) return windowElapsed;
        if (newZone > lastSpokenZone || windowElapsed) return true;
        return newZone == GroundZone.Warning
               && double.IsFinite(distFt) && double.IsFinite(lastSpokenDistFt)
               && distFt <= lastSpokenDistFt - EscalationReclosureFt;
    }

    /// <summary>
    /// The zone to record when an escalation was NOT announced. A withheld WARNING escalation is not
    /// recorded — it is judged again next evaluation, so "Stop" is not swallowed for good (I3). Everything
    /// else withheld — a de-escalation, a Caution re-entry, an Awareness ping — is recorded silently (R8).
    /// </summary>
    public static GroundZone ZoneToRecordWhenWithheld(GroundZone newZone, GroundZone currentZone)
        => newZone > currentZone && newZone == GroundZone.Warning ? currentZone : newZone;

    /// <summary>
    /// A converging callout needs the traffic in the forward arc, or the pilot moving (R9): a stopped
    /// pilot cannot act on traffic closing from behind, which in a queue is every aircraft joining it.
    /// </summary>
    public static bool ConvergingAllowed(double relBearingDeg, double ownGsKts)
        => Math.Abs(AngleDiff(relBearingDeg, 0.0)) <= ForwardArcDeg || ownGsKts >= ConvergingOwnMovingKts;

    /// <summary>Traffic at or above this ground speed is MOVING: its straight-line track predicts something.</summary>
    public const double MovingTrafficKts = 3.0;
    /// <summary>
    /// A predicted closest approach under this makes moving traffic a route threat (<see cref="IsRouteThreat"/>):
    /// metres of GAP between the two outlines at that moment ([TRF-12]; it was 60 m between the reported points).
    /// </summary>
    public const double ThreatDcpaM = 30.0;
    /// <summary>That closest approach must come within this many seconds (<see cref="IsRouteThreat"/>).</summary>
    public const double ThreatMaxTcpaSec = 30.0;

    /// <summary>
    /// May this aircraft earn "Slow down"/"Stop"? Only as a real threat: in the pilot's path
    /// (<paramref name="inPath"/>: within the pass clearance of the strip the own wings sweep along the
    /// route, or of the straight line of travel when no route is followed, [TRF-17]), very close
    /// (<paramref name="veryClose"/>: nearer than aircraft are meant to pass, or inside the fixed Warning
    /// gap straight ahead), or MOVING (at least <see cref="MovingTrafficKts"/>) with a predicted closest
    /// approach under <see cref="ThreatDcpaM"/> within <see cref="ThreatMaxTcpaSec"/>, unless it simply
    /// passes beside (<paramref name="passesClear"/>, <see cref="PassesClear"/>).
    /// Anything else drops to an Awareness ping, which can still escalate later.
    /// <para>The closest approach is a threat test for moving traffic ONLY (PR #247 author's fix, 9190e869).
    /// For a parked aircraft it assumes the pilot keeps going straight, and where the route bends toward
    /// one before turning away it predicted a near pass the route never makes: "Slow down, … ahead, 160
    /// metres" (and "Stop" at speed) for aircraft parked 100 m beside the route — 421 such calls in his
    /// simulated-traffic runs over 100 airports. A parked aircraft is a threat through the route or by
    /// being very close, as before.</para>
    /// </summary>
    public static bool IsRouteThreat(bool inPath, double dcpaM, double tcpaSec, double trafficGsKts, bool veryClose,
        bool passesClear = false)
        => inPath
           || (trafficGsKts >= MovingTrafficKts && !passesClear && dcpaM < ThreatDcpaM && tcpaSec <= ThreatMaxTcpaSec)
           || veryClose;

    // ── Passing beside an aircraft: the clearance aerodromes are built to ─────────────────────────
    // Aerodromes put aircraft closer together than any round "very close" distance: ICAO Annex 14
    // (3.13.6, clearance distances on aircraft stands) asks for 7.5 m between an aircraft of code D, E or
    // F and the next aircraft or object, 4.5 m for code C, 3 m for A and B, and parallel taxiways leave
    // 8 to 11 m between the wingtips of the largest aircraft they take. With "very close" at a 50 ft gap
    // and the path as a 60 m band round the route, an A350 passing a 777 on the parallel taxiway (76 m
    // between centre lines, 11 m between wingtips) was "Stop", every aircraft going the other way there
    // was "converging", "Slow down", "Stop", and an A320 stopped on a parallel 44 m away was "in the way".

    /// <summary>Wing spans from which an aircraft is ICAO aerodrome code C, and code D (metres).</summary>
    public const double CodeCMinSpanM = 24.0, CodeDMinSpanM = 36.0;

    /// <summary>
    /// The clear space two aircraft may pass with: under it, a stopped aircraft beside the path is "very
    /// close", and one whose outline comes that near the strip the own wings sweep is IN THE WAY. Two
    /// thirds of the ICAO stand clearance for the larger of the two (5 m from code D up, 3 m for code C,
    /// 2 m below): at the full figure every stand built exactly to the standard, with an aircraft parked a
    /// little off its mark, would be a coin toss between silence and "Stop".
    /// </summary>
    public static double PassClearanceM(double wingspanAM, double wingspanBM)
    {
        double span = Math.Max(wingspanAM, wingspanBM);
        return span >= CodeDMinSpanM ? 5.0 : span >= CodeCMinSpanM ? 3.0 : 2.0;
    }

    /// <summary>Traffic within this of the path's direction, either way along it, moves PARALLEL to it.</summary>
    public const double ParallelMaxDeg = 20.0;

    /// <summary>
    /// Moving traffic that will pass beside the pilot and never come nearer than aerodromes are built for:
    /// it moves parallel to the pilot's path (<paramref name="offPathDeg"/>, the angle between its
    /// direction of travel and the path, either way along it) and its outline stays
    /// <paramref name="lateralClearanceM"/> clear of the strip the own wings sweep. Its closest approach is
    /// a small number that means nothing: it is no threat, earns no "converging" and no lead.
    /// </summary>
    public static bool PassesClear(double trafficGsKts, double offPathDeg, double lateralClearanceM, double passClearanceM)
    {
        double off = Math.Abs(AngleDiff(offPathDeg, 0.0));
        return trafficGsKts >= MovingTrafficKts && (off <= ParallelMaxDeg || off >= 180.0 - ParallelMaxDeg)
               && lateralClearanceM >= passClearanceM;
    }

    // ── Only the first aircraft on the route ahead is called (PR #247 author's fix, 9190e869) ─────────
    // The author's "shadowed" traffic: an aircraft queued beyond the FIRST one on the route ahead cannot
    // be reached without passing it, so it is not called on its own — a three-aircraft queue was announced
    // as three "on your route" calls, then three "Slow down"s, each cutting off the last. The queue
    // position covers them.
    //
    // Only traffic that OCCUPIES the route can be that first (PR #247 integration review Q3): an aircraft
    // merely CROSSING it inside the 30 m band will be gone before the pilot gets there, yet as the first
    // it silenced the aircraft stopped on the route beyond it — no "on your route", no "Slow down", only
    // "Stop" — and it held back head-on traffic's "coming toward you" from 1,100 to 500 feet (about 15 s
    // at the reviewer's speeds). Head-on traffic is never queued behind the first either: it is coming
    // at the pilot, whatever holds the route between them.

    /// <summary>
    /// How much further along the route than the first aircraft on it another must be to count as queued
    /// behind it: two side by side on one taxiway are both first.
    /// </summary>
    public const double QueuedBehindFirstGapM = 10.0;

    /// <summary>
    /// Does this traffic OCCUPY the route — stopped on it or moving along it
    /// (<see cref="RouteRelativeMotion.Stopped"/>, <see cref="RouteRelativeMotion.Along"/>), rather than
    /// crossing it or coming head-on? Only such traffic can hide what is beyond it (<see cref="FirstOnRouteAheadM"/>).
    /// </summary>
    public static bool OccupiesRoute(RouteRelativeMotion? routeMotion)
        => routeMotion is RouteRelativeMotion.Stopped or RouteRelativeMotion.Along;

    /// <summary>
    /// The along-route distance of the FIRST aircraft on the route ahead — among the traffic ON it
    /// (<c>OnRouteAhead</c>) that OCCUPIES it (<see cref="OccupiesRoute"/>, from its <c>RouteMotion</c>),
    /// the smallest distance ahead, the one the pilot would reach first — or null when no such traffic is
    /// on the route ahead. Traffic crossing the route or coming head-on on it is never the first.
    /// </summary>
    public static double? FirstOnRouteAheadM(IEnumerable<(bool OnRouteAhead, double AheadM, RouteRelativeMotion? RouteMotion)> traffic)
    {
        double? first = null;
        foreach (var (onRouteAhead, aheadM, routeMotion) in traffic)
            if (onRouteAhead && OccupiesRoute(routeMotion) && (first is not double f || aheadM < f)) first = aheadM;
        return first;
    }

    /// <summary>
    /// Queued behind the first aircraft on the route ahead: on the route ahead itself, more than
    /// <see cref="QueuedBehindFirstGapM"/> further along than that first one (<paramref name="firstAheadM"/>,
    /// <see cref="FirstOnRouteAheadM"/>), and not coming head-on (<paramref name="routeMotion"/>
    /// <see cref="RouteRelativeMotion.Toward"/> never is). It gets no on-route callout, and its zone callouts
    /// are withheld unless it is very close (<see cref="WithholdsZoneBehindFirst"/>).
    /// </summary>
    public static bool IsQueuedBehindFirst(bool onRouteAhead, double aheadM, double? firstAheadM, RouteRelativeMotion? routeMotion)
        => onRouteAhead && routeMotion != RouteRelativeMotion.Toward
           && firstAheadM is double first && aheadM > first + QueuedBehindFirstGapM;

    /// <summary>
    /// A zone callout for an aircraft queued behind the first (<see cref="IsQueuedBehindFirst"/>) is
    /// withheld unless it is very close: "Stop" (<see cref="GroundZone.Warning"/>) is never withheld.
    /// </summary>
    public static bool WithholdsZoneBehindFirst(bool queuedBehindFirst, GroundZone zone)
        => queuedBehindFirst && zone < GroundZone.Warning;
}
