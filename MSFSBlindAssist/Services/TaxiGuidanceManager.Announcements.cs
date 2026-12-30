using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Settings;

namespace MSFSBlindAssist.Services;

public partial class TaxiGuidanceManager
{
    /// <summary>Uncharted crossings shorter than this skip the spoken entering/exit
    /// narration — the hop is over before the sentence finishes.</summary>
    private const double UNCHARTED_ANNOUNCE_MIN_M = 40.0;

    // The bend whose one notice was said at its first corner. A new route is another object, so nothing has to clear it.
    private RouteAhead.SaidBend? _saidBend;

    // Whether the aircraft had to turn onto the current segment, and whether it has.
    private TaxiRoute? _ontoSegmentRoute;
    private int _ontoSegmentIndex = -1;
    private bool _ontoSegmentByTurn, _ontoSegmentMade;

    // The junction whose notice waits for its own "… now", and how far before it that "now" is said.
    private TaxiRoute? _awaitedNowRoute;
    private int _awaitedNowIndex = -1;
    private double _awaitedNowMetres;

    /// <summary>
    /// Judged by the heading, every frame: the cursor moves to a segment <see cref="WAYPOINT_CAPTURE_RADIUS_M"/> before its start,
    /// the aircraft still pointing along the one before, and by distance alone the turn onto it counted as made a quarter of the way
    /// round an arc. Never the route's first segment, which the aircraft may join from any side, nor one within the capture radius:
    /// the cursor leaves it before the aircraft is there, so the turn made is the two together.
    /// </summary>
    private void NoteTurnOntoSegment(TaxiRouteSegment currentSeg)
    {
        bool pointsAlongIt = Math.Abs(NormalizeAngle(currentSeg.BearingDegrees - _lastHeading)) < RouteAhead.StraightDegrees;
        if (!ReferenceEquals(_ontoSegmentRoute, _route) || _ontoSegmentIndex != _currentSegmentIndex)
        {
            (_ontoSegmentRoute, _ontoSegmentIndex, _ontoSegmentMade) = (_route, _currentSegmentIndex, false);
            _ontoSegmentByTurn = !pointsAlongIt && _currentSegmentIndex > 0 && currentSeg.DistanceMeters > WAYPOINT_CAPTURE_RADIUS_M;
        }
        _ontoSegmentMade |= pointsAlongIt;
    }

