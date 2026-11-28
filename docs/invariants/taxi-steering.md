# Taxi steering tone, lineup and turn cues — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/taxi-steering.md`, which Claude Code loads when it reads matching code. Background: [taxi-guidance.md](../taxi-guidance.md).
The text is verbatim from CLAUDE.md as of `1f37801a`; a trailing "→ doc" pointer is the original's. Cross-references such as "the bullet below", "above" or "under Core" point at CLAUDE.md's old single list, whose rules now live in several files: search `docs/invariants/` for the rule's key name to find it.

## STR-1

- `WAYPOINT_CAPTURE_RADIUS_M` (25m) must skip the last route segment or it preempts the gate arrival radius / parking countdown. → [taxi-guidance.md](../taxi-guidance.md)

## STR-2

- Steering tone must stay stereo-pan only — never add frequency/volume modulation to the taxi/lineup tone (pulse mode's on/off volume toggle is the one deliberate exception). → [taxi-guidance.md](../taxi-guidance.md)

## STR-3

- Taxiing tone target must be the continuous arc-length walk (`GuidanceGeometry.WalkTarget`) — a turn/no-turn branch reintroduces one-frame target jumps (hard pan-flips); clamp `t` (the walk START) at the upper bound only, never the lower (clamping low teleports the walk start ~25m at every capture). `f` (the TARGET's fraction) is a different quantity and IS floored at 0, so the target can never land behind the segment start and steer the pilot backwards — the two coexist because the floor only binds beyond a whole look-ahead behind the start. → [taxi-guidance.md](../taxi-guidance.md)

## STR-4

- A sub-metre segment (`DEGENERATE_SEG_M` 1.0m, matching the manager's `len < 1.0 → bearing 0.0`) is a POINT: `WalkTarget`/`CumulativeTurnDeg` must SKIP it before projecting, never project onto it (phantom-axis extrapolation — a restarted route's snap stub gave a target sliding metres from the aircraft) and never force `t = 1` for it (discards the behind-distance, stepping the target ~25m in one frame). → [taxi-guidance.md](../taxi-guidance.md)

## STR-5

- The segment-advance scan is ENDPOINT-distance based, so `AdvanceToNearestSegment` needs the projection pin-breaker (`GuidanceGeometry.HasPassedOntoNextSegment`, 30m cross-track) beside it: the current segment shares its end node with the next, so a wide corner outside the 25m capture TIES them forever and on a long segment (KLAS B, 345m) the aircraft is on the route yet beyond every endpoint — target frozen, tone orbiting a fixed point (KLAS 26R 2026-08-20). It must fire in BOTH un-advanceable cases (the tie AND a later segment still beyond `SEGMENT_ADVANCE_MAX_DIST_M`), must go through `AdvanceSegment()`, and must NEVER fire while the current segment is a hold-short — a silent pass is the runway-incursion direction and outranks un-pinning. → [taxi-guidance.md](../taxi-guidance.md)

## STR-6

- "Straighten." must fire per sustained-yaw episode — never gate it on per-junction `TurnAngleDegrees`; navdata splits real 90° turns into many small micro-bends. → [taxi-guidance.md](../taxi-guidance.md)

## STR-7

- Runway lineup must use explicit thresholds (`UpdateHeadingErrorWithThresholds`, 0.5°/1°/15°) — do NOT call the width-scaled tone overload here; its `MIN_SCALE` clamp leaves pilots 3° off heading with no audio cue. → [taxi-guidance.md](../taxi-guidance.md)

## STR-8

- Lineup-aligned hysteresis (enter <1°/<10ft, exit >2°/>20ft) are fixed literals in `UpdateLineup` — do not loosen back toward the old 2°/5°–15ft/30ft deadband. → [taxi-guidance.md](../taxi-guidance.md)

## STR-9

- Lineup pulse mode must key on BOTH heading error AND cross-track — cross-track can be huge while intercept-angle saturation reads heading error as ~zero; dropping the cross-track branch leaves the pilot with no cue to move forward. → [taxi-guidance.md](../taxi-guidance.md)

## STR-10

- Runway lineup steering must stay intercept-angle-based — never reintroduce a bearing-to-threshold blend; once past the threshold, bearing-to-threshold sits on the ±180° wrap and produces chaotic sign flips. → [taxi-guidance.md](../taxi-guidance.md)

## STR-11

- Every `LiningUp` state entry must reset the heading-error smoother, or the taxi-phase low-pass residual leaks into the lineup tone and can steer the pilot off the runway. → [taxi-guidance.md](../taxi-guidance.md)

## STR-12

- No feet-quantity verbal cues for lateral (cross-track) guidance — a blind pilot has no reference for "42 feet left"; the tone is the cross-track instrument (heading numbers are fine, every pilot has a heading instrument). Along-track distances are not banned: two rules require them, ROL-23's "Continue to taxiway Y, N feet." and ROL-27's `RolloutRunwayReCrossing.ComposeContinueToExit`, which names the exit and the distance. → [taxi-guidance.md](../taxi-guidance.md)

Corrected 2026-10-08: "spatial/cross-track guidance" became "lateral (cross-track)", since ROL-23 and ROL-27 require along-track distances in feet. Evidence: ROL-23 and ROL-27 in `docs/invariants/landing-rollout.md`, and `RolloutRunwayReCrossing.ComposeContinueToExit`.

## STR-13

- `TaxiGuidanceManager._stateLock` must be acquired by any new public method touching `_route`/`_state`/`_currentSegmentIndex`. → [taxi-guidance.md](../taxi-guidance.md)

## STR-14

- TaxiSteeringTone must reset audio-modulation state (`_pulseActive`) in both `Start()` and `Stop()` — never trust caller-side cleanup; a leaked pulse state pulses the next route's taxiing tone at 3Hz. → [taxi-guidance.md](../taxi-guidance.md)

## STR-15

- TaxiSteeringTone must refresh volume on every sounding frame, not only in pulse mode — a pulse→continuous transition can otherwise leave the tone stuck at zero volume until an unrelated state change. → [taxi-guidance.md](../taxi-guidance.md)

## STR-16

- Verbal turn direction must be computed from the aircraft's current heading (`ComputeTurnVerbalFromHeading`), never the route's static `TurnDirection` — off-axis (post-pushback, after a wide turn) the actual turn can be the opposite direction and the static cue contradicts the (correct) tone. → [taxi-guidance.md](../taxi-guidance.md)

Since 2026-11-27 the turn notices also speak about a junction BEYOND the current segment ([RTE-41](taxi-position.md#rte-41)). On the segment that ends at the junction this rule applies unchanged. For a junction further ahead, the advance notice's word comes from the route's direction into the junction over its last 20 m or more (never the per-segment `TurnDirection`), and the "… now" from the current heading carried through the route's bends from where the aircraft is up to it: from the heading alone, a notice said before a curve or from a stand named the wrong turn. Either way the direction the word is turned TOWARD is the route's out of the junction over its first 20 m or more (`RouteAhead.RouteBearingOutOf`), never one navdata piece a metre or two long drawn at any angle.

## STR-17

- Runway-destination lineup must anchor on the `start` table (`GetRunwayStarts`), never `Runway.StartLat/StartLon` directly — the latter is the pavement edge, hundreds of metres off the lineup point at displaced-threshold runways, and routes the aircraft to a node off the runway. `RunwayLineupTarget.Resolve` falls back to the pavement start only when no start row is usable (`TaxiGraph.PickFullLengthStart` returns none), the one legitimate use. → [taxi-guidance.md](../taxi-guidance.md)

Corrected 2026-10-08: the one-line form restores "directly", which it had dropped, and both now name the fallback. Evidence: `RunwayLineupTarget.Resolve`.

## STR-18

- The route-start turn cue has ONE owner (`Navigation/RouteStartTurnCue`), composed through the single `TaxiGuidanceManager.ComposeInitialTurnCue` — by `LoadRoute`, and again by the landing-exit handoff's segment-cursor RE-ANCHOR — never on the first taxiing frame — it fired there as an interrupting `AnnounceImmediate` 50 ms after the SayIntentions import summary and cut it off mid-word (live KATL 2026-08-27; the fifth time two announcements at Calculate have stomped each other, and the established remedy is one utterance). It is delivered EITHER folded into `TaxiAssistForm`'s single standstill utterance OR by the per-frame one-shot — or, on a route that STARTS HELD, in the Continue sentence (`ContinuePastHoldShort`), because the one-shot runs only on a taxiing frame — never twice, via `ConsumeInitialTurnCue()`. ⚠️ The form folds it only on the path that reaches its standstill block: **Progressive Taxi** calls `StartGuidance` and returns before it, so there (as on landing-exit handoffs and `announceSummary:false` callers) the one-shot still delivers the cue — unchanged by this branch and deliberately left alone, since a progressive leg composes no other utterance for it to stomp. The RE-ANCHOR call is load-bearing, not tidiness: when the handoff re-route FAILS, guidance continues on the TOUCHDOWN route, whose cue was composed rolling straight down the runway (heading error ≈ 0, so `Compose` returned null) while the re-anchor moves the cursor to a segment that can sit BEHIND the aircraft — leaving the pilot the hard-panned tone of a turnaround with no words on the degraded path, where the pre-composition design had computed it fresh on the first frame. It names the first NAMED leg at or after the cursor, which for a re-anchored cursor is not `Segments[0]`. The angle MUST be `ComputeSteeringHeadingError`'s value read against the route and cursor just assigned, with BOTH sides TRUE north, or the spoken left/right can contradict the tone's pan and a blind pilot has nothing to break the tie — never `route.Segments[0].BearingDegrees`, a different number (35° apart on the live KATL route). It names the ROUTE's first named leg; ⚠️ that is a robustness improvement for the paths that call `LoadRoute` WITHOUT `StartGuidance` (the three `Rollout` re-routes and `LandingExitPlanner`), NOT the cause of the live bare "Make a U-turn to the left" — `StartGuidance` re-sets `_lastAnnouncedTaxiway` from an identical first-named-segment walk before the first taxiing frame, so on the form's Calculate path the old cue would have named the taxiway too. Commit fec4b05a's message and the first version of that type's doc both blamed the blanked field; they are wrong and this is the correction. → [taxi-guidance.md](../taxi-guidance.md)

Corrected 2026-10-08: the one-line form said the cue's owner was "never the first taxiing frame", which read as a ban on the per-frame one-shot; it now says the cue is never COMPOSED there, and the one-shot stays a delivery path, as this text says. Evidence: `ComposeInitialTurnCue`'s callers in `TaxiGuidanceManager.Routing.cs` (`LoadRoute`) and `TaxiGuidanceManager.Rollout.cs` (the re-anchor), and `ConsumeInitialTurnCue`'s three consumers (`TaxiAssistForm`'s standstill utterance, the per-frame one-shot and the start-held Continue sentence).

## STR-19

- **After Continue at a runway-destination hold, the lineup tone follows the cut-off entry stub (`TaxiRoute.RunwayEntryStub`) onto the pavement before the centreline intercept takes over** (`LineupStubHeading`). Straight from a set-back hold, the intercept turned the pilot onto the grass and lined up hundreds of metres down the runway (KORD 04R Y4: "Turn left" at the line, a 137° turn, "Lined up" 500 m past the intersection picked). The stub is kept ONLY when it reaches the destination runway's pavement (KVPS 12's route "reached" the runway at a node 900 m to its side; following it led away). Hand over AT the pavement edge: a 12 m early handover was measured and is worse (cuts angled entries: 59 new findings for 24 fixed). The Continue callout says "Continue onto the runway, then turn left." while the stub runs roughly along the aircraft's heading. Any other runway the stub touches before reaching the destination is NAMED at the destination hold ("Hold short of Runway 32 and runway 35" — KSLC, KCOS, KSTL, KDTW: intersecting runways at the threshold, entered 30-120 m after a stop that named only the destination), and a destination hold labelled with the RECIPROCAL designator is re-labelled with the pilot's ("runway 22L at Y4" → "runway 04R at Y4"). 100 airports: grass lineups 2,104 → 238, lineups > 120 m from the selected spot 801 → 212, holds naming another runway than the one entered 32 → 2. → [virtual-pilot.md](../virtual-pilot.md)

## STR-20

- **An entry stub that ends ON the destination centreline just beyond the runway's recorded end still reaches the runway** (`RunwaysOnEntryStub` fallback: last stub point within the runway's half-width of the extended centreline, ≤ `ENTRY_STUB_BEYOND_END_M` 100 m past the recorded extent). Taxi2Gate LFPG records 26R as starting at its 600 m displaced threshold, so T12 meets the pavement 47 m "before the runway", the stub was dropped and the lineup tone cut from the hold 98 m to the side across the grass. Never widen the lateral bound: KVPS 12 "reaches" its runway 900 m to the side and must keep NO stub. A real-world full-length 26R (from R1) is not inferable on that scenery — its runway record omits the pavement — so it comes from the pilot's corrections file, never from a rule. → CLAUDE.md
- **The 100 m figure has one home and the bound a second reader (PR #367).** `ENTRY_STUB_BEYOND_END_M` reads `RunwayReachGate.StubBeyondEndMeters`, and so does `TaxiRouter.DESTINATION_BEYOND_END_M`: `TaxiRouter.DestinationRunways` finds the runway of a destination node that lies past the recorded end the same way (within the half-width of the extended centerline, up to 100 m past the extent), so that a last cleared taxiway over another runway is still routed on to it ([RTE-17], (8) and (13)). The same "never widen the lateral bound" holds there: a wider bound would make a parallel runway's extended centerline the destination's own. The rule is mirrored into `entry-stub-call-sites.md`, which loads on `TaxiRouter.cs` and `RunwayReachGate.cs`.

## STR-21

- **`AdvanceToNearestSegment` does not skip past a SHARP junction early** (the hairpin guard, `ADVANCE_*` constants): "nearest" is to segment ENDPOINTS, so on a long leg into a hairpin the far end of the leg after the turn reads nearer — Taxi2Gate LFPG K → Z1 (129°) jumped onto Z1 124 m short of the junction, the "sharp right onto Z1" notice never fired and the tone swung across the grass. Blocked only while ALL hold: tracking the current segment (≤ 30 m), > 90 m to its end, the junction turn 90-150°, candidate > 90° off the heading — and every segment beyond the junction is covered, not just the next (LFPG then skipped two). Each gate is measured (VirtualPilot, 100 airports): at 25 m or 60 m it broke hairpins the early advance HELPS (KJFK 31L MB → M, 161°, switching ~54 m out is what starts the turn in time); with no 150° cap it exposed LEBL K7 → K6 → K7, a dead-end out-and-back across runway 02 whose return crossing has no hold of its own. Final: 2 fixed, 0 new. Re-run VirtualPilot A/B before touching any gate. → CLAUDE.md

## STR-22

- **Everything taxi guidance says in one position frame is ONE utterance** (`TaxiGuidanceManager.SpeakNow` → `ComposeFrameUtterance`, flushed by the `UpdatePosition` wrapper). Every line there is `AnnounceImmediate`, which interrupts, so two lines in one frame meant the pilot heard only the last — measured 2026-09-25 (VirtualPilot `VP_BURST=1`): ~12,000 frames over 100 airports, most often "In 30 metres, slight right." / "Slight right now." / "Slow for turn." with the direction never heard. Never call `_announcer.AnnounceImmediate` directly inside the manager again; safety lines (Stop/Warning/Missed/Unable/Off route/Route changed) are ordered first. Related, same round: "Curving X" waits while the tone asks for a turn the other way ≥ 25°; junction callouts wait until the pilot has come round after the initial turn cue (`_initialTurnPending`); the off-route runway warning needs ≥ 2 kt of CLOSING speed and treats the LOADED route's start node as on-route — never a recalculated route's (that lost 19 of 385 wrong-turn warnings). → [virtual-pilot.md](../virtual-pilot.md)

## STR-23

- **The opening turn tone keeps to the side the opening cue SAID** (`_initialTurnSign`, set by `ComposeInitialTurnCue`): while `_initialTurnPending`, a heading error past 90° pointing the other way is expressed the announced way round, capped at 179° (the tone folds anything past ±180 back to the short way). Near a reversal the shortest way round flips between frames, so "Turn right to come around" was followed by a hard-left tone and the pilot left the stand apron (LOWW Parking 61B). VirtualPilot: 12 taxis off pavement fixed, 6 new. → [virtual-pilot.md](../virtual-pilot.md)

## STR-24

An opening near-reversal of 150° or more goes toward the only side with stands (`RouteStartTurnCue.PreferRampSide`), for plain routes only. The navdata's `apron` table is empty at every airport, so stands are the evidence for which side is paved. The evidence is the graph's Parking-typed nodes. These include fuel and vehicle spots, and any node the parking pass typed for a spot up to 100 m away, which can be a taxiway node. Reading the stand rows instead (gates and GA, cargo and military ramps only) was measured and rejected (VirtualPilot, 2026-11-19, both navdata sets): it flipped more opening turns at gate departures and after exit vacates, and the flights it flipped (KMCI gates 25 and 26, KPIT 28C exit C) left the pavement or were re-routed where before they had not. The wider node set more often finds stands on both sides, which keeps the short way. PHNL taxiway C, 2026-11-06: the short way round was left by 18°, up to 41 m northwest of the centreline and into what OSM maps as grass; stands P149 to P153 and their lead-ins all lay southeast. Stands within 200 m and at least 30 m to one side count; stands on both sides or neither keep the short way. The flipped error is capped at 179° as the tone caps it, and `_initialTurnSign` then holds the tone to that side (STR-23).

## STR-25

The runway lineup tone takes the taxi tone's yaw-rate lead. The runway branch of `UpdateLineup` feeds the tone `GuidanceGeometry.LeadToneError(_smoothedHeadingError, _yawRateDegSec, lead, ceiling, LINEUP_FULL_LEAD_RATE_DEG_SEC)`, the one helper the Taxiing tone also calls, with the same per-aircraft values (`TurnLeadSeconds` ramping to `SharpTurnLeadSeconds`, `TurnLeadMaxDegrees`) and the same 1°/s gate (`GuidanceGeometry.TURN_LEAD_MIN_RATE_DEG_SEC`). It applies through the whole runway lineup: the entry stub (STR-19), the centerline intercept, and the turnaround after a backtrack, which runs the same branch. The thresholds stay 0.5° / 1° / 15° (STR-7), and below 1°/s of yaw the tone is fed exactly what the precision tone was.

The lead fades in. From 3°/s of yaw (`LINEUP_FULL_LEAD_RATE_DEG_SEC`) it is the taxi tone's lead exactly; between the gate and 3°/s it grows linearly from nothing. The Taxiing tone switches its lead on whole at 1°/s, which its 3° and 6° thresholds hide. In lineup that switch stepped the fed error by lead × 1°/s (1.3° on the Fenix A320, up to 1.8° on other aircraft), more than the whole 0.5° / 1° band: through the last degrees, each time the yaw crossed 1°/s the tone cut out or back in, and the dither delayed "Lined up". The first build had the step; the branch review found it, and the harness then measured it (below). Never give the lineup tone a lead with a step in it.

Why: without a lead the tone left full pan 15° before the target and crossed center under a second later in a normal turn, and the pilot's reaction and the airframe's swing carried the nose past. The pilot's own logs of 2026-11-22 to 28, read with `tools/VirtualPilot/lineup_log_stats.py`: 9 of 10 runway lineups swung 5° or more past the target, 7 of them by 19° or more. KATL 27R in the Fenix A320: a right turn at 21°/s, the tone crossed center 0.75 s after leaving full pan, the turn rate held 1.3 s more and took 2.6 s to stop, 53° past, then 23°, 15° and 3° back and forth, about 50 s to line up. The 16 Fenix swings at 5°/s or faster needed a median lead of 1.1 s (overshoot ÷ turn rate; range 0.5 to 2.6 s), which the Fenix's measured 1.3–1.7 s taxi lead covers: replayed with it, the median swing ends 2 to 6° short.

What must stay raw: "Lined up" and its hysteresis (STR-8), the tone pause and the stopped pulse (STR-9) read the raw heading error and cross-track, never the led value. Mid-turn the led value reads near zero while the nose is tens of degrees off: a led alignment test would say "Lined up" in a turn, and a led pulse test would fall silent on a pilot stopped mid-turn. `_smoothedHeadingError` itself is not led either: only the tone takes the projection. The log's `smooth` column stays the smoothed raw error, and the runway lineup row (`seg=-1`) adds what the tone was fed and the filtered yaw rate the lead read as two trailing fields, `fed` and `yaw`, so a tone that drops out can be traced to the lead or cleared of it. One consequence for the last degree: once the tone has centered in a turn it is silent, and it comes back only above the 1° activation threshold, so a lineup can end silent with up to 1° of heading left, where the old tone, sounding all the way in, went silent at 0.5°. "Lined up" still needs under 1° and under 10 ft.

Measured with VirtualPilot (2026-11-28, 100 busiest fs2024 airports, plain navdata, about 2,429 runway lineups; `VP_LEGACY_LINEUPLEAD=1` is the tone without the lead; the tables are the thirteenth round in [virtual-pilot.md](../virtual-pilot.md)). A swing is the nose crossing the target while yawing; a burst is one stretch of sounding tone. For a pilot who hears the tone 1.3 s late on the opening turn, as at KATL: first swing median 36° → 8° (75th percentile 71° → 18°), lineups with a swing of 10° or more 1,523 → 1,096, with two or more swings of 5° or more 657 → 71, off-pavement lineups 578 → 347. For one 0.4 s late, the median logged swing: lineups with a swing of 10° or more 911 → 14, with two or more swings 320 → 0. The same number of lineups reach "Lined up" in every run (2,418 of 2,429; 2,414 of 2,425 for the harness's standing pilot), none lost. Side flips per lineup keep their median (2 or 3). Bursts starting within 3° of the target, median / 90th percentile: 2 / 5 on the old tone, 4 / 16 with the lead switched on whole at 1°/s (the standing pilot; 4 / 8 and 4 / 9 for the delayed ones), 2 / 5 with the fade.

One limit of these figures: the harness steps guidance at 10 Hz and the app runs it once per sim frame, and the heading-error and yaw-rate filters work per frame (0.25 and 0.3). In a steady turn the smoothed error trails the nose by about 0.3 s in the harness and by 0.1 s or less in the app, so the same lead centers the tone about 0.2 s of turn earlier in the sim than in the harness: in a 20°/s Fenix turn about 28° before the target in the harness and about 32° at 30 frames a second. The old tone is late by the same 0.2 s more in the harness. Nothing was flown at the app's rate, and the harness's yaw has none of a real frame feed's jitter, so the bursts say nothing about a tone that cuts in and out from a rippling yaw rate; the `fed` and `yaw` log fields are there to check that in the sim.

The cost that remains: "Lined up" comes farther along the runway, because a pilot who reads the pan as the error finishes a turn later on a tone that centers early. `LINEUP_WRONG_PLACE` (more than 120 m from the expected point) 207 → 216 for the standing pilot, 360 → 376 for the 1.3 s pilot, 289 → 366 for the 0.4 s one, whose lineups end a median 0.7 s and at the 90th percentile 6 s later (3 s is 15 m at its 10 kt); the standing pilot's off-pavement lineups 126 → 136. With the step the same figures were 218, 407, 392 and 140. The owner accepted the trade on 2026-11-28, on first-pass figures that showed 252 → 282 for the 0.4 s pilot; the corrected ones here were reported to him the same day.

Flown and not adopted (never committed; the first three measured with the first version of the meter, so their figures compare only with each other, in the round's second table): a slower sweep, the full-pan band widened to 2 s of yaw (a smaller first swing for the 1.3 s pilot, more wrong-place lines); no lead on the entry stub (loses most of the gain: the opening turn happens there); a lead on the closing rate, yaw rate minus the target's own rotation (fewer wrong-place lines for the 0.4 s pilot, a larger first swing for the 1.3 s one, more side flips); and a fade as the yaw rate minus 1°/s (the same bursts as the shipped fade, wrong-place 215, 364 and 356, but a 10° median first swing and 1,231 lineups with a swing of 10° or more for the 1.3 s pilot). Re-fly the three pilots before changing the lineup tone, and read the bursts as well as the swings.

## STR-26

Gate lineup, docking, the two backtracks' centerline phases and the rollout tone take no yaw-rate lead. Gate lineup is the other branch of `UpdateLineup` and shares the runway lineup's 0.5° / 1° / 15° profile, which makes it the obvious next candidate, and the logs say it does not need one: of 8 gate lineups in the pilot's logs of 2026-11-22 to 28, 1 swung 5° or more past its target (5.9° at 6°/s), because they are slow, small turns (`py tools/VirtualPilot/lineup_log_stats.py --gate <logs>`). The others have no such measurement at all. A lead is not free (STR-25: "Lined up" comes later for a pilot who does not overshoot, and a lead with a step in it makes a precision tone cut in and out), so add one only on evidence: the pilot's own logs first, then VirtualPilot's three lineup pilots, old tone against new.

STR-19 to STR-23 came with the taxi/landing port (`feat/taxi-landing-port`) and are verbatim from that branch's CLAUDE.md as of `4854ec3d`. They sit on top of main's own designs, which win wherever the two overlap; their figures were measured on the owner's local build, and of the sweeps they name only `tools/VirtualPilot` and `tools/ExitConsistencySweep` are in the repository, so re-measure with VirtualPilot ([virtual-pilot.md](../virtual-pilot.md)) before touching one.
