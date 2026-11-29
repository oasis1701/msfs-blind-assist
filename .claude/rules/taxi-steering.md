---
paths:
  - "MSFSBlindAssist/Services/TaxiSteeringTone.cs"
  - "MSFSBlindAssist/Navigation/GuidanceGeometry.cs"
  - "MSFSBlindAssist/Navigation/RunwayLineupTarget.cs"
  - "MSFSBlindAssist/Navigation/RouteStartTurnCue.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GuidanceGeometry*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*Lineup*.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.Rollout.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.Announcements.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.Backtrack.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.MathUtils.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.TrafficContext.cs"
  - "tests/MSFSBlindAssist.Tests/**/*TaxiFrameUtterance*.cs"
  - "MSFSBlindAssist/Navigation/ProgressiveLegEnd.cs"
  - "tests/MSFSBlindAssist.Tests/**/*ProgressiveLegEnd*.cs"
---
# Taxi steering tone, lineup and turn cues rules

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/taxi-steering.md.

- [STR-1] `WAYPOINT_CAPTURE_RADIUS_M` (25m) must skip the last route segment, or it preempts the gate arrival radius and parking countdown. Full: docs/invariants/taxi-steering.md#str-1
- [STR-2] The taxi/lineup steering tone stays stereo-pan only: never add frequency or volume modulation (pulse mode's on/off volume toggle is the one deliberate exception). Full: docs/invariants/taxi-steering.md#str-2
- [STR-3] The taxiing tone target must be the continuous arc-length walk `GuidanceGeometry.WalkTarget`, never a turn/no-turn branch (one-frame pan-flips); clamp the walk start `t` at the upper bound only, while the target fraction `f` IS floored at 0. Full: docs/invariants/taxi-steering.md#str-3
- [STR-4] A sub-metre segment (`DEGENERATE_SEG_M` 1.0m) is a POINT: `WalkTarget`/`CumulativeTurnDeg` must SKIP it before projecting, never project onto it and never force `t = 1` for it, or the target slides or jumps ~25m. Full: docs/invariants/taxi-steering.md#str-4
- [STR-5] `AdvanceToNearestSegment` needs the pin-breaker `GuidanceGeometry.HasPassedOntoNextSegment` (30m cross-track) in BOTH un-advanceable cases, via `AdvanceSegment()`, and it must NEVER fire while the current segment is a hold-short (a silent pass is the incursion direction). Full: docs/invariants/taxi-steering.md#str-5
- [STR-6] "Straighten." must fire per sustained-yaw episode, never gated on per-junction `TurnAngleDegrees`: navdata splits real 90° turns into many small micro-bends. Full: docs/invariants/taxi-steering.md#str-6
- [STR-7] Runway lineup must use explicit thresholds (`UpdateHeadingErrorWithThresholds`, 0.5°/1°/15°), never the width-scaled tone overload, whose `MIN_SCALE` clamp leaves pilots 3° off heading with no audio cue. Full: docs/invariants/taxi-steering.md#str-7
- [STR-8] Lineup-aligned hysteresis is fixed literals in `UpdateLineup` (enter <1°/<10ft, exit >2°/>20ft); runway "Lined up" also needs yaw <3°/s (`LineupNoseSettled`); loosen neither. Full: docs/invariants/taxi-steering.md#str-8
- [STR-9] Lineup pulse mode must key on BOTH heading error AND cross-track: intercept-angle saturation can read heading error as ~zero with huge cross-track, leaving the pilot no cue to move forward. Full: docs/invariants/taxi-steering.md#str-9
- [STR-10] Runway lineup steering must stay intercept-angle-based; never reintroduce a bearing-to-threshold blend, which sits on the ±180° wrap past the threshold and produces chaotic sign flips. Full: docs/invariants/taxi-steering.md#str-10
- [STR-11] Every `LiningUp` state entry must reset the heading-error smoother, or the taxi-phase low-pass residual leaks into the lineup tone and can steer the pilot off the runway. Full: docs/invariants/taxi-steering.md#str-11
- [STR-12] No feet-quantity verbal cues for lateral (cross-track) offsets (a blind pilot has no reference for "42 feet left"); the tone is the cross-track instrument, heading numbers are fine, and along-track distances ("Continue to taxiway Y, N feet", [ROL-23], [ROL-27]) are required. Full: docs/invariants/taxi-steering.md#str-12
- [STR-13] Any new public `TaxiGuidanceManager` method touching `_route`, `_state` or `_currentSegmentIndex` must acquire `_stateLock`. Full: docs/invariants/taxi-steering.md#str-13
- [STR-14] `TaxiSteeringTone` must reset `_pulseActive` in both `Start()` and `Stop()`, never trusting caller-side cleanup, or a leaked pulse state pulses the next route's taxiing tone at 3Hz. Full: docs/invariants/taxi-steering.md#str-14
- [STR-15] `TaxiSteeringTone` must refresh volume on every sounding frame, not only in pulse mode, or a pulse→continuous transition can leave the tone stuck at zero volume. Full: docs/invariants/taxi-steering.md#str-15
- [STR-16] Verbal turn direction must come from the aircraft's current heading (`ComputeTurnVerbalFromHeading`), never the route's static `TurnDirection`, which off-axis can contradict the correct tone; past the current segment the advance notice takes the route's direction into a junction, the "… now" the heading carried along the route ([RTE-41]). Full: docs/invariants/taxi-steering.md#str-16
- [STR-17] Runway-destination lineup must anchor on the `start` table (`GetRunwayStarts`), never `Runway.StartLat/StartLon` directly (`RunwayLineupTarget` falls back to it only with no usable start row): that is the pavement edge, hundreds of metres off the lineup point at displaced thresholds. Full: docs/invariants/taxi-steering.md#str-17
- [STR-18] The route-start turn cue has ONE owner (`RouteStartTurnCue`), composed via `ComposeInitialTurnCue` from `LoadRoute` and the handoff RE-ANCHOR, never on the first taxiing frame; delivered once via `ConsumeInitialTurnCue()`, the per-frame one-shot included, angle from `ComputeSteeringHeadingError`, both sides true north (more: see full). Full: docs/invariants/taxi-steering.md#str-18
- [STR-19] After Continue at a runway-destination hold the lineup tone follows the entry stub (`TaxiRoute.RunwayEntryStub`, `LineupStubHeading`) onto the pavement, handing over AT the edge; keep the stub only when it reaches the destination runway's pavement. Full: docs/invariants/taxi-steering.md#str-19
- [STR-20] An entry stub ending on the destination centreline up to `ENTRY_STUB_BEYOND_END_M` (100 m, `RunwayReachGate.StubBeyondEndMeters`) past the recorded end still reaches the runway (`RunwaysOnEntryStub` fallback; `TaxiRouter.DestinationRunways` reads a destination node the same way); never widen either lateral bound past the runway's half-width. Full: docs/invariants/taxi-steering.md#str-20
- [STR-21] `AdvanceToNearestSegment` must not skip past a SHARP junction early (the `ADVANCE_*` hairpin guard, covering every segment past the junction); each gate is measured, so re-run a VirtualPilot A/B before touching one. Full: docs/invariants/taxi-steering.md#str-21
- [STR-22] Everything taxi guidance says in one position frame is ONE utterance (`SpeakNow` → `ComposeFrameUtterance`, flushed by `UpdatePosition`), safety lines first; never call `_announcer.AnnounceImmediate` directly inside the manager. Full: docs/invariants/taxi-steering.md#str-22
- [STR-23] While the opening turn is pending (`_initialTurnPending`) the tone keeps to the side the opening cue SAID (`_initialTurnSign`, capped at 179°), never the short way round, which flips between frames near a reversal. Full: docs/invariants/taxi-steering.md#str-23
- [STR-24] An opening near-reversal (150° or more) goes toward the only side with stands (`RouteStartTurnCue.PreferRampSide`, plain routes only): the navdata has no apron polygons, so stands are the evidence; stands on both sides or neither keep the short way. Full: docs/invariants/taxi-steering.md#str-24
- [STR-25] The runway lineup tone takes the yaw-rate lead (`GuidanceGeometry.LeadToneError`) in `UpdateLineup`'s runway branch, FADING IN from 1 to 6°/s (`LINEUP_FULL_LEAD_RATE_DEG_SEC`; a step made it stutter); "Lined up" and the stopped pulse stay on the RAW heading error. Full: docs/invariants/taxi-steering.md#str-25
- [STR-26] Gate lineup, docking, the backtracks' centerline phases and the rollout tone take NO yaw-rate lead; never add one unmeasured: 1 of 8 logged gate lineups swung past. Full: docs/invariants/taxi-steering.md#str-26
- [STR-27] A leg with no destination ends by `ProgressiveLegEnd.Arrived` (inside 25 m, or stopped within 30 m or, at a hold, after the slow-down call), only while Taxiing, counted down like a hold short, never by the gate radius; no ending ends, nor says "Slow down" or "Stop", on runway pavement, nor a non-hold one beside a runway (`HeldOffByRunway`). Full: docs/invariants/taxi-steering.md#str-27

Mirrored from takeoff-and-callouts.md and gsx-stands-docking.md (they govern the lineup code in TaxiGuidanceManager.Rollout.cs; change them there and here together):
- [TKO-2] Auto-activate-Takeoff-Assist-on-lineup is a one-shot latch (`_autoActivateFired`) that must NOT reset on lineup drift-out; re-engaging after a deliberate manual deactivation would surprise the pilot. Full: docs/invariants/takeoff-and-callouts.md#tko-2
- [DCK-31] Never re-add the runway-style stopped-misaligned pulse to gate lineup; precision parking is docking's job. Full: docs/invariants/gsx-stands-docking.md#dck-31