    private void CheckUpcomingAnnouncements(double distToTargetM, TaxiRouteSegment currentSeg, double arrivalRadius)
    {
        if (_route == null) return;
        NoteTurnOntoSegment(currentSeg);

        // Uncharted-crossing narration. Entering the synthetic segment gets an
        // IMMEDIATE explanation — the tone is about to steer across pavement the
        // data knows nothing about, and unexplained that reads as guidance gone
        // mad (the LMML wander this feature replaces). Advancing off it gets the
        // one-shot all-clear so the pilot knows the tone is back on real taxiways.
        if (currentSeg.IsUncharted)
        {
            // Trivial hops (a tiny modelling gap the crossing happened to bridge)
            // don't earn the full speech — the crossing is over before it finishes.
            if (_unchartedAnnouncedIdx != _currentSegmentIndex &&
                currentSeg.DistanceMeters >= UNCHARTED_ANNOUNCE_MIN_M)
            {
                _unchartedAnnouncedIdx = _currentSegmentIndex;
                AnnounceInstruction(
                    $"Entering uncharted apron. No taxiway data for the next " +
                    $"{FormatDistance(currentSeg.DistanceMeters)}. Follow the tone slowly. " +
                    "Guidance resumes on the far side.");
            }
        }
        else if (_unchartedAnnouncedIdx >= 0 && _currentSegmentIndex > _unchartedAnnouncedIdx)
        {
            _unchartedAnnouncedIdx = -1;
            AnnounceInstruction("Back on charted taxiways.");
        }

        // A Turn pick's off-chart leg: said once on entering it, so the pilot knows the tone is about
        // to leave the taxi line on purpose and which way the turn at its end goes. Same length floor
        // as the apron crossing; nothing is said on leaving it (the turn and taxiway callouts cover that).
        // A leg that is segment 0 is reached on the first taxiing frame, right after the start utterance
        // (the off-chart note, any runway-with-no-hold warning): held through the start grace window like
        // the advance notice, the latch left unset, unless the gate projects it would be lost. It is lost
        // once AdvanceSegment leaves the leg, WAYPOINT_CAPTURE_RADIUS_M short of its end node, which is
        // what distToTargetM measures to here.
        if (currentSeg.IsOffChartTurn
            && _offChartLegAnnouncedIdx != _currentSegmentIndex
            && currentSeg.DistanceMeters >= UNCHARTED_ANNOUNCE_MIN_M
            && _route.TurnPicks.FirstOrDefault(p => p.FirstSegmentAfterDeparture == _currentSegmentIndex) is { } legPick
            && !StartWarningChatterGate.ShouldHold(
                MSFSBlindAssist.Utils.SimClock.UtcNow, _startChatterSuppressUntil,
                distToTargetM, WAYPOINT_CAPTURE_RADIUS_M, _lastGroundSpeedKts))
        {
            _offChartLegAnnouncedIdx = _currentSegmentIndex;
            AnnounceInstruction(TurnPickMessages.EnteringLeg(
                legPick.Side, legPick.TaxiwayName, FormatDistance(currentSeg.DistanceMeters)));
        }

        int nextIdx = _currentSegmentIndex + 1;
        if (nextIdx >= _route.Segments.Count)
        {
            // A leg with no destination (Progressive Taxi) has no "X ahead.": its end is counted
            // down by CheckHoldShortCountdown, the way a hold short is.
            if (_progressiveTerminator != null)
                return;

            // A route that ends at a hold short whose countdown has begun: the countdown already names
            // it, along the route, and "Runway 04L ahead." on reaching a 2.1 m last segment came 0.2 s
            // after "… Stop." and cut it off (KEWR 04L via AA, replayed 2026-11-27).
            if (currentSeg.IsHoldShortPoint && currentSeg.ToNode?.NodeId == _holdShortCountdownNodeId
                && (_holdShortOuterAnnounced || _holdShortSlowDownAnnounced || _holdShortStopAnnounced))
                _approachAnnounced = true;

            // Hold during the start-warning grace window (_startChatterSuppressUntil,
            // armed by StartGuidance whenever a route-reach or unmapped-start warning
            // exists): this callout would otherwise cut off a warning spoken by the
            // form's standstill utterance or the first-frame one-shot at a standstill.
            // But holding is only safe when the callout can still be delivered once the
            // window closes -- StartWarningChatterGate.ShouldHold projects the aircraft's
            // ground speed forward to that moment and returns false (speak now) when it
            // would not.
            //
            // The raw distToTargetM is NOT the point this callout is actually lost at
            // (PR #238 review finding). On the final segment, UpdatePosition's own
            // "arrived" check -- just above the onFinalSegment block, using the SAME
            // arrivalRadius passed in below -- fires (and transitions state via
            // HandleArrival) once distToTargetM drops under that radius, not under zero.
            // Passing the raw distance here only narrowed the loss band the
            // WAYPOINT_CAPTURE_RADIUS_M fix below closes for the advance notice -- a route
            // shorter than APPROACH_ANNOUNCE_DISTANCE_M (100m), exactly the short
            // bridged-stand routes PR #235 creates, could still reach that radius inside
            // the window and lose "X ahead." outright.
            //
            // arrivalRadius is a PARAMETER, not recomputed here (PR #238 second-round
            // review) -- it is the exact same local UpdatePosition already computed a few
            // lines above its call into this method (TaxiGuidanceManager.cs), covering
            // every destination kind including a landing-exit route's own
            // LANDING_EXIT_ARRIVAL_RADIUS_M. A local copy of that ternary here could drift
            // from the original the moment either constant is re-tuned or a new
            // destination-kind branch is added there — the gate would keep measuring to
            // the OLD radius while UpdatePosition's own "arrived" check already moved to
            // the new one, silently reopening the loss band this method exists to close,
            // and nothing would fail: the StartWarningChatterGateTests hardcode the
            // radius as a literal, so they cannot see this class recompute the wrong one.
            //
            // Don't set _approachAnnounced when holding, so it still fires normally on
            // the first frame after the window closes if it still applies.
            // TryAnnounceCurve and the advance-notice block below hold the same way;
            // "turn now" already waits on the advance notice so it needs no extra gate,
            // but AdvanceSegment moves the cursor past a junction as soon as the aircraft
            // comes within WAYPOINT_CAPTURE_RADIUS_M of it -- 25m BEFORE it is reached, not
            // at it -- which is how a lost advance notice used to cost "turn now" too,
            // permanently rather than just late.
            if (distToTargetM < APPROACH_ANNOUNCE_DISTANCE_M && !_approachAnnounced &&
                !StartWarningChatterGate.ShouldHold(
                    MSFSBlindAssist.Utils.SimClock.UtcNow, _startChatterSuppressUntil, distToTargetM, arrivalRadius, _lastGroundSpeedKts))
            {
                // Not "Runway 20L ahead" 1,500 m from the runway (_routeEndsFarFromRunway).
                AnnounceInstruction(_routeEndsFarFromRunway
                    ? "End of route ahead."
                    : $"{_route.DestinationName} ahead.", followsTurn: true);
                _approachAnnounced = true;
            }
            return;
        }

        var nextSeg = _route.Segments[nextIdx];

        // Hold-short approach callouts are owned exclusively by
        // CheckHoldShortCountdown (300/150/50 ft cadence). Previously this
        // method had its own "<150" branch here — but distToTargetM is in
        // METERS not feet, so "<150" fired at ~492 ft and duplicated the 300
        // ft cadence. Removed.
        if (currentSeg.IsHoldShortPoint)
            return;

        // Still coming around after the initial turn cue: the tone owns the turn, and the
        // callouts below would describe junctions beyond it (see _initialTurnPending).
        if (_initialTurnPending)
            return;

        // Cumulative-curve cue — fires for gentle multi-segment curves that the
        // discrete-turn logic below cannot see (every individual junction < 20°). Not before or inside
        // a bend whose one notice was said (RouteAhead.BendAt): it already told the side and how far.
        if (_saidBend?.IsAheadOrUnderWay(_route, _currentSegmentIndex) != true)
            TryAnnounceCurve(distToTargetM);

        string nextTaxiway = nextSeg.TaxiwayName;
        bool taxiwayChanging = !string.IsNullOrEmpty(nextTaxiway) &&
            !nextTaxiway.Equals(currentSeg.TaxiwayName, StringComparison.OrdinalIgnoreCase);
        bool hasTurn = nextSeg.TurnDirection != "straight";

        // "Crossing taxiway X" — junction with named taxiways where route stays on current taxiway.
        // Announce ~150ft out so the pilot has awareness of intersection layout without clutter.
        // Suppressed when a turn/taxiway change is happening (that announcement carries the info).
        TryAnnounceCrossing(distToTargetM, currentSeg, nextSeg, taxiwayChanging, hasTurn);

        // The junction the turn callouts below speak about: the NEXT one along the route, however many
        // short segments lie before it (RouteAhead.NextJunction), not only the end of the current
        // segment. After a run of 4 to 9 m segments the cursor reached the segment before KEWR's F3
        // junction 105 ft out, so the advance notice never came and the pilot heard only "Sharp right
        // now, taxiway F3." (2026-11-26). Distances below are to that junction along the route.
        if (RouteAhead.NextJunction(_route.Segments, _currentSegmentIndex, distToTargetM,
                APPROACH_ANNOUNCE_MAX_M * SHARP_TURN_APPROACH_FACTOR, TURN_WORD_APPROACH_M) is not { } junction)
            return;
        // The segment the turn ends on: after every point of the junction (RouteAhead.RunEnd), so a
        // corner the navdata draws as two kinks a few metres apart is one turn, said once.
        int turnIdx = RouteAhead.RunEnd(_route.Segments, junction.Index) + 1;
        double toJunctionM = junction.AlongMetres;

        // Final segment onto a runway: the lineup logic (intercept-to-centerline
        // tone + "Lined up" callout + the LiningUp status readout) owns guidance
        // here. The route's STATIC turn onto the runway is computed from the
        // segment bearing, while the lineup tone pans toward the intercept-
        // corrected centerline — these can point OPPOSITE ways at the taxi->
        // lineup boundary ("turn right" spoken while the tone pans left, which
        // is exactly the reported confusion). Don't emit the segment-bearing
        // turn/approach callout for that last hop; let the tone steer it. Not on a route that
        // ends far aside of its runway (_routeEndsFarFromRunway): it never lines up, so nothing
        // else would call its last turn.
        if (_isRunwayLineup && !_routeEndsFarFromRunway && turnIdx == _route.Segments.Count - 1)
            return;

        // The taxiway, the turn and its direction out are the route's over TURN_WORD_APPROACH_M or more
        // either side of the junction (RouteAhead.TurnAngleAt, RouteBearingOutOf), never one navdata piece:
        // a piece a metre or two long after the junction, drawn at any angle, set the word and the angle.
        string turnTaxiway = RouteAhead.TaxiwayOnto(_route.Segments, junction.Index);
        bool turnTaxiwayChanging = !string.IsNullOrEmpty(turnTaxiway) &&
            !turnTaxiway.Equals(RouteAhead.TaxiwayBefore(_route.Segments, junction.Index), StringComparison.OrdinalIgnoreCase);
        double turnAngle = Math.Abs(RouteAhead.TurnAngleAt(_route.Segments, junction.Index, TURN_WORD_APPROACH_M));
        bool turnHasTurn = turnAngle >= RouteAhead.StraightDegrees;
        double turnOutBearing = RouteAhead.RouteBearingOutOf(_route.Segments, junction.Index, TURN_WORD_APPROACH_M);

        // Is this a sharp turn? (>60° — ICAO Annex 14 regards >90° as requiring
        // significantly wider radius; we flag a bit earlier so slow-down margin
        // is built in.)
        bool sharpTurn = turnHasTurn && turnAngle >= SHARP_TURN_ANGLE_DEG;

        // Advance-notice distance scales with ground speed — at 20 kt, 300 ft is
        // only 9 seconds of lead, not enough to slow down for a sharp turn.
        // Target ≈10 s lead; floor 80 m (≈260 ft) for slow taxi, ceiling 200 m
        // (≈650 ft) for fast taxi. Sharp turns get an extra 50% to give time to slow.
        double approachDist = Math.Clamp(
            _lastGroundSpeedKts * StartWarningChatterGate.MetersPerSecondPerKnot * APPROACH_ANNOUNCE_SEC_LEAD,
            APPROACH_ANNOUNCE_MIN_M, APPROACH_ANNOUNCE_MAX_M);
        if (sharpTurn) approachDist *= SHARP_TURN_APPROACH_FACTOR;

        // A later corner of a bend whose notice was said at its first one (below): the tone steers through it.
        if (_saidBend?.HasLaterCorner(_route, junction.Index) == true) return;

        // The two latches below belong to ONE junction of ONE route: the cursor now passes several
        // short segments between the advance notice and the turn, and a latch cleared on every
        // segment advance (as _approachAnnounced is) would say the notice again on each.
        bool advanceSaid = ReferenceEquals(_approachJunctionRoute, _route) && _approachJunctionIndex == junction.Index;

        // The heading the aircraft will have at the junction: its heading now, carried through the route's
        // own bends before the junction (0 on the segment that ends there, so the word is exactly the
        // heading-based one of ComputeTurnVerbalFromHeading). From before a curve the heading alone named
        // the wrong turn: KATL L4 curves right into a sharp left onto L, and the notice said "In 120 metres,
        // continue onto taxiway L." before "Sharp left now, taxiway L." (VirtualPilot, 2026-11-27).
        // Carried from where the aircraft IS (distToTargetM back from the current segment's end), not
        // from the cursor's segment: on short pieces the cursor is a segment ahead of the aircraft, and a
        // bend before that segment was left out.
        double headingAtJunction = _lastHeading
            + RouteAhead.HeadingChangeTo(_route.Segments, _currentSegmentIndex, junction.Index, TURN_WORD_APPROACH_M, distToTargetM);
        // The advance notice of a junction beyond the current segment: the aircraft will be on the route
        // by the time it gets there, so its word comes from the route's own direction into the junction,
        // not from wherever the aircraft points now; and it waits until the aircraft is moving. Said from
        // a stand on the first frame, it named the turn from the parked heading ("In 110 metres, sharp
        // right onto taxiway E2, 120 degrees." where the turn is a sharp left, KDTW D 3, VirtualPilot)
        // and cut off "Steering guidance active. Join taxiway E2 in 90 metres.".
        bool junctionAhead = junction.Index > _currentSegmentIndex;
        // The same on a segment the aircraft had to turn onto (NoteTurnOntoSegment): of two square turns 50 m apart the second was
        // "continue onto taxiway C", the way the aircraft still pointed. Not where the route turns back on itself: its directions
        // in and out are opposite, their difference gives either side, and the way round is the heading's to say, as for the tone.
        // That is known only at the turn: the notice names no side there, the "… now" does.
        bool turnsBack = turnAngle > 180.0 - TURNS_BACK_WITHIN_DEG;
        // Until that turn is made the "… now" waits: its side would be measured from the way before it. No longer than the
        // junction is there: AdvanceSegment leaves it behind in the frame that brings the aircraft within the capture radius, and
        // notice and "now" both go by the heading then, the way straight across the two turns.
        bool turnBeforeIsUnmade = _ontoSegmentByTurn && !_ontoSegmentMade && !junctionAhead;
        bool turnBeforeIsToCome = turnBeforeIsUnmade && toJunctionM >= WAYPOINT_CAPTURE_RADIUS_M;
        double headingForNotice = turnsBack || turnBeforeIsUnmade && !turnBeforeIsToCome || !junctionAhead && !_ontoSegmentByTurn
            ? headingAtJunction
            : RouteAhead.RouteBearingInto(_route.Segments, junction.Index, TURN_WORD_APPROACH_M);

        // Advance notice (speed-scaled). Terse: direction + taxiway + angle for sharp.
        // Speed-slow warning is owned by CheckSpeedWarnings — don't duplicate it here.
        // Held during the start-warning grace window (see the comment above in this
        // method) via the same StartWarningChatterGate, so it can't cut off a start
        // warning at a standstill AND can't be lost outright when the junction it
        // describes is close enough to be reached before the window closes.
        //
        // The junction itself is NOT where this callout is actually lost (PR #238
        // review finding, CRITICAL): AdvanceSegment (TaxiGuidanceManager.Routing.cs)
        // moves the cursor past the segment ending at the junction as soon as it is
        // within WAYPOINT_CAPTURE_RADIUS_M (25m) of it -- 25m BEFORE the junction, not at
        // it -- and the junction then drops out of RouteAhead.NextJunction's scan. Passing
        // the raw distance here left a 25m-wide loss band open: a junction reached inside
        // the grace window could be farther than the true (junction - 25m) loss point yet
        // still closer than the junction itself, so ShouldHold kept saying "hold" right up
        // until the callout was gone for good. Hand the gate WAYPOINT_CAPTURE_RADIUS_M as
        // its clear radius so it measures to the point where AdvanceSegment actually fires,
        // not to the junction.
        // A bend the navdata draws as a row of corners has one notice, with how far the whole bend turns, measured to
        // where it begins: corners too slight to be junctions can come before this one. Its later corners stay silent
        // (above).
        var bend = RouteAhead.BendAt(_route.Segments, junction.Index, SHARP_TURN_ANGLE_DEG, from: _currentSegmentIndex);
        bool cornersFollow = bend.LastIndex > junction.Index;
        double toBendM = cornersFollow ? Math.Max(0.0, toJunctionM - bend.LeadMetres) : toJunctionM;
        bool saidAsATurn = false;   // a slight bend's notice, in a turn's ordinary words, in this frame

        // Imminent turn at speed-scaled distance (~4 seconds lead at current ground speed).
        // At 10 kts → 21m; at 20 kts → 41m; at 30 kts → 62m. Clamped to [20, 75]m.
        // 1 knot = 0.5144 m/s (StartWarningChatterGate.MetersPerSecondPerKnot); 4 sec * m/s = meters of lead.
        // Sharp turns: push "turn now" further out (SHARP_TURN_IMMINENT_FACTOR) so the pilot begins the
        // turn slightly early, giving a wider radius on the outside of the corner.
        // Keeps the wheels on pavement — no lawn mowing.
        double turnImminentDistance = TurnNowMetres(_lastGroundSpeedKts, sharpTurn);
        if (ReferenceEquals(_awaitedNowRoute, _route) && _awaitedNowIndex == junction.Index)
            turnImminentDistance = Math.Max(turnImminentDistance, _awaitedNowMetres);

        // While the "… now" of the turn before is still being said, the notice waits for the crossing and the speed advice that
        // wait as well: queued alone, it was cut off as it began by whichever of them came first. Not where this junction's own
        // "now" is due, or the junction would be gone by then. With that "now" due within the second it waits for it, too, and is
        // left out beside it (ComposeFrameUtterance). That "now" keeps its distance from then on: it moved away from a pilot who
        // slowed as told, and neither was said (WMKK, the left onto Q).
        double metresASecond = _lastGroundSpeedKts * StartWarningChatterGate.MetersPerSecondPerKnot;
        double toOwnNowM = toJunctionM - (turnBeforeIsToCome ? WAYPOINT_CAPTURE_RADIUS_M : turnImminentDistance);
        bool ownNowDue = toOwnNowM >= 0 && toOwnNowM < metresASecond && (turnBeforeIsToCome
            || (MSFSBlindAssist.Utils.SimClock.UtcNow - _turnNowSaidTime).TotalSeconds < TURN_NOW_SPEAKING_SEC + 1.0);
        if (ownNowDue && !turnBeforeIsToCome && !advanceSaid)
            (_awaitedNowRoute, _awaitedNowIndex, _awaitedNowMetres) = (_route, junction.Index, turnImminentDistance);
        bool waitsForATurn = ownNowDue || (toJunctionM >= turnImminentDistance && StartWarningChatterGate.ShouldHold(
            MSFSBlindAssist.Utils.SimClock.UtcNow, _turnNowSaidTime.AddSeconds(TURN_NOW_SPEAKING_SEC),
            toJunctionM, WAYPOINT_CAPTURE_RADIUS_M, _lastGroundSpeedKts));
        if (toBendM < approachDist && !advanceSaid && !waitsForATurn
            && !(junctionAhead && _lastGroundSpeedKts < ADVANCE_NOTICE_AHEAD_MIN_KTS) &&
            !StartWarningChatterGate.ShouldHold(
                MSFSBlindAssist.Utils.SimClock.UtcNow, _startChatterSuppressUntil,
                toJunctionM, WAYPOINT_CAPTURE_RADIUS_M, _lastGroundSpeedKts))
        {
            double toTurnM = toJunctionM;
            // Direction is computed from the aircraft's CURRENT heading toward the
            // turning segment's bearing — see ComputeTurnVerbalFromHeading. This makes
            // the verbal cue match the steering tone (which is also heading-based)
            // even when the aircraft is off-axis from the current route segment.
            string turnStr = turnHasTurn
                ? ComputeTurnVerbalFromHeading(turnOutBearing, headingForNotice)
                : "continue";
            // "Sharp" and the junction angle describe the ROUTE's bend; turnStr is measured from
            // the aircraft's heading. When the aircraft is not yet pointing along the route the
            // two disagree ("sharp slight right onto taxiway A3, 160 degrees" — VirtualPilot,
            // EGLL 09L A1 → gate), so the route's sharpness is only spoken with a full left/right.
            bool fullTurnWord = turnStr == "left" || turnStr == "right";
            string sharpStr = sharpTurn && fullTurnWord ? "sharp " : "";
            string taxiStr = turnTaxiwayChanging ? $" onto taxiway {turnTaxiway}" : "";
            // For sharp turns, speak the rounded angle so the blind pilot knows
            // 70° vs. 150° hairpin. No extra "slow to X" advice here — the speed
            // warning module handles that with its own cadence.
            string angleStr = sharpTurn && fullTurnWord
                ? $", {(int)Math.Round(turnAngle / 10.0) * 10} degrees"
                : "";

            // The bend's notice, unless the word above says the other side (the aircraft does not point along the route
            // yet) or, in a slight bend, no side at all.
            string bendSide = bend.TotalDegrees < 0 ? "left" : "right";
            bool wordOnBendSide = turnStr.EndsWith(bendSide, StringComparison.Ordinal);
            if (cornersFollow && (wordOnBendSide || turnStr == "continue"))
            {
                saidAsATurn = Math.Abs(bend.TotalDegrees) < SHARP_TURN_ANGLE_DEG;
                if (!saidAsATurn)
                {
                    sharpStr = "";
                    turnStr = bendSide + " bend";
                    angleStr = $", {(int)Math.Round(Math.Abs(bend.TotalDegrees) / 10.0) * 10} degrees";
                    wordOnBendSide = true;
                }
                if (wordOnBendSide)
                {
                    _saidBend = new RouteAhead.SaidBend(_route, junction.Index, bend.LastIndex);
                    toTurnM = toBendM;
                    if (bend.Onto.Length > 0) taxiStr = $" onto taxiway {bend.Onto}";
                }
            }
            else if (turnsBack && fullTurnWord)
                (sharpStr, turnStr, angleStr) = ("", "turn back", "");

            string distStr = toTurnM > 15 ? $"In {FormatDistance(toTurnM)}, " : "";
            AnnounceInstruction($"{distStr}{sharpStr}{turnStr}{taxiStr}{angleStr}.", followsTurn: true);
            _approachJunctionRoute = _route;
            _approachJunctionIndex = junction.Index;
            _advanceNoticeFrame = _frameSpeech;
            advanceSaid = true;
        }

        bool nowSaid = ReferenceEquals(_turnImminentJunctionRoute, _route) && _turnImminentJunctionIndex == junction.Index;
        if (turnHasTurn && toJunctionM < turnImminentDistance && !nowSaid && advanceSaid && !turnBeforeIsToCome)
        {
            string taxiStr = turnTaxiwayChanging ? $", taxiway {turnTaxiway}" : "";
            // Same as the advance-notice cue: actual heading, not route's static turn.
            string turnStr = ComputeTurnVerbalFromHeading(turnOutBearing, headingAtJunction);
            string sharpStr = sharpTurn && (turnStr == "left" || turnStr == "right") ? "sharp " : "";
            // Already pointing along the next leg: there is no turn left to call, and
            // "continue now." is not an instruction. Coming out of the turn onto this segment the nose passes
            // that direction on its way: the "now" is not used up by it.
            if (turnStr == "continue" && _ontoSegmentByTurn && !junctionAhead) return;
            if (turnStr != "continue")
            {
                AnnounceInstruction($"{sharpStr}{turnStr} now{taxiStr}.");
                (_turnNowSaidTime, _turnNowFrame) = (MSFSBlindAssist.Utils.SimClock.UtcNow, _frameSpeech);
                // ComposeFrameUtterance leaves such a notice out beside a "now": the bend was not said, and its later corners speak.
                if (saidAsATurn) _saidBend = null;
            }
            _turnImminentJunctionRoute = _route;
            _turnImminentJunctionIndex = junction.Index;
        }
    }

    private void TryAnnounceCurve(double distToTargetM)
    {
        if (_route == null || _route.Segments.Count == 0 ||
            _currentSegmentIndex >= _route.Segments.Count) return;

        // Hold during the start-warning grace window (see the comment in
        // CheckUpcomingAnnouncements) via the same StartWarningChatterGate — return
        // before touching _curveAnnouncedSign so the cue still fires normally once the
        // window closes.
        //
        // Measure against distToTargetM -- the distance to the CURRENT segment's end
        // node -- not the fixed CURVE_SCAN_WINDOW_M lookahead (PR #238 review finding).
        // CumulativeTurnDeg's scan below starts at that same end node, so distToTargetM
        // is the genuine "when does this geometry go behind me" distance: the first bend
        // the scan would accumulate. CURVE_SCAN_WINDOW_M is a fixed constant with no
        // relation to where the aircraft actually is, and holding against it degenerated
        // ShouldHold to a bare speed threshold -- under ~15.55kt (100m / (0.5144 * this
        // class's 12.5s window)) it held for the WHOLE window regardless of real
        // geometry, so the fix did nothing at this site; above that speed it was the
        // only non-monotonic call site (ShouldHold could say "speak now" at the top of
        // the window and flip back to "hold" moments later as the window's remaining
        // time shrank). distToTargetM needs no clear-radius ADJUSTMENT here (passed as
        // clearRadiusMeters: 0 below) -- but that is not because nothing can lose this
        // callout, just that it isn't lost via a latch. (PR #238 second-round review,
        // MINOR finding: an earlier version of this comment justified the 0 with
        // "AdvanceSegment does not reset _curveAnnouncedSign", which is true but not the
        // actual loss mode.) The real mechanism is geometric: when AdvanceSegment fires
        // at WAYPOINT_CAPTURE_RADIUS_M (25m), _currentSegmentIndex increments and
        // CumulativeTurnDeg's scan above starts fresh from the NEW current segment's end
        // node, so the first bend -- the one distToTargetM measures to -- drops out of
        // the cumulative sum 25m early, same loss as the junction callouts above suffer,
        // just with no flag to point at. distToTargetM is still the right value to pass;
        // there is simply no second, closer point (short of the bend itself) where that
        // dropping-out happens, so there is nothing to subtract.
        if (StartWarningChatterGate.ShouldHold(
                MSFSBlindAssist.Utils.SimClock.UtcNow, _startChatterSuppressUntil,
                distToTargetM, clearRadiusMeters: 0, _lastGroundSpeedKts))
            return;

        var (lats, lons) = RoutePoints();
        double cum = GuidanceGeometry.CumulativeTurnDeg(
            lats, lons, _currentSegmentIndex, _lastLat, _lastLon,
            CURVE_SCAN_WINDOW_M, out bool hasDiscreteStep);

        // A discrete junction inside the window is owned by the approach/now
        // callouts — saying "curving" as well would double-speak the same bend.
        if (hasDiscreteStep) return;

        int sign = cum <= -CURVE_ANNOUNCE_MIN_DEG ? -1
                 : cum >= CURVE_ANNOUNCE_MIN_DEG ? 1 : 0;

        if (sign == 0)
        {
            if (Math.Abs(cum) < CURVE_RESET_DEG) _curveAnnouncedSign = 0;  // re-arm
            return;
        }
        if (sign == _curveAnnouncedSign) return;   // this curve already announced

        // Don't announce a NEW direction while the aircraft is still yawing the
        // OTHER way: near a curve's exit the scan window already reaches into the
        // next, opposite curve, and announcing it mid-turn reads as a contradiction
        // ("Curving right." while the pilot is still steering left — pilot report
        // 2026-06-11). Defer; the cue fires the moment the current turn settles.
        if (_yawRateDegSec * sign < 0 &&
            Math.Abs(_yawRateDegSec) >= CURVE_ANNOUNCE_MAX_OPPOSITE_YAW_DEG_SEC)
            return;

        // Nor while the tone is steering the pilot the OTHER way: the curve lies beyond the
        // turn still to be made (a U-turn onto the exit, a sharp turn onto the route), and
        // "Curving right." over a hard-left tone reads as a contradiction. Defer, unlatched —
        // it speaks once the aircraft is pointing along the route, if the curve is still ahead.
        if (_lastRouteHeadingErrorDeg * sign < 0 &&
            Math.Abs(_lastRouteHeadingErrorDeg) >= CURVE_ANNOUNCE_MAX_OPPOSING_ERROR_DEG)
            return;

        // Nor just before the notice that tells this very curve ("In 80 metres, right bend onto taxiway M, 60 degrees.").
        // Unlatched: should that notice never come, the cue still speaks once the junction is behind.
        if (NoticeToComeTellsTheCurve(sign, distToTargetM)) return;

        _curveAnnouncedSign = sign;
        AnnounceInstruction(sign < 0 ? "Curving left." : "Curving right.", followsTurn: true);
    }

    /// <summary>Whether the advance notice of the next junction is still to be said and will tell the curve to
    /// <paramref name="sign"/>'s side (<see cref="RouteAhead.NoticeTellsTheCurve"/>). Never for the last hop onto a
    /// runway, whose junction has no notice.</summary>
    private bool NoticeToComeTellsTheCurve(int sign, double distToTargetM)
    {
        if (_route == null
            || RouteAhead.NextJunction(_route.Segments, _currentSegmentIndex, distToTargetM,
                APPROACH_ANNOUNCE_MAX_M * SHARP_TURN_APPROACH_FACTOR, TURN_WORD_APPROACH_M) is not { } junction) return false;
        if (ReferenceEquals(_approachJunctionRoute, _route) && _approachJunctionIndex == junction.Index) return false;
        if (_isRunwayLineup && !_routeEndsFarFromRunway
            && RouteAhead.RunEnd(_route.Segments, junction.Index) + 1 == _route.Segments.Count - 1) return false;
        return RouteAhead.NoticeTellsTheCurve(_route.Segments, _currentSegmentIndex, junction.Index, sign, SHARP_TURN_ANGLE_DEG);
    }

    /// <summary>
    /// Announces named taxiways being crossed at intersections where the route itself
    /// doesn't change taxiways. The ToNode of the current segment is the intersection.
    /// Uses node.TaxiwayNames minus the current/next route taxiway to derive "crossing"
    /// names. Only fires once per node (guarded by _lastCrossingNodeId).
    /// </summary>
    private void TryAnnounceCrossing(
        double distToTargetM,
        TaxiRouteSegment currentSeg,
        TaxiRouteSegment nextSeg,
        bool taxiwayChanging,
        bool hasTurn)
    {
        if (!_announceCrossings) return;       // user disabled via settings
        if (_crossingAnnounced) return;
        if (distToTargetM >= CROSSING_ANNOUNCE_DISTANCE_M) return;

        // Skip if the upcoming turn/taxiway-change announcement will carry the info.
        if (hasTurn || taxiwayChanging) return;

        // Never over a "Sharp right now, taxiway B." still being said: a crossing told late or not at all costs the pilot less.
        DateTime now = MSFSBlindAssist.Utils.SimClock.UtcNow;
        if ((now - _turnNowSaidTime).TotalSeconds < TURN_NOW_SPEAKING_SEC) return;

        var junctionNode = currentSeg.ToNode;
        if (junctionNode == null) return;
        if (junctionNode.NodeId == _lastCrossingNodeId) return;

        // Only announce at "real" intersections: a node that has taxiway names
        // beyond the one the route is following through it.
        if (junctionNode.TaxiwayNames.Count <= 1) return;

        // The taxiway the pilot was just told to turn onto is not one the route crosses: the scenery often joins it at two
        // points a few metres apart, and the route turns at the second.
        string turnsOnto = _route != null && ReferenceEquals(_approachJunctionRoute, _route) && _approachJunctionIndex > _currentSegmentIndex
            ? RouteAhead.TaxiwayOnto(_route.Segments, _approachJunctionIndex)
            : "";

        var otherTaxiways = new List<string>();
        foreach (var name in junctionNode.TaxiwayNames)
        {
            if (string.IsNullOrEmpty(name)) continue;
            if (name.Equals(turnsOnto, StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Equals(currentSeg.TaxiwayName, StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Equals(nextSeg.TaxiwayName, StringComparison.OrdinalIgnoreCase)) continue;
            otherTaxiways.Add(name);
        }

        if (otherTaxiways.Count == 0) return;

        // De-duplicate & sort
        otherTaxiways = otherTaxiways
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Time-windowed per-name dedup. Many airports (KJFK, EGLL) represent a single
        // intersection as two graph nodes 5–15m apart, which would otherwise fire
        // "Crossing taxiway Link 53" twice in a row. Suppress repeats of the same
        // NAME within the dedup window even across different junction nodes.
        var freshNames = new List<string>();
        foreach (var name in otherTaxiways)
        {
            if (_recentCrossingAnnouncements.TryGetValue(name, out var last) &&
                (now - last).TotalSeconds < CROSSING_DEDUP_WINDOW_SEC)
            {
                continue; // recently announced — skip
            }
            freshNames.Add(name);
        }

        if (freshNames.Count == 0)
        {
            // All names are duplicates of recent announcements — still mark this node
            // as "handled" so we don't retry on every frame while within range.
            _crossingAnnounced = true;
            _lastCrossingNodeId = junctionNode.NodeId;
            return;
        }

        // Hold this informational callout during the post-reach-warning grace
        // window so it doesn't stomp the warning at guidance start. Mark the node
        // handled so we don't re-test every frame while inside the window.
        if (MSFSBlindAssist.Utils.SimClock.UtcNow < _startChatterSuppressUntil)
        {
            _crossingAnnounced = true;
            _lastCrossingNodeId = junctionNode.NodeId;
            return;
        }

        string label = freshNames.Count == 1
            ? $"Crossing taxiway {freshNames[0]}."
            : $"Crossing taxiways {string.Join(", ", freshNames)}.";

        SpeakNow(label);
        _crossingAnnounced = true;
        _lastCrossingNodeId = junctionNode.NodeId;

        // Record announcement times for dedup
        foreach (var name in freshNames)
            _recentCrossingAnnouncements[name] = now;

        // Occasional prune to keep the dict bounded on very long taxis.
        if (_recentCrossingAnnouncements.Count > 64)
        {
            var stale = _recentCrossingAnnouncements
                .Where(kv => (now - kv.Value).TotalSeconds > CROSSING_DEDUP_WINDOW_SEC * 2)
                .Select(kv => kv.Key)
                .ToList();
            foreach (var k in stale) _recentCrossingAnnouncements.Remove(k);
        }
    }

    /// <summary>
    /// Speaks a tactical taxi instruction (turns, hold-shorts, taxiway
    /// changes, lineup, arrival, distance countdowns) and stores it in
    /// _lastInstruction for the Repeat-Last hotkey. Uses AnnounceImmediate
    /// (interrupts queued speech) because tactical callouts are time-critical:
    /// the pilot needs to act on "in 300 feet, turn left onto B" right now,
    /// not after a fading "10 knots" GS callout finishes speaking. The
    /// Repeat-Last buffer is updated even though the speech interrupts —
    /// the buffer is the user's "what did you just say?" recall.
    ///
    /// Use plain _announcer.Announce for peripheral, non-time-critical alerts
    /// (route summary at LoadRoute, ground-speed callouts) so they don't
    /// step on each other when stacked.
    /// </summary>
    /// <param name="followsTurn">See <see cref="SpeakNow"/>.</param>
    private void AnnounceInstruction(string text, bool followsTurn = false)
    {
        // Callouts are composed from lower-case parts ("left now.", "sharp right now, taxiway
        // B."); a sentence read aloud and in braille starts with a capital.
        if (text.Length > 0 && char.IsLower(text[0]))
            text = char.ToUpperInvariant(text[0]) + text.Substring(1);
        _lastInstruction = text;
        SpeakNow(text, followsTurn);
    }

    /// <summary>
    /// Speaks now — or, inside a position frame, adds the line to that frame's ONE utterance
    /// (FlushFrameSpeech). Every line here is interrupting, so two spoken in one frame left
    /// the pilot hearing only the last: "In 30 metres, slight right." cut off by "Slight
    /// right now." cut off by "Slow for turn." — the direction never heard at all
    /// (VirtualPilot 2026-09-25: ~12,000 such frames over the 100-airport run).
    /// </summary>
    /// <param name="followsTurn">Information that may come after a turn's "… now" still being said, never cut it off: a frame of
    /// nothing else is queued behind it.</param>
    private void SpeakNow(string text, bool followsTurn = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_frameSpeech != null)
        {
            _frameSpeech.Add(text);
            _frameInterrupts |= !followsTurn;
        }
        else _announcer.AnnounceImmediate(text);
    }

    private void FlushFrameSpeech(List<string> parts, List<string> queued)
    {
        string? joined = ComposeFrameUtterance(parts);
        bool interrupts = _frameInterrupts
            || (MSFSBlindAssist.Utils.SimClock.UtcNow - _turnNowSaidTime).TotalSeconds >= TURN_NOW_SPEAKING_SEC;
        _frameInterrupts = false;
        if (joined != null && interrupts) _announcer.AnnounceImmediate(joined);
        else if (joined != null) _announcer.Announce(joined);
        // Queued lines go AFTER the frame's one interrupting utterance: queued earlier in the
        // frame, that utterance would have discarded them unheard.
        foreach (var q in queued) _announcer.Announce(q);
    }

    /// <summary>
    /// Queued speech — or, inside a position frame, deferred until that frame's interrupting
    /// utterance has been handed over (FlushFrameSpeech), so the utterance cannot discard it.
    /// </summary>
    private void QueueSpeech(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_frameQueuedSpeech != null) _frameQueuedSpeech.Add(text);
        else _announcer.Announce(text);
    }

    /// <summary>
    /// One frame's lines as one utterance: duplicates dropped; the advance notice dropped
    /// when the same frame already says "… now" (it came too late to be advance notice);
    /// safety lines (stop, warnings, missed exit, route changes) first.
    /// </summary>
    internal static string? ComposeFrameUtterance(IReadOnlyList<string> parts)
    {
        if (parts.Count == 0) return null;
        var lines = new List<string>();
        foreach (var raw in parts)
        {
            string p = raw.Trim();
            if (p.Length == 0 || lines.Contains(p)) continue;
            lines.Add(p);
        }
        bool hasNow = lines.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^(?:Turn )?(?:Sharp |Slight )?(?:left|right) now\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant));
        if (hasNow && lines.Count > 1)
            lines.RemoveAll(l => (l.StartsWith("In ", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(l,
                    // Not a bend's: its "now" is the first corner's alone, and the later corners stay silent once the notice is said.
                    @"^In [^,]+, (?:(?:sharp |slight )?(?:left|right)|turn back)\b(?! bend)", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                // The rollout's speed-scaled "Left turn ahead, taxiway Y3." landing in the same frame as
                // "Turn left now, taxiway Y3." is no longer advance notice (KDTW 22L Y3, VirtualPilot).
                || System.Text.RegularExpressions.Regex.IsMatch(l, @"^(?:(?:Left|Right) )?[Tt]urn ahead\b",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant));
        static bool Urgent(string l) =>
            l.StartsWith("Stop", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Warning", StringComparison.OrdinalIgnoreCase)
            || l.StartsWith("Missed", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Unable", StringComparison.OrdinalIgnoreCase)
            || l.StartsWith("Off route", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Off pavement", StringComparison.OrdinalIgnoreCase)
            || l.StartsWith("Route changed", StringComparison.OrdinalIgnoreCase);
        var ordered = lines.Where(Urgent).Concat(lines.Where(l => !Urgent(l)));
        return string.Join(" ", ordered.Select(l => l.EndsWith('.') || l.EndsWith('!') || l.EndsWith('?') ? l : l + "."));
    }

    /// <summary>
    /// An instruction that must FOLLOW whatever is being spoken rather than cut it off - recorded for Ctrl+Y
    /// exactly as <see cref="AnnounceInstruction"/> records one, but queued.
    /// </summary>
    private void AnnounceQueuedInstruction(string text)
    {
        _lastInstruction = text;
        QueueSpeech(text);
    }

    /// <summary>
    /// Replays the most recent tactical instruction. Bound to Ctrl+Y in output
    /// mode. Returns a fallback string when no instruction has been recorded
    /// yet (e.g., guidance just started, or guidance is inactive).
    /// </summary>
    public string RepeatLastInstruction()
    {
        lock (_stateLock)
        {
            if (_state == TaxiGuidanceState.Inactive)
                return "No taxi guidance active.";
            if (string.IsNullOrEmpty(_lastInstruction))
                return "No taxi instruction yet.";
            return _lastInstruction;
        }
    }

    /// <summary>
    /// Gets a status string for on-demand announcement.
    /// Uses live aircraft position for accurate real-time distances.
    /// </summary>
    public string GetStatusAnnouncement()
    {
        lock (_stateLock)
        {
        if (_state == TaxiGuidanceState.Inactive)
            return "No taxi guidance active.";

        if (_state == TaxiGuidanceState.LandingRollout)
        {
            string gsStr = _positionInitialized
                ? $" Ground speed {(int)Math.Round(_lastGroundSpeedKts)} knots."
                : "";

            if (_rolloutNoExitMode)
            {
                if (_rolloutRunway != null && _positionInitialized)
                {
                    double alongFromStartM = SignedAlongRunwayMeters(
                        _lastLat, _lastLon,
                        _rolloutRunway.StartLat, _rolloutRunway.StartLon,
                        _rolloutRunwayHeadingTrue);
                    double distToEndFt = (_rolloutRunway.Length * 0.3048 - alongFromStartM) * METERS_TO_FEET;
                    double distFt = Math.Max(0, distToEndFt);
                    return $"Rolling out. No exit. Runway end in {DistanceFormatter.FromFeet(distFt)}.{gsStr}";
                }
                return $"Rolling out. No exit planned.{gsStr}";
            }

            if (_rolloutExit != null && _positionInitialized)
            {
                double distToExitM = TaxiGraph.FastDistanceMeters(
                    _lastLat, _lastLon, _rolloutExit.Latitude, _rolloutExit.Longitude);
                double distFt = Math.Max(0, distToExitM * METERS_TO_FEET);
                string exitName = string.IsNullOrEmpty(_rolloutExit.TaxiwayName)
                    ? "unnamed exit"
                    : $"taxiway {_rolloutExit.TaxiwayName}";
                return $"Rolling out. {_rolloutExit.ExitType} exit {exitName} in {DistanceFormatter.FromFeet(distFt)}.{gsStr}";
            }

            return $"Rolling out.{gsStr}";
        }

        if (_state == TaxiGuidanceState.BacktrackingOnRunway)
        {
            string gsStr = _positionInitialized
                ? $" Ground speed {(int)Math.Round(_lastGroundSpeedKts)} knots."
                : "";
            if (_backtrackTargeted && _plannedBacktrackVia != null && _positionInitialized)
            {
                double aheadM = Math.Max(0.0, -SignedAlongRunwayMeters(
                    _lastLat, _lastLon, _backtrackTurnoffLat, _backtrackTurnoffLon, _backtrackHeadingTrue));
                return $"Backtracking to {BacktrackViaLabel(_plannedBacktrackVia)}, {DistanceFormatter.FromMetres(aheadM)} ahead.{gsStr}";
            }
            if (_backtrackConnectionNodeId > 0 && _positionInitialized)
            {
                double distM = TaxiGraph.FastDistanceMeters(
                    _lastLat, _lastLon, _backtrackConnectionLat, _backtrackConnectionLon);
                return $"Backtracking. {DistanceFormatter.FromMetres(distM)} to taxiway connection.{gsStr}";
            }
            return $"Backtracking.{gsStr}";
        }

        // Full-length backtrack DEPARTURE. This branch must stay ABOVE the route
        // checks below: the route ENDED at the intermediate entrance, so
        // _currentSegmentIndex is already past the last segment and the query would
        // otherwise fall through to "Arrived at {destination}." — telling a pilot
        // rolling the wrong way down an active runway that the maneuver is over.
        if (_state == TaxiGuidanceState.BacktrackDeparture)
        {
            string gsStr = _positionInitialized
                ? $" Ground speed {(int)Math.Round(_lastGroundSpeedKts)} knots."
                : "";
            int turnHdg = (int)Math.Round(_lineupHeadingMag);
            if (_hasLineupTarget && _positionInitialized)
            {
                double distM = TaxiGraph.FastDistanceMeters(
                    _lastLat, _lastLon, _lineupTargetLat, _lineupTargetLon);
                return $"Backtracking {_destinationName} to full length. " +
                       $"{FormatDistance(distM)} to go, then turn around to heading {turnHdg}.{gsStr}";
            }
            return $"Backtracking {_destinationName} to full length. " +
                   $"Turn around to heading {turnHdg} at the runway end.{gsStr}";
        }

        if (_state == TaxiGuidanceState.ProgressiveHold)
            return _progressiveTerminator?.EndAnnouncement()
                   ?? "Holding. Set a new route when cleared.";

        if (_route == null || _route.Segments.Count == 0)
            return "No route loaded.";

        if (_state == TaxiGuidanceState.HoldShort)
        {
            // Part-way through a STAGED hold (a stop guarding more than one runway), the status must
            // say which runway the NEXT press authorises — found in flight at KJFK 31L+04L, where it
            // answered "Press continue when cleared." and named both runways as though nothing had
            // been cleared. The destination hold is never staged, so its branch is untouched.
            string? stagedNext = !_holdShortAtDestination && _holdStageIndex < _holdStages.Count
                ? _holdStages[_holdStageIndex]
                : null;

            if (_holdShortAtDestination)
                return $"Holding short of {_destinationName}. Press continue when cleared.";

            // The same derivation the ground-traffic runway watch uses (Navigation.HeldRunwayLabel).
            string? held = Navigation.HeldRunwayLabel.Resolve(
                false, _destinationName, _currentSegmentIndex, _route.StartHoldRunway,
                _route.Segments.Select(s => s.HoldShortRunway).ToList());
            if (held != null)
                return stagedNext != null
                    ? Navigation.RunwayHoldStages.ComposeStatus(held, stagedNext)
                    : $"Holding short of {held}. Press continue when cleared.";
            return stagedNext != null
                ? Navigation.RunwayHoldStages.ComposeStatus(null, stagedNext)
                : "Holding short. Press continue when cleared.";
        }

        if (_state == TaxiGuidanceState.LiningUp)
        {
            string what = _isRunwayLineup ? "runway" : "gate";
            int hdg = (int)Math.Round(_lineupHeadingMag);

            // Aligned: the tone is intentionally muted (we paused it on
            // alignment). Say so explicitly so a silent tone reads as
            // "done, hold position" rather than "lost / broken". With docking
            // PENDING the pilot must keep rolling to the GSX stop — a status
            // query must never tell them to hold short of it (KATL F3).
            if (_lineupAnnouncedAligned)
                return _dockingPending
                    ? $"Lined up {_destinationName}, heading {hdg}. Continue ahead for docking guidance."
                    : $"Lined up {_destinationName}, heading {hdg}. Aligned — hold position.";

            // Not yet aligned: surface distance-to-go so a silent tone
            // (between hysteresis pulses, or while the system is busy) still
            // has a progress readout the pilot can query on demand. No
            // cross-track feet — the tone is the cross-track instrument
            // (see the blind-pilot-cue rule); distance-remaining + heading
            // are the numbers a pilot can actually use.
            //
            // RUNWAY lineups measure SIGNED ALONG-RUNWAY distance to the lineup
            // point, NOT straight-line distance. Pilots normally reach the runway
            // at or downfield of the navdata start-table point, so the point
            // passes abeam and falls BEHIND during the turn onto the centerline —
            // straight-line distance then GROWS with every metre of correct
            // forward progress (KBWI 28, 2026-06-11: 55 m abeam climbing to
            // 165 m while the pilot sat 9 ft off centerline, 2° off heading).
            // The along-track projection decreases monotonically with forward
            // progress and is immune to lateral convergence; once the point is
            // abeam/behind (≤ LINEUP_TOGO_MIN_AHEAD_M) the distance is omitted
            // entirely — a lineup point behind the aircraft carries no
            // actionable information, and heading + tone own the alignment.
            // GATE lineups keep straight-line: the aircraft converges ONTO the
            // gate point, so the distance is meaningful all the way to zero.
            string lineupDistStr = "";
            if (_hasLineupTarget && _positionInitialized)
            {
                if (_isRunwayLineup)
                {
                    double aheadM = SignedAlongRunwayMeters(
                        _lineupTargetLat, _lineupTargetLon,
                        _lastLat, _lastLon, _lineupHeadingTrue);
                    if (aheadM > LINEUP_TOGO_MIN_AHEAD_M)
                        lineupDistStr = $" {FormatDistance(aheadM)} to go.";
                }
                else
                {
                    double dM = TaxiGraph.FastDistanceMeters(
                        _lastLat, _lastLon, _lineupTargetLat, _lineupTargetLon);
                    lineupDistStr = $" {FormatDistance(dM)} to go.";
                }
            }
            return $"Lining up {_destinationName}, {what} heading {hdg}. Follow the tone.{lineupDistStr}";
        }

        // Not "Arrived at Runway 20L" where the route ended 1,500 m from it (heard live at WSSS).
        if (_state == TaxiGuidanceState.Arrived && _routeEndsFarFromRunway)
            return Navigation.RunwayReachGate.RouteEndStatus(_destinationName, _routeEndVerdict);

        if (_state == TaxiGuidanceState.Arrived)
            return $"Arrived at {_route.DestinationName}.";

        if (_currentSegmentIndex >= _route.Segments.Count)
            return $"Arrived at {_route.DestinationName}.";

        var seg = _route.Segments[_currentSegmentIndex];
        string taxiway = !string.IsNullOrEmpty(seg.TaxiwayName) ? $"Taxiway {seg.TaxiwayName}"
            : seg.IsOffChartTurn ? "Off-chart leg" : "Connector";

        // Calculate remaining distance using live aircraft position (if we have one).
        // Use the explicit _positionInitialized flag instead of (lat!=0 || lon!=0) — the
        // latter would falsely trigger at the equator/prime meridian.
        double remaining = 0;
        if (_positionInitialized)
        {
            // Distance from aircraft to current segment's end
            remaining = TaxiGraph.FastDistanceMeters(
                _lastLat, _lastLon, seg.ToNode.Latitude, seg.ToNode.Longitude);
            // Plus all remaining segments after current
            for (int i = _currentSegmentIndex + 1; i < _route.Segments.Count; i++)
                remaining += _route.Segments[i].DistanceMeters;
            // To the departure runway's line, and to the hold a leg ends at, from the nose, as the countdown says it [HLD-30].
            if (_progressiveTerminator is { } legEnd ? ProgressiveLegEnd.EndsAtAHold(legEnd.Type) : _isRunwayLineup && !_routeEndsFarFromRunway)
                remaining = NoseWayTo(_route.Segments.Count - 1, remaining).Metres;
        }
        else
        {
            for (int i = _currentSegmentIndex; i < _route.Segments.Count; i++)
                remaining += _route.Segments[i].DistanceMeters;
        }

        string distStr = FormatDistance(Math.Max(remaining, 0));

        // Next turn or taxiway change info
        string nextTurn = "";
        for (int i = _currentSegmentIndex + 1; i < _route.Segments.Count; i++)
        {
            var nextSeg = _route.Segments[i];
            bool isTurn = nextSeg.TurnDirection != "straight";
            bool isTaxiwayChange = !string.IsNullOrEmpty(nextSeg.TaxiwayName) &&
                !nextSeg.TaxiwayName.Equals(seg.TaxiwayName, StringComparison.OrdinalIgnoreCase);

            if (isTurn || isTaxiwayChange)
            {
                // Distance from aircraft to this event
                double turnDist = 0;
                if (_positionInitialized)
                {
                    turnDist = TaxiGraph.FastDistanceMeters(
                        _lastLat, _lastLon, seg.ToNode.Latitude, seg.ToNode.Longitude);
                    for (int j = _currentSegmentIndex + 1; j < i; j++)
                        turnDist += _route.Segments[j].DistanceMeters;
                }
                else
                {
                    for (int j = _currentSegmentIndex; j < i; j++)
                        turnDist += _route.Segments[j].DistanceMeters;
                }

                // Use the aircraft's current heading vs the next segment's bearing
                // so the spoken direction agrees with the steering tone — see
                // ComputeTurnVerbalFromHeading. _positionInitialized check above
                // already guarantees _lastHeading is fresh; if not, fall back to
                // the route's static intent (best-effort when no position has been
                // received yet).
                string turnAction;
                if (isTurn)
                {
                    turnAction = _positionInitialized
                        ? ComputeTurnVerbalFromHeading(nextSeg.BearingDegrees, _lastHeading)
                        : nextSeg.TurnDirection;
                }
                else
                {
                    turnAction = "continue";
                }
                string ontoStr = isTaxiwayChange ? $" onto taxiway {nextSeg.TaxiwayName}" : "";
                nextTurn = $", {turnAction}{ontoStr} in {FormatDistance(Math.Max(turnDist, 0))}";
                break;
            }
        }

        // The next stop of any kind (the Hold short key's finder), the route's last segment left out: the sentence's end
        // already names it. A cleared crossing is named as one, so the pilot hears BA will not stop there.
        string stopClause = "";
        if (ClearedCrossingHolds.FindNextStop(_route, _currentSegmentIndex, AircraftNow(), _graph?.RunwayCenterlines,
                _destinationName, leaveOutLast: true, includeCleared: true, skipStart: false) is { } nextStop)
            stopClause = ClearedCrossingCallouts.StatusClause(nextStop.Label, FormatDistance(nextStop.Metres), nextStop.Cleared);

        // The distance runs to the end of the route, which on a route ending far aside of its
        // runway is not the runway (_routeEndsFarFromRunway): "450 metres to Runway 20L" there
        // was 450 m to a point 1,500 m from it.
        string distanceTo = Navigation.RunwayReachGate.StatusDistanceTarget(_destinationName, _routeEndsFarFromRunway);
        return $"{taxiway}{nextTurn}{stopClause}, {distStr} to {distanceTo}.";
        } // end lock(_stateLock)
    }

    private string BuildRouteSummary(
        TaxiRoute route, bool isRunwayDestination,
        TaxiLeadIn.LeadInInfo leadIn, string? firstClearedTaxiway, double aircraftLat, double aircraftLon, (double Lat, double Lon)? stand)
    {
        string distStr = FormatDistance(MetresLeft(route, aircraftLat, aircraftLon, stand));

        // If the user specified a taxiway sequence, that part is announced as entered (the
        // route's segments carry connectors between cleared taxiways the pilot never read
        // back). What the route uses AFTER the last entered taxiway is named too, behind
        // "then": the router finds its own way from there to the destination, and "via L"
        // for a route that ran L, W, EX23, E, EX33, D told the pilot half of it (LOWW,
        // 2026-11-14).
        string taxiwayStr;
        if (route.TaxiwaySequence != null && route.TaxiwaySequence.Count > 0 &&
            string.IsNullOrEmpty(route.ConstrainedFallbackReason))
        {
            taxiwayStr = $" via {RouteTaxiwaySequence.ViaClause(route.TaxiwaySequence, route.Segments)}";
        }
        else
        {
            // Unconstrained or fallback: list all taxiway names from segments.
            // Shared with the recalculation's via-list so the two spoken descriptions of a
            // route cannot disagree about which taxiways it uses.
            var taxiways = RouteTaxiwaySequence.DistinctConsecutive(route.Segments);
            taxiwayStr = taxiways.Count > 0
                ? $" via {string.Join(", ", taxiways)}"
                : "";
        }

        // Every runway the route crosses or enters is NAMED, held or not — "2 hold short points"
        // told the pilot nothing about the route's shape, and at KSFO (2026-07-01) two unexplained
        // "hold short of runway 10L" callouts read as a giant loop. The clause comes from the route's
        // recorded events, never from hold labels, so a crossing that could not be held is still
        // said. Other hold-short points (taxiway stops, named holding points) are counted; a
        // runway destination's own countdown rail is excluded (ShouldExcludeFinalHold).
        string crossingClause = RouteRunwayCrossings.DescribeRunwayEvents(route.RunwayEvents);
        int otherHolds = RouteRunwayCrossings.CountNonRunwayHoldShorts(
            route.Segments,
            RouteRunwayCrossings.ShouldExcludeFinalHold(route.Segments, isRunwayDestination));
        string holdStr = "";
        if (crossingClause.Length > 0)
            holdStr += $", {crossingClause}";
        if (otherHolds > 0)
            holdStr += $", {otherHolds} hold short point{(otherHolds > 1 ? "s" : "")}";

        string fallbackStr = "";
        if (!string.IsNullOrEmpty(route.ConstrainedFallbackReason))
        {
            fallbackStr = $" Warning: could not follow specified taxiways. Using shortest path. Reason: {route.ConstrainedFallbackReason}";
        }

        string leadInStr = (firstClearedTaxiway != null)
            ? TaxiLeadIn.Clause(leadIn, firstClearedTaxiway)
            : "";

        // A named taxiway the route takes between two cleared ones it never joins at a shared node is
        // said with the route, as the lead-in is, so the pilot never meets it first as a turn call. Not
        // for a route that fell back: its "via" list names every taxiway already.
        string linkStr = (route.TaxiwaySequence is { Count: > 1 }
                          && string.IsNullOrEmpty(route.ConstrainedFallbackReason))
            ? RouteTaxiwaySequence.LinkClause(route.TaxiwaySequence, route.Segments)
            : "";

        return $"Route to {route.DestinationName}{taxiwayStr}.{leadInStr}{linkStr} {distStr}{holdStr}.{fallbackStr}";
    }

}
