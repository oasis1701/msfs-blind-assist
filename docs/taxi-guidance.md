# Taxi Guidance

Turn-by-turn taxi assistance for blind pilots. Combines a continuous stereo-panned steering tone ("taxiway localizer") with spoken announcements for turns, taxiway crossings, hold-shorts, and arrivals. Works on any airport the user's navdatareader database covers, from major hubs down to small GA fields.

## Overview

**The problem:** Blind MSFS pilots cannot taxi between gates and runways. Before this feature, the app relied on gate-to-runway teleport because there was no accessible way to follow painted centerlines, read taxiway signs, or react to ATC clearances on the fly.

**The solution:** Two synchronized feedback channels driven by the navdatareader taxi graph and live SimConnect position:

1. **Spoken announcements** (tactical) — upcoming turns, taxiway changes, hold-short callouts with distance countdowns, crossing callouts, arrival.
2. **Continuous steering tone** (fine steering) — stereo pan tells the pilot which way to steer to stay aligned with the active segment's bearing. Silent when on-track.

**Key design principle:** Every airport the user's database exposes is in scope — no airport-specific assumptions. Taxiway names like `A`, `K2`, `LINK 53`, `HAWKER` all flow through unchanged from the DB.

## Key Files

- `MSFSBlindAssist/Services/TaxiGuidanceManager.cs` — real-time state machine, announcements, position tracking
- `MSFSBlindAssist/Services/TaxiSteeringTone.cs` — stereo-panned steering tone with hysteresis
- `MSFSBlindAssist/Navigation/TaxiGraph.cs` — graph construction (nodes, edges, taxiway name index)
- `MSFSBlindAssist/Navigation/TaxiRouter.cs` — ATC-constrained A* pathfinding
- `MSFSBlindAssist/Navigation/ClearedCrossingHolds.cs` — cleared runway crossings, the Hold short key's decision and their sentences (`ClearedCrossingCallouts`); rules in `.claude/rules/cleared-crossings.md` (see "Cleared crossings" under "Runway crossings and entries")
- `MSFSBlindAssist/Navigation/TaxiwayHoldPlacement.cs` — where a hold short of a taxiway stops, set back from the junction; rules in `.claude/rules/taxiway-holds.md` (see "Taxiway holds: where the stop goes"). CLAUDE.md's "Where things live" row lists `taxiway-holds` and `cleared-crossings` since 2026-11-30; before, it had no room for them.
- The Taxi Assist window's step list (stage 3 of the Taxi UI Redesign, 2026-11; see "Taxi Assist Form (route entry)"), all in `MSFSBlindAssist/Navigation/`: `ClearanceStep.cs` (a step, its kind and target kind, its sentences), `ClearanceStepEntry.cs` (the step block's kinds, box labels and names, and what it says), `ClearanceNameLists.cs` (the name box's lists), `ClearancePlan.cs` (`ClearancePlanner.Build` → `ClearancePlan`, the one plan Calculate routes; `ClearanceRouteChecks`; `ClearanceTrim`, the trim to what is still ahead), `ClearanceProgress.cs` (guidance's progress the trim reads), `ClearanceListFollow.cs` (the list following guidance while the window is active), `ClearanceLegEnd.cs` (where a leg with no destination ends), `ClearanceRows.cs` (re-keying the picks when the router leaves a cleared taxiway out), `ProgressiveTerminator.cs` and `ProgressiveLegEnd.cs` (how that leg ends and is counted down, [STR-27]), and `RunwayEntryList.cs` (the Runway entry list). Rules: [RTE-40] in `.claude/rules/taxi-routing.md`, [TURN-8] in `taxi-turn-picks.md`.
- `MSFSBlindAssist/Database/Models/TaxiPath.cs`, `TaxiNode.cs`, `TaxiRoute.cs`, `StartPosition.cs`
- `MSFSBlindAssist/Database/LittleNavMapProvider.cs` — `GetTaxiPaths()`, `GetRunwayStarts()` queries + taxiway name normalization
- `MSFSBlindAssist/Forms/TaxiAssistForm.cs` — route entry UI
- `MSFSBlindAssist/Forms/Settings/TaxiGuidancePanel.cs` — user settings dialog
- `MSFSBlindAssist/Forms/LandingExitForm.cs` — pre-touchdown runway-exit picker
- `MSFSBlindAssist/Services/LandingExitPlanner.cs` — touchdown detection + auto-activation
- `MSFSBlindAssist/Navigation/LandingExit.cs` — exit-node model returned by `TaxiGraph.GetLandingExits()`

## Architecture

### Data flow

```
navdatareader SQLite → LittleNavMapProvider.GetTaxiPaths()
                    → TaxiGraph (nodes, edges, name index)
                    → TaxiRouter (ATC-constrained A*)
                    → TaxiRoute (segments with turn angles, hold-shorts, lineup targets)
                    → TaxiGuidanceManager (state machine + position tracking)
                    → TaxiSteeringTone (stereo pan) + ScreenReaderAnnouncer (speech)
```

### Graph construction

- Endpoints within ~1 meter (~0.00001° lat/lon) merge into the same node via spatial hashing.
- Node types: `Normal`, `HoldShort`, `ILSHoldShort`, `Parking`.
- Edges are bidirectional, with `DistanceMeters` (haversine) and `BearingDegrees` (initial bearing along the edge).
- Taxiway name comparisons are `StringComparer.OrdinalIgnoreCase`; names are trimmed and internal whitespace collapsed at DB load.
- The name index (`_taxiwayNodeIndex`) maps each taxiway name to the set of node IDs it touches — used by the router to detect intersections where two named taxiways meet.

**Hold-short name quality:** When a hold-short node has multiple incoming taxiway names, the graph picks the best "connector-style" name via a tiered ranking:

1. **Tier 1** — names containing both a letter and a digit (`A5`, `NB1`, `K2`). These almost always identify the specific connector. Prefer the shortest; break ties alphabetically.
2. **Tier 2** — any other non-empty name. Prefer the longest; break ties alphabetically.

This gives the pilot the connector name (`Hold short taxiway A5`) instead of a generic parallel name (`Hold short taxiway A`) — the connector name is actionable for identifying which hold-line you're at.

### Runway hold-short selection (ILS preference + synthetic back-off)

`TruncateToHoldShort` picks the correct stopping point for a runway-destination route. Two universal-DB refinements keep it reliable across every airport the user's navdatareader build might expose:

1. **Full-length hold by default; `ILSHoldShort` (IHS/IHSND) over `HoldShort` (HS/HSND) only on request, and only on the *same final approach*.** By default (`preferIlsHold == false`, `RunwayHoldShortSelector.Select`) the route stops at the hold-short closest to the runway, of either type — the full-length line (EGKK A1/M1), matching a normal ATC clearance (user decision 2026-07: never make the IHS preference the default again). With the Taxi planner's **"CAT 3 / low-visibility hold (LVP)"** checkbox ticked (Alt+3; `TaxiAssistForm.chkCatIiiHold`, runway destinations only; `preferIlsHold == true`), a route that passes both on the way to the same runway stops at the ILS hold-short: ILS hold lines sit farther back from the runway (ICAO Annex 14: ~90–107.5 m) to protect the localizer critical area, so the IHS is the correct hold line when low-vis / LVP is in force. Plain HS distances scale with runway code (30 m Code A → 90 m Code E/F). When only one type exists in the DB, whichever is present is used. **The IHS preference is gated on geometric proximity (`SAME_APPROACH_IHS_MAX_M = 150 m`): an IHS that is farther from the runway than the latest HS is honoured only when the two holds are within 150 m of each other** (i.e. the ILS hold genuinely sits just behind the CAT I hold on the same connector). Otherwise the latest (closest-to-runway) hold-short of either type is used. **Why:** the previous unconditional IHS preference broke at airports where the cleared route merely *crosses* an ILS-critical-area hold on a transit taxiway before turning onto the final connector — that transit IHS hijacked the truncation and the manager announced the hold a whole taxiway early (OMDB 30R via N12, fs2024: the route runs down taxiway N, which carries its own IHS nodes ~620 m from N12's hold, then turns onto N12; the N IHS was picked over N12's actual 30R hold).
2. **Synthetic 60 m back-off when no HS/IHS node exists.** Some airports in some DB builds have runways with no hold-short graph nodes at all (older navdata, partial Navigraph merges, small GA fields). Rather than routing the aircraft onto the runway, we walk backwards along the route from the point where it MEETS THE RUNWAY and stop at the first node that is at least 60 m from it — an ICAO-Annex-14-inspired minimum distance. The final segment is marked `IsHoldShortPoint = true` so the guidance manager announces "Hold short" normally.

   **The reference is the route's runway-ENTRY node (`_destinationNodeId`), never the lineup target**, and the index choice is delegated to the pure `RunwayHoldShortSelector.SelectSyntheticBackoff` so the matrix is pinned. For an ordinary full-length departure the two coincide, so this is a no-op there — but they diverge by hundreds of metres on three shapes, and on every one of them the lineup target is the wrong end to measure from: a **full-length backtrack** (the lineup point is the FAR threshold, past the route's actual end), a **named-holding-point departure** (the route is pinned through a stub whose entry sits back from the lineup spot), and **any runway `TaxiGraph.FindRunwayLineupEntryNode` retargets** — measured over the whole DB, 81 of 81 retargeted runway ends put that entrance ≥ 60 m from the lineup point. Measuring from the lineup target on any of them makes the FIRST candidate (the route's last node, which is ON the pavement) clear the back-off, so nothing is truncated and that on-runway node is tagged "Hold short of Runway X" — a blind pilot told to stop ON the runway, which is exactly what the method's own guard four lines below forbids. Real examples in the shipped fs2024 DB: UBSA 04 (42 of 43 stands route with no hold node), EGDL 21 (69 of 69), SVBM 27 (23 of 26).

   **`-1` (nothing far enough back) is a meaningful answer and must stay one.** It happens when the whole route sits inside the 60 m bubble — a stand right beside the runway. `TruncateToHoldShort` then tags NOTHING and `HandleArrival`'s runway-arrival fallback (`_hasLineupTarget && _isRunwayLineup`) owns the stop. Degrading `-1` to "the last segment" is what puts a pilot on the pavement.

The destination name passed to `TruncateToHoldShort` (e.g. `09R`) is stamped onto the final segment's `HoldShortRunway` so the announcement is specific ("Hold short runway 09 Right") even when the hold-short node itself has no runway label.

**A route calculated at that hold line** (2026-12-27, OTHH 34L on L). Only a segment's END can be the stop, and the node nearest to an aircraft waiting at the line is the line's own (without a clearance, where the start is the nearest node ahead, the node just beyond it). The route then started past the line, and the stop came at the next place it offered: 53 m from the centreline on a drawn-out entry, or at another taxiway's hold after a way round. `Navigation.RouteStartAtHold.Find` starts such a route one node further out, so the line ends its first segment. The stop can be anything `TruncateToHoldShort` can choose: a scenery hold line of that runway (or any line within 200 m of the entry), the holding point the pilot picked, or, for a taxiway without a line there, the last node at least 60 m from the entry and clear of every runway. It is the start's own node, or one further out within 30 m of the aircraft (nodes can lie a few metres apart) and on the first cleared taxiway. Only for a runway destination, with the aircraft off every runway's pavement and at most `RouteRunwayCrossings.StopPassedToleranceMetres` (10 m) past the stop; never for a landing-exit route or a route that starts with a lead-in. An aircraft facing away (pushed back there tail first) gets the same stop and its turn cue; one that faces the runway at the line gets no cue (`IsAtItsOnlyHold`). The node further out can lie far behind on a long straight, so no "the route begins ... from your position" is said while the aircraft is on that segment; from an apron beside it, it is. Measured with the aircraft put at the stop of its own route, at 455 airports (1,338 runway entries): without taxiways the same stop comes back at 1,277 (before: 48), with the last taxiway cleared at 932 of 966 (before: 101 of 968). What is left is mostly two lines within a few metres of each other. An off-route recalculation (`TryRecalculateRoute`) does not do this.

### ATC-constrained routing

The router follows the pilot's clearance in order, not the globally shortest path:

```
For each taxiway name N_i in sequence:
    intersection = FindNodesOn(N_i) ∩ FindNodesOn(N_{i+1})
    A* from currentNode to any node in intersection
    currentNode = intersectionNode
After last taxiway: A* to destination node
```

This ensures `via Alpha, Bravo, Kilo` really goes A→B→K and not a shortcut via some other taxiway. If no path exists on the given sequence (typo, disconnected taxiways), the router falls back to unconstrained A* and the manager announces that the sequence couldn't be honored.

Wherever that A* is free to choose (no clearance, the way to the first taxiway, the way from the last one to the stand, a bridge), metres among parking stands count twice (`RouteAmongStands`, [RTE-51](invariants/taxi-bridge.md#rte-51)): a line drawn through a row of stands is driven only to a stand in it, or where nothing else leads on without turning the aircraft round.

### State machine

```
Inactive → RouteLoaded → Taxiing → HoldShort → Taxiing → … → LiningUp → Arrived
                             ↓                      ↑
                         (off route) → recalculated─┘
```

- `Inactive` — no route loaded.
- `RouteLoaded` — route calculated, waiting for movement.
- `Taxiing` — position feed drives segment advancement, tone, announcements.
- `HoldShort` — tone paused, movement must stop. User presses continue (Input > `Y`) to resume.
- `LiningUp` — final approach to destination runway or gate; tone drives lineup heading.
- `Arrived` — destination reached; guidance stops.
- `ProgressiveHold` — a leg with no destination (Progressive Taxi) reached its end (see "Position tracking", [STR-27]): the tone stops, the leg end's sentence is spoken ("Hold short of taxiway L. Set a new route when cleared.", from its `ProgressiveTerminator`), and guidance holds until a new route is calculated; Continue does nothing. The window drops the finished leg's steps on this state and keeps the ones typed since the last Calculate for the next leg; a leg end that is not a Progressive one, reached before that leg is calculated, empties them ([RTE-40]).
- `BacktrackingOnRunway` — landing-side backtaxi to the apron after reaching the runway end without exiting (steer on the reciprocal runway heading).
- `BacktrackDeparture` — full-length backtrack departure (see below).

### Full-length backtrack departure (opt-in)

Some runways have **no full-length parallel taxiway** — you enter the runway at an intermediate point, backtrack toward the departure threshold, turn around on a pad/loop, and take off the other way (e.g. iniBuilds EGNM 32 via D1, EGGW). This is **opt-in** via the Taxi planner **"Full-length departure (requires backtrack)"** checkbox (runway destinations only, default OFF). **Every non-checked path is unchanged** — the feature is entirely inert unless the box is ticked.

Flow when checked:
1. **Entrance (geometric, name-independent).** `TaxiAssistForm.OnCalculateClicked` calls `TaxiGraph.FindBacktrackEntryNode(thr, far, halfWidth, aircraft)` to pick the taxiway→runway entrance: the reachable (same connected component) on-runway node **closest to the departure threshold** that has a graph neighbour **off** the runway (a real junction). Measuring "closest" from the departure threshold makes it **direction-aware** — the same airport picks D1 for 32 and A1 for 14. This is deliberately NOT `GetRunwayIntersections`, which keys on taxiway NAMES: backtrack sceneries routinely leave every `taxi_path` name empty (EGNM), so a name-based scan finds nothing. The route's destination node becomes this entrance; the **lineup target stays the full-length threshold**.
2. **Route + hold-short.** The A* route ends at the entrance, held short (`LoadRoute(..., fullLengthBacktrack: true)` → `_backtrackDeparture`). `TruncateToHoldShort`'s synthetic back-off references the **entrance**, not the far full-length threshold (which is hundreds of metres past the route's end).
3. **Backtrack (`BacktrackDeparture`).** On Continue, `UpdateBacktrackDeparture` steers along the runway centreline on the **reciprocal** of the takeoff heading toward the departure threshold, using the same cross-track + intercept model as `UpdateLineup`. **This is geometric** (from `RunwayCenterlines`), never A* — the runway pavement is not continuously in the taxi graph (gaps), so it cannot be routed. Never silent: the tone pans to guide the entry turn and hold the centreline.
4. **Turnaround + handoff.** On reaching the threshold (`BACKTRACK_DEP_HANDOFF_M`), it hands to `LiningUp` at the full-length point. `LiningUp` already pans an arbitrary heading error, so the 180° turnaround, final alignment, "Lined up", and `RequestTakeoffAssistAutoActivate` all reuse the normal full-length-departure machinery. Pad-vs-loop geometry needs no special handling — the pilot uses whichever pad exists; guidance only steers heading + centreline.

**Non-silent turnarounds (both backtracks).** Neither `BacktrackDeparture` nor the landing `BacktrackingOnRunway` goes silent during the 180°. While heading error > 90° the tone tracks the raw error (no low-pass) so it pans hard to whichever side the pilot commits and follows them around; below 90° it low-passes for smooth fine steering as they straighten. The old "silent while > 90° from the backtrack target — direction is ambiguous" gate was removed (user ruling 2026-07: silence reads as "system gave up").

**End of the landing backtrack — the tone must be STOPPED, not just left alone (2026-08-23).** `UpdateBacktracking` reaches the connection node, announces and sets state to `Taxiing` with `_route` still null. `UpdatePosition`'s `_state != Taxiing || _route == null` guard then early-returns before anything touches the tone — so a tone still sounding at that moment never receives another heading-error update and holds its last pan for as long as the pilot keeps taxiing. Reported from CYYZ as "stuck in the right ear"; 68 s of it in the log, from the handoff to the end of the session. The sibling branch a few lines above (no taxiway connection found) has always called `_steeringTone.Stop()` for exactly this reason; the success branch simply never did. **Every path that lands in `Taxiing` with a null route must stop the tone first.** The callout also names the state the pilot is now in — *"Runway vacated. No route set — use the taxi planner for a route to your stand."* — because a status query there answers *"No route loaded."*, which is true but reads as a fault unless they were told.

**The backtrack's connection node is passed ABEAM, not driven over — the hand-off must not need the aircraft within 25 m of it (2026-10-04, taxi-landing-port review finding 1).** `FindBacktrackConnectionNode` filters its node to be CLEAR of every runway corridor, so that a *"Runway vacated."* spoken 25 m from it is true; at CYYZ 05 (2026-10-03) that put the node on taxiway H, 70-88 m off the 05/23 centreline. But `UpdateBacktracking` kept steering the tone to the centreline, *"Taxiway ahead. Vacate runway."* named no side, and the hand-off still wanted 25 m: a pilot following the tone passed the node abeam at 69 m and the distance climbed for good (197, 174, 152, 132, 113, 97, 83, 73, 69, 73, 84, 99, 117, 128), then stopped on the runway 47 m past the H/J junction with nothing more said. Main's unfiltered node sat on the centreline, so it handed off but claimed "vacated" on the pavement; the filter fixed the false claim and removed the only way to reach the node. The connection-node leg is now `Navigation/BacktrackConnectionHandoff` (pure, pinned by `BacktrackConnectionHandoffTests`): inside `AnnounceMetres` (200 m), once the aircraft has come round onto the backtrack heading (centreline error ≤ 90°, the targeted backtrack's own wait), the callout names the taxiway and the side — *"Taxiway H ahead on the left. Vacate runway."*, the name from `TaxiGraph.PreferredTaxiwayNameAt` (the ranking `Build` has always named a hold node with, so the two can never name one node differently), the side from the aircraft's own bearing to the node against the backtrack heading with the exit turn direction's 10° floor (`SideMinDeg`, no side below it) — and the tone leaves the centreline law for the bearing to the node, the way the Normal-exit tone does after "turn now" (the smoother is reset so the step is heard where it is said). The hand-off (`Decide`) is then: clear of every runway corridor → *"Runway vacated. No route set…"*, tone stopped, `Taxiing`, wherever the aircraft is; within `HandoffMetres` (25 m) of the node but still on pavement → the ended-on-runway clearing phase. Before the approach has been announced NOTHING changes — a pilot backtracking on the grass beside the pavement (LGZA 16) is clear of every corridor from the start and must still be steered back to the runway, never told it was vacated. Both entries into the clearing phase (this one and `HandleArrival`'s "taxiway data ends" arm) raise `PositionStreamRequired` AFTER the state change (finding 3, EXIT-9): the state is `Arrived`, on which MainForm stops the position feed `UpdateArrivedRunwayClearing` is driven from, so the phase never received a frame and *"Continue ahead until clear"* was the last thing said.

Pinned by `BacktrackEntryTests` (entrance geometry). Everything past the entrance is sim-facing — verify in the sim (turn side and `BACKTRACK_DEP_HANDOFF_M`/`_APPROACH_M` distances are the most likely tuning points).

### Named holding-point departure (opt-in, 2026-07-26)

ATC clearances name PAINTED holding points ("Runway 28, hold short A2" at LSZH) that often do
not exist as named taxiways anywhere — the designator lives only on the painted line. In OSM
they are `node[aeroway=holding_position]` refs; in navdata they are nothing (and at MK Studios
LSZH the entry stubs aren't even named, so the name-keyed intersection-departure list can't
offer them). Offered in the Taxi planner's **Runway entry** list (Alt+I, runway destinations
only), among the intersections in order down the runway, each labelled "A2 (holding point), 3600
metres remaining" (`RunwayEntryList.Build`; see "Runway entry list" under "Taxi Assist Form"
below). Until stage 4 of the Taxi UI Redesign (2026-11) it had a list of its own behind the
**"Depart from named holding point"** checkbox (`chkHoldingPoint`/`cmbHoldingPoint`, Alt+P,
mirroring the intersection block), with a spoken fallback and an auto-untick when the runway had
none; with nothing to offer, the one list now simply holds Full length and the intersections.

- **Data:** `OsmTaxiSource` fetches `holding_position` nodes (ref, name-tag fallback) into
  `AirportTaxiData.HoldingPoints`; `AugmentingAirportDataProvider.GetHoldingPoints(icao)` serves
  them from the per-ICAO cache (no fetch of its own; empty when augmentation is off/uncached —
  the Runway entry list then offers no holding points). OSM-dependent by design: no OSM
  reachability that session → no named holding points.
- **Resolution (`TaxiGraph.ResolveHoldingPointEntries`)** is geometric + name-independent,
  mirroring `FindBacktrackEntryNode`: a point binds to the selected runway within
  `maxPointPerpMeters` (200 m) of its centerline; its entry is the nearest same-component
  on-runway node with an off-runway neighbour within 200 m of the point. **The painted point
  only SELECTS the entry node** — hold-short PLACEMENT on the resulting route stays 100 %
  navdata-authoritative (`TruncateToHoldShort` and the whole tuned pipeline are untouched); this
  deliberately does NOT implement the deferred "holding_position sharpening" item.
- **Corridor pin (2026-08-08 — the EGLL 27R A2/A3 fix).** Selecting the entry node is NOT enough:
  the path TO it is a free A* choice, so the pilot can be routed up a NEIGHBOURING stub that
  merges with the chosen one short of the runway. Reported at EGLL 27R — the pilot picked **A2**
  and was told to hold at **A3**. Reproduced against the owner's navdata: A2 and A3 merge ~130 m
  before the pavement, so **both painted points resolve to the SAME entry node (1099)**; from the
  south-west the free route runs up A3, rejoins A2 for its last ~60 m, and reaches the entry
  exactly as asked — but the only hold line it crosses is A3's (A2's, node 1091, is never on the
  route). `TruncateToHoldShort` takes the LAST hold node ON THE ROUTE, so guidance stopped at and
  correctly named A3. The name was right; the corridor was the bug.
  So `ResolveHoldingPointEntries` now also returns `RunwayIntersection.HoldNodeId` — the painted
  LINE's own graph node, snapped PER POINT via `NamedHoldingPointResolver.SnapToNode` (extracted
  from `Resolve` so the two can never drift; per-point, because `Resolve` collapses duplicate
  names and would answer for the wrong line at an airport with two A4s). `LoadRoute` takes it as
  `holdingPointHoldNodeId` and `ApplyHoldingPointPin` rebuilds the route as
  *start → hold line* (clearance-constrained) + *hold line → entry* (unconstrained; the
  clearance is all behind you by then), joined by `TaxiRouter.Concatenate` — which REBUILDS from
  the combined node list rather than appending segment lists, so cumulative distances and the
  turn at the seam are computed rather than inherited. Measured on the real graph: free route
  422 m holding at A3 node 1123, pinned 620 m holding at A2 node 1091.
  **The pin degrades to a no-op on every doubt** — node missing/unreachable/equal to the
  destination, already on the route, either leg unbuildable, or a detour past
  `HOLD_PIN_MAX_RATIO` (2.0) + `HOLD_PIN_MAX_PAD_M` (500 m, the recalc gate's numbers). It can
  only make the route match the request, never make a working route worse. A pinned route is
  EXPECTED to be longer — that is what choosing a stub means — so do not tighten those bounds
  into a "shortest route wins" rule. The pin is stored in `_holdingPointHoldNodeId` and re-applied
  by `TryRecalculateRoute` (before its sanity gate, so the gate judges the route actually flown),
  for the same reason `_preferIlsHold` persists: a recalc that dropped it would quietly hand the
  pilot back the corridor they didn't choose.
- **Lineup semantics:** entries past the start-table lineup point (+50 m margin) reuse the
  intersection-departure machinery unchanged (destination node = entry, lineup target = entry
  projected onto the centerline → partway lineup, Takeoff Assist auto-activation). Full-length
  entries — deliberately INCLUDED, unlike the intersection list — keep the start-table lineup
  target and just force WHICH stub the route uses (the A2-vs-A1 choice). Precedence at
  Calculate: backtrack > the Runway entry choice (an intersection item runs the intersection
  branch, a holding-point item this one; one list, so the two are never both chosen since 2026-11).
- Confirmation is part of the single post-StartGuidance standstill utterance ("Holding point
  A2, runway 28. About … of runway ahead."). (That fix also removed the leftover SECOND
  intersection AnnounceImmediate, which was stomping the joined utterance and silently
  swallowing the reach warning whenever an intersection was chosen.)

Pinned by `HoldingPointEntryTests` (resolver geometry + `HoldNodeId`) + `TaxiRouterTests`
(`Concatenate`) + `OsmHoldingPositionParseTests` (parse). The picker/route flow is sim-facing —
verify in the sim.

#### Anchoring and gates (2026-08-07 — the EGKK 26L pass)

Three defects, all found because EGKK 26L's whole A/M holding area was missing from the picker.

- **`ResolveHoldingPointsForRunway` (`PopulateHoldingPoints` until 2026-11) measures against
  the OUTER ENVELOPE** of the pavement edges (`Runway.Start/End`, i.e. `runway_end`) and the start-table departure lineup points —
  `TaxiGraph.ChooseHoldingPointExtent`. Neither source alone works, because navdata disagrees
  with itself in BOTH directions:
  - EGKK 26L departs 406 m BEYOND its `runway_end`, so the edge anchor put A1/A2/A3/M1/M3 at
    −237…−406 m along and the `ptAlong < −30` gate dropped the entire A/M holding area.
  - EGLL 09R and EHAM 36C put the start row 45 m and 480 m INTO the runway, so the lineup
    anchor dropped the full-length holds behind it — measured against the live navdata + OSM,
    that cost EGLL 09R its N1/NB1, EGLL 27L its N8/NB8, and EHAM 36C its CAT III hold.

  The envelope only ever grows the window, so no entry either source would have offered can be
  lost; `LineupAlong` still says where the departure point sits inside it, which is what the
  Partway (intersection-semantics) test compares against. The far lineup point is found BY
  DESIGNATOR (`ReciprocalRunwayName`), never by proximity — EGKK's 08L lineup point is nearer to
  08R's pavement edge than 08R's own is.
- **`MIN_ALONG_M` is −40 m, not +5.** A full-length entry stub meets the runway at (often just
  behind) the lineup point. A positive floor filtered that junction out and the full-length points
  then snapped to the NEXT entrance downfield — at EGKK, M1/M3 resolved to the A entrance 112 m
  in, so picking "M1" silently routed you to a different stub.
- **The point-binding gate is the resolver's own `maxPointPerpMeters` (200 m), NOT
  `HOLDSHORT_RUNWAY_MATCH_M` (150 m).** That constant sizes a different judgement — which runway a
  hold-short node protects — where tightness matters because EGKK's two centerlines run only
  ~200 m apart. Here the runway is already chosen and the entry node still has to sit on this
  centerline, so the gate only has to admit a set-back CAT II/III hold: EGKK A3 is 162 m out.
  A point whose NAME parses as a runway designator (`08L/26R` — how OSM labels a runway-crossing
  hold line; since 2026-08-14 also the dash form `36C-18C`, which is how EHAM maps its runway
  hold lines) is skipped; it is not something ATC clears you to depart from.

#### Behind-threshold holds (2026-08-14 — the EGCC 23L VB1/T1 pass)

Manchester's Runway 2 exposed a THIRD anchoring case: airports that paint their full-length
departure holds on the lead-in taxiways of a holding/queue area **behind the threshold**. EGCC
23L's real, ATC-used holds sit 73 m (VB1) to 430 m (T1) behind the pavement edge — and unlike
EGKK 26L, whose set-back holding area is rescued because its start row sits 406 m back (the
envelope grows), EGCC's 23L start row sits 96 m INTO the runway, so the envelope stays at the
pavement edge and the `ptAlong ≥ −30` gate dropped VB1/VB2/VA1/VA2/T1/S1 wholesale while ATC was
saying "line up 23L via VB1".

A behind-threshold point (−1000 m ≤ ptAlong < −30 m, still within the 200 m perp gate of the
EXTENDED centerline) is now admitted, but ONLY under three gates, all required — the design goal
was explicitly "get EGCC's points without showing false points elsewhere":

1. **Kind vouch (opt-in):** the caller must confirm via `behindThresholdEligible` that the
   point's OSM `holding_position:type` marks a line that GUARDS a runway — `runway` (the normal
   lineup hold: EGCC VB1/VA1/T1) or `ils` (its set-back CAT II/III twin: VB2/VA2). `intermediate`
   queue-ladder holds (EGCC V1–V6) and UNTAGGED points (EGCC S1 — a real hold, accepted loss)
   stay out. Callers without kind data pass null and keep the old behavior byte-for-byte — every
   pinned test and every non-form caller is unchanged.
2. **Ownership guard (`AnotherRunwayClaimsPoint`):** no OTHER runway's centerline
   (`RunwayCenterlines`, self + reciprocal excluded by `runwayName` designator) may be closer to
   the point (5 m margin against float noise on the collinear self-line). EGCC's V-series sit
   almost midway between the parallels (197 m vs ~190 m) — without this they'd migrate between
   lists. The other runway's claim window is its span EXTENDED by the same 1000 m
   behind-threshold band on both ends — the claim window must equal the admission window, or a
   point behind BOTH runways' thresholds falls in neither narrow window and the guard never
   fires (LEMD: Y-1, 36R's hold 82 m from its line, was also admitted to 14L's list at 169 m
   perp through exactly that gap). Needs `runwayName`; null keeps admission off.
3. **Threshold-bound binding:** the entry may bind no farther from the point than the threshold
   anchor itself is (+60 m slack) — `bindCap = max(200, dist(point, thr) + 60)` — so a
   behind-threshold point can structurally only select the full-length entry (or nearer), never
   a junction downfield.

Ties: several behind-threshold holds share the full-length entry and tie exactly on along-track,
so the sort now tie-breaks by the painted line NEAREST its entry (then name, for determinism) —
that line is "the normal clearance" `AnnounceDefaultHoldingPoint` names (EGCC 23L: VB1 at ~90 m
beats T1 at ~430 m). The resolver's order decides only that call-out now: since stage 4 (2026-11)
the planner's Runway entry list is ordered by `RunwayEntryList.Build` (along the centreline from
each entry's projected position, intersections before holding points on a tie, then label,
ordinal), so holds sharing one entry, which tie exactly, read there in label order (T1 before VB1).

Measured before/after with the real resolver over the owner's fs2020 DB + live OSM at 12
airports, every runway direction: **zero entries removed anywhere**; additions only at airports
that genuinely paint set-back holds (EGCC 23L +VB1/VB2/VA1/VA2/T1; EDDF's east/west queue areas;
EHAM's polderbaan lines, which the dash-designator fix then filters as unnamed-in-AIP). Pinned by
the behind-threshold block in `HoldingPointEntryTests`.

### Runway centerlines — pairing and bogus start rows (2026-08-07)

`TaxiGraph.RunwayCenterlines` drives "on runway X" in Where-Am-I, runway-led hold-short naming,
and runway-crossing detection. Two independent failures at EGKK left it EMPTY, then wrong.

- **Pairing runs the reciprocal-DESIGNATOR pass FIRST, then heading for the leftovers.**
  Designators are reciprocal by definition and the side letter keeps parallels apart (08L pairs
  only with 26R), whereas `start.heading` is wrong often enough to mis-pair whole airports: EGKK
  stores 08L and 26R both at 257.6° and 08R and 26L both at ~168° (nothing paired — zero
  centerlines), and LEMD stores 0° on runways pointing 322°, which made the heading test read 32R
  as the reciprocal of 18L and 32L as of 18R — two lines drawn DIAGONALLY ACROSS THE AIRFIELD and
  no correct line at all. The bearing between the two start points is the geometry check (±45°,
  wide because designators are magnetic and the measured bearing is true).

  The heading pass is still needed second, and not merely as a safety net: it is what rescues the
  NAME-SWAPPED airports, where the row labelled for one end sits at the other. AYCH's "03" row is
  at the 21 threshold carrying 21's heading, so the designator pass correctly refuses it (the
  a→b bearing is 185° from what "03" claims) while the heading pass still finds the true pair.

  Order measured over the whole fs2020 navdata (41.8 k airports, 47.9 k centerlines): swapping
  changes 10 airports and improves ALL TEN — mis-paired lines fall 662 → 642, LEMD goes from 2
  wrong lines to 4 right ones, EGXT from 4 bogus to 0. Nothing regresses. NOTE a plain
  before/after line COUNT reads those improvements as "losses" (EGXT 7 → 5): score by whether
  `Name2 == ReciprocalRunwayName(Name1)`, not by count.
- **A runway end can have SEVERAL start rows; take the one furthest back**
  (`TaxiGraph.PickFullLengthStart`), never whichever the DB returned first. The full-length
  departure point is by definition the furthest back. 14 airports in the fs2020 navdata carry
  duplicates and 13 runway ends were picking a worse row — EGLL 09R was lining up 342 m down the
  runway with a 67 m row sitting right there (now 59 m from the OSM pavement start), VRMM 18 was
  826 m in versus 28 m, and KBOS 22L/22R/04R/15R were each 200–307 m in.
- **`TaxiGraph.SnapStartToRunwayCenterline` pulls a laterally-bogus start row back onto the
  `runway_end` line, keeping its along-track position.** EGKK has three of four rows 99–122 m to
  the SIDE of their own runway; EGLL, EGCC, EGSS, EGGW, EHAM, LFPG, KJFK, KBOS and LEBL all land
  within 5 m, so this is a no-op on sound data. Projecting rather than rejecting keeps the reason
  the start table is used at all — EGKK 26L projects 406 m behind the landing threshold, exactly
  the full-length point on the starter extension, so **negative along-track is expected**.
  It repairs the LATERAL error only, and only inside a plausible along-track window (from half a
  runway behind the landing threshold to midfield); a row more than 250 m off the line, or outside
  that window, is returned UNCHANGED. Both refusals matter: some airports carry NAME-SWAPPED start
  rows — AYCH's "03" sits at the 21 threshold with 21's heading, URWW's "05" sits 2854 m away at
  the 23 end — and projecting those onto their named runway put both of an airport's rows at
  midfield on top of each other, failing the 200 m separation test and DESTROYING the centerline
  AYCH already had. Refusing leaves that pre-existing data problem exactly as it was.
  `Build`/`BuildAsync` take an optional
  runway list to do this; every production call site passes one, and `PopulateDestinations` snaps
  the same way for the route destination and the **lineup target** — left alone, EGKK 26L aimed
  that target ~109 m north of the pavement.

Pinned by `RunwayCenterlinePairingTests`. Verified against the live EGKK navdata + OSM geometry:
post-fix the centerline endpoints land within 11–37 m of the true runway ends, and every B/C
hold-short node names the runway an independent OSM-derived calculation agrees with (±2 m).

**Regression sweep (2026-08-07, whole fs2020 navdata — 41,804 airports / 97,546 start rows).**
Re-run this before touching any of the above:

- centerlines: **EGKK is the only airport that gains any** (0 → 2); **none lose any**
- snapping: 12,149 rows move at all, only **11** move more than 25 m, and those 11 are confined to
  six airports (EGKK ×3, NZSP ×2, VRMM ×2, LEMD ×2, FQMA, LFUD). The other ~12,140 are sub-25 m
  nudges onto a centerline the row was already essentially on
- the rows this deliberately refuses: 4 beyond the 250 m ceiling (MTDA, C29) and 16 outside the
  along-track window (the name-swapped airports) — all left byte-identical to today
- pre-existing and NOT touched by this pass: the heading pass cross-pairs parallel runways at a
  few GA fields (17OK 20L↔02L, OH45 10R↔28R, KARE 33L↔15L), because their designators read as
  reciprocal within 15° and the separation check passes. Running the designator pass FIRST would
  fix those, but it would change pairing at airports that work today, so it was left alone.

**Picker + lineup verification (EGKK, EGLL, EHAM, LEMD against OSM pavement geometry).**
28 runway ends:

- every lineup target lands **0.3–8.6 m** off the true OSM centerline
- holding-point names lost versus the old runway_end anchor: **zero**, at every runway
- EGKK 08R and 26L each gain 8 names (A1/A2/A3, M1/M3, the J and H/G holds); every other runway
  at all four airports returns an identical name list

**A start row past 40 % of the runway is rejected as a departure point** (`PickFullLengthStart`),
so the lineup target falls back to the pavement edge. LatinVFR's LEMD parks 32R/32L/18L/18R at
the runway MIDPOINT (47–48 %) with no taxiway within 220–660 m and, on the 32s, a heading of 0°
on a runway pointing 322° — selecting 32R as a taxi destination routed to a taxiway a third of
the way down and aimed the lineup mid-field. Post-fix those four line up 4–15 m from their
thresholds. The bar comes from the data, not taste: of 97,488 rows, 93.5 % sit in the first 10 %
of their runway and only 115 (0.12 %) lie past 40 %.

**Still outstanding at LEMD:** its centerlines now pair correctly but are HALF LENGTH (14L/32R is
1787 m of 3550 m), because the pairing consumes the raw start rows and 32R's is still the
mid-runway one. Where-Am-I will therefore not report "on runway" in the far half. Fixing it means
relocating a rejected row to its threshold inside `Build`, which is exactly the move that
destroyed AYCH's centerline once — re-measure before trying.

Re-run `Verify` + `score.py`/`diff2.py` in the scratchpad harness after touching the anchor — the
first attempt at this anchored on the lineup point alone, which passed EGKK and silently cost
EGLL and EHAM their full-length holds.

### Position tracking

`UpdatePosition(lat, lon, headingMag, magVariation, groundSpeedKts)` is called from MainForm's SimConnect position loop.

- Aircraft position projected onto current segment; **perpendicular cross-track distance** (equirectangular projection, clamped to segment endpoints) triggers re-routing if >50 m for >3 s with a 15 s cooldown. Using perpendicular distance rather than great-circle distance to either endpoint means the check correctly ignores along-track position — you only re-route when you're actually off the taxiway, not when you're far along a long segment.
- Segment advancement when aircraft enters `WAYPOINT_CAPTURE_RADIUS_M` (25 m) of the segment endpoint, **except** the last segment where arrival is driven by the arrival radius so the final-approach countdown can fire below 25 m.
- A hold-short is also latched when the aircraft passes BESIDE its node (`Navigation.HoldShortAbeam`, 2026-11-24, [HLD-24]): level with the node or up to 40 m past it along the hold segment, within 75 m to the side, heading within 60° of the segment's bearing. The capture above and the skipped-hold announcement (`HOLD_SHORT_ANNOUNCE_MAX_DIST_M`, 40 m) are circles round the node, while an aircraft counts as on its route up to 25 to 61 m either side (`PavementTolerance`) and is steered along a kept route from further out. Passed 35 m to the side at OMDB (K4, hold short of 12R) the hold latched nothing: one "Hold short runway 12R at K4. Stop.", no hold state, a silent Continue, the index pinned on the hold segment for good ([STR-5] keeps the pin-breaker off a hold segment) and the tone steering at the route beyond the line; following it back took the aircraft from the hold, 123 m from the runway centreline, to 48 m from it. The heading bound keeps an aircraft still rolling along the taxiway BEFORE a turn onto a short hold segment from being stopped early; the 75 m reach takes in a neighbouring connector, which for a runway hold is level with the same runway's holding position. Never on the final segment (the destination hold has its own captures). The offsets come from `HoldShortAbeam.TryMeasure` (via `TryMeasureHoldAbeam`), which refuses a hold segment shorter than 1 m and measures along the nearest segment before it instead, still to the hold node: projected onto a sub-metre segment an aircraft reads "level with the node, on the line" from anywhere, and `AdvanceToNearestSegment` parks the index on a hold segment it has just judged too far to call reached. The capture also runs on the first frames of a recalculated route, on purpose: a hold the new route crosses and the aircraft is level with is a stop worth making (the 25 m circle always did the same there), and one already behind the aircraft is never tagged (`RouteRunwayCrossings.IsPassed`); [HLD-10]'s "a recalculation never starts held" is about the start hold at the route's first node, which `PlaceHold` still refuses. VirtualPilot A/B (30 airports; 350 taxi, 717 departure and 90 wrong-turn scenarios, occurrence-keyed): no finding added or removed by it, since a pilot following the tone passes inside the 25 m circle; the live pass is its evidence, and `HoldShortAbeamTests` pins the numbers. A wider A/B on 2026-11-27 (100 airports, 26,571 scenarios, [virtual-pilot.md](virtual-pilot.md), ninth round) did find it at work: five flights that never arrived on main now do, their route doubling back on a hold or starting beside one (KCLE, KSLC, KSFO, VHHH twice), and a stop at KSFO moved off runway pavement.
- That capture is NOT made for a pilot who missed the turn onto the hold's connector and rolls on along the taxiway (`HoldShortAbeam.IsRollingOnBehindTheLine`, 2026-11-27, [HLD-25]). A connector leaving a parallel taxiway at 30 to 60° puts that taxiway inside every bound above: level with the node along the connector's own direction, 36 to 70 m from it, heading 29 to 60° off it. Flown in VirtualPilot's `missturn` mode, 61 of 1,502 missed turns were stopped there, on the wrong taxiway, with "Stop. Hold short of runway …", and Continue would have announced the crossing from it; main answers a missed turn with the off-route recalculation. Two things tell that pilot from one passing beside the line, and it takes both: the aircraft is more than 10 m farther from the hold's runway than the hold node is (`MetresBehindHoldLine`, against the runway the incursion guard already says the node guards), and the tone is at full pan (a steering error of 30° or more), so it is not being steered onto the route past the line either. With both, 0 of the 1,502 are stopped behind the line, the 7 stops made as near the runway as the node are kept, and so is every stop the capture adds to ordinary flights. Either test alone loses some of those: KCLE has the tone at full pan 45 m past the line, and VHHH (21 m behind, on a 180° turn the tone is leading) and KSFO (35 m behind) are off full pan. A hold that guards no runway the guard knows (a stop the route placed itself, a named holding point) is taken as before.
- The capture and the step list's own stops (Taxi UI Redesign, merging main on 2026-11-27; `HoldShortAbeamStepListTests`): every stop on the way that is a hold short is taken, whatever it holds short of, so a Hold short of taxiway or holding point step passed beside is stopped level with its line as a runway hold is, and [HLD-25] never holds it off, having no runway to judge it by. A stop the pilot was cleared across is no longer a hold short, so the capture never takes it and never says "Stop" there; its line is said where the cursor passes it (`PassClearedLine`). A stop still holding for another runway is taken. The end of a leg with no destination is the route's last segment, never taken: `ProgressiveLegEnd.Arrived` ends it ([STR-27]). A stop the Hold short key puts back beside its line is a hold short again and is then taken there, where before nothing latched it; the key never puts back a stop it judges past ([CLR-3]).
- **The hold is counted to the nose** (`Navigation/HoldLineNose`, [HLD-30](invariants/hold-abeam.md#hld-30)). Positions are the aircraft's datum; once the nosewheel's distance is known, a runway hold line or holding point is counted down from the nose and the hold comes when the nose is 8 m before it (up to 20 m, standing still), never later than the radii here give. Taxiway stops are set back already and stay as they are.
- Arrival radii:
  - Runway: 12 m (`ARRIVAL_RADIUS_M`, ≈40 ft) — tight enough that the hold-short countdown's 50 ft "Stop." fires before `HandleArrival` takes over; the earlier 30 m preempted it.
  - Gate / parking: 20 ft (~6 m) — prevents gate countdown (50/20/10 ft) from being preempted by the 25 m waypoint-capture logic.
  - Progressive Taxi leg (no destination): neither. `ProgressiveLegEnd.Arrived` ends it the way a hold short ends ([STR-27]): inside `CaptureRadiusM` (25 m), or at a standstill within 30 m or, for an ending at a hold, any time after the "Slow down" line once the aircraft has rolled since it (`HoldShortStoppedInZone.NoteRoll`); judged only while Taxiing. No leg ends, and none is told "Slow down" or "Stop", while the aircraft is on runway pavement, whatever its ending (`ProgressiveLegEnd.HeldOffByRunway`, shared by `Arrived`, `MaySpeak` and the past-the-node backstop; the frame's `onRunwayPavement` is `RouteRunwayCrossings.RunwayUnder` on the graph's runway shapes, no margin, asked once and only when `nearARunway`, never building a graph). A leg that ends across a runway or at the end of the taxiway also waits while the aircraft is within a runway's clear margin (`nearARunway`); a hold ending does not, as its own line can lie inside the margin. Its countdown is `CheckHoldShortCountdown`'s, judged only while Taxiing too (the frame that enters a mid-route hold after an overrun adds no leg-end line), worded by `ProgressiveLegEnd` ("Hold short taxiway L in 60 metres.", "Route ends in 30 metres. Stop."), measured along the route like a hold short's (`RouteAhead.NextCountdownStop`; until 2026-11-27 on the last segment only, so a leg whose last segment is 2 m long heard one "… Stop." line 27 m out), so the outer line and "Slow down" come at their leads and the capture usually ends the leg before "Stop."; the frame's runway tests are asked whenever the leg end is that next stop (`legEndInReach`), and the arrival reads only the leg end's own "Slow down" (`legEndSlowDownSaid`, by the latches' node). The parking countdown and "X ahead." are off. KCLE 2026-11-14 ("P, hold short of taxiway L") never ended with the gate radius; the replay is `KcleLegEndReplayTests`.

### Off-route suppression (turn-advance grace + width cap)

Raw "perpendicular cross-track >50 m for >3 s" alone caused a cascade during the first turn of a route at EGLL: the aircraft cut the corner, the old segment's perpendicular jumped, the manager recalculated, the new route disagreed with the ATC clearance, and the whole plan unravelled. Five guardrails now apply in `UpdatePosition` before off-route is declared:

1. **Post-turn grace period (`POST_TURN_OFFROUTE_GRACE_SEC = 4.0 s`).** Every time a segment is advanced (`AdvanceSegment` and `AdvanceToNearestSegment`) the manager stamps `_lastSegmentAdvanceTime`. Off-route detection is suppressed for 4 s after any advance, giving the aircraft time to settle onto the new segment's geometry before the cross-track check re-arms.
2. **Turn-imminent suppression.** If the aircraft is already within the speed-scaled "turn now" window of the current segment's endpoint, off-route is suppressed — the cross-track to the current segment will legitimately spike as the aircraft carves the corner.
3. **Width outlier cap (`PavementTolerance.WidthCapFeet = 300.0 ft`).** When the current segment's `PathWidth` looks corrupt (e.g. a stray 999 ft value from bad DB data on an apron taxilane), it is capped at 300 ft before being used to derive the off-route tolerance. Prevents a single bad row from effectively disabling the off-route check for that leg.
4. **Route-joined latch (`_hasJoinedRoute`).** Off-route detection is suppressed entirely until the aircraft has reached the route line at least once (`perp <= perpTolerance` on any frame). The post-pushback taxi from the gate ONTO the first taxiway is legitimately off the route's first segment — the route starts on the taxiway, often 100 m+ from the gate — so without this the slow taxi-out (gs ≥ 2 kt but not yet on the route) reads as off-route and recalcs fire, silently trimming the entered clearance before the pilot has joined it. PHNL 2026-06-13: 4–5 recalcs at 3–6 kt while still on segment 0 cut `Z A L N Z D` down to `Z D`. The `gs ≥ 2 kt` gate alone didn't help (pushback exceeds it). Latch resets on `LoadRoute` / `StopGuidance`; once joined, normal off-route detection applies for the rest of the taxi.
5. **Turning the way the tone points (`TurnTowardRoute.IsUnderWay`, [RTE-50](invariants/taxi-position.md#rte-50)).** With the tone 30° or more to one side and the nose moving at least 2° a second to that same side, the aircraft is following the guidance and is not off route, however far the turning circle carries it. The check resumes when the tone is nearly centred, when the nose stops or turns the other way, or after 270° of one turn (a point inside the aircraft's own turning circle keeps the tone on one side for ever), and still needs its 3 s from there.

**Rolling backwards** (`Services/BackwardsMovement.cs`, [RTE-45](invariants/taxi-position.md#rte-45)): while the aircraft's track shows it moving tail-first, the steering tone, the turn calls and the speed warnings are quiet and off-route is not judged. Off-route is not judged again until the aircraft has rolled 20 m ahead (`IsPushed`: a tug swings the nose round halfway); the tone and the turn calls wait that long only while GSX still pushes. The route's hold shorts are counted down and stopped at as ever, and the runway guard warns of a line the aircraft moves towards, not one the nose points at. "Moving backwards." is said once, unless GSX is doing the pushback and speaking it.

### Recalculation hardening (remaining sequence + diversion guard)

When a recalc does fire, two additional safeguards keep the new route honest to the original ATC clearance:

1. **Position-aware sequence trimming (`FindRemainingSequenceByPosition`).** The ATC taxiway sequence is stored in `_originalTaxiwaySequence`. On recalc the manager walks the sequence from **last to first**, asking the graph "is there a node on this taxiway within 50 m of the aircraft?" The first hit is the latest taxiway the aircraft is physically on; everything before it is dropped before passing to `FindConstrainedPath`. Driving the trim from aircraft position (rather than from the recorded `_currentSegmentIndex`) handles the case where a previous recalc reset the segment index to 0 even though the aircraft is far along the route — observed at LEPA where a recalc near the H2 hold-short produced a route that physically started back at LE, sending the aircraft on a big loop. Aircraft drifted entirely off the cleared route → no sequence-taxiway hit → caller falls back to `FindNearestNodeInDirection` + shortest path.
2. **Diversion guard.** After any recalc — no longer only when the router fell back to unconstrained shortest path (`ConstrainedFallbackReason` non-empty), which let a successful-but-bad constrained route through (KDEN gate A 60 via M4: a 2,960 m loop for ~200 m remaining) — the manager **rejects the recalc** when EITHER of two independent indicators fires ([RTE-18]): a **length blow-up** (the new total distance exceeds `2 × oldRemaining + 500 m`, `RECALC_LENGTH_BLOWUP_RATIO` / `RECALC_LENGTH_BLOWUP_PAD_M`) or a **backwards first segment** (its bearing more than `RECALC_BACKWARDS_DELTA_DEG` = 120° from the straight-line bearing to the destination, the dead-end-backtrack signature). It announces: `"Off route. Could not follow clearance. <reason>. Continuing on original route."`, where `<reason>` is the router's `ConstrainedFallbackReason` when it set one, else "Recalculated route too long" or "Recalculated route heads backwards" (capitalised, as the sentence before it ends). This prevents a bad recalc from sending the aircraft across the field just because a single intersection node has no bridging edge on the expected taxiway.

### Last cleared taxiway left at the stand's own lead-in

One name can cover two parallel apron lanes (OEJN's KA, online names). `FindNearestNodeOnTaxiwayToTarget` then picks the node on the lane nearer the stand, and the route to B13 passed B13's lead-in, crossed to the other lane over B12L and came back (flown 2026-12-24). `LeaveBeforeTheParallelLane` cuts the last taxiway's leg before such a change of lanes where the stand is within 300 m, that is much shorter, and it is neither more on taxiways not cleared nor over more runways; a junction piece named for the crossing taxiway is no change of lanes. Limits and the sweep (one of 224,329 clearances changed): [RTE-48]. Pinned by `TaxiRouterParallelLaneTests`.

### Last cleared taxiway honored as the hold-short terminus

When the LAST taxiway in the clearance branches *off* the runway rather than onto it — i.e. a prior taxiway already reaches the runway and the last one is a hold-short connector beside it — `FindConstrainedPath` used to drop it. The node-picker scores by graph distance to the destination, and for such a connector every node's shortest path to the runway goes *back* through its entry junction, so the picker returns the entry node, the step no-ops, and the final unconstrained leg routes onto the runway via the prior taxiway with **no hold short**. Live case: EIDW clearance `F2 F3 F-OUTER N N2` to 28R — taxiway **N** runs to the 28R threshold (4 m) while **N2** is a ~450 m connector, so N2 was silently dropped and the aircraft was guided straight down N onto the runway. Fix: when the last taxiway's target equals the node we entered it on, force traversal along it and end the route there (skipping the bypass leg). The traversal target is the taxiway node nearest the destination position, or — if THAT is still the entry — the node farthest *along* the taxiway from the entry. The second case is **LFPG `…R, R1` → 26R**: the 26R destination node sits closer to the R/R1 junction than to R1's far end, so nearest-to-position also degenerated to the entry, R1 was dropped, the unconstrained final leg deviated off R1, and the aircraft (correctly on R1) read as off-route → a recalc fired. The fix applies to both the multi-taxiway last step and the single-taxiway path (a recalc trimmed to one taxiway is itself the last). It only triggers when the step would otherwise no-op — a last taxiway that genuinely leads to the runway picks its far end, so ordinary routes are unchanged.

**A last taxiway that leads over ANOTHER runway is driven, and the route goes on (OMDB, 2026-11-23).** The terminus above is only right where the clearance really ends: at the destination runway, or on a taxiway with no way on. At OMDB the south apron reaches Runway 30R over runway 12R/30L, and the links K4 and K7 cross it. A crossing further east is the shorter way to 30R, so from the destination every node of K7 is reached back through its junction with K, and the rule read K7 as a branch: "K, K7" to 30R ended the route at K7's 12R/30L hold. Guidance then spoke that hold as "Hold short of Runway 30R", and Continue began a lineup on 12R/30L ("Entering Runway 30R"); a pilot's logs and a replay on a second navdata build agree. A lone "K4" from a stand was not driven at all ("K4 is not on the way from here"), because the router joined and left it at the same junction. Now `OnwardLegOverAnotherRunway` looks for the way on from the taxiway's far end: the shortest path that does not come back along the taxiway's own leg, taken only when it is all new ground (it uses no node the route has already used). If that way meets another runway's pavement (sampled along each edge, since a navdata crossing is often one edge with no node on the runway) before the destination's own, and within 400 m of the far end (`OTHER_RUNWAY_MAX_WALK_M`, the same measured figure as `RUNWAY_REACH_MAX_WALK_M`), it is appended and the route reaches the destination: K, K7, hold short of 12R, then M10B, M and the entry onto 30R, which the summary says as "via K, K7, then M10B, M, M13". The single-taxiway step does the same when the entry it joins the taxiway by is the node it would leave by. Everything else keeps the terminus: no way on but back (EIDW N2), a way on that meets no other runway or only reaches one the long way round (PHNL 04L, still warned by `RunwayReachGate`), a far end on the destination runway, a gate destination, and a taxiway reached OVER the other runway whose far end is back at that runway (EGKK "…J, G" to 08R: without the new-ground test a before/after VirtualPilot run on the 100 busiest airports sent that route over 08L twice more; closing the whole route so far to the search, instead of refusing a way on that reuses it, forced a way round at RKTP, 4.2 km to 7.5 km). Four further cases: a way on that meets one other runway twice is refused (a stub to another runway's hold, with the destination on the near side, would otherwise go over that runway and back at the next link, all on new ground and within the 400 m bound); a last taxiway that keeps its own name over the other runway is routed on too, because the crossing is then inside the cleared leg and its far end is already across (accepted when the leg crossed within 400 m of that far end); a destination node on two runways' pavement counts both as the destination's own; and a lone cleared taxiway the aircraft is already on, past its junction, is judged from the junction and driven from the aircraft, with its far end picked the same way in every branch (`FarEndOfLastTaxiway`). Each refusal writes its reason to `taxi_router.log` as the taxiway and the case it was judged in, then "no way on over another runway," and the reason (for example "Last taxiway 'K7': no way on over another runway, the way on meets the destination's own runway first"). Pinned by `TaxiRouterCrossingClearanceTests`.

**A last taxiway joined SHORT of the node it would be left by, with an entry of its own (OTHH, 2026-12-26, live).** "W1, J, L" to 34L left L at the K junction, 24 m before L's hold, for a 3.1 km way over the departure runway itself, because the lineup point lies on an entrance of the far side L's line does not meet. The taxiway is now driven on to its own hold when the way on crosses the destination runway and the taxiway meets that runway itself at its start, also when it is the only taxiway left in the clearance, and never over a runway entry the pilot picked ([RTE-47], `OwnEntryPastTheJunction`). The same clearance also joined J by the curve away from L and turned back 160 degrees: junctions are now scored by the clearance still to come ([RTE-46], `FindJunctionByTheClearance`).

**The same for a lone taxiway joined SHORT of the node it would be left by (OMDB, 2026-11-24, live).** Which nodes carry a taxiway's name depends on the names loaded: with navdata's own, K4 has 9 nodes and starts at K; with the online names it has 15 and runs on south to the apron taxiway Z. The route then joins K4 at Z and drives it up to K, K is still K4's node nearest the destination by taxi distance, and because the entry is no longer the node the route leaves by, the step above did not apply: "via K4, then K, K9 ... crossing runway 12R at K9", for a clearance that had crossed at K4 an hour earlier. Now, when the way on from that node crosses a runway that the taxiway itself leads over (`LeadsOverARunwayTheWayOnCrosses`: any runway but the destination's own met by the taxiway going on, up to 400 m past its far end, and also met by the plain way on), the taxiway is driven on and `OnwardLegOverAnotherRunway` judges the way on from its far end as before. The shared runway is the gate: without it a taxiway whose far end happens to lie over some other runway would take the pilot across it for nothing whenever a way round existed. A probe on the app's own code (the fs2024 database with the online data fetched live) gave, for "K4", "K, K4", "K7" and "K, K7" from Gate F 20 to Runway 30R, the cleared taxiway's own crossing under both sets of names.

**Review of 2026-11-25: three more limits, one more case.** (1) The first other runway must be CROSSED. `RunwaysMet` merges one continuous stretch of pavement into a single meeting, so a way on that goes onto another runway at a node on it and leaves on the same side (two stubs meeting on the runway, a pair of holding-bay links at a threshold) was one meeting inside the 400 m bound and was taken: "K, K4" onto the next runway and back off by K5. `OnwardLegOverAnotherRunway` now classifies the last leg and the way on with `RunwayRouteClassifier.ClassifyAll`, which tells an entry from a crossing and merges the duplicated centrelines of an airport with two scenery layers (KBOS), and refuses when any runway that is not the destination's is entered and not crossed, or the destination's own is met before its end. (2) A length limit at all three call sites (`OnwardLegKeepsTheRouteShort`): the route the way on makes may be at most `REPEAT_HONOUR_MAX_RATIO` (1.25) times the plain route plus `REPEAT_HONOUR_MAX_PAD_M` (100 m), the limit a repeated taxiway is honoured within. The plain route is the route as it stands plus the shortest way on (`PlainWayOn`), from the junction for a last taxiway of several. Without it a lone taxiway running on past its best exit to a link over the same runway was driven there however far (6.2 km for 2.8 on the review's field), and a lone taxiway the aircraft was already on was driven AWAY from its exit to a link at its other end (4.7 km for 2.8). The router is not told which way the aircraft faces, and an aircraft heading for the exit is as much "past the junction" as one heading for the runway, so length is what tells the two apart. The same check refuses a route that makes a runway entry the plain one does not, and a leg to the far end that passes a node twice is never driven on (`PassesANodeTwice`: gap chaining can bridge a taxiway's gap through nodes it comes back to). (3) A destination node on a runway's centreline up to 100 m past its recorded end (`DESTINATION_BEYOND_END_M`, the entry stub of [STR-20]) is on no pavement; its runway is still the destination's, found as `RunwaysOnEntryStub` finds it, where before the way on was refused for want of a destination runway. (4) The case: a lone taxiway joined BEYOND the node the way on leaves it by. From the west apron at OMDB, on navdata's own names, the route comes along K and takes K4's western fillet, which meets K4's line past the K junction; the step drove K4 back down to that junction, the leg from there to the far end then ran over ground just driven, and K4 was left for K and K9 without a line in the log (VirtualPilot replay on main plus this change only, 2026-11-25; from Gate F 20 the route joins at the junction and was right). The route is now cut where it first touches that leg and goes on up it. Every refusal in the two single-taxiway branches now writes a line, and every line names the taxiway and the case it was judged in. A lone-clearance sweep (every named taxiway as a single cleared taxiway, three stands, every runway end, 95 of the 100 busiest fs2024 airports, 106,297 routes) measured the result against main: 1,684 routes differ at 60 airports, all reach the destination, none past the limit, none with a repeated node or a runway entry that main's route does not have. The counts, and what the first version of this change did, are in [RTE-17]'s full text.

**Review of 2026-11-26: three more.** (1) The runway a last taxiway leads over must be one the path crosses, or stands on at a node and then leaves (a leg that starts on it, as at EBBR "B8, B9" and EDDF "L3"), for the leg's own crossing and for the first runway the way on meets alike: the pavement walk also counts a corner of a runway cut by one edge whose ends are both clear on one side, and a path that changes side only past the runway's end, and neither of those goes over the runway. (2) The far end's nearest-to-the-destination pick skips the end of a fillet beside the junction, a node within 150 m where the taxiway's name ends on another taxiway the junction is on: a lone "R1" routed from the R/R1 junction ended 56 m along R1 at such a node, the LFPG failure above. A node the taxiway runs on through is no fillet (LFPG "B", KORD "A"), and when skipping would send the route more than 1 km to the far side of a long taxiway (OMDB "M" from M4: 4.6 km) the fillet pick stands. On the 100 busiest fs2024 airports this drives the cleared taxiway in 987 routes that ended on a fillet, and the counts are in [RTE-17]'s full text. (3) The destination's runways are one answer (`DestinationRunways`) for both the onward leg and the shared-runway gate, so a destination just past its runway's recorded end no longer lets its own runway pass as the one a lone taxiway leads over; the 100 m figure is `RunwayReachGate.StubBeyondEndMeters`, read by `ENTRY_STUB_BEYOND_END_M` too. Each is pinned by a test that fails with that change alone undone; so are the entry count and `PassesANodeTwice`, which had none.

**Second review of 2026-11-26: five more, and one withdrawn.** (1) The shared-runway gate for a lone taxiway joined short of its junction now asks what the onward leg asks: the taxiway going on and the plain way on must both go over the shared runway (`GoesOver`), where it matched on touched pavement and a way on that only cut a corner of a runway counted. (2) The 1 km bound on the fillet skip applies to whatever the skip leaves, also a node other than the junction. (3) A lone cleared taxiway routed from a node that is already on the destination runway is no longer driven away from that runway to its far end: the branch-off rule does not fire there, as for a last taxiway of several ([RTE-33]). At KLAS, "D" to 01R loaded on 01R at D was a 3.3 km route away across 08L; it is now the 2 m to the lineup point. The route then goes to the lineup point by the shortest way and does not drive the cleared taxiway. (4) The destination's runways are matched by name, as the classifier merges two centerlines of one runway. (5) The destination-past-the-end rule of the gate and the length limit at the last-taxiway call site each have a test now. At that call site a refusal for length keeps the taxiway the end of the route: a last cleared taxiway is never dropped, so the pilot gets neither route the check compared, the load warning says the route stops short, and the router log says the taxiway stays the end of the route. The hold there is still spoken under the destination runway's name; that is guidance's own, listed by VirtualPilot as `HOLD_NAMED_OTHER_RUNWAY`, and not changed here. Withdrawn after measuring: telling a fillet from a short link that leaves a taxiway and rejoins it within 150 m by the shape of the taxiway's name. Such a link is still driven short of its end. A clearance sweep over the 100 busiest fs2024 airports (299,989 routes) changed 782 routes, all of them (3); the counts, the VirtualPilot runs and the rejected measurement are in [RTE-17]'s full text.

**The way on leaves the taxiway where the straight link starts (2026-11-26).** A taxiway's name runs on round the curves it meets a runway by, so the far end of a last cleared taxiway is often the tip of the curve that points at the destination, on the pavement. Going on from there, the route followed the curve onto the centerline, turned back and left by the curve of the taxiway opposite. At Dubai on navdata's own names, "K, K7" to 30R covered 430 m from K7's end to M10B with a turn of 175 degrees on runway 12R/30L, where the link straight over is 117 m, and guidance said "Curving right. Crossing runway 12R at K7" and then "Left now. Slow for turn" on the runway. (With the online names, which carry K7 over the runway, the route was straight.) When the way on from the far end drives more than 100 m along the runway it leads over, or turns back on it, the router now tries each node of the taxiway up to 150 m short of the far end, the node the taxiway was entered by included, and goes on from the one that makes the shortest route without that, provided the way on reaches the runway over no other taxiway. 268 of the sweep's 299,989 routes change, 252 of them shorter. Where the navdata has no link straight over (two high-speed exits facing each other), the way on is taken as before and the router log says that it wanders: 1,123 routes of the sweep. Refusing those was measured and not done, because the route then ends on that runway's pavement; the counts and the replays are in [RTE-17]'s full text.

3. **The recalc callout names the new sequence.** When a recalc is accepted, it announces `"Route changed. Now via <taxiway list>. <dist> to <dest>."` (distinct named taxiways of the new route, in order) rather than a generic "Recalculating." A recalc can trim/replace the entered clearance (see the route-joined latch above, and the position-aware trim), and the old generic callout never told the pilot their taxiways had changed — at PHNL the clearance was silently cut from `Z A L N Z D` to `Z D` with no audible indication.
4. **No-op recalc suppression.** Before swapping in the recalculated route, the accept block compares the recalc's distinct taxiway sequence to the CURRENT remaining sequence; if they're identical it returns early — no route swap, no "Route changed" callout, no countdown-latch reset, no steering-tone re-slew. A sharp turn ONTO a cleared taxiway (cutting the corner) laterally offsets the aircraft from the route's next segment long enough to trip the off-route detector, which then re-plans the IDENTICAL tail. Reported live at LFPG as a spurious *"Route changed … super sharp right"* while turning onto N (route unchanged: `N B BD1 D1`). The recalc cooldown is stamped before the accept block, so the no-op path cannot re-fire every frame; a genuine reroute has a different sequence and proceeds.

### Taxiway holds: where the stop goes

A hold short of a TAXIWAY, from a Hold short of taxiway step that is a stop on the way (`ApplyUserTaxiwayHoldShorts`) or one that ends a leg with no destination (`ApplyLegEndSetback`), stops before the junction, set back so the whole aircraft stays off the taxiway ([TWH-1]). Both go through `TaxiGuidanceManager.PlaceTaxiwayHoldStop`, which asks the pure `TaxiwayHoldPlacement.Choose`. The setback is `SetbackMetres(wingspan)`: 15 m plus 0.55 of the wingspan, clamped to 25 to 60 m (34.8 m for a 36 m wingspan; the form sets `AircraftWingspanMetres` before each Calculate). The stop is, in this order: an existing node at least the setback and at most 40 m beyond it before the junction; else, on a pilot's Calculate only, a node inserted exactly the setback back on the segment's own edge (`TaxiGraph.InsertHoldingPointNodeOnEdge`, [RTE-30]); else, only without inserting (a recalculation, or a setback point on an off-chart or uncharted leg, which is never split), an existing node up to 150 m back; else the junction. A setback point within 10 m of the route start, or an insert that fails (no edge within reach, or the new node split another edge), goes to the junction. A Turn pick on the Via step before it (a Left onto or Right onto step) does not hold the stop on the picked taxiway ([TWH-2]; owner, 2026-11-25: "Stop before the turn"): `PlaceTaxiwayHoldStop` places with `Choose` and no floor, so a taxiway less than the setback past the turn is held short of before it, on the taxiway before, as with no pick. A stop that ends a leg (`endsLeg`) goes through `TaxiwayHoldPlacement.PlaceLegEnd` with every pick on the route: one that would lie on, or at the far end of, a pick's link (an off-chart leg or a connector, `IsOnALink`) moves back to that turn's departure node when `Choose` would take that node, else to the next such node before it; with none usable (a first-row turn from the route's own start, or a runway margin before the turn) `Choose`'s stop stands, on the link, and the pick is kept, so its notes are said. Only where `Choose` itself finds no stop is there none. An end moved to a turn's start is kept by every recalculation of the leg (`_legEndAtTurnStart`: routed to that node over the rows leading to it, `RowsLeadingToTurnStart`, never set back again). A mid-route stop is plain `Choose`, the turn being made after Continue. A candidate is usable only when the route from 25 m before it (`ProgressiveLegEnd.CaptureRadiusM`, the capture radius of a mid-route hold and of a leg end alike, equal to `WAYPOINT_CAPTURE_RADIUS_M`) to the junction is clear of every runway's clear margin, sampled at most 5 m apart (`SampleStepM`; near the route start only the part of that stretch the route has is judged). A refused candidate moves forward to the first usable node, else the junction; a junction inside a margin, or whose own 25 m approach is not clear, gets no stop: a stop on the way adds "Note: no place to hold short of taxiway B clear of the runway; no stop will be called there." and is judged at the first meeting after its Via step only (from the route's start when it follows none, or when the route does not meet it after that), and a leg end keeps the junction, where it never ends on runway pavement. A stop the route never meets is said as "Note: requested hold-short(s) not on route — taxiway B (the route does not meet it)." The constants are assumptions, not measured in the sim (before this branch `main` stopped at the junction itself, with no setback); the owner accepted them as they are on 2026-11-30, to be tuned if a flight shows them off ([TWH-1]'s full text). VirtualPilot's `legends` mode measured where the aircraft stops ([virtual-pilot.md](virtual-pilot.md), "Leg ends and taxiway holds"). `LoadRoute`'s `userHoldShortIndices` (`ApplyUserHoldShorts`, an "end of taxiway" stop), set by each row's "Hold short" tick box until the step list and passed by no caller after it, was removed on 2026-11-29 (HLD-2 retired).

**The Progressive leg end.** The form (`CalculateLegWithNoDestination`) takes the junction as the nearest to the start node `LoadRoute` itself picks, by graph distance, a junction the aircraft would have to turn round for ranked last (`ClearanceLegEnd.NearestAhead`), among `TaxiGraph.FindTaxiwayIntersectionNodes` (with no Via step, `ClearanceLegEnd.NodesOnTaxiway`), which leave out nodes inside a runway's clear margin (`ApplyLegEndSetback` then enforces the first meeting along the route); a Cross taxiway step after the last Via step keeps only the meetings beyond it (`ClearanceRouteChecks.BeyondTheCrossing`, and `LoadRoute`'s `legEndCrossedTaxiways` for the meet scan). A leg that ends at its last Via step ends at that taxiway's end along its own edges, the way the aircraft travels on it (`ClearanceLegEnd.EntryOntoTaxiway`, `EndOfTaxiway`). When the only junction or end lies inside a margin, it refuses with the reason (`ProgressiveLegEnd.NoHoldShortClearOfARunway`: "There is no place to hold short of taxiway D on C clear of a runway."; `NoEndClearOfARunway`: "Taxiway C has no end clear of a runway.") instead of "Could not find … Check your entry." In `LoadRoute`, `ApplyLegEndSetback` then cuts the route to the first meeting with the taxiway along the route from the last Via step's taxiway, clear of every runway (a Turn pick on an earlier Via step can have moved it), and sets the stop back. A meeting inside a runway's clear margin is skipped, not refused: the route then crosses the taxiway before the leg holds short of a later meeting (a stop on the way, above, gives up at its first meeting instead). When the skipped meeting is the FIRST along the last Via step's run, Calculate says so, warnings first (owner, 2026-11-25: "Warn at Calculate"): `ApplyLegEndSetback` judges the route as cut, before the stop is set back, with `ClearanceRouteChecks.RunwayBesideFirstMeeting` (the first segment from the run start whose end node touches the taxiway, short of the leg end; nothing when that meeting is clear, a Cross taxiway step having passed over it, or when the route drives onto the taxiway), names the runway by its end nearer the meeting (`RouteRunwayCrossings.RunwayNameWithinClearMargin`, `RunwayShape.NameAt` as the crossing classifier does) and returns `ClearanceRouteChecks.MetFirstBesideARunway`: "Taxiway B meets taxiway A first beside runway 27; you will cross B there and hold short of it further on." `LoadRoute` puts it in the summary box and in `LastRouteStartWarning`, which the form speaks first in its one utterance ([HLD-17]); it is a local, never stored, so a refused load has nothing to put back ([RTE-29]), and a recalculation discards it. A leg with no Via step (the hold short said alone) has no last taxiway and no meet scan, and says nothing. `_destinationNodeId` stays the junction, so a recalculation that routes afresh reaches it and is cut back again, without inserting; one that keeps a Turn pick's tail is left alone ([TWH-2]). How the leg ends and is counted down: "Position tracking" above.

### Turn picks and the off-chart leg

The planner's Left onto and Right onto steps let the pilot say which way to turn onto a taxiway ("taxi via F, H, left on C": Via F, Via H, Left onto C). A Left onto or Right onto step is the pick for its Via step, keyed by its index among the Via steps, never its place in the step list (`ClearancePlan.TurnPicks`, [TURN-8]: "Via H, Cross runway 04R, Left onto C" gives {1: Left}); the form hands the dictionary to `LoadRoute` as `userTurnPicks` unchanged (`PlanTurnPicks`), and `LoadRoute` takes a private copy for that call only (applied once, never again, [TURN-3]; re-keyed by `ClearanceRows.Without` when a runway used as a taxi leg, or a first cleared taxiway the route never drives ([RTE-39]), is left out); the picks applied live on as `TaxiRoute.TurnPicks`, never as a manager field. Until the step list of 2026-11 the picks came from a Turn list on each taxiway row (PR #355), and a Turn value left from an earlier route could turn the next one; a step goes when the list is emptied after its leg ([RTE-40]). The step list adds no check, warning or tie-breaker of its own for a turn word.

**Applied after the default route.** `FindConstrainedPathCore` is untouched and builds the route as always. `TurnPickApplier.Apply` then walks the picks in ascending order of their Via steps (rows of the taxiway sequence, the code's word), each on the route the earlier ones produced ([TURN-1]). `TaxiRouter.BlockedNodes` is empty unless a pick was applied or made, so a clearance with no Left onto or Right onto step routes exactly as before. A block does not stop a navdata gap on its taxiway from being chained; only a hop that would step over the block is refused ([TURN-5]: the real KBOS taxiway C has 400 m with no name 900 m past the junction). One pick that throws is refused alone as "no turn found"; the route still loads.

**The four steps of `ApplyOne`**, for the join found by `LocateJoin` (the end of the previous taxiway, reached by walking back over unnamed connector segments, at most 200 m, never over an apron crossing or an earlier off-chart leg). The incoming heading is the bearing of the segment arriving at the join, or the aircraft's true heading at load when none arrives. On the first Via step the walk back over unnamed segments (up to 200 m) usually reaches the route's first node, since a stand's own lead-in is unnamed and short, so the reference is the aircraft's heading when Calculate is pressed; only a lead-in along another named taxiway, or more than 200 m of unnamed lines, gives the arrival bearing. At a nose-in stand before pushback that heading points at the terminal, so a first-step Left onto or Right onto comes out reversed; the guide tells the pilot to calculate after pushback, or to enter the first taxiway as Via. A first Via step with nothing arriving works from the node nearest the aircraft, except off the destination's network (`TurnPickContext.KeepRouteStart`), where it works from the route's own start: that is the node `RouteReachability.CheckFirstLeg` checked the unmapped first leg from ([RTE-26]), and moving the start would skip that check. A start picked on the aircraft's runway ([RTE-37]) is kept the same way, since the node nearest the aircraft there can be a parallel taxiway across the infield:

1. Already so. `TurnShape.IsCleanTurn` tests whether the route already makes the picked turn: it ends at least 20 degrees to the picked side, never swings more than 25 degrees the other way, no single heading change over 120 degrees, walked to 80 m past the join along the Via step's own taxiway and no further than where the route leaves it (`LegsThroughRow`): a turn onto the next taxiway is the next Via step's. If so, nothing changes and nothing is said.
2. A charted link. Options within 150 m of the departure node along the network (`ChartedSearchMeters`) are tried, each judged by the same clean-turn test.
3. An off-chart leg. `OffChartLeg.Find` proposes straight legs from the departure node to nodes of the named taxiway, and `OffChartLeg.Judge` accepts or refuses each ([TURN-2]): 5 to 150 m long; leaves at most 25 degrees to the other side of the incoming heading and at most 100 degrees to the picked side; turns 20 to 120 degrees to the picked side onto the taxiway; the two turns together under 170 degrees; mapped pavement at both ends and every 5 m; no runway the leg does not start on. Of the legs that pass, the one most nearly straight ahead wins, the shorter within 5 degrees.
4. The rest, routed again from the junction with the junction nodes blocked (`BlockedNodes`), so the route cannot come back through it. For this one search three more things are closed ([TURN-6]): the nodes the route has already been through, the charted route's nodes up to its own join, and the taxiway's other arm (`OtherArm`: its nodes on from the join the way the pick did not turn; the destination itself stays open). A later pick's search has the earlier picks' other arms closed too. None of this goes into a pick's `BlockedNodeIds`, so a recalculation still keeps only the junction closed. The stitched route must then itself make the turn (`BuiltRouteMakesTheTurn`: a clean turn along the Via step's taxiway, and no heading change over 120 degrees within 80 m of the join, whatever the next edge is named), use no node twice (`VisitsANodeTwice`) and not pass within 30 m of its junction again (`ComesBackPastTheJunction`) ([TURN-4]), and it may not add a stretch along a runway (`LongestRunAlongARunwayMeters`: over 100 m on one runway and 50 m more than the charted route has, [TURN-7]). The whole route may be at most `RECALC_LENGTH_BLOWUP_RATIO` (2.0) times the charted route plus `RECALC_LENGTH_BLOWUP_PAD_M` (500 m).

**Why step 4 has those gates.** With only the junction closed, the router honors a turn the destination does not lie on by turning the picked way and working back to the charted side: its first step tries ten entries onto the Via step's taxiway, each reached by a free search. VirtualPilot's `turnpicks` mode (docs/virtual-pilot.md, sixth round) flew that as a 153 degree reversal 55 m after the turn (LTFM), a loop back through a node the route had passed (WMKK), a trip back up the stand's own lead-in (ZJHK), 116 m out along a taxiway and back over the same nodes (ZBAD), a lap that came back onto the same taxiway's other arm across a runway and then repeated after a recalculation (KCLE), and 370 m along a runway with no hold (OMDB). About 1,500 of the 2,515 picks that sweep first honored were such routes. The first design let a pick take "the long way round" back onto the taxiway's other arm; the owner's ruling of 2026-11-15 ended that. What remains of the long way round is a destination that stands on the other arm and is reached from another taxiway.

**Refusals** (`TurnPickOutcome`): `NoTurnFound` (also for a route with an uncharted apron crossing), `MissesHoldingPoint` (a turn exists, but every way through it drops the pinned named holding point: "does not pass holding point A2"), `DoesNotLead` (the remainder cannot reach the destination, or only by doubling back, going back over where the route has been, coming back onto the taxiway's other arm or running along a runway), `LongDetour` (the length bound). `TurnPickMessages` holds the sentences; the charted route is kept and the note is in the summary and the start utterance. `ComposeLoadNote` gives the same text for both, so a charted pick that changed the route ("as picked") and an off-chart leg are also in both: the summary alone is cut by `StartGuidance`'s first callout. `TaxiGuidanceManager.Announcements.cs` speaks the entering-leg sentence on reaching a leg of `UNCHARTED_ANNOUNCE_MIN_M` (40 m) or more; a leg that is segment 0 is held through the start grace window (`StartWarningChatterGate`, measured to the leg's end less `WAYPOINT_CAPTURE_RADIUS_M`) so it cannot cut off the start utterance ([RTE-27]), and spoken at once when holding would lose it. Distances go through `FormatDistance`, so the 96.4 m KBOS leg is spoken "95 metres" or "300 feet".

**Holds** run on the finished route, unchanged. When the route is loaded from inside a runway's hold line and the leg joins the taxiway there, the crossing has no stop of its own and the existing no-hold-short-point warning (`DescribeUnheldRunways`) speaks.

**Progressive Taxi.** With a turn on the last Via step, a leg that ends at the end of that taxiway or at a hold short of a taxiway follows the picked direction (the end of the taxiway that way, the first meeting with the target that way). A leg that ends at a hold short of a runway, across a runway or at a named holding point keeps its end point; if the picked turn leads away from it, the `DoesNotLead` note. If the route already makes the turn, the end point is not re-resolved. `ResolveProgressiveEnd` counts only nodes clear of every runway's clear margin (its walk still passes through the others): a leg never ends on or beside a runway, picked turn or not. A "hold short of taxiway" end is then set back by `ApplyLegEndSetback`, after the picks ([TWH-2]): never on an off-chart leg, before the picked turn when the target lies less than the setback past it (as with no pick), never on or at the far end of any pick's link when a node before that turn is usable, which ends the leg at the turn's departure node and is kept by a recalculation (`PlaceLegEnd`; with none usable the ordinary stop and the pick stay), and a split moves every later pick's segment indices up by one (`ShiftPicksAfterSplit`), with the deferred runway picks' too. A leg that so ends before its picked turn starts drops the pick from the route, and the Turn pick note is composed from the picks still on the route (`route.TurnPicks`), so no "as picked" or off-chart note is said for a turn the pilot never makes; a mid-route stop before the turn keeps its pick, made after Continue. A recalculation that keeps a pick's loaded tail ([TURN-3]) is not cut again.

**Recalculation** never judges a pick again from the aircraft ([TURN-3]). `TurnPickCarryOver.PhaseOf` gives Ahead, InTurn or Made. Ahead: `TryRecalculateRoute` rebuilds only the part up to the turn and keeps the turn and the rest as loaded (`TurnPickCarryOver.TailFrom`). InTurn: the pick is missed, and "Route changed" adds "The {side} turn onto taxiway {taxiway} was missed." A pick not yet Made while the aircraft is already on its taxiway, within the off-route tolerance of its first 80 m and heading within 45 degrees of it (`TurnPickCarryOver.MadeByCut`), was made by a corner cut: neither missed nor ahead, nothing said, its junction kept like a Made one. Made: its junction stays in `_turnBlockedNodes` for every later recalculation (`BlocksToKeep`, which removes nothing; a turn at the route's very first node is committed only once the index has left segment 0). A kept-tail route that would use a node twice (its rebuilt prefix running through the tail) is not kept ([TURN-4]). A recalculation that starts at a blocked node exempts it on its own router only, and the "no route with the blocks" retry is for that recalculation only; neither changes the committed set. A recalculated route that does not keep a pick that was still ahead says "could not be kept" for each. With a pick missed or not kept the route being replaced is one the pilot has left at the turn, so the no-op guard never discards that recalculation, and with a pick missed the sanity gate's backwards-bearing indicator is waived (the length blow-up indicator still rejects). A kept-tail route carries the loaded route's `RunwayEntryStub` and `RunwayEntryStubAlsoOn` through `TruncateToHoldShort`, which finds nothing left to cut, and the pilot's hold-short picks are remapped from the earlier of the position trim and the kept pick's row. `_turnBlockedNodes` changes only when a route is adopted, and a refused `LoadRoute` puts it back ([RTE-29]); a new Calculate clears it.

**Measured at KBOS, 2026-11-14.** Taxiway H's last node lies exactly on the runway 04R centerline. Its only link toward C is one connector curving right, joining C westbound 130 m on, and C crosses the 04R centerline 92 m south of H's end; the charted way from H onto C eastbound is that connector plus a 153 degree reversal. With "H, left on C" the leg runs straight off H's end for 96.4 m (3.0 degrees off H's heading), then turns 73.6 degrees left onto C; the 126 m diagonal across the corner is refused for pavement, which only the pavement gate catches. Loaded from a stop on the connector (heading 234.5): one leg passes, 38.1 m, 42.2 degrees left, then 82.4 degrees left onto C, and the legs that would re-enter 04R are refused by the runway gate.

## Concurrency

`UpdatePosition` runs on the **SimConnect thread** (~30 Hz). Route mutation and teardown calls — `LoadRoute`, `StartGuidance`, `StopGuidance`, `ContinuePastHoldShort`, `GetStatusAnnouncement` — arrive from the **UI thread** (hotkeys, form buttons, landing-exit activation).

A single `_stateLock` in `TaxiGuidanceManager` serializes all of these. Without it, a UI-thread `StopGuidance` can null out `_route` while the SimConnect thread is mid-traversal of `_route.Segments[_currentSegmentIndex]`, producing `NullReferenceException` / `IndexOutOfRangeException`. The critical sections do no I/O — audio is already async through NAudio's mixer — so lock contention is negligible.

`TaxiSteeringTone` has its own `_lock`. `UpdateHeadingError`, `Pause`, `Resume`, `Start`, `Stop` all acquire it so that `SetPan` / `UpdateVolume` can't race with `Dispose` freeing the underlying NAudio buffer. `ClearWhereAmICache` takes `_stateLock` like its twin `OnAirportDataUpdated` — both mutate the same `_whereAmICachedGraph` / `_whereAmICachedIcao` pair, and an unlocked write here could race a locked read/build elsewhere and leave the pair inconsistent (graph set but ICAO stale, or vice versa). `TryGetRunwayLineupReference` likewise takes `_stateLock` — it reads `_state`, `_hasLineupTarget`, `_isRunwayLineup`, and the lineup lat/lon/heading fields, the same fields every other locked accessor protects.

`TaxiGraph` carries a lock of its own, one per graph instance: `_structureLock`. `DescribeLocation`
holds it for its whole run — `Alt+L`'s surroundings lookup runs it on a thread-pool thread, through
`DescribeCurrentLocation`, against the ACTIVE guidance graph whenever the airport matches — and the
painted holding-point projection (`InsertHoldingPointNodeOnEdge` → `SplitEdgeAt`, the only change
`TaxiGraph`'s own code makes to a graph after `Build`), which `TaxiAssistForm` runs on the UI thread
on that same instance, holds it for its whole scan-then-split. `DescribeCurrentLocation` releases
`_stateLock` before it asks the graph, and nothing takes another lock while holding
`_structureLock`, so the two never nest. See **Threading** under "Where Am I implementation".

## Steering Tone

The tone is the "taxiway localizer" — a continuous audio signal that encodes the correction needed to stay aligned with the active segment's bearing.

**Physics:**
- **Stereo pan** = direction to steer. Tone in left ear → steer left. Tone in right ear → steer right. Centered → on track.
- **Silent** when heading error is within the on-track dead-band.
- Frequency and amplitude are constant (440 Hz A4, fixed volume) — only pan moves.

**Hysteresis state machine** (kills threshold-boundary flapping from wheel vibration / GPS jitter):
- `SILENT_THRESHOLD_DEG = 3.0` — while sounding, drop below 3° to go silent.
- `ACTIVATION_THRESHOLD_DEG = 6.0` — while silent, must exceed 6° to start sounding.
- `MAX_PAN_THRESHOLD_DEG = 30.0` — at ±30° or more, fully panned left or right.
- `MIN_SUSTAIN_MS = 400` — once started, tone plays at least 400 ms to prevent nervous chirps.

**Heading-error smoothing:** 1-pole low-pass filter (`HEADING_ERROR_FILTER_ALPHA = 0.25`) on the error fed into the tone. Filters out high-frequency noise while staying responsive to real course changes.

**Width-aware hysteresis scaling:** The three tone thresholds (`SILENT_THRESHOLD_DEG`, `ACTIVATION_THRESHOLD_DEG`, `MAX_PAN_THRESHOLD_DEG`) are scaled per call by the width of the path the aircraft is on. A narrow Alpha-1 connector (≈25 ft) tolerates less heading error before the tone fires than a 150-ft-wide runway. The scale factor is `sqrt(width / 60 ft)`, clamped to `[0.65, 1.40]`. Call sites: normal taxiing uses `currentSeg.PathWidth`, and is the only caller left — nothing calls the baseline (no-argument) overload. Gate lineup, like runway lineup and both backtracks (`UpdateBacktracking`, `UpdateBacktrackDeparture`), uses the explicit 0.5° / 1° / 15° profile (`UpdateHeadingErrorWithThresholds`, next paragraph); docking (`DockingGuidanceManager`) uses the same profile, and the landing rollout its own per-mode thresholds. The takeoff *roll* (`TakeoffAssistManager`) handles the wide-runway case itself with its own tolerances.

**Runway lineup uses explicit thresholds, not width scaling.** The width-scaled minimum (≈1.95° silent / 3.9° activation, even at the 25-ft / `MIN_SCALE = 0.65` clamp) was still too loose: a pilot approaching alignment from a 10° error released rudder pressure when the tone went silent at ~2°, drifted back to ~3°, and the tone STAYED silent because 3° < 3.9° activation — leaving the aircraft sitting 3° off heading with no audio cue. For runway lineup we call `TaxiSteeringTone.UpdateHeadingErrorWithThresholds(error, silent=0.5°, activation=1°, maxPan=15°)` directly, bypassing width scaling. The tone now keeps panning until heading is genuinely centered within half a degree, and resumes immediately if the pilot drifts past 1°. Max-pan at 15° (vs 19.5° at scale 0.65) gives stronger feedback sooner.

**Pan curve:** Non-linear `sqrt` with a 0.25 floor. When the tone first activates at 6° of error, it's already audibly offset from center (not a mushy mid-pan), so the pilot hears the direction immediately.

**Heading bookkeeping:** The manager converts SimConnect's magnetic heading to true heading using `magVariation` before comparing to the segment bearing (bearings from the graph are true). East variation is positive, consistent with MSFS conventions.

**"Turn now" vs. "ahead":** As the aircraft approaches a segment endpoint with a turn, the target node flips from "current segment end" to "next segment end" within the approach distance, so the tone smoothly pre-rotates into the turn — just like the real world's anticipation.

### Runway lineup math (UpdateLineup runway branch)

Runway-lineup steering uses an **intercept-angle controller**, not a bearing-to-threshold blend. The blend was unstable once the aircraft crossed the threshold (which happens during every "line up and wait"): bearing-to-threshold then sat on the ±180° wrap, where sub-degree GPS jitter flipped the sign and produced tiny-right / tiny-left / huge-right corrections. Intercept-angle is independent of threshold position — it's defined purely against the centerline LINE, so it works whether the aircraft is approaching, on top of, or past the threshold.

```
intercept = MAX_INTERCEPT_DEG · sqrt((|cross| − DEADBAND) / (SAT − DEADBAND))   for |cross| > DEADBAND
desiredHeading = runwayHeadingTrue + intercept · sign(crossTrack)
toneHeadingError = NormalizeAngle(desiredHeading − aircraftHeadingTrue)
```

- `LINEUP_NOISE_DEADBAND_FEET = 8` — only purpose is to keep GPS sign-flips near the line from chattering. Above 8 ft of cross-track the curve takes over immediately.
- `LINEUP_INTERCEPT_SAT_FEET = 100` — saturates the intercept angle at this offset.
- `MAX_INTERCEPT_DEG = 30` — saturated intercept (matches ILS-localizer convention).
- **sqrt curve** is the key: a linear ramp through a 50 ft deadband produced a "silent gap" at 50–80 ft cross-track because the resulting heading error stayed below the steering-tone activation threshold. Sqrt makes 15 ft cross-track produce ~12° of correction, well above activation, so the tone speaks early.

**The entry stub comes first** ([STR-19](invariants/taxi-steering.md#str-19)). A runway route is cut at its hold line, and what is cut off is kept as `TaxiRoute.RunwayEntryStub`. After Continue `LineupStubHeading` steers along it, and the intercept above takes over at the pavement's edge; without a stub the intercept starts at the hold line and cuts across the grass. The route ends at the node nearest the lineup point, which need not be on the runway: Doha 34R via A ends 7 m beside the pavement, and that tail used to be dropped as "never reaches the runway" (2026-12-26). `TruncateToHoldShort` now continues such a tail, or a missing one, with `EntryStubOnward.Find`: the shortest way along the same taxiway (or unnamed pavement) to the destination runway's pavement, at most 400 m from the hold line, never back, never over another runway and off it again, never past another runway's hold line, never onto the runway more than 150 m farther down than the route's entry, and by a curve facing back only when there is no other. If it finds nothing there is no stub, as before; a route whose stub comes onto the runway within those 150 m is never said not to reach it.

**Smoother reset on LiningUp entry.** The taxi-phase low-pass filter (`_smoothedHeadingError`) is reset to 0 at every entry into `LiningUp` (both the Continue-past-hold-short path and the gate `HandleArrival` path). Without this, the residual heading error from the connector taxi turn (often 50–80°) leaked into the lineup tone for ~300 ms and steered the pilot off the runway at low speed before the filter caught up.

**Pulse mode for stopped + misaligned.** When the pilot is essentially stopped on the runway (≤ `LINEUP_PULSE_MAX_GS_KTS = 3` kt) AND still misaligned in EITHER dimension (heading error ≥ `LINEUP_PULSE_MIN_HDG_ERR_DEG = 5°` OR cross-track ≥ `LINEUP_PULSE_MIN_CROSS_FEET = 10` ft), `TaxiSteeringTone.SetPulse(true)` switches the steering tone from continuous to a 3 Hz on/off pulse. Same pan direction, but the rhythmic pulse makes "stopped and not aligned yet" audibly distinct from "moving and tracking" — without speech (lineup pilots have rudder + throttle in hand and can't field verbal callouts). Pulse phase is computed from `DateTime.UtcNow.Ticks` so the cadence is steady across `UpdateHeadingError` jitter; effective volume alternates between configured and 0. Pulse is forced off in the gate-lineup branch (gates aren't lines, pulse would be noise).

**Why the cross-track condition exists.** The intercept-angle controller saturates at ±30° when cross-track is large, so the desired heading is `runwayHeading ± 30°`. A pilot who turns to match that desired heading and then stops sees heading error ≈ 0 (tone silent under the heading-only pulse condition), even though cross-track might still be 100+ ft. Without the cross-track branch here, that pilot gets no audio cue at all and may believe the system has stopped working. The fix: pulse fires when stopped + EITHER dimension is misaligned. The pilot then knows to move forward — at which point cross-track decreases, intercept reduces, and the desired heading rolls smoothly toward the runway heading.

**Pulse → continuous transition: always refresh volume.** `TaxiSteeringTone.SetTone` calls `_toneGenerator.UpdateVolume(EffectiveVolume())` every sounding frame, regardless of `_pulseActive`. The previous "only refresh in pulse mode" optimization left the tone stuck at zero volume during a pulse-off transition: the pilot is stopped-misaligned (pulse fires, volume alternates 0 / configured at 3 Hz), then starts moving (`SetPulse(false)` is called); on the next frame `_pulseActive` is false, the optimization skipped UpdateVolume, and if the previous pulse cycle had set the volume to 0 (silent half) the tone stayed silent in continuous mode until something else triggered a state change (oversteer / going silent / Pause). One UpdateVolume call per ~30 Hz frame is cheap; correctness beats the micro-op.

### Turn rollout anticipation (rate-lead tone, per-aircraft)

The Taxiing-phase steering tone feeds the pilot a **rate-lead projected error**, not the raw smoothed error: `projected = error − yawRate × lead` (the lead term clamped to ±`TurnLeadMaxDegrees`, per-aircraft `IAircraftDefinition.TaxiTurnLeadMaxDegrees`, base 30°; only while |yawRate| ≥ 1°/s — see `GuidanceGeometry.LeadToneError`, which gates, and `ProjectHeadingError`, which projects). The tone therefore **centres BEFORE the nose reaches the target bearing**, absorbing pilot reaction time + airframe yaw inertia: tone centred mid-turn = "this rate of turn lands exactly on the new heading — hold it"; tone panning opposite = "unwind now". Without this, the tone centred at error = 0 and the aircraft yawed 15–25° past during the pilot's reaction — the chronic Airbus turn-overshoot reported 2026-06-10. The runway lineup tone takes the same projected error (next paragraph). Gate lineup, both backtracks' centerline phases, docking and the rollout tone are NOT projected — they keep their own precision profiles.

**The runway lineup tone is led too** ([STR-25](invariants/taxi-steering.md#str-25), 2026-11-28). `UpdateLineup`'s runway branch feeds the tone `GuidanceGeometry.LeadToneError`, the one helper the Taxiing tone also calls, with the same per-aircraft lead, sharp-turn ramp, ceiling and 1°/s yaw gate, through the whole runway lineup: on the entry stub, after the handover to the centerline intercept, and in the turnaround after a backtrack. One thing differs from the Taxiing tone: the lead FADES IN, nothing at 1°/s of yaw and all of it from 6°/s (`LINEUP_FULL_LEAD_RATE_DEG_SEC`; 3°/s as first built, moved after the first flight, when the whole lead put the tone on the far side of a small 3°/s correction and the pilot stopped short: STR-25, "The fade's end"). Switched on whole at 1°/s it stepped the fed error by lead × 1°/s, more than the lineup's whole 0.5° / 1° band, and the tone cut in and out through the last degrees. The thresholds stay 0.5° / 1° / 15°, and below 1°/s of yaw the tone is fed exactly what the precision tone was; after centering in a turn it comes back only above 1°, so a lineup can end silent with up to 1° left where it used to sound down to 0.5°. Only the TONE is led: "Lined up", its hysteresis, the tone pause and the stopped pulse still read the raw heading error and cross-track, because a led value reads near zero in the middle of a turn. Why: without a lead the tone left full pan 15° before the target and crossed center under a second later in a normal turn. The pilot's own logs of 2026-11-22 to 28 (`tools/VirtualPilot/lineup_log_stats.py`): 9 of 10 runway lineups swung 5° or more past the target, 7 of them by 19° or more; KATL 27R in the Fenix A320 went 53° past at 21°/s, then 23° and 15° back and forth, about 50 s to line up. The 16 Fenix swings at 5°/s or faster needed a median lead of 1.1 s (overshoot ÷ turn rate), which the Fenix's measured 1.3–1.7 s taxi lead covers. Gate lineups in the same logs were fine (1 of 8 swung 5° or more past: slow, small turns) and are not led ([STR-26](invariants/taxi-steering.md#str-26)). VirtualPilot (thirteenth round, [virtual-pilot.md](virtual-pilot.md)): for a pilot who hears the tone 1.3 s late on the opening turn the first swing fell from a median 36° to 8°, and the lineups with a swing of 10° or more for one 0.4 s late from 911 to 14 of 2,429; the same number of lineups reached "Lined up", and the tone cuts in and out in the last degrees no more than the old one did. The measured cost: a pilot who does not overshoot finishes the turn later on a tone that centers early, so "Lined up" comes some metres farther along the runway (the harness's wrong-place lineups 207 → 216, 360 → 376 and 289 → 366 for its three pilots). A slower sweep (the full-pan band widened with yaw rate), no lead on the entry stub, and a lead on the closing rate (yaw rate minus the target's own rotation) were each flown and not adopted; the figures are in STR-25. Since 2026-11-29 "Lined up" also waits for a nose turning under 3°/s ([STR-8](invariants/taxi-steering.md#str-8)), so a turn sweeping through the runway heading is no longer called lined up; flown again on that build the figures above move a little (STR-25, and the thirteenth round's second table).

**The lead is per-aircraft** (`IAircraftDefinition.TaxiTurnLeadSeconds`, wired by MainForm at startup + aircraft switch; base default 1.2 s; 0 disables). An aircraft can also set a longer **sharp-turn lead** (`TaxiSharpTurnLeadSeconds`, base default equal to `TaxiTurnLeadSeconds`, so a constant lead): the lead then ramps linearly from the gentle value to the sharp one as the current sustained-yaw episode's swept heading (`_yawEpisodeTurnDeg`, the same episode the "Straighten." cue counts) passes `GuidanceGeometry.SHARP_TURN_RAMP_START_DEG` (30°) to `SHARP_TURN_RAMP_END_DEG` (60°) — see `GuidanceGeometry.TurnLeadSeconds`. The tone and the "Straighten." cue read the same ramped lead. In a steady curve a longer lead does not push the aircraft wide: on the centreline the look-ahead target sits about yawRate × 3 s inside the nose (the 6 s walk, half its length), so any lead under 3 s still settles inside the curve, nearer the centreline the longer it is. Measured values (rollout-residual analysis over the pilot's own telemetry — residual error when yaw settles after each ≥30° turn episode):

| Aircraft | Lead | Provenance |
|---|---|---|
| FBW A32NX (A20N) | 1.6 s | Open-loop MEASURED 2026-06-10 (13 turns, median needed 0.95 s → 1.3); closed-loop revalidation 2026-06-11 rolled ~15° LONG — with the cue available the pilot waits for tone-centre instead of self-anticipating, exposing the full reaction+inertia chain → stepped to 1.6; converging |
| Fenix A320/A321 | 1.3 s gentle → 1.7 s sharp, ceiling 45° | MEASURED on Fenix v3 as the lead each turn needed (heading swept after the tone centred ÷ yaw rate then), over two sets of taxis. (1) 2026-10-22/23, KBUR, KATL, KBNA, KCLE, 22 turns on the old constant 1.3 s (a proxy from the FBW measurement): gentle turns (route turn under 60°) needed a median 1.28 s and settled at +0.6°; sharp turns needed 1.75 s and settled a median 10.5° LONG, up to 38° (68–119° turns at 14–22 kt), with a tail to 2.6–3.1 s where the yaw kept building ~1 s after the tone centred. (2) 2026-10-23 PM, KCLE, KEWR ×2, KMIA, on a first retune of 1.3 → 2.4 s: gentle 1.34 s, sharp 1.66 s. The pilot unwinds when the tone says so, so the needed lead barely moves with the lead flown: the sharp turns that centred with 1.5–1.8 s in force ended within 6°, the two that centred at 2.1–2.4 s ended 12–20° SHORT, the tone falling quiet 33–43° before the heading ("still felt off, especially on sharper turns"). 2.4 s had come from a replay that held each turn's stop time fixed and weighted overshoot 1.5×, so it chased the tail; the median is the target. Every sharp turn had already swept 40–138° when its tone centred (gentle ones 14–45°), and they peak at 15–25°/s, where a 30° ceiling stops a 1.7 s lead growing (17.6°/s). Excluded: route-start turns (segment 0) and a KMIA clearance (U, T, T8) whose route reverses 162° (213° → 51°) right after a right turn, flown at 23 kt into a full circle — a route-shape problem, not a lead one. A frame stutter (1.7 s with no frames, KBUR 16:34) splits a turn in the log, never in the app: a stale gap resets the yaw rate but keeps the episode. Overridden in `FenixA320Definition`; re-measure from telemetry |
| PMDG 737 | 0.4 s | MEASURED + VALIDATED 2026-06-11 (0.8 prior over-led by 8.7°; at 0.4: 3/3 rollouts ON, median +1.6° — the pilot self-anticipates Boeing rollouts) |
| PMDG 777 | 0.3 s | MEASURED + VALIDATED 2026-06-11 (1.0 prior over-led; at 0.3 across two sessions: n=14, 9 ON, medians +1.2°/+3.6° incl. a 7 km 188-segment KATL taxi) |
| HS 787 | 1.2 s | base default, unmeasured |
| FBW A380 | 1.8 s | MEASURED 2026-06-11 flying the A380 on the A320's 1.3 s: five rollouts went 10–42° LONG at 15–19 kt (the reported "correct left right, left right" oscillation); pilot only coped by slowing below 13 kt. Overridden in `FlyByWireA380Definition` (the A380 and rollout-anticipation branches merged separately, so it had first inherited the 1.2 s base default); re-measure from telemetry |
| Headwind A330 | 1.7 s | Unmeasured: one conservative step above the A320's 1.6 s, as the longer wheelbase and slower yaw response sit between the A320 and the A380; tune in-sim if rollouts run long or short |
| iniBuilds A350 | 1.7 s | As the A330's: the yaw rate followed the tiller 0.5 to 1 s late at 13 to 16 kt (two scripted taxis, 2026-10-30, peak 14°/s) on a wheelbase between the A330's and the A380's. Not yet flown with the tone: tune in-sim if rollouts run long or short |
| iFly 737 MAX8 | 0.4 s | Proxy from the PMDG 737 measurement (same airframe class), not measured on the iFly |
| TFDi MD-11 | 0.6 s | Unmeasured: long-wheelbase trijet |

**"Straighten." cue is yaw-episode based, NOT junction-angle based.** A sustained-yaw episode opens at |yawRate| ≥ 4°/s, accumulates signed heading change, closes below 1.5°/s (direction flip restarts it). The cue fires once per episode when the episode has turned ≥ 35°, the route ahead within 60 m bends < 15° (a steady mid-curve arc holds projected error near zero BY DESIGN — the straightness gate is what prevents false fires inside long curves), and the projected error crosses centre against the yaw direction. **Do not re-introduce a `TurnAngleDegrees ≥ SHARP_TURN_ANGLE_DEG` gate:** real navdata splits 90° turns into 5–15° micro-bends — a measured KSFO route had 107 junctions and only ONE ≥ 60°, which made the original junction-gated cue dead code.

**Curve announcements ("Curving left/right.")** fire once per direction when the cumulative bend over the next `CURVE_SCAN_WINDOW_M = 100 m` reaches ≥ 30° with no single junction ≥ 20° (discrete junctions keep the existing turn callouts). Sign-keyed latch with 15° re-arm hysteresis. **Opposite-yaw deferral:** the cue is suppressed while the aircraft is still yawing ≥ 3°/s AGAINST the announced direction — near a curve's exit the scan window already reaches into the next, opposite curve, and announcing it mid-turn reads as a contradiction (pilot report 2026-06-11). It fires the moment the current turn settles.

**Deferred: user-tunable lead setting (design agreed 2026-06-11, intentionally not implemented).** When pilots want to tune beyond the per-aircraft defaults: `Dictionary<string, double> TaxiTurnLeadOverrides` on `UserSettings` keyed by aircraft code (JSON-serializes in the existing settings file, no migration); one combo in Taxi Guidance Options — "Turn anticipation (this aircraft): Aircraft default (recommended) / Off / 0.2 s … 3.0 s in 0.2 steps" — reading/writing the current aircraft's entry; effective lead = `override ?? aircraft.TaxiTurnLeadSeconds`, recomputed on dialog save + aircraft switch (the two existing MainForm wiring sites). Range rationale: measured fleet spans ~0.0–2.3 s; 3.0 gives headroom; 0 = off. Per-aircraft (not global) because the measured differences BETWEEN aircraft are the point; a global override would poison the rest of the fleet the moment one aircraft is tuned.

## Announcements

| Trigger | Distance / Condition | Announcement |
|---|---|---|
| Route calculated | — | `Route to <destination> via <taxiways>. <distance>, <runways>, <N hold short points>.` (`BuildRouteSummary`), e.g. `Route to hold short of taxiway L via P. 521 metres, cleared across runway 24L at P.`; the runway clause names every runway crossed or entered ("crossing runway 13L", "cleared across …", "entering …", see "What the pilot hears"). It once read `Taxi to runway 22L via Alpha, Bravo, hold short 13L, Kilo. Total distance 1.2 miles.` |
| Start of taxi (apron first-leg look-ahead) | first movement | `Steering guidance active. Join taxiway Alpha in 200 metres.` (or `Taxiway Alpha. Steering guidance active.` if already on a named taxiway). Distance shown in the active unit — 200 metres or ~650 feet depending on the Distance units setting. |
| Taxiway change | on segment advance | `Taxiway Bravo.` |
| Approaching turn | ~300 ft / ~100 m along the route (see "Distances measured along the route") | `In 100 metres, turn left onto taxiway Bravo.` (metres default) or `In 300 feet, turn left onto taxiway Bravo.` (feet mode). Distance is in the active unit. On the segment that ends at the junction, direction is computed from the aircraft's CURRENT heading toward the route's direction out of the junction — see "Verbal turn direction" below — so the spoken cue agrees with the steering tone's pan. For a junction further ahead it comes from the route's own direction into the junction instead, and can differ from the tone: see "Distances measured along the route". |
| Turn imminent | speed-scaled ~20–75 m / 65–245 ft | `Turn left, taxiway Bravo.` Same heading-based direction as the approaching-turn cue. |
| Crossing taxiway | ~150 ft / ~50 m | `Crossing taxiway Kilo.` (toggle in settings) |
| Hold short countdown | speed-proportional triggers (15 s / 8 s / 4 s lead; floors 300 / 150 / 50 ft, caps 600 / 400 / 200 ft), measured along the route to the next stop | `Hold short runway 13 Left in 100 metres.` / `Hold short runway 13 Left in 50 metres. Slow down.` / `Hold short runway 13 Left in 15 metres. Stop.` The **live** distance is spoken (unit-aware via `DistanceFormatter.FromFeet`) — hold-short does **not** use a milestone table, because its trigger distance scales with ground speed. The *Slow down* and *Stop* suffixes fire **unconditionally** (see Speed-aware directives). |
| At hold short | within radius | `Hold short runway 13 Left. Press continue when cleared.` (tone pauses) |
| Continue pressed | — | `Crossing runway 13 Left. Taxiway Kilo.` (tone resumes) |
| Cleared crossing countdown | the hold-short countdown's tiers, on its latches | `Runway 04L at C in 120 metres, cleared to cross.` (first call) / `Runway 04L at C in 60 metres.` — no *Slow down*, no *Stop* ([CLR-1], "Cleared crossings" below) |
| Cleared crossing line | where the segment cursor passes it; a cleared start line as the aircraft starts across | `Crossing runway 04L at C.` |
| Continue before the line | Input `Y` while taxiing, after the countdown named the stop | `Cleared across runway 22R. No stop.` / `Cleared across runway 09. Still holding short of runway 01.`; at the released stop later, `Continuing. Crossing runway 09 and runway 01. Taxiway K.` ([CLR-3]) |
| Hold short key | Input `Alt+Y` | `Holding short of runway 04L at C. 80 metres.` / `Past the hold line of runway 04L at C.` / `Next stop taxiway L in 120 metres.` / `No runway ahead on this route.` / `No taxi route.` ([CLR-3]) |
| Cleared stop lost on a recalculation | in "Route changed" | `Runway 09L is a stop again.` ([CLR-2]) |
| Approaching runway destination | ~300 ft / ~100 m | `Runway 22 Left ahead.` |
| Runway lineup achieved | heading <1° AND cross <10 ft AND yaw <3°/s ([STR-8](invariants/taxi-steering.md#str-8)) | `Lined up, runway 22 Left. Hold position.` Tone pauses. The *Hold position* directive is the LUAW stop cue (FAA AIM 5-2-5 / ICAO Doc 4444 / EASA SERA: align with centerline and remain stationary awaiting further clearance). Convergence target matches what runway-teleport places you at (20 m back from the threshold, aligned with runway heading). |
| Gate countdown | 50 / 20 / 10 ft **or** 15 / 10 / 5 m (per Distance units setting) | `15 metres to gate.` / `10 metres.` / `5 metres. Stop.` (the *Stop* suffix fires unconditionally — see Speed-aware directives). Unit-native spacing via `DistanceMilestones.ParkingArrival`. |
| Arrived at gate | within 20 ft / ~6 m | `Gate Alpha 25 reached.` |
| Off route (recalc accepted) | >50 m for >3 s, after the route is joined | `Route changed. Now via <taxiways>. <dist> to <dest>.` |
| Speed warning | >30 kt straight / >10 kt turn (`MAX_TAXI_SPEED_TURN_KTS`) | `Slow down.` (8 s cooldown) |
| Runway incursion | nearest non-route hold-short within 40 m that is AHEAD of the aircraft — on its heading line (in front, within 12 m of the line and no further across than ahead, `RunwayIncursionWatch.IsApproaching`) or on a path segment leading into the node (walked back up to 40 m through the fillet's micro-bends) inside that segment's own pavement corridor with the nose within a strict 20° of it (`IsApproachingAlongAPath`, which is what catches a turn onto a connector whose hold line is closer than the turn radius, and what keeps an aircraft rolling at a crossing well off a wide taxiway's centreline inside the warning; 20° because the ICAO rapid exit leaves its parallel at 30°); judged against the aircraft's motion and the map only, never the route or the off-route detector; silent for a node while the aircraft is LEAVING the runway that node guards through it (on that runway's pavement and deeper into it than the node, `IsLeavingThroughHoldLine`) — never on any runway's pavement, which silenced other runways' hold lines at 420 fs2024 airports and every entry through a hold line drawn on the pavement; a hold line close to its junction is seen by those two tests only as the nose comes round, so an aircraft genuinely turning (≥ 4°/s) is also judged at the pose its turn reaches 3 s ahead, when that pose is nearer the hold line (`IsApproachingWhileTurning`, from taxi guidance's own yaw rate) — measured on fs2024 with a turning motion model, approaches first warned inside 20 m fall from 11,408 to 5,491 of 512,210, for 3,556 more false warnings on passes through junctions near a hold line (on top of 37,237, of 266,003); of several in range the nearest that qualifies is spoken (`Pick`), never a nearer abeam bystander | `Warning: approaching runway 36L at M8, off route.` (10 s cooldown; a hold-short ON the remaining route speaks `Crossing runway 09.` instead). Measured 2026-09-28: KMEM's M1-M9 hold lines sit 34-38 m from taxiway M, inside the radius but abeam, so by proximity alone a pilot correctly taxiing M for 36L heard it at every connector. |
| Exit approach (landing rollout) | 1500 / 900 / 500 ft **or** 500 / 300 / 150 m (per Distance units setting) | `Approaching high-speed exit Sierra 5, 500 metres.` / `Sierra 5, 300 metres.` / `Sierra 5, 150 metres. Slow down.` Unit-native spacing via `DistanceMilestones.ExitApproach`. The 900 ft / 300 m call is for high-speed exits only; *Slow down.* only above the exit's own line (`RolloutExitGate.SlowDownAboveKts`). |
| Exit turn point (landing rollout) | 150 ft | `Turn right now, taxiway M7.` — or, faster than the exit can be taken, a retarget (`Too fast for taxiway M6. Continue to taxiway M8, 1250 feet.`) or, with no exit ahead, `Taxiway M6, too fast to turn. Slow down.` (see "Too fast to turn") |
| Exit retarget (landing rollout) | overshoot / undershoot / too fast | ONE utterance: `Missed taxiway M6. Straighten. Retargeting taxiway M7, 650 feet ahead.` / `Taking earlier exit, taxiway A5, 900 feet ahead.` (see "Retargets are one utterance") |
| Off pavement (landing roll and exit) | 1 s off mapped pavement at ≥ 5 kt, then every 6 s | `Off pavement.` — no direction word; not stored for Ctrl+Y (see "Off-pavement alert") |
| Go-around or touch-and-go (landing roll and exit) | 5 s airborne after lifting off | `Exit guidance off, plan kept.` — guidance ends and the plan is armed for the next touchdown (see "Go-around or touch-and-go") |
| Runway-end countdown (missed last exit, or no usable exit at touchdown) | 1500 / 500 / 100 ft **or** 500 / 150 / 30 m (per Distance units setting) | `Runway end in 500 metres.` / `Runway end in 150 metres. Slow down.` / `Runway end in 30 metres. Stop.` Unit-native spacing via `DistanceMilestones.RunwayEnd`. |
| Ground traffic alert | live distance, unit-aware | `Slow down, traffic ahead, 150 metres.` (metres default) or `Slow down, traffic ahead, 500 feet.` (feet mode). Via `GroundTrafficMonitor`'s private `FormatDistance`, keyed on the independent `GroundTrafficUseMetres` toggle (see gsx.md: never fold it into `GroundDistanceUnit`). |
| On-demand status | Output > `Y` | `Taxiway Bravo. In 400 metres turn right onto Kilo. 0.8 miles to destination.` (distances in active unit; NM used for totals over ~1 NM regardless of unit setting). While taxiing it names the next stop of any kind before the distance to go, the route's last segment left out: `…, hold short of runway 22R in 400 metres, …` or, cleared, `…, runway 22R in 400 metres, cleared to cross, …` (`ClearedCrossingHolds.FindNextStop`, the Hold short key's finder). |
| Repeat last | Output > `Ctrl+Y` | Replays the most recent **actionable instruction** verbatim (turn callout, hold-short, taxiway change, lineup, arrival, distance countdown). Distinct from `Y` (status), which recomputes a snapshot from current position. Useful when the announcement was clipped by another sound. Returns `"No taxi instruction yet."` if guidance is active but nothing has fired; `"No taxi guidance active."` otherwise. Implemented via `TaxiGuidanceManager._lastInstruction`, populated by `AnnounceInstruction()` (spoken immediately), by `AnnounceQueuedInstruction()` (queued, for the instructions [ROL-23] and [ROL-27] make follow a warning) and by the route-start hold cue (`EnterStartHold`). The manager's only other plain `_announcer.Announce` is the `LoadRoute` route summary, which records nothing; the periodic ground-speed announcer is no longer in the manager (`Services/GroundSpeedAnnouncer`, [TKO-3]) and never touches the buffer — so the Repeat-Last buffer keeps the most recent actionable callout. |
| Where am I | Output > `Alt+Y` | `Taxiway Bravo at KJFK.` / `Gate A25 at KJFK.` / `Runway 22L at KJFK.` Works with or without active guidance. |
| Look around | Output > `Alt+L` | `Taxiway A at KTIW. Narrows Aviation Hangar, to the right, 80 metres. Control Tower, ahead, 200 metres. Fuel, behind and to the left, 210 metres.` Where you are, the apron or concourse you are in, then the nearest features. Ground-only. |
| Surroundings window | Output > `Ctrl+Shift+L` | Read-only lists: the airport's fuel, every frequency one per row (Enter tunes it into COM 1 standby, Shift+Enter into COM 1 active), then everything within 1 km, nearest first. |
| Taxi to a place | Taxi form, destination type **Place** | Lists every FBO, hangar, fuel island, terminal, cargo area the catalog knows that resolves onto a stand (or a taxi node) — "Narrows Aviation, FBO, Parking 12" — and routes there like a gate. A cargo ramp or concourse is listed only when OpenStreetMap, the scenery or GSX names it. |

### Distances measured along the route (countdown, turn notices, "Slow for turn")

The hold-short countdown, the turn advance notice ("In 300 feet, sharp right onto taxiway F3, 90 degrees."), its "… now" and "Slow for turn" all measure their distance ALONG THE ROUTE (`Navigation/RouteAhead`, [RTE-41](invariants/taxi-position.md#rte-41)): from the aircraft to the end of the current segment, then every segment's length up to the next stop (`NextStop`) or junction (`NextJunction`, `TurnsWithin`). They used to measure to the current segment's end only, so each started only once the cursor reached the segment ending at the hold or junction, and the cursor moves on `WAYPOINT_CAPTURE_RADIUS_M` (25 m) before a segment's end.

Why that mattered: the navdata splits a taxiway wherever its scenery author put a node, densely around hold lines and junctions. In the FS2024 database three quarters of the 81,068 hold-short nodes have no taxiway piece into them longer than 66 m, the distance the countdown needs for its first line at walking pace. KEWR, 2026-11-26, two departures to 04L via AA: the FS2024 navdata puts a node 2.1 m before the 04L hold and another 6.4 m before that, so the countdown began 87 ft out and the only line was "Hold short runway 04L at AA in 75 feet. Stop." at 13.6 kt. Replayed from the logged frames after the change: "… in 300 feet." at 299 ft, "… in 175 feet. Slow down." at 168 ft, "… in 100 feet. Stop." at 90 ft. The F3 turn, after a run of 4 to 9 m segments, had only "Sharp right now, taxiway F3. Slow for sharp turn." 105 ft out; it now gets "In 400 feet, sharp right onto taxiway F3, 90 degrees." 10 s before it.

What goes with it:

- **One countdown per stop.** The three tier latches belong to the stop's hold node (`_holdShortCountdownNodeId`); a different next stop re-arms them, never a segment advance.
- **"Slow for sharp turn." once per junction, 10 s out.** Before a turn of 60 degrees or more the advice starts 10 s out at the current speed (40 to 150 m), "Slow for turn." 6 s out. It is said once for a junction (`_sharpAdviceRoute`/`_sharpAdviceIndex`) and again only while still above 12 kt with more than 3 s to go to the "… now", or once the aircraft has been below 5 kt and speeds up. The first one for a junction does not wait out the 8 s cooldown the speed warnings share.
- **One advance notice and one "… now" per junction.** Their latches belong to the junction (the route and the index of the segment ending at it, `_approachJunctionRoute`/`_approachJunctionIndex`), never cleared on a segment advance, cleared with the other latches when a route is loaded, recalculated or stopped, and at Continue.
- **The turn word of a junction further ahead.** On the segment that ends at the junction both words are heading-based, exactly as before (see "Verbal turn direction" below). For a junction beyond it, the advance notice's word comes from the route's own direction into the junction over its last 20 m or more (`RouteAhead.RouteBearingInto`), as the aircraft will be on the route by then, and the notice waits until the aircraft is moving; the "… now" uses the heading carried through the route's bends from where the aircraft is up to the junction (`RouteAhead.HeadingChangeTo`, measured from the segment the aircraft is on, not the cursor's, which on short pieces is one ahead). From the heading alone, a notice said before a curve, or from a stand, named the wrong turn: KATL L4 curves right into a sharp left onto L ("In 120 metres, continue onto taxiway L."), and KDTW's first frame at stand D 3 said "sharp right" for the sharp left onto E2. The same goes for a segment the aircraft had to turn onto, if it is longer than 25 m: the second of two square turns 50 m apart was "continue onto taxiway C", and its "… now" waits until the first turn is made. Where the route turns back on itself (within 5 degrees of 180) the notice names no side ("In 80 metres, turn back onto taxiway C."), and the "… now" has the heading's, as the tone does. A notice that its own "… now" would cut off within a second is left out, and that "… now" is then said no later than it was due when the notice began to wait, however much the pilot slows. The speed advice due within 3 s (`ADVICE_JOINS_NOTICE_SEC`), or held back by its cooldown for less than another second, is said in one sentence with the notice, and "Straighten." waits until a "… now" has been heard for 1.5 s (`TURN_NOW_SIDE_HEARD_SEC`).
- **A junction is judged on the route, not on one navdata piece.** Its turn, its sharpness and the direction its word turns toward are the route's over 20 m or more either side (`RouteAhead.TurnAngleAt`, `RouteBearingOutOf`); junction points less than 10 m apart are one junction, said once at the first (`RunEnd`, `ContinuesEarlierJunction`, never across a hold short); an unnamed piece between two pieces of a taxiway is no change of taxiway. A 90 degree corner drawn as two 45 degree kinks was otherwise two turns, neither sharp, and a piece drawn off the line and back a phantom turn that took the advance notice from the real one.
- **A bend drawn as a row of corners is one notice.** Every corner to the same side, at most 40 m after the one before, belongs to one bend (`RouteAhead.BendAt`), also the slight ones before its first junction, and the bend may go onto one other taxiway, which its notice names. The one notice, with the distance to the first corner, says the whole bend when it turns 60 degrees or more ("In 45 metres, left bend, 160 degrees.", "In 80 metres, right bend onto taxiway J, 90 degrees."), the ordinary words when it turns less; the first junction keeps its "… now", and the later corners and "Curving …" are silent (`RouteAhead.SaidBend`), with the tone steering, "Taxiway J." and "Slow for turn" unchanged. A corner of 60 degrees or more, a second change of taxiway and a hold short end the bend and keep their own call. At OTHH taxiway WL turns 160 degrees left in eight corners about 20 m apart and was "In 40 metres, left." six times in 33 seconds (2026-12-26). Where the aircraft does not point along the route yet and the word is the other side, nothing changes.
- **The incursion guard and the next stop.** The route's next stop on a LATER segment, within the countdown's 600 ft along the route or once its countdown has begun, is never called "Crossing …" or "Passing the … hold line" (the KEWR pilot heard "Passing the runway 04L at AA hold line." two seconds before the Stop for that line); farther along the route (a route that comes back to it) it is spoken about as before. It is still latched and still opens the guard's cooldown, in silence, exactly as the spoken line did: skipping it outright was measured and rejected, as it freed false off-route warnings for a neighbouring line of the same runway in the countdown's last seconds (KSLC, 16L at G beside H).
- **The incursion guard names a runway by the end the pilot knows it by (2026-12-26).** The scenery names each hold line after the runway end nearer to it, so at OMDB the pilot was held short of runway 30L and then told "Crossing runway 12R at K7." at that very line, and "Passing the runway 12R at M10B hold line." after it. The guard's three sentences now use the end the route was announced with (`RouteRunwayCrossings.AsTheRouteNames`: the route's runway events, then the runway it goes to); the place stays, and a runway the route was not told with keeps the scenery's name. A line painted farther from its runway than the scenery's naming reaches (150 m) is called by its taxiway alone: at LROP the pilot was held short of "runway 08R at H" and then heard "Crossing H." while entering it. Such a line takes the name of the route's own stop there (`RouteRunwayCrossings.LineAsTheRouteNames`). Only the words: which line is spoken about, and when, is judged on the scenery's name as before. One sentence is left out: "Passing the X hold line." about a line called exactly like the next stop the countdown is naming (`TaxiGuidanceManager.IsNamedLikeTheNextStop`). Sceneries paint two lines of one name behind each other, and at EDDF the pilot would have heard "Hold short runway 25L at M17 in 60 metres. Slow down. Passing the runway 25L at M17 hold line." 49 m before the stop. The line is latched as if it had been spoken. VirtualPilot, 56 airports against main 469077b28: findings of a stop called passed before it is reached 55 → 47, all findings 1,945 → 1,937, landings identical.
- **"Runway 04L ahead."** is not said on the last segment once the countdown for that same stop has begun: the countdown already names it, and on a 2 m last segment the line came 0.2 s after "… Stop." and cut it off.
- **The Taxi UI Redesign's own stops** (merged 2026-11-27). The countdown's next stop is `RouteAhead.NextCountdownStop`: a hold short as above, the end of a leg with no destination ([STR-27]) and, while taxiing, a stop the pilot was cleared across ([CLR-1]), each along the route on the per-stop latches; on their own segment alone a leg end or a cleared line 2 m past the last node before it was first counted down 27 m out. Continue before the line and the Hold short key judge the countdown's stop, not the cursor's segment (`ClearedCrossingHolds.EarlyContinueStop`, `RestoreRestartsCountdown`, [CLR-3]), and the incursion guard's silent next stop is the countdown's (`CountdownStopNodeForGuard`), so a cleared line is never called "Crossing …" on the approach as well as at the line.
- Unchanged: the tiers' distances, the turn notices' leads, the crossing callout, "Curving …", and "<destination> ahead." on a route that does not end at a hold (it still waits for the last segment).

### Verbal turn direction (heading-based, not route-static)

`ComputeTurnVerbalFromHeading(targetBearing, aircraftHeadingTrue)` derives the spoken "left / slight right / continue" from the angular difference between the aircraft's current true heading and the next segment's bearing — the same input the steering tone uses for its pan, so the tone and verbal cue always agree.

The route's pre-computed `TaxiRouteSegment.TurnDirection` (`nextSeg.bearing − currentSeg.bearing`) assumes the aircraft is exactly on-axis with the current segment. When the aircraft is off-axis — post-pushback rotation, after a wide turn, brief deviation, or sitting at the gate before moving — the actual turn it must make to align with the next segment can be the OPPOSITE direction from the route's intent. Before this fix the verbal cue ("turn left") sometimes contradicted the (correct) tone (panning right). Following the tone was always the right call; the verbal is now correct too.

All three spoken sites use the helper: advance notice (`In 300 feet, turn left onto Kilo`), "now" callout (`Turn left, taxiway Kilo`), and the on-demand status query. The `TurnDirection != "straight"` predicates stay on the static field because they only ask "is there a turn at this junction" (true regardless of aircraft heading); the SIGN of the turn comes from the helper.

### Deduplication

Crossing announcements use a 45-second per-taxiway-name dedup window (`_recentCrossingAnnouncements`). Many airports split what looks like a single intersection into two closely-spaced graph nodes; without the dedup the same name would fire twice in a row ("Crossing taxiway Link 53... Crossing taxiway Link 53"). A crossing waits while a turn's "… now" is still being said (`TURN_NOW_SPEAKING_SEC`, 3 s; past the junction by then, it is not said), and the taxiway the pilot was just told to turn onto is not called a crossing. At OMDB, taxiing off M10B at 28 kt, "Sharp right now, taxiway M8." was cut off after half a second by "Crossing taxiway M8." (2026-12-28). The next turn's notice waits as well, and is said with that crossing or "Slow for sharp turn." as one utterance; what else only tells the pilot more ("Taxiway X.", "Curving left.", "<destination> ahead.", "Slow for turn.", "Taxi speed, …") is queued behind the "… now" for those 3 s instead of interrupting it, and so is a notice that cannot wait because its own turn is close ([STR-22]).

### Route summary count (implicit destination hold-short excluded)

`BuildRouteSummary` takes an `isRunwayDestination` flag. When the destination is a runway, the final segment is **always** marked `IsHoldShortPoint = true` by `TruncateToHoldShort` — that's the runway hold line. That implicit hold-short is subtracted from the user-facing "N hold short points" count so the summary only advertises intermediate hold-shorts the pilot must act on. Without this, a plain `via A B K to runway 22L` clearance with no intermediate stops would announce "1 hold short point" confusingly.

### Route summary names what the route adds beyond the entered taxiways (2026-11-14)

Pinned by `RouteTaxiwaySequenceTests` (the wording, and that `BuildRouteSummary` still builds its via-list this way) rather than by a rule line. When the route honoured an entered clearance, the summary's via-list is `RouteTaxiwaySequence.ViaClause`: the entered taxiways as entered, then, behind "then", every taxiway the route goes on to use after the last entered one (`BeyondEntered`). The router's last step is "after the last taxiway: A* to the destination node", so an entered clearance that stops short of the destination is completed by the router, and until this change the summary named only what was entered. LOWW, 2026-11-14: "L" entered for Runway 16 gave *"Route to Runway 16 via L. 1.1 nautical miles."* for a route that ran L, W, EX23, E, EX33, D (L is 1,113 of its 2,001 m); the pilot learned of W from the status key while taxiing. It now reads *"Route to Runway 16 via L, then W, EX23, E, EX33, D."*, and with "L, W" entered, *"via L, W, then EX21, EX31, D."* Nothing is appended when the route ends on the entered taxiways, nor when none of the entered taxiways has a segment on the route (one entered taxiway touched only at a junction: there is no last entered taxiway to start after, and the whole route would put the lead-in behind "then" too). Names before the first entered taxiway stay with the lead-in clause, and a connector crossed between two entered taxiways stays unspoken (it is not what the pilot read back). The unconstrained and fallback summaries are unchanged: they already list the route's own names.

**A junction the last entered taxiway crosses is not "beyond" it (2026-11-24).** Where a taxiway crosses another, the navdata names the junction's short pieces for the crossing taxiway, so the route's names along ONE taxiway read "K4, Z, K, K4". `BeyondEntered` matched the first K4 and returned the rest: OMDB, K4 entered for Runway 30R and driven straight over Z and K, *"via K4, then Z, K, K4, M7B, M, M13"*; LOWW the same day, *"via L, then EX2, L, W, EX23"*. The tail now starts after every return to the last matched taxiway that comes within `JunctionCrossingMaxMetres` (120 m, unnamed pavement between counted) on other names (`PastJunctionCrossings`), so those read *"via K4, then M7B, M, M13"* and *"via L, then W, EX23"*. A way round by another taxiway and back is longer than a junction is wide and is still named ("L, then W, L"). A stretch with no measured length is not judged. Not done: the unconstrained summary and the "Route changed" via-list (`DistinctConsecutive`) still name junction pieces, as in *"Route changed. Now via K4, Z, K, K4, M7B, M, M13."* With no entered taxiway to anchor on, the names alone cannot tell crossing Z on K4 from turning off Z onto K4: collapsed left to right, "Z, K4, Z, K, K4" reads "Z, K, K4". That needs the route's geometry, and is left for a follow-up.

### Start of taxi — apron look-ahead

If the aircraft is on an unnamed apron taxilane connector at route start, `StartGuidance` walks forward through the route segments to the first one with a non-empty `TaxiwayName`, accumulating the distance. When the distance to join exceeds 10 m the announcement becomes `"Steering guidance active. Join taxiway Alpha in 200 metres."` (or feet, per the Distance units setting) instead of immediately announcing the taxiway name. This matches the real-world sequence after pushback — the aircraft rolls down the stand taxilane to the apron edge before joining the first named taxiway. The distance is formatted via `DistanceFormatter.FromMetres`.

### Convergence target: taxi guidance ends where teleport places you

For both runway and gate destinations, taxi guidance and the teleport hotkeys are designed to converge on the **same final aircraft state**:

| Destination | Teleport places you at | Taxi guidance ends with |
|---|---|---|
| Runway | 20 m back from the threshold, on the centerline, heading = runway heading, on ground (`SimConnectManager.TeleportToRunway`) | Aircraft on the runway centerline, aligned with runway heading within 1° (lineup-aligned hysteresis), `Lined up, runway X. Hold position.` announced, tone paused |
| Gate / parking | At the parking spot lat/lon, heading = gate heading, on ground (`SimConnectManager.TeleportToParkingSpot`) | Aircraft within 20 ft of the parking spot (`GATE_ARRIVAL_RADIUS_FEET`), unit-aware parking countdown announced (50/20/10 ft or 15/10/5 m per Distance units setting), gate-lineup heading tone silent at parking heading |

The "Hold position" wording on runway-aligned matches the FAA AIM 5-2-5 / ICAO Doc 4444 / EASA SERA "line up and wait" procedure — align with the centerline and remain stationary awaiting further clearance from ATC. This is the universal stop point for LUAW *and* the spot where you'd briefly stop before applying takeoff thrust under "cleared for takeoff." Either way, that's the convergence target.

**Parking-listing parity with the gate-teleport dialog.** The taxi-assist form's parking dropdown is built from `Services/ParkingSpotSource.GetSelectableGates(...)` — the same resolution the gate-teleport dialog uses, and the SELECTABLE half of the seam whose NAMING half (`GetNamedSpots`) feeds the graph builds and the SayIntentions parked-at-the-right-stand check; the two shapes deliberately return different lists but agree on every stand's name (see "One name for a stand" below) — and labels each entry with `ParkingSpot.ToString()` (which expands to e.g. `"P 21 - Ramp GA Large (Jetway)"`). Earlier the listing was driven off graph nodes that happened to be tagged with a `ParkingName` during graph build, which silently dropped any parking spot whose lat/lon didn't have a nearby graph node — common in third-party scenery (Colombo, KORD payware, etc.) whose taxi-path data lags the parking layout. A pilot given "Parking 21" by ATC would see "Parking 21" in the gate-teleport dialog but NOT in the taxi-assist form. Now the same set of entries appears in both. Each parking spot's actual lat/lon is the lineup convergence target; routing endpoint is the nearest graph node within 100 m (the `MAX_PARKING_TO_GRAPH_M` cap). Beyond that there's no realistic taxi path to reach it, but the spot is not dropped: it stays listed with ` (no taxi route)` appended to its label, and Calculate refuses it out loud — "No taxi route to <stand>. This stand can't be reached by the taxi network."

### Taxiway connectivity in the route form

`TaxiAssistForm`'s name box, after a Via, Left onto or Right onto step (`ClearanceNameLists.Taxiways`, from `StepNameItems`), lists **every named taxiway at the airport**, with the taxiways heuristically connected to that step's taxiway at the top (sorted by aircraft distance) and the rest alphabetically below; the Cross step's list puts the runways first, the ones that taxiway crosses at the top. (Until the step list of 2026-11 this was the "Add Taxiway" dropdown of each new row.) The connectivity heuristic is `TaxiGraph.GetConnectedTaxiwayNames(taxiwayName)`, which counts **named-taxiway crossings** (transitions between distinct named taxiways) rather than raw graph hops — walking along the seed taxiway and through unnamed connectors is free; only crossing into a different named taxiway counts toward the budget (`maxCrossings = 2`).

Why crossings, not hops: at KSFO, M5 connects to M1 via 4–6 unnamed connector segments. The previous 4-hop BFS would visit those connector nodes and exhaust its budget before encountering any M1 edge, hiding M1 from the dropdown entirely. The crossings-based metric mirrors how ATC clearances read — "M5 M1 A L" is 3 crossings end-to-end regardless of how many short connectors physically lie between them.

Why also list non-connected taxiways: occasional ATC clearances skip a taxiway the heuristic doesn't surface, and rare scenery has graph quirks our metric misses. Showing the full airport list as a fallback ensures the user can always match what ATC said. The router's constrained-path logic and `FindRunwayBridge` resolve the actual route from any pair of selections — picking a non-connected taxiway just means the router does more work, never that the route silently fails. `GetReachableTaxiwayNames(taxiwayName, maxCrossings)` is public for callers wanting a different budget; `GetAllTaxiwayNames()` provides the full list.

### Navdata coverage caveat (sparse extractions)

`navdatareader` builds taxi_path data from the user's installed scenery. **MSFS 2024's vanilla scenery has measurably sparser taxi_path coverage at some airports than MSFS 2020.** Example at KPHX: fs2020.sqlite has 3939 taxi_path rows and 121 named taxiways; the same DB schema built from MSFS 2024 has only 845 rows and 112 names — taxiway "O" exists in the 2020 build but is absent from the 2024 build. A user whose ATC clearance names a taxiway that isn't in their DB cannot route through it; the form lists every named taxiway the DB knows about, but it cannot invent one. Workaround: rebuild navdata after a sim or scenery update, or use the FS2020 navdata if the airport is known to be richer there. Schemas are 100% identical between fs2020 and fs2024 builds (same atools / Navdatareader version), so swapping DBs is a drop-in operation through `DatabasePathResolver.ResolveExistingDatabasePath(simVer)`.

### Runway crossings and entries

> **⚠ THE DERIVED-CONSTANT TRIPWIRE — read before changing any tolerance in this area or the
> landing rollout.** Several rollout constants are **arithmetic consequences** of two margins, and
> nothing in the code, the compiler or the tests links them:
>
> | Constant | Where | Derived from |
> |---|---|---|
> | `RolloutExitGate.VacatedShortAlongTrackFeet` = 350 | `RolloutExitGate.cs` | the exact **5 m** gap between the exit-node corridor (`halfWidth + HandoffReachMarginM`, 15 m) and the pavement boundary (`halfWidth + RunwayClearMarginM`, 10 m) |
> | `RolloutExitGate.EarlyVacateMaxPassedFeet` = 1400 | `RolloutExitGate.cs` | same gap |
> | the 25 m corridor clamp (`HandoffReachDefaultHalfWidthM`) | handoff reachability | same gap |
> | `RolloutExitGate.RunwayClearMarginM` = 10 | `RolloutExitGate.cs` | the codebase's ONE definition of "off the runway" |
> | `RolloutExitGate.DefaultRunwayWidthFeet` = 200 | `RolloutExitGate.cs` | fallback half-width, **different** from `RunwayShape.DefaultHalfWidthMeters` (75 ft) |
>
> Change a half-width or either margin and those three numbers silently stop being derived. There is
> no compile error, and the boundary tests keep passing because they pin the *old* arithmetic.
> `RunwayVacateResolver` additionally keeps its **own** copy of the 75 ft default and its own
> `SameRunwayLateralM = 30.0`, the latter calibrated against the residual scatter left by
> `TaxiGraph.SnapStartToRunwayCenterline` — so loosening the snap invalidates it too. **Re-derive all
> five before touching any of them, and say so in the commit message.**
>
> **⚠ TWO THINGS IN THIS AREA WERE MEASURED AND DELIBERATELY LEFT ALONE. Do not "fix" either.**
>
> 1. **The narrow lateral band is correct.** It was reported that replacing the fixed 75 ft default
>    with the runway table's real half-width loses off-centreline detection (at 8 m off, 53 of 419
>    runways missed against the old behaviour). Measurement refutes it: the nearest off-runway graph
>    node sits **3.2 m** from a runway centreline at p0 and **5.1 m** at p1 (re-measured on a 2026-09
>    fs2024 build: 4.2 m and 5.8 m over 381 runways), and at SC99 a taxiway node is **4.2 m** from
>    the centreline of a runway whose half-width is **4.0 m**. There is no headroom to widen the band
>    without claiming the adjacent taxiway, and 42,661 of 48,321 runways are narrower than 150 ft, so
>    the strict real-width test is right for most of the database.
>    `RunwayShape.MaxPlausibleHalfWidthMeters` does not disturb this — it only narrows a half-width
>    computed from a MALFORMED `runway.width` row (over 400 ft) and never widens a band.
> 2. **`RouteProgressMeters` returning `0.0` for both "at the route start" and "not near this route"**
>    reads like a bug and is not. The 30 m `RouteJoinMaxCrossTrackMetres` bound exists so that an
>    aircraft stopped at the KORD 04L hold line, 90 m beside a route that starts along the runway, is
>    still treated as the route's first point and keeps its start hold. The "fabricated start holds"
>    originally measured came from displacing the aircraft perpendicular to its own route by up to
>    1,500 m, which production cannot produce because the route is built from the aircraft's position.
>    Separating the two meanings would undo the KORD guard. If you touch it, keep the prepend
>    behaviour identical and change only the naming.

FAA AIM 4-3-18 and ICAO Doc 4444 require an aircraft to hold short of every runway it crosses, with an explicit clearance for each. Guidance holds before every runway a route **crosses or enters**, reports every one of them, and places each stop off the pavement. The rules live in pure code — `Navigation/RunwayShape`, `Navigation/RunwayRouteClassifier`, `Navigation/RouteRunwayCrossings` — pinned by `RunwayShapeTests`, `RunwayRouteClassifierTests`, `RunwayHoldPlacementTests`, `RunwayEventDescriptionTests` and `RunwayMembershipTests`.

**One adoption seam.** A route becomes the live route only through `TaxiGuidanceManager.AdoptRoute`, which runs `ApplyAutoHoldShortPasses` (the pass, its `Route crossings:` log line and then `ClearedCrossingHolds.Apply` for the crossings the pilot is cleared for, below) and then assigns `_route`. `LoadRoute` adopts with phase `load`; `TryRecalculateRoute` adopts with phase `recalc`, **below** its no-op guard, so a discarded recalc neither re-tags a route nobody adopts nor logs a line claiming it did. Before 2026-09 only `LoadRoute` ran the pass, and a recalculation silently produced a route with no crossing holds (PHNL 2026-09-03: 26R, 04L and 04R were tagged at build time, a recalc 88 s later dropped all three, and the aircraft crossed them at 13-19 kt with no callout). Adopt a route there and nowhere else: other paths may clear `_route` to null, but only `AdoptRoute` installs one ([HLD-4]).

**Where a runway is: `RunwayShape`.** Every on-the-runway question reads one accessor, and there is **ONE shape per centreline**, memoised in a weak-keyed table (PR #238 §8b). `RunwayShape.For` runs per runway per classification, per passage for `otherRunways`, per NODE per runway in `IsOnAnyRunway`, per runway per Where-Am-I keypress and once per hold node per candidate runway in `TaxiGraph.Build`'s naming pass — and it used to ALLOCATE TWICE per call, because the pavement-usable test built a throwaway shape purely to reuse `Project` and the verdict then threw it away and built a second. Measured over 300 fs2024 airports, the 171,254 `For` calls of an `IsOnAnyRunway` sweep fell from **48 ms to 9 ms** and from 342,508 allocations to 408. A centreline is immutable once `ApplyPavement` has run (nothing writes those fields elsewhere, and that pass runs before the graph is published), the table's weak keys mean a graph that goes away takes its shapes with it — no cache to invalidate on a database switch — and concurrent callers need no lock. Do not inline a second copy of the projection math instead:


- The runway-table **pavement** ends (`Pavement1` is the end named `Name1`) when they are a sound line for this centerline — all four coordinates finite, neither end (0, 0), at least 1 m long, and both of the centerline's own start rows within half-width + 10 m of the pavement axis. The last test rejects a heading-pass mis-pair that handed a centerline another runway's pavement (EDVQ: 09R/27L was given 09C/27C's); name-swapped rows (AYCH) sit on the axis and pass.
- Otherwise the **start rows** (`Lat1..Lon2`). They come from the navdata `start` table and `SnapStartToRunwayCenterline` repairs them only laterally, so at a displaced threshold they sit far inside the pavement — OMDB 12R's row is 761 m in, and taxiways K5, K6, K7 and M8 cross in that band, where the old start-row test placed no hold at all.
- Half-width: the runway's own width when the pavement is used, the start rows' 75 ft default otherwise; a non-positive value falls back to 22.86 m.
- The **extent** along the runway envelopes the pavement ends and both start rows. The start-row line is NOT contained in the pavement line: a displaced threshold legitimately puts a row outboard of the pavement end, and sub-metre offsets move nodes across the line. **Nothing bounds that envelope, so the rows reaching it are repaired instead** (`TaxiGraph.PullOutboardStartRowOntoPavement`, PR #238 §4): a row more than `MaxOutboardStartRowMetres` (100 m) outboard is slid back along the axis onto the nearer pavement end, keeping its lateral offset. Measured over 812 start rows at 300 fs2024 airports, exactly THREE sat outboard at all — 29.5 m (URWW 05, legitimate and untouched), 471.2 m (KSAW 01) and 799.9 m (LIMC 17L) — and at LIMC that 800 m band claimed three graph nodes on **taxiway AB**: Where-Am-I answered *"Runway 17L"* on a taxiway, `TryGetRunwayAtPosition` seeded takeoff assist there, `RunwayUnder` silently skipped a start hold, and `IsOnAnyRunway` barred those nodes from ever being a hold stop. After the repair: 1 outboard row, 0 claimed nodes, no centreline lost and still 0 detection misses at every start row.
  - The repair is UPSTREAM, where the row enters the graph, because runway-destination lineup anchors on the `start` table and at LIMC 17L the lineup target IS that bogus row — capping the extent could make the lineup point "not on the runway" and break the reach test for that runway. Pulled back, the row becomes the pavement threshold, which is where a 17L departure actually begins.
  - ⚠ It is NOT part of `SnapStartToRunwayCenterline`, which only ever repairs the LATERAL error. Widening THAT into an along-track relocator once projected name-swapped rows onto their named runway, put both of an airport's rows at midfield, failed the 200 m separation test and cost AYCH the centreline it had. A name-swapped row sits AT the other end, i.e. inside the pavement, so it is not outboard and the repair never touches it.
- Projection: equirectangular from end 1, 111,132 m per degree of latitude, cos(mid-latitude) for longitude; `along` unclamped, `lateral` signed.
- **Two sideways thresholds, deliberately different.** ON the runway is `|lateral| <= halfWidth` inside the extent (classification). CLEAR of the runway is `|lateral| > halfWidth + RolloutExitGate.RunwayClearMarginM` (10 m, the codebase's one definition of "off the runway") and decides where a stop may go. Detecting with the margin would hide a real crossing for a route starting just outside the edge (the KATL shape: 25.7 m out on a 150 ft runway, then across).
- **CLEAR is EXTENT-AWARE** (`IsClearOfAt`, PR #238 §3): off the runway means outside the extent OR beyond the lateral band — the exact complement of `ContainsAlongLateral`, which the lateral-only `IsClearOf` was not. A node BEYOND a runway's along-track extent but near its axis used to be neither "on the runway" nor "clear of" it, so hold placement stepped over it and every node behind it and fell through to a **start hold**: *"Stop. Hold short of runway 09"* before moving, hundreds of metres from the real hold line, with no hold where the route actually meets the pavement. Trigger shape: a taxiway running off the end of a runway on or near its extended centreline — a turnpad lead-in, or any approach to a crossing from beyond the end. Measured on 1,649 fs2024 routes, the repair turned **23 of 31 start holds** into a real stop at the node where the route meets the runway, and the number of stops placed on any runway's pavement stayed **0**.
- ⚠ The two walks keep DIFFERENT lateral margins and that is an owner ruling, not an oversight. The scenery-hold-line walk (1) passes margin **0** — the bare half-width — so a painted line hugging the pavement edge is still usable: measured, SC99's line is 7.2 m out on a 4.0 m half-width, and tightening it to the clear margin would reject real hold lines. The fallback walk (2), which invents a stop of its own, passes the full `RunwayClearMarginM`. So a SCENERY hold line may sit inside the 10 m margin; a stop this code chooses for itself may not.
- End naming (`NameAt`): the end nearer the point along the runway — in a plane exactly the closer-end rule — on the effective ends, with an empty name falling back to the other.

**Entry or crossing: `RunwayRouteClassifier`.** Each runway is judged on its own over the route's node list. A node is ON the runway, or CLEAR with a side (the sign of `lateral`; a clear node exactly on the extended axis beyond the extent has none). Onto the runway from a clear node and back off the SAME side is an ENTRY — as is a route that ends on the runway; off the OTHER side is a CROSSING; a route that starts on the runway and leaves meets nothing. Two clear nodes on opposite sides with no node on the pavement between them (one edge spanning the runway: KBOS taxiway C over 04L, both nodes about 35 m out) is a crossing when that stretch meets the centerline inside the extent, and nothing when it passes a runway end (the hold pass alone counts that as a crossing when it runs between the runway's own hold lines: the next paragraph). This replaced a strict per-edge segment intersection whose verdict at a node on or centimetres from the line was decided by float placement: it lost crossings through a node exactly on a north-south centerline (P19, KBDN), invented crossings for edges lying along a runway (ESMX, routes starting on the runway) and at end-of-runway exits whose junction sits centimetres over the line (KORD 10R W5), and let one runway's first match hide another's at an intersection (KBDR). Accepted simplification: a route leaving a runway off its very end, where lateral is near zero, may read as entry or crossing by a hair — both get the same hold and both trip the landing guard; only the spoken word differs.

**A runway passed round its end, between its hold lines** (2026-12-05, owner ruling; [HLD-27] and [HLD-28], in full in [invariants/runway-end-crossings.md](invariants/runway-end-crossings.md)). KBOS taxiway N meets the extended centerline of 15L/33R 27 m beyond the pavement end, between two hold nodes named "runway 15L at N". The pilot needs a clearance to pass the near line, so the hold pass counts it as a crossing: called with `holdLineEndCrossings`, the classifier adds one Crossing passage (`AddHoldLineEndCrossings`) for two consecutive hold lines of the runway on the route that stand on opposite sides of it, each within 150 m of its centerline, the near one at most 150 m of route before the stretch that changes side and the far one at most 150 m after it, with no node on the pavement between them. Its entry is the last node before the change of side and it has no node on the runway, so `ResolveHoldStop` below walks back from there to the near line, and for such a passage holds there or not at all: the stop its second walk would invent lies between the two lines. The evidence is the two lines, never a distance beyond the end: over the whole fs2024 navdata the taxiways that pass an end between such lines do so anywhere from 0 to 150 m out (298 runway ends at 247 airports), with no gap for a threshold. Only `InsertRunwayHoldShorts` and `ApplyUserRunwayHold` ask; the router, the landing guard, the route start and the briefing (which runs `InsertRunwayHoldShorts` with it off) keep the pavement-only reading. What the pilot hears at KBOS: *"… crossing runways 15R at N, 15L at N and 22R at N."*, *"Hold short runway 15L at N in 120 metres."*, *"Stop. Hold short of runway 15L at N. Press continue when cleared."*, and at the far line *"Passing the runway 15L at N hold line."*, as at the far line of any crossing. Where the incursion guard speaks of the near line after Continue it says *"Crossing runway 15L at N."*, never "Passing the … hold line.": the stop of an end crossing is the line of a crossing (`PlannedLineIsACrossing`, [HLD-29]; measured at OIII, *"Continuing. Crossing runway 29R."*).

**Where the hold goes: `RouteRunwayCrossings.ResolveHoldStop`.** From the first node on the runway (for a spanning edge, the last clear node) back toward the route start:

1. the first scenery hold node (HS/HSND/IHS/IHSND) within `CrossingHoldLookbackMetres` (150 m) whose name names this runway, its reciprocal or no runway, and which is off the pavement — off by the BARE half-width (see the margin note above), and off by the EXTENT too, so an on-axis hold line beyond the runway end is a real hold line and no longer reads as a node on the pavement. A hold node on the pavement is skipped; one naming a different runway ends this search (EGKK C northbound across 26R: the line behind it is 26L's);
2. otherwise the nearest node at or before the entry that is **clear** of the runway. LEBL 24R via D5 once held 21 m from the centerline of a 60 m runway — 9 m inside the edge, with the painted line 105 m back — and EGKK C's crossing was held on the centerline through a node named for the other runway;
3. otherwise the route's start node: a **start hold** (below).

**Never on any runway.** A stop is never placed on the pavement of ANY runway. A walk that meets another runway's pavement may only end at the stop already placed for that runway, which is shared and names both, or it places none. (LEBL: 20's stop once landed on 06L/24R, 38 m before 20.) One stop can then cover both runways even when the second is some distance beyond the first: the pilot needs clearance for both before entering the first.

**A start hold is one of those already-placed stops.** It tags no segment — it lives on `TaxiRoute.StartHoldRunway` — so `IsExistingStop`, which reads `segments[nodeIndex - 1]`, is false at node 0 by construction and could not see it. `ResolveHoldStop` therefore takes a `startHoldPlaced` flag and treats node 0 as carrying a stop. Without it a route that started held for runway A and then crossed B beyond it latched `crossedOther` on A's pavement, found nothing to share, returned -1, and left B with **no hold and no stop at all**: the pilot heard only *"hold short of runway A"*, pressed Continue, and crossed both. The start hold sits before every node on the route, so sharing it is always safe, and its label then names both ("runway 09 and runway 01"). The same-runway guard is untouched — a second passage of the runway whose own pavement the walk meets still returns -1 and is reported unheld, because that stop is on the far side of the pavement it must stop before.

Neither walk passes a segment that is already a hold-short; reaching one before a clear node shares that stop, whose label then names both runways in route order ("runway 06 and runway 29"). The one exception is an existing stop on another runway's pavement (in practice a pilot's "end of taxiway" stop, until that stop was removed on 2026-11-29 with the last of the taxiway rows; the exception stays in `ResolveHoldStop`): like every node there it is never a stop for this runway, so the walk passes it and may still share a stop behind it. Neither walk passes back over an earlier stretch of the same runway: when the route crosses or enters a runway again and no node since it last left that runway is clear of it, the second event gets NO stop — it is reported (summary, `unheld=` in the log) but never placed inside the 10 m margin, and never borrows the stop before the first crossing, which would send the aircraft back across the runway without a hold. Every candidate is at or before the runway and off its pavement, so a stop can only move EARLIER than the old "segment before the crossing edge" — do not "improve" this into a search that can move it forward. The first qualifying hold node is the one nearest the runway, the full-length hold of a normal clearance; the CAT III / ILS preference stays a destination-runway opt-in and does not apply. Only navdata HS/HSND markers are used — not the banned OSM `holding_position` sharpening.

**The automatic pass (`InsertRunwayHoldShorts`)** classifies the adopted route against every centerline, places one hold per event, and records every event on `TaxiRoute.RunwayEvents` (kind, designator, held or not):

- On the destination strip only the route's own ARRIVAL (an entry that ends on it) is skipped. Every other entry or crossing of that strip is held and announced under the designator the pilot selected. Do not restore a blanket name-equality skip: a crossing is named after whichever end is nearer it, and that skip dropped genuine crossings of the active runway (2026-08-24).
- Two crossings of the same runway are two events with two holds (KSFO 2026-07-01: the only route onto Q re-crossed 28R).
- A stop the aircraft has already rolled more than 10 m past, measured along the route from the aircraft's position (`RouteRunwayCrossings.RouteProgressMeters`), is recorded as not held and not placed: a recalculated route is built from the live position, and "Stop. Hold short of runway 26R" to an aircraft already cleared onto 26R is a stop in the worst possible place. It is never judged by projecting onto a hold segment's own axis, which dropped holds far ahead of an aircraft still at its stand (EHAM 18L at E10, 1,448 m away). The measurement counts only within 30 m of the route (`RouteJoinMaxCrossTrackMetres`): an aircraft further away has not joined it, so nothing on it is passed. Without that bound an aircraft stopped at the KORD 04L hold line on G, 90 m beside a route that starts along the runway, read as 27 m along it and lost its start hold.
- Labels (`ComposeCrossingLabel`): a DB name for THIS pavement is kept, a bare holding-point name gains the runway ("runway 15R at N"), a name for a different pavement is corrected. Until 2026-11-29 a user "end of taxiway" label was never touched ([HLD-2], retired with that stop); `ComposeCrossingLabel` no longer checks for one.
- **Compass-point designators are read.** fs2024 carries 204 runway ends named N/S/E/W/NE/NW/SE/SW, at 21 airports that also have taxi paths, so they reach the taxi graph. The designator pattern matched digits only, so `ExtractRunwayDesignator` returned null for every one of them: `ComposeCrossingLabel` took its "names no runway" branch and prefixed an already-prefixed label a second time — live 3KS4 and RJSSE spoke *"Stop. Hold short of runway N at runway N."* — and a crossing of one could never be cleared, since a clearance is matched to a stop by the designator its label names. The numeric branch is matched FIRST and each compass alternative ends at a word boundary, so "runway 15R at N" still reads 15R and "runway North side" is not a designator. `Reciprocal` gains the compass pairs (N↔S, E↔W, NE↔SW, NW↔SE), which is what lets a clearance across "S" clear a stop labelled for its own other end "N".

**The start hold.** When the only stop is the route's start node, the route records `TaxiRoute.StartHoldRunway`. Whether it may is decided by the pass itself, from the aircraft's own state — there is no `allowStartHold` flag any more (PR #238 deferred finding §2): **not while the aircraft stands on or within the clear margin of any runway** (`RunwayWithinClearMargin`: half-width + `RolloutExitGate.RunwayClearMarginM`, along the axis as well as laterally — the same line walk 2 demands of a stop it invents, because a start hold IS a stop where the aircraft stands, and 4 m outside the pavement edge the tail is still over the runway), **not once it has rolled more than 10 m past the start node**, and **not on a recalculation** (`AircraftPosition.MayStartHeld`, set false by `TryRecalculateRoute` alone: that route is built from an aircraft already committed to where it is going, and a stop where it stands would land on top of "Route changed"). A landing-rollout route needs no flag: the clear margin refuses the hold while the aircraft is on or beside the pavement and the 10 m rule once it has rolled on. A ground-speed gate was tried first (PR #243) and withdrawn — the manager's speed is 0 on every fresh Calculate and live only mid-guidance, so the gate was inert exactly where it was meant to bite, and 3 kt is the codebase's "stopped" line, not a "committed" one: a pilot re-importing a clearance at 8 kt thirty metres short of a runway can still stop, and had lost the hold that told them to, while a recalc at 2-3 kt (above `OFF_ROUTE_MIN_GS_KTS`, below the gate) could still start held. `LoadRoute`'s `landingRolloutRoute` parameter only LABELS the crossings log line `phase=touchdown`.

The deleted flag was a second, differently-shaped answer to a question the pass already asks. Both landing-handoff sites computed it as `!IsWithinRolloutRunwayLaterally(lat, lon)` — lateral-only, single-runway, along-track **unbounded**, carrying a 10 m margin and a 200 ft default width — and handed it to a pass that then asked the same question through `RunwayUnder` → `RunwayShape.Contains`, which is extent-bounded, zero-margin and falls back to 75 ft. Three measured divergences on the same lat/lon in the same call chain, each **dropping** a legitimate start hold that PR #238 then announced out loud as *"with no hold short point for runway X"*: an aircraft rolled off the **far end** (short field, overrun, backtrack turnaround) is still inside the infinite strip; one 5 m outside the pavement edge is inside the 10 m margin; and on a width-less centreline the two disagree over a 7.6 m band by construction. The old plumbing also travelled bool → `"load"`/`"touchdown"` string → bool, so a fourth phase or a typo silently disabled start holds with no compile error. `StartGuidance` starts the tone paused in `HoldShort` (entered through `Taxiing`, the transition on which MainForm starts the position feed), skips "Steering guidance active", and publishes the one hold sentence (*"Stop. Hold short of runway 12R. Press continue when cleared."*) as `LastRouteStartHoldCue`. **Every caller of `StartGuidance` that leaves guidance in `Taxiing` or `HoldShort` must take it with `ConsumeStartHoldCue()` and speak it**: MainForm hands guidance no position frames while it holds (its `UpdatePosition` gate lists the per-frame states, and `HoldShort` is not one), so no later frame can. `LandingExitPlanner` starts guidance and enters the landing rollout at once, where the clear margin refuses a start hold, so it has none to speak. `TaxiAssistForm` folds it LAST into its single standstill utterance on Calculate and speaks it immediately as a Progressive leg's opening instruction. A route adopted while guidance is already running without `StartGuidance` — a landing-exit re-route — enters the hold on its first taxiing frame and speaks the sentence in that same frame, unless the aircraft is already past the start node or stands on or within the clear margin of any runway, which logs `Start hold skipped:` with the reason beside the adoption's `Route crossings:` line. Continue clears it and resumes on segment 0; a new route and `StopGuidance` clear the cue. When the form has not already folded the route-start turn cue into its utterance, that cue rides in the resume sentence (*"Continuing. Sharp turn left onto taxiway K."*) instead of interrupting "Continuing." on the next taxiing frame. The aircraft's own position counts as the route's first point, so a route whose first node is already on the runway still starts held. Calculate at a hold line often starts the route at the runway node ahead (KORD 22R at D). The aircraft is taken as the first point only while it has not already rolled past the start: one already more than 10 m along the route is on it, and prepending it would invent a crossing back to node 0. An aircraft on or within the clear margin of any runway never gets a start hold, whatever the caller.

**The pilot's own runway holds (`ApplyUserRunwayHoldShorts` → `ApplyUserRunwayHold`).** A Hold short of runway step that is a stop on the way reaches `LoadRoute` as a pick (the index of the Via step it was entered after, -1 for none, and the runway), any number per Via step (per row until the step list of 2026-11). A pick for runway X after taxiway Y binds to the FIRST run of segments tagged Y, counting repeats in the entered sequence (KBOS *"N, hold short 15R, N, hold short 22R, N"*), so a same-named taxiway continuing across the runway (KSFO D over 10R/28L) is honoured. It is honoured when the route enters or crosses X at or after that run's start, placed by the same resolver as the automatic pass (one crossing never gets two stop points), labelled as the pilot typed it (until 2026-11-29 also over the pilot's own "end of taxiway" stop, which the automatic pass never relabelled; that stop and the check went together), and can start held. **An honoured pick also carries its own `TaxiRouteRunwayEvent`** (`ApplyUserRunwayHold`'s `placed`), merged back in by `AdoptRoute` after the automatic pass — which OWNS the event list and resets it — through `MergeUserPickEvents`, de-duplicated by runway (either end) AND kind so a passage that pass did record is not counted twice. Without it a pick on the DESTINATION STRIP was named nowhere at all: the automatic pass skips the route's own arrival, `DescribeRunwayEvents` then said nothing, and `CountNonRunwayHoldShorts` skipped it too because its label DOES name a runway — so a pilot who picked *"hold short of runway 04R"* on a route to 04R heard no mention of it in the summary and was then stopped by a hold they were never told about (PR #238 §7). The destination-strip skip itself is untouched: it has its own incident history (a blanket same-runway skip once dropped genuine mid-route crossings of the active runway, 2026-08-24) and still skips ONLY the route's own final arrival. A pick the route does not meet after its own taxiway's run, or with no taxiway of its own, is looked for along the whole route (steps are placed by the route, not by their place in the list: a hold short said last can lie mid-route). The "requested hold-short(s) could not be set" note names each pick the route does not enter or cross at all ("runway X (the route does not cross it)") and each pick with no safe place to stop ("runway X (no safe place to hold short after taxiway Y)", or "(no safe place to hold short)" for one found along the whole route rather than its taxiway's run: the stop is already passed, there is no clear node or existing stop before the runway, or the start hold is refused — the aircraft stands on or within the clear margin of a runway, has rolled more than 10 m along the route, or the route is a recalculation; never a speed rule, HLD-10). The picks run before the automatic pass, which shares a stop they resolved to.

**A pick with a place** (2026-11-27: "hold short of runway 27L at B", the step's At box; `Navigation.RunwayHoldPick(Runway, At, AtNodeId)`, from `ClearancePlan.RunwayHoldPicks()`, the At and node exactly as a Cross step carries them). The place decides, along the whole route; the Via step's run is only tried first. `ApplyUserRunwayHold(..., at:, atNodeId:)` runs the automatic pass on a copy of the route's stops (`PassageAtPlace`, `StopsCopy`; the real route is never touched), asks the matcher Cross uses for that runway's event at the place (`ClearedCrossingHolds.EventAtPlace`, extracted from `ClearedCrossingHolds.Apply`, so there is one copy of the rule: a holding point's node over the whole list before any name, between the stop and the reach or at most 200 m before the stop with no other runway event between; then a name, the event's location or the stop segment's taxiway) and maps the event back to its passage by the reach node, so a runway crossed at P and then at Q is held at Q for "at Q", never at P. The match is placed through the same `PlaceHold`/`ResolveHoldStop` path as any pick ([HLD-20]), so a painted holding point further out than the scenery hold line stops at the scenery line (owner ruling, 2026-11-27, [HLD-15]: stopping at the point would give that crossing a second stop); to stop at the point, the pilot picks it in Hold short of directly. A route that meets the runway only elsewhere gives `UserRunwayHoldResult.NotAtPlace`: no stop of its own, never deferred, never retried from the route's start, and `RouteRunwayCrossings.NotMetAt` ("Runway 27L is not met at B. You will be stopped where the route meets it."; "... is not met there. ..." with no name, which the window never produces) is added to the route's hold-short warning (`PickWarning`, so `LastRouteHoldShortWarning` and the must-hear text), the automatic pass stopping the pilot where the route meets it. A runway never met at all is `NotOnRoute`, as before. A deferred pick keeps its place (`DeferredRunwayPick.At`/`AtNodeId`), and a recalculation carries each pick whole (`ClearanceProgressState.CarriedOver<T>`, a pick known by its runway through `RunwayHoldPick.ToString()`; `PlacedStop.Entered<TRunway>`). With no place every path is the old one. A taxiway place is matched as entered, not alias-resolved, as Cross's is. Pinned by `RunwayHoldPickAtPlaceTests`; VirtualPilot passes picks with no place (`HoldPickList()`), so its runs are unchanged.

**One Continue per runway at a shared stop** (`Navigation/RunwayHoldStages`, PR #238 §6). When two runways resolve to the SAME stop the label merges (*"runway 09 and runway 01"*) and one segment is tagged — and guidance has exactly one `HoldShort` state and one `ContinuePastHoldShort` per stop point, so a single Continue used to authorise crossing BOTH, against this manager's own stated rule that explicit crossing clearance is required for EACH runway (controllers issue them one at a time, and an aircraft must have crossed the previous runway before the next clearance is issued). The stop now holds a LIST of designators, read from its own LABEL rather than carried as a second list on the route: the label is already the one place the merge is recorded, it survives every route mutation that preserves the stop, and deriving it keeps the new state to one index in the manager. The hold sentence names every runway as it always has and ends *"Press continue when cleared for runway 09."*; that press answers *"Runway 09 cleared. Still holding. Press continue when cleared for runway 01."* and the aircraft does **not** move — the state stays `HoldShort` and the tone stays paused, which is why the wording is "Still holding" and not "Continuing". The last press resumes exactly as before. Reciprocal designators are folded (both ends of one pavement are one runway and one clearance), and a single-runway stop takes the unchanged path byte for byte — `RunwayHoldStages.From` returns an empty list. ⚠ NOT applied at the DESTINATION hold: a Continue there is a lineup or takeoff clearance handing over to the lineup state machine, a different meaning from a crossing clearance, so a destination stop that also guards another runway keeps its single press — a deliberate limit, recorded rather than guessed at. Measured frequency: 0 of 2,518 sampled fs2024 routes produced a start hold naming more than one runway, and shared segment stops are likewise rare.

**Cleared crossings** (`Navigation/ClearedCrossingHolds`, stage 2 of the Taxi UI Redesign, 2026-11). Their rules are in `.claude/rules/cleared-crossings.md` ([CLR-1] to [CLR-3]; full text in [invariants/cleared-crossings.md](invariants/cleared-crossings.md)). That file loads on `ClearedCrossingHolds.cs`, `TaxiRoute.cs` and the `ClearedCrossing*` tests, and its three lines are mirrored word for word into `taxi-manager-call-sites.md` for `TaxiGuidanceManager.cs` (since merging main on 2026-11-27, when main's `hold-abeam.md` took that file past its rule budget; `hold-abeam.md`'s two lines are mirrored the same way into `steering-manager-call-sites.md`), but NOT on `TaxiGuidanceManager.Routing.cs`, which has no room left in its rule budget (CLAUDE.md's "Where things live" row has listed it since 2026-11-30; before, there was no room there either): read it before changing the call sites in `Routing.cs` named below. The pass above still places a stop before every runway; then `ApplyAutoHoldShortPasses` calls `ClearedCrossingHolds.Apply`, which takes a stop off for ONE crossing at ONE place. It replaced the Progressive strip (`StripClearedCrossing`), which deleted every stop naming only the cleared runway and that runway's events, so an "after crossing runway" crossing was rolled over with no countdown and no line.

- **What clears a crossing.** A crossing the pilot entered: `LoadRoute(..., clearedCrossings:)`, one per Cross runway step in the step list (`ClearancePlanner.Build`; until the step list of 2026-11, only the Progressive "After crossing runway" terminator), as `ClearedCrossing(runway, At: <the At box's holding point's name, else its taxiway>, AtNodeId: <that holding point's node>, SeqIndex: <the Via step it follows>)`, never one for a crossing already made (the trim's pinned end, [RTE-40]); and the Continue key, whose early press and paired double press call `ClearAt` directly. Nothing else: not a runway name, the SayIntentions fill, a default, or a recalculation ([CLR-1]).
- **Matching.** Every crossing of that runway (either end) not yet cleared, passed ones and ones held by the pilot's own stop included, in route order by where the route reaches the runway (`TaxiRouteRunwayEvent.ReachNodeIndex`, recorded by the pass and by a user pick beside `StopNodeIndex`). A bare request takes the first; with `At`, the first whose event location or stop taxiway is it; with `AtNodeId`, tried over the whole list before any name, the first whose route from its stop node to where it reaches the runway (both included) passes it, or the first crossing whose stop lies at most 200 m along the route after it with no other runway event between (a CAT II/III line further out than the stop; never one at another stub); with a clearance row (`SeqIndex`, the Via step the Cross step follows), those reached on or after that row's run first. The match is cleared when its stop's label names the runway, or marked cleared when it has no stop (#355's decision 3); one already passed, or shared with the pilot's own taxiway or holding-point hold (`"runway 09 at taxiway W"`, refused by `CanClearLabel`, whose `PilotStopLabels` are "taxiway " and "holding point "; "end of taxiway " too until that stop was removed, 2026-11-29), keeps the request: nothing is cleared, and a later (or earlier) crossing of that runway is never cleared in its place. What could not be cleared is said, in the summary and the must-hear list beside the Turn pick note (`WarningFor`, `LastClearedCrossingWarning`): *"The route does not cross runway 04L."*, *"Runway 04L is not crossed at C. It is not cleared; you will be stopped there."* (a holding point by its name, *"... is not crossed at B3. ..."*; *"... is not crossed there. ..."* only with no name).
- **A Cross step met at the runway's hold line** (2026-11-28, built for KBOS: "cross runway 15L, continue via N" to 22R; N passes beyond 15L's end, past its hold lines, never onto its pavement. Since 2026-12-05 that route CROSSES 15L, between its two hold lines ([HLD-27]), and the step clears it like any crossing; this path stays for a line the route passes on one side only, such as an approach-area line, KDTW F). A request `Apply` finds no crossing of is tried against the route's hold lines by `ClearedCrossingHolds.HoldLinePassed`: the first segment `ToNode` (never the route's start node) of type HoldShort or ILSHoldShort whose `HoldShortName` has a part naming the runway first (either end), with `AtNodeId` only that node, else with an `At` only a part whose place after " at " is it. It lands in `Outcome.PastHoldLine` (`PastHoldLineMatch`: the request with no stop, the line's node as the reach, the node before it as the near node, and the label), never in `Applied` or `_clearedCrossings`; no stop is added or removed. A route that crosses or enters the runway (an event of that runway of either kind) never matches, and the route's last node never counts (the destination hold, or a leg's end). On a Calculate the manager keeps the matches in `_pastHoldLines` (a recalculation keeps those whose node is on the new route; a refused Calculate restores them), and `DescribeClearedCrossings` adds `ClearedCrossingCallouts.PastHoldLineAtCalculate` after the cleared sentences: *"Past the runway 15L at N hold line."* (the label's own text), in place of "The route does not cross runway 15L.". At the line the incursion watch still says *"Passing the runway 15L at N hold line."*: a line not followed by runway pavement is never called a crossing ([HLD-14], from an approach-area line at KDTW F), and nothing is said as cleared. `UseNoStopCrossingsPassed` uses the match up once the cursor reaches the line (`WithoutPassedNoStop`, by `ReachNodeId`), so the step leaves the Clearance list like a crossing made. A request with neither a crossing nor such a line stays in `NotOnRoute`: "The route does not cross" is still said.
- **Cleared, not deleted.** `ClearAt` keeps the stop's label as placed (`TaxiRouteSegment.PlacedHoldLabel`, `TaxiRoute.PlacedStartHoldLabel`), adds the runway to `ClearedRunways` (`StartHoldClearedRunways`), and marks the event `Cleared` while it stays `Held`; with no runway left the segment stops being a hold short. A shared stop loses only the named runway and holds for the other ([HLD-11]). The summary and "Route changed" say *"cleared across runway 04L at C"* and the unheld warning skips it. `RestoreAt` and `RestoreStartHold` put everything back, keeping any runway a pick retried after the clearing (`RetryDeferredRunwayPicks`) added to the stop (`RestoredLabel`: the placed label's parts, then each part the current label adds), so that runway is still staged and named.
- **Guidance.** A fully cleared stop is counted down on the hold-short countdown's three latches, along the route like any stop (`RouteAhead.NextCountdownStop`; until 2026-11-27 only while it was the current segment), in its own words (`CountsDownAsCleared`, `ClearedCrossingCallouts.Approach`: *"Runway 04L at C in 120 metres, cleared to cross."*, then the distance alone; no "Slow down", no "Stop", no stopped-in-zone line; a leg end on the same segment speaks its own countdown instead). Its line is said wherever the cursor passes it, `AdvanceSegment` and `AdvanceToNearestSegment`'s jump ([STR-5]), by `PassClearedLine` (*"Crossing runway 04L at C."*), which latches the incursion watch off for that node, uses the crossing up and starts the three latches fresh, so a stale "Slow down" latch never reaches a leg end's arrival test. A route starting at a fully cleared start hold never holds and says the line once as the aircraft starts across (`AnnounceClearedStartCrossing`, `HasStartedAcross`: 2 kt or 10 m). The Continue that releases a partly cleared stop names its whole placed label straight after "Continuing." (*"Continuing. Crossing runway 09 and runway 01. Taxiway K."*, `ClearedPartOfReleasedStop`).
- **Used once, at its place** ([CLR-2]). `_clearedCrossings` holds each applied crossing with its stop node (`ClearedCrossing.StopNodeId`), the node where the route reaches the runway (`ReachNodeId`) and who cleared it (`Origin`: `ClearedBy.Clearance` or `ClearedBy.Continue`); a crossing with no stop is used once the cursor reaches its reach node (`WithoutPassedNoStop`, `UseNoStopCrossingsPassed`). The list is replaced, never mutated in place (LoadRoute's refusal snapshot and rollback hold it, [RTE-29]), and emptied by `StopGuidance` and the rollout reset. A recalculation clears again only the stop at that node; a crossing of the runway elsewhere is a stop again and "Route changed" says *"Runway 09L is a stop again."* (`DroppedOnRecalculation`; a crossing only, not an entry). The [RTE-22] exception: a same-named recalculation is adopted when a cleared stop still ahead is not on it (`clearedStopMoves` in `TryRecalculateRoute`). A taxiway stop that splits a segment shifts every event's `StopNodeIndex` and `ReachNodeIndex` after it (`TaxiwayHoldPlacement.ShiftEventsAfterSplit`, from `PlaceTaxiwayHoldStop`, [TWH-2]).
- **Continue before the line** ([CLR-3]). While taxiing, `ContinuePastHoldShort` clears the stop the countdown has named, its next stop along the route (`ClearedCrossingHolds.EarlyContinueStop`: a countdown latch set for that stop's node; the current segment's stop until 2026-11-27, so a press after a call said several short pieces before the hold did nothing), when `ClearedCrossingHolds.CanClearEarly` allows: it is a hold short naming a runway, and it is not the route's last segment. It clears the label's first runway through `ClearAt`, records it with its node (`WithCrossing`), and says *"Cleared across runway 22R. No stop."* or *"Cleared across runway 09. Still holding short of runway 01."*; a fully cleared stop keeps its approach latches set (only its line is still said). A stop `ClearAt` refuses, a press before the countdown and a press while a paired offer waits for its window do nothing and say nothing; so does a press within `PairedCrossingHoldWindow.MinDelaySeconds` (2 s) of the Continue that resumed taxiing (`PairedCrossingHoldWindow.IgnoresEarlyContinue` on `_continueResumedAt`, stamped on `SimClock` at that resume, forgotten by `LoadRoute`; owner, 2026-11-25: "Ignore it"), logged only: a quick double press at a hold otherwise cleared the next runway's stop, whose countdown, under about 90 m ahead, latches in the first frame after the resume. A press after the delay works as before, and the paired double-Continue, tried first, is unchanged. The paired double-Continue clears its stop through `ClearAt` too, and its offer scan stops at a stop `CanClearLabel` refuses.
- **The Hold short key** ([CLR-3]; Input Alt+Y, `HotkeyAction.TaxiHoldShort` → `HoldShortOfNextClearedRunway`, decided by the pure `ClearedCrossingHolds.DecideHoldShortKey`). It never clears. In order: *"No taxi route."*; a cleared start hold not yet started across comes back; a cleared line said as passed that the route still puts ahead comes back, cursor on its segment; the next cleared runway ahead, or the partly cleared stop the aircraft holds at, comes back (restaged, one Continue per runway) unless the aircraft is past its line; a cleared start hold still being crossed, or a line said as passed within `PastTheLineWindowSeconds` (60 s), reports *"Past the hold line of runway 04L at C."*; else the next stop of any kind, *"Next stop taxiway L in 120 metres."* (`FindNextStop`), or *"No runway ahead on this route."*. Past a line is judged from the route (`MetresPastStop`: beyond `StopPassedToleranceMetres`, or within it and on the pavement of a runway the stop guards, `RunwayUnder`), never from the "passed" note alone: a stop is never put back with the aircraft on runway pavement. A stop put back says *"Holding short of runway 04L at C. 80 metres."*, starts only its own countdown latches fresh, when it is the countdown's next stop along the route (`ClearedCrossingHolds.RestoreRestartsCountdown`; the latches are then keyed to it) or the aircraft holds there (while taxiing the sentence stands for the outer call only within the outer call's distance, `RestoreSaysOuterCall` on the countdown's `OuterCountdownFt`, so a stop put back further out still gets its heads-up), lifts the incursion latch for its node and raises `ClearedCrossingsChanged` (under the state lock: a subscriber marshals with BeginInvoke, never Invoke) for the planner window, its `ClearedCrossingsChangedEventArgs.Restored` naming every crossing put back as recorded (`RestoredCrossings`, the ones a line said early used included). The window marshals it with `SafeBeginInvoke` and shows the Cross step of each crossing the pilot entered and the key put back as "Hold short of runway R" at its place, matched by record through the progress (`ClearanceTrim.PutBackSteps`, `FollowingPutBack`), never by runway name; a crossing a Continue cleared has no step.
- **Taxi status** (Output Y) names the next stop through the same finder (`FindNextStop` with `leaveOutLast: true, includeCleared: true`) as a clause before the distance to go (`ClearedCrossingCallouts.StatusClause`): *", hold short of runway 22R in 400 metres"* or *", runway 22R in 400 metres, cleared to cross"*.
- **Measured.** VirtualPilot's `--clear-first-crossing` and `crossthenhold` ([virtual-pilot.md](virtual-pilot.md), "Cleared crossings", 2026-11-25): 364 cleared flights, 0 held at the cleared crossing, 341 of 342 said the line once at the line, every other stop unchanged; 50 cross-then-hold legs, none held at the runway or ended on it. `--crossing-keys` ("Crossing keys", the same day): Continue after the first countdown call cleared 195 of 195 stops pressed, none held, each line said once; the Hold short key after the first "cleared to cross" put back and held 211 of 211, none on runway pavement; pressed 10 to 18 m past the line, 214 of 214 said "Past the hold line", none held.

**What the pilot hears.** The route summary and the "Route changed" callout build their clause from `TaxiRoute.RunwayEvents`, not from hold labels: *"cleared across runway X"* (a crossing marked `Cleared`, named first and never counted as unheld) / *"crossing runway X"* / *"entering runway X"*, reciprocal designators merged as one pavement speaking both names ("10L/28R"), repeats counted ("twice", "3 times"). Each event carries the designator its stop announces — the pilot's own pick, or a scenery hold name for the reciprocal end that the stop keeps — so the summary pre-announces exactly the names the stops will say; an unheld event carries the destination designator or the nearer end. Every entry and crossing is named, held or not — before 2026-09 only held crossings reached either describer. **A runway that could not be held is then named again in a trailing warning** — *"crossing runways 06L and 02, entering runways 24R and 02, with no hold short point for runway 06L"* (a real LEBL route) — each pavement named once however many of its passages went unheld, reciprocals merged. Naming it without the warning was worse than the silence it replaced: an unheld crossing was worded EXACTLY like a held one, so the pilot was told the route crosses 06L, waited for the *"Stop. Hold short of runway 06L"* the tactical callouts would never speak, and rolled across. `Held` reached only the `unheld=` log field. A route whose runways are all held — 2,500 of 2,518 sampled fs2024 routes — gains no extra words. The "N hold short points" count is label-based and ignores holds naming a runway; a runway destination's own countdown rail is excluded (`ShouldExcludeFinalHold`). The log line reads e.g. `Route crossings: phase=load dest="Runway 04R" segments=41 crosses=26R,04L enters=(none) unheld=(none) startHold=(none)`.

**Other runway checks share the shape.** Where-Am-I's centerline scan (`DescribeLocation`, half-width + 5 m), takeoff-assist detection (`TryGetRunwayAtPosition`, strict — no margin), `RunwayVacateResolver.IsOnDifferentRunway` (strict), the reach walk (`RouteEndWalkToRunwayMeters`) and the END a hold node is named after all read `RunwayShape`. **And takeoff assist takes its END from the shape too** (`RunwayShape.DepartureEndFor`, PR #238 §5): the designator, the threshold and the heading come out of ONE frame together. It used to migrate only its MEMBERSHIP test and still pick the end from the centreline's `HeadingDeg1` and `Lat1/Lat2` — the START-ROW frame — while Where-Am-I named it through `NameAt`, the pavement frame. On a **name-swapped** centreline the two are reversed: measured over 405 centrelines at 300 fs2024 airports, standing 25% along, four disagreed outright (AYCH 03/21, OIII 11R/29L, URWW 05/23, EDVQ 27C/09R — the `start` row labelled "03" physically sits at the 21 threshold carrying 21's heading), so a blind pilot asking Where-Am-I was told one runway while the takeoff-assist reference seeded at the same spot carried the other, along with that end's threshold coordinates. After the fix: 4 -> 0. The THRESHOLD is still a `start` row — runway-destination lineup anchors on the start table, which is what accounts for displaced thresholds and starter extensions — but the row paired with that end **by position**, not by name index. At AYCH the shape's end 1 is the pavement 03 end, the row nearest it is the one labelled 21, and the answer is "you are at the 03 end, line up here". ⚠ A remaining disagreement at a runway INTERSECTION is not this: at EGXE a point on 16/34 is also on 03/21, and the two answer different questions about it — Where-Am-I names the end you are NEARER, takeoff assist the end you are DEPARTING FROM — so a heading across the other runway legitimately picks the other end. Hold-node MATCHING (`MatchHoldShortRunwayName`: nearest start-row centerline within 150 m, clamped) is unchanged on purpose — at EGKK the hold nodes between 26L and 26R (647 IHSND, 637 HSND) are 26L's lines, and matching against 26R's pavement would rename them 26R; with the resolver above a misnamed hold node can no longer put a stop on the pavement. `AnotherRunwayClaimsPoint` is unchanged. Membership ends at the extent, on purpose: a point beyond a runway's last pavement end or start row is off the runway, where the old endpoint-clamped test accepted up to a half-width past a start row. Detection at a start row itself is unchanged; the difference shows only past the physical end of a runway whose start row sits outboard of its pavement (now only within the 100 m the repair above allows) or at a mis-paired centerline (EDVQ), where takeoff assist falls back to its synthetic centerline. Do not add an along-runway margin to `ContainsAlongLateral` to "fix" this — the classifier reads the same test, and routes passing just beyond a runway end would start reading as entries. A taxiway round a runway end that owes a hold is found by the runway's own hold lines ([HLD-27], above), never by a margin here.

**The "At" list is separate.** `TaxiAssistForm.GetTaxiwaysCrossingRunway` builds the taxiways of the optional "At" box of a Cross runway or Hold short of runway step (`RefreshStepAtList`, one list for both kinds since 2026-11-27; the Progressive "After crossing runway" terminator's "Cross at taxiway" list until the step list of 2026-11) from its own sign-change test against `RunwayFrame.For(runway, …)` within `along ∈ [-50 m, length + 50 m]`, followed by the painted holding points from which the runway is crossed on the aircraft's side (`GetHoldingPointsCrossingRunway`, never one read from a sign). It feeds no hold-short list: the Hold short of step's name list holds runways, taxiways and holding points from the airport's own lists ([HLD-23]).

**Runway-NAME association uses the centerline, not the threshold.** A hold-short node is named after its runway by `TaxiGraph.MatchHoldShortRunwayName(lat, lon, RunwayCenterlines, HOLDSHORT_RUNWAY_MATCH_M = 150 m)` — the nearest runway *centerline* by clamped perpendicular distance, named after the nearer end on `RunwayShape` — which is length-invariant. The previous heuristic (nearest runway *threshold* within 500 m) mislabeled a hold-short where a taxiway crosses a *long* runway far from either threshold with the taxiway name — e.g. KBOS 15R on taxiway N announced "Hold short of N" instead of "runway 15R". The 150 m tolerance sits above a CAT III / code-F holding-position setback (~107 m) yet below major-airport parallel-runway spacing, so a node binds to its own runway; a clamped perpendicular distance also means a node beyond a runway end is not falsely matched. The threshold method remains only as a fallback for navdata with no reciprocal centerline pairs. The matched name is `"runway X at <holdPoint>"` (e.g. `runway 15R at N`), so the callout reads "Stop. Hold short of runway 15R at N." The automatic pass corrects a label naming a different pavement, but the source name still supplies the "at <holdPoint>" locative the callout keeps. Pure-geometry coverage: `tools/ProgressiveTaxiProbe`.

### Ground-speed announcer (configurable interval)

A configurable periodic ground-speed callout in `Services/GroundSpeedAnnouncer.cs`, owned by `MainForm` and fed by the always-on `GROUND_VELOCITY` continuous base variable: `MainForm.HandleSpecialAnnouncements` hands each sample to `groundSpeedAnnouncer.ProcessGroundSpeed(e.Value, _lastOnGround, takeoffAssistManager.IsActive)` ([TKO-3]). Off by default; user picks 5 or 10 kt in the Taxi Guidance Options form (`TaxiGuidanceGroundSpeedAnnounceInterval` setting). While Takeoff Assist is active, `TakeoffAssistGroundSpeedAnnounceInterval` sets the cadence instead (-1 = same as taxi, the default; 0 = silent roll; 5 / 10 override). When enabled, the screen reader announces the current speed rounded to the **nearest** multiple of the interval — 4 / 5 / 6 kt all read as `"5 knots"`, 9 / 10 / 11 read as `"10 knots"`. Implementation: `(int)Math.Round(gs / interval, AwayFromZero)`. The previous floor-bucket implementation (`(int)(gs / interval)`) flipped between "0" and "5" every time the raw value crossed 5.000, producing announcements that bore no resemblance to the actual speed at any given moment.

**Hysteresis**: once a bucket has been announced, the new bucket must be reached with a 0.5 kt margin past its rounding boundary before re-announcing. This kills jitter at the new midpoint (e.g., 7.5 kt with interval=5) — without it, a steady throttle near a boundary alternated `"5 knots"` / `"10 knots"` from frame to frame as raw GS jittered. With the margin, transitioning from 5 → 10 (going up) requires gs ≥ 8; 10 → 5 (going down) requires gs ≤ 7. The 1-kt-wide deadband (gs ∈ (7, 8)) preserves whichever announcement was last spoken.

**Source field**: the GS feed is the `GROUND_VELOCITY` base variable (real GROUND VELOCITY from SimConnect, in knots), NOT IndicatedAirspeedKnots. At low taxi speeds (under ~30 kt) IAS reads near zero — pitot pressure differential is below the indicator's working range — and substituting IAS for GS made the announcer say `"0 knots"` at 5-kt actual GS and `"10 knots"` at 15–20 kt. The `TakeoffAssistData` struct now carries both fields; takeoff assist still reads IAS for V-speed callouts (correct — V-speeds are airspeed-relative), the GS announcer reads GS.

The first sample establishes the baseline silently (`lastAnnouncedBucket = -1` initially, updated with no announcement), and so does the first sample after the effective interval changes (a switch between the taxi and takeoff cadences, or a settings edit). While airborne the baseline is left FROZEN, not reset, so the first sample after touchdown announces the rollout speed at once. Speaks through plain, queued `Announce` (NOT `AnnounceImmediate`) and, living outside `TaxiGuidanceManager`, never touches the Repeat-Last buffer, so a fading "10 knots" callout doesn't displace the most recent actionable instruction.

Active in every on-ground phase, whether or not taxi guidance is running — taxiing, lineup, the takeoff roll and the landing rollout — and silent while airborne; complements the takeoff-assist 80 and 100 knot callouts (which use absolute-speed thresholds while this fires at every multiple; V1, Rotate and V2 come from each aircraft's `TakeoffVSpeedCallouts`). Useful for monitoring SOP taxi-speed caps (10 kt turns, 30 kt straight) without pressing the GS hotkey, and for blind pilots tracking acceleration on the takeoff roll.

### Speed-aware directives

Most action directives ("Slow down.", "Stop.") fire **unconditionally** alongside the distance callout — the pilot needs the action cue regardless of current speed, and a stopped-in-zone fallback fires "Stop." when the aircraft has parked between the slow-down and stop tiers. The two remaining speed-aware suffixes, both on the landing rollout:

- **Rollout runway-end at 500 ft → "Slow down."** suffix only added if `groundSpeedKts > ROLLOUT_TAXI_GS_KTS` (30 kt). Below taxi speed the directive is noise.
- **Rollout exit approach at 500 ft → "Slow down."** suffix only added above the exit's own line, `RolloutExitGate.SlowDownAboveKts`: faster than the exit can be taken (60 kt below 45°, 30 kt at 45° or more), and 30 kt for any End exit. The same line decides the "Slow down." folded into the touchdown correction, the crossing decline and the retarget sentence (see **Too fast to turn**). Before 2026-09 a high-speed exit never heard it.

Hold-short (slow-down + stop tiers), parking-arrival ("10 feet. Stop."), and the rollout 100 ft "Stop" callout all fire their action suffix unconditionally — even when the aircraft is already at low / zero ground speed. The previous speed gating tended to leave blind pilots without confirmation of the required action; making the action suffix unconditional matches the safety-critical nature of those callouts. The base distance callout always fires (e.g. `"Hold short runway 13 Left in 150 feet."`) — only the two rollout 500 ft "Slow down"s remain conditional.

**The lineup tone itself is intentionally NOT speed-dependent.** The user's principle: alignment cues must work regardless of how slowly you're maneuvering. The runway-lineup tone (silent 0.5° / activation 1° / max-pan 15°) and the "Lined up" announcement fire on heading + cross-track error, never gated on ground speed. "Lined up" also waits for the nose to settle (yaw under 3°/s, `GuidanceGeometry.LineupNoseSettled`, [STR-8](invariants/taxi-steering.md#str-8)): that reads the turn rate, never ground speed, so a pilot creeping onto the heading is not held back by it, and a pilot swinging through the heading no longer hears "Lined up" on the way past. The pulse-mode cue (`SetPulse(true)` at ≤3 kt + ≥5° error) is an *extra* "you're stopped and stuck" signal, not a substitute for the always-on tone. The runway lineup tone's yaw-rate lead ([STR-25](invariants/taxi-steering.md#str-25), "Turn rollout anticipation" above) does not change this: it reads the turn rate, never ground speed, and "Lined up" and the pulse still read the raw heading error and cross-track.

## Hotkeys

Hotkeys are identical across all supported aircraft.

### Output mode (press `]`)

| Key | Action |
|---|---|
| `Y` | Announce taxi status (current taxiway, next turn, next stop of any kind and whether a runway there is cleared, distance to destination) |
| `Ctrl+Y` | Repeat current instruction |
| `Alt+Y` | Where Am I — announces current taxiway, gate, or runway at nearest airport (works any time). On `Alt+Y` rather than `Shift+Y` because `Shift+Y` in output mode was then `HOTKEY_STATUS_DISPLAY` (retired 2026-06-13 with the other dead display hotkeys; output `Shift+Y` is unregistered today). |
| `Alt+L` | Look around — announces where you are, the apron/concourse you are in, then the nearest terminals, hangars, FBOs, tower, fuel and cargo with direction and distance. Ground-only; the whole DB/OSM/scenery lookup runs off the UI thread. |
| `Ctrl+Shift+L` | Surroundings window — opens read-only lists (fuel, every frequency, then everything within 1 km, nearest first), reusing `SayIntentionsInfoForm`. In its Frequencies list, Enter tunes COM 1 standby and Shift+Enter COM 1 active. |

Both `L` chords are output-mode keys like every other row above: press `]` first, then the
chord. Four aircraft guides list the same chord for a WINDOW-LOCAL function (the FBW A380 MFD's
`Alt+L` = FUEL & LOAD, the iFly FMC's `Alt+L` = LEGS, the TFDi MD-11 MCDU's and the Fenix MCDU's
`Ctrl+Shift+L` = switch to the left MCDU). Those are focus-scoped WinForms handlers and are
unaffected without `]`; while output mode is armed the global chord wins — the same precedence the
already-shipped `Alt+V` / `Alt+D` / `Alt+E` have. The same holds for those two MCDU windows'
`Ctrl+Shift+R` (switch to the right MCDU): it is window-local too, and the global output-mode
`Ctrl+Shift+R` (last landing rate) wins only while output mode is armed.

### Input mode (press `[`)

| Key | Action |
|---|---|
| `Shift+Y` | Open Taxi Assist form |
| `Y` | Continue past current hold-short; while taxiing, once the countdown has named the stop ahead, clear its first runway before the line ([CLR-3]) |
| `Alt+Y` | Hold short of the next cleared runway: put a cleared stop back, or report past the line / the next stop; never clears ([CLR-3]). Free in Input mode: Output mode's `Alt+Y` (Where Am I) belongs to the other, exclusive mode. |
| `Ctrl+Y` | Stop taxi guidance |
| `Shift+X` | Open Landing Exit Planner (pre-select runway exit; auto-activates on touchdown) |

Two windows give `Alt+Y` a WINDOW-LOCAL meaning: the taxi planner's **Fill from SayIntentions** button (its mnemonic) and the BlueBird 757 autopilot window's **V/S** button (its `ProcessCmdKey` Alt keys, Input `Ctrl+P`). Those are focus-scoped WinForms handlers and are unaffected without `[`; while input mode is armed the global `Alt+Y` (Hold short) wins, the same precedence the output-mode `L` chords above have over their window-local twins.

### Hotkey registration

See `MSFSBlindAssist/Hotkeys/HotkeyManager.cs`:
- `HOTKEY_TAXI_STATUS` (output `Y`), `HOTKEY_TAXI_REPEAT` (output `Ctrl+Y`), `HOTKEY_TAXI_WHERE_AM_I` (output `Alt+Y`)
- `HOTKEY_LOOK_AROUND` (output `Alt+L`, id 9219), `HOTKEY_SHOW_SURROUNDINGS` (output `Ctrl+Shift+L`, id 9220) — `HotkeyAction.LookAround` / `HotkeyAction.ShowSurroundings` in `MainForm.Hotkeys.cs`, routing to `AnnounceLookAround()` / `ShowSurroundingsWindow()` in `MainForm.Announcers.cs`
- `HOTKEY_TAXI_FORM` (input `Shift+Y`), `HOTKEY_TAXI_CONTINUE` (input `Y`), `HOTKEY_TAXI_HOLD_SHORT` (input `Alt+Y`, id 9221, `HotkeyAction.TaxiHoldShort` → `HoldShortOfNextClearedRunway()`), `HOTKEY_TAXI_STOP` (input `Ctrl+Y`)
- `HOTKEY_LANDING_EXIT` (input `Shift+X`)

### Where Am I implementation

**Named holding points (2026-11-24).** On a taxiway answer ("Taxiway K", "Near taxiway K") Where Am I adds ", near holding point KK" when the aircraft is within `NamedHoldingPointNearby.MaxMetres` (60 m) of a named holding point. An answer that already starts with "Near" takes the point with "and", so "near" is said once: "Near taxiway K and holding point KK", never "Near taxiway K, near holding point KK" (`NamedHoldingPointNearby.Describe`). A label that is a runway designator ("08L/26R") or describes a kind of hold ("CAT III", "28C APCH") names no point and is skipped (`TaxiGraph.IsRunwayDesignatorLabel`, `IsDescriptiveHoldLabel`, as the departure-entry picker does, [ENT-3]). The points are the ones `TaxiAssistForm.ResolveNamedHoldingPoints` placed on the navdata taxiways, painted and sign-read ([HLD-18]), handed over by position through `TaxiGuidanceManager.SetNamedHoldingPoints`, which takes them only while the data version the form read before building its graph (`HoldingPointDataVersion`) is current: a graph built before the online data landed lacks its taxiway names and would drop sign points placed on them. When the planner has not loaded the airport, or its list was not taken, the first press there starts `TaxiGuidanceManager.StartHoldingPointResolve` on the pool: the same two resolver steps on a PRIVATE graph built for that alone and thrown away, because the resolver inserts nodes and neither the active graph nor the cached Where Am I graph may be changed off the UI thread ([RTE-12], [RTE-30]). That press answers with the taxiway alone and the next one has the point. What is held, for one airport at a time, is `Navigation.WhereAmIHoldingPoints` (pure, under the manager's state lock), and three of its rules are pinned by `NamedHoldingPointResolverTests`: (1) the points are online data, so with the online names setting off none is named and none resolved, whatever was resolved while it was on (`Ask`); (2) nothing is stored while the online data has not arrived, and a list is dropped when that airport's online data is fetched again (`OnAirportDataUpdated` → `Drop`), because a first fetch that lost one source (OpenStreetMap answered, X-Plane Gateway timed out) would otherwise leave the list short for the session; (3) when data lands for the airport Where Am I last asked about, or for one whose list it drops (the planner's, which does not publish again), `OnAirportDataUpdated` starts the resolve itself, so a first press made before the fetch or after a refresh is followed by a press that has the point, not by a second taxiway-only answer. A resolve is latched per airport AND that airport's data version (`WhereAmIHoldingPoints.DataVersion`, moved only by its own `Drop` and by `Clear`), so one started on older data never blocks the one the new data needs and its result is discarded; another airport's data landing meanwhile (the departure and destination are refreshed together at flight start) never discards it. A database switch (`ClearWhereAmICache`) drops the positions and the remembered ask. The nearest point can stand on another taxiway than the one answered (a crossing taxiway 45 m from L2's node on L): each point carries the taxiways of its node (`NamedHoldingPoint.Taxiways`; a sign point's own taxiway first, in the graph's spelling; a painted point's only when its node is within 8 m of the paint or on the edge under it, since a node snapped up to 30 m away can be a bend vertex of a connecting taxiway), and `NamedHoldingPointNearby.Describe` then says "Taxiway M, near holding point L2 on taxiway L"; a point at a junction with the answered taxiway is named plainly. A stand or runway answer is never extended.

`HotkeyAction.TaxiWhereAmI` routes to `MainForm.AnnounceWhereAmI()`, which:

1. **Air/ground gate.** Reads the cached `MainForm._lastOnGround` (kept fresh by the `SIM_ON_GROUND` event handler). If airborne, announces `"In flight."` and returns — Where Am I is ground-only by design (the LocationInfo hotkey covers airborne city/terrain queries).
2. Fetches the aircraft position asynchronously.
3. Resolves the airport the aircraft is AT with `CurrentAirport.Resolve` (see "Which airport — `CurrentAirport.Resolve`" below); no airport answers *"No airport nearby."* Idents of any length — every provider lookup matches `icao` OR `ident`. `GetNearbyAirportICAOs` still returns `COALESCE(NULLIF(icao, ''), ident)` for `GateResolver`'s TCAS lookup, which needs 3-char idents — never push a length filter into that SQL.
4. Calls `TaxiGuidanceManager.DescribeCurrentLocation(provider, icao, lat, lon, databaseGeneration)`, the generation read WITH the provider. The manager reuses the active guidance graph when the ICAO matches, otherwise builds and caches a dedicated query graph in `_whereAmICachedGraph` (invalidated via `ClearWhereAmICache()`, which a database switch calls) — but a graph built through a provider captured before a switch still answers the call and is NOT cached (`StoreWhereAmIGraph`), or an Alt+L in flight across the switch would put the previous database's graph straight back.

The actual classification happens in `TaxiGraph.DescribeLocation(lat, lon)`:
1. **Parking node** within 40 m, in every direction away from runways — near one (on runway
   pavement, a "near a runway start" answer in reach, or a hold-short node within 40 m), only a
   stand ALSO inside today's node-hash ring may answer here (see "The node answers' reach" below)
   → `Gate X`.
2. **Runway edge** (PathType starts with `R`) within half-width + 5 m perpendicular → `Runway X`. *(Effectively dead code in current navdatareader DBs — no `taxi_path` row has type R; the centerline scan below covers this case.)*
3. **Runway centerline scan** — for each `TaxiGraph.RunwayCenterline`, the runway shape (`RunwayShape`: the pavement ends and real half-width when usable, else the start rows) within half-width + 5 m and inside its extent → `Runway X` for the nearer end. Pairs are built in `TaxiGraph.Build` from opposing-end start rows (reciprocal designator first, reciprocal heading second, 200–6000 m apart). **This is what makes "Runway 27L" work mid-runway and on a displaced threshold**, not just within 50 m of the threshold node.
4. **Runway threshold node** (ParkingName `Runway …`) within 50 m **and inside the old node-hash ring** (±33 m north-south, ±33·cos(latitude) m east-west — see "The node answers' reach" below) → that name. Catches edge cases where a runway has unpaired start positions.
5. **Taxiway edge** within half-width + 3 m perpendicular → `Taxiway X`.
6. **Nearest node that has a taxiway name**, within 60 m in every direction → `Near taxiway X`.

Distances use equirectangular projection (sub-cm accuracy at taxi scale); the edge scan clamps to segment endpoints, the runway scan tests the runway's extent.

**The node answers' reach.** Steps 1, 4 and 6 read nodes, and each has the reach the owner ruled
for it on the PR #230 review, narrowed once more for the stand on 2026-09-23 (fix round 1, next
bullet):

- **The stand (step 1): true metres, in every direction, at every latitude — AWAY FROM RUNWAYS.**
  Candidates come from the same cell index as the edges — `NodesNear`: every node filed under its
  ~111 m cell, gathered on a ring sized separately in latitude and longitude. They used to come
  from a fixed ±30-cell ring of the 1.1 m node hash, commented "~= 330 m" but really ±33 m
  north-south and ±33·cos(latitude) m east-west: ±20 m at 52°N, ±7 m at ENSB (78°N). At 52°N a
  stand more than about 20 m east or west of the aircraft was never a candidate, so Where-Am-I
  named the taxiway, or nothing, instead (the review measured the gate lost at 17-53 % of positions
  25-35 m east or west of a stand). A point up to 40 m from a stand in any direction — on an apron
  taxilane beside it, say — now names the gate; north and south, the old ring already reached 33 m.
- **Near a runway, the stand keeps exactly the old ring instead (owner decision 2026-09-23, GC-5
  fix round 1).** The first version of this fix let the wider reach above win over a runway answer
  wherever the two now coincided — measured against real fs2024 navdata, about 2,255 hold-short
  nodes at 2,036 airports read a stand instead of "Runway X" (e.g. 00AN's hold for 03 said "Runway
  03", then said "Gate 1"), and runway pavement itself did the same at >= 1,660 more (e.g. 02C's
  runway said "Parking 13") — breaking the original ruling's promise that "nothing said at a hold
  line changes". So a stand found ONLY outside today's ring may answer ONLY away from a runway.
  "Near a runway" is (a) on runway pavement, by the same `RunwayShape` test step 2 uses; (b) a
  "near a runway start" answer in reach (step 4, below); or (c) a hold-short node within the stand
  radius — from the navdata endpoint types `TaxiGraph.Build` records
  (`TaxiGraph._navdataHoldShortNodeIds`), never `TaxiNode.Type`, which the parking pass can
  overwrite to Parking for a node within 100 m of a stand — exactly the nodes this predicate most
  needs to catch. Near a runway, a stand INSIDE today's ring may still answer (the older quirk,
  unchanged — this gate only ever NARROWS which stand is eligible, never widens it); if none
  qualifies there, the next answers apply exactly as before this whole PR.
  `TaxiGraphLocationRadiusTests` pins all three predicates.
- **The fallback (step 6): true metres, in every direction, everywhere — this decision does not
  touch it.** It takes the nearest node that HAS a taxiway name. It used to take the nearest node
  of any kind and answer only if that one was named, so a nearer unnamed node (a stand lead-in
  junction, an unnamed apron connector) silenced it.
- **"Near a runway start" (step 4) keeps EXACTLY the old ring.** `Build` names the node nearest
  each runway start row "Runway X" — usually the entry taxiway's junction, at a small field the
  hold line — and step 4 outranks the taxiway you are on (step 5), so a 50 m reach in every
  direction would say "Runway 09" instead of "Taxiway A" 20-50 m east or west of such a node: a
  change to what is said at a hold line that nobody measured. `RunwayStartReach` (beside
  `GetSpatialHashKey`) replicates the old ring's key arithmetic — the same sums, the same rounding,
  keys compared bit for bit as their strings compared, so "0" and "-0" stay two buckets — and
  filters `NodesNear`'s candidates, whose walk always contains the whole old ring, so the
  runway-start nodes it can name are exactly the old ring's. `TaxiGraphLocationRadiusTests` pins it
  against a verbatim copy of that ring. Do not widen it without asking the owner again.

The index files EVERY node, not only edge endpoints: measured against fs2024, 2 of 2,344,910 graph
nodes carry no edge (LGMG, and one on KSQL's taxiway F) and neither is a stand or a runway start,
but completeness does not rest on that count.

**Threading.** `DescribeLocation` changes nothing a caller can see, but it is not free of shared
state. `Alt+L`'s surroundings lookup runs `DescribeCurrentLocation` on a thread-pool thread, and the
manager hands it the ACTIVE guidance graph when the airport matches — the very instance
`TaxiAssistForm` passed to `LoadRoute` as `prebuiltGraph`, which the form keeps SUBDIVIDING on the UI
thread whenever it projects a painted holding point onto a taxi edge
(`NamedHoldingPointResolver.SnapOrInsert` → `TaxiGraph.InsertHoldingPointNodeOnEdge` → `SplitEdgeAt`;
reached from the holding-point picker (the Runway entry list since 2026-11), the
default-holding-point call-out and the Progressive Taxi named-holding-point list). Unserialised, the lookup enumerated the adjacency lists while a split
added to them — "Collection was modified", spoken as "Surroundings lookup failed." — or measured
against an edge already removed and not yet replaced. The graph serialises the two with its own lock
(`TaxiGraph._structureLock`): `DescribeLocation` holds it for its whole run, including the lazy build
of its index; `InsertHoldingPointNodeOnEdge` for its whole scan-then-split, and `SplitEdgeAt` takes it
again (re-entrant). UI-thread readers — routing, guidance, the form's own lookups — do not take it,
because the only post-`Build` mutation runs on the UI thread too. A new query reachable from a pool
thread, or a new post-`Build` mutation, must take it — inside `TaxiGraph`, since the lock is private.
The cost: a holding-point pick on the UI thread can wait for one in-flight `Alt+L` query to finish.

### Why `DescribeLocation` finds edges in a cell index, not through nearby nodes

Candidate edges come from `TaxiGraph`'s own edge cell index
(`EnsureCellIndex`/`EdgesNear`), never from the nodes within
`EDGE_SCAN_RADIUS_M`. Gathering them node-first and then skipping any edge whose
from-node was further than that radius gave **every segment longer than 2 x 120 m
a DEAD MIDDLE**: the aircraft stands on the centreline of a named taxiway, both
endpoints are out of range, the edge is never examined, and the method returns
`""` — which `DescribeCurrentLocation` renders as "Not on a known taxiway or ramp
at &lt;ICAO&gt;." for **both `Alt+Y` and `Alt+L`**.

Reported live at EHAM on taxiway Delta 2026-09-22. Replaying the pilot's own
recorded 31 Hz track through the production graph reproduced it exactly: at
52.318294, 4.741688 the aircraft was **1.7 m from the centreline** of
`taxi_path` 998795 — named "D", 98 ft wide — whose endpoints were 172 m and
166 m away. Five such stretches totalled 344 m of a 5,589 m taxi (6.1 %).

Swept over the whole fs2024 database: **20,357 of 2,515,711 segments exceed
240 m, 17,364 of them NAMED, totalling 3,788 km of centreline across 5,610
airports** — worst case ZSPD taxiway S2, a 3,205 m segment with 2,965 m blind.

The index is keyed on each segment's own footprint, so an edge's LENGTH no
longer decides whether it can be found — only its distance from the aircraft,
which the perpendicular test was always meant to be the sole arbiter of. It is
deliberately COARSE (`EDGE_CELL_PRECISION` 3, ~111 m cells) because an edge is
indexed under every cell it crosses: at the node hash's 1.1 m precision one
340 m taxiway would take ~300 entries. As a side effect the scan became a 7x7
ring (49 lookups) instead of the 219x357 (78,183) the old node ring walked at
EHAM's latitude.

The index is built by the first query that needs it and DROPPED — never
recounted — wherever `TaxiGraph`'s own code changes the structure
(`InvalidateCellIndex`, from `AddEdge`, `SplitEdgeAt` and `ResolveNode`'s new-node branch); the next query
rebuilds it. After `Build` the only such change is the painted holding-point
projection (`InsertHoldingPointNodeOnEdge`); routing never splits an edge.
`Nodes` and `Adjacency` are public, and hand-built test graphs and the two
standalone probes (`tools/ProgressiveTaxiProbe`, `tools/StandBridgeSweep`)
write them directly; that drops nothing, and is safe only because none of them
then asks `DescribeLocation` anything. The index used to recount every
adjacency list on every query to notice a change only a mutation can make.

Measured before/after over 600 randomly sampled airports, 70,266 segment
midpoints:

| | before | after |
|---|---|---|
| long (>240 m) names its own taxiway | 2 (0.13 %) | **1,472 (98.99 %)** |
| long returns NOTHING | **1,465 (98.52 %)** | **0 (0.00 %)** |
| short (control) names its own taxiway | 47,478 (69.03 %) | 47,478 (69.03 %) |
| short (control) returns nothing | 1 | 1 |

The control is identical to the digit — the change touches exactly the
population it targets. The 15 long segments that name something else are correct
precedence (a midpoint on runway pavement, or inside `PARKING_RADIUS_M` of a
gate), not failures.

Those figures predate the reach change described under "Where Am I implementation" (PR #230
review, GC-5): a midpoint up to 40 m east or west of a stand now names the gate, where at 52°N one
more than about 20 m to the side never could, and the fallback now answers where a nearer unnamed
node used to silence it. Both are correct precedence, but they move some control cases, so
re-measure before quoting either control row as current.

### One name for a stand — where "Gate X" in that readout comes from

Step 1 above ("Parking node within 40 m → `Gate X`") reads `TaxiNode.ParkingName`, which `TaxiGraph.Build`'s parking pass writes from whatever `List<ParkingSpot>` it was handed. **Every graph build in the app now takes that list from `Services/ParkingSpotSource.GetNamedSpots(dataProvider, gateSource, icao)`**: navdata's own parking list with the concourse letter **corrected in place** from the authoritative gate list (`GsxStandNameOverlay`), then `AugmentingAirportDataProvider.AugmentParking` re-run so this scenery's online aliases resolve against the corrected identity. So a stand is called the same thing in the taxi dialog's destination combo, the gate-teleport list, `gate.select`, Where-Am-I and SayIntentions' "are you at your assigned gate" check.

Before that seam, only the dialogs went through `GateDataSource.GetGates`; everything else called `IAirportDataProvider.GetParkingSpots` and got navdata's name. At KJFK Terminal 4 those disagree — GSX says **B 25** (what a controller and SayIntentions say), navdata says **A 25** — and one consumer was not cosmetic: an aircraft parked exactly at B25 was told *"Aircraft appears near A 25, not assigned gate Terminal 4 Gate B25."* See [gsx.md](gsx.md) for the measurement behind the corrected letter.

Four properties worth knowing before touching this:

- **The list handed to `Build` must be navdata's own SET — same spots, same count, same coordinates, same order.** Correcting names in place rather than swapping in the GSX list is not stylistic. The parking pass writes `node.Type = TaxiNodeType.Parking` as well as the name, and unlike `ParkingName` — read only by `DescribeLocation` — `Type` is read by `NamedHoldingPointResolver` (which **skips** parking nodes when snapping a named holding point, a Progressive-Taxi terminator target), by `HoldShortNodeResolver`, and by the route truncation in `TaxiGuidanceManager.Routing`. A different set of spots marks a different set of nodes, so **a hold-short could move** — and that resolver's snap radii are probe-pinned against real navdata and live OSM at six airports precisely so they are not re-tuned by accident. The GSX list is also *smaller*: it excludes Vehicle/Fuel stands and drops stands with no usable heading (230 of KJFK's 231 survive `GateDataSource` with no navdata; all 231 once navdata fills Gate 1A), so swapping it in would strip the Where-Am-I label off stands that have one today. **Naming a stand and deciding which nodes are parking are different jobs, and only the first may change.**
- **`GetNamedSpots` vs `GetSelectableGates`.** The seam has two shapes on purpose. Anything that must *act* on a stand — the destination combo, the gate-teleport list, `gate.select` — needs `GetSelectableGates`, i.e. GSX's own list, because it carries `GsxIdentifier`, the docking stop position, the max wingspan for the fit filter and `TerminalName` for disambiguating identically-named stands. Anything that merely *names* a stand uses `GetNamedSpots`. Both derive the name from the same authority, which is what makes them agree.
- **The four graph-build sites are `TaxiGuidanceManager.DescribeCurrentLocation` / `TryDetectRunwayUnderAircraft` / `LoadRoute` (its no-prebuilt-graph branch) and the two forms (`TaxiAssistForm`, `LandingExitForm`).** The manager's three go through the injectable `TaxiGuidanceManager.ParkingSpotSupplier`, which **defaults to `dataProvider.GetParkingSpots`** when unwired — that default is what keeps the xUnit suite and any non-MainForm caller byte-identical to the pre-seam behaviour. `LandingExitForm` is in scope despite never speaking a stand name: the graph it builds is handed to `LandingExitPlanner.SetExit`, passed to `LoadRoute` as `prebuiltGraph`, becomes `TaxiGuidanceManager._graph`, and `DescribeCurrentLocation` **prefers** that graph — so it supplies the Where-Am-I stand names for the whole rollout and taxi-in.
- **It runs off the UI thread.** Where-Am-I and the takeoff-assist runway probe both reach their graph builds from inside a `RequestAircraftPositionAsync` callback, so MainForm's supplier builds a fresh `GateDataSource` per call rather than sharing one with the UI thread (its per-ICAO caches are plain `Dictionary`). That is affordable only because every call site is a graph build — once per airport, then cached. **Never put the supplier on a position update.**

## Airport surroundings (Look around, the Surroundings window, passing callouts, Place destinations)

Where Am I answers "what is under the aircraft." This feature answers "what is
AROUND it" — the terminal, hangar, FBO, tower, fuel and cargo a sighted pilot
sees on the ramp but a blind pilot has no way to ask about beyond "Taxiway A".
It is built entirely from data the app already had access to and never read,
plus the installed scenery package's own placement data.

### Why (measured coverage, 2026-09-06)

- **Navdata has no building table at all** — terminal/hangar/FBO cannot come
  from navdatareader directly. It DOES carry `parking.type` (fuel, vehicles,
  cargo, GA sizes), `parking.airline_codes` (set on ~1,700 gates), the
  concourse letter on every gate, `has_avgas`/`has_jetfuel`, `helipad`, `apron`
  polygons and `com` — none of it read anywhere in the app before this.
  `airport.tower_lonx/laty` **depends on the simulator the database was built
  from**: NULL on an MSFS 2020 build, but populated for 1,952 of 84,278
  airports on an MSFS 2024 one (measured 2026-09-21). So the tower comes from
  navdata when navdata has it, and from OSM or the scenery scan otherwise —
  which is why `AirportFacilities.TowerLat/TowerLon` are nullable. (An earlier
  version of this document said the column was NULL on every row and the tower
  therefore never came from navdata. That was true of the MSFS 2020 build it
  was measured on and is false on an MSFS 2024 one.) **A position is not a
  tower**: 319 of those 1,952 airports carry `has_tower_object` 0 and no tower
  frequency — their tower position is only the tower-VIEW camera point (KAST's
  sits 319 ft above a 7 ft field, KVUO's 43 ft above a 20 ft one), and read as a
  building it put a phantom "Control tower" in Look around and the passing
  callouts at 319 fields with no tower. The navdata tower is therefore taken
  only where `has_tower_object` is 1 (`AirportFacilities.HasTowerObject`:
  1,633 airports, every one with a tower frequency; measured 2026-09-22). The
  column is `INTEGER NOT NULL` in navdatareader's own schema, which both the
  MSFS 2024 SimConnect build and the MSFS 2020 disk build write; a NULL still
  reads as "no tower". An airport table WITHOUT the column cannot be read by
  the facilities query at all (SQLite refuses a query naming a column the
  table lacks) — exactly as one without `tower_laty`/`tower_lonx` never could,
  so no database that works today breaks.
- **OSM** at KATL names all seven concourses, the North/South/Domestic
  terminals, FedEx/UPS cargo, 15 named aprons, the fire station, the tower and
  201 gates. At KJAC it names the General Aviation Terminal with its FBO
  operator, the Teton Interagency Helibase, the Commercial Ramp and a
  "De-icing pad" apron. At KTIW it names the control tower and **none** of its
  20 hangars — a plain radius query there also catches a Chevron gas station
  on the road outside the airport, which is why the query is area-scoped.
- **Scenery**: the Orbx KTIW package's placement BGL parses to 1,269
  placements, 1,012 resolving to in-package model names — 36 distinct named
  objects (`KTIW_Narrows_Aviation_Hangar_Large`, `KTIW_Cessna_Service_Hanger`,
  `Control_Tower_1`, `Fueltank`, …). imaginesim KATL: 5,324 placements, 2,698
  in-package (concourses A–F, `northwestern_cargo_01`, `tower_01`). Axonos
  KJAC: `KJAC_Hangar_1/2`, `KJAC_Tower`. A one-time index of Asobo's base
  library (to resolve the roughly-half of KATL/KJAC placements that reference
  it by GUID) was built and measured as a spike — see "Rejected: base-library
  index" below.

### When an airport is readied (`AirportWarmUp`)

An airport's online taxiway names (OSM and apt.dat) and its surroundings
catalog — whose build starts the OSM buildings fetch and the scenery scan — are
fetched BEFORE the pilot asks for them, at two moments:

- **The airport the aircraft is at, on the ground**: on connect, and 10 s after
  every flight or aircraft load (`AircraftLoaded` fires as the aircraft file
  loads, before the flight's own position has settled). The position is asked
  of the simulator and resolved with `CurrentAirport.Resolve`. In the air the
  airport below is not the pilot's, so nothing is warmed.
- **The destination airport** chosen with Shift+D, on the ground or in the air.

Names are fetched once per airport per session, claimed in the same set every
other name prefetch uses (taxi form, ILS and visual guidance, landing-exit
planner), and only while online taxi data is switched ON — a claim is made only
when a fetch is, so switching it on later still owes the airport its names. The
surroundings build is asked every time: the catalog cache answers a fresh
catalog at once, joins a running build and rebuilds a stale one, and every tier
obeys its own setting. Before this, the current airport was readied only when
the taxi form opened or a lookup built it (or, for buildings, while the passing
or surface callouts were switched on), and Shift+D fetched names but never
buildings.

### Four tiers, and how they rank

`SurroundingsCatalogBuilder.Build(icao)` is the cache's `BuildSupplier`. It STARTS
the OSM fetch first (`OnlineFeatureStore.Prefetch`), reads navdata, then GSX,
then the scenery package, and only then collects OSM, waiting for whatever is
left of `OnlineFeatureStore.CatalogWait` (3 s from the prefetch) — so a
first-time scenery scan and a slow mirror overlap instead of adding up, and an
answer that landed during the scan is simply taken. It concatenates them in the
order navdata, GSX, OSM, scenery — the order the merge has always seen, which
matters because its rank sort is stable — and `AirportFeatureCatalog.Build`
merges the result (next section) — so the order below is the RANK order the
merge applies, not the read order.

| Source | What it uniquely contributes |
|---|---|
| OSM (`OsmFeatureClassifier`) | Named terminals/concourses, FBOs with operator, named aprons/de-ice pads, hangars, fire station, tower, cargo |
| Scenery (`SceneryModelNameClassifier`) | What THIS scenery actually models, including hangars OSM leaves unnamed |
| GSX terminals (`GsxTerminalFeatureSource`) | Terminal/concourse names from GSX's own selectable gate list, right where navdata's letter grouping is wrong (measured at KJFK) |
| Navdata (`NavdataFeatureSource`) | Works at every airport with no network and no add-on scenery |

`AirportFeatureCatalog.Rank` weighs the **name first** — a proper name (100)
beats a synthesized label like "Fuel" or "GA ramp" (50) beats none (0) — and
only then the source (OSM 40, scenery 30, GSX 20, navdata 10). So a named
scenery hangar outranks an unnamed OSM one. An unnamed feature is still kept
when its kind is self-describing (a hangar is "a hangar"); an unnamed `Other`
is dropped.

**Navdata is the required base — every other tier is optional and isolated.**
The airport box and the "airport facts" line come from navdata, so its failure
really is the build's. The GSX, OSM and scenery tiers are each read through
`SurroundingsTier.Read(tier, icao, …)`, which turns a throw into one `Log.Warn`
and an empty list. Read in a straight line, one corrupted `census.json` row or
one odd mirror reply failed the WHOLE catalog build — navdata stands and GSX
places included — and the cache then retried that failing build every 60 s for
as long as the airport was current.

- **`NavdataFeatureSource`** infers concourses from gate letters (via
  `MapParkingName`) with a majority-airline `Detail` when ≥ 60 % of the coded
  gates in a group share one airline; groups fuel, CIVIL cargo (type 6) and
  GA-ramp `parking` rows into `Fuel`/`Cargo`/`Apron` features — a military
  cargo stand (type 7) is `ParkingTypes.IsMilitary` and never part of a "Cargo
  ramp"; reads helipads and — where the database
  has a tower OBJECT (`has_tower_object`), never a bare tower position — the
  tower coordinates; and reads `AirportFacilities` (avgas/jet
  flags, `com` frequencies, bounding box, `scenery_local_path`) for the
  window's "airport facts" row. Every group is clustered **in space**
  (`SurroundingsGeometry.SingleLinkage` — `GateLinkMetres` 200 m for gate
  letters and directional ramps, `RampLinkMetres` 80 m for fuel, cargo and GA
  ramps), never one centroid per name: a name-wide centroid put LLBG's "North
  ramp" 904 m from its nearest stand and spread 186 of 314 inferred concourses
  over more than 300 m.
- **`OsmFeatureClassifier`** is deliberately STRICT: a named building is a
  feature only when its own name says aviation — `FeatureLexicon.NamedKind`
  reads it as Cargo or an FBO (a plain building is never made a concourse by its
  name), an FBO word vetoed by an office or government word ("Civil Aviation
  Authority") does not count, and a landside word like "car park" or "hotel"
  rules it out; an FBO operator still makes it an FBO when the name says
  nothing. A terminal reads its name the same way first, and only a name that
  says none of Cargo, Fbo or Concourse is made an FBO by
  `terminal:type=general_aviation` or an FBO operator. The
  earlier "any named building is an office" rule turned EGLL's car parks, bus
  station and escape shafts — and 174 numbered buildings at EDDF — into spoken,
  routable places. Road fuel (`amenity=fuel`) is not aircraft fuel and is not
  matched at all; `ref` stands in for a missing name only on an apron or a
  terminal, and only when it carries a letter and is not a `;`-separated list.
  The name it reads — for speech AND for the kind — is `name:en` when OSM
  carries one, else `name`: OSM's `name` is the local script, so Haneda's
  terminals were spoken as 第1旅客ターミナル and Narita's cargo sheds (第3貨物ビル,
  `name:en` "Cargo Building No.3") were no feature at all, their only aviation
  word being in the English name. Never classify on one and speak the other.
  A name that says nothing on its own is prefixed with the word for what the
  feature IS (`FeatureKindWords.Generic`): one with no letters at all (WSSS and
  FAOR tag aprons and helipads by bare number, so "203" is spoken "Apron 203"
  and "1" "Helipad 1"), and a `ref` of one token ("12-14" → "Apron 12-14").
  A name that already carries the word is left alone, and runs of whitespace
  (OMDB's "Terminal  3") are one space.
- **`OsmFeatureSource`** owns the query: ONE bounding box, the navdata airport
  box grown `BoxMarginMetres` (500 m), and every result kept only inside that
  same box. Only an airport navdata gives no box asks the `icao=` aerodrome
  AREA instead. See "The OSM buildings query". OSM feature data has its own
  in-memory store (`OnlineFeatureStore`), no disk cache, same ODbL "produced
  work" position as the rest of this pipeline. See "The OSM buildings query"
  below for why it must never be fused back into the taxiway-name query.
- **`SceneryPackageLocator`** opens only the folders
  `airport.scenery_local_path` names — never the whole Community tree — and
  `SceneryPackageCensus` finds the package by where its objects stand when
  navdata names none. `BglPlacementReader` (pure, byte-level BGL parsing, by
  seeking) plus `ModelLibNameReader` (a streamed byte search for `<ModelInfo …
  guid="…" name="…">`) hand named placements to `SceneryModelNameClassifier`,
  which tokenises the raw model name, strips the vendor prefix up to and
  including the airport's ICAO (only the ICAO itself when it ENDS the name, as
  in `DHL_YSSY`),
  classifies on keywords, drops a stop-list of non-building tokens (fences,
  lights, vehicles, jetways, containers, dollies…), folds part numbers and
  collapses the parts of one multi-part building (`concourse_a_01..03`) onto
  one name. **A raw model name (`KTIW_*`, `concourse_a_02`) never reaches
  speech** — only the classifier's human-text output does. The scan is LAZY: it
  runs on the first catalog build for an airport, on a thread-pool thread,
  never on the UI thread or a position update. See "The scenery tier" below.
- **`GsxTerminalFeatureSource`** groups `ParkingSpotSource.GetSelectableGates`
  entries by their `TerminalName` into features — never from the graph. A bare
  category header ("Parking", "Ramp", "Gates", "Stand"…) is a profile author's
  section divider, not a place, and is skipped; a group of one is skipped too,
  and so is a stand GSX publishes unconfigured (`ParkingSpot.GsxUnconfigured`,
  DCK-44), because its header is GSX's own synthesized grouping, not a profile
  author's. A group is NAMED without the author's notes (`PlaceName`: every parenthesised
  group, then the size-hint tail and trailing "N/A" that
  `ParkingSpot.SpeakableTerminalName` removes) — EHAM's "K/M-Platform buffer
  overflow (TD) N/A" is "K/M-Platform buffer overflow", and KATL's "Concourse T
  (T1-T21)" is "Concourse T", the name OSM and the scenery give that pier, so
  the catalog can merge the three. A header that is only notes, or only a
  category word once they are gone ("Ramp (TD)"), is no place. The KIND is
  still read from the header AS WRITTEN, notes included, so a kind word in a
  note ("Ramp 5 (Cargo)") still decides it. The gate label keeps the notes:
  there the terminal name exists to tell two stands apart.
  The **kind** is derived from the header text AND the grouped stands' own
  parking types (`KindOf`: the header's WORDS first, through the shared
  `FeatureLexicon.NamedKind` — Cargo, then Fbo, then Concourse — then a 60 %
  civil-cargo-stand majority → Cargo, a 60 % majority of GA-ramp or military
  stands → Apron, else Terminal), because the header is free text and a cargo
  ramp typed `Terminal` took the one Terminal slot in the Look-around sentence.
  A military ramp counts as ramp stands for the same reason: once a military
  cargo stand stopped counting as cargo, a section of them would otherwise have
  fallen through to Terminal. Words go first so the same header reads as the
  same kind here as from OSM or the scenery: cargo-typed stands used to outrank
  an FBO's own name.

### Merge — `AirportFeatureCatalog.SameFeature`

**Identity needs the NAME and the DISTANCE together.** Features are walked
highest-`Rank` first, so the first one standing in a cluster is the winner; the
loser's footprint or detail is folded into it when the winner lacks one, and
its stands JOIN the winner's own — all only *where the geometry describes the
winner* (see below). A loser that more than one winner would accept joins the
NEAREST of them (`NearestSameFeature`), never merely the first in rank order:
two cargo sheds 80 m apart can both accept the ramp between them, and rank
order handed its stands to the shed on the far side.

| Case | Rule |
|---|---|
| Different `FeatureKind` | Never the same feature. |
| Shapes that cannot be one body | Never the same feature, whatever the rows below say — `GeometryMayBeOneBody`, asked LAST, of the pairs those rows accept. |
| `Tower` | Distance only, within the merge radius — one airport, one tower ("Control Tower" / "Control Tower 1"). |
| Both carry a proper name | Same name AND within `SameNameRadiusMetres`. |
| One carries a proper name | Within `MergeRadiusMetres` — a real name absorbs a synthesized or missing one. |
| Neither | Within `MergeRadiusMetres`, and the names must match unless one is missing ("Helipad 1" is not "Helipad 2"). |

`MergeRadiusMetres`: Tower 100 m, Terminal/Concourse 150 m, Hangar 40 m,
Fuel 60 m, others 50 m. `SameNameRadiusMetres` doubles that, except
Terminal/Concourse, which take 300 m — a pier is long, but KJFK's two
"Concourse B" piers are 1.3 km apart and must stay two. Distance between two
features honours each one's own footprint/member geometry in both directions,
and the smaller wins.

Distance alone (the rule this replaced) dropped KMSP's Concourse B, 109 m from
A, and 7,236 numbered helipads. Name alone (the old "a Concourse matches
another Concourse by letter at any distance" rule) merged the KJFK pair.

**Geometry is only donated where it DESCRIBES the winner.** Every row above
decides identity from a name and a distance between representative points,
which says nothing about whether one outline really is the other — and a merge
hands the winner the loser's geometry, which `SurroundingsGeometry.Nearest`
then measures to. Four rules — three of them paid for at KTIW, the
ring-versus-ring one ALSO at EHRD, EHLW and LSZG, and the stand-cluster one at
KMEM instead:

- A winner that already has `Members` **never adopts a `Footprint`**. Its own
  stands are its geometry, and `Nearest` reads a footprint FIRST, so one
  adopted ring silently replaces them.
- An **unnamed ring and a stand cluster of kind `Apron`/`DeicePad` are
  different features** and never merge. The ring is pavement, the cluster is
  the stands parked on some pavement, and one ring routinely covers several
  rows. Kept apart, the ring stays a polygon `SurroundingsReport.Zone` can put
  the aircraft inside and the cluster stays "GA ramp", measured to its stands.
- **Ring versus ring** is one body only when the two OVERLAP — each one's OWN
  representative point counts only when it lies inside its OWN outline too
  (plain containment, no margin), and then only if that same point ALSO lies
  inside the other's outline; or a vertex of either lies more than
  `RingOverlapMarginMetres` (5 m) inside the other — or when they are the two
  halves of ONE split OSM way: both carry the SAME proper name and the outlines
  TOUCH (a node they share, or a vertex within that margin of the other's
  edge) — or when they are PIECES OF ONE BUILDING: two UNNAMED Terminal or
  Concourse outlines that touch (OSM often maps a terminal as several glued
  `building=terminal` parts; kept apart, one terminal was listed once per
  piece). Only those two kinds: two touching unnamed aprons are still two. Never on a bare radius between edges, and never on one name: a single
  proper name used to be enough, which merged an apron with a DISJOINT unnamed
  neighbour (real OSM at EHRD, EHLW and LSZG) and — the winner keeping only its
  own outline — took the neighbour's zone with it. A proper name beside an
  unnamed or differently named outline stays two features even where they
  touch, and two outlines sharing a proper name that do not touch are two
  bodies too — and, for a routable kind, two Place entries, the second labelled
  with a trailing "(2)" by `PlaceListBuilder`'s own name-collision counter. The
  self-containment check on the representative point exists because a CONCAVE
  (L- or U-shaped) outline's own point can fail it: `OsmFeatureClassifier`
  uses the vertex centroid only when it lies inside the outline and otherwise
  falls back to the BOUNDS centre, which for an L or U lands IN the notch the
  outline excludes — outside the outline's own body — and that notch is
  exactly where a smaller apron is often glued, so the L or U's own bad point
  read as "inside" it regardless of distance: the SAME EHRD/EHLW/LSZG defect,
  found again one layer deeper after the one-proper-name rule alone was fixed.
  The margin is for VERTICES and is MEASURED at KTIW: glued neighbours SHARE
  nodes, 0.000 m from each other's edge, which the ray cast answers arbitrarily
  (it called one shared node of each pair "inside"), and no vertex that is not
  shared lies inside a neighbouring outline at all — the nearest is 1.39 m
  outside one. Merged halves keep the winner's own outline, as they always
  have (`Build` never joins two outlines).
- A **stand cluster the other feature does not describe** — some member further
  from it than `SameNameRadiusMetres` (`MembersDescribe`, measured through
  `Nearest`, never centroid to centroid) — is not that feature at all. Refusing
  the donation is not enough, because the merge would still consume the cluster:
  KMEM's cargo rows run 686 m, and a proper-named building 30 m from ONE end
  absorbed the whole row on the strength of that one stand, so a pilot at the far
  end — 600 m away — was left with no cargo area near them. The good case is
  untouched: a cluster whose every member really is within reach still merges
  into ONE feature carrying the proper name and taking the stands as its
  geometry, and the back-fill adds those stands to the winner's own — the
  UNION, a stand at an identical coordinate kept once — with no further test,
  because a pair that did not pass this rule never merged at all. Keeping the
  winner's stands alone dropped the loser's: a pair of LFPG's "Concourse K"
  letter clusters — real fs2024 LFPG splits into two such pairs, ~456 m apart,
  that never merge with each other, never all four clusters into one — and
  GCXO's "T" lost 11 gates between them, re-merged at the 300 m same-name
  radius.

The FIRST rule lives in `Build`'s back-fill, which is where a winner decides
what it may KEEP. The other THREE live in `SameFeature`, through
`GeometryMayBeOneBody`, which is asked LAST — of the few pairs the name and the
distance have already accepted, because it can walk a whole stand cluster
against a ring. Both halves are symmetric, so
`SameFeature(a, b) == SameFeature(b, a)`.

**One accepted residual of the cluster rule: two survivors can now share a
PROPER name.** A navdata `Concourse B` is letter-chained at
`NavdataFeatureSource.GateLinkMetres` (200 m), so it can run well past one pier,
while an OSM `Concourse B` ring may cover only part of it — a member then lies
beyond `SameNameRadiusMetres` of the ring, `GeometryMayBeOneBody` refuses, and
BOTH survive under the same name. The same shape exists for a GSX terminal
header (`GsxTerminalFeatureSource`) that groups remote stands with a pier's.
They merged before. The cost is two identical names in the Ctrl+Shift+L list
and, since `PassingCalloutGate` identity is kind + name + POSITION, possibly two
"Passing Concourse B" callouts on one taxi. Both features are real and both
statements are true, so this is a residual and not a defect — merging them anyway
was rejected because the merged feature would then report ITSELF 0 m from a
stand hundreds of metres from the building, which is exactly the KMEM failure
the rule exists to stop.

Measured at KTIW (11 stands, the 4 unnamed aprons of
`Fixtures/osm-features-area-ktiw.json`): the 6-stand "GA ramp" adopted the
66,471 m² main apron — which contains the OTHER row's 5 stands too — and the
5-stand ramp adopted a 2,335 m² neighbour containing none of its own. Parked on
the southern row, a pilot heard "On the GA ramp." and then the ramp they were
standing on named as somewhere else: P2 74 m to the right, P4 38 m, P6 12 m
ahead, P8 47 m, P10 85 m. Two of those four aprons sit 26.4 m apart and a third
27.9 m from one of them, so with OSM alone the element ORDER decided which
polygon survived — and dropping the 66,471 m² one takes the zone with it. The
mirror case is a proper-named point 30 m from ONE stand of a row that runs
686 m (KMEM cargo), 1,016 m (KLNK GA) or 1,296 m (KSNA GA): inherited whole, it
reports itself 0 m from the far end of the row.

**The supersede pass.** A navdata concourse is a GUESS from the BGL gate-name
enum. When a GSX feature is built from at least half the same stands (within
15 m each), the navdata one is REMOVED outright rather than merged — the two
differ in both kind and name, so `SameFeature` can never reconcile them, and
GSX is the one to believe (measured at KJFK; see [gsx.md](gsx.md)). **Judged
against the RAW, pre-merge navdata and GSX clusters, NEVER the merged `kept`
list** (review PC-4 fix round 1): judging the merge broke both ways. A donor
`UnionMembers` later folds into a matching navdata cluster dilutes its ratio
below half even though the raw cluster was a 100% match — a generic scenery
"Concourse" merging into navdata's "Concourse D" drags a genuine 3-of-3 GSX
match down to 3-of-8, and the wrong-letter guess survives. Several GSX
sections that each cover only PART of a merged navdata concourse can together
outvote a cluster none of them alone would have superseded (three navdata
clusters merge to 6 stands; three matching GSX sections each cover only 2 of
the 6; none reaches half). And the other way, one GSX section covering only
SOME of a merged concourse can wrongly outvote gates it never named — two of
three navdata clusters merge under one GSX section (4 of the merged 6 stands,
past half), taking the third, genuinely uncovered, cluster's gates down with
it. Reading the RAW clusters fixes all three, and for free closes a fourth: an
OSM ring that outranks and absorbs GSX's own feature during the merge makes
that GSX Source vanish from `kept` entirely, so the whole check used to be
skipped. The GSX clusters are read straight off the raw, pre-merge list, which
the merge loop never mutates — there is no list to compact out from under this
predicate.

**Distance and bearing are always taken to the same point**
(`SurroundingsGeometry.Nearest`): the nearest edge of a footprint, else the
nearest member stand, else the representative point. Pairing
distance-to-the-wall with bearing-to-the-roof-centroid read a pier 60 m to the
left as "ahead, 60 metres". Inside a footprint the distance is 0 and the
bearing is to the centroid.

### The catalog cache — `SurroundingsCatalogCache`

One `AirportFeatureCatalog` per ICAO, plus the airport's facts (`AirportFacts`: the
fuel line and one row per frequency), so a
consumer reads it off the catalog instead of a second database lookup.
Staleness is the same shape as the Where-Am-I graph cache: a version token
(`GateDataSource.GetGateListVersion`'s, read through MainForm's
`GateListVersion` — the static `GateDataSource.ComputeGateListVersion` over the
same four GSX signals every `GateDataSource` is built with, because the
passing-callout monitor asks on every position sample it handles, about every
2 s, and a `GateDataSource` built per ask was two concurrent dictionaries and a
`GsxProfileLocator` thrown away) compared through `ShouldRebuildGateList`, plus
`Invalidate(icao)` — whose one production caller
is `OnlineFeatureStore.FeaturesUpdated`, i.e. an OSM answer that landed after
the build gave up on it — and `Clear()` from a database switch or a settings
change.

- **Async and single-flight.** `GetAsync` always hands the build to a
  thread-pool thread — a first-time scenery scan and DB read can make it slow —
  and a second caller for the same airport joins the build already running.
  Its callers (both hotkeys, the passing-callout monitor and the taxi dialog)
  each used to carry an in-flight guard of their own. `TryGetCached` is the
  non-building counterpart for a UI-thread caller that must not itself trigger
  that build.
- **Written back only by the airport's in-flight build.** A finished build is
  stored only if nothing invalidated that airport while it ran — which is
  exactly "it is still that airport's in-flight build": `Invalidate` and
  `Clear` both drop the in-flight entry, and a replacement build is a different
  task, so ONE identity test decides both whether to clear the entry and
  whether to write anything back (a per-ICAO generation counter used to keep
  the same fact a second time, and was never pruned). The old unconditional
  store lost every `Invalidate`/`Clear` that landed mid-build — an OSM-less
  catalog (the fetch gave up, the answer arrived moments later) or an
  old-database one was then served for the rest of the session. The awaiter
  still gets its result; it is simply not cached, so the next `GetAsync`
  rebuilds. A build overtaken by its replacement — even one that finishes
  AFTER the replacement was stored — never overwrites it.
- **Failure memory, under the same check.** A build that threw is remembered
  for `FailureMemory` (60 s) and answered from whatever was cached before, so a
  2 s poll cannot hammer a broken build. Only a build that is still the
  airport's in-flight build records its failure: a database switch pulls the
  provider out from under a running build, which is exactly what makes it
  throw, and remembering THAT failure would blank the airport for a minute on
  the new database.
- **Degraded lifetime.** A build that went WITHOUT an optional tier —
  `SurroundingsBuild.Degraded`, set when `SurroundingsTier.Read` caught an
  exception or when the OSM store answered `Pending`/`Failed` rather than
  `Served` — is fresh only for `DegradedLifetime`, which is
  `OnlineFeatureStore.FailureMemory` (5 minutes) PLUS
  `OnlineFeatureStore.FetchBudget` (60 s), both referenced rather than copied:
  the fetch a build gave up on runs on and can still FAIL up to `FetchBudget`
  later, and the store remembers that failure for `FailureMemory` from THEN, so
  rebuilding any sooner only re-reads a failure the store is still remembering.
  With `FailureMemory` alone it did exactly that — the rebuild came back
  degraded again and the mirror was really asked again only after about ten
  minutes, not five. Everything else here is invalidated by an EVENT, and the one
  event that would cover this, `FeaturesUpdated`, is raised only when a late
  fetch SUCCEEDS — so without the lifetime a tier-less catalog simply became
  the catalog for the session, and nothing asked the store again once its own
  failure memory ran out. Degraded is never inferred from an EMPTY list: an
  airport can legitimately have no mapped buildings. While the rebuild runs,
  `TryGetCached` reports a miss, which costs the monitor a poll or two — the
  same as a first build — and `GetAsync` AWAITS the rebuild rather than serving
  the expired entry; only a rebuild that FAILS falls back to the stored one (a
  stale catalog beats none).
- **Say which happened.** The one debug line a build writes ends `stored`,
  `discarded (invalidated mid-build)` or `discarded (cache cleared mid-build)`,
  plus `, degraded` when it is (`SurroundingsCatalogCache.DescribeOutcome`,
  pinned by a test). A discarded build must never read as though it had been
  cached — that line is how "the OSM buildings never appear" gets diagnosed.
  The epoch `Clear()` bumps is kept for this wording alone; whether a build is
  written back is decided by the in-flight check above.

### Which airport — `CurrentAirport.Resolve`

Everything that needs "which airport am I at" asks `CurrentAirport.Resolve`,
so all of it names the same field: Where Am I (`Alt+Y`), Look Around
(`Alt+L`), the Surroundings window (`Ctrl+Shift+L`), the passing-callout
monitor, the Taxi Assist form `Shift+Y` opens (and with it the Place list),
takeoff assist's under-aircraft runway detection, the Settings "Refresh Taxiway
Names" button, and the SayIntentions import when flight.json names no airport
the navigation database knows. The last four used `GetNearbyAirportICAOs(…)`
filtered to four characters until the PR #230 review and disagreed with Where
Am I at 19,700 of fs2024's 302,142 stands: at 111 of KSNA's the taxi form
opened heliport 10CL, which has no taxi data, and on KSNA's runway 02L takeoff
assist found no runway for the same reason. The answer is
`CurrentAirportResolver.Pick`. Among the
airports the provider lists within 5 NM it makes four passes, each taking the
nearest by TRUE distance to the reference point:

1. an airport **with taxi paths** whose navdata bounding box, grown 300 m
   (`BoxMarginMetres`), contains the aircraft;
2. an airport of **any kind** whose grown box contains it — a strip with
   runways but no taxi paths;
3. the nearest airport with taxi paths within 3 NM;
4. the nearest of any kind within 5 NM.

Idents of any length.

Pass 2 was missing from the first version, and its absence cost exactly the
small fields this was meant to serve: a strip with no taxi paths went to a
taxi-path neighbour, so Where Am I on the runway at 8TX2 Freeman Ranch said
"Not on a known taxiway or ramp at KECU." — an airport 4.4 km away. Measured on
fs2024: 1,552 strips (at least one runway, no taxi paths) that the old
4-character rule named at their own reference point were sent to another
airport, 1,354 of them to a taxi-path field within 3 NM, and so were 3,306
runway ends at 1,790 strips. With pass 2, 1,353 of those reference points and
2,917 of those runway ends name their own strip, and the answer at all 302,142
stands and at all 56,396 runway ends (`runway_end` rows) of airports with taxi
paths is unchanged.
Its place is load-bearing both ways: above pass 1 it would hand 41 of KSNA's
stands — inside heliport 10CL's grown box and nearer its reference point — to
the heliport; below pass 3 the neighbour would still win. What it leaves is a
strip inside a taxi-path airport's own grown box, which pass 1 answers on
purpose (190 reference points, median 103 m apart — mostly two navdata records
for one field, such as UZTT/UTTT), and 133 positions where two grown boxes
overlap and the other airport's reference point is nearer (81 of them a
heliport beside a strip's runway end).

It replaces `GetNearbyAirportICAOs(…)[0]` filtered to 4-character ICAOs, which
is ordered by unscaled |Δlat| + |Δlon| to the reference point. Measured on
fs2024: the old rule sent 2,371 stands at 212 airports to a neighbouring field
(111 of KSNA's 201 stands went to a heliport) and could never resolve the 2,454
fields with a 3-character ident. Replayed over every stand, 301,865 of 302,142
(99.91 %) now resolve to their own airport, against 93.4 % before; 270 of the
remaining 277 are duplicate airport records for one physical field. No
constants were tuned.

The legacy query survives as a fallback for **one** case: a provider that
supplied no candidates at all (the interface's default implementation, a test
double, genuinely nothing within 5 NM). It must never run as a second opinion
on candidates `Pick` considered and declined — it has no true-distance filter,
so it hands back exactly the corner-of-the-box airport 5–7 NM out that `Pick`
had just refused, chosen by the metric this exists to retire.

### Look around — output `]` then `Alt+L`

Ground-only, same `_lastOnGround` gate and "In flight." answer as Where Am I.
One utterance from `SurroundingsReport.Compose` — interrupting
(`AnnounceImmediate`) like Where Am I when it comes within
`SurroundingsLookupNotice.Delay` (1.5 s) of the press, QUEUED (`Announce`) when
it comes later (see the end of "Surroundings window" below):

```
{Where-Am-I line}. {Zone}. {Feature 1}, {direction}, {distance}. … (up to 4)
```

`{Zone}` is where the aircraft IS, in four rungs, best evidence first:

1. a **named** Apron/DeicePad footprint containing it ("On the Commercial
   Ramp.") — a name is what a pilot can act on;
2. else the Apron/DeicePad whose **stands** it is among, nearest member within
   `ZoneMemberMetres` ("On the GA ramp."). A navdata ramp has no outline at all,
   it IS its stands, so without this rung the ramp a pilot is parked on could
   only ever be reported as something nearby — and at KTIW the anonymous OSM
   polygon underneath took its place, so they heard "On the Apron." and then
   their own ramp named 0 m away;
3. else **any** containing footprint, named or not ("On the Apron.");
4. else the nearest Concourse/Terminal within `ZoneNearMetres` ("At Concourse
   B."); omitted when none of the four applies.

`ZoneMemberMetres` is 40 m — about one stand spacing, which is what an aircraft
in the lane between two rows is from the nearest of them. Measured on fs2024,
nearest-neighbour spacing between GA stands: KTIW median 14.0 m / p90 39.2 m,
KSNA (180 stands) 23.9 / 39.3, KLNK (319) 27.1 / 42.4, KJAC 13.8 / 23.4. It also
clears the stands themselves (KTIW's are 23 and 33 m in radius; the median GA
stand in the database is 23 m) and stays under Apron's 50 m merge radius, so it
can never reach further than the catalog would call one ramp. (Rungs 1 and 3
take the FIRST match in catalog order — sorted by kind then name — so with
overlapping aprons the winner is the first of that order, not the smallest;
nothing here measures area.)

Features are nearest-first within 600 m, at most one per kind except Hangar and
Fbo (a GA field is all hangars), capped at 4. Excluded: the zone itself, and any
other Apron/DeicePad the aircraft is **standing on** — after "On the GA ramp."
the pilot must not also hear "Apron, here" about the pavement under it.

**Under a GROUND zone, a second piece of ground has to add something of its
own** (`AddsNothingBesideGroundZone`). Two ways it does not: it is an **Apron
with no name at all**, which speaks as the bare kind word — "Apron, ahead,
12 metres" beside the ramp the aircraft is parked on IS that ramp's pavement, it
names nothing a pilot can act on, and it spends one of the four slots a building
should have; or it carries **the zone's own spoken name** — KTIW's second "GA
ramp" 590 m away is the one-name-two-places confusion.

Everything else beside a ramp still speaks, and the two exclusions are
deliberately narrow. Not "no PROPER name": `NavdataFeatureSource` marks "North
ramp"/"South ramp" and "GA ramp" `NameIsGeneric`, yet each names ONE ramp rather
than all of them and is what a controller calls that pavement. Not the KIND
either, in either direction — an unnamed **de-ice pad** speaks as "De-ice pad",
where the kind word is the whole information, while spending the zone's whole
kind silenced a real "North Apron" 300 m from an anonymous polygon the aircraft
sat in. And with NO ground zone — out on a taxiway, or under a
concourse/terminal zone — nothing has been said about the pavement, so even an
unnamed "Apron, ahead, 200 metres" is the readout doing its job and stays.

**Nothing at zero range gets a direction.** At or below `ZeroRangeMetres` a
feature reads "{name}, here." — the bearing to something the aircraft is
standing on or inside is degenerate, so the side it produces is arbitrary and a
blind pilot has nothing to check it against. The floor is sized from what the
reader would say: `DistanceFormatter` rounds metres under 100 to the nearest 5
(so under 2.5 m reads "0 metres") and feet under 200 to the nearest 25 (so under
12.5 ft reads "0 feet"), and the larger of the two — 12.5 ft, 3.81 m — is the
floor, so neither unit can produce a zero with a side attached to it. The window
takes the same wording; it lists the zone too, being an inventory rather than a
spoken "where am I".

Two or more hangars without a proper name in range — unnamed ones, and ones the
scenery named only by the kind word ("Hangar", `NameIsGeneric`) — collapse to
"Hangars, to the left, 80 metres.", through the same
`AirportFeature.HasProperName` test the passing-callout gate uses. Directions
come from `RelativeDirection.Describe` (see below);
distances from `DistanceFormatter` on the pilot's `GroundDistanceUnit`.
"No surroundings data for {icao}." when the catalog itself is empty; "Nothing
within 600 metres." when it has features but none in range.

`RelativeDirection` (`Services/RelativeDirection.cs`) is what used to be
`GroundTrafficMonitor`'s own `DescribeDirection`, lifted out into a shared
helper — so that name no longer exists to grep — giving one phrasing app-wide
on the same thresholds (20/70/110/160), pinned by a test so the ground-traffic
phrasing cannot drift out from under this feature. The monitor's private angle
wrap went the same way: it normalises through `RelativeDirection.Normalize360`,
the identical expression it used to keep a copy of.

### Surroundings window — output `]` then `Ctrl+Shift+L`

Reuses `SayIntentionsInfoForm` (the sectioned read-only ListBox window,
title parameter set to "Surroundings at {icao}") rather than a new form — the
same reasoning as the flight-information window: a list item brailles as a
discrete unit and announces its position, and item 0 is pre-selected so
tabbing in speaks the section and first row in one utterance. Up to three
sections, each left out when empty (`SurroundingsReport.BuildSections`):
"Airport" (the fuel line), "Frequencies" (`AirportFacilities.DescribeFacts`:
ONE ROW PER FREQUENCY from `com`, Hz converted to MHz), then "Nearby, N items"
("Nearby, 1 item" for one) — everything within 1 km, nearest first.

Frequencies are rows, never one summary line. The line this replaced read only
the first frequency of each kind with a count — "Tower 118.3 (3 listed)" at
KMEM, whose three tower rows are all named just "MEMPHIS", so the one read was
simply the first in the database — and left clearance delivery, departure and
approach out altogether; a pilot could neither hear the others nor find one in
a single long row. Each row starts with its kind, so a list's first-letter
search finds it ("G" jumps to ground), in the order a pilot uses them: ATIS,
clearance delivery (and pre-taxi), ground, tower, departure, approach, center,
CTAF, UNICOM, MULTICOM, flight service, AWOS, ASOS. VHF COM band only (navdata
also lists VOR-broadcast ATIS); an exact duplicate row is listed once. A row
carries its navdata NAME only where the rows of its kind do not all share one —
then the name is what tells them apart ("Ground 129.25, RAMP CONTROL" at KATL,
"Ground 131.375, DELTA" at KJFK, "Ground 121.655, FRANKFURT APRON"); where they
all share it (every KMEM row says "MEMPHIS") it tells nothing and is left off.
A row whose name says apron, ramp, GATES, delivery or clearance is listed after
the controller's own rows of its kind: at KMIA the first of nine `G` rows is
"MIAMI GATES".

BOTH fuel flags together read "Fuel available", never "Avgas and jet fuel": on
an MSFS 2024 database the two are all-or-nothing (measured 2026-09-21: 17,079
airports carry both, 67,199 neither, not one carries a single flag), so "both"
grades nothing and the old wording claimed jet fuel at 1,147 fields with no hard
runway and under 2,500 ft of runway — 4II2 "Hangar Fly Ultralight Fly Club" is
965 ft. One flag alone still names its grade ("Avgas available"), because a
disk-built MSFS 2020 database sets the two independently. With neither
facts nor features, nothing is opened: the caller SPEAKS "Nothing within …"
instead of
putting an empty window in front of the pilot, the same rule the flight-info
window follows. Not live-updating; reopen the chord for a fresh snapshot.

**Enter on a frequency tunes COM 1** — standby with Enter, active with
Shift+Enter; the window stays open so several can be tuned in turn. Each
`FrequencyRow` carries its own Hz, so nothing parses the spoken text. The row's
action is `InfoSection.OnEnter` (with `EnterHint` as the list's accessible
description), run by `SayIntentionsInfoForm.ProcessDialogKey`; the Frequencies
section is the only one that sets it. `MainForm.TuneCom1FromSurroundings` sends
the pair the app's generic COM "set active" fields already send —
`COM_STBY_RADIO_SET_HZ`, then after 100 ms `COM1_RADIO_SWAP` for active
(`Com1Tuning`) — on the UI thread throughout, waits included (`SendEvent`'s event
map is not thread-safe), then reads COM 1 back (`SimConnectManager.ReadCom1RadioAsync`,
fixed definition `DEF_COM1_RADIO`, id 349) up to four times 300 ms apart and speaks
what it holds: "COM 1 standby 121.9", "Could not tune COM 1 standby to 121.705. It
reads 121.7." or "COM 1 did not report back after tuning …". The read-back is the
pilot's only confirmation — a list says nothing when Enter is pressed on it — and
confirming a number the pilot entered is an announcement the screen-reader rules
allow. An aircraft that ignores the stock COM events says so instead of sending
them (`IAircraftDefinition.StockComTuningRefusal`): the FBW A380, whose radios tune
only through its RMP window. One that tunes its own way (`TuneCom1Own`: the iniBuilds
A350) is asked first whether it can now (`OwnComTuningRefusal`), and its sentence is
spoken instead when it cannot.

Escape hands the foreground back to the window that had it at the PRESS —
captured then, because this window opens seconds later — and a re-press's
replacement inherits its predecessor's return handle. Both are checked for LIFE
when the window opens (`SayIntentionsInfoForm.ChooseFocusReturn`,
`IsLiveWindow`: the window must still exist AND be shown): a window closed during
the lookup — a SayIntentions window dismissed while the catalog built — or one
that merely hid, as the hide-on-close taxi dialog does, would otherwise send the
foreground somewhere Windows picks, or into a window nobody can see. A dead
candidate gives way to whatever has the foreground when the window opens,
never the window being replaced, and the form checks again before
`SetForegroundWindow` on close.

Both chords run the whole lookup — which airport, the catalog build, the
compose — inside `Task.Run` and marshal only the speech or the window back to
the UI thread (`MainForm.RunSurroundingsLookup`, the ONE path they share), and
newest-press-wins, so a slow first lookup never speaks after the pilot has
pressed again.

**Every line a chord SPEAKS is timed from the PRESS**
(`SurroundingsLookupNotice.Delivery`) — the look-around answer, "No airport
nearby.", "No surroundings data for …", "Nothing within …", "Surroundings
lookup failed.". Within `Delay` (1.5 s) it interrupts, like any hotkey answer;
from then on it is QUEUED. A cold lookup takes 3-10 s, and in that time the
pilot may have been given a taxi instruction — "Stop. Hold short of runway
27L." — that an interrupting answer cut off mid-word; the queued "Looking
around." notice is ahead of it too, and used to be cut off by it. The one
exception is a SUPPRESSED announcer (a first-detect grace window), which DROPS a
queued line: there a late line still interrupts, because a pilot who pressed a
key must never hear nothing.

**The two cold builds overlap, and the notice watches both from the press.**
The catalog build STARTS before the Where-Am-I line is computed, and the two
run side by side: either can be cold (a taxi graph for the airport; a scenery
scan and the OSM wait), and in sequence their times simply added up before a
word was said. "Looking around." is spoken once, only when the WHOLE answer —
the catalog and, for Alt+L, the Where-Am-I line — has not come within `Delay`
of the PRESS (`SurroundingsLookupNotice.NoticeWait`: the position request and
the airport resolution have already spent some of it). It used to watch the
catalog alone, from after the Where-Am-I build — so a slow graph with a cached
catalog said nothing for seconds, and a slow catalog behind a slow graph was
announced late.

### Passing callouts (opt-in, default off)

`AirportSurroundingsMonitor` asks for the aircraft's own position on a 2 s UI
timer (mirrors `GroundTrafficMonitor`'s shape — the taxi position stream is
taxi-scoped and off with no route loaded, so this cannot ride it) and judges
every `AIRCRAFT_POSITION` answer where it lands (`OnPositionReceived`: its own
request's and any other feature made — each a fresh sample), re-resolves
the airport at most every 30 s, and hands the ranked feature list (within
`PassingCalloutGate.RankRadiusMetres`, 350 m) to the pure `PassingCalloutGate`.

**A building is PASSED at its closest point of approach** — the range closed by
at least `MinApproachMetres` (15 m) and has since opened by `OpeningMetres`
(5 m) — when that CLOSEST POINT lies inside its kind's pass radius (Concourse/Terminal
225 m, Tower 300 m, others 150 m — **measured, see below**) and it is announceable (Terminal, Concourse,
Fbo, Tower, Fuel, Cargo, FireStation, and Hangar only with a PROPER name — the
scenery tier labels a model called just "Hangar" with the kind word itself,
marked `NameIsGeneric`, and "Passing Hangar" names nothing a pilot can look
for). It then
fires at most once per building per 5 minutes, once globally per 10 s, and only
while ground speed is 2–40 kt.

**The approach is tracked from the edge of the rank window, never from the
radius**; the radius is applied to the MINIMUM when a pass arms. Tracked only
from inside its radius, a feature's first range was at most the radius itself,
so the most a pass could close was the radius minus its closest point — 2 m for
EHAM's 223 m pier under 225 m, 13 m for LOWI's 137 m hangar under 150 m — and
neither could ever be called, although clearing exactly those two was the
reason for the radii below. A simulated straight pass at 15 kt with the
monitor's 2 s polls now calls both, and a closest point 5 m outside its radius
is still silent. A closest point outside the radius leaves the track unarmed, so
a later, nearer approach to the same building can still be a pass.

**It changes RELEASE too, on purpose.** A pass held back by the 10 s global gap
or by speed used to be dropped once its building left the kind's radius — the
release loop only visited features inside it. The loop now visits the whole
rank window, so a held pass can be spoken while its building is anywhere within
350 m, as long as `PendingExpiry` (20 s from arming) has not run out. Accepted:
it still names the side and range of its OWN closest point, and 20 s at taxi
speed keeps that building beside the aircraft.

**The radii are MEASURED and the rank window moves with them.** At the shipped
150/200/100 the feature said almost nothing on a real taxi: replaying two
RECORDED pilot tracks at 31 Hz through the production catalog, Rank and gate
gave ONE callout on 5.59 km at EHAM and TWO on 4.35 km at LOWI. ⚠ The first
diagnosis — that a pass parallel to a pier can never close `MinApproachMetres`
— was WRONG, and a synthetic sweep over every taxiway at the airport is what
suggested it; on the pilot's own tracks EVERY announceable feature passed was
abeam at its closest point, and the blocker was only the radius. What a taxiing
aircraft goes past clusters just OUTSIDE the old numbers: EHAM's eight nearest
piers at 141-223 m against 150 m (taxiway Bravo is Schiphol's OUTER parallel and
never comes nearer), LOWI's ten nearest hangars at 106-137 m against 100 m.

| radius | EHAM says | LOWI says | per km |
|---|---|---|---|
| 150/200/100 (shipped) | 1 | 2 | 0.2-0.5 |
| **x1.5 = 225/300/150** | **7** | **7** | **1.3-1.6** |
| x2.0 = 300/400/200 | 9 | 9 | 1.6-2.1 |
| x3.0 = 450/600/300 | 11 | 10 | 2.0-2.3 |
| x4.0 = 600/800/400 | 13 | 10 | 2.3 |

x1.5 clears the whole cluster at both fields (225 > 223, 150 > 137); both have
SATURATED by x3, so wider only starts naming buildings the pilot is nowhere
near. ⚠ The table was measured while a feature was still tracked only from
inside its radius, so the furthest of each cluster — the two numbers x1.5 was
chosen to clear — could not arm in it; its counts are what that gate said.
**`PassingCalloutGate.RankRadiusMetres` (350 m) is the ceiling and the monitor
ranks to it** — it used a literal 250 m, so the widened 300 m tower radius would
have been a number the gate could never see, silently capped at the window. It
is also where tracking starts, so a test pins that every kind's radius sits at
least `MinApproachMetres` below it.

**One SENTENCE is not said twice in five minutes, whichever feature carries
it** (`SameNameRepeat`, keyed on spoken name AND side). `PerFeatureRepeat` is
keyed on identity — kind, name AND position — which is right for a building
approached twice and useless when several DISTINCT features carry one name:
each gets its own track and each fires the same words.

Two independent sources of that collision, both measured:

- **Synthesized labels.** `NavdataFeatureSource` makes a "Cargo ramp" per
  single-linkage stand cluster, a "Fuel" per fuel cluster, a "GA ramp" per GA
  cluster. On routed taxis: KATL 12 callouts of which **"Cargo ramp" was five**,
  OMDB 7 with 2 repeated, NZAA 2 with 1.
- **Proper names from the installed scenery — the bigger half, and missed at
  first.** Across this machine's 109 airports with scenery features, **64 (59%)
  carry a repeated announceable name** and **301 of 1,328 (23%) duplicate one**;
  RJFF has **thirty** features called "Fuk City Hangar", EHAM fifteen "Amsterdam
  Hangars East", BIKF thirteen "DS Hangar Military". ⚠ The rule was briefly
  keyed on `NameIsGeneric`, on the strength of four airports where no proper
  name repeated, and that missed all of these.

**The side is part of the sentence.** The key is name + left/right, so
"Passing Fuel, on the left" and "Passing Fuel, on the right" both speak — two
buildings a pilot CAN tell apart. That is what keeps
`Two_same_named_buildings_150_metres_apart_are_tracked_and_announced_separately`
green, and only the SENTENCE is deduplicated: tracking stays per building (kind
+ name + position), which is what prevents the false pass a name-only track key
produced.

After: RJFF 1 callout instead of a row of thirty, BIKF 4, KATL 9 with 8 distinct
names. **KSFO is the control and is untouched — 7 callouts, 7 different
buildings.** Known cost: a genuinely different building sharing a name on the
same side inside the window is dropped (KJFK's two "Concourse B", 1.3 km apart);
it would have been the identical sentence. `Reset()` clears the memory;
**`RebaselineTracks()` deliberately does not** — what the pilot has been told is
a fact about the pilot, not about the catalog.

**There is no baseline and must not be one.** Parked beside a terminal the range
never closes, so nothing is recited. The baseline this replaced was a one-shot
5-minute timestamp that lapsed during any normal preflight, after which the
terminal the aircraft had been parked at all along was announced anyway. ⚠ An
earlier telling added "or pushed back from one" — FALSE for anything measured to
its stands: a navdata Fuel, Cargo ramp or gate-built Concourse IS its stands
(`SurroundingsGeometry.Nearest` measures to the nearest one), so an aircraft
that TAXIED onto one closed the range to a few metres, stood there, and on
leaving heard "Passing Fuel, on the left." with the side read off bearing
noise. That case is the closest-point rule's job (below), not a baseline's.

Six rules the gate cannot lose:

- **A track's identity is kind + name AND POSITION** — an incoming feature
  continues an existing track only within `SameFeatureMetres` (40 m) of that
  track's last-seen position, and the 5-minute repeat memory uses the same
  identity. Two announceable features can legitimately share a name (navdata's
  per-cluster generic "Fuel"/"Cargo", two same-named piers, several same-named
  scenery clutter clusters); keyed on the name alone, the nearer one's minimum
  made the farther one's still-closing range read instantly as "opening" — a
  false "Passing X". **Never widen that 40 m**: safety comes from
  `MergeRadiusMetres`, whose smallest value is Hangar's 40 m, so for a generic
  hangar pair the margin is zero, not "half" of anything.
- **The closest sample must itself have been ABEAM** (45°–135° either side),
  judged at the MINIMUM-range sample and never at the detection sample — at 40 kt
  with a 2 s poll that sample can sit 40+ m past the true closest point, where a
  genuinely abeam building already reads well past 135°. This is also what
  excludes a building approached tail-first during a pushback (the range closes
  backwards, then "opens" as the aircraft taxies away). A non-abeam minimum is
  consumed silently.
- **A closest point reached while STOPPED, or at zero range, is not a pass** —
  consumed silently, exactly like a non-abeam one (`IsSayablePass`). A sample
  below `MinSpeedKts` within `OpeningMetres` of the minimum means the aircraft
  stopped AT its closest point instead of driving through it (a fuel stand, a
  hold beside a hangar); a minimum at or inside
  `SurroundingsReport.ZeroRangeMetres` (3.81 m) has a degenerate bearing, so its
  side would be arbitrary — the Surroundings readout says "here" there for the
  same reason. Speed AT the closest point is the one input that tells a stop
  from a pass: a pass that arms at taxi speed and is only then held below
  `MinSpeedKts` is `PendingExpiry`'s case and still speaks. An unreadable speed
  counts as stopped, which can only withhold a callout.
- **The pass freezes the moment it arms.** `Evaluate` returns the distance and
  bearing the building had at its OWN closest point, not the sample that releases
  it. A pass held back by the 10 s global gap or by ground speed outside the
  band can fire 10–25 s later, through a turn; announcing the current bearing
  would name the wrong side, or a direction that is not a side at all. Because
  a pass only ever arms from an abeam minimum, what comes back is always left
  or right.
- **A pass that cannot fire is given up on**, after `PendingExpiry` (20 s from
  arming) — comfortably past the 10 s global gap and a late sample, short enough
  that what it describes is still beside the aircraft. Pass a building, stop
  inside its radius (below `MinSpeedKts` nothing may fire) and taxi on three
  minutes later, and the held callout named somewhere the aircraft no longer
  was. Checked ABOVE the speed/gap test, because in exactly that case the test
  below it is never reached. An expired pass is consumed silently.
- **A catalog swap re-baselines the tracks.** When the instance
  `TryGetCached` hands back differs from the previous sample's, the monitor calls
  `RebaselineTracks()`: a rebuild can change a feature's geometry BASIS (a
  stand cluster becomes a building outline), so a track carried across it sees
  a range STEP rather than the next sample of an approach — a premature pass
  one way, a lost one the other. It clears the approaches and KEEPS the fired
  memory and the global gap; a full `Reset()` there would let a building
  announced a moment ago be announced again.

Callouts are **silent on runway pavement**. `SuppressCheck` reads Takeoff
Assist, docking and the taxi states (`LandingRollout`, `LiningUp`, `HoldShort`,
`ProgressiveHold`, `BacktrackingOnRunway`/`BacktrackDeparture`), plus
`announcer.Suppressed` — but a takeoff flown without the assist, or a landing
without an exit plan, leaves all of those idle, so `RunwayProbe`
(`TaxiGuidanceManager.IsOnRunwayPavement`) asks the pavement itself. That probe
answers only from geometry that is ALREADY in hand and never builds a graph,
because its caller is the monitor's position handler, on the UI thread; null
means "nothing to ask".

**The probe keeps its runway shapes.** They are memoised by AIRPORT as well as
by graph instance, and answer when neither graph is available —
`RunwayShapeSource` owns the ordering (active graph, Where-Am-I graph, memo).
An Alt+Y or Alt+L at the airport builds the Where-Am-I graph through
`GetTaxiPaths`, which starts the background taxiway-name fetch; when that lands,
`OnAirportDataUpdated` nulls the Where-Am-I graph. (Until the warm-up stopped
building graphs, the probe's OWN warm-up was what started it.) Losing a graph
seconds after it answered is therefore the ORDINARY sequence, and keyed on the
graph instance alone the probe then answered null for the ~60 s until
`ShouldWarmProbe` allowed another warm-up — during which null does not silence
anything, so callouts were permitted on a runway (a landing with no exit plan,
a flight started on the runway). Runway pavement does not depend on taxiway
NAMES, so shapes built before the fetch are still right after it. The memo is
dropped only with the graph cache it shadows (`ClearWhereAmICache`) and
replaced when a graph for a different airport is probed — never by the name
fetch, which is the one invalidation it must outlive. `RefreshDatabaseProvider`
calls `ClearWhereAmICache` for exactly this reason: the same airport can carry
different runway geometry in the two databases.

**A database switch moves the generation.** `ClearWhereAmICache` drops the
Where-Am-I graph and the memo and moves `TaxiGuidanceManager.DatabaseGeneration`,
but deliberately leaves active guidance's own graph alone — a route being flown
keeps its graph. That graph was built from the previous database, and it records
the generation current when its INSTANCE was installed (`_graphGeneration`,
stamped only for a NEW instance — a rollout re-route hands back the same graph
and must not restamp it), so from the switch on the probe neither answers from
it nor re-seeds the memo from it (`RunwayShapeSource.Choose`); it once did both,
and the re-seeded memo — the old database's runways, filed under the new one —
outlived `StopGuidance`. A memo of another generation is never read. The memo
is ONE record, `RunwayShapeMemo` (airport, generation, the graph it came from,
the shapes), and `RunwayShapeSource.Resolve` is the whole probe step — which
source answers and what memo is left behind — pure and pinned by
`RunwayShapeSourceTests`.

A Where-Am-I graph obeys the same generation: `DescribeCurrentLocation` takes
the generation read with its provider as a REQUIRED parameter and caches its
graph only while that generation is current (`StoreWhereAmIGraph`, through the
same `RunwayShapeSource.MayStore` the warm-up's publish uses). Alt+L captures its
provider at the PRESS and builds on a pool thread, and one in flight across a
switch used to write the previous database's graph straight back into the cache
the switch had just cleared — answering later Where-Am-I presses from the old
database and handing the probe old runways to re-seed its memo from.

**The warm-up reads the runway rows, never a taxi graph.**
`TaxiGuidanceManager.PrepareRunwayShapeWarmUp` builds the shapes from the start
and runway tables alone (`RunwayPavement.BuildShapesFromRunwayRows`) and
publishes them to the memo. Centreline pairing in `TaxiGraph.Build` never reads
a taxi path or a stand — an empty graph returns from its parking and bridging
passes untouched — so `Build` with no paths and no parking IS that pairing, and
a test pins the shapes identical to the full graph's. The warm-up used to call
`DescribeCurrentLocation`, which returned "No taxi data" before building
anything at an airport with no taxi paths — 18,737 of fs2024's 41,411 airports
with a runway have none — so the probe stayed null there all session and
building callouts spoke on the runway during an unassisted takeoff or rollout.
Measured with a replica of the two pairing passes over those airports: 18,234
pair a centreline for every land runway from their start rows, 70 some, 393
none (386 of them because every start row lies within 200 m of every other, the
pairing floor), and 40 seaplane bases have no land start row. It also held
`_stateLock` across a whole graph build and, through `GetTaxiPaths`, started the
online taxiway-name fetch; it does neither now. An airport with no runways
publishes an EMPTY list, which answers "not on a runway" (right: there is none);
a runway whose start rows cannot be paired is invisible here exactly as it is to
Where-Am-I. The warm-up is PREPARED on the UI thread in the same turn that read
the provider (`AirportSurroundingsMonitor.PrepareRunwayProbeWarmUp`), so it
carries that provider's database generation, and one that straddled a database
switch is read for nothing and stored nowhere (`RunwayShapeSource.Publish`) —
nor is one that finishes after the monitor has moved on to another airport:
`Publish` keeps a warm-up's shapes only for the airport the probe is being asked
about (`TaxiGuidanceManager._runwayProbeIcao`, recorded by every probe read), so
a late warm-up for the previous airport can never evict the new one's memo and
leave the probe answering null for a minute. A side effect: the first Alt+Y —
and the first Takeoff Assist runway detection — at an airport builds its own
Where-Am-I graph again, exactly as both always did with the passing callouts off
(the default).

**Every `AIRCRAFT_POSITION` answer is a sample, judged where it lands.** The
2 s timer only ASKS (`RequestAircraftPosition`); `OnPositionReceived`, the
monitor's handler on `SimConnectManager.AircraftPositionReceived`, judges the
answer — its own request's, and any other feature made (ground traffic and
TCAS every 3 s, Where Am I, Look Around, the liftoff confirm). Each is a fresh
sample: the tracker measures distance between whatever samples it is given,
and every gate downstream is time- or distance-based, never
sample-count-based. The tick used to read `LastKnownPosition` straight after
asking — the PREVIOUS poll's answer — so every callout came a poll late, and
its ground flag came from yet another sample. The ground flag is now the
sample's own (`SimOnGround`), and the event is raised only by the case-4 frame,
the one that carries the surface fields, so surface, position and flag always
belong together. The monitor is the event's first permanent subscriber, so its
WHOLE handler is guarded: a throw would abort the multicast and every one-shot
`RequestAircraftPositionAsync` behind it (Alt+Y, Alt+L, the liftoff confirm)
would miss the answer. Both callouts are therefore POSTED to the UI-thread
`SynchronizationContext` captured at construction, never spoken synchronously
inside that handler: a one-shot behind it (Where Am I, Look Around) answers the
SAME sample and may call `AnnounceImmediate`, which would cancel a callout this
handler had just queued. Posting lets that interrupting readout speak first and
the callout follow it, exactly as it did before position-judging moved onto
the SimConnect thread. With both callout switches off nothing is asked for, and
an answer another feature asked for is not sampled either.

**The first sample of a flight is only recorded.** The first sample after a
liftoff, a `Reset()` or a pause in sampling (both switches off — turning either
back on forgets the last position, `SurroundingsSampleTracker`) has nothing to
measure it from — no distance for the surface gate, no jump test — so it is
only recorded, and the passing half acts from the next one. A sample whose
position is not a finite number does nothing at all.

`Taxiing` is deliberately NOT suppressed — a pilot under active taxi guidance
is exactly who this is for.

**Neither background job a position sample can start may run at a bad
moment.** One policy, `MayStartBuild(suppressed, groundSpeedKts)`, gates both
the first-time catalog build and the probe's own warm-up. The warm-up used to be
the heavier of the two: it held `TaxiGuidanceManager._stateLock` across the
taxi paths, the parking list, the runway rows and a whole graph build, and
ungated, the first ground tick after a touchdown started it at ~120 kt and the
next tick blocked the UI thread — the SimConnect pump, the queued announcer and
the hotkeys — for the length of it, during the rollout. It now reads two small
tables and takes the lock only to publish, but it still reads the database, and
one policy serves both jobs. Waiting costs at most a late FIRST callout.
**Never "fix" a busy lock with `Monitor.TryEnter` in the probe**: a null answer
does not silence anything, so lock-busy would PERMIT callouts on the runway —
and a Where-Am-I lookup (Alt+Y, Alt+L) still holds that lock across its own
graph build. The probe is read once per position sample (not at all on a suppressed one)
and that single read feeds both the warm-up decision and the silence;
`ShouldWarmProbe` is pure, retries at most once per `ProbeWarmRetry` (60 s)
while the probe still cannot answer, and never starts a second warm-up while
one runs.

The phrase is "Passing {Name}, {left|right}." — side only, no distance, no
advice — always queued (`Announce`), never `AnnounceImmediate`.

The gate forgets every track and every recent fire when MainForm calls
`AirportSurroundingsMonitor.Reset()`, which it does from **four** places — a
sim reconnect and an aircraft switch (`MainForm.AircraftSwitch.cs`), a database
switch (`RefreshDatabaseProvider`), and a **turnaround liftoff**, inside the
`_turnaroundDetector.ObserveEdge(…)` branch in `MainForm.Announcers.cs` beside
`_routeAdvisoryProximity.Reset()`. `Reset()`'s own XML doc lists all four; keep
the two in step.

The monitor also resets the gate itself, on an airport change, once per airborne
episode (a building still closing at rotation would otherwise read as "opening"
on the rollout), and on a position JUMP of more than `JumpMetres` (250 m — six
times the 41 m a 40 kt aircraft covers in one poll, so only a teleport, slew or
flight reload trips it, and the only cost of tripping it anyway is a forgotten
track, never a wrong callout). It re-baselines the tracks (`RebaselineTracks` —
the approaches go, the fired memory and the global gap stay) when the passing
switch is turned back ON: an approach recorded before the switch went off was
not watched while it was off, and read against the first sample after it could
arm a pass nobody saw happen.

### Surface-change callout — "Off the pavement, on grass." (opt-in, default off)

The one surroundings callout with a safety case rather than a convenience one. A
blind pilot cannot see where the taxiway edge is; the tester this was designed
with could not perform the grass half of its own acceptance test for exactly
that reason.

`SurfaceChangeGate` is pure (no clock, no sim access) and is driven from
`AirportSurroundingsMonitor` through `SurroundingsSampleTracker`, pure too,
which owns everything per-sample that needs no sim: the last position, the jump
test, the unreadable-sample guard and the two switches. The monitor judges
every `AIRCRAFT_POSITION` answer itself (`OnPositionReceived`), never
`LastKnownPosition`, so the surface, the position and the ground flag it acts on
are always ONE sample. `SURFACE TYPE` and `SURFACE INFO VALID` ride the
`AIRCRAFT_POSITION` definition. **Their order in that definition and in the
`AircraftPosition` struct is the contract**: last in both, same order, or every
field after the divergence reads from the wrong offset.

**Every OTHER writer of `lastKnownPosition` carries the two fields forward.**
The visual-guidance (505), flare-assist (508), taxi-guidance (507) and
takeoff-assist (506) streams each mirror their own frame into
`lastKnownPosition`, and none of them knows what is under the wheels. Built
field by field, the surface fields defaulted to 0, and `SurfaceInfoValid` 0 is
what the gate reads as "say nothing": while the monitor still read
`LastKnownPosition`, a loaded taxi route — taxi guidance mirrors on every frame,
the case this callout exists for — silenced it with no error and nothing in the
log. The callout no longer reads `lastKnownPosition`, but other features do, so
a new position mirror must still copy both fields from the previous
`lastKnownPosition`, as the 506/507 mirrors do for `Altitude`, and never default
them.

Five rules, each measured rather than chosen:

- **Only a change of FAMILY speaks.** `SurfaceFamilies` folds the sim's enum into
  Paved / Unpaved / Grass / Water / SnowOrIce / Unknown. Asphalt-to-concrete
  happened **four times on one 2.35 km LOWI taxi** (the GA apron is concrete,
  taxiway Alpha is asphalt) and carries nothing a pilot can act on.
- **Confirmation is by DISTANCE travelled ON the new surface** (`ConfirmMetres`,
  12 m), never time. A DA40 steers on differential braking, so a taxi is
  stop-start by nature and a "has held for N seconds" rule fires on a stationary
  aircraft. The distance is measured FROM THE FIRST READING of the new surface:
  whatever distance arrives WITH that reading was driven from where the old
  surface was last read, so none of it is credited. At the monitor's 2 s poll
  that distance is 10–15 m at taxi speed — a whole `ConfirmMetres` — and the
  first version credited it, so ONE reading confirmed: a wheel clipping the grass
  at a corner and coming straight back was announced. Now a single reading never
  confirms, whatever the speed; when nothing else is sampling in between,
  rolling on at 15 kt (15.4 m a poll) confirms on the second reading, at 10 kt
  (10.3 m) on the third — a denser real sample (ground traffic, TCAS, a hotkey)
  only adds readings and confirms at least as fast, never slower, since the
  rule is measured in metres, not readings. A stop on the new surface holds the
  evidence; a non-finite distance or ground speed adds nothing. The tests feed
  the gate at that SPARSEST cadence
  (`AirportSurroundingsMonitor.PollMs`) — the 2 m samples they fed before cannot
  tell the two rules apart.
- **Leaving the pavement is one surface; every other change is per family.**
  While the pilot was last told "pavement", every non-paved family — grass,
  unpaved, water, snow or ice — counts toward ONE excursion from the first such
  reading, and the reading that confirms it names it: mottled ground whose
  readings alternate grass and gravel is still "Off the pavement" (review A3-6;
  kept per family, each change reset the evidence and that drift was never
  announced). Back onto the pavement, and one non-paved family to another, need
  readings of that family, and a reading of the family the pilot was last told
  about resets whatever is pending — so flapping between grass and gravel off
  the pavement stays silent, and a single asphalt reading after a gravel one is
  not "Back on pavement.".
- **An enum value the table does not name is SILENT** and does not disturb what
  the pilot was last told. Only three values are measured live in MSFS 2024 — `0`
  concrete, `1` grass, `4` asphalt, confirmed against LOWI's GA apron, its
  08L/26R grass strip and taxiway Alpha — the rest is the published SDK enum.
- **The first surface of a session is a silent baseline**, as is the first after a
  position jump, a `Reset()`, or the surface switch being turned back ON. An
  aircraft that was PUT on the grass has not driven off anything, and whatever
  was driven while the switch was off was never watched, so it is not news when
  the switch comes back on. Turning the PASSING switch on never touches the
  surface gate: switching the convenience callout on must not cost this one the
  evidence of an excursion the pilot is driving right now. Re-assigning a switch
  the value it already has — the settings dialog assigns both on every OK — is
  not an edge and changes nothing.

**An unreadable sample never confirms.** A position that is not a finite number
is skipped outright — the monitor acts on nothing for that sample, and the last
READABLE position stays the one the next distance is measured from. A surface
type that is not a finite number is no family at all (never `(int)NaN`, which
.NET 9 and later saturate to 0 — concrete — so a NaN would have told a pilot on
the grass they were back on pavement), and a validity flag that is not a finite
number is not valid.

Three departures from how the neighbouring callouts behave, all deliberate:

- **Its own setting** (`SurfaceChangeCalloutsEnabled`), not the passing-callouts
  switch — that one names buildings you go past; losing this because someone
  turned the chatty one off would be the wrong trade.
- **NOT behind `SuppressCheck`.** Every other callout on this tick goes quiet
  during takeoff assist, landing rollout and docking — exactly the states in
  which running off the side matters most.
- **Runs before every airport-dependent guard** — no navdata, no catalog, no
  ICAO, so it still works at a field the database has never heard of.

Queued, not immediate: `AnnounceImmediate` discards whatever is being spoken, and
this codebase has been bitten repeatedly by one callout cutting another off
mid-word.

**One excursion, one phrasing.** On a landing roll and exit the rollout has its own
"Off pavement." alert (see "Off-pavement alert"), immediate and repeating, judged
from the navdata pavement map. With this callout switched on, a run into the grass
there was announced twice in two phrasings. While that alert has told the pilot
about the current excursion (`TaxiGuidanceManager.OffPavementAnnounced`, from
`OffPavementAlert.HasSpokenThisExcursion`), the monitor withholds its own
"Off the pavement, on …" sentence (`SurroundingsSample.LeavesPavement`) and logs
it; the gate still records the surface, so "Back on pavement." completes the pair.
Nothing else is withheld: where the rollout alert has not spoken (the wheels are
within its map margin, or no landing guidance runs) this callout speaks as before,
and the safety alert is never held back for it.

**Measured and REJECTED beside it (2026-09-22): uphill/downhill callouts.**
`GROUND_ALTITUDE` is an excellent sensor — 9x10^-10 m of drift over 10 s at rest,
and it resolved a 0.19 % apron drainage camber cleanly — but airports are graded
flat by regulation (ICAO Annex 14 caps taxiway longitudinal slope at 1.5 %).
Measured over two real taxis: EHAM 0.50 m of range over 5.59 km, steepest 40 m
grade +0.58 %; **LOWI, in an alpine valley, 0.03 m over 2.35 km, steepest
+0.006 %** — flatter than Schiphol. There is nothing for it to say. **Bridge
detection by elevation was rejected in the same pass**: crossing EHAM's
OSM-tagged taxiway V bridge (within 6 m of the way centre), ground elevation
moved 14 mm, aircraft altitude 17 mm and AGL 0.045 ft — the taxiway is at grade
and the road passes underneath in a cutting, so there is no hump to detect. OSM
`bridge=yes` tags exist on only **289** `aeroway=taxiway|runway` ways worldwide,
which makes bridges garnish where the data happens to exist, not a feature.

### Taxi to a place

The pilot can route to a feature — an FBO or hangar after landing, the fuel
island, a terminal — without the feature ever entering the graph. The Taxi
Assist form's destination-type combo gains **Place** (index 4, beside Deice
Area), and `PlaceListBuilder.Build` (pure, tested) resolves each routable
feature onto navdata pavement, **by position**, in this order:

1. a stand of the **selectable** list within `MaxStandMetres` (150 m);
2. failing that, a stand **only navdata lists** (`EnsureNavdataOnlyStands` —
   GSX's list excludes Vehicle and Fuel stands and drops those with no usable
   heading, which is exactly the kind of spot an FBO, hangar or fuel place ends
   at);
3. failing that, a taxi node within `MaxNodeMetres` (100 m) that
   `PlaceListBuilder.NearestRoutableNode` has cleared of hold-short nodes and
   runway pavement — the "nearest taxiway point" must not be on a runway. A
   hold line is recognised by navdata's own identity
   (`TaxiGraph.IsNavdataHoldShort`) as well as the node type, because the
   parking pass stamps `Parking` on any node within 100 m of a stand — a hold
   node beside a stand would otherwise pass as an ordinary taxiway point;
4. failing all three, the place is not routable and is not listed.

Among the stands in range it prefers one that is a MEMBER of the feature (a
concourse resolves to one of its own gates, the most central) and then one
whose type matches the place — GA-ramp or dock types for an FBO, hangar, office
or fire station, FUEL stands for fuel, CIVIL cargo stands for cargo (a
military stand is not a type match), gate types for a
terminal or concourse — else the nearest non-vehicle stand. Routable kinds are
Fbo, Hangar, Fuel, Terminal, Concourse, Cargo, FireStation and Office; never
Tower, Helipad, Apron, DeicePad or Other. (De-ice pads have their own
destination type.)

**A cargo ramp or concourse that only the navdata describes is not a place**
(`PlaceListBuilder.DuplicatesGateList`). `NavdataFeatureSource` builds a
"Cargo ramp" from each cluster of civil cargo stands and a "Concourse B" from
gate letters: each is a group of stands the "Gate, stand or parking" list already offers,
under a vaguer name, and as a place it routed to the group's most central stand
— which is not how a stand is assigned. KMEM listed 40 such "Cargo ramp" places,
one per cluster of its 156 unnamed cargo stands (live 2026-09-26). Such a
feature stays a place only when OSM, the scenery or GSX gives it a real name
(`HasProperName`, with the catalog's merged winner coming from that source), which
names somewhere the gate list cannot ("FedEx World Hub"). They are untouched as
READOUT features: Alt+L, the window and the passing callouts still say "Cargo
ramp, ahead and to the left". Fuel is deliberately exempt: with GSX supplying the
gate list, fuel stands are not in it, so a fuel place is the only route to one.

**Never resolve a place through a `(Name, Number, Suffix)` join.** The version
this replaced resolved onto a navdata stand and then looked for "the same"
stand in the selectable list that way. That identity collides — measured on
fs2024, 104 groups at 34 airports in navdata alone, the widest 4 km apart at
OIIE — so the route, docking and `gate.select` could go to a different stand
than the label named; and it usually found no twin at all, because GSX leaves a
ramp stand's `Name` empty where navdata's `P` maps to "Parking", which sent an
identifier-less spot to `gate.select` and produced "GSX could not prepare this
stand." on nearly every FBO route. Resolving against the selectable list by
position removes the join entirely.

Each entry reads "Narrows Aviation, FBO, Parking 12" — or "…, Gate 7A" for a
lettered gate, "…, Spot 12" for a letterless one, "…, nearest taxiway point"
when only a node was found — the place, its kind, and the stand the pilot will actually
be guided to. The kind word is left out when the name already says it ("Fuel,
Parking"), and for any place of the catch-all Office kind (office, admin, cafe,
restaurant — its name, proper or the model's own word, always says what it is), whose "airport office" only mislabelled it (live LOWI: "Burkia
Restaurant, airport office"); and a spaced dash in the name becomes a comma because
`RouteReachabilityMessages.SpokenDestinationName` cuts a label at its first
" - ". Duplicate labels get a "(2)" suffix.

It fills the same destination maps the gate branch fills, so Calculate,
`LoadRoute`, docking and the GSX stop offset need no Place-specific code:

- **A stand entry** targets the stand's own position and heading, exactly as
  the "Gate, stand or parking" type does for that stand.
- **A node-only entry** writes NO heading and NO lineup target, so arrival
  takes the "no lineup data — just stop" path instead of aligning the nose on a
  building, and docking is cleared.
- **`gate.select` is sent for a Place only when its stand carries a
  `GsxIdentifier`** — `TaxiAssistForm.ShouldSendGateSelect(destinationTypeIndex,
  spot)` is the one pure rule Gate and Place share. A navdata-only stand has no
  identifier and GSX is not asked.
- The same two stand filters the Gate list applies — wingspan fit and
  hide-occupied — apply to a Place, so it cannot route a heavy onto a commuter
  stand or onto an occupied one.

**Loading.** The list is built from the surroundings catalog. When the cache has
no fresh catalog for the airport, the form starts ONE load (`LoadPlaces`) off the UI
thread and rebuilds the list when it lands; meanwhile it lists from the catalog it
last loaded for the same airport, if any, so a filter toggle or a gate-source move
never empties it. A load that settles never starts another (`_placesSettling`), so a
cache still remembering a failed build cannot spin. A foreground load says
*"Loading places for {icao}."* and then the count, or *"Places could not be loaded
for {icao}."* / *"No places to route to at {icao}."* (`DescribePlaceList`).

**Late OSM buildings.** `OnlineFeatureStore.FeaturesUpdated` reaches the form as
`OnSurroundingsInvalidated(icao)`, which reloads a showing Place list in the
background (after the pilot closes the dropdown, if it is open). A background
reload speaks only when the list changed (`DescribeBackgroundPlaceRefresh`), and
becomes a foreground one if the pilot switches to Place while it runs.

**The pilot's selection survives a rebuild or is cleared, never replaced.** After a
reload the previous label is put back if the new list carries it. If it does not,
NOTHING is selected (item 0 plus Calculate would route, and `gate.select`, somewhere
the pilot never chose) and the pilot hears *"Places updated. Please choose the
destination again."* (`PlaceListUpdatedMessage`) — usually a rename, a late OSM name
absorbing a synthesized one. A selection the pilot had deliberately cleared stays
cleared. A destination restore or a gate-source move that lands while the list is
still empty hands its label to the running load (`_placeToReselect`); a restore stays
silent throughout.

### Overpass mirrors — a regional instance must never be in the list

**A REGIONAL Overpass instance — one serving a country extract — answers a query
about anywhere outside its extract with HTTP 200, an empty element list and NO
`remark`.** `OverpassClient.ClassifyBody` cannot tell that from a genuine
"nothing there", because for some queries an empty result really is the right
answer. The damage is downstream: `OnlineFeatureStore` caches it as `Served`
with `Degraded` false, so "this airport has no buildings" stands for the whole
session and the passing callouts go silent, while `OsmTaxiSource` reports a
successful fetch that adopted no names.

`overpass.osm.ch` (Swiss OSM association, Switzerland extract) was in the list
and was removed 2026-09-22 after being measured doing exactly that: EHAM's area
query, EHAM's `around:3000` fallback and KATL's taxiway query all 0 elements and
no remark, against LSZH's 77 — Zurich being inside its extract. Because it
answered in about a SECOND while the planet-wide mirrors were returning 504, the
cooldown map promoted it to FIRST for every later airport in the session. One
process, eight airports: KJFK 0, KATL 0 in 1.1 s, EGLL 0, KORD 0, OMDB 0,
LIRF 0, KTIW 0 — and LSZH 80. A fast wrong answer beats a slow right one every
time, which made it the worst possible member of that list. The pilot's own
`taxi-augment.log` showed `+osm=0 disagree=0` at every airport of that session
against `+osm=363 disagree=40` at OMDB eight days earlier — same airport, same
database.

Two defences, deliberately at different levels: the list no longer carries that
instance, and **`PostAsync` no longer BELIEVES an empty answer until ONE more
FRESH mirror has been asked, returned unconfirmed at once if none remain** —
if that one has elements, it had the region and the first did not — which
covers regional instances nobody has identified yet.
**One, never a sweep:** asking every remaining mirror, cooled-down ones
included, made a genuinely empty small field cost up to six round-trips, which
held the taxiway fetch's `Task.WhenAll` (and the apt.dat names that had already
landed) past the taxi dialog's bounded name wait. So a cooled-down mirror is
never asked just to confirm an empty, a confirmation that fails is not retried,
and with no fresh mirror left the held answer is returned at once. The list
holds planet-wide instances only (pinned by `OverpassRegionalMirrorTests`), so
the confirmation is the backstop, not the defence. The empty answer is then
believed: a strip with no mapped hangar, apron or tower is a real answer, and
failing it would have the store retry it every five minutes for the session.
A caller that gives up DURING the confirmation gets that held answer too, never
null: it is already a well-formed answer from a mirror that worked. For the
taxiway-name fetch that is its whole answer, so an airport OSM genuinely has
nothing for comes back empty rather than as a failed source, and the same is
true of the buildings fetch, which is now one query too. A mirror answering empty is
**never blacklisted** for it: that is no evidence the mirror is ill.

**Neither defence touches a query string**, and none ever should: the one change
to a shipped Overpass query in this feature's history (`out tags geom center`)
cost every taxiway name at every airport.

### The OSM buildings query

**The buildings have their own request, store and event, and must never ride
the taxiway-name query again.** Fused into it, the feature cost that query
three ways, all measured:

- `out tags geom center` returned ways with **no geometry**. Overpass honours
  only the LAST geometry modifier, so adding `center` for the building centroids
  silently dropped the vertex arrays every OSM taxiway name is derived from.
  `OsmTaxiSource.BuildQuery` is byte-identical to its pre-feature text and ends
  `out tags geom;` (pinned character for character by a test). A building's
  position comes from its outline — the centroid, when it lies inside — or else
  the centre of its `bounds`, never from `center`; the building queries
  themselves end `out body geom;` (see below).
- A mirror with no area database answered the whole fused query with an empty
  HTTP 200, which was then cached as "this airport has no taxiway names".
  `OverpassClient` now treats a body whose `remark` starts "runtime error" as a
  FAILED mirror and rotates on.
- Taxiway names waited on a second round-trip before being returned.

**Neither `FetchAsync` may throw on a bad body.** `OverpassClient.ClassifyBody` passes
anything that is an object with an `elements` array and no "runtime error"
remark, which is not the same as being parseable: an element with no `type`, a
non-array `geometry`, a coordinate that is not a number. Before `OverpassClient`
was extracted, `Parse` ran inside `OsmTaxiSource`'s per-mirror try, so such a
body simply failed that mirror; extracted, it threw out of `FetchAsync` into
`Task.WhenAll` in `AugmentingAirportDataProvider.FetchCoreAsync` and discarded
the SUCCESSFUL apt.dat result together with the cache write, the name merge and
`AirportDataUpdated` — for pilots who never use the surroundings feature at all.
Both sources now catch, `Log.Warn` once with the ICAO, and return null, which is
what "this source failed" has always meant on both paths. **That is true of the
RETURN VALUE, not of the mirror rotation**, and the difference is deliberate: on
`main` an unparseable body marked THAT MIRROR failed and the next one was tried,
whereas the catch is now outside the mirror loop, so the source gives up with no
retry and no cooldown mark. Rotating would buy nothing — a body shape that
breaks `Parse` is a protocol-level change every mirror shares, not one mirror
being ill — and the apt.dat result surviving is the whole point of the fix.

`OsmFeatureSource.BuildBoxQuery` asks every building clause, named buildings
included, inside the navdata airport box grown `BoxMarginMetres` (500 m; the box
is the exact hull of the airport's own records, so at KTIW its own control tower
sits 15 m outside it), and `KeepInsideBox` keeps only what falls inside that
same grown box — a relation the box caught by one edge, or a filling station on
the road outside the field, must never become "Fuel, ahead". Every embedded
coordinate is `InvariantCulture`-formatted: `.` in a custom numeric format is
the decimal-point PLACEHOLDER, so a comma-decimal locale would emit a clause
every mirror answers 400 to.

**Why a box, not the aerodrome AREA it replaced (2026-09-25).** An audit run
with OSM across all 360 airports with installed scenery stalled: overpass-api.de
and its lz4/z hosts refused this machine's TCP connections, kumi and
private.coffee timed out even on a one-node query, and the one mirror answering
— overpass.openstreetmap.fr, 1-2 s, full planet — has NO area database, so it
answered the area query with `runtime error … area_tags_local.bin` (a failed
mirror). The area query and its `around:3000` fallback both depended on luck: the
area needs an area database and an `icao=` tag on the RIGHT aerodrome (live UKRB
and UKRK named fields 1,279 km and 4,171 km away), and the 3 km radius reached
only part of a large field like KDEN. A bounding box needs neither, so every
planet-wide mirror answers it, and it is fast: 1.3-3.3 s at EGLL, KDEN, KATL and
KTIW against the area query's 17-23 s. The area query is gone entirely: an
airport navdata gives no box gets no OSM buildings (`FetchAsync` asks nothing
without a box), because the catalog builder only fetches for an airport navdata
describes and the `icao=` tag is exactly what landed on the wrong aerodrome.

**The buildings query gets 20 s per mirror, the taxiway query 12 s**
(`OsmFeatureSource.PerMirrorTimeout`, passed to `OverpassClient.PostAsync`; the
client's default stays 12 s): wide of the box query's measured 3.3 s, and three
mirrors fit in `FetchBudget` (60 s). **A mirror's TCP connection gets 5 s**
(`OverpassClient.ConnectTimeout`, on the handler `OverpassClient.CreateHttpClient`
builds for both OSM readers): Windows' own connect timeout is 21 s, and three
refusing overpass-api.de hosts spent the whole budget before a working mirror
was asked. A mirror that accepts the connection still gets the full per-mirror
timeout to answer.

**Both building queries end `out body geom;`, never `out tags geom;`.** The
`tags` verbosity prints ids and tags only — no coordinates, no members — and
`geom` puts coordinates back for nodes and ways but has nothing to hang a
relation's geometry on. So under `out tags geom;` a multipolygon RELATION (a
terminal with a courtyard, an apron whose edge is split across several ways)
arrived as type, id, `bounds` and tags alone — measured live 2026-09-22 against
KATL relation 10189710, "Domestic Terminal" — and could only be measured to the
centre of its bounding box; an apron mapped that way could never contain the
aircraft. Under `body` each way member carries its own `geometry` array, and
`OsmFeatureClassifier` joins the members whose role is `outer`
(`OsmRingAssembler.LargestRing`): open ways end to end, a way whose END meets
the chain walked backwards; a way closed on its own is a ring as it stands and
never joins another; a chain a way's END brings back to a node it already
passed — two outer rings touching there, which OSM allows — splits into two
rings rather than running on as a figure-eight whose shape would depend on
member order; a chain that never closes is dropped. The LARGEST ring is the
footprint; inner ways (courtyards) never count. A way or member with a gap in
its geometry is never joined across it, and no ring at all falls back to the
bounds centre, as before. It is still ONE output statement with ONE geometry
modifier (`body` is a verbosity, not a geometry modifier); the only thing
`body` adds to a way is a `nodes` array of node ids, which no parser reads, and
a node is unchanged. The TAXIWAY query keeps `out tags geom;` byte for byte.

`OnlineFeatureStore` is the tier's cache: per ICAO, in memory only, one fetch in
flight per airport. `SurroundingsCatalogBuilder` STARTS the fetch before its other tiers
(`Prefetch`, which returns at once) and asks `GetAsync` for the answer after the
scenery tier, waiting only for what is left of `CatalogWait` (3 s from the
prefetch; `RemainingWait`, never negative) — so the catalog includes the
buildings when the mirror is quick, or merely answered while the scenery package
was being read, and builds without them when it is not; `FeaturesUpdated` then
invalidates that catalog once the fetch lands. `Prefetch` arms NO
`FeaturesUpdated`: the event is owed only to a caller that GAVE UP waiting, and
armed at the prefetch, an answer landing during the scenery scan would
invalidate — and so discard — the very build about to include it.

- **A failed fetch is not an empty airport.** Every mirror refusing means
  `FetchAsync` returns null, which is remembered for `FailureMemory` (5 minutes)
  and retried. Caching the empty list instead would silence an untagged
  aerodrome — the one that takes the fallback path every time — for the whole
  session. A fallback that ANSWERS with zero elements is an empty, non-null list
  and is cached as such.
- **"Retried" is only true end to end because of the degraded lifetime.**
  `GetAsync` reports an `OnlineFeatureStatus` alongside the features —
  `Served` (a mirror answered, with buildings or with the fact that there are
  none), `Pending` (the caller's wait ran out; the fetch runs on), `Failed`,
  `Disabled` — and `SurroundingsCatalogBuilder` marks the catalog `Degraded` on the
  middle two, so `SurroundingsCatalogCache` expires it after
  `DegradedLifetime` and the next `GetAsync` asks the store again. Without
  that, a null fetch raised no `FeaturesUpdated` (the continuation requires a
  non-empty result), nothing invalidated the airport, and the careful
  null-versus-empty distinction above bought nothing: the OSM-less catalog was
  simply the catalog for the session. A late fetch that SUCCEEDS still
  invalidates at once through `FeaturesUpdated`, unchanged. The status is what
  the caller needs and cannot derive: an empty list is the honest answer for an
  airport with no mapped buildings AND the answer when nobody replied.
- **`Clear()` runs on a database switch**, beside `surroundingsCache.Clear()`,
  because the box a fallback result was filtered against comes from the navdata
  database. It bumps an epoch and drops in-flight entries; a fetch that started
  before the `Clear()` writes nothing back and reports nothing.
- The give-up is `task.WaitAsync(maxWait)`, never
  `WhenAny(task, Task.Delay(…))` — the house rule; the latter arms a timer
  nothing cancels when the fetch wins.

### The scenery tier — readers, clutter nets and caches

**Record layout** (`BglPlacementReader`, measured 2026-09-06 on Orbx KTIW,
imaginesim KATL and Axonos KJAC; the 92-byte variant 2026-09-20). A BGL opens
with magic `0x19920201` and a `0x38`-byte header whose section count sits at
`+0x14`; the section table that follows is 20-byte entries, and only the
SceneryObject section (`0x25`) matters. Its entry gives a subsection count,
offset and size; each subsection entry ends with the offset and size of its
placement data. Inside that data, records are `[id:u16][size:u16]` and a
LibraryObject is id `0x0B`: longitude at `+4`, latitude at `+8`, heading at
`+22`, and **the model GUID is the 16 bytes immediately before the trailing
4-byte scale field, i.e. at `size − 20`**. Two layouts are in the wild — the
classic 64-byte record (GUID at `+44`) and the 92-byte record the MSFS 2024 SDK
writes (GUID at `+72`, where `+44` holds the latitude as a double instead), so a
reader fixed at `+44` reads garbage from the newer one: it resolved 0 of 7,557
placements at iniBuilds LMML. `size − 20` is right for both. Measured across
~35 Community packages, 33 use 64-byte records and 2 (iniBuilds LMML, Glideslope
KMEM) use 92-byte ones.

**Neither reader loads a whole file, and there is no size cap.**
`BglPlacementReader.Read(Stream)` seeks the header, the section table and the
SceneryObject subsections only; `ModelLibNameReader` streams the file looking
for the ASCII bytes `<ModelInfo` and decodes only each tag (≤ 1 KB) — as UTF-8,
the XML's own encoding (Latin-1 only for a tag that is not valid UTF-8, rather
than replacement characters), with the name's XML entities (`&amp;`, `&#233;`)
unescaped, so a name reaches speech as its author wrote it. None of the 26,098
names in 35 installed airport packages needed either (measured 2026-09-22): this
guards the next package rather than fixing a current one (review SI-8). The old
whole-file Latin-1 string cost ~3× the file size and forced a 600 MB skip that
dropped the model library — every name — of ten real airport packages. Both are
bounds-checked at every step: a truncated or foreign file yields whatever parsed
cleanly, never an exception. `BglPlacementReader` is additionally bounded by a
CUMULATIVE byte budget per call (`DefaultMaxTotalBytes`, 128 MB), not only per
buffer — a corrupt or hostile file can declare millions of small, individually
in-bounds entries that all point at one region, which would otherwise refill a
64 MB buffer millions of times.

**One parser.** `BglPlacementReader`'s `ReadOnlySpan<byte>` overloads DELEGATE
to the stream ones and exist for the tests. As a second implementation they had
already drifted: they clamped a truncated entry to the file where the stream
reader rejects that entry whole, and they had no per-subsection cap — so tests
written against them were pinning a parser no production caller runs. Never
throwing is not the same as always finishing, either, which is why
`Read(stream, out bool complete)` exists; see the persist rule below.

**Two clutter nets, and both are needed.** No word list can tell a baggage
dolly named after the cargo ramp it serves from a building; no structural rule
can tell a 46-part terminal from a 41-container blob, because both are one dense
cluster.

- *Lexical*, in `SceneryModelNameClassifier`: a stop word ("interior",
  "dolly", "container", "tug"…), a stop-list phrase (fences, lights, vehicles,
  jetways…), or no kind word at all condemns the model. Every rule is pinned by
  a measured package name in `SceneryModelNameClassifierTests` — **extend that
  table first**. Every regex is `static readonly` + `CultureInvariant` (the
  tr-TR dotless-i trap) and none is built per call. Hangar is decided first —
  "Narrows Aviation Hangar" is a hangar, not an FBO — and then a name goes
  through `FeatureLexicon.NamedKind`, the ONE order every tier reads a name
  in: **Cargo, then Fbo, then Concourse**, all before Terminal. The OSM tier
  (`TerminalKind` and the named-building branch) and
  `GsxTerminalFeatureSource.KindOf` call the same function, because the
  catalog never merges across kinds — a "Cargo Terminal" or a "DHL Aviation"
  read as two kinds by two tiers is one building listed twice. Cargo leads
  because "DHL Aviation", "Menzies Aviation Cargo" and "Virgin Atlantic Cargo"
  are cargo operations whose names also carry an FBO word, and a "Cargo
  Satellite" is no passenger pier; Fbo precedes Concourse because "pier" and
  "satellite" are shapes any building can have. An FBO word is vetoed by an
  office or government word (`FeatureLexicon.IsFboName`: "Civil Aviation
  Authority", the "City of Atlanta Department of Aviation" operating a
  terminal, KSEA's "Port of Seattle Aviation Maintenance" — a port authority is
  a government body), and there is no bare "atlantic" (EGLL's "Virgin Atlantic Upper
  Class" was an FBO). The FBO chains — brand names that ARE FBO operators:
  Signature, Million Air, Sheltair, TAC Air, Clay Lacy — are FBO words; the
  fuel brand Avfuel is not (an "Avfuel" fuel point is Fuel, and one facility
  must not come out as two kinds). The prefilter asks only the POSITIVE
  patterns (`KindWordPatterns`) — a veto would let one extra token turn a
  match off, and `MightBeFeature` must stay a superset of what `Classify`
  accepts. One de-ice pattern (`FeatureLexicon.Deice`: deice, de-ice, de ice,
  deicing, deicer) serves the OSM and scenery tiers — the scenery copy had no
  "deicing". It matches WHOLE words, and that is a trade-off: the trailing
  word boundary keeps out "de" followed by a word that merely continues past
  "ice" ("Hangar de Icelandair") and, with it, a glued compound — "Deicepad"
  is not read as de-icing, which the OSM tier's old `de-?ic` did (the scenery
  tier never did: its tokenizer splits only a camelCase "DeicePad"). The
  concourse words are ONE array, `FeatureLexicon.ConcourseWords`: the
  `Concourse` pattern and the keyword set the spoken name is built from are
  both made from it, so a word the kind test accepts can never be one the
  namer lacks — pinned by
  `Every_concourse_word_in_the_shared_list_is_classified_and_named`, which
  walks that array. A concourse or terminal is named from the keyword that
  DECIDED its kind: `mk_eidw_Terminal_1_pier_2` is Concourse "Pier 2", never a
  Concourse "Terminal 1" beside the terminal's own Terminal "Terminal 1" — the
  catalog never merges across kinds, so Look Around said "Terminal 1" twice.

  The audit of all 360 airports with installed scenery (2026-09-24) added, each
  pinned by its measured model name: ground equipment and parked vehicles
  (`gse` — every iniBuilds/MK `GSE_` model is equipment, and as a vendor token
  it let a Signature-branded GPU become an FBO — `veh`, `vh`, `semi`, `tt`,
  `ud`, `trailer`, `cont`, `uld`, `iveco`, `deicer`, `racks`, `anim`, `prop`,
  "fire engine", a freighter model like `B763F`); ships (`ship`, and Project
  Coastline's `12_Cargo2`, a leading number then "cargo"); masts named "…
  tower" (`radar`, `ils`, `radio`) so they are not the control tower; city
  landmark packs (`ldm`, `waw`, and Orbx's `merged`/`rg`/`dm`/`landmarks`
  naming, none of which any airport package uses); and `poi`, which MK Studios
  and iniBuilds put on landside landmarks — skyscrapers, road filling stations,
  a marine pier. A second pass (2026-09-25) read every kept name of that audit
  by eye and pinned the props still getting through, several of them routable
  Places: brand-carrying props (KATL's `…_signature` benches, bins, flower
  pots and seated people read as FBOs; `wall`, `trolley`, `entryboard`, the
  SBSV tanks and booths), taxi guidance signs (MK's `TGS`, SimNord's
  `taxisign`), fire-training wrecks and planes (`wreck`, `plane`, "training
  aircraft", `Fire_737`), masts (`lamps`, `ventilation`, `dme`, `comm`, "steel
  tower", `pkw`), landside fuel (`costco`, `propane`, `curbs`) and cargo-area
  dressing (`pipes`, "cargo box", `details`, `model`, `terrain`, `various`, `empty`,
  `doors`, "parking lot"); the freighter test now also reads a separated
  `B777_F`. `canopy` is deliberately NOT a stop word: KATL's
  `concourse_t_canopy_01` is part of Concourse T; nor is a bare `box`, because
  `KLAX_TheBoxTerminal` is KLAX's terminal. Vendor sublayer codes (`vt`, `ot`, `pg`, `dk`, `lk`, `kg`,
  `pw`, `dd`, `prg`, `vrm`, `cas`) are stripped like vendor prefixes, and
  "cluster" is dropped from a name once its kind is decided (after, never
  before: dropping it first could complete a kind phrase the prefilter never
  saw). Recorded residuals: an unmarked skyscraper ("Albahar Tower", "Imperial
  Tower" at city heliports) still reads as a tower, and KJFK's "Tower Air"
  building is a Tower. Some packages give the scenery tier nothing, correctly
  or by a known gap: ZBAA places no named building at all (lights, chairs,
  cars); LEMD and HECA abbreviate ("Term1", "term3r"); Kuwait, Punta Cana and
  others glue words ("firestation2025", "northhanger2", "oldhangar"). Reading a
  kind word inside a glued token was considered and NOT done — the same rule
  reads "libarationtower2" (a Kuwait City skyscraper) as a control tower and a
  glued "firetruck" as a fire station — so those airports get their buildings
  from navdata, GSX and OSM.
- *Structural*, in `SceneryPackageIndexer`: a name scattered over many separate
  clusters is ground equipment. The cap is picked by kind first —
  `MaxClustersHangar` 40 / `MaxPlacementsHangar` 200 for hangars whatever their
  name (a real field has dozens), else `MaxClustersGeneric` 8 /
  `MaxPlacementsGeneric` 40 for a generic label and `MaxClustersProper` 3 /
  `MaxPlacementsProper` 12 for a proper one. A real building becomes one
  feature **per spatial cluster**, never a package-wide average — that put MK
  Studios BIKF's seven "DS Hangar" buildings, 2.3 km apart, at a single phantom
  point between them.

**The airport's ICAO goes with the vendor prefix it ends** (`mk_bikf_…`,
`iniscene-egss-…`, `KTIW_…`) — and so does the PACKAGE's own ICAO, read from
its `<vendor>-airport-<icao>-…` folder name
(`SceneryModelNameClassifier.PackageIcao`), because a package's models carry
its airport's code where it also covers a neighbour (KLAX's
`KLAX_HIGHWAY_HANGAR` beside heliport CL02 is "Highway Hangar"). Some authors
put the ICAO LAST: `DHL_YSSY`,
`Security_DHL_yssy`, `TankOil_KPHX`. Stripping everything up to it threw those
buildings away whole, so when the words after the ICAO hold no kind word and
the words before it hold one ON THEIR OWN, only the ICAO token goes (review
SI-3). "On their own" is load-bearing: `MightBeFeature` knows no ICAO and sees
the whole name, so a kind phrase completed across the gap (`Jet_KXYZ_Centre`)
would be a name `Classify` accepts and the prefilter had already rejected.
Measured over all 26,098 model names in the 35 installed airport packages
(2026-09-22), the rule affects five and names four: YSSY "DHL" and "Security
DHL" (single placements ~100 m from its cargo stands), YSSY "Cargo Rwy"
(`cargo_rwy25_yssy`, the author's own words, one placement 221 m from stand G61
— a recorded residual, beside EIDW's pre-existing "Rwy 28 Poi Bud 2 Cargo":
runway designators inside a model name are a separate lexical question), and
KPHX "Tank Oil"; the fifth, `Fuel-truck_KPHX`, stays clutter. What the rule owes
these models is that they are no longer DROPPED: their names follow the
classifier's existing rules, so a terminal keeps its keyword-plus-designator
name — a constructed `Main_Terminal_KSEA` is "Terminal", the name its sibling
parts share — and `Hangar_KTIW_02` is "Hangar 2".

**`FeatureKind.Terminal` and `FeatureKind.Concourse` are exempt from the
PLACEMENT cap** (`PlacementCapApplies`), and the exemption is **by kind** on
purpose. Authors routinely model a terminal as dozens of separate parts standing
in one place, which the classifier deliberately collapses onto one name — so
counting them as "too many placements" threw away the building a pilot most
wants named. Measured across 34 Community packages: NO terminal or concourse
group was clutter, while the cap had dropped EDDB's "Terminal A"/"B"/"C"
(46/49/49 parts, one cluster each) and its generic "Terminal" (175 parts in one
764 m cluster), KPHX "Terminal L" (21 parts at a single coordinate) and KATL
"Terminal E". Every group the cap legitimately removed was ground equipment
(EIDW's 41 containers in one 252 m blob, KPDX's 130 "Ramp Cargo Fedex", KMEM's
40 "Trailer UPS", ENGM's five "Ground Fuel N" fleets). The CLUSTER cap still
applies to every kind, and EGSS's real 4-cluster "Inflite Jet Centre" is an
accepted, recorded residual. Same measurement, end to end: 308,833 placements →
837 features before the clutter rule → 533 after.

**The cache stores RAW placements (schema 4).** Each model name that could name
a feature, with every point it was placed at — nothing in the cache is
classified. So the airport that ASKS decides the names ("KPWT_Hangar_07" is
Hangar 7 at KPWT and somebody else's building at KTIW), and a change to HOW a
name classifies reaches a pilot whose cache is already warm. One axis is not
free that way: which names are cached is `MightBeFeature`'s verdict at BUILD
time, so **widening the classifier's kind keywords needs a
`CurrentSchemaVersion` bump**. **2 → 3 is that rule firing for the first time:**
moving the classifier's Concourse leg onto the shared `FeatureLexicon.Concourse`
taught it "flugsteig", which the private copy it replaced did not know — so
every schema-2 cache was built with each Flugsteig model already filtered out,
and only a bump can get it back. **3 → 4 fired it again:** `FeatureLexicon.Fbo`
gained sheltair, tac air, clay lacy and a glued "millionair", and
`FeatureLexicon.Deice` gained deiced, deicer and deicing. A document of the
CURRENT schema with no
`Models` key at all deserialises to null and is rebuilt; `"Models":[]` is a real
answer and is believed; a document of ANY older schema is rebuilt whole, never
partly believed. Written to a `.tmp` and moved into place, so a crash never
leaves a truncated cache to be read as a package with fewer buildings.

**Which package.** `SceneryPackageLocator` returns the folders
`airport.scenery_local_path` names — never the whole Community tree. An MSFS
2024 navdata build records that column for NO airport, so `SceneryPackageCensus`
answers instead, from where each package's objects stand: a HEADER-ONLY pass per
BGL (section table and placement subsections, never a model library's bulk),
counting placements into 0.005° cells, disk-cached per package on `layout.json`'s
length and mtime. A package scores by the cells that reach the airport box grown
300 m (by `GrownBox`, the one margin conversion
`AirportFacilities.ContainsPoint` and `CurrentAirportResolver` share, at the
box's own latitude — the resolver alone used to convert at the aircraft's), and
needs `MinPlacementsInBox` (20) to count — below that is a livery's
hangar, a city pack's edge, or one static aircraft on the ramp. **Community
and, on MSFS 2024, `Community2024`** — the SDK's folder for 2024-only add-ons,
where iniBuilds, FlyTampa and Orbx put their 2024-native airports and TFDi its
MD-11; both come from the one `MsfsPackagesLocator.TryGetCommunityPaths` and are
scored together under one cap (a Community-only census reported "no installed
scenery package found" at CYYZ with FlyTampa's package on the disk, 2026-10-02;
on that machine 63 of 163 packages, and every 2024 airport, were in the second
folder). Official/OneStore is never scanned. Measured on a real Community folder
(the `Community2024` half is unmeasured):
40 scenery packages of 88 (the other 48 carry no `layout.json`, or a
`manifest.json` naming another `content_type`, and no BGL of theirs is opened at
all), 2,443 BGLs, 21.3 MB read, 2.58 s cold and 16 ms warm (measured before
a scan also parsed each package's own `layout.json` content list, review SI-1,
which a cold pass now adds and which has not been re-measured), and it
found the right package at KATL, EGLL, KJFK, LMML, EDDF, KSEA, EHAM
(`flytampa-amsterdam` — no ICAO in its folder name), OMDB, OMDU, EGSS and KMEM,
and correctly NONE at KTIW and KSNA. The census also runs on an MSFS 2020
database whenever navdata names no package for the airport. Whether a package
is scenery at all (its `manifest.json` `content_type`) is memoised on its
`layout.json` stamp, so a catalog build re-reads no manifest a package update
has not rewritten (review CL-8).

**A row that names nothing is dropped at LOAD, and an incomplete scan is NEVER
PERSISTED — by the census AND by the indexer.** The two caches carry the same
two rules for the same two reasons. A hand-edited or half-corrupted document can
be valid JSON and still hold a census row with no `Path`, or an indexer
`"Models":[null]`; indexed straight it threw out of the build and cost the pilot
the whole catalog, on EVERY call, because the document is memoised. And a file
that could not be read is a MOMENT — an exclusive lock, an antivirus sweep, a
package being updated — not a property of the package: cached, its short answer
is frozen under `layout.json`'s stamp until the package is next updated. For the
census that hides the package; for the indexer it is worse, because every
placement in the unread file resolves to "without a model name", so the package
yields no features at all and reads exactly like an airport with no buildings.
Both serve what they DID read for that call, and the indexer's status line now
carries `, 1 file unreadable` / `, 3 files unreadable` (pluralised, because a
screen reader speaks it) — the only sign a pilot gets. Three causes count.
A file that could not be OPENED, and a read a TRANSIENT I/O error cut halfway,
which `BglPlacementReader.Read(stream, out bool complete)` reports (it never
throws, so nothing else could see it). It reports `IOException` and
`ObjectDisposedException` ONLY: a malformed file, an out-of-bounds entry and a
spent cumulative byte budget are DETERMINISTIC, so they stay cacheable — calling
them incomplete would re-scan that package for the life of the install. And a
package that does not match its OWN `layout.json`
(`SceneryPackageDisk.UnfinishedLayoutFiles`, review SI-1): an installer writes
`layout.json` FIRST, with its final stamp, and the BGLs after it (33 of 35 real
packages measured), so every file that IS there reads fine and the scan looked
whole while its short answer was frozen under that final stamp. A BGL the
content list names that the walk did not find, or read at another length than
listed, makes the scan short, and the indexer's status then carries
`, 1 file missing or incomplete` / `, 3 files missing or incomplete`. The list
is opened through the same shared-read `SceneryPackageDisk.OpenShared` as every
BGL, because an installer may hold it. A listed BGL absent BESIDE a copy of
itself carrying one of the three MEASURED suffixes
(`SceneryPackageDisk.SwitchedOffSuffixes`: `X.bgl.disabled`, `X.bgl.off`,
`X.off`, compared ignoring case) is an option the vendor's configurator switched
OFF, not a missing file: measured on a real Community folder (2026-09-22), 24
listed BGLs in 6 of 46 healthy packages — Aerosoft EDDF and ENGM, iniBuilds
EGKK, EGLL and PHNL, Orbx KATL — are exactly that, a bare "listed but absent
means short" rule would have kept all six out of the cache for good, and none of
the 2,451 present BGLs has a sibling of any `<stem>.*` shape. Nothing broader
counts: an installer's staged `X.bgl.part` or `X.bgl.tmp`, a backup or a
same-stem `X.xml` beside an absent listed BGL leaves it unfinished, or a
half-installed package would be cached as complete. Paths compare IGNORING CASE
(the list says `scenery/global/scenery/modellib.bgl`, the disk
`modelLib.BGL`); the listed `date` is NEVER compared (it equals the installed
file's mtime for 0 of 2,451); a row outside the package, or deeper than the
walk's depth bound, is not held against it; and a `layout.json` that is absent,
unparseable or has no content list holds a scan to nothing. The census cache
went to schema 2 with this, so a row an earlier build froze mid-install is read
once more. Two recorded residuals: only Community packages were measured — an
MSFS 2020 Official package that `scenery_local_path` hands the indexer is not,
and one whose list names a BGL it does not ship as a plain file would read short
for good; and a file an installer PRE-ALLOCATES at its final size and fills in
afterwards passes the size check (unmeasured).
The indexer additionally MEMOISES an incomplete scan for
`SceneryPackageIndexer.IncompleteMemoLifetime` (5 minutes), so a 600 MB model
library is not re-read on every call, and gives the memo up afterwards so the
condition cannot outlive itself.

Both walks use the ONE `SceneryPackageDisk.BglFiles` —
`EnumerationOptions { RecurseSubdirectories, IgnoreInaccessible,
MatchCasing.CaseInsensitive, AttributesToSkip = 0, MaxRecursionDepth =
SceneryPackageDisk.MaxBglRecursionDepth }`. `IgnoreInaccessible`
because the `SearchOption` overload throws from the ENUMERATOR, outside the
per-file catch; `CaseInsensitive` because packages ship both `modelLib.BGL` and
`objects.bgl`; **`AttributesToSkip = 0` deliberately** — the default skips
Hidden and System files, and reparse points must be FOLLOWED, because add-on
linker tools put whole Community packages behind junctions and a census that
skipped them would find nothing for exactly the pilots with the most scenery —
and the depth bound (12; the deepest real BGL measured sits 4 levels down) is
therefore what ends a junction cycle. It is ONE field because the indexer is
handed a package the census found in Community, so bounding the walk in one and
not the other would simply move the cycle. `SceneryPackageDisk` owns every other
disk rule the two share as well — the `layout.json` stamp, the ONE shared-read
open `OpenShared` (shared for write and delete, since the simulator may hold the
file), `WalkBgls` (each BGL opened through it and handed to the caller's reader)
and the whole-file-or-nothing `.tmp`-then-move `PersistJson` — because each was
written twice and kept in step only by comment (review CL-4).

`MsfsPackagesLocator` is the one resolver of `InstalledPackagesPath`
FOR THE NAVDATA BUILD AND THE CENSUS (four locations, two per simulator;
`NavdataReaderBuilder` delegates to it) — `EFBModPackageManager`,
`AircraftCfgCatalog` and `GsxAirplaneProfile` each still parse `UserCfg.opt`
themselves. It opens the file `FileShare.ReadWrite | FileShare.Delete` and
closes it before its first `Directory.Exists`: it is the SIMULATOR's own
config, and since the census it is read while the simulator is running, where
a reader that permits no writer can make the simulator's own write fail. A
config that EXISTS but cannot be READ — the simulator holding it exclusively
for a moment, an access error — is reported apart from "nothing to read"
(`TryGetCommunityPaths`' `readFailed`), and `SurroundingsCatalogBuilder` marks the
scenery tier SHORT on it, so the catalog is degraded and built again after its
lifetime instead of standing as an airport with no scenery package: a read
that failed says nothing about whether the package is there. A config that
is absent, names no path, names a folder that is not on disk, or a packages
root with no Community folder is not a failure — nothing is owed, and a
rebuild would only find the same absence. Its `IndexOf` match also matches
`InstalledPackagesPathNextBoot`, and whether that line counts is the
CALLER's choice (`includeNextBoot`, passed explicitly with no default). The
navdata database build keeps it (`TryGetInstalledPackagesPath`, preserved
deliberately: it has always resolved its base path this way). The census
never does (`TryGetCommunityPaths`, the active key only — the rule
`AircraftCfgCatalog`, `GsxAirplaneProfile` and `EFBModPackageManager` already
applied — with no `includeNextBoot` parameter of its own, so no caller can
take the NextBoot line by accident): it reads while the simulator RUNS, and
the simulator writes the NextBoot line as soon as the pilot PICKS a new
packages folder in-sim — a folder that normally exists already — so the
first-existing rule scanned a Community folder the running simulator was not
loading (review SI-5).

### Settings & caching

| Setting | Default | Panel |
|---|---|---|
| `SurroundingsCalloutsEnabled` | off | Taxi Guidance |
| `SceneryIndexEnabled` | on | Taxi Guidance, with a read-only status TextBox — `"{icao}: {n} features from {package} ({n} placements, {n} without a model name)"`, plus `", 1 file unreadable"` / `", 3 files unreadable"` when a file could not be read and `", 1 file missing or incomplete"` / `", 3 files missing or incomplete"` when the package does not match its own `layout.json` (neither scan is cached), and `" (located by add-on folder scan)"` when the census found the package (in Community or Community2024) |
| OSM feature tags | rides the existing `TaxiAugmentEnabled` opt-in | — |

The scenery index is disk-cached under
`%APPDATA%\MSFSBlindAssist\scenery-index\<leaf>-<hash8>.json`, keyed on the
package's `layout.json` length + mtime (rebuilt when either changes) plus the
schema version, and hashed from the FULL package path so two installs sharing a
leaf folder name never share a cache file. The census shares that folder as
`census.json`. This is the user's own local package, so a disk cache raises none
of the licensing questions OSM data does. OSM feature data itself gets **no**
disk cache and stays in memory for the session, same as every other OSM datum
this app fetches.

### Rejected: base-library (Asobo) model-name index

A spike indexed 6,613 BGLs / 1,621 model names from the Official `fs-base*`
packages in ~10 s, to try to resolve the roughly-half of KATL/KJAC placements
that reference the base library by GUID. Of the unresolved placements at
KATL (16), KJAC (121) and KTIW (80), **zero** classify as a building — Asobo's
base library holds no generic airport buildings, only world landmarks
(a telecom tower, a cargo ship, military vehicles). One fact recorded for anyone
re-attempting this: the Asobo libraries are named `Asobo_*.BGL`, not
`modelLib*.bgl`. (The spike's second finding — that two of them are 1.2–1.4 GB,
past what a whole-file read can hold — no longer applies: `ModelLibNameReader`
streams, and the 600 MB skip that went with the whole-file read was removed
because it dropped the model library of ten real Community packages.)

### Invariants

- Surroundings features are **readout only** — never handed to
  `TaxiGraph.Build`, never a node, never a routing/hold-short input. The ONE
  way a place becomes a destination is `PlaceListBuilder`, which resolves it BY
  POSITION onto a selectable stand within 150 m, else a navdata-only stand,
  else a taxi node within 100 m that is neither a hold-short nor on runway
  pavement — the route target is the stand or node, never the building, and
  never a `(Name, Number, Suffix)` join.
- OSM buildings have their **own** request, store and event; never fuse them
  back into the taxiway-name query. OSM data stays in memory; only the scenery
  index (the user's own local files) is disk-cached.
- The OSM buildings query is ONE bounding box (the navdata box + 500 m) and its
  answer is kept only inside that box; with no box nothing is asked. Never bring
  back the `icao=` AREA query: a mirror without an area database cannot answer
  it (on 2026-09-25 that was the only mirror reachable), and its tag landed on
  the wrong aerodrome (UKRB, UKRK).
- Feature identity is the NAME **and** the distance together; a navdata
  concourse yields to the GSX feature built from the same stands. Geometry is
  donated in a merge only where it DESCRIBES the winner: a winner with
  `Members` never takes a ring; an unnamed ring and an apron/de-ice stand
  cluster are different features; two unnamed rings are one body only by
  containment; and a cluster with a member further out than
  `SameNameRadiusMetres` is a different feature, not a silently consumed one.
- The zone is the pavement the aircraft is ON — a named apron outline, else the
  ramp whose stands it is among, else any outline, else the nearest
  concourse/terminal — and what it is standing on is never ALSO offered as
  nearby. Under a ground zone the only ground left unsaid is an apron with NO
  name (that ramp's own pavement) and anything carrying the zone's own name; a
  synthesized "North ramp", a de-ice pad and every named place still speak, and
  with no ground zone an unnamed apron in range speaks as before. Nothing at
  zero range is given a direction: "{name}, here.".
- A model name is spoken only after `SceneryModelNameClassifier` has produced
  human text; raw `KTIW_*` / `concourse_a_02` strings never reach speech.
- Passing callouts are queued, fire at the closest point of approach (never one
  reached while stopped or at zero range) with no baseline, are frozen at arm
  time, are given up on after `PendingExpiry`, are
  re-baselined (never `Reset`) when the catalog instance changes, and are
  silent on runway pavement as well as under every guidance phase that already
  speaks. The runway probe keeps its shapes per AIRPORT so the taxiway-name
  fetch cannot blind it, and warms them from the runway rows alone, so it also
  answers at the airports that have no taxi paths.
- The catalog is never built on the UI thread, and neither background job a
  monitor tick can start may run during a rollout.
- The scenery scan opens only the packages `scenery_local_path` names, or the
  ones the Community census identified — never Official/OneStore, and never on
  the UI thread or a position update.

## Taxi Assist Form (route entry)

Opened via Input > `Shift+Y`. Tab order mirrors the way ATC says a clearance: where, where to, then the clearance as ONE ordered list of steps, in ATC's own words ([RTE-40]; stage 3 of the Taxi UI Redesign, 2026-11, which replaced the taxiway rows, their per-row Turn and "Hold short of runway" lists, the "Hold short" tick box and the Progressive Taxi "Terminator" block).

1. **Airport ICAO** — text input, auto-filled on open with the airport the aircraft is AT (`CurrentAirport.Resolve`, the answer Where Am I speaks); idents of any length.
2. **Destination type** — combo box, tested by index everywhere (0 to 4 keep their meaning, only the text changed in 2026-11): `Runway`, `Gate, stand or parking`, `Progressive Taxi (no destination)`, `De-icing area`, `Place`. Progressive Taxi now means only "this clearance has no destination".
3. **Destination** and its options — the runway or stand list (stands sorted by taxi distance, [RTE-31]), the gate search and stand filters, and the runway options (the Runway entry list, below; CAT 3 / low-visibility hold; full-length backtrack), hidden for Progressive Taxi.
4. **The step block** (`pnlSteps`, laid out by `LayoutStepBlock`):
   - **Step kind** (`cmbStepKind`) — `ClearanceStepEntry.KindItems`: "Via taxiway", "Left onto taxiway", "Right onto taxiway", "Cross", "Hold short of", index for index with `ClearanceStepKind`, each starting with its own letter.
   - **The name box** (`cmbStepName`) — its label, accessible name and description follow the kind (`ClearanceStepEntry.NameBoxLabel`: "Taxiway:", "Runway or taxiway to cross:", "Hold short of runway or taxiway:"); its items come from `ClearanceNameLists`, likely names first (`StepNameItems`): for a taxiway, nearest first in the heading's direction while no Via-kind step is entered, else the taxiways the last Via-kind taxiway meets (`TaxiGraph.GetConnectedTaxiwayNames`, nearest the aircraft first) and the rest alphabetically, the taxiway of an immediately preceding Via-kind step left out ([RTE-10]); for Cross, the runways (those the last Via taxiway crosses first) then the taxiways; for Hold short of, the runways then the taxiways and named holding points merged in name order ([HLD-23]), sign-read points included for every destination type ([HLD-18]; only for Progressive Taxi until main's 2026-11-24 reversal was merged, 2026-11-26), so the list no longer follows the destination type. Nothing is selected, so Enter never adds a name the pilot did not choose ("Choose a name first.", `ClearanceStepEntry.ChooseANameFirst`), except the nearest taxiway ahead preselected on an empty list for a Via kind, as the first-taxiway box did. A pick is a `ClearanceNameLists.Item` whose `Kind` says what it is, never its label.
   - **At (optional)** (`cmbStepAt`) — shown only for Cross or Hold short of with a runway chosen (`ClearanceStepEntry.ShowsAtBox`, the one rule a step's own At follows too, `HasAtBox`; Cross only until 2026-11-27), with the same list for both (`RefreshStepAtList`): "(none)", the taxiways that cross that runway (`GetTaxiwaysCrossingRunway`), then the painted holding points it is crossed from on the aircraft's side, "(holding point)" appended (`GetHoldingPointsCrossingRunway`). Its accessible name ("At taxiway or holding point, optional") is the same for both; its description follows the kind (`ClearanceStepEntry.AtBoxDescription`, set each time it is shown; Hold short of: "Optional: where ATC told you to hold short of the runway, …"). No access key; Tab reaches it from the name box.
   - **Add Step** — `AddStepFromInputs`: `ClearanceStepEntry.Build` makes the step, `AppendStep` adds it and speaks it once ("Step 2: cross runway 24L at P.", `ClearanceStep.Spoken`); the kind goes back to Via, the name box is refilled and keeps focus. Since 2026-11-28 a later instruction replaces an earlier one: a runway Cross added where the list holds a Hold short of the same runway (either end, `ClearanceRunways.Same`), or the reverse, takes that step's place (`ClearanceStepEntry.IndexReplacedOnAdd`, then `ReplaceStepAt`, which sends a calculated step's origin to `_removedOrigins` as a changed step does). The first such step only; none when both name a place and the places differ (`ClearanceRunways.SamePlace`), when either names the destination runway (`PlanDestinationRunway`), for a Cross already made (`AtNodeIsPassedStop`, `AtNodeIsReach`), while a step is being changed (`ReplaceStepFromInputs`) or for `AppendStep` (the SayIntentions fill). It says what it replaced, once, queued after the focus move as an added step's is: "Step 3: cross runway 15R, replacing hold short of runway 15R." (`ClearanceStepEntry.ReplacedOnAdd`). `ClearancePlan.Refusal` ("Steps 2 and 4 both name runway 24L, …") stays as the backstop for lists built another way (a changed step, the fill). Enter in the kind, name or At box does the same (`OnStepBoxKeyDown`, not while a list is dropped down).
   - **Clearance** (`lstClearance`) — each step as its sentence (`ClearanceStep.Sentence`: "Left onto P", "Cross runway 24L at P", "Hold short of runway 27L at B", "Hold short of taxiway L", "Hold short of L2 (holding point)"; a blank At is no place); Delete removes the selected step, Enter changes it in place (`OnClearanceListKeyDown`; "Changing a step in place", below).
   - **Remove Step** and **Clear Steps** — `RemoveStep` (the selected step; with none, from inside the list the focused one, `StepActedOn`, below; else the last) and `OnClearStepsClicked`. What they say is [CORE-7]'s once: `ClearanceStepEntry.RemovalSentence` says nothing from inside the list while a step remains (the reader reads the step now in its place), "Removed step 3: cross runway 24L." from anywhere else, where the access key clicks without moving focus, and "Steps cleared." whenever the list is left empty; an empty list says "No step to remove.".
5. **Fill from SayIntentions**, **Calculate Route**, **Stop Guidance**, the status line and **Last route summary**.

Where focus lands on opening (`PrepareForOpening`, called by MainForm BEFORE `Show()`): the Airport box the first time, then the step kind list while a route is live (after the trim below), else the destination type, so the pilot always hears whether a destination is set (`OpeningFocus`). It is made the active control before the window shows, so the window's activation lands there and the screen reader names one control once; set after `Show()`, the activation first restored the control focused last and the reader named both. `FocusForOpening`, after `Show()`, focuses it only when the activation has not (a window already open is not activated again). A step sentence queued while focus moves (`SpeakStepAdded`, 400 ms, so the reader's name of the box does not cancel it) is dropped by anything the block says at once and by Calculate, so it is never heard after the Calculate utterance ([HLD-17], [SI-22]).

**Calculate** (`OnCalculateClicked`) first trims the list when a route is live (`TrimStepsToWhatIsAhead`, below), refreshes the position ([RTE-21]), writes the steps to `taxi_router.log` (`ClearanceStepEntry.LogLine`, 2026-11-27, so a report can be read from the logs: "Calculate: Progressive Taxi (no destination); steps: Via 5 | Hold short of taxiway AK", or "Calculate: <destination type>, destination <destination>; steps: …", "steps: (none)" for none; the sentences only, no hidden data; not written for a Calculate refused before it, such as no airport, the gate list updated or a step still being changed), then builds ONE plan for every destination type (`ClearancePlanner.Build(_steps, hasDestination, PlanDestinationRunway(...))`, [RTE-40]) and refuses with `ClearancePlan.Refusal` before anything is looked up, leaving a live route as it is ([RTE-29]). With a destination it passes the plan to `LoadRoute`: `TaxiwaySequence`, the stops on the way by kind, each a list of (Via-step index or -1, target) pairs, any number per taxiway (`userRunwayHoldShorts` from `plan.RunwayHoldPicks()`, each a `RunwayHoldPick` carrying the step's At; `userTaxiwayHoldShorts` and `userHoldingPointHoldShorts` from `PlanStops`), `userTurnPicks` ([TURN-8]) and `clearedCrossings` ([CLR-1]). With no destination, `CalculateLegWithNoDestination` resolves the leg's end from `ClearancePlan.End`/`EndStep` (`ClearanceLegEnd`: a runway's hold at the step's At when it has one (`HoldShortRunwayAt`: a holding point's own node in the aircraft's component, else the near-side line on that taxiway, `HoldShortNodeResolver.ResolveNearSide(..., onTaxiwayOnly: true)`, never another taxiway's; refused as "Could not find runway 09 at C from A. Check your entry."), else its near-side hold anchored on the last Via taxiway, or with none the first near-side hold line ahead; a taxiway's meetings, nearest ahead, beyond a crossed taxiway; a named point in the aircraft's component; the far side of a crossing, pinned through an At holding point, or of a crossing already made, judged by `ClearanceLegEnd.JudgeMadeCrossing`, "You are already across runway 24L. Add the next step.", or, for a pin with no side to go by, "Could not tell which side of runway 24L you are on. Add the next step." (`ClearanceLegEnd.NoSideToGoBy`); the end of the last taxiway along its own edges) into a `ProgressiveTerminator`, and refuses an end it cannot find ("Could not find … Check your entry.", `ProgressiveLegEnd.NoHoldShortClearOfARunway`, `NoEndClearOfARunway`). `RecordCalculatedSteps` keeps the list as calculated, the numbering guidance's progress uses, just BEFORE `StartGuidance`, so a leg that ends as guidance starts is never ignored by the leg-end guard below. Both paths speak ONE utterance after `StartGuidance` (`SpeakCalculateUtterance`): an import's summary, warnings first (the route's `LastRouteStartWarning`, `OccupiedGateWarning`'s "Warning: an aircraft is at the destination gate.", which until 2026-12-26 was a call of its own that guidance's first callout cut 14 ms later, `CheckClearance`'s "The route does not cross taxiway B."), then each crossing the route clears, in route order ("Cleared across runway 24L at P.", `TaxiGuidanceManager.DescribeClearedCrossings`: the summary names it too, but StartGuidance's first callout cuts the queued summary), the departure lines, the unmapped-start warning, the reach warning or the turn cue, the backtrack advisory, and the start-hold sentence last. The summary itself keeps its shape: "Route to hold short of taxiway L via P. 521 metres, cleared across runway 24L at P."

**The list follows guidance** ([RTE-40]). While a route is live it is trimmed to what is still ahead when the window opens and at the top of every Calculate (`TrimStepsToWhatIsAhead`, through `StepsStillAhead()`: `ClearanceTrim.Remaining` from the list as last calculated and `TaxiGuidanceManager.GetClearanceProgress`, then `KeepingEdits` for the pilot's edits since, then each made crossing a step now follows taken out by `ClearanceTrim.CompletedCrossings`, its origin kept out of every later trim; `DropCompletedCrossings` now serves `AppendStep` only); a trim that leaves a non-empty list empty says "Steps cleared." once on opening. Since 2026-11-28 it is trimmed too when the window is activated and once a second while it is the active window (`FollowGuidance(bool activation)`; the activation follow runs in `WndProc` on `WM_ACTIVATE`, before WinForms restores focus; the timer is `_followTimer`, tick `OnFollowTimerTick`, only while `Form.ActiveForm == this`, stopped when the window hides; both go through `FollowGuidanceSafely`, which never throws, logs a failure once until it changes, and logs a follow slower than 50 ms, as the UI thread takes guidance's lock there). `ClearanceListFollow.FollowsNow` says whether it may run: never while a step is being changed or the Step kind, name or At list is dropped down; the next check catches up. The one computation is `StepsStillAhead()`, shared with `TrimStepsToWhatIsAhead`, and `ApplyFollowToList` applies it in place, keeping the pilot's place (`ClearanceListFollow.RemovedIndices`, `SelectionAfter`). With focus in the Clearance list (`ActiveControl == lstClearance`) a selected step that finished moves the selection to the step now in its place (the first listed step after it, else the last), and the list's focused item is realigned with `LB_SETCURSEL`, because Windows moves the selection but not the keyboard caret; the screen reader reads the new step and BA says nothing ([CORE-7]). With focus elsewhere the selected step stays if still listed, else nothing is selected. With nothing selected, Delete and Enter in the Clearance list act on its focused item (`StepActedOn`, the caret read once in `FocusedItem`, `LB_GETCARETINDEX`), the step the screen reader named as focus came into the list: a selected step finishing with focus elsewhere, Add Step, Replace and the opening trim all leave nothing selected with the focused item still on a step, and Delete then took the last step, silently from inside the list; from outside the list Remove Step with nothing selected still takes the last step. The name box is refilled only when what it offers changes, keeping its pick, and a follow never preselects a name. A follow that empties a list that had steps says "Steps cleared." (on coming back, after the reader names the focused control). The Via steps done are counted on the route by its cursor; a route built from the whole sequence counts by that alone, so "A, C, A" on the last A leaves that A, and only a route recalculated from a later row keeps the lower of that and the position's count (`ClearanceTrim.ViaStepsDone`, `routeFromWholeSequence`). It is emptied (`ClearSteps`) on `EndsTheLeg` (Arrived, Inactive, ProgressiveHold, LandingRollout), raised under the manager's lock and marshalled with `SafeBeginInvoke` ([A380C-6]) with the Calculate generation (`LegEndEmptiesList`), silently but when it also empties steps typed since the last Calculate in the focused window, which says "Steps cleared." once, queued behind guidance's own sentence (`ClearanceStepEntry.LegEndSentence`). The exception, since 2026-11-28, is a Progressive leg's end (`LegEndKeepsTypedSteps`, `TaxiGuidanceState.ProgressiveHold`): `EmptyStepsAfterLeg` keeps the steps whose origin is -1 (`ClearanceStepEntry.KeptAtProgressiveLegEnd`), in order, silently, because the pilot types the next leg's instruction while stopped; it closes a step change first (`CancelStepChange(false)`), drops a step sentence still waiting, clears `_removedOrigins`, sets `_calculatedSteps = null` (so `FollowsNow` is false and the follow never trims the kept steps before the next Calculate), marks the list as kept (`_listKeptFromLeg`), updates the list in place through `ApplyFollowToList` and refills the name box only when its offer changed (`NameBoxLists`), as the follow does; with nothing typed it empties as above. A kept list is emptied by the next leg end that is not a Progressive one (`LegEndEmptiesList(..., keptFromLeg)`: Input Ctrl+Y or take-off assist stopping guidance, a landing), so a typed departure step never reaches the taxi-in; `RecordCalculatedSteps` and `ClearSteps` clear the mark, and the generation still decides first. Switching the destination type never touches the steps (pinned by a test). The list is emptied also by Stop Guidance, by an airport change (a same-airport reload keeps it) and by the SayIntentions fill ([SI-26]). The Hold short key's `ClearedCrossingsChanged` turns the Cross step of each crossing put back into "Hold short of runway R at P", its At and node kept (`FollowPutBackCrossings`, by record; `ClearanceTrim.AsHoldShort`). Since 2026-11-27 that place is read and spoken with the step ("Hold short of runway 04L at C"; with no place, "Hold short of runway 04L"), shown in its At box when the step is changed, and routed as the pick's place, so the stop stays at that crossing.

**Changing a step in place (stage 4 of the Taxi UI Redesign, 2026-11).** Enter on a selected step in the Clearance list (`OnClearanceListKeyDown` → `BeginStepChange`) opens a change (`_changingStepIndex`) and loads the step into the step boxes in the order kind, name, At (`RefreshStepNameList` resets the At box). Nothing is spoken ([CORE-7]): the name box's accessible name gains ", changing step N" (`ClearanceStepEntry.NameBoxAccessibleName(kind, n)`), which the screen reader says as focus lands there, and Add Step reads "Replace step N" (`ReplaceButtonText`, `Replace step N (&D)`, so Alt+D still presses it; accessible name `ReplaceButtonName`). The button's own text, name and description are kept in fields and put back by `EndStepChange`, so `ClearanceStepEntryTests`' count of `Text = "…"` literals still finds each access letter once. The name box is listed for the steps BEFORE the one being changed (`StepsBeforeEntry`: its step above and its last Via), never for the whole list, and the first-step preselect is off. The step's own name is selected by `ClearanceStepEntry.NameItemMatches` (a holding point by its node only: a point of the same name at another node is another place); a name no longer offered is left unselected, so Replace says "Choose a name first." rather than move the step. A runway crossing's or runway hold short's own At place (both since 2026-11-27, one rule, `HasAtBox`) is listed for the change when no offered item names it (`OwnPlaceLabel`, `_changingOwnAtLabel`, rebuilt by `BuildForChange` with the old `At` and `AtNodeId`): once across, the At box lists only the holding points on the aircraft's side, and a made crossing rebuilt with no place would lose its pin and clear the crossing back at the next Calculate. Every refill of the At box picks its item through `ClearanceStepEntry.AtIndexAfterRefill`: a pick still listed stays ("(none)" chosen on purpose included); with the changing step's own runway chosen, a refill with no surviving pick (the name box arrowed away and back, which is how a screen reader browses a closed list; a re-pick after a same-airport reload emptied the name) or a pick of the own place under a label since changed ("B3" becoming "B3 (holding point)" once the online holding points land) selects the step's own place (`IndexOfStepAtFor`); another runway starts on "(none)". Before this, such a refill landed on "(none)" and Enter dropped the place, the record and a made crossing's pin. Add Step, or Enter in the kind, name or At box (`AddStepFromInputs`), then replaces the step (`ReplaceStepFromInputs`). A step that says what the old one said (`ClearanceStepEntry.SameAsEntered`: kind, target kind, name, a runway Cross or Hold short of step's At, trimmed, a holding point's node; hidden data is not compared, as the boxes cannot show it) keeps the OLD record and origin, so a made crossing's pin or a put-back hold short's place survives (a put-back crossing changed with Enter and Enter again is kept whole, its place shown in the At box as its own place when no longer offered, so it is never cleared again); anything else is a new step at the same index with origin -1, the old origin going into `_removedOrigins` so no later trim brings it back. It is read back once with its own number ("Step 3: via D."), and the boxes go back to Via with focus in the name box, as after Add Step. Escape (`OnFormKeyDown`, the form has KeyPreview) cancels it (`CancelStepChange(true)`): the step stays, the button and name box get their names back, and focus returns to that step in the list (through the button first when the list already has focus, so the reader reads it); with no change open Escape closes the window as before. Escape with a combo box's list dropped down (the focused control, found through any `ContainerControl`) is left unhandled for the list, which closes: it neither cancels the change nor closes the window, as Enter there takes the highlighted item (`OnStepBoxKeyDown`). Enter on another step cancels the open change and starts that one. Everything else that changes the list closes the change silently first (`CancelStepChange(false)`): `RemoveStep`, `ClearSteps` (Clear Steps, a leg end, Stop, an airport change, the SayIntentions fill), a trim (`ShowSteps`), `FollowPutBackCrossings`, and the window hiding (`OnFormClosing`). Calculate with a change open goes ahead, closing the change, only when the boxes rebuild the same step (`RebuildStepBeingChanged`, the one comparison Replace uses too); otherwise it refuses with `ClearanceStepEntry.StillChanging` ("Step 3 is still being changed. Press Enter to replace it, or Escape to keep it.", through `RefuseCalculate`) and changes nothing. That check runs before the trim, which would close the change and lose what the pilot was entering. A changed step keeps its place through a trim: `ClearanceTrim.KeepingEdits` puts each step of origin -1 just before the first calculated step that followed it and survives the trim, and one with no such step at the end, as an added step always went. Steps still cannot be moved up or down. Pinned by `ClearanceStepEntryTests` (texts, `SameAsEntered`, the name and At matches, the At refill), `ClearancePlannerTests` (`KeepingEdits`) and `ClearanceWiringTests` (the form's source); the form itself is sim-facing.

**Runway entry list (stage 4 of the Taxi UI Redesign, 2026-11).** One list, `cmbRunwayEntry` (label `Runway entry (&I):`, accessible name "Runway entry", runway destinations only), took the place of the "Intersection departure" and "Depart from named holding point" tick boxes and their two lists (`chkIntersection`/`cmbIntersection`, `chkHoldingPoint`/`cmbHoldingPoint`, `PopulateIntersections`, `PopulateHoldingPoints`); Alt+P is free. `PopulateRunwayEntries` → `BuildRunwayEntries` makes the two graph calls the old lists made, `TaxiGraph.GetRunwayIntersections` (the normal full-length entrance left out; distances quoted from the aircraft's side, [ENT-2]) and `ResolveHoldingPointsForRunway` (full-length stubs included), and `RunwayEntryList.Build` merges them: "Full length" first, then every entry ordered down the runway by the along-track distance of its projected position (`TaxiGraph.ProjectOntoCenterline` on the runway's `Start`/`End`), intersections before holding points on a tie, then label (ordinal); two items with the same text keep the first, as both old lists did. Labels: "B3, 2400 metres remaining"; "A1 (holding point), 3600 metres remaining", a set-back point keeping its kind so a pair at one entrance stays tellable apart ("A3 (holding point, ILS hold), …", "K2 (holding point, intermediate hold), …"); the remaining is each entry's own `RemainingMeters` through `DistanceFormatter.FromMetres`, the figure Calculate says, and the old "… from threshold" figure and "(runway hold)" kind went. A runway pick, a destination type change and an airport load rebuild it at Full length, silently. Focus arriving and the list dropping down refill it keeping the choice (the aircraft's side and the online names can change after it was filled, and arrowing a DropDownList never raises `DropDown`); `RunwayEntryList.Refill` decides what a refill does: the same lines leave the combo alone, so focus is never read twice; a choice still offered stays (`IndexToKeep`: the same kind, name and hold kind with its runway remaining within `MaxRefillMoveMetres`, 300 m, [ENT-2]'s most, the nearest of those, so a lost meeting of a taxiway is never replaced by its other meeting, which would move the departure); and a choice gone falls back to Full length and is said once, queued (`NoLongerOffered`: "B3 is no longer offered. Full length departure."). Calculate maps the choice (`SelectedRunwayEntry`) to the old inputs unchanged: an intersection item runs the intersection branch, a holding-point item the holding-point branch with its `Partway`, Full length neither, and backtrack still wins over both. `AnnounceDefaultHoldingPoint` (the full-length and CAT III call-outs) is silent while the choice is not Full length, as it was while a box was ticked; "No runway intersections available…" and "No named holding points available…" went, since with nothing to offer the list holds Full length alone. SayIntentions: `ResetRouteShapingControls` selects Full length ([SI-26]), and a failed probe restores the choice, a holding point included, Full length when it is gone (`RestoreRunwayEntryState`, [SI-23]; see docs/sayintentions.md). Pinned by `RunwayEntryListTests` (order, labels, refill) and `RunwayEntryListWiringTests` (the form's source).

**The SayIntentions fill writes steps (stage 3 of the Taxi UI Redesign, 2026-11).** `ApplyExternalRoute` resets the route-shaping controls and empties the step list first (`ResetRouteShapingControls`, [SI-26]), seats the destination by its exact combo entry, then appends the steps `BuildImportedSteps` makes, silently and without moving focus (`AppendStep(step, speak: false)`, which never replaces an earlier step): in the clearance's order, a Via step for each taxiway the graph knows by its exact name, each followed by a Hold short of runway step for every hold short the clearance hung on it, the runway matched among the airport's runways only (`FindRunwayItemIndex`, so "A12" is never runway 12) and named as the airport spells it. Never a Cross step (a crossing is cleared only by the pilot, [CLR-1]) and never a turn word. A taxiway the airport lacks, its hold shorts, a hold short hung on no taxiway and one whose runway the airport lacks are left out and reported in the import's summary. `StartImportedRoute` then presses Calculate with the import's summary folded into the one standstill utterance ([SI-22]). Pinned by `SayIntentionsExternalRouteTests`; the whole import: [sayintentions.md](sayintentions.md).

**The full-length call-out and the clearance ([ENT-5], 2026-12).** `AnnounceDefaultHoldingPoint` ("Full length entry via N9.", "Full length holding point A1.", the CAT III forms) is for the choice of a runway, before a clearance is entered. The fill's airport load (`LoadAirportForExternalRouteAsync`) is silent: the runway list then stands on its first runway, and at OMDB an import to 30R via M15A was preceded by runway 12L's "Full length entry via N1C.". While the step list holds a taxiway the call-out names only an entrance on the last one; a ticked CAT III box is answered all the same.

**Why ComboBoxes instead of a text field?** Eliminates tokenization bugs with multi-word taxiway names (`LINK 53`, `HAWKER`, etc.). What the DB exposes is what the user can pick. The DropDownList combos also make typos impossible.

**Origin = current position.** The form does not ask for an origin. The router snaps the aircraft's current lat/lon to the nearest graph node, so guidance can resume from mid-taxiway, a runway exit, or anywhere else — not just from a gate.

**Aircraft position is refreshed at Calculate time.** `OnCalculateClicked` reads `_simConnectManager.LastKnownPosition` immediately before route construction. Without this refresh the route would start from where the aircraft was when the form was OPENED (typically pre-pushback at the gate), and the post-pushback aircraft would already be off-route from the very first frame — the off-route detector fires and recalcs within seconds. Critical for the open-form-then-pushback workflow.

**Access keys (every Alt+letter on one control only, pinned by `ClearanceStepEntryTests`; Windows Forms takes the first match after the focused control, so a shared letter can press the wrong button):**
- `Alt+A` Airport (ICAO), `Alt+T` Destination type, `Alt+G` Gate search, `Alt+E` D**e**stination, `Alt+F` Show fitting only, `Alt+O` Hide occupied stands
- `Alt+I` Runway entry (label `Runway entry (&I):`; until stage 4, 2026-11, `Alt+I` was the Intersection departure box and `Alt+P` the Depart from named holding point box: `Alt+P` is free), `Alt+3` CAT 3 / low-visibility hold (LVP) (label `CAT &3 / low-visibility hold (LVP)`, accessible name "CAT three, low visibility hold"; it was `Alt+L` until "Left onto" took that letter, 2026-11), `Alt+B` Full-length departure (backtrack)
- `Alt+K` Step kind, `Alt+W` the name box (its label carries the key for every kind), `Alt+D` Add Step (`Replace step N (&D)` while a step is being changed), `Alt+U` Clearance, `Alt+M` Remove Step, `Alt+Z` Clear Steps
- `Alt+V`, `Alt+L`, `Alt+R`, `Alt+X`, `Alt+H` pick the kind (Via, Left onto, Right onto, Cross, Hold short of) and focus the name box from anywhere in the window, in `ProcessMnemonic` with Alt held (`ClearanceStepEntry.KindForMnemonic`), on the character message like every access key and before any control's own, so no control may take those five letters; from `ProcessCmdKey` (the key-down message, consumed before Windows saw it) the screen reader said nothing after the focus move (owner, 2026-11-28; Alt+W to the same box was read); focus moves with `Select()`, and the screen reader names the box, so the window says nothing; with focus ALREADY in the name box (read first in `SelectStepKind`, before the refill) nothing moves and a reader ignores a focus event for the focused object, so `ClearanceStepEntry.KindKeyReadback` returns the box's new accessible name and the form speaks it once with `SpeakStepBlockNow` ([CORE-7]); the old bounce through the kind list (two focus moves in one message) was heard as nothing; Left onto and Right onto have their own box names ("Left onto taxiway", "Right onto taxiway") so the keys sound different
- `Alt+Y` Fill from SayIntentions, `Alt+C` Calculate Route, `Alt+S` Stop Guidance, `Alt+N` Last route summary (label "Last route summary (&N):": it shared S with Stop Guidance until 2026-11, so reaching for the summary stopped guidance)

**Hold-short targets: taxiways and named holding points in one list (2026-11-14, [HLD-23]).** Wherever the pilot picks something to hold short of, the airport's named holding points are listed among the taxiways, in name order, each marked "(holding point)" (`Navigation/HoldShortTargetList.Merge`): today the Hold short of step's name list (`ClearanceNameLists.HoldTargets`: the runways, then `L`, `L1 (holding point)`, `L2 (holding point)`, `M`…), each entry a `ClearanceNameLists.Item` whose `Kind` says what a pick is, never its label, so a runway the airport lacks is never matched to taxiway `A12`; until the step list of 2026-11, the per-row "Hold short of" combo and the Progressive Taxi terminator "Hold short of taxiway or named holding point". A taxiway is its bare name, where it read `Taxiway L` until 2026-11-14 and sat under T for first-letter navigation. The Progressive terminator type "Hold at named holding point", its own combo and its "(none available at this airport)" entry went then; the engine still routes a leg that ends at a point as `ProgressiveTerminatorType.HoldAtNamedPoint`, chosen at Calculate when the end step's target is a holding point, and such a leg still needs no taxiway. Why: LOWW, 2026-11-14, "taxi via L, hold short of L2". L2 is a painted intermediate holding point (OSM; the navdata has no L2), the pilot looked for it among the hold-short targets, and the separate terminator type went unopened because the instruction is not worded "hold AT". A Hold short of step naming a point, as a stop on the way, travels to `LoadRoute` in `userHoldingPointHoldShorts` (the Via step's sequence index, or -1, → `Navigation.HoldingPointHoldShort`), is placed on the segment ending at the point's own node after that taxiway's run starts (else from the route's start), is labelled "holding point L2" ("Hold short holding point L2 in 100 metres." / "Stop. Hold short of holding point L2. Press continue when cleared."), counts in the summary as a hold short point, and is re-placed by a recalculation only while still ahead. A pick the route does not pass rides in the summary note the taxiway picks use ("Note: requested hold-short(s) not on route — holding point W1 (the route does not pass it)."; a taxiway: "taxiway B (the route does not meet it)"). A route that STARTS at the point has no segment to stop on and says so ("Note: this route starts at holding point L2. No stop will be called there.", at load and after a recalculation); a pick past a runway destination's hold line is cut off with the tail and reported ("… lies beyond the Runway 16 hold short point, so no stop is called there."); a pick ON the destination's own hold keeps the runway in its label ("Runway 16 at holding point A1"). All three: [HLD-23]. The name box and the At box re-resolve the points when focus arrives (`EnsureHoldingPointsListed`, `cmbStepAt.Enter`) and the At box again before its list opens, because the online fetch can land after the airport loaded and arrowing a DropDownList never raises `DropDown`; each refills only when the points have just been found, so focus never loses the pilot's place. The name box's late refill keeps the At box's pick too (`RefreshStepNameList(keepSelection)` ends with `RefreshStepAtList(keepSelection)`, 2026-11-27), so "Hold short of runway 27L, Tab, B, Shift+Tab" keeps "at B" when the fetch lands in between; before, that refill put the At box back on "(none)" (Cross was never exposed: only Hold short of refills so). Sign-read points ([HLD-18]) are offered by the Hold short of step's list since 2026-11-26 (main's route rows had them from 2026-11-24), for every destination type and anywhere in the list, marked "(holding point, from sign, approximate)": OMDB's KK and KG beside taxiway K exist only as red X-Plane signs, and "taxi via K, hold short of KK" is an ordinary-route instruction. Before that the step list offered them for Progressive Taxi only, and refused anywhere but the leg's end. They stay out of runway entries and At places (the Runway entry list and the At box of a Cross or Hold short of runway step).

**Tab order** is set explicitly (`TabIndex`, top to bottom): Airport, Destination type, Gate search, Destination, the runway options (the Runway entry label and list, CAT III, backtrack), the stand filters, then the step block (Step kind, name box, At, Add Step, Clearance, Remove Step, Clear Steps), Fill from SayIntentions, Calculate, Stop, the status line, Last route summary. A label with an access key sits immediately before its control in tab order, or the key lands on whatever follows its number.

## Taxi Guidance Options Form

Opened from the File menu. User-tunable settings:

- **Steering tone waveform** — Sine (default), Square, Triangle, Sawtooth. Picks up from `HandFlyWaveType` to share the hand-fly tone palette.
- **Steering tone volume** — slider, default 0.05 (quiet — intended to sit under ATC chatter).
- **Announce taxiway crossings** — checkbox, default on. Turns off the ~150 ft / ~50 m "Crossing taxiway X" callouts for pilots who find them chatty.
- **Ground speed announcements** — off / 5 kt / 10 kt. Periodic ground-speed bucket callout during all on-ground phases.

All settings persist through `UserSettings`.

### Distance units

`UserSettings.GroundDistanceUnit` (enum `DistanceUnit.Metres` / `DistanceUnit.Feet`, default **Metres**). Controlled by the **"Use feet for distances"** checkbox in the Taxi Guidance Options Form.

**What it governs — every user-facing horizontal ground-distance readout:**

- Taxi turn advance-notice and "turn now" callouts (`"In 100 metres, turn left…"` vs `"In 300 feet, turn left…"`)
- Hold-short countdowns (speed-proportional triggers; the **live** distance is spoken, unit-aware via `DistanceFormatter.FromFeet` — no milestone table)
- Parking / gate arrival countdowns (15/10/5 m **or** 50/20/10 ft; via `DistanceMilestones.ParkingArrival`)
- Landing-exit approach callouts (500/300/150 m **or** 1500/900/500 ft; via `DistanceMilestones.ExitApproach`)
- Runway-end countdown (500/150/30 m **or** 1500/500/100 ft; via `DistanceMilestones.RunwayEnd`)
- On-demand status distances (`"In 400 metres turn right onto Kilo. 1.5 kilometres to destination."`) — totals over ~6000 ft switch to the big unit matching the setting: kilometres in metres mode, nautical miles in feet mode
- Touchdown callouts (`"Touchdown. High-speed exit K2 in 1 800 metres."`)
- Landing exit and runway combo-box labels (`LandingExit.ToString()`, `Runway.ToString()` — short form, e.g. `"K2 — 550 m from threshold"` or `"K2 — 1 800 ft from threshold"`)
- Ground-traffic alerts (`"Slow down, traffic ahead, 150 metres."` vs `"… 500 feet."`)
- Backtracking distance readout in on-demand status

**What it does NOT govern (intentionally out of scope):**

- Altitude callouts (feet — aviation standard, ICAO Annex 5; only the FBW A380's own metric altitude, its FCU MTRS button, switches them to 300-metre bands, see [a380x.md](a380x.md))
- AGL / vertical-speed callouts (always feet)
- Takeoff-assist / visual-guidance announcements (altitude/AGL — always feet)
- Weather visibility (reported in km / statute miles per METAR convention)
- Internal guidance thresholds — all geometry stays metric; the unit setting is a **display-layer-only** conversion applied at announcement time via `DistanceFormatter` and the unit-native `DistanceMilestones` tables.

**Why Metres is the default:**

ICAO Annex 5 and most non-US airspace use metric for all ground-distance callouts (taxi, RVR, taxiway widths). GSX Pro's gate data uses metres. Feet is the US aviation standard and is available via the checkbox for pilots who prefer it.

**Implementation:** `DistanceFormatter.UnitProvider` is wired to `() => SettingsManager.Current.GroundDistanceUnit` at app startup in `MainForm`. A setting change takes effect on the next callout — no restart required.

## Landing Exit Planner

Before touchdown (during cruise or descent), the pilot picks a runway-exit taxiway. When the aircraft lands, taxi guidance **auto-activates** from the touchdown point to that exit — no scrambling to open a form while decelerating on the rollout.

**Opened via:** Input > `Shift+X`. If an ILS destination runway is already set (from the existing ILS destination selection UI), both the ICAO and runway are pre-filled — the pilot only has to pick the exit. With no ILS destination, the loaded flight plan's arrival airport and runway are pre-filled when it names both (`LandingExitPlannerPreset`); before that the runway box fell back to the airport's first runway, the default issue #234's wrong-runway plan came from. No duplicate runway selection UI.

### Flow

1. Pilot picks destination runway for ILS guidance (existing feature). Alternatively, types ICAO + selects runway directly in the Landing Exit Planner.
2. Planner calls `TaxiGraph.GetLandingExits(runway)` → a distance-sorted list of exit taxiways with classification. The angle is the exit's whole BRANCH — the sharpest turn from the landing heading needed to get clear of the runway, read over strokes of at least 5 m and capped at 90° — not the first segment that carries its name (see **Exits measured by branch** below):
   - **High-speed** — RET-geometry angle ≤ 50°, supports higher rollout speeds.
   - **Normal** — a sharper exit, up to 110° (a measured branch is capped at 90°).
   - **End** — end-of-runway turnoff (last 15% of runway length), or a TURNAROUND: a branch that leaves the runway pavement turning back more than 110°, recorded as 130°.
   - Each exit has its taxiway name, distance from threshold, distance from the 1000-ft touchdown aim point, and the graph node id to route to.
3. Pilot picks an exit, presses `Plan Exit`. The planner stores the selection plus the pre-built `TaxiGraph` (so activation doesn't need to rebuild it). The list opens on the first exit that gets clear of the runway and is not a turnaround (`Navigation/LandingExitDefault`: angle ≤ 90°; failing that the first that is not a turnaround, then the first that gets clear, then the first) — never a turnaround while a forward exit exists, since the touchdown re-plan never guides to one: KMEM 36L's list starts with M3, an 18R high-speed exit that is a 130° turnaround for a 36L landing at 1,400 ft (measured 2026-09-26, the rule changes the default on 27 runway directions, each from a turnaround to a forward exit). When the online taxiway names arrive and the list is rebuilt, the pilot's pick is restored by node, else the nearest same-named exit of the same kind (`LandingExitDefault.RestoreIndex`) — never the first entry of the name, which moved a pick of the forward C@3281 onto the C@2231 turnaround listed ahead of it.
4. `LandingExitPlanner.ProcessGroundState(onGround, gs, lat, lon, headingTrue)` is fed from every `SIM_ON_GROUND` update in `MainForm.OnSimVarUpdated`. It edge-detects the airborne→on-ground transition and requires ground speed ≥ 40 kt (`LANDING_MIN_GS_KNOTS`) to count as a real touchdown — a teleport or reload at low speed won't trigger it.
5. On touchdown it first checks which runway the aircraft is on (`LandingRunwayMatch`; another runway or the other end is re-planned — see **The landing-exit plan's runway is checked against the runway actually landed on**), then calls `TaxiGuidanceManager.LoadRoute(...)` with the exit node id as the destination, `isRunwayDestination: false`, and the pre-built graph as `prebuiltGraph`. Then `StartGuidance(SettingsManager.Current)`. The route snaps from the aircraft's current (post-touchdown) position through the exit's graph node — shortest path, so it naturally follows the runway centerline until the chosen exit.
6. Announcement: "Touchdown. High-speed exit taxiway K2 in 1800 metres." (metres mode) / "…in 5800 feet." (feet mode). The exit class ("high-speed exit", "exit", "runway-end exit") and unit are determined at runtime from the exit geometry and the user's distance-unit setting (`DistanceFormatter.FromFeet`).
7. **Rollout phase (`TaxiGuidanceState.LandingRollout`).** The steering tone runs in three modes, selected every frame by `RolloutExitGate.SelectToneMode`: **Silent** above `ROLLOUT_TONE_ACTIVE_BELOW_GS_KTS` (50 kt) — a pan cue means nothing at runway speed; **DriftCorrection** below that speed and beyond `ROLLOUT_EXIT_TONE_ARM_FT` (300 ft) of the exit — desired heading is the runway heading itself, steering the pilot back onto the runway heading through the long deceleration that used to be silent. It is a HEADING cue only — there is no cross-track term, so an aircraft that drifts and then re-aligns goes quiet while still laterally displaced, tracking parallel; that is deliberate (a constant offset is not closing on the edge, and a cross-track term would fight the exit turn), so do not describe this mode as steering back to the centerline. And **ExitBearing** inside 300 ft — desired heading is the bearing to the exit's node (or `ExitBearingTrue` once the "turn now" callout has fired for a Normal exit, and only a bearing `RolloutExitGate.IsPlausibleExitBearing` accepts). While the aircraft is too fast for the targeted exit — `IsTooFastToTurn` before its turn point, or "too fast to turn" declined there — the tone is DriftCorrection wherever it would be ExitBearing or the turn-window Silent (`SelectToneMode`'s `tooFastForExit`). The drift band carries one exception that makes a fourth outcome: inside the targeted exit's own turn window (`RolloutExitGate.TurnWindowFeetFor`, never more than `TurnWindowFeet`, 1,000 ft — see **Per-exit turn window and exit-bearing plausibility** below), a deviation of at least `DriftToneSilentDeg` (2°) toward a KNOWN exit side returns **Silent** instead of DriftCorrection — below the 15° `turnBegun` threshold the two are indistinguishable to a heading test, and silence beats a tone that opposes a turn `IsExitTurnBegun` is about to accept. A known side is required (`HasKnownExitSide`), so where `ExitBearingTrue` is unset the drift tone keeps working. While the landing assist's rollout centerline cue is engaged (a destination runway or landing exit set, or the manual landing checkbox), a further mode, **Centerline**, takes the band above 50 kt (bar a turn toward the exit inside its own window), the drift band beyond the exit's turn window and every too-fast frame: this tone pauses there while the cue plays Takeoff Assist's cross-track law — see **Rollout centerline tone (KSEA 16R, 2026-10-15)** below. Voice callouts at 1500 ft / 900 ft (high-speed exits only) / 500 ft / turn-now mark approach to the chosen exit throughout, independent of tone mode — and "turn now" is never said at a speed the exit cannot be taken at (see **Too fast to turn** below). Two transitions out of this phase:

   - **Normal handoff to `Taxiing`** fires when EITHER the pilot has begun the turn off the runway, OR BOTH (a) the aircraft is at taxi speed (`< 30 kt`) AND (b) is within 500 ft (`ROLLOUT_NEAR_EXIT_FT`) of the exit — plus a few narrower signals (lateral departure from the runway, exit-bearing alignment, a full stop short of the exit) that catch shallow exits and undershoots; see `TaxiGuidanceManager.Rollout.cs` for the complete condition. "Begun the turn" is `RolloutExitGate.IsExitTurnBegun`: a heading deviation ≥ `ROLLOUT_TURN_BEGAN_HDG_DEG` (15°) off runway centerline that must now also be toward the exit's own side and begin within the exit's own turn window (`RolloutExitGate.TurnWindowFeetFor`, never more than 1,000 ft) or past it — a bare 15° deviation anywhere on the runway is no longer enough; see the subsections below for why. The conjunctive gate on `nearExit` still prevents the tone from resuming early on long runways where GS drops below 30 kt thousands of feet upfield of the planned exit.

     Once a handoff signal fires, two more checks run before the pilot is committed to a re-route. An **early-vacate retarget** (`RolloutExitGate.MatchEarlyVacateExit`) — entered only when the aircraft is both laterally off the runway and more than `RolloutExitGate.VacatedShortAlongTrackFeet` (350 ft) short of the planned exit **measured along the runway** (`IsVacateAwayFromPlannedExit`, which also keeps the original straight-line `TurnWindowFeet` test for an aircraft that has driven far off to the side) — retargets to whichever exit the pilot actually left the runway at, or concludes guidance with a "left the runway short of X" closure if none matches. The along-track form is what makes the branch fire for a vacate onto a NEIGHBOURING exit: a straight-line 1,000 ft test read a neighbouring turnoff as the planned exit's own turn and re-routed to the exit the pilot had skipped. It is sound because the branch already requires the aircraft to be laterally clear — the exit-node corridor (`halfWidth + 15 m`) runs only 5 m past the runway-clear boundary (`halfWidth + 10 m`), so an aircraft off the pavement on its OWN exit can be at most `5 m / tan θ` short of that exit's node, where θ is the **aircraft's own track angle** away from the axis (not any exit-angle constant — `GetLandingExits` enforces no minimum exit angle for hold-short-derived nodes): 313 ft at a 3° track, 61 ft at 15°. No measured spacing floor between distinct exits is claimed, and 350 must never be raised toward one — `TaxiGraph`'s coverage-gap sweep measures the far ends of RET arcs, i.e. the same physical turnoff, and the one real datum on close distinct exits is the closest same-name pair kept, EGLL 09R S4E at 433 ft. A **reachability guard** (`RolloutExitGate.IsHandoffRouteReachable`) then checks the resulting route's first segment is actually near the aircraft, and likewise concludes guidance rather than steering the tone at a taxiway the aircraft isn't on. That guard runs on **every** landing-exit handoff re-route, not just this one: the same check sits in `TryEarlyExitHandoff` (the ≤50 kt / within-300 ft high-speed path) and on the fallback path where the re-route failed and guidance would otherwise resume on the touchdown route — it is read at `_route.Segments[_currentSegmentIndex]`, the segment the tone is about to steer at, so the path that resumes and the path that concludes are judged by the same rule. Neither check ever falls back to routing at the originally planned exit once the aircraft has left the runway elsewhere — see the subsection below for why that matters.

   - **Overshoot retarget.** If the aircraft has rolled past the chosen exit by its overshoot margin (`RolloutExitGate.OvershootMarginFor`, read at how the exit leaves its own node [EXIT-13]: 100 ft, or 100–500 ft for a high-speed exit) along the runway centerline without starting the turn, `TaxiGuidanceManager` scans the precomputed exit list for the next downfield exit and `LoadRoute`s to it in place via `RetargetLandingExit`. Approach callouts re-arm for the new exit, and those the announcement would collide with are retired again at once. Announcement, ONE utterance: *"Missed taxiway A6. Retargeting taxiway A7, N feet ahead."*, with *"Straighten."* after the first sentence when the aircraft still carries a turn the new exit would not accept, and *"Slow down."* at the end when the retired 500 ft call would have said it — see **Retargets are one utterance** below. If the precomputed list has nothing downfield, the manager asks the taxi graph directly (`TaxiGraph.FindDownfieldExits`) before giving up — see **Missed-exit rescue scan** below. Only when that also comes back empty does `EnterRunwayEndCountdown` clear the route (steering tone silent, no recalc) and announce *"Missed last exit on runway X."* before handing off to the runway-end countdown described below.

   - **Runway-end countdown.** When the overshoot path finds no downfield exit (or the retarget itself fails), or at touchdown a plan made for another runway finds no usable exit on the runway actually landed on, state stays in `LandingRollout` and `UpdateRunwayEndCountdown` drives three voice callouts as the aircraft approaches the physical end of the runway: *"Runway end in 1500 feet."* / *"Runway end in 500 feet. Slow down."* (suffix suppressed when GS ≤ 30 kt) / *"Runway end in 100 feet. Stop."* (suffix unconditional — the action cue fires regardless of current GS). Tone stays silent — the pilot is on rudder/brakes alone. The countdown ends by position (`RunwayEndCountdownGate`): *"Runway vacated…"* and `Taxiing` (with `_route = null` — no recalc target) once laterally clear of the runway; backtracking when STOPPED within `RolloutExitGate.NearRunwayEndFeet` (500 ft, a guidance constant of its own — not the spoken milestone, which moves with the pilot's feet/metres setting), or after turning around anywhere; one *"Stopped on runway X"* notice for a stop mid-runway. A TURN near the end is deliberately not a backtrack trigger: between 15° and 150° a turn onto the taxiway at the runway end and the start of a turnaround are indistinguishable, and `BacktrackingOnRunway` is a different state whose entry the *"Runway vacated"* arm can never take back — so a pilot leaving the runway correctly was told to turn around, with no way for guidance to correct itself. Distance-to-end comes from `RunwayFrame.DistanceToEnd`, so a `length`-0 runway row (the rows that always reach this countdown, since the exit finders skip them) falls back to threshold-to-threshold rather than counting down from zero. Full rules under **Runway-end countdown after a missed-last-exit** below. Replaces the previous "full silence" behavior so a blind pilot rolling toward the end of an active runway gets real braking information instead of being left to query Where-Am-I repeatedly.

### Rollout exit-turn gate, drift-correction tone & early-vacate handoff (KSEA 34L, 2026-08-21)

- The rollout exit-turn gate (`RolloutExitGate.IsExitTurnBegun`) tests the SIGNED heading
  deviation against the exit's own side, and requires the turn to begin within the
  targeted exit's own turn window (`TurnWindowFeetFor`, never more than `TurnWindowFeet`,
  1,000 ft — see **Per-exit turn window and exit-bearing plausibility** below) or past it.
  Never restore the bare
  `Math.Abs(hdgDelta) >= 15` form: at KSEA 34L a 15.1° LEFT deceleration drift, 2,232 ft
  short of an exit lying 13.6° to the RIGHT, read as the exit turn, and the handoff then
  panned the steering tone 79° right at a graph node 54 m away and 17.8 m outside the
  runway edge. The fixed 1,000 ft this bullet first named was derived as a worst case
  (558 ft worst-case exit-node displacement at a 15° exit on a 200 ft runway, plus the
  app's own 450 ft "at the exit" range); since 2026-09 it is only the per-exit window's
  ceiling. Do not replace the per-exit window with a fixed `ROLLOUT_NEAR_EXIT_FT` — the
  window's own second term is what keeps a hold-short-marker exit on a shallow RET
  turnable.
- The rollout steering tone has THREE modes, not two (`RolloutExitGate.SelectToneMode`):
  silent above 50 kt, exit-bearing within 300 ft of the exit, and drift-correction —
  steer back to the runway heading — in between. The middle phase used to be silent, so
  a pilot drifting toward the runway edge had no cue and the tone's first utterance was a
  hard pan. The drift band is not unconditional, though: inside the targeted exit's own
  turn window (`TurnWindowFeetFor`, at most 1,000 ft) a deviation of at least
  `DriftToneSilentDeg` (2°) toward a KNOWN exit side
  (`HasKnownExitSide` + `IsTurnTowardExit`) goes Silent instead — between 2° and the 15°
  `TurnBegunHeadingDeg` a drift and the start of the exit turn look the same to a heading
  test, and an exit node can read forward of its own pavement junction (up to 558 ft in the
  worst case — the window's second term), so DriftCorrection there actively opposes the
  turn the gate is about to accept. Beyond the exit's own window the same deviation is
  drift and gets the drift tone. The known-side
  requirement is what keeps the drift tone alive at airports where `ExitBearingTrue` is unset.
  And while the aircraft is too fast for the targeted exit (`tooFastForExit`: `IsTooFastToTurn`
  before its turn point, or declined there), the tone is drift-correction wherever it would be
  exit-bearing or turn-window silent: it never leads toward, or goes quiet for a turn toward, an
  exit the aircraft cannot make.
- After an early vacate the handoff must NEVER re-route to the planned exit. The taxi
  graph carries no runway edges, so A* routes between two exits the long way round: at
  KSEA that was 1,678 m up the parallel taxiway T and back down Z toward the runway.
  Retarget to the exit actually vacated at (`MatchEarlyVacateExit`) or conclude with the
  "left the runway short of X" closure.
- **A handoff route that RE-CROSSES the runway just landed on is refused at BOTH handoff
  sites** — the `UpdateLandingRollout` handoff and `TryEarlyExitHandoff` — by
  `Navigation/RolloutRunwayReCrossing`. Motivating defect, KATL 26R 2026-08-27: the
  aircraft rolled past its planned exit B1 (south side) without turning, the overshoot
  monitor retargeted to the only remaining exit A at 8,843 ft (NORTH side), and A* — with
  no runway edges to route along — built a 427 m horseshoe: off at B1 to the south, west
  along B, then back north on H across the 08L threshold, 15–20 m inside the runway's own
  threshold, at 22 kt. The pilot heard it as "very windy and curvy" and ended up on the
  wrong side of the field. `RolloutExitGate.IsHandoffRouteReachable` could not catch it: it
  measures only the FIRST segment's cross-track, and B1 started right at the aircraft.
  - **The test is the runway classifier** (`RunwayRouteClassifier`, see "Runway crossings
    and entries"): the route is refused when, from `_currentSegmentIndex`, it enters or
    crosses the landing runway. It judges which side of the runway the route is on before
    and after, so a route that starts on the runway and turns off meets nothing however
    close its exit junction sits to the centerline (the old per-edge intersection declined
    KORD 10R's W5 exit, whose junction is 29 cm over the line), and it is never a
    point-on-pavement test alone, which missed KBOS 33L.
    Reciprocal-aware through `RouteRunwayCrossings.NormalizeDesignator`, so 26R and 08L are
    one piece of pavement (and "8L" and "08L" one string). Judged from
    `_currentSegmentIndex` onward — the segment the tone is about to steer at — because a
    crossing already behind the aircraft is history, not a route it is about to fly.
  - **DECLINE only while still ON the runway with the exit AHEAD** — `signedAlongPastFt < 0`
    **and** `!offRunwayAtHandoff`. Both conjuncts are load-bearing: "keep rolling and the
    exit comes to you" is a claim about an aircraft on the pavement. Off it the overshoot
    detector cannot fire and `!pastExit` holds, so an `exitedLaterally`-triggered decline
    would repeat at the retry floor forever with no closure and no route. Everything else
    CONCLUDES.
  - **The conclude splits on WHERE THE AIRCRAFT IS.** Two of the three landing-exit
    closures order ahead of the still-on-runway one and both say "Stop and hold position",
    which is safe only off the pavement — and unlike the reachability guard (which can only
    conclude off-runway), `turnBegun` and `alignedWithExit` reach this one ON it. An
    on-runway conclude is therefore steered to `HandleArrival`'s final branch, "you may
    still be on the runway — continue ahead until clear".
  - **`TryEarlyExitHandoff`'s decline returns FALSE and must restore `LandingRollout`
    itself** — `LoadRoute` left the machine at `RouteLoaded`, so without the restore it is
    stranded with no tone and "Where am I" reporting no active route. It also discards the
    rejected route (`_route = null`), which is safe precisely because the rollout tone is
    driven from the exit BEARING and never reads `_route`. Its off-runway arm concludes and
    returns TRUE (the caller must stop processing the frame).
  - **The `UpdateLandingRollout` decline SPEAKS, once** —
    `RolloutRunwayReCrossing.ComposeContinueToExit`, e.g. *"Continue rolling to taxiway A,
    900 feet ahead."* It names the exit AND the distance, never says "stop" or "hold", and
    never claims the aircraft is clear of the runway. It is needed because "the rollout tone
    is a live cue" only holds inside `ExitToneArmFeet` (300 ft): beyond it a stopped, aligned
    aircraft gets either the turn-window `Silent` (from 300 ft out to the exit's own turn
    window, at most 1,000 ft) or a sub-`DriftToneSilentDeg`
    `DriftCorrection`, which is zero volume — and `trulyStopped` carries no distance gate, so
    a pilot braking 1,500 ft short would sit stationary on an active runway with no tone and
    no words. Latched (`_rolloutCrossingDeclineAnnounced`), not floored: the decline itself
    repeats at `ROLLOUT_CROSSING_RETRY_FLOOR_SEC` (~1 Hz) and a sentence a second would be
    worse than silence. The latch is re-armed by `RetargetLandingExit` when the targeted exit
    actually changes, so a latch left over from an abandoned exit cannot swallow the new
    one's callout; the retry floor deliberately gets no such reset — a stale floor costs
    under a second, a stale latch withholds information from the pilot.
  - **That sentence is composed as ONE utterance with the callouts it supersedes** —
    `ComposeDeclineUtterance` + `DeclineSupersedesCallout`, never spoken beside them. The
    decline branch RETURNS before the approach/turn-now callout block, so none of that
    block's latches get set; on the very next frame (~16 ms) the crossing retry floor
    suppresses the handoff block, execution reaches the callouts, and one of them fires its
    own `AnnounceImmediate` over a sentence that is one-shot and therefore unrecoverable
    (Ctrl+Y replays the later callout, not this). The collision is STRUCTURAL, not a
    coincidence: `speedNearExitHandoff` requires `distToExitFeet < ROLLOUT_NEAR_EXIT_FT`
    (500 ft) and the 500 ft milestone triggers on that same boundary, so on any rollout
    already at taxi speed at 500 ft — the live 22 kt KATL trace included — both are true on
    ONE frame. This is the sixth instance of this codebase's
    two-announcements-stomp-each-other pattern (`4837e45d`, `6891c0e7`, `86744893`,
    `b772e845`, `c2b69455`) and the house remedy is the same every time: compose one
    utterance rather than let two race.
    - Every superseded APPROACH milestone is **retired, not folded**: each renders as
      "{exit name}, {round number}", and the decline sentence already gives that name with
      a LIVE distance. Only what they uniquely add rides along — the 500 ft cue's
      *"Slow down."* and, inside the turn window, the turn DIRECTION (composed by the one
      `ComposeExitTurnPhrase` the turn-now callout itself uses, so the two can never
      diverge). Milestones still further ahead stay armed and speak normally later, so a
      rolling pilot keeps the countdown.
    - The supersede window is a **time** (`ROLLOUT_DECLINE_CALLOUT_LEAD_SEC`, 4 s)
      converted to distance at the aircraft's own ground speed, not a tuned distance: it
      self-scales across the 0–90 kt range the decline branch spans, and a stopped aircraft
      supersedes nothing ahead of it (it can never reach the next trigger) so it keeps its
      whole countdown. Without the lead half, a decline at 1,501 ft would still be truncated
      — the 1,500 ft milestone is a fifth of a second away.
    - **Turn-now uses the STRICT inside test, no lead window**, because "now" is
      time-critical and a speed-derived lead would speak it up to ~600 ft out at the 90 kt
      `IsExitTurnBegun` permits. The accepted cost is a moving decline between
      `ROLLOUT_TURN_NOW_FT` and roughly twice it, where turn-now comes due mid-sentence and
      truncates it — the one truncation worth having, since *"Turn left now, taxiway A."*
      carries the exit name AND the more urgent instruction, so the pilot is never left
      silent or uninformed, which is the state the announcement exists to prevent.
    - The two alternatives were both worse. Setting the approach latch and saying nothing
      else throws away the *"Slow down."* advice and the turn direction. Suppressing the
      decline and letting the callout carry it throws away the instruction itself:
      *"Taxiway A, 500 feet. Slow down."* tells a pilot who has braked to a stop on an
      active runway neither that the exit is still ahead nor to keep rolling to it.
- `MatchEarlyVacateExit` must measure along-track PER EXIT, never against
  `DistanceFromThresholdFeet`. That field is measured from the LANDING threshold including
  `ThresholdOffset` (KJFK 13R 2,055 ft), while an aircraft's along-runway position is
  naturally measured from the physical runway start; comparing the two picks the wrong
  exit at every displaced-threshold runway.

### Rollout centerline tone (KSEA 16R, 2026-10-15)

- **Motivating case.** An iniBuilds A300 CAT III autoland on KSEA 16R (exit Q planned,
  destination runway set, manual landing assist not armed) held the centerline from
  touchdown at 137 kt down to 96 kt (0.9 m off, heading within 0.2°), then yawed right at
  2-3°/s with the autopilot engaged and the pilot hands-off: 3.5° at 86 kt, 11.4° at 76 kt,
  off the pavement at 70 kt, 34 m right of the centerline, 1,303 ft short of Q. The wind was
  light (at most about 5 kt across). Nothing in the app sounded: exit guidance's tone is
  Silent above 50 kt, and the manual landing assist's rollout tone was armed only by its
  checkbox. Why the A300's rollout mode let go is out of scope.
- **Rollout-only arming.** The manual landing assist (`LandingFlareAssistManager`) can be
  armed for the rollout alone (`Arm(..., includeFlare: false)`) whenever a destination
  runway or a landing exit plan is set and Settings, Hand Fly, "Rollout centerline tone when
  a destination runway or landing exit is set" (`RolloutCenterlineToneEnabled`, default on)
  is ticked; the destination dialog's checkbox still adds the flare tones, setting or not.
  `Navigation.RolloutCueArming` decides which runway arms it (MainForm's
  `RefreshRolloutCueArming`, on the dialog's OK, the planner's `PlanChanged` and Settings
  OK): the destination at the same airport, the latest choice across airports. Once the
  aircraft has flown above 80 ft (`ArmsRolloutOnlyTouchdown`, so a settle-back right after
  liftoff never starts it), the cue engages on a ground frame at 50 kt or more (the planner's
  40 kt real-landing floor, and 10 kt above the cue's own 40 kt end, so a light aircraft
  touching down at 44 kt never hears "Rollout guidance" and "Rollout guidance complete" a second
  apart) on a runway of the armed airport (`ShouldEngageRolloutOnly`). The decision stays open
  while the aircraft is still that fast, so one sample at the instant of touchdown (a ground-bit
  flicker short of the pavement) cannot refuse the whole rollout; below it the decision is
  settled and a refusal logged once. Below 50 ft on the approach the tone's device is opened,
  silent, as the flare mode does, so the touchdown frame pays no audio-device open. It switches
  to the runway actually landed on, and plays Takeoff Assist's intercept-crab law, the same
  `LandingGuidanceLaws.CenterlineInterceptCrabDeg` and constants Takeoff Assist uses, with the
  Takeoff Assist tone settings, the "Play steering tone" threshold included, so at the default 1°
  it is silent while the autopilot tracks. At touchdown (`DecideRolloutGuidanceSpeech`) with no
  exit plan it says "Rollout guidance" at once, as the flare mode does when the plan starts exit
  guidance here. Otherwise with a plan (any plan for the rollout-only cue; for the flare mode one
  for another airport or already used) it holds the sentence while the planner still has to
  decide the touchdown (`LandingExitPlanner.IsAwaitingTouchdown`, read by
  `ResolveDeferredRolloutGuidance`), however long its 1 Hz `SIM_ON_GROUND` sample, fresh
  position read and route take, with 5 s as the backstop for a touchdown the planner never
  takes: if exit guidance started, the planner's touchdown sentence was the one utterance, runway
  correction included, and the held sentence is dropped; otherwise (a plan for another airport,
  which says "Runway not identified" once, a plan already used, or a touchdown the planner did
  not take) it is spoken without interrupting, runway correction included. Deciding from what
  happened rather than from a prediction or a timer means a slow re-plan can neither double the
  sentence nor lose it. A
  bounce stops the cue silently until the next touchdown and keeps a held sentence. A database
  switch disarms it and says "Rollout centerline tone off" ("Manual landing assist off" for
  the checkbox arming); closing Database Settings with nothing changed is not a switch
  ([EXIT-11]), so the arming and the exit plan survive it. An arming change made outside the
  destination dialog that takes the manual landing assist's flare tones away or brings them
  back is spoken ([ROL-34]): "Manual landing assist off" when an exit plan for another airport,
  set after the checkbox, wins as the latest choice, and "Manual landing assist armed for KSEA
  runway 16R" when clearing that plan brings them back.
- **Sharing the tone** ([ROL-32]): exit guidance's `Centerline` mode yields the runway to the
  cue; the cue mutes while exit guidance owns the tone for the exit itself
  (`ExitGuidanceOwnsRolloutTone`) and comes back after a downfield retarget; until exit
  guidance's first tone frame after entry or a retarget the cue keeps the tone
  (`RolloutExitGate.ToneModeAtRolloutEntry`). Visual guidance, still on for up to a second
  after touchdown because it switches itself off on the 1 Hz `SIM_ON_GROUND` edge, holds the
  tone and "Rollout guidance" the same way ([ROL-33]): the cue starts after "Visual guidance
  off". During a landing
  rollout only a stop (silently) or exit guidance's takeover ends it, so the old 55 kt
  handover, and the 55-50 kt silence and heading-only cue it left, are gone for the manual
  landing assist too. With no landing rollout it ends below 40 kt or once laterally clear of
  the runway. The 20° heading turn-off end is retired: it would have ended the cue, saying
  "Rollout guidance complete", seconds into the KSEA veer. Where nothing else owns a turn off
  the runway (no landing rollout, or the runway-end countdown) the cue MUTES instead, staying
  engaged, while the heading is 15° or more off the runway at or below 60 kt, the fastest any
  exit can be taken (`IsTurningOffRunway`): it never pans against a turn onto the end taxiway,
  a turnaround or a rapid exit, and above 60 kt a heading swing is still a veer and still
  steered. Exit guidance reads its rollout state for the cue in one lock per frame
  (`TaxiGuidanceManager.RolloutCueSnapshot`).
- **Diagnostics.** `landing_assist.log`: a header per rollout engagement
  (`=== Rollout icao=… rwy=… armed=… flare=… exitPlan=… exitGuidanceHere=… ===`), then
  `lat,lon,gsKt,hdgOffRwyDeg,crossTrackFt,crabDeg,steerDeg,pan,sounding,owner` at most every
  100 ms while moving, and on every change of sounding or owner (`cue`, `exit`, `vg` or `turn`); an
  event line says why the cue
  ended (`=== Rollout end: stopped gs=… ===`, taxi guidance took over, below 40 kt, clear of the
  runway, airborne again), why a touchdown did not engage it (`=== Touchdown not engaged: … ===`),
  and what became of a held "Rollout guidance" (`=== Rollout guidance spoken gs=… ===` or
  `=== Rollout guidance left to exit guidance gs=… ===`).

### Per-exit turn window and exit-bearing plausibility (KMEM 36L, 2026-09-26)

The turn window is no longer one fixed 1,000 ft for every exit. Each exit has its own,
`RolloutExitGate.TurnWindowFeetFor(runwayWidthFeet, exitNodeLateralMetres, exitAngleDeg)`:

```
window = half-width / tan 15°  +  |exit node's lateral offset| / tan(exit angle),  at least 150 ft, at most 1,000 ft
```

- **The first term** is how far before the junction a `TurnBegunHeadingDeg` (15°) turn still
  stays on the runway pavement. **The second** is how far the exit's NODE can sit forward of
  its own pavement junction: about zero for a node on the centreline, large for a hold-short
  marker 40 m off to the side. The angle is clamped to 15°–90° (0, "unknown", counts as 15°; a
  130° turnaround counts as 90°, so it adds no forward offset); a runway with no width uses
  `DefaultRunwayWidthFeet` (200 ft).
- **The fixed 1,000 ft was this sum's worst case**: a 200 ft runway, a marker 45.5 m off (half-width
  + 15 m, the exit corridor's edge) and a 15° exit give 930 ft. `TurnWindowFeet` survives as the
  window's ceiling, as the window when no exit is targeted, and — unchanged — as the straight-line
  bound in `IsVacateAwayFromPlannedExit`. This is the one derivation of the 1,000 ft (its first telling
  added the 300 ft tone-arm distance and the 150 ft cue to the 558 ft node displacement instead).
- **Never shorter than the "turn now" cue** (`TurnNowFeet`, 150 ft, which `ROLLOUT_TURN_NOW_FT` aliases):
  on a runway narrower than about 80 ft the sum falls below it — a 60 ft runway's centreline junction
  gets 112 ft — and a pilot who turned when told was outside the window, so the turn was not accepted
  and the drift tone panned back toward the runway heading until the aircraft reached it. 13,287 of
  the 54,132 usable exits in fs2024 had a window below the cue (2026-09-26), nearly all on narrow GA
  strips.
- **KMEM M7** (runway 164 ft wide in navdata, node 2.3 m off the centreline, a 22.7° branch):
  324 ft. With the fixed window, a leftover 8–15° right turn from the missed M6 silenced the tone
  631 ft before M7 and was accepted as the M7 turn 483 ft out; the handoff that followed swung the
  tone hard left as the aircraft left the runway. Now the 8° deviation at 631 ft gets the drift
  tone, and the 15° one at 483 ft is not the M7 turn.
- **Both consumers take it**: `IsExitTurnBegun`'s proximity clause (a turn counts inside the window
  or past the exit) and `SelectToneMode`'s turn-window Silent (a deviation of at least 2° toward a
  known exit side goes Silent only inside the window; beyond it, it is drift).
- The rollout computes it where it is read (`RolloutExitTurnWindowFeet()`), from the exit and runway
  targeted NOW, and the fixed 1,000 ft with no exit targeted. A cached copy had to be recomputed after
  every assignment of the targeted exit — six sites, none after the runway — and one missed assignment
  would have judged an exit by another's window. Each targeted exit's window is logged once (see
  **Rollout diagnostics** below).

**Exit-bearing plausibility.** After "turn now" for a Normal exit, the ExitBearing tone steers to
the exit's `ExitBearingTrue` instead of the bearing to its node — but only when
`RolloutExitGate.IsPlausibleExitBearing` accepts that bearing: known (not the 0 "unknown"
sentinel) and within `TurnaroundAboveDeg` (110°) of the runway heading. Otherwise the tone keeps
steering at the exit's node. KMEM M6 carried 127° true on a 359° runway, and after "turn now" the
tone demanded that hairpin at 49 kt. The same check gates the heading-smoother reset that goes
with "turn now" — at the turn point, and where the touchdown correction or the crossing decline
retires the turn-now call.

### Too fast to turn (KMEM 36L, 2026-09-26)

"Turn … now" is never said at a speed the turn cannot be made at. KMEM 36L: *"Turn right now,
taxiway M6"* at 49 kt onto a 52° exit started the turn that ended in the grass.

- **The line.** `RolloutExitGate.MaxTurnSpeedKts(angle)` is the exit's turn-off speed
  (`ExitTurnOffSpeedKts`: 50 kt below 45°, 20 kt at 45° or more or for an unknown angle — the
  values the touchdown re-plan and the undershoot scan already share) plus `TooFastMarginKts`
  (10 kt): **60 kt** for a shallow exit, **30 kt** for a sharp one. `IsTooFastToTurn` means
  strictly faster, so the line itself is still flyable. The margin is a judgement value, not a
  measurement.
- **At the turn point** (`ROLLOUT_TURN_NOW_FT`, 150 ft), when too fast, the rollout looks for
  somewhere else to go (`FindTooFastAlternative`): the first suitable exit downfield of the
  declined one that the aircraft can slow down for with COMFORTABLE braking, for that exit's own
  angle (`RolloutExitGate.FirstComfortableDownfieldExit` — the touchdown re-plan's own rule,
  `LandingExitReplan.IsUsable` with the Comfortable tier), preferring the nearest one mapped clear of
  the runway (`VacatesRunway`, on a list the scan screens first with `LandingExitVacateScreen` — a
  landing on the planned runway starts from a fresh list whose every exit carries the optimistic
  default) and offering a flagged one only when it is all there is; measured over every forward exit
  in fs2024 at 40, 50 and 60 kt, that moves 377 of 162,396 picks, on 111 runway directions, off an
  exit that never leaves the runway (SC99 09's hold-short stubs). Only when none is usable, the first one at least `RolloutExitGate.ExitLeadFeet`
  ahead (the undershoot scan's lead: 200 ft, or 11 ft per knot when more — tuned below 50 kt, so
  above about 60 kt alone it could pick an exit itself too fast at its own turn point, a cascade of
  too-fast retargets). Both are measured from the aircraft's exact along-runway position. With
  nothing in the planned list, the graph rescue scan
  (`FindDownfieldExits`) is asked with the same cutoff, exactly as the overshoot path asks it.
  Found: it retargets there with `RetargetReason.TooFast` — *"Too fast for taxiway M6. Continue
  to taxiway M8, 1250 feet."* (one utterance, see below).
- **Before the turn point, the tone never leads toward a too-fast exit.** While "turn now" has not
  been said and `IsTooFastToTurn` holds, `SelectToneMode`'s `tooFastForExit` makes the tone
  DriftCorrection (the runway heading) wherever it would be ExitBearing or the turn-window Silent:
  an ExitBearing pan toward an off-centreline node at 35–50 kt led the pilot into a turn that
  `turnBegun` then handed off at speed — the KMEM shape. A turn toward an exit the aircraft cannot
  make is opposed, not led or silenced. Above 50 kt the tone stays Silent as before.
- **No exit ahead:** *"Taxiway M6, too fast to turn. Slow down."*
  (`RetargetCallout.ComposeTooFastNoExit`), and `_rolloutTooFastNoExit` latches for that exit:
  - the tone HOLDS THE RUNWAY HEADING — the same `tooFastForExit` rule, now for good — so it
    never pans toward the declined exit or its bearing, and never flips round to a node behind
    the aircraft;
  - the two SPEED-driven handoffs, `speedNearExitHandoff` and `TryEarlyExitHandoff`, stay closed,
    so slowing down as told never re-offers the exit declined seconds earlier. The handoffs that
    follow what the pilot actually does (`turnBegun`, `exitedLaterally`, `alignedWithExit`,
    `trulyStopped`) stay open: a pilot who turns onto it anyway, or stops short of it, is still
    guided;
  - it keeps its overshoot margin while the aircraft rolls — a pilot who slowed and turns onto it
    anyway gets the allowance any exit gets (a margin of 0 pre-empted exactly that turn) — and is
    overshot the moment the aircraft STOPS (at or below 3 kt) at or past its node
    (`RolloutExitGate.IsPastExitForOvershoot`; the handoff block runs first on the same frame, so a turn
    onto the exit is still guided). With the margin alone a pilot who obeyed, braked and stopped just
    past the node got no handoff (all of them need it short of the node or turning), no overshoot and
    no countdown — silent on an active runway. The overshoot then asks `FindTooFastAlternative` again
    at the speed NOW — slowing down as told may have brought an exit within comfortable reach — and
    never offers "Missed" or an exit that scan rejects; a retarget it finds is QUEUED
    (`AnnounceQueuedInstruction`), so it follows the warning instead of cutting it off. With none, it
    starts the runway-end countdown WITHOUT *"Missed last exit on runway X."* (the pilot already heard
    "too fast to turn"). The countdown speaks on its first frame — the stopped notice *"Stopped on
    runway 36L. Runway end in 4,500 feet."*, a backtrack, or a milestone, each interrupting as
    always — and where it would say nothing (still rolling short of the 1,500 ft milestone) it
    speaks its own status once, *"Runway end in 4,500 feet."* (`_rolloutCountdownStatusOwed`,
    `ComposeRunwayEndStatus`), QUEUED rather than interrupting: the overshoot can fire while the
    4.39 s *"Taxiway X, too fast to turn. Slow down."* is still being spoken, and an interrupting
    status cut that warning off, possibly before "too fast to turn" was heard. Queued, it follows the
    warning; the interrupting callouts outrank it and carry the same information when they come due
    first.

  The latch resets with the approach latches: the two rollout entries that target an exit, every
  retarget, the runway-end countdown and `StopGuidance`.
- **A too-fast call never says "Missed"**, because it is made before the pilot reaches the exit.
  If the route to the alternative cannot be built, the cascade falls forward and every candidate
  is still announced as too fast (*"Too fast for taxiway M6. Continue to taxiway M8, …"*); if no
  candidate routes, it says *"Too fast for taxiway M6. No reachable exit remaining."* and enters
  the runway-end countdown.
- **The crossing decline leaves a too-fast turn point to the too-fast rule.** A handoff declined because
  its route re-crosses the landing runway used to fold "Turn right now." into its one sentence inside
  the 150 ft point at any speed, and to latch turn-now, so the too-fast rule never ran. Inside the turn
  point at a speed the exit cannot be taken at it now says nothing and latches nothing
  (`RolloutRunwayReCrossing.PlanDeclineSpeech`): the turn-now block's too-fast rule speaks on a
  following frame, and the decline speaks once the aircraft is slow enough (queued after a "too fast
  to turn" warning). The touchdown correction's fold has the same guard.
- **The early handoff also waits for a flyable speed.** `TryEarlyExitHandoff` (High-speed exits,
  ≤ 50 kt, within 300 ft) additionally requires `!IsTooFastToTurn`: a High-speed exit of 45–50° is
  flyable only at 30 kt or less, and the turn point decides otherwise.
- **"Slow down." has ONE line**, `RolloutExitGate.SlowDownAboveKts`: the exit's own
  `MaxTurnSpeedKts`, except that an "End" exit keeps the 30 kt line (`TaxiGroundSpeedKts`) even
  where its angle would allow 60 kt — it lies in the last 15% of the runway (or is a turnaround),
  so missing it leaves little runway to stop on. That one line serves the 500 ft callout, the
  touchdown correction, the crossing decline and the retarget sentence. Before 2026-09 a
  high-speed exit never heard "Slow down." at any speed, and every other exit heard it above
  30 kt; now a high-speed exit below 45° hears it above 60 kt, and one of 45–50° above 30 kt.
- **Known residuals.**
  - When a countdown MILESTONE (or the stopped notice, or a backtrack) comes due on the countdown's
    first frame — a too-fast exit within 1,500 ft of the runway end — it interrupts *"too fast to
    turn … Slow down."* as every safety callout does; only the owed status is queued.
  - A steep High-speed exit (45–50°) whose speed first drops to 30 kt on exactly the frame that
    crosses 150 ft gets "turn now" and the early handoff in one frame; Taxiing's own cues then
    speak over it.
  - In a degenerate rollout with no graph or data provider, a too-fast retarget enters the
    runway-end countdown silently — the pre-existing guard every retarget shares.
  - In-sim judgement item: a Normal exit reached at 31–35 kt at 150 ft hears "too fast" although
    braking could still make the turn. Judge whether the 10 kt margin is too conservative.

### Retargets are one utterance (KMEM 36L, 2026-09-26)

A retarget speaks ONE sentence, composed by `Navigation/RetargetCallout` and spoken by
`AnnounceRetarget` through `AnnounceInstruction` (so Ctrl+Y replays it). KMEM 36L: *"Missed taxiway
M6. Retargeting taxiway M7, 650 feet ahead."* was cut off 65 ms later by a stale *"Taxiway M7, 900
feet."* at 631 ft — the retarget had re-armed M7's approach milestones, and the 900 ft one was
already due. This is the house remedy the touchdown correction and the crossing decline already
use: compose one utterance rather than let two race.

| Reason (`RetargetReason`) | When | Sentence |
|---|---|---|
| `Missed` | an overshoot (the rollout's own detector, or the post-handoff monitor in `Taxiing` — both through `PickOvershootRetarget`), for every candidate its fall-forward tries | *"Missed taxiway M6.[ Straighten.] Retargeting taxiway M7, 650 feet ahead.[ Slow down.]"* |
| `TooFast` | the turn point's too-fast rule, for every candidate it falls forward to | *"Too fast for taxiway M6.[ Straighten.] Continue to taxiway M8, 1250 feet.[ Slow down.]"* |
| `Earlier` | the undershoot retarget to an earlier exit, never one known to leave on the other side of the runway ([ROL-44]), and its fall-forward while still short of the planned exit — reaching the planned exit, it stops SILENTLY (`RetargetCallout.StaysOnPlannedExit`) | *"Taking earlier exit, taxiway A5, 900 feet ahead.[ Slow down.]"* — never "Straighten." |

An unnamed exit reads "exit", "next exit" or "earlier exit"; distances follow the pilot's unit
setting (`DistanceFormatter.FromFeet`).

- **Retirement.** Before it speaks, `AnnounceRetarget` retires every approach milestone of the NEW
  exit the sentence would collide with — the 1,500, 900 (high-speed exits only) and 500 ft calls the
  aircraft is already inside, or will reach while the sentence is spoken — through the same
  `TouchdownCallout.RetireExitCallouts` rule the touchdown correction uses (the lead converted to a
  distance with braking toward taxi speed, `RolloutCalloutSupersession`), with the lead of the
  sentence ACTUALLY spoken (`RetargetCallout.LeadSecondsFor`), measured through System.Speech at
  Rate 0 with trailing silence trimmed — the worst over every spoken distance up to 3,550 ft, beyond
  which no milestone can come due inside the sentence — plus about a fifth, rounded up to the half
  second (2026-09-26):

  | Sentence | + Straighten + Slow down | one of them | neither |
  |---|---|---|---|
  | too fast | 10.96 s → 13.5 s | 9.37 / 9.50 s → 11.5 s | 7.90 s → 9.5 s |
  | missed | 10.77 s → 13 s | 9.18 / 9.31 s → 11.5 s | 7.72 s → 9.5 s |
  | earlier (never "Straighten.") | — | 7.89 s → 9.5 s | 6.32 s → 8 s |

  One 13 s lead for every sentence retired calls a short sentence was never going to collide with:
  *"Taking earlier exit, taxiway A5, 1000 feet ahead."* at 30 kt lost A5's own 500 ft call, due
  11 s later. Whether the sentence folds "Slow down." depends on whether the 500 ft call is retired,
  so `RetargetCallout.Retire` judges it without first and, only when that retires the call above its
  slow-down line, again with the longer lead — which can only retire more. Re-measure whenever the
  wording changes; never size a lead by estimate.
- **What a retired milestone uniquely adds is folded in**: the 500 ft call's *"Slow down."*, at
  `SlowDownAboveKts` (above). **Turn-now is NEVER retired here**: "now" belongs to its own point,
  where the too-fast rule judges it.
- **"Straighten."** (Missed and TooFast only) is added when
  `RolloutExitGate.ShouldStraightenAfterRetarget` says the aircraft carries at least
  `StraightenMinDeviationDeg` (5°) of heading off the runway that the NEW exit would not accept as
  its own turn — that is, unless the deviation is toward the new exit's side AND the aircraft is
  inside that exit's own turn window (or past it). KMEM: an 8.4° leftover right turn toward M6,
  631 ft before M7 (window 324 ft), gets "Straighten."; below 5° nothing is said.
- **Accepted residual.** After a MISSED or a TOO FAST retarget onto a nearby high-speed exit, the
  early handoff can fire within 300 ft, and Taxiing's own advance notice (*"In 300 feet, turn …
  onto taxiway M7."*) then cuts the retarget sentence off. It names the same exit and direction, and "Straighten."
  comes early in the sentence, so it is spoken first.

### Off-pavement alert (KMEM 36L, 2026-09-26)

KMEM 36L: after the M6 turn the aircraft spent about 13 s in the grass at 37–47 kt, up to 55 m
right of the centreline, and nothing said so. Now *"Off pavement."* is spoken.

- **What counts as off** (`Navigation/PavementMap`, built once per taxi graph the first time it is
  needed): beyond every runway shape (`RunwayShape.For` of each graph centreline) plus
  `RolloutExitGate.RunwayClearMarginM` (10 m — the codebase's one "off the runway" margin, which
  also absorbs paved shoulders), AND beyond every taxi edge's half-width plus `HandoffReachMarginM`
  (15 m — the exit corridor's margin, which absorbs unmapped pavement at taxiway corners). A taxi
  edge's half-width is capped at `HandoffReachDefaultHalfWidthM` (25 m, also used when the edge
  records no width), the handoff reachability guard's own cap against mis-tagged aprons. Stand
  bridges and "P" stand lead-ins are not pavement to it.
- **The runway being landed on always counts as pavement**, from the runway TABLE: laterally
  within half-width + 10 m (`IsWithinRolloutRunwayLaterally`, the rollout's own line, its 200 ft
  width fallback included) and along-track from 10 m before its start to 10 m past its length
  (`IsWithinRunwayLength`, with `RunwayFrame`'s threshold-to-threshold fallback for a length-0
  row). The map knows a runway only through a centreline paired from its two `start` rows, which a
  runway can lack: KDEN 07/25 has no `start` row for 07, so the map alone called that whole runway
  grass, and a simulated centreline landing roll on 25 drew "Off pavement." about 4 s after
  touchdown, at 122 kt. Measured over fs2024: with the landing runway counted, none of the 19,171
  hard or 8,831 soft runways reads "off" at any point sampled along its own centreline (about every
  10 m, end to end).
- **Timing** (`Navigation/OffPavementAlert`): spoken after 1 s continuously off while moving at
  5 kt or more; again every 6 s while still off and moving; re-armed only after 2 s continuously
  back on pavement, so a graze along an edge is one alert, not a stream. Nothing is spoken below
  5 kt. These are judgement values, not measurements. The KMEM exit replay gives exactly two
  alerts, at about 01:23:34 and 01:23:40.
- **Scope.** The whole `LandingRollout` state — the runway-end countdown included — and `Taxiing` on
  a landing-exit route, from the handoff until exit guidance ends (Arrived). NOT during backtracks
  (`BacktrackingOnRunway`, `BacktrackDeparture`), not after exit guidance ends (unmapped aprons
  would make it cry wolf), and not in route-less `Taxiing`, normal taxi, lineup or a hold. The alert
  state carries across the rollout-to-exit handoff, so the handoff never restarts the onset; every
  rollout entry and `StopGuidance` reset it.
- **With the opt-in surface callout** (PR #230, "Off the pavement, on grass."): once this alert has
  spoken for an excursion that callout withholds its own "Off the pavement" sentence, so the pilot
  hears one phrasing, and its "Back on pavement." still marks the return (see "Surface-change
  callout").
- **How it speaks.** Through `_announcer.AnnounceImmediate` directly — NOT `AnnounceInstruction` — so
  Ctrl+Y still replays the last guidance instruction, including one the alert has just interrupted.
  The phrase names NO direction: the steering tone is the only direction authority, and a spoken
  "left" could contradict it.
- **Known residuals.** A guidance instruction spoken on the same frame interrupts the alert at once,
  and the next alert comes 6 s later. Guidance can conclude (Arrived) with the aircraft still in the
  grass — an early vacate that matches no exit, or a refused handoff route — and nothing more is
  said. A backtrack that puts a wheel in the grass is not covered.

### Go-around or touch-and-go

Nothing ended landing-exit guidance at liftoff. After a touch-and-go, or a go-around after
touchdown, the rollout kept measuring the runway the aircraft was climbing away from, and its exit
callouts could speak into the climb-out ("Missed taxiway …", the runway-end countdown). The exit
plan stayed used up, so the next approach flew with no exit guidance.

- **Held while airborne** (`LandingExitGoAround.HoldsRollout`): a KNOWN airborne sample
  (`OnGroundProvider`, the last SIM_ON_GROUND) holds the rollout. It measures nothing and says
  nothing. A bounce resumes on the next ground frame. An unknown air/ground state counts as the
  ground: missing data must never silence the rollout. `landing_exit.log` records each hold and
  resume.
- **Ended when the aircraft stays up** (`LandingExitGoAround`). MainForm arms a one-shot check on the
  liftoff edge while landing-exit guidance runs (`Arms`: `LandingRollout`, the runway-end countdown
  included, or `Taxiing` on the landing-exit route), and the touchdown edge stops it as a bounce.
  After `ConfirmMs` (5 s, a judgement value: a bounce is over in a second or two) it re-checks
  against a FRESH position read, as the liftoff handoff does: SIM_ON_GROUND arrives once a second,
  so a settle-back in the last second is invisible to the cache. Still airborne and still in
  landing-exit guidance (`Ends`), guidance stops as `StopGuidance` stops it. The tone goes off,
  and the Inactive state change stops the position stream.
- **The plan is kept** (`LandingExitPlanner.RearmAfterGoAround`): armed again, so the next touchdown
  starts guidance as the first did. The "runway not identified" latch stays, because that message is
  once per plan and the plan is the same. Only the planner starts a landing rollout, so there is
  always a plan to keep.
- **One sentence**, interrupting: *"Exit guidance off, plan kept."* (2.28 s at System.Speech Rate
  0), or *"Exit guidance off."* (1.20 s) with no plan. Anything the rollout was still saying is
  obsolete by then.
- A long bounce read as a go-around corrects itself: the plan is armed again, so the touchdown that
  follows starts guidance again.

### Rollout diagnostics (landing_exit.log)

Each rule above leaves a line in `landing_exit.log` (`RolloutDiag`, raw feet), so a report of an
erratic tone or a missing callout is read from the log instead of being reconstructed from the
code:

- `tone mode=<Silent|DriftCorrection|ExitBearing> exit='…' dist=…ft window=…ft hdgDelta=…deg
  lateral=…m gs=…kt turnBegun=… desired=… raw=… smooth=…` — the rollout tone's decision (the
  EFFECTIVE mode, after the too-fast rule) and every input to it. Written at most once per 100 ms
  while the aircraft is moving with the tone able to sound (above
  `RolloutExitGate.NoExitStoppedGroundSpeedKts`, 3 kt, and at or below the 50 kt tone line) — SIM_FRAME
  runs at 30-60 Hz, and a line per frame flooded the log — and ALWAYS on a frame where the tone mode
  or the targeted exit changes, whatever the speed. A pilot held on the runway stays in
  `LandingRollout` indefinitely, and a line per frame would cycle the log's 5 MB × 3 rotation within
  the hour.
- `Turn window for '…': … ft (node lateral … m, angle … deg, runway width … ft)` — every recompute of
  the targeted exit's own turn window.
- `Retarget (<Missed|TooFast|Earlier>) '…' -> '…' dist=…ft gs=…kt hdgDelta=…deg window=…ft
  straighten=… retire1500=… retire900=… retire500=… slowDown=…` — what the one-utterance retarget
  decided and which milestones it retired.
- `Too fast for '…': gs=…kt max=…kt dist=…ft -> continue to '…' at …ft` (or `-> no exit ahead`), and
  `Too fast: planned list exhausted - graph rescan found N: …` when the rescue scan was asked.
- `Off pavement: lat=… lon=… gs=…kt state=…` and `Back on pavement: …` on every transition (no
  hysteresis, so a boundary graze logs one line per flip), and `Off-pavement alert spoken` for each
  alert.

### Exit detection math (TaxiGraph.GetLandingExits)

- Project each graph node onto the runway axis using equirectangular coordinates relative to the landing threshold, rotated by the runway's true heading.
- **Lateral tolerance** = runway half-width (runway.WidthFeet × 0.3048 / 2) + 15 m; fallback 75 ft half-width if width is missing.
- **Along-runway range:** from `MIN_DIST_FT` (500 ft) after the threshold up to the runway's far end, so we don't emit exits behind the aircraft at touchdown.
- **Touchdown aim point** used for the "distance from touchdown" column: 1000 ft past the threshold.
- Classification (`ClassifyExit`, the one rule every producer shares): nodes in the last 15% of runway length are `End` regardless of angle; otherwise High-speed up to 50°, Normal up to 110°, End beyond. Each producer first classifies a candidate by the angle between the runway axis and its exiting edge (`exitAngle`) — the type the `hsOnlyEnds` second-pass trigger reads — and then measures its whole branch, which replaces the angle, the type and the bearing (see **Exits measured by branch** below).
- Dedup: exits within 50 ft that share a taxiway name are collapsed (the smaller angle wins) so a single connector doesn't list twice. Then only the first High-speed exit per name is kept (a curved RET's interior nodes), the geometric path keeps only the first exit per name, and on every path the 1,400 ft coverage fill re-admits a dropped exit that is the sole option for its stretch of runway. A turnaround never takes a name's place instead of a forward exit of that name, and never counts as coverage for one.

### Universal fallback: runways with no HS/IHS nodes

Many runways in real-world navdatareader DBs have **zero** hold-short or ILS-hold-short nodes — small airports, renumbered runways, certain third-party scenery, and notably every runway whose `taxi_path` rows just don't carry HS/IHS markers. Previously this produced an empty exit list with no feedback to the screen reader. Two fixes:

1. **Geometric implicit-exit fallback in `TaxiGraph.GetLandingExits`.** The method first sweeps the runway looking for any HS/IHS node (`hasHoldShortOnRunway`). If none are found, the second pass accepts `Normal` nodes as implicit exits when they have at least one **named taxiway edge whose bearing is ≥ `MIN_FALLBACK_EXIT_ANGLE_DEG = 20°` off the runway axis** (in either direction; folded to 0..90 so reciprocal headings count as parallel). The 20° threshold excludes parallel taxiways whose nodes happen to fall within the runway's lateral tolerance, while picking up real intersections. The downstream lateral / along-runway / dedup filters then cull anything that isn't actually on this runway. **This replaces an earlier check that required a runway-type edge (`PathType` starts with `R`) — that was effectively dead code, since no `taxi_path` row in the navdatareader schema has type R.** Without this geometric fallback, every runway lacking HS/IHS metadata silently returned zero exits.
2. **Screen reader announcement on empty list.** `LandingExitForm.RepopulateExits` calls `_announcer.Announce(...)` when the list is empty, so a blind user hears immediately that the runway has no exits in their DB ("update your navdata") rather than staring at a silent status label. A matching positive announcement fires when exits are found: `"N exit options for runway 09."`

If both the HS/IHS sweep and the geometric fallback return nothing, the announcement distinguishes a genuine data gap (tell the user) from a UI bug (no silent failures).

### Runways with only some exits marked (KJFK 13L)

**Why.** One hold-short node with a forward exit puts a runway into hold-short mode, and that used to switch the geometric pass off for the whole runway. KJFK 13L/31R carries one marker in its corridor, on V: for 13L it turns off forward, so the planner offered V alone, while 31R (which reads the same node as a turnaround and never enters hold-short mode) offered thirteen exits on the same pavement. In the fs2024 database, 291 runway directions offered exactly one usable exit this way while their geometry held more.

**What.** Hold-short mode keeps its own list exactly as built, its own coverage gap fill included, and only then ADDS the turnoffs its markers never drew (EXIT-19). The geometric pass runs on every hold-short-mode runway (merged in, as before, only for `hsOnlyEnds` / `hsYieldedNothing`). The geometric exits go through the 50 ft window first, as on a runway without markers. A windowed exit then counts as already listed when an exit of its own taxiway name stands within `EXIT_COVERAGE_GAP_FT` (1,400 ft) — the marked node and the centreline junction of one crossing sit apart along the runway (13L V: 352 ft, on opposite banks) — unless that listed exit is a turnaround and the geometric one is forward. The rest go through the other rules the same pass gets on a runway without markers: one exit per name with forward exits first, and the coverage gap fill.

**Measured** with `tools/LandingExitSweep` against main over the whole fs2024 database (1,654 exits added to 584 runway directions) and the whole fs2020 database (1,948 added to 653), each with none removed, moved, re-typed, re-angled or flipped to the other side. The sweep reads navdata names only; with online names the added exits can differ, but the marked list is kept as it was for any graph. Merging the geometric exits into the marked list instead, as `hsOnlyEnds` does (strict one-per-name pass and all), would have moved 393 exits and dropped 89. KJFK 13L now lists V (marked) plus W, D, DB, ZA (high-speed), E, Y and YA. Pinned by `LandingExitSparseHoldShortTests` on a real-data fixture (`KjfkRunway13LFixture`). Known residual: 16 added exits stand within 50 ft of a listed exit on the same side under another name (VABB 27: E at N5's own node), as on a runway without markers, whose 50 ft window merges only one name.

### Exits measured by branch (KMEM 36L, 2026-09-26)

**Why.** An exit used to be judged by the one short segment that carried its taxiway name. At KMEM
36L on 2026-09-26 that listed M6 — a Y-shaped exit, one arm leaving forward for a 36L landing and
the other serving 18R — by its 18R arm: a 128° hairpin for a 36L landing, folded to "Normal 52°" at
6,596 ft, with a bearing of about 127° true. The pilot heard *"Turn right now, taxiway M6"* at 49 kt,
the tone then steered to 127° true, and the aircraft spent about 13 s in the grass. The same rule
called M5, a 73° exit, "High-speed 14°", because its curved fillet starts with a shallow segment.

**Where.** `TaxiGraph.RefineExitByBranch` (`Navigation/TaxiGraph.ExitRefinement.cs`) runs
`Navigation/ExitBranch` on every candidate of all three producers: `GetLandingExits`' main pass, its
geometric second pass (every hold-short-mode runway: merged on `hsOnlyEnds` / `hsYieldedNothing`,
added for the unmarked turnoffs otherwise), and the rescue scan `FindDownfieldExits`.
The frame is `RunwayAxis.For(runway)` — the same projection and half-width rule (75 ft when the
width is missing) as `GetLandingExits`; lateral is positive to the RIGHT of the landing direction.

**The branch** (`ExitBranch.Analyze`):

1. **Inward walk** (`WalkToJunction`, phase 1): step toward the centreline — each step at least
   `InwardStepMinMetres` (0.25 m) closer, the closest neighbour first — until inside the
   `CenterlineBandMetres` (5 m) band.
2. **Back along the band** (phase 2): walk toward the threshold, but only along a SIMPLE line,
   because a lead-in line is a simple chain until it meets other pavement. The walk starts only at
   a node with at most two walkable neighbours, continues only through nodes with exactly two,
   stops at — and includes — the first node where the line meets other pavement or simply ends (a
   lead-in's own start: KMEM M5, M7 and M8 all end there), and never follows more than
   `BandWalkMaxMetres` (150 m) of band. That end point is the JUNCTION. Both phases share
   `WalkMaxHops` (12) and `WalkMaxMetres` (400 m) and never walk a stand bridge or a "P" stand
   lead-in. The first version, which followed ANY in-band chain for up to 400 m, slid 1,591 exits
   more than 300 ft along centreline taxi paths and other exits' lead lines (KMIA 08R M5 by
   1,080 ft, KDFW 17C P2 by 1,306 ft).
3. **The measured path** runs from the junction to the first node beyond half-width +
   `RolloutExitGate.RunwayClearMarginM` (10 m, the codebase's one definition of "off the runway") —
   the CLEAR node. Past the candidate it follows the shortest path out (`SearchOutward`, within
   `OutwardMaxMetres`, 600 m); when the candidate is itself the junction — a taxiway crossing the
   runway — the first hop is the producer's own exit edge, which picks the side.
   `ExitAngleDegrees` = the sharpest turn from the landing heading along that path
   (`TurnToClearDeg`), capped at 90° (`RolloutExitGate.MaxUsableExitTurnDeg`), read over STROKES of at
   least `ExitBranch.MinStrokeMetres` (5 m, `StrokeAt`: consecutive edges merged until that long) so a
   2–4 m navdata jog never sets a whole branch's angle (KPIT 28L F5 read 50.8° off a 2.1 m row on a
   21° exit).
4. **Guards on that path.** Once off the pavement it never walks back over the runway: each path
   carries the side it left on and may not step back into the 5 m band or across (GMMN 17L A measured
   the far side). Its corridor node must descend from its clear node, never lie on another arm
   (KACK 24 A). An exit whose own node is already off the pavement is never read as leaving backward
   short of the clear line; one on the pavement that leaves backward is judged by where its branch
   crosses the edge (`LeavingBackwardShortOfClear`). A taxiway CROSSING the runway, seeded on its
   backward half, is measured on its FORWARD half (`ExitBranch.ForwardHalf`, the opposite side from
   the seed). Every producer seeds with the one `TaxiGraph.BestExitEdge` rule.
5. **Divergence.** How steeply the exit leaves its OWN node (`LandingExit.DivergenceAngleDegrees`,
   `DivergenceAt`) is kept beside the branch's sharpest turn: the overshoot margin and the
   exit-alignment test read it (`RolloutExitGate.OvershootMarginFor`, `IsAlignedWithExit`), because the
   sharpest turn of a curved rapid exit shrank its overshoot margin to 100 ft (EDDB 24L M3: 291 ft, [EXIT-13]).

**Turnaround.** Judged by how the branch LEAVES the runway pavement: `LandingExitBranch.TurnToLeaveDeg`,
the sharpest turn up to and including the first node beyond the runway half-width. Above
`RolloutExitGate.TurnaroundAboveDeg` (110°, the line that divides Normal from End) the branch is a
turnaround, recorded as 130° / "End" (`TurnaroundExitAngleDeg`, the value `GetLandingExits` always
forced for a backward stub), which every "> 90°" filter skips — the retarget, the re-plan, the
undershoot scan and the planner default. Never judge a turnaround by what the taxiway system does
beyond the edge: measured, 1,394 real 90° exits that hook back past the edge read as turnarounds when
the 10 m clear line was used (CYVR 26L D1, SNOL 30, MURU 06, O54 36).

**Name filters.** The refinement's inward walk AND its outward search stay on the exit's own
taxiway: unnamed edges, or edges carrying the exit's name (`ExitBranch.SameTaxiwayName`: letters and
digits compared case-insensitively in the invariant culture, so an online spelling of the exit's own
name is its own taxiway; an unnamed exit follows unnamed edges only). A branch that cannot reach or clear the runway that way is unmeasured.
Measured: without the filter, 368 listed exits were measured along ANOTHER exit's arm — KMIA 08R M7
took M6's 90° crossing, and its tone would have steered at M6's pavement; KATL 26L B4 was listed as
a copy of E3.

**No relocation.** An exit keeps its PRODUCER node: `NodeId`, position and distances. The
refinement changes only `ExitAngleDegrees`, `ExitType` (`ClassifyExit` at the exit's own
along-track position) and `ExitBearingTrue` / `ExitSide` (`BranchExitBearing`, evaluated at the
exit's OWN place on its branch, `PlaceOf`: the branch's edge FROM that node when the node is on the runway
pavement, the edge INTO it when the node is already off the pavement — it was reached turning off
it, and the edge onward can run back along a parallel taxiway (OI19 11) — clamped to the path's last
edge, and from the junction when the node is not on the path; a sibling swap evaluates at its
divergence node instead. In every case the chord to the corridor node — the clear node when there is
none — replaces an edge that runs under 20° off the runway when the chord is wider and still forward,
≤ 110° — the producers' own apron-override rule; an exit whose own stretch runs along the runway is
steered toward where its branch clears, KSFB 36 C).
The producer's bearing can be a lead line's or a hold-short node's BACKWARD edge, and after "turn
now" the rollout steers a Normal exit by its bearing. Measured: moving exits to their junctions put
them up to 150 m before where the pavement actually leaves the runway (KMIA 08R Z), and sibling
lead-ins up to 777 ft early — "turn now" that early, then a false "missed exit" about 100 ft past the
lead-in start, the KMEM failure shape. It also dropped about 1,300 distinct exits through the
same-name 1,400 ft coverage window.

**The one move: a sibling swap** (`ExitBranch.FindForwardSibling`, then `SiblingExit`). A turnaround
is replaced by its Y's forward arm when there is one:

- looked for only when the candidate's branch is a turnaround;
- the search floods out, at most `SiblingSearchMaxMetres` (150 m), from the backward arm's clear
  node, only through nodes on the SAME side of the runway and outside its half-width — it never
  crosses the runway (KMCI 01L, USTN 25) — and only over unnamed edges or edges with the exit's
  name; the whole arm must carry no other taxiway's name;
- the sibling's junction must lie within `SiblingJunctionMaxMetres` (300 m) along the runway of the
  backward arm's junction (KMEM M6's two junctions are 155 m apart; the spurious KMCI 01L "sibling"
  was 384 m away, on the other side);
- the sibling must not itself be a turnaround;
- the backward arm's exclusive part — its nodes up to the first with three or more walkable
  neighbours, where a Y's arms merge — is walled off, so a Y whose arms merge inside the clear line
  is found (VADE 26, KIXA 20); only when that finds nothing, a second pass lets the walk end on the
  backward arm's own junction, for a Y whose two arms leave the runway from ONE node (KMIA 08R Z,
  ULWB 33) — second, so it can only ever ADD a sibling;
- the swapped exit lands at the sibling arm's DIVERGENCE node — the last node inside the 5 m band
  before the arm leaves it (the junction itself when the arm leaves at once, as KMEM M6's does),
  never its lead-in start. Its angle is the sibling branch's; its type and bearing are evaluated at
  that node, and it must pass the distance rules every exit does (at least `MIN_DIST_FT`, 500 ft,
  past the landing threshold, not within `END_BUFFER_FT`, 50 ft, of the pavement end, and beyond the
  rescue scan's cutoff). Its apron node is the sibling's corridor node when it has one.

**A turnaround only from its junction is the forward exit it is** (`ExitBranch.FromExitNode`). The
junction is only the band node the inward walk reached, and where that lies past the lead-in's own
start the branch runs backward first over pavement the aircraft never drives. SBGL 15 F's runs 44 m
back along the centreline (178°) before its lead-in leaves the runway at 47° and turns to 72°; MYAS
29's junction lies 9 m past a 90° connector, joined to it by an 11 m link back at 142°. Both were
recorded as 130° turnarounds: listed, never offered, dropped by the rescue scan. So when the sibling
swap finds nothing, the branch is read again as the aircraft meets it at the exit's own node - its
turn to leave the pavement over the strokes from that node (the stroke crossing the edge when the node
is at or past it) and its turn to clear from there - and an exit that leaves forward that way is kept
as a forward exit at its own node, with that angle, flagged `LandingExit.ForwardOnlyFromItsNode`.
From the junction itself the reading is unchanged, so an exit whose node IS the junction stays a
turnaround. The sibling is tried first, so every swap made before is made still: RJTT 34L A8, whose
junction also lies past its lead-in's start, keeps its sibling, High-speed 23° at 6,374 ft, which
read from its node would have been "Normal 90°" 450 ft on. A flagged exit only ever fills a gap - it
never replaces or covers an exit read forward from its junction of its own name in the 50 ft window,
the High-speed per-name dedup, the geometric path's per-name dedup or the coverage fill
(`TaxiGraph.ReplacesInDedupWindow`); taking a name's place instead, KLIT 22R's D crossing near the
threshold displaced the D rapid exit 4,600 ft on, which came back 700 ft late on its own arc, and
WSAT 18's C right arm displaced its left arm. The hold-short gate keeps the junction reading (it
counts a node forward when its branch is not a turnaround from its junction): read from the node,
EGAA 35's F connector counted forward and hid every unmarked exit on the runway (5 exits to 1, ETSF
27L 4 to 1, KMTN 15 4 to 1). Whole-database sweep, 2026-09-26: 299 exits on 289 runway directions
stop being false turnarounds (274 become Normal, 6 High-speed, 27 change side as their bearing is
measured where they leave); no exit is added, removed or lost, and usable exits rise by 299 with no
direction losing one.

**Nothing is silently dropped.**

- An UNMEASURED branch — the exit's own taxiway never reaches the runway pavement, or never clears
  it within reach — leaves the exit exactly as it was, so thin navdata can never lose an exit here.
- A turnaround with no sibling, or whose sibling fails the distance rules, and which is a turnaround
  from its own node too, is kept as 130° / "End" at its own node. Dropping such turnarounds caused 111 of the 154 runway directions that lost every
  exit in the first worldwide sweep (0KS5 09 among them). Only the rescue scan drops one: that scan
  never offered backtracks.
- A recorded turnaround never hides or covers a forward exit of the same name: the geometric path's
  first-per-name dedup considers a name's forward exits before its turnarounds, and the coverage fill
  never counts a turnaround as coverage for a forward exit of its own name (ULWB 33 and YCAB 30 lost
  their only forward exit to their own Y's turnaround).

**The refinement never changes WHICH exits exist.**

- The hold-short gate (`hasHoldShortOnRunway`) counts a hold-short node as a forward exit only when
  its own measured branch (not name-filtered) is not a turnaround; an unmeasured branch keeps the old
  per-edge test. The gate does NOT consult siblings: doing so put 38 runway directions into
  hold-short mode and hid their unmarked exits (CYVR 26L 12 → 1, KDCA 15 6 → 1).
- The `hsOnlyEnds` second-pass trigger reads each exit's type as the PRODUCER classified it, before
  refinement (`producerExitTypes`): refined types switched the pass off and hid every unmarked exit
  (KPWK 34 7 → 1, EIDW 28R 5 → 1). It reads them over the REFINED list, deliberately: judged on the
  producer's own list, 16 runway directions go back to hold-short mode and lose 54 exits
  (KDTW 09L 11 → 2, KPIA 31 6 → 1) while none gains one (2026-09-26).

**KMEM 36L** (`KmemRunway36LFixture`, pinned by `LandingExitBranchKmemTests`):

| Exit | Before | After |
|---|---|---|
| M5 | 4,404 ft, High-speed 14° | 4,404 ft, Normal 73° |
| M6 | 6,596 ft, Normal 52° — the 18R arm, bearing about 127° true | 6,264 ft, Normal 73° — its 36L arm, by a sibling swap |
| M7 | 7,334 ft, High-speed 15.5° | 7,334 ft, High-speed 22.7° |
| M8 | 8,840 ft, End 71° | about 8,840 ft (its own node), End, about 54° |

**Validated over the whole database** with `tools/LandingExitSweep`, a standalone tool (not in the
solution) that links the production `TaxiGraph` sources: `sweep <db> <out.csv>` once built against
the pre-change sources and once against the change, then `compare <before.csv> <after.csv>
<report.md>`. Re-run it before trusting any change to these rules. The final run (fs2024: 22,683
airports, 56,026 runway directions):

- usable (High-speed + Normal) exits 42,470 → 40,784; exits listed 60,163 → 59,861; directions with
  at least one exit 26,390 both;
- 0 directions lost every exit;
- 20,108 exits changed High-speed → Normal: the fillets;
- 1,086 directions lost every USABLE exit. Random hand-checks found them mostly genuine demotions
  (all five sampled in the final run, connectors leaving the pavement at 112°–140°; the exceptions
  in earlier runs were defects since fixed): BEFORE had listed backward connectors as usable exits,
  often with a default 90° angle for an unnamed connector or a folded backward angle.

**Known residuals.**

- EDDK 24: an UNNAMED arm of another exit can still be measured — the name filter admits unnamed
  edges, and the hold-short gate's measurement is not filtered at all — so T's lead-line node is
  measured out along the unnamed exit beside it (86°), which also flips the gate: 8 exits become 3.
- The same-name coverage window still drops distinct turnoffs on runways where every connector
  carries one name (1,238 of BEFORE's usable exits in the final run).
- KMCI 01L: the per-name High-speed dedup keeps only the first High-speed exit per name, so distinct
  RETs all named E (4,021, 5,607 and 6,162 ft) are dropped.

### Why this is safe

- The planner does **not** depend on runway detection from SimConnect at touchdown — many airports don't expose the landing runway ID on the ground. It checks the touchdown position and heading against the airport's runway geometry instead (`LandingRunwayMatch`): a landing on the planned runway routes to the chosen exit node by its lat/lon as before, and a landing on another runway or the other end is re-planned on the runway actually landed on (see **The landing-exit plan's runway is checked against the runway actually landed on**).
- The 40-kt threshold rejects taxi starts and teleport reloads.
- `_activatedThisLanding` is set once per touchdown — no double-firing if the ground bit bounces at decel.
- If no route is found (`LoadRoute` returns an error), the planner logs `ActivateGuidance LoadRoute failed: <reason>` to `landing_exit.log` and still enters the rollout (`BeginLandingRolloutNoGraph`) with the usual touchdown callout: the tone, approach callouts and overshoot logic run on the exit's geometry, and the handoff retries `LoadRoute` from the live position near the exit. Nothing about the failure is spoken. Only if that re-route fails too does guidance stop with "Exit reached. Route unavailable. Taxi to taxiway X and use the taxi planner."; normal taxi guidance can then be requested via the Taxi Assist form.
- `Clear()` / the `Clear Plan` button fully drops the pending selection.

## Integration Points

### MainForm

- `MainForm.HandleSpecialAnnouncements` (`MainForm.Announcers.cs`) feeds each `TAXI_GUIDANCE_POSITION` update into `taxiGuidanceManager.UpdatePosition(...)` (this line said `MainForm.OnSimConnectData`, a name the code never had).
- `HotkeyAction.TaxiAssistForm` (input `Shift+Y`) → opens `TaxiAssistForm`.
- `HotkeyAction.TaxiStatus`, `TaxiRepeat`, `TaxiContinue`, `TaxiHoldShort`, `TaxiStop` → delegate to manager methods.
- `HotkeyAction.LandingExitPlanner` → opens `LandingExitForm`, pre-filling ICAO and runway from `simConnectManager.GetDestinationAirport()` / `GetDestinationRunway()` when an ILS destination is set, otherwise from `flightPlanManager.CurrentFlightPlan.ArrivalICAO` / `ArrivalRunway` (`LandingExitPlannerPreset.Resolve`). The airport load selects the preset runway by normalised designator, only for the preset airport, and a second load of the airport already loading joins the one in flight.
- `OnSimVarUpdated` forwards every `SIM_ON_GROUND` update to `landingExitPlanner.ProcessGroundState(...)` while `HasPendingExit` is true, through a fresh `simConnectManager.RequestAircraftPositionAsync` read (lat/lon/true heading/GS), never the cached `LastKnownPosition`, which can be stale from a prior mode and fail the 40 kt touchdown gate [EXIT-1]. The callback rechecks `HasPendingExit` before feeding the planner; with `_activatedThisLanding` that keeps a bouncing ground bit from firing twice.
- Position seeding for takeoff-assist after taxi lineup: when the taxi manager reaches the `LiningUp` state on a runway and the aircraft has arrived, it exposes a reference via `TryGetRunwayLineupReference(...)`. MainForm seeds `TakeoffAssistManager` with that reference **only** when `!takeoffAssistManager.IsActive && !takeoffAssistManager.HasRunwayReference`, so the existing **teleport → takeoff assist** flow is untouched. The teleport dialog's `OnTakeoffRunwayReferenceSet` callback sets the reference directly; once set, the taxi-driven seeding is a no-op.

### Takeoff assist & runway centerline tracker

`Navigation/RunwayCenterlineTracker` is shared between the taxi `LiningUp` state and `TakeoffAssistManager`. The tracker owns centerline projection math; both features consume it to avoid drift between their deviation calculations.

**Heading sanity check at TO Assist activation.** When `TakeoffAssistManager.Toggle` activates with a runway reference (set by the teleport flow OR seeded from `TaxiGuidanceManager.TryGetRunwayLineupReference`), it computes `headingDiff = currentHeadingMagnetic − referenceRunwayHeadingMagnetic` (normalized to ±180). If `|headingDiff| > 3°`, it announces `"Warning: heading X, runway heading Y. Turn left/right to align before rolling."` immediately after the standard activation announcement. Rationale: the centerline tone pans on heading deviation but never speaks (pan-only), and the spoken `"center"` callout reflects **cross-track only** — a pilot who finishes lineup off-heading but on-CL would otherwise hear `"center"` and start the roll without realizing the nose is pointed off-runway. The 3° tolerance matches the taxi-lineup `enterAligned` threshold (so we only warn when lineup wouldn't have considered it aligned either). FAA AIM and standard pilot training require a pre-takeoff heading-vs-runway cross-check; sighted pilots do this visually against the heading indicator, blind pilots need it spoken once.

**Route briefing (Shift+E → Describe Route).** `Navigation/Briefing/TaxiBriefingPlanner` plans the briefing's expected taxi-out/taxi-in legs on a graph built exactly as `LandingExitForm` builds it, through the same pure code guidance uses (`TaxiRouter`, `RouteRunwayCrossings`, `GetLandingExits`, `RunwayLineupTarget` — the lineup-entry maths shared with `TaxiAssistForm.PopulateDestinations`). It never touches `TaxiGuidanceManager`. When the database has no taxiways for an airport, `TaxiBriefingGraphSource.BuildAsync` (called from the planner's `PlanAsync`) builds a PLANNING-ONLY graph from the cached OpenStreetMap data instead (`OsmPlanningGraph`); that graph is a local value inside the call and must never be handed to guidance or a form — the "never steer on online geometry" rule stands. See docs/gemini.md, "Taxi routes in the route briefing".

## Regulatory Alignment (FAA / ICAO / EASA) — where taxi begins

Taxi guidance deliberately does **not** run during pushback. The boundary matters because the DB models taxiways as a graph that starts at the edge of the apron, not inside a stand:

- **ICAO Annex 14 / Doc 9157** — the **movement area** = **manoeuvring area** (runways + taxiways) + **apron**. The apron (stand, taxilanes, pushback area) is explicitly excluded from the manoeuvring area. ATC ground control's taxi clearance applies to the manoeuvring area; the apron is under separate apron management (ramp / apron control at large airports, or under the pilot's responsibility at smaller ones).
- **FAA AIM 4-3-18 / JO 7110.65** — aligns with ICAO. Pushback is an apron operation coordinated with ramp control or ground; the formal taxi phase begins once the aircraft has been pushed onto a taxiway or taxilane and is ready to move under its own power following the taxi clearance.
- **EASA SERA** (Dec 2024 revision) — adopts the ICAO definitions verbatim for member-state airspace.

**Implication for this feature:** the pilot performs pushback with GSX / their pushback add-on. Taxi guidance is started **after** the aircraft is stationary on an apron taxilane or the first assigned taxiway, facing roughly the correct direction. The `StartGuidance` apron look-ahead handles the realistic case where the first route segment is an unnamed stand taxilane: the announcement is `"Steering guidance active. Join taxiway Alpha in 200 feet."` not `"Taxiway Alpha."` The initial-direction mismatch warning catches pushbacks that ended in the wrong direction (120° one-shot threshold).

The feature does **not** attempt to guide pushback itself — pushback instructions come from ATC or ramp in plain English ("push tail south onto Romeo") and depend on stand geometry that isn't always in the DB.

## Universal Airport Support

Everything is driven by the user's local navdatareader database. The code never hardcodes airport-specific taxiway names, parking designators, or runway IDs.

- **Any taxiway name the DB exposes is supported**, including multi-word and vendor-specific names (`LINK 53`, `HAWKER`, `INNER`, etc.). Normalization is limited to trim + whitespace collapse.
- **Parking abbreviations** (`G`, `GA–GZ`, `P`, `NP`, `EP`, and similar navdatareader shorthand) are expanded to full names (`Gate`, `Parking`, `North Parking`, etc.) in `LittleNavMapProvider.MapParkingName`. Custom scenery names fall through unchanged.
- **Small / GA airports** work as long as the DB has taxi paths. Airports with unnamed paths (type `T` with null name) are still routable — announcements fall back to "unnamed taxiway" with a bearing.
- **Stress-testing:** `EGLL` (Heathrow) was used to validate long multi-taxiway routes, hold-shorts, and multi-word names. All behavior must continue to work on small fields.

### Navigraph data

Navigraph taxi data flows in **at database build time**, not at runtime. When the user has a Navigraph subscription and `NavigraphUpdate=true` is set in the navdatareader configuration, navdatareader merges Navigraph's taxiway/parking/runway data into the generated SQLite during the update step. From then on it's just normal rows in `taxi_path` / `parking` / `runway` — `LittleNavMapProvider` reads them identically to sim-native data. There is no runtime Navigraph API call in this feature; if the user's DB was built with Navigraph enabled, the better data is already there.

### Operational-flag filtering (closed / takeoff / landing)

`runway_end` carries `has_closed_markings`, `is_landing`, `is_takeoff` integer flags. Many DB builds (the test build this app was developed on) populate every row with permissive defaults — `LittleNavMapProvider.SafeReadBool` reads them safely with permissive defaults if the column is missing or NULL, so those DBs see every runway. Third-party scenery and certain Navigraph merges DO populate these flags; on those builds:

- **Taxi Assist Form** drops runways with `IsClosed = true` from the destination dropdown and the hold-short-of-runway pickers — you can't taxi-to-takeoff a closed runway. It does not read `IsTakeoff`: some navdata marks reciprocal ends asymmetrically (EIDW 10L), and filtering on it hid runways in everyday use.
- **Landing Exit Planner Form** drops runways with `IsClosed = true` only. `IsLanding = false` just means the navdata publishes no instrument approach, and ATC still assigns such runways for landing (EIDW 10R), so neither the form nor the touchdown runway match (`LandingRunwayMatch.IsLandable`: open and not water) reads it [EXIT-3].

Defaults stay permissive so this is purely additive: users on sparse DBs see no behavior change, users on rich DBs get the filtering automatically. Avoids "WTF" moments on VATSIM where a controller would never have cleared the closed runway you somehow picked.

The Landing Exit Planner shows no wind. A "Wind awareness" section here (from the first taxi commit, 2026-05-09) described a per-runway headwind/tailwind suffix in its runway list that was never built; it was dropped at the owner's word on 2026-11-30. The planner recommends no exit: that would need aircraft-performance data BA does not have (approach speed, weight, brake configuration). When the aircraft lands on another runway or the other end, the touchdown re-plan does pick an exit, screening with a stated comfortable deceleration (see the landing-exit runway check below).

## GSX Gate Integration

When **GSX Pro** is running and has a profile for the airport, it becomes the
**authoritative** source for gates/stands — GSX's metadata (heavy/jetway/VDGS,
exact positions) is far more accurate than navdata's, so navdata's own
heavy/jetway classification is never shown when GSX can answer. GSX availability
for gate sourcing = GSX running this session — `GsxService.CouatlStarted` (the
Remote API's flag) OR `SimConnectManager.GsxCouatlStartedLVar` (GSX's own
`L:FSDT_GSX_COUATL_STARTED`, which every GSX build publishes, Remote API or not;
see [gsx.md](gsx.md)) — AND a matching profile exists. Never the Remote flag alone:
that silently floored these local-file features at GSX 4.0.1. When GSX is absent,
everything falls back to navdata unchanged.

### Gate source (GSX-authoritative overlay)

`GateDataSource` builds the gate list as an **overlay**: GSX metadata wins;
position comes from the GSX `.ini` `this_parking_pos` when present, else the
matched navdata stand's position; navdata-only stands are appended (nothing
lost). Matching is by number + suffix, disambiguated by concourse (navdata `GC`
→ GSX `C`). Size/heavy is derived from GSX `maxwingspan` → ICAO wingspan code
(A&lt;15 B&lt;24 C&lt;36 D&lt;52 E&lt;65 F≥65 m; heavy = E/F), not the ambiguous
`.ini type` enum. VDGS type (`SafeDockT42`, `Marshaller`, …) and the
`parkingsystem_stopposition` (nose-stop) are carried on `ParkingSpot`
(`VdgsType`, `StopLatitude/StopLongitude`, `MaxWingspanMeters`, `Source`).

Profiles are parsed universally (`GsxProfileParser`) — pure-numeric gates,
suffix glued to number (`218l`), direction-prefixed parking (`w parking 4`),
and letter-before-number-as-concourse vs letter-after-as-suffix are all handled.

### Search / concourse filter

Both the Gate Teleport and Taxi Assist gate pickers have a type-to-filter box
(`GateSearchFilter`) matching on name + number + suffix, with concourse-token
filtering — works with or without GSX.

**Per-ICAO gate-list cache.** `TaxiAssistForm` caches the airport's gate list as
(spot, resolved graph node) pairs per (ICAO, gate-list SOURCE token —
`GateDataSource.GetGateListVersion`, an O(1) compare-only token that moves when GSX
publishes the airport after the list was built); the search box and the fitting
filter then filter **in memory** on each keystroke (matching the `GateTeleportForm`
pattern). The token is re-checked on show and at the top of Calculate, rebuilding only
on an UPGRADE (fallback → API, or a fresh API publish), never on the downgrade a
transient GSX drop causes; a chosen stand the rebuilt list no longer carries leaves
NOTHING selected (never item 0) and is announced. Do not reintroduce per-keystroke
directory enumeration + navdata query + per-spot nearest-node resolution on the UI
thread — the token check is a property read, nothing more.

### "Show only fitting stands" filter

The fitting checkbox uses `ParkingSpot.FitsAircraft(wingspanFeet)`, which is
**source-aware**: GSX stands compare the aircraft's wing span (converted to
metres) against GSX's authoritative `MaxWingspanMeters`; navdata stands use the
physical parking `Radius` (feet) vs half the wing span. A GSX stand with no
`maxwingspan` is treated as fitting (never hidden). (The earlier code compared
GSX's metre-based radius against a feet threshold and hid almost everything —
fixed.)

### Auto-select gate on Calculate Route

Setting `GsxAutoSelectGateOnRoute` (default on). When Taxi Assist calculates a
route to a gate, `GsxRemoteGateSelector` sends GSX's documented `gate.select`
verb over the Couatl Remote API with the stand's own identifier
(`ParkingSpot.GsxIdentifier`, taken verbatim from
`handlerData.airport.parkings` — never a label rebuilt from `Describe()` or
`Name`/`Number`) — one request, one typed response, no menu interaction of any
kind. The selector feature-checks the `gate` token in `hello.capabilities`
first (GSX 4.0.8+); when it's absent, nothing is sent and the pilot still
routes and taxis the aircraft manually, they just have to select the gate in
GSX themselves. That last part is SPOKEN, once per dialog session, but only
when GSX advertised a capability list that simply lacked `gate` — positive
evidence of a connected 4.0.1-4.0.7 build. An empty list says nothing about
the version (usually the Remote API isn't connected at all), so it stays
silent rather than send the pilot after an update they may already have.

GSX's result is interpreted, never guessed. `services_active` (GSX already
committed at a different gate) retries **exactly once** with
`revokeServices: true` and is announced, so the pilot knows the previous
stand's services were torn down. `assigned_to_other` (the stand is AI-occupied)
is announced and **never** auto-`force`d — overriding it silently would put a
blind pilot nose-to-nose with an aircraft they cannot see. `ambiguous` (several
stands matched the identifier) is announced rather than guessed at. A
`too_small` warning on an otherwise-successful selection is always spoken — it
is GSX's own verdict on the real airframe, and there is no other route to that
information. `already_parked`/`already_selected` — GSX had already prepared (or
you are already parked at) that stand — are SPOKEN too ("GSX is already set up at
Gate A12."): the vendor guide's "nothing to do" is about not retrying, not about
not telling the pilot, and silence there is the wrong-stand failure by another
route (see the invariant [GSX-4] in [invariants/gsx-remote.md](invariants/gsx-remote.md) and [gsx.md](gsx.md)). Every announcement
is QUEUED (`Announce`), never immediate, so it can't interrupt a taxi callout. See `GsxGateSelectAnnouncer` for exactly which of
`gate.select`'s outcomes are spoken and why the rest are deliberately silent.

**Changing gates:** re-running Calculate to a different stand simply sends a
new `gate.select`; the reentrancy guard SERIALIZES overlapping calls (so two
Calculate clicks can't have the second call's `revokeServices` race the
first's) rather than rejecting the second outright — a pilot who spots a wrong
pick and immediately corrects it gets GSX ending on their last request, not a
dropped correction behind a busy message.

Confirmation is immediate and synchronous, straight off `gate.select`'s own
result payload — there is no L:var to poll and no lag. See
[GSX Integration](gsx.md) for the full verb/result shapes, the two
retained `.ini`/`.py`-parsing paths (remote-airport gate lists; the docking
stop position, which the Remote API cannot supply), and
`gsx-gate-select.log`'s per-attempt line (identifier sent, resolved gate,
warnings, outcome).

## VDGS / Marshalling Docking

After a taxi route to a gate is calculated, **docking guidance auto-engages** when
the aircraft is on the ground near the selected gate's stop position — specifically
when ground speed is low (≤ 15 kt), the aircraft is within the engage range of the
stop position, and it is roughly facing the gate (within the 70° cone). Docking
guidance never modifies taxi guidance's route or state; until it actually engages,
taxi runs its normal arrival sequence in full, and once engaged docking owns the
arrival callouts (see *Engage-latched arrival ownership* below).

**Engage range**: For `.ini` gates that carry a `gatedistancethreshold` value (the
distance at which GSX activates the VDGS), that value is used as the engage range
instead of the fixed 50 m default. It is clamped to [20, 70] m. For navdata-only
and `.py` gates (no `gatedistancethreshold`), the fixed 50 m applies.

### What it does

Three simultaneous audio feedback streams activate on engagement:

1. **Lateral steering tone** — reuses `TaxiSteeringTone` (pan left/right) to keep
   the nose on the gate centreline. The tone waveform and volume are the same as
   the taxi steering tone setting; there is no separate waveform/volume for it.

2. **Proximity beeper** (`ProximityBeeper`) — an accelerating click/beep whose
   cadence is analogous to a car parking sensor: slow and separate far out (~60 m),
   progressively faster as the aircraft closes, and solid (continuous) at the stop
   position. The beep sound (waveform) and volume are independently configurable
   in Taxi Guidance Options.

3. **Spoken distance milestones** — at 30 m, 20 m, 10 m, and 5 m: `"30 metres."`,
   `"20 metres."`, `"10 metres."`, `"5 metres."`. The final callout at the stop
   position is **`"GSX docking complete."`** where the nosewheel stands on GSX's own
   stop position, or **`"Stop."`** for deice pads, navdata-only gates and stands
   where docking ends at another point ([gsx.md](gsx.md)). If the aircraft overshoots, the system announces `"Stop. You have passed
   the stop position."` immediately. Spoken distances honour the Distance units
   setting (`DistanceFormatter` / `UserSettings.GroundDistanceUnit`).

On engagement, the system announces the gate's VDGS/guidance type once when it is
known from the GSX `.ini` profile's `parkingsystem` key:

| `parkingsystem` family | Spoken phrase |
|---|---|
| `Safedock*` / `SafeDock*` | "SafeDock display" |
| `Marshaller` | "Marshaller" |
| `Agnis*` | "AGNIS" |
| `Apis*` | "APIS" |
| `Rlg*` | "lead-in lights" |
| `VgdsDeIce*` | (none — deice branch) |
| `Vgds*`, `Honeywell*`, `Dummy`, `1` | (none — not actionable) |
| navdata / `.py` gate (no `parkingsystem`) | (none) |

For example: `"Docking guidance. SafeDock display. 45 metres to stop. Jetway on your left."`

On reaching the stop position:
- **On GSX's own stop** (`DockingStop.AtGsxStop`) — announces `"GSX docking complete."` and
  silences beeper and tone.
- **Navdata gate, deice pad, or a target other than GSX's stop** — announces `"Stop."` as before.

### Target position precedence (universal)

Two different "positions" exist per spot, and they have different priority chains:

**Docking stop target** — `DockingGuidanceManager` reads the preserved
`ParkingSpot.StopLatitude / StopLongitude / StopHeading` fields **directly**
(sourced from the GSX profile's `parkingsystem_stopposition` key parsed by
`GsxProfileParser`) and falls back to the spot's position when they are absent.
The stop position is the most precise docking reference; it matches what the
visual SafeDock/marshaller boards display inside the sim. `StopHeading` is the
gate-facing true heading used as the centreline reference for both lateral
steering and the along-track distance calculation.

**Spot position (display / teleport / routing)** — chosen by `GsxNavdataMerger`
in this order:

1. **GSX parking position** — the `this_parking_pos` coordinate (the actual
   aircraft-datum parking position).
2. **Navdata parking position** — the raw parking spot lat/lon from the
   `LittleNavMapProvider` / navdatareader `parking` table (also an aircraft-datum
   location), when the section's stop lies in front of it (`GsxStopPlausibility`).
3. **GSX VDGS nose-stop** — LAST resort only. The stop position is a **nose-stop
   reference, not an aircraft-datum spawn**: teleporting at it placed the datum
   metres deep into the stand, sometimes at heading 0 when `StopHeading` was
   absent. (It previously sat second, ahead of navdata, which mis-placed
   stop-position-only gates.) The spot is placed 11.4 m behind the stop, the median
   gap of the profiles that give both. Demoting it loses nothing for docking — the `Stop*`
   fields are carried on the spot separately, so docking still drives to the real
   nose-stop.

**No cross-concourse coordinate borrowing.** When a GSX gate has a concourse, the
merger only borrows a navdata candidate's coordinates if the normalized concourses
match; otherwise the spot is **dropped** rather than silently routing a blind
pilot to the wrong pier (e.g. "A12" listed at B12's position).

### GSX `.py` per-aircraft stop offset

Large airports ship a GSX **Python** (`.py`) profile (≈72 installed, including
EDDF). These are NOT parsed for the gate LIST (`GateDataSource` is `.ini`-only),
but they DO carry per-aircraft stop math: each gate's `customOffset` function
returns a longitudinal/lateral offset (in metres) that GSX's VDGS applies so a
777-300 stops a few metres deeper than an A320 at the same stand. Measured at
EDDF A66: a 777-300 stops **+5.3 m** vs the navdata base.

The offset is applied to **every non-deice gate, including `.ini` gates**. It was
once skipped whenever the gate carried a `StopLatitude` (i.e. `.ini` gates), on the
mistaken assumption that the `.ini` stop was already aircraft-exact. It isn't: the
`.py` `customOffset` is GSX's **per-aircraft** adjustment layered *on top of* the
static `.ini`/navdata base, which is why the same gate yields a different offset per
airframe (EDDF A66: 777 = 5.3 m, A380 = 6.3 m, base = 1.65 m). Without it the 777
parked ~5.3 m short at every `.ini` airport (EDDF included).

When the aircraft id is known, `TaxiAssistForm.ApplyGsxStopOffset` resolves the
offset and feeds it to `DockingGuidanceManager.SetStopOffset`:

- `GsxStopOffsetResolver` asks the profile's `_handler.py` first (`gate.setStopPositionOffset`
  replaces the `.py` offset), then locates the airport's `.py` (`GsxProfileLocator.TryFindPyProfile`,
  most-recent match, `_handler.py` companions excluded), parses it with
  `GsxPyProfileReader` (cached by path + last-write-time), and evaluates the gate's
  function with `GsxPyOffsetEvaluator` for the resolved `GsxAircraftId`. `GsxPython` runs both;
  an offset it cannot read is null: docking guides to the parking position and says so (DCK-48).
- A profile made with GSX 4.1.3 or later can keep the stops in the `.ini` instead, one table per
  stand (`stoptable`, `[stop_table_N]`, `ParkingSpot.GsxStopTable`). `GsxStopTable` then stands in
  for the `.py` function; a handler's offset still goes first (DCK-49).
- **Aircraft id resolution is UNIVERSAL** (`GsxAircraftIdMap.TryResolve(icao, wingspanMetres)`):
  the PRIMARY mechanism DERIVES `idMajor`/`idMinor` from the ICAO type designator
  pattern (Boeing `B7Xd` → 707+X·10; Airbus `A3YZ` narrowbody literal / widebody
  300+Y·10; Embraer E-Jets literal) and the ARC code from wingspan (Annex-14:
  A&lt;15 … F≥65 m). A thin exception table holds only genuinely irregular
  designators (B787 and 747-8 bare minor, A350-900 and -1000, neo idMinor 1, A220,
  regional jets, turboprops, McDonnell Douglas types, and the
  **737 MAX family** — `B37M`/`B38M`/`B39M`/`B3XM` → 737 family with
  closest-gauge minor, because the `B3xM` designators break the `B7Xd` pattern
  and resolved idMajor 0, silently losing every idMajor-keyed `.py` stop offset;
  probe asserts lock this). So any
  aircraft — including ones MSFSBA has never seen — resolves to a usable id; the
  raw ICAO is always preserved so ICAO-keyed profile tables hit regardless.
- The evaluator's group fallback tries `"ARC-E"`, bare `"E"`, and `"Heavy"` because
  different scenery authors key their group dicts differently (the `"ARC-X"` form
  dominates the installed profiles).
- **The gate suffix changes the resolved function.** EDDF **A66** (no suffix) →
  777 = **+5.3 m**, but EDDF **A66A** (suffix "A") → 777 = **0 m**: that stand's
  function has no 777 table entry, so it correctly falls to the base 0 (an A320 at
  the same stand gets −2.5 m, proving the function is evaluated rather than parse-
  missed). `tools/GsxOffsetProbe` carries resolver-level asserts that lock this.
- A `STOPOFFSET` diagnostic line (icao / gate# / suffix / `stopLatSet` / aircraft /
  aircraft id / resolved offset) is appended to
  `%APPDATA%\MSFSBlindAssist\logs\docking-aircraft.log` on each route-calculate,
  for one-glance debugging of "offset is 0" reports.

In `DockingGuidanceManager.UpdatePosition`, the stop point is shifted BEFORE any
distance is computed: `LongitudinalMetres` along `StopHeading`, `LateralMetres`
perpendicular (right = +), via an equirectangular metres→degrees conversion. Every
cue (along-track, lineup, milestones) then references the shifted stop. **Deice
areas keep the offset at `GsxOffset.Zero`**. `GsxOffset.Zero`
is the default and a strict no-op — the shift is skipped entirely, so behaviour is
byte-identical to having no offset. No profile or no function for the stand is
`GsxOffset.ByDoor`: a door stops on the position, not the nosewheel (DCK-50);
an offset that is there and cannot be told (a parse error, an aircraft of unknown type)
is null, and docking guides to the parking position and says so (DCK-48).
The applied offset is logged (`stopOffL` / `stopOffLat`) in `docking.log`.

### Geometry (DockingGeometry)

GSX exposes **no docking-distance L-var** — the lateral and longitudinal distance
readouts on the visual SafeDock/marshaller board are internal rendering data with
no SimConnect interface. Guidance is therefore computed geometrically by the
`DockingGeometry` helper class:

- **Along-track distance to stop** — great-circle distance from the aircraft's
  current position to the stop position, projected forward along the gate
  centreline: `d_along = d_gc × cos(headingError)`, where `headingError` is the
  angle between the aircraft's true heading and `StopHeading`.
- **Lateral deviation** — computed via `NavigationCalculator.CalculateCrossTrackError`
  (the same signed cross-track helper used for runway lineup). Positive = right of
  centreline; negative = left.

All internal geometry is in metres. Spoken distances are converted at announcement
time via `DistanceFormatter.FromMetres` to respect the user's Distance units
setting (metres or feet).

### Architecture

`DockingGuidanceManager` is a standalone state machine with four states:

```
Idle → Armed → Docking → Stopped
```

- **Idle** — no gate selected, or guidance is disabled in settings.
- **Armed** — a gate with a known stop position has been selected and the aircraft
  is near the engage range (50 m default, or `gatedistancethreshold` clamped to
  [20, 70] m). Waiting for low ground speed and a roughly gate-facing heading to
  engage.
- **Docking** — all three feedback streams are active. The manager feeds
  `TaxiSteeringTone.UpdateHeadingError`, drives the `ProximityBeeper` cadence from
  along-track distance, and fires spoken distance milestones.
- **Stopped** — along-track distance has reached ~0 (or the aircraft has
  overshot). Lateral tone silent; the beeper holds a solid "docked — hold
  position" tone (except after an overshoot stop, where a "docked" marker over a
  bad park would mislead). **Stopped is escapable** — see *Docking state
  lifecycle* under *Docking precision & GSX stop* below: taxiing away (absolute
  distance > 75 m, any direction) disengages, and backing up > 3 m re-arms to
  Idle so a retry dock re-engages with fresh audio and milestones.

`DockingGuidanceManager.UpdatePosition(lat, lon, headingTrue, groundSpeedKts)` is
called from the same ~30 Hz SimConnect position handler that drives
`TaxiGuidanceManager`. Docking never touches `_route`, `_state`, or any other
taxi-guidance field. The coupling runs the other way only, per frame in MainForm:
`SetSteeringToneSuppressed(IsActive)` (tone mute) and `SetDockingActive(IsActive)`
(arrival-callout ownership) — both driven by docking's engage-latched `IsActive`
snapshot, so taxi's gate-arrival countdown fires normally **until docking
engages** and is suppressed from then on.

### Options (Taxi Guidance Options form)

Two new settings appear in the Taxi Guidance Options form under a "Docking
guidance" group:

- **Docking guidance** — enable/disable toggle (default on). When off, the
  `DockingGuidanceManager` stays in `Idle` and no beep or distance callouts fire.
- **Docking beep sound** — waveform picker (Sine, Square, Triangle, Sawtooth) for
  the `ProximityBeeper`. Independent of the steering-tone waveform setting.
- **Docking beep volume** — slider, independent of the steering-tone volume slider.

The **lateral steering tone** during docking reuses the existing taxi steering-tone
waveform and volume settings (no separate control — same tone the pilot is already
calibrated to from taxiing).

### Pure-logic verification

`tools/DockingProbe` is a console probe that exercises
`DockingGeometry` and the `DockingGuidanceManager` state machine against scripted
position sequences:

- Nominal approach: aircraft starts 60 m out, step-closes to 0 → verifies
  milestone firings, beeper cadence steps, and final `"Stop."` announcement.
- Overshoot: aircraft crosses the stop position → verifies the overshoot
  announcement.
- Lateral deviation: aircraft offset from centreline → verifies steering-tone pan
  direction (left = steer left, right = steer right) is consistent with
  the cross-track sign (`RunwayCenterlineTracker.Compute(...).CrossTrackFeet`, + = left of the
  centreline, read by `DockingGuidanceManager.ComputeLineupError`; this line said
  `DockingGeometry.CrossTrackMeters`, a name the code does not have).
- Target precedence: verifies GSX stop-position wins over navdata parking when
  both are present.

Run with `dotnet run --project tools/DockingProbe -p:Platform=x64` → expect
`ALL PASS`.

### Nosewheel stop & door-side cue

GSX's stop position, moved by the airport's `.py` offset, is where the
**nosewheel** stops. The simulator reports the aircraft **datum**, so
`DockingStopResolver` puts the datum the nosewheel distance short of it. A parking
position (`this_parking_pos`, navdata) is a datum position already: a stand without
a GSX stop position gets no shift, and one within 1 m of the parking position, with no
offset, is taken as that position. A datum that would end up further behind the parking
position than GSX counts as parked there (half the stand's rectangle where it has one, else
its `gatedistancethreshold`) is brought inside it (DCK-18). The "Stop" threshold is **0.3 m**
(`StopToleranceMetres`, see *Docking precision & GSX stop* below).

Measured on 2026-12-24 on the Safedock display at OTHH A7 (A350-900): the datum
17.40 + 9.62 − 24.22 = 2.80 m past the parking position reads "OK 0.1"; on the stop
itself, as before, it read "TOO FAR 20.2 mt".

The distance is the loaded aircraft's own: `nosegear` in its `gsx.cfg`, or the nosewheel
contact point of its `flight_model.cfg`. An aircraft with neither goes by its type: another
aircraft's `gsx.cfg`, or 92 % of the published wheelbase, which errs short. If none is known the datum never goes past the parking
position, and the engage phrase says so.

**A stand whose profile gives it no stop function and no stop table is the exception:** there
GSX puts a door on the stop position, the preferred one where the stand has a jetway and that door
is no more than 15 m behind the nosewheel, else the one furthest ahead (DCK-50). Never use the door where the profile gives an
offset, 0 included. See DCK-16 for the history and for what is still unproven.

**The other thing `gsx.cfg` feeds: the door SIDE cue.**
`Services/Gsx/GsxAirplaneProfile.cs` reads each aircraft's `gsx.cfg`
`[exit<preferredexit>] pos` lateral (first) column — negative = left — to
announce *"Jetway on your left/right."* (or *"Door on your …"* for stands
without a jetway) at docking engage. The scan covers aircraft package folders
(`…\SimObjects\Airplanes\*\gsx.cfg`, package root from `UserCfg.opt`) and GSX's
per-aircraft profiles (`%APPDATA%\Virtuali\Airplanes\*\gsx.cfg`), runs on a
background thread, and is cached for the session. Hardening: the map build is
**single-flight via `Lazy`** (concurrent multi-second scans can't race), the
directory walk is **depth-bounded (6)** so texture/sound trees are never crawled,
and `UserCfg.opt` parsing **excludes `InstalledPackagesPathNextBoot`** lines
(which could resolve a not-yet-active packages path after a relocation).
`MainForm.OnAircraftIcaoTypeDetected` locks its `_refreshedIcaos` set and
rechecks the ICAO is still current before publishing the door side, so a late
refresh for the previous aircraft cannot clobber the new one. Aircraft with no
`gsx.cfg` simply get no door-side phrase.

**Engage cadence.** Docking guidance auto-engages on the ground within the engage
range of the stop (50 m default, or the gate's `gatedistancethreshold` clamped to
[20, 70] m) at ≤ 15 kt, provided the aircraft is roughly facing the gate.
Distance milestones are unit-native (metres or feet per the Distance units
setting). "Slow down" is announced at 6 m. "Stop" fires at 0.3 m
(`StopToleranceMetres`).

### Docking precision & GSX stop

These refinements tighten the final few metres so the door lands within jetway-
bridge tolerance and the pilot gets an unambiguous "stop here" cue.

- **Docking completion stops taxi guidance.** `DockingGuidanceManager` raises a
  `DockingCompleted` event once on the Docking → Stopped transition (including
  overshoot), fired outside its lock. `MainForm` subscribes and calls
  `taxiGuidanceManager.StopGuidance()` (thread-safe and silent), so the flow ends
  cleanly instead of taxi sitting in LiningUp forever after parking.
- **Engage-latched arrival ownership.** `MainForm` feeds
  `taxiGuidanceManager.SetDockingActive(dockingGuidanceManager.IsActive)`, where
  `IsActive` = the docking state machine is **engaged** (Docking or Stopped) — a
  lock-free volatile snapshot, so the per-frame read costs no lock (and no
  SettingsManager static-lock acquisition). Taxi speaks its FULL arrival
  sequence — parking countdown, "Stop. Hold position.", "Align with X",
  "Destination reached", "Parking brake." — right up until docking actually
  engages; once engaged, docking owns the arrival through Stopped and taxi stays
  quiet so the two never contradict. **Do NOT widen this back to gate-set
  semantics** (the removed `OwnsArrival` = gate set + docking enabled): with that
  design, a navdata gate where docking never engages — approach outside the 70°
  cone, stop beyond engage range, approximate navdata heading — arrived in
  **total verbal silence**. The deliberate trade: a brief sequential overlap is
  possible (taxi's stop callout fires, then docking engages with its own
  countdown a moment later); that overlap is self-correcting and far better than
  silent arrivals. The same `IsActive` read also drives the steering-tone mute
  via `SetSteeringToneSuppressed`.
- **Jetway-precise lateral lineup** (`ComputeLineupError`). The intercept dead-band
  was tightened **8 ft → 1 ft** (the 8 ft band stopped correcting cross-track below
  8 ft, parking the aircraft up to ~2.4 m off centerline), and `SaturationFt` (now
  `DockingGeometry.InterceptSaturationFt`, beside `InterceptDeadbandFt`) went
  60 → 40 (a small residual still earns a usable correction angle). Cross-track
  convergence is a function of distance travelled, not time
  (`d(cross)/d(forward) = −sin(angle)`), so it closes the same per metre at 1 kt as
  at 5 kt — no slow-speed special-casing — and the continuous sqrt ramp never
  springs a late turn.
- **Final alignment turn completes earlier.** The intercept-fade squares the heading
  to pure gate heading by **2.5 m out** (`FadeStartM`/`FadeEndM` = 6/2.5, was 4/1; now `DockingGeometry.SquareUpStartMetres`/`SquareUpEndMetres`),
  so an over-rotated gate entry (~5° off the taxi turn) finishes the squaring turn
  with room to creep straight in, instead of cramming it into the final metre and
  stopping ~2° off.
- **Precise, unforgiving stop + persistent "docked" tone.**
  - `StopToleranceMetres` tightened **0.5 → 0.3 m** (drives gate IsStop, the solid
    tone, and the "GSX docking complete." callout), so the pilot lands within
    ~0.3 m of the exact stop.
  - The beep plateau is removed: `BeepNearMetres = StopToleranceMetres`, so the
    accelerating pulse keeps speeding up right to the stop with **no** max-speed
    plateau. The old 2 m plateau made everything from 2 m to the stop sound
    identical, so pilots read "fast beep" as "stop" and parked short, mid-turn.
    Now the rule is simple: accelerating pulse = keep creeping; solid tone = stop.
  - The solid continuous tone was previously dead code — the state machine called
    `_beeper.Stop()` at the same 0.3 m threshold the solid tone begins, so the beep
    just vanished at the stop. Fixed: at IsStop the lateral pan tone stops but the
    beeper is held in its solid mode and keeps sounding through the Stopped state as
    a "docked — hold position" marker, until the pilot ends guidance (Stop taxi
    guidance button → `SetDestinationGate(null)` → `ResetLocked` stops it) or taxis
    or backs away (see the lifecycle bullet below). An **overshoot stop does NOT
    hold the solid tone** (a "docked" marker over a bad park would mislead) and no
    longer disposes the beeper, so a retry dock re-engages with working audio.
- **Docking state lifecycle — Stopped is escapable, every state is exitable.**
  - **Taxi-away disengage uses ABSOLUTE distance, not along-track.** Along-track
    goes **negative** once the stop is behind the aircraft, so the old
    `alongM > 75` check could never fire for a forward taxi-out and the Stopped
    state (with its solid tone) latched forever. Raw distance > 75 m
    (`DisengageRangeMetres`) now disengages in any direction — including a stale
    next-flight gate hundreds of kilometres away.
  - **Backing up > 3 m past the stop re-arms to Idle** (`RearmBackupMetres`): a
    pilot who overshoots (or wants a better park) backs up a few metres and the
    normal Idle/Armed → `ShouldEngage` path re-engages with fresh audio and fresh
    milestones.
  - **Disabling docking (or losing the gate) mid-approach fully resets**
    (`ResetLocked`, not just silence). Leaving `_state` latched at Docking/Stopped
    kept `IsActive` true forever, so MainForm went on muting taxi's steering tone
    every frame and the pilot had no lateral cue for the final gate turn.
  - **Stopped-short closure.** Engaged + sitting still (gs < 0.5 kt) for ≥ 4 s with
    0.3–10 m still to go → *"X to stop. Continue forward."* Taxi's own
    stopped-in-zone "Stop. Hold position." cue is suppressed while docking owns
    the arrival, so docking must provide the verbal closure itself — otherwise the
    pilot gets an endless fast-but-not-solid beep and no explanation.
  - **Stale-gate lifecycle.** Takeoff-assist activation and `LandingRollout` entry
    both clear the docking gate (`SetDestinationGate(null)`) — the previous
    arrival is over. Without this, a stale departure gate could keep `IsActive`
    latched on landing and mute the landing-exit rollout steering tone. (The
    absolute-distance disengage also self-heals this, but takeoff is the
    unambiguous boundary.)
- **Gate-lineup "aligned" band is docking-aware; gate lineup never pulses.** The
  aligned hysteresis in the gate-lineup branch is **tight (enter 1° / 12.5 ft,
  exit 2° / 25 ft) only while docking is engaged** (`_dockingActive` — docking's
  tone and 0.3 m stop own the precision, and taxi's verbal is suppressed anyway,
  so the tight band just keeps the brief pre-mute window from flapping) and
  **forgiving (enter 4° / 25 ft, exit 7° / 40 ft) otherwise**: the synthetic
  centerline runs through the navdata parking point, which is routinely metres
  off the real stand markings, and demanding ~12 ft to a possibly-offset point
  left correctly-parked pilots permanently "not aligned" with no "Parking brake."
  cue. The runway-style stopped-misaligned **pulse was briefly enabled for gate
  lineup and is removed — do not re-add it**: precision parking is docking's job,
  and pulsing 3 Hz at a correctly-parked pilot demanding precision to a wrong
  point is a misfeature. Runway lineup keeps its pulse (its centerline reference
  is authoritative).
- **Hot-path gating.** Docking's far-field telemetry + lineup math run only when
  engaged or within 150 m raw distance (`DetailRangeMetres`) — at taxi distances
  they fed nothing but the `docking.log` line, which cost an open/append/close
  file write twice per second on the SimConnect thread, under the docking lock,
  for the entire taxi. Similarly on the taxi side, the hold-short / parking /
  exit-approach / runway-end callout paths early-out once all their latches have
  fired — don't reintroduce per-frame milestone-table builds.
- **`docking.log` telemetry includes absolute coords.** Lines now carry
  `stopLat`/`stopLon` (the computed stop target) and `acLat`/`acLon` (aircraft
  position) alongside the relative `along`/`crossFt`, enabling a direct comparison
  of docking's target against a known-correct GSX position.
- **SimConnect heading-unit gotcha (live verification).** SimConnect's
  `PLANE_HEADING_DEGREES_TRUE` / `_MAGNETIC` arrive in whatever unit the read asks
  for, whatever the name says (DCK-34). The MCP/SimConnect read used to verify
  docking returned **radians** (a logged 5.93 = 339.7°; multiply by 57.2958,
  180/π), while MSFSBA's own position stream asks for degrees, so
  `AircraftPosition.HeadingMagnetic` is already degrees: never convert it again.
  Latitude/Longitude are in degrees. This matters for any future MCP/SimConnect
  live-verification of docking geometry.
- **GSX operational note: engines OFF for services.** GSX will not offer ground
  services (deboarding, jetway, etc.) while engines are running — it prompts "stop
  engines to request services." This is GSX behaviour, not an MSFSBA docking bug; a
  precise dock with engines running still won't surface service options.
- **Verified live (EDDF A66 / B77W, engines off):** offset 5.30 m applied; docking
  target (50.04691716, 8.56034700) heading 339.9° true; a real dock stopped ~0.6 m
  short and 0.27 m left of centerline, and GSX accepted services. That target was one
  nosewheel distance too deep (DCK-16); the check has to be repeated.

### Remote deicing guidance

GSX airport profiles describe remote-deicing pads as **`is_deicearea=1`
sections** — "special parking spots" with `this_parking_pos`,
`parkingsystem_stopposition` (lat/lon/heading), `radius`, and
`parkingsystem=VgdsDeIceWall`. These are not ordinary gate stands; they are
dedicated apron pads where aircraft are parked over the pad centre while ground
equipment applies deicing fluid.

**Data pipeline:**
- `GsxProfileParser` recognises `is_deicearea=1` sections and sets
  `ParkingSpot.IsDeiceArea = true` on the resulting record. All other fields
  (`StopLatitude`, `StopLongitude`, `StopHeading`, `Radius`, `UiName`) are parsed
  identically to a normal GSX gate — the stop-position keys use the same
  `parkingsystem_stopposition` format.
- `GateDataSource.GetDeiceAreas(icao)` exposes the deice-pad list for an airport.
  Deice areas are **excluded from the normal gate list** returned by
  `GetParkingSpots` — they would be confusing destinations in the taxi-to-gate
  flow; they are surfaced only through the dedicated "De-icing area" destination type.

**Taxi Assist — "De-icing area" destination type:**
`TaxiAssistForm`'s Destination type combo box includes a **"De-icing area"** entry
(index 3; "Deice Area" until 2026-11) alongside Runway and "Gate, stand or parking". When selected, the Destination combo
populates with the airport's deice pads by `UiName` (e.g., `"De-Ice Pad 1"`). If
no GSX profile is active or the profile has no `is_deicearea=1` sections, the
combo shows `"No deicing areas at this airport"` and the Calculate button is
disabled. Routing to the chosen pad, hold-short insertion, and off-route
recalculation work identically to any other gate destination — the pad's
`this_parking_pos` lat/lon is the routing endpoint and the nearest graph node
within `MAX_PARKING_TO_GRAPH_M` is the A* target.

**Docking — nosewheel on the pad's stop (no `.py` stop offset, no door-side phrase):**
The nosewheel stops at the pad's stop position, as at a gate (DCK-16, measured on
GSX's own deicing wall). `DockingStopResolver` keeps the GSX `.py` per-aircraft stop
offset at `GsxOffset.Zero` there and applies no door and no occupancy circle. On engagement
the system announces **`"Deicing guidance…"`** (followed by the distance to the
pad) instead of the SafeDock / Marshaller / neutral docking callout used for gate
stands. All other docking streams (proximity beeper, lateral steering tone,
spoken distance milestones) are identical to gate docking.

**Scope:** This feature covers **positioning and guidance to the deice pad**.
The deicing service itself — calling the trucks, the fluid application sequence,
the "deicing complete" confirmation — is GSX's own workflow, invoked through the
GSX menu as normal. The two concerns are fully decoupled: MSFSBA's guidance ends
at "Stop" on the pad; the pilot then interacts with GSX to request deicing.

**Airport coverage:** Only applicable at airports whose GSX profile contains
`is_deicearea=1` entries (EGLL, KDFW, KDEN, EHAM, EDDF, and similar large hubs
with remote deicing infrastructure). Airports without a GSX profile, or whose
profile has no deice sections, show the "No deicing areas at this airport"
placeholder and are unaffected.


### High confidence
- Graph data quality — verified across KJFK, EGLL, and GA fields; thousands of airports with named taxiways.
- SimConnect lat/lon precision on ground is sub-meter — more than enough for taxiway centerline tracking.
- Steering tone builds on the same battle-tested `AudioToneGenerator` + panning provider as hand-fly and visual guidance.
- ATC route validation — the router can check every taxiway name against the graph before starting.

### Known limitations
- No automatic ATC taxi-route capture (no SimConnect API exposes ATC clearances). User types what they hear.
- Pushback isn't guided. User must pushback manually (or teleport) before guidance can start.
- Custom scenery may diverge from navdatareader data; deviation detection + auto-reroute handles this gracefully but isn't perfect.
- No traffic awareness at intersections — pilot must listen to ATC for sequencing.

### Future work — DB fields not yet exploited

The navdatareader schema exposes a few fields this feature currently ignores. None are blocking; each is a marginal refinement if a real case comes up:

- **Directional hold-short filter.** `taxi_path.start_dir` / `end_dir` (`F`/`N`) indicates whether a hold-short node is directional (only one approach direction) or non-directional. The router currently treats all HS/IHS nodes as bidirectional. A directional filter would prevent routing "through" a one-way hold from the wrong side at airports that model this. Audit: 42,376 HSND undirected vs. 38,458 directional across the test DB — the non-directional majority is the common case, so the refinement is lower-priority.
- **ILS critical-area protection.** `runway_end.ils_ident` identifies ILS-equipped runways (~4,135 in the test DB). The IHS-over-HS preference stops behind the correct line when the IHS and HS sit on the same final approach (now gated by `SAME_APPROACH_IHS_MAX_M`, see "Runway hold-short selection" above); an explicit `ils_ident != NULL` hint could also be used to *force* IHS-preference even if the router's first match was HS — not currently needed, but worth noting if edge cases appear.

**Displaced-threshold handling (implemented).** `runway_end.offset_threshold` (feet) is now applied in `GetLandingExits`: the along-runway distance of each candidate exit is measured from the physical pavement start, then the offset is subtracted to produce `DistanceFromThresholdFeet` (from the landing threshold) and `DistanceFromTouchdownFeet` (from landing threshold + 1000 ft aim point). On runways with a non-zero offset (e.g. KJFK 13R at 2055 ft, KJFK 22R at 3438 ft, EGLL 27R at ~1004 ft), this keeps the "distance from touchdown" column honest — an exit listed at 2000 ft is 2000 ft past the landing threshold, not 2000 ft past the pavement start.

### What makes this reliable for blind users
- **Dual feedback**: continuous tone (fine) + speech (tactical). Neither alone is sufficient; together they give complete guidance.
- **Advance warnings**: 300 ft for turns, 300/150/50 ft for hold-shorts, distance countdowns for gates.
- **Safe defaults**: hold-short = silence (stop moving). Deviation = auto-reroute. Unknown state = bearing + distance fallback.
- **User always in control**: hotkeys for status, repeat, continue, stop available at any time.

## Unreachable-runway safety net, tone slew limiter & start cues

Three related behaviors added after an OMDB/PHNL 04L user session where a taxi
clearance ended on a taxiway that only *parallels* the destination runway (no
connector taxiway to the runway itself), so guidance silently held short ~450 m
off the centerline and the lineup tone panned forever.

- **Unreachable-runway warning (route load).** For a runway destination,
  `LoadRoute` measures the perpendicular distance from the route's destination node
  (not its truncated hold-short end) to the runway centerline
  (`DestinationCrossTrackMeters`). Beyond
  `RUNWAY_REACH_MAX_CROSS_M` the route doesn't reach the runway. The full detail
  ("ends about N to the side of Runway X … missing the connecting taxiway …") is
  put in the route-summary **box** (`LastRouteSummary`); a **short** spoken form
  is exposed via `LastRouteReachWarning`. The route still loads — ATC routings and
  odd navdata exist; the pilot decides.
- **Warning is spoken AFTER `StartGuidance`, by the form.** Announcing it inside
  `LoadRoute` (even `AnnounceImmediate`) doesn't work — `OnCalculateClicked` calls
  `StartGuidance` immediately after, and its first-taxiway callout stomps it
  (confirmed in-sim: pilot saw it in the box, heard the taxiway, never the
  warning). `TaxiAssistForm` speaks `LastRouteReachWarning` via `AnnounceImmediate`
  *after* `StartGuidance`. The spoken summary is **skipped** when a reach warning
  is present (still in the box), and a 12.5 s `START_WARNING_CHATTER_GRACE_SEC`
  window — open at guidance start whenever a route-reach OR unmapped-start
  warning is pending — holds the advance turn notice, the "… ahead."
  callout and the curve cue, which wait and speak normally once the window
  closes. The taxiway-change callout is held the same way, but — unlike
  those three — has no early-clearing latch to protect, so once the window
  closes it either speaks the deferred name or, if the route has since moved
  past it, drops it silently instead (`TaxiwayChangeGate`). The
  taxiway-crossing callout is handled and skipped while the window's open,
  as before. Hold-shorts / runway crossings / the lineup bailout are
  never gated. The window is sized from the measured System.Speech Rate-0
  length of the longest start utterance it protects — a destination-not-connected
  warning followed by the route-start turn cue, 10.41 s — plus about a fifth;
  it does not cover a longer SayIntentions import summary spoken ahead of the
  warning.
- **Lineup bailout (during lineup).** If the runway-lineup phase sits beyond
  `LINEUP_UNREACHABLE_CROSS_FEET` for `LINEUP_UNREACHABLE_SEC` without converging,
  a one-shot bailout speaks ("This route does not reach Runway X. Reprogram …").
  This catches recalc-built routes too (which bypass `LoadRoute`). Both latches
  reset on `LoadRoute` / `StopGuidance`.

**The destination node is a runway ENTRANCE, not just the nearest node (LPPT 20).**
`TaxiAssistForm` resolves a runway destination through
`TaxiGraph.FindRunwayLineupEntryNode`, not a bare `FindNearestNode` of the lineup
point. The lineup point comes from the navdata `start` row, which is trusted for
where ALONG the runway the departure begins — correct at a displaced threshold, and
the reason `SnapStartToRunwayCenterline` exists — but nothing guarantees a taxiway
MEETS the runway there. LPPT 20 has a 1955 ft (596 m) displaced threshold with its
start row on it, ~619 m into the takeoff run, while the taxi network touches that
centerline only at S3 (~70 m, the full-length end) and U5/U6 (~1396 m). Nearest-node
returned an S3 node **204 m away and 201 m off to the side** — abeam the runway, not
on it — so the route dead-ended there, fired "does not reach Runway 20" (identically
with the taxiway list on "None", because the node is picked at dropdown-population
time), and the lineup intercept would have dragged the aircraft across ~200 m of
grass. The replacement is a real entrance: on the pavement, on the runway proper,
with an off-runway neighbour (`HasOffRunwayNeighbour`, the same test
`FindBacktrackEntryNode` uses), in the nearest node's connected component. Only
candidates **at or behind** the lineup point are eligible, nearest first — one
further downfield is an intersection departure, i.e. less runway than the pilot
selected, and must never be substituted silently (measured over the whole DB,
allowing downfield entrances moved 2,209 runway ends, EGLL 09L by 755 m and EHAM 36R
by 1,417 m, with nothing spoken). An entrance behind the `runway_end` pavement edge
still counts (starter extensions: EGLL 09L via AB13 300–355 m back), so there is no
`along >= 0` floor. It runs ONLY when the plain nearest node is already beyond
`RUNWAY_REACH_MAX_CROSS_M` — the same constant the warning uses, so the search and
the check can never disagree — and returns the plain node unchanged when no entrance
qualifies, so a genuinely unreachable lineup point still trips the honest warning
instead of being retargeted somewhere arbitrary. Measured: 80 of 54,032 runway ends
change, all 80 already inside the warning population, all clearing it.

**A route can END SHORT of the runway, and the destination-node probe cannot see it
(PHNL 04L).** `TaxiRouter.FindConstrainedPath`'s `lastTaxiwayTerminal` deliberately
ends a runway route on the LAST CLEARED TAXIWAY when that taxiway does not connect to
the destination — that is what honours a cleared taxiway instead of bypassing it
(EIDW N2, LFPG R1) — and `_destinationNodeId` is never reassigned, so the route stops
hundreds of metres away while the cross-track probe reads a destination node sitting
happily on the runway. That is the real PHNL 04L failure (clearance ended on a
taxiway paralleling 04L; guidance held ~456 m off behind a legitimate-looking "Hold
short of Runway 04L" and the lineup tone panned for four minutes). Moving the probe
onto the destination node in 2026-06-16 to kill the LPPT 02 false positive took this
protection with it. **Do not label the cross-track probe "the PHNL 04L check"** —
measured 2026-08-24, PHNL 04L's lineup point has a taxiway-F node 3.7 m away and
3.2 m off the centerline, so that probe cannot fire there at all.

`LoadRoute` / `TryRecalculateRoute` therefore capture whether the route ever
contained `destinationNodeId` **BEFORE `TruncateToHoldShort`** — truncation
legitimately moves a REACHING route's end back to a hold, so judging the
post-truncation end reads every normal departure as ended-short. An ended-short route
warns only when BOTH independent guards fail:

- `RouteEndIsRunwayHold` — the end is a hold-short node named (reciprocal-tolerant)
  for this runway. Covers set-back CAT II/III holds (EGKK A3 at 162 m) and the sparse
  GA fields where a legitimate hold is a long taxi from the pavement. An UNNAMED hold
  does not qualify; the walk below is what covers airports with no hold names.
- `TaxiGraph.GraphWalkToRunwayPavement` ≤ `RUNWAY_REACH_MAX_WALK_M` — how far the
  aircraft would still have to TAXI to be on the pavement. Never a perpendicular
  distance (it cannot separate a set-back hold from a parallel taxiway with no
  connector) and never the distance to the lineup node (the runway is not a
  continuous graph corridor: PHNL 04L's taxiway E reads 0 m to the pavement but
  1,399 m to the lineup node). Calibrated on 172,802 runway-owned hold nodes —
  p50 54 m, p90 130 m, 99.16 % within 400 m; PHNL 04L's real holds are 34–60 m while
  taxiway H is 655 m and P is 804 m.

**A crossing of the destination's own strip still gets a hold-short.**
The automatic pass once skipped any crossing whose name equalled the destination's,
which was wrong from both ends, because a crossing is named after whichever runway END
is nearer it: a route to 04L crossing the 04L/22R strip reported "22R" and announced a
hold-short of a runway the pilot never chose, while the same crossing nearer the 04L
end reported "04L" and was DROPPED — no hold before crossing the active runway, the
incursion direction FAA AIM 4-3-18 / ICAO Doc 4444 exist to prevent. The pass now
skips ONLY the route's own arrival: an entry of the destination strip that ends on it
(reciprocal-aware, `CenterlineHasDesignator`). Never skip on the strip alone — that
deletes the hold from every genuine entry or crossing of the destination runway. The label is
composed from the designator the PILOT selected, not the geometric one, and keeps its
hold point ("runway 04L at D5") so it stays distinct from the destination's own
"Stop. Hold short of Runway 04L".

That rename is passed to `RouteRunwayCrossings.ComposeCrossingLabel` as its
`preferredDesignator`, NOT as `crossedRwy`, and the distinction is load-bearing.
`TaxiGraph.Build` names every hold node after whichever runway END is nearer it, so on
the destination's own strip the DB label routinely already carries the reciprocal
("runway 22R at D5") — and `ComposeCrossingLabel`'s "already names this pavement" rule
KEEPS such a label. Passing the pilot's designator as `crossedRwy` therefore renamed
nothing on the normal path: the pilot still heard "hold short of runway 22R" while
taxiing to 04L, and the only case the swap reached was the minority one where the hold
node was unnamed. With the preference supplied, the rule swaps just the designator
TOKEN, so the hold point and the label's shape survive (both "runway 22R at D5" and
"D5, Runway 22R" are Build outputs). A user "end of taxiway" label was never
touched, on this strip as everywhere else, until that stop and its check were removed
on 2026-11-29 ([HLD-2], retired).

**The reach test is ONE pure core, used by both call sites
(`Navigation/RunwayReachGate.cs`).** `LoadRoute` and `TryRecalculateRoute` ask the same
question and used to answer it in two different shapes — an if/else-if chain and an
inverted `&&`/`||` expression — which had already drifted apart on the no-route-end
case. `RunwayReachGate.Evaluate` states the guard ORDER once (gate destination →
cross-track → route-reached-destination / no-end / named-hold → graph walk), and the
walk arrives as a `Func` so the bounded Dijkstra is never paid for when a cheaper guard
already decided. `DescribeFailure` owns the wording, including the rule that an
UNREACHABLE runway (`PositiveInfinity` from the walk) speaks no distance at all —
reporting `RUNWAY_REACH_WALK_SEARCH_M` instead told the pilot "about 1500 metres of
taxiing away" for a route with no path, a fabricated number they cannot check.

**A route that ends FAR aside of its runway ends as the end of the route, not as the runway's
hold (2026-11-24, `RunwayReachGate.EndsFarFromRunway`, `_routeEndsFarFromRunway`).** A failing
verdict still loads the route, and its end was spoken like any runway destination's. At WSSS the
new scenery's taxiways stop 1,500 m from runway 02R/20L: after the load warning the pilot heard
"Runway 20L ahead", "Hold short Runway 20L in 35 metres", "Stop. Hold short of Runway 20L. Press
continue when cleared." and, after Continue, "Entering Runway 20L, heading 203. Turn right."
with the lineup tone, 1.4 km from the runway. When the aside verdict's distance is over
`FarFromRunwayCrossMeters` (400 m) the destination-ahead callout is "End of route ahead.", the
countdown reads "End of route in N", and `HandleArrival` stops the tone, says
`DescribeRouteEnd` ("Stop. End of this route. It does not reach Runway 20L. The airport data has
no taxiway to it from here.") and
goes to `Arrived`: no `HoldShort`, so Continue has nothing to enter, and the status readout
there is `RouteEndStatus`, never "Arrived at Runway 20L" (heard in the first live check). While
still taxiing such a route the status readout's distance runs "to the end of the route", not "to
Runway 20L" (`StatusDistanceTarget`). `TryGetRunwayLineupReference` answers false there: `Arrived`
otherwise means "lined up", and takeoff assist would have been handed the centreline of a runway
the aircraft is 1,500 m from; it looks under the aircraft instead. `LoadRoute` writes the flag
before `AdoptRoute` with no return between the two, so it never describes a route that was not
adopted. Up to 400 m aside nothing
changes: the runway may be one unmapped connector away (the PHNL shape), where the stop before
it, Continue and the lineup tone are worth keeping.

A stops-short verdict is judged the same way on where the route itself ends (2026-11-27 review).
Its destination node is on the runway, so the aside distance reads near, and the walk it carries
is a taxi distance (infinite with no path), not how far away the runway is. `EndsFarFromRunway`
takes the route's last node's distance aside of the same centreline (`RouteEndCrossTrackMeters`,
the pre-truncation end the walk probe starts from): over 400 m the route ends as the end of the
route, under it the hold stays. The two verdicts differ in what is said there
(`RouteEndStatus`, `_routeEndVerdict`). Far ASIDE, no taxiway node lies within 400 m of the
runway's start, so the first wording ("Reprogram the taxi route, including the taxiway that
connects to the runway") asked for a taxiway the data does not have; it now says the data has
none. A route that stops short had a way on in the data, and keeps the advice to reprogram.

Two things the hold-and-lineup path owned are given back to such a route. The past-node arrival
backstop skips runway routes because LiningUp owns that approach; this route never lines up and
the off-route recalculation is off on a final segment, so rolled through wide of the 12 m circle
it never said "Stop. End of this route" and stayed in `Taxiing`. The backstop now runs for it
(level with the end node, within `ENDPOINT_ARRIVAL_BACKSTOP_CROSS_M`). And
`CheckUpcomingAnnouncements` withholds the turn callout for a runway route's last hop, which the
lineup tone steers; here nothing else would call that turn, so it is spoken.

**`TryRecalculateRoute` writes `_routeReachesRunway` AFTER the no-op guard, never
before.** The verdict describes the RECALCULATED route, so computing it above the
`oldRemainingVia.SequenceEqual(viaNames)` early return let a recalc that was then
DISCARDED overwrite the flag for the route still loaded — arming the spoken
during-lineup bailout on a good departure, or disarming it on one that genuinely ends
short. This was harmless before the ended-short test was added, because the expression
then read only `_destinationNodeId` and was route-independent; it is not any more.

**The walk measures against the runway shape (`RunwayShape`), not the raw start rows.** `RunwayCenterlines` are paired from the navdata `start` table, and `SnapStartToRunwayCenterline` repairs those rows only LATERALLY — at a displaced threshold the row sits hundreds of metres inside the pavement (LPPT 20: 626 m), and `HalfWidthMeters` is a fixed 75 ft default. Measured over the shipped fs2024 DB, 7,123 of 95,989 runway ends (7.42 %) have a start row more than 50 m inboard and 344 exceed 400 m, while 5,127 of 48,040 runways are wider than 150 ft — so a start-row "is this node ON the runway?" test rejects real pavement and reports an aircraft standing on the runway as having no path to it. `RunwayShape` uses the runway table's pavement when it is a sound line for the centerline and the start rows otherwise, and every on-the-runway consumer reads it (see "Runway crossings and entries"). The entrance picker and the walk are the two halves of ONE reach test — they must agree about where the runway is.

**Tone slew limiter (`SlewLimitToneError`).** The Taxiing tone's heading error is
slew-rate-limited to `TAXI_TONE_MAX_SLEW_DEG_PER_SEC`. Two events move the tone's
target discontinuously and used to slam the pan hard left↔right: a multi-segment
index skip when a large aircraft (A380 ~50 m+ turn radius) swings wide through a
sharp corner (`AdvanceToNearestSegment` jumps the index), and an in-place route
recalc (resets the heading smoother). The limiter stretches such a jump into a
smooth ~1–1.5 s sweep; genuine turns (≈ yaw rate) pass untouched. Wrap-safe
(shortest-path step). Baseline persists across recalcs (so a recalc snap is
softened) and resets only on `StopGuidance` (so a fresh session snaps on frame
one). Applied **after** the rate-lead projection, so it also bounds lead-driven
swings. Taxiing only — lineup/docking keep their own precision profiles.

**Initial big-turn cue (route-start turn cue).** At guidance start the aircraft often
points well away from the route's first segment (post-pushback the tug leaves it
facing one way, the route leaves the gate another). A tone alone starts at full pan
and can't convey "turn around, which way." Above `RouteStartTurnCue.SharpTurnDeg`
(100°) a cue speaks *"Sharp turn left onto taxiway A."*; above `TurnaroundDeg` (135°)
*"Taxiway A is behind you. Turn left to come around."* Direction sign matches the
tone. Reset on `LoadRoute` / `StopGuidance` (not on recalc). Skipped when a reach
warning is present — that warning is the priority, the pilot will reprogram, and the
cue would only be extra words in front of it.

- **The wording has ONE owner, `Navigation/RouteStartTurnCue`, and the cue is composed
  ONCE by `LoadRoute` — never on the first taxiing frame.** Live KATL 2026-08-27: it
  fired there as an interrupting `AnnounceImmediate` ~50 ms after the SayIntentions
  import summary and cut it off mid-word, taking the destination, the applied taxiways
  and "hold short of runway 08L" with it. That is the fifth time two announcements at
  Calculate have stomped each other in this codebase, and the established remedy is one
  utterance.
- **Two delivery paths, never both.** `TaxiAssistForm` folds it into its single
  standstill utterance and calls `ConsumeInitialTurnCue()`; whatever is left unconsumed
  is spoken by the per-frame one-shot, so routes the form did not start keep the cue —
  or, on a route that STARTS HELD, where no taxiing frame runs before Continue, inside
  `ContinuePastHoldShort`'s resume sentence (*"Continuing. Sharp turn left onto taxiway
  K."*).
  The form consumes it UNCONDITIONALLY and speaks it only when there is no reach
  warning, so the suppression above survives the move.
  ⚠️ **The form does not fold it on EVERY path**, and the invariant must not be read as
  though it did: the **Progressive Taxi** branch of `OnCalculateClicked` calls
  `StartGuidance` and RETURNS well before the standstill block, so there the cue is still
  delivered by the per-frame one-shot — as are landing-exit handoffs and any
  `announceSummary:false` caller. That is unchanged from before the fold and is NOT a
  defect to fix: a progressive leg builds no route summary, no reach warning and no
  destination confirmation, so there is no second utterance for the cue to stomp.
- **The angle must be `ComputeSteeringHeadingError`'s value**, read against the route
  and segment cursor `LoadRoute` has just assigned, with BOTH sides TRUE north — the
  same look-ahead walk target the tone will read on its first frame. Never
  `route.Segments[0].BearingDegrees`: that is a different number (35° apart on the live
  KATL route), and a spoken left/right that contradicts the pan leaves a blind pilot
  with nothing to break the tie.
- ⚠️ **It names the ROUTE's first named leg, and that is a robustness fix, not the
  cause of the live defect.** Commit `fec4b05a`'s message and the first version of
  `RouteStartTurnCue`'s doc both blamed the bare *"Make a U-turn to the left"* on
  `_lastAnnouncedTaxiway` being blanked by `LoadRoute`. That does not survive reading
  the code: `StartGuidance` re-sets that field from an identical first-named-segment
  walk and runs synchronously before the first taxiing frame on both form paths, so on
  the Calculate path the old cue would have named the taxiway too. Naming from the
  route helps the paths that call `LoadRoute` WITHOUT `StartGuidance` — the three
  `Rollout` re-routes and `LandingExitPlanner` — where the field genuinely is still
  empty. The commit message cannot be rewritten; this is the correction.

## Tuning & Constants Reference

Constants live at the top of `TaxiGuidanceManager.cs` and `TaxiSteeringTone.cs`. Change carefully and re-test in sim.

### TaxiGuidanceManager

| Constant | Value | Purpose |
|---|---|---|
| `WAYPOINT_CAPTURE_RADIUS_M` | 25.0 | Advance to next segment when within this radius (skipped on last segment) |
| `APPROACH_ANNOUNCE_DISTANCE_M` | 100.0 | "In 300 feet, turn…" trigger |
| `TURN_IMMINENT_DISTANCE_M` | 30.0 | Removed as dead code 2026-06-05: "turn now" is `TURN_IMMINENT_SEC_LEAD` × ground speed, clamped to the floor and ceiling below |
| `TURN_IMMINENT_MIN_M` / `MAX_M` | 20.0 / 75.0 | Floor / ceiling for speed-scaled turn trigger |
| `TURN_IMMINENT_SEC_LEAD` | 4.0 | Target lead time at current ground speed |
| `CROSSING_ANNOUNCE_DISTANCE_M` | 50.0 | "Crossing taxiway X" trigger |
| `ARRIVAL_RADIUS_M` | 12.0 | Runway arrival radius |
| `GATE_ARRIVAL_RADIUS_FEET` | 20.0 | Gate arrival radius |
| `RECALCULATION_COOLDOWN_SEC` | 15.0 | Minimum gap between auto-reroutes |
| `GUIDANCE_LOOK_AHEAD_SEC` | 6.0 | Speed-scaled look-ahead horizon for the heading target (continuous walk via `GuidanceGeometry.WalkTarget`) |
| `GUIDANCE_LOOK_AHEAD_MIN_M` | 50.0 | Look-ahead floor — keeps short segments from wobbling the tone at low speed |
| `GUIDANCE_LOOK_AHEAD_MAX_M` | 120.0 | Look-ahead ceiling — caps the projected heading target at high taxi speed |
| `HEADING_ERROR_FILTER_ALPHA` | 0.25 | Low-pass filter on heading error fed to the tone |
| `CROSSING_DEDUP_WINDOW_SEC` | 45.0 | Per-taxiway-name crossing announcement dedup |
| `MAX_TAXI_SPEED_STRAIGHT_KTS` | 30.0 | Speed-warning threshold on straight segments |
| `MAX_TAXI_SPEED_TURN_KTS` | 10.0 | Speed-warning threshold in / approaching turns (this table said 12.0; the code has had 10.0 since the first commit) |
| `LINEUP_HEADING_TOLERANCE_DEG` | 5.0 | Gate-lineup hysteresis center — docking-aware band: enter 4° / exit 7° normally, tightened to enter 1° / exit 2° only while docking is engaged |
| Runway-lineup heading hysteresis (literals in `UpdateLineup`) | enter 1° / exit 2° | "Lined up" announcement only fires when heading is within 1° of runway heading, and since 2026-11-29 only with the nose turning under 3°/s (`GuidanceGeometry.LineupNoseSettled`); tone re-resumes if drifted past 2°. Was 2°/5° but was leaving pilots 3° off with no cue |
| Runway-lineup centerline hysteresis (literals in `UpdateLineup`) | enter 10 ft / exit 20 ft | Same as above but for cross-track. Tightened from 15/30 |
| Runway-lineup tone thresholds (literals at the `UpdateHeadingErrorWithThresholds` call) | silent 0.5° / activation 1° / max-pan 15° | Bypasses width scaling. Tone keeps panning until heading is centered within ½°; resumes if drifted past 1° |
| `LINEUP_CENTERLINE_TOLERANCE_FEET` | 25.0 | Legacy constant kept for reference; runway lineup uses the literal hysteresis above |
| `LINEUP_NOISE_DEADBAND_FEET` | 8.0 | Below this cross-track, intercept = 0 — only purpose is to keep GPS sign-flips near the line from chattering, NOT a "small errors don't matter" deadband |
| `LINEUP_INTERCEPT_SAT_FEET` | 100.0 | Cross-track at which the intercept-angle saturates at MAX_INTERCEPT_DEG |
| `MAX_INTERCEPT_DEG` (literal in `UpdateLineup`) | 30.0 | Max intercept angle for sqrt-curve runway-lineup steering |
| `LINEUP_PULSE_MAX_GS_KTS` | 3.0 | Pulse the lineup tone only when ground speed ≤ this (essentially stopped) |
| `LINEUP_PULSE_MIN_HDG_ERR_DEG` | 5.0 | Pulse only when heading error ≥ this (don't pester pilots who are 4° off and still actively turning) |
| `INCURSION_WARN_DISTANCE_M` | 40.0 | Off-route hold-short proximity warning |
| `PavementTolerance.WidthCapFeet` | 300.0 | Upper cap on segment width used for off-route tolerance (rejects bad DB width rows) |
| `POST_TURN_OFFROUTE_GRACE_SEC` | 4.0 | Off-route detection suppressed for this many seconds after every segment advance |
| `RUNWAY_REACH_MAX_CROSS_M` | 120.0 | Unreachable-runway warning, half one: perpendicular distance from the route's DESTINATION NODE to the runway centerline beyond which the route clearly does not reach the runway. Sits above any legitimate runway-ENTRANCE offset (an entrance is on the pavement). Do NOT justify it by hold-short offsets — measured in this DB, LPPT 02's own full-length ILS hold is 151 m off, its IHSND holds reach 183 m and EGKK A3 is 162 m, so a hold-based measure at this threshold false-fires immediately. `TaxiGraph.FindRunwayLineupEntryNode` takes the same number, so the entrance search and this check agree on what "reaches the runway" means |
| `RUNWAY_REACH_MAX_WALK_M` | 400.0 | Unreachable-runway warning, half two ("the route ENDED SHORT"): how far the aircraft would still have to TAXI from the route's end to be on the pavement (`TaxiGraph.GraphWalkToRunwayPavement`). Calibrated on 172,802 runway-owned hold nodes — p50 54 m, p90 130 m, 99.16 % within 400 m. The remaining 1.85 % are almost all tiny GA strips and are caught by the independent hold-NAME signal (`RouteEndIsRunwayHold`); the warning needs BOTH guards to fail |
| `RUNWAY_REACH_WALK_SEARCH_M` | 1500.0 | Search bound for that walk — comfortably past the threshold so the answer is never a truncation artefact, small enough that an end disconnected from the runway cannot walk the whole airport. Route-load only, never per frame |
| `LINEUP_UNREACHABLE_CROSS_FEET` | 400.0 | During lineup, cross-track beyond this (~122 m) for `LINEUP_UNREACHABLE_SEC` with no convergence ⇒ the route never reached the runway → one-shot spoken bailout |
| `LINEUP_UNREACHABLE_SEC` | 12.0 | Sustain time for the lineup unreachable-runway bailout |
| `TAXI_TONE_MAX_SLEW_DEG_PER_SEC` | 60.0 | Slew-rate cap on the Taxiing tone's heading error. A genuine turn changes the error gradually (≈ yaw rate, well under the cap) and passes through; a one-frame target discontinuity (segment-index skip on a sharp corner, or a route recalc) is stretched into a smooth ~1–1.5 s sweep instead of a hard L↔R pan slam. Applied after the rate-lead projection, Taxiing only |
| `RouteStartTurnCue.SharpTurnDeg` / `.TurnaroundDeg` | 100.0 / 135.0 | At guidance start, if the heading error to the route's first target exceeds these, compose a one-shot turn-direction cue (matches the tone) so the pilot knows which way to come around — the normal post-pushback case. Skipped when a reach warning is present. **Not in this file:** the local `INITIAL_TURN_CUE_DEG`/`INITIAL_TURN_UTURN_DEG` consts were DELETED, not left in place, so nobody tunes a number here and wonders why nothing changes — the cue has one owner, `Navigation/RouteStartTurnCue` |
| `START_WARNING_CHATTER_GRACE_SEC` | 12.5 | After a route-reach OR unmapped-start warning, hold the taxiway-crossing (handled and skipped while open, as before), "… ahead.", and curve callouts this long so they don't stomp the (longer, safety-critical) warning at guidance start, but only for as long as doing so is safe (`StartWarningChatterGate`): a callout that would otherwise be lost for good speaks immediately instead, interrupting the warning; one that can still be delivered speaks normally once the window closes. The taxiway-change callout is also held this long, but through a separate, simpler gate (`TaxiwayChangeGate`) rather than `StartWarningChatterGate`: it has no early-clearing latch to lose, so it always defers while the window is open and, once it closes, either speaks the deferred name or drops it silently if the route has since moved on to a different taxiway. Sized from the measured System.Speech Rate-0 length of the longest start utterance protected (a destination-not-connected warning + the route-start turn cue, 10.41 s) plus about a fifth; does not cover a longer SayIntentions import summary spoken ahead of the warning. Hold-shorts, runway-crossing callouts, and the lineup bailout are NOT gated |

### TaxiSteeringTone

| Constant | Value | Purpose |
|---|---|---|
| `SILENT_THRESHOLD_DEG` | 3.0 | Below this while sounding → go silent |
| `ACTIVATION_THRESHOLD_DEG` | 6.0 | Must exceed this to start sounding |
| `MAX_PAN_THRESHOLD_DEG` | 30.0 | Full pan beyond this error |
| `MIN_SUSTAIN_MS` | 400.0 | Minimum audible sustain once started |
| `TONE_FREQUENCY` | 440.0 Hz | Fixed A4 |
| `BASELINE_WIDTH_FEET` | 60.0 | Width at which the hysteresis scale factor is 1.0 |
| `MIN_SCALE` / `MAX_SCALE` | 0.65 / 1.40 | Clamp for `sqrt(width / 60)` hysteresis scaling |
| `PULSE_HZ` | 3.0 | Cycles/second when `SetPulse(true)` is active. Phase computed from `DateTime.UtcNow.Ticks` so the cadence is exact regardless of caller jitter; volume alternates between configured and 0 |

### LandingExitPlanner

| Constant | Value | Purpose |
|---|---|---|
| `LANDING_MIN_GS_KNOTS` | 40.0 | Minimum ground speed at airborne→on-ground transition for it to count as a real touchdown (rejects teleports / taxi starts) |

### TaxiGraph.GetLandingExits

| Constant | Value | Purpose |
|---|---|---|
| `MIN_DIST_FT` | 500.0 | Earliest usable exit after the landing threshold |
| `TOUCHDOWN_AIM_FT` | 1000.0 | Reference point for "distance from touchdown" column |
| Lateral tolerance | half-width + 15 m | Node must be within this perpendicular distance of runway axis to count as touching the runway (fallback 75 ft half-width if runway width is missing) |
| `MIN_FALLBACK_EXIT_ANGLE_DEG` | 20.0 | Geometric implicit-exit fallback: a Normal node qualifies as an exit only if it has at least one named-taxiway edge whose bearing is ≥ 20° off the runway axis. Excludes parallel taxiways while picking up real intersections. Used only when the runway has zero HS/IHS nodes. |
| High-speed angle | ≤ 50° | RET-geometry exit angle — the branch's sharpest turn to clear the runway (see "Exits measured by branch") |
| Normal angle | ≤ 110° | Perpendicular exit (a measured branch is capped at 90°) |
| End-of-runway ratio | ≥ 0.85 | Nodes in last 15% of runway length classify as `End` |
| `ExitBranch.CenterlineBandMetres` | 5.0 m | Nodes within this of the centreline are ON it; the junction search walks back along this band, and a sibling swap lands on the last node inside it |
| `ExitBranch.BandWalkMaxMetres` | 150.0 m | Most band a lead-in line is followed back toward the threshold to find the junction (a simple line only) |
| `ExitBranch.OutwardMaxMetres` | 600.0 m | How far the outward search follows the branch to find its clear node; nothing clear within it = unmeasured |
| `ExitBranch.SiblingSearchMaxMetres` / `SiblingJunctionMaxMetres` | 150.0 m / 300.0 m | How far past the clear node the sibling search floods; how far along the runway a sibling's junction may be from the backward arm's |
| `RolloutExitGate.TurnaroundAboveDeg` | 110.0 | A branch leaving the runway pavement turning more than this is a turnaround (the Normal/End line, `NORMAL_MAX_DEG`) |
| `RolloutExitGate.TurnaroundExitAngleDeg` | 130.0 | The angle recorded for a turnaround ("End"), which every "> 90°" filter skips |

### TaxiGuidanceManager — Landing Rollout

Several of these now initialise from `public const double` fields on
`Navigation/RolloutExitGate.cs` (noted below) rather than being private literals here —
that file also holds the pure decision functions (`SelectToneMode`, `IsExitTurnBegun`,
`IsTurnTowardExit`, `MatchEarlyVacateExit`, `IsHandoffRouteReachable`) the rollout loop
calls. See the "Rollout exit-turn gate, drift-correction tone & early-vacate handoff"
subsection above for the behavioral story; this table is just the numbers.

| Constant | Value | Purpose |
|---|---|---|
| `ROLLOUT_TAXI_GS_KTS` | 30.0 | Below this GS the aircraft is at taxi speed for handoff purposes. Conjunctive with `nearExit` — speed alone does not trigger handoff |
| `ROLLOUT_TURN_BEGAN_HDG_DEG` (→ `RolloutExitGate.TurnBegunHeadingDeg`) | 15.0 | Heading deviation from runway centerline that signals the pilot has begun the turn off. Feeds `RolloutExitGate.IsExitTurnBegun`, which ALSO now requires the deviation to be on the exit's own side (`IsTurnTowardExit`) and to begin within the exit's own turn window (`TurnWindowFeetFor`) or past it — a bare 15° deviation anywhere on the runway no longer counts |
| `RolloutExitGate.TurnWindowFeet` | 1000.0 | The CEILING on each exit's own turn window (`TurnWindowFeetFor`), the window when no exit is targeted, and the straight-line bound in `IsVacateAwayFromPlannedExit`. Until 2026-09 it was the turn window for every exit. Derived (558 ft worst-case exit-node displacement on a 200 ft runway at a 15° exit, plus the app's own 300 ft tone-arm + 150 ft "turn now" lead), not fitted — never replace the per-exit window with `ROLLOUT_NEAR_EXIT_FT` |
| `RolloutExitGate.TurnWindowFeetFor(...)` | formula | half-width / tan 15° + the exit node's lateral offset / tan(exit angle), capped at `TurnWindowFeet`. How close to the exit (or past it) `IsExitTurnBegun` may fire and `SelectToneMode`'s turn-window Silent applies. KMEM M7: 324 ft |
| `RolloutExitGate.TooFastMarginKts` | 10.0 | Added to the exit's turn-off speed (`ExitTurnOffSpeedKts`: 50 kt below 45°, 20 kt otherwise) for `MaxTurnSpeedKts` — 60 / 30 kt. Faster than that, "turn now" is never said. A judgement value |
| `RolloutExitGate.SlowDownAboveKts(...)` | `MaxTurnSpeedKts`; End exits 30 | The one "Slow down." line: the 500 ft callout, the touchdown correction, the crossing decline and the retarget sentence |
| `RolloutExitGate.StraightenMinDeviationDeg` | 5.0 | A retarget sentence says "Straighten." only for at least this much heading off the runway that the new exit would not accept as its own turn |
| `RetargetCallout.LeadSecondsFor(...)` | 8–13.5 s | Each retarget sentence's own retirement lead: its worst spoken length up to 3,550 ft at System.Speech Rate 0 plus a fifth (too fast 13.5/11.5/9.5, missed 13/11.5/9.5, earlier 9.5/8). Re-measure when the wording changes |
| `RolloutExitGate.TurnNowFeet` | 150 ft | The "turn now" cue's distance and the floor on every exit's turn window |
| `TaxiGraph.ParallelTaxiwayMaxDeg` | 5.0° | The rescue scan refuses a node beyond the pavement whose every edge runs within this of the axis — a node on a parallel taxiway (parallels offered as exits ran within 3.1°); `ExitBranch.LeadsOntoRunway`'s inward steps must turn more than this toward the runway |
| `TaxiGraph.MinFallbackExitAngleDeg` | 20.0° | The class constant behind both producers' `MIN_FALLBACK_EXIT_ANGLE_DEG`; `ExitBranch.RunsAlongRunway` calls an edge within it part of a line along the runway |
| `ExitBranch.ReachWalkMaxMetres` | 150 m | How far `LeadsOntoRunway` walks inward; the longest walk that gets onto a runway in fs2024, over all 190,958 corridor nodes beyond a runway edge, is 85 m (LEGI 09/27) |
| `ExitBranch.PavementSeamMetres` | 2 m | A strip this narrow between a taxiway's pavement and the runway's still counts as touching. A judgement value: the refused parallels leave 5.7 m (NC12 26) and 7.8 m (SC41 33) of grass |
| `OffPavementAlert.OnsetSeconds` / `RepeatSeconds` / `RearmOnPavementSeconds` / `MinGroundSpeedKts` | 1 s / 6 s / 2 s / 5 kt | "Off pavement." after 1 s off while ≥ 5 kt, every 6 s while still off, re-armed after 2 s back on. Judgement values |
| `RolloutExitGate.ExitSideMinBearingDeg` | 3.0 | Below this relative bearing an exit has no meaningful side and `IsTurnTowardExit`'s direction test is skipped (matches the existing `ExitAngleDegrees >= 3.0` gate in `alignedWithExit`) |
| `ROLLOUT_TURN_MAX_GS_KTS` (→ `RolloutExitGate.TurnMaxGroundSpeedKts`) | 90.0 | Above this GS a heading deviation is touchdown yaw / crosswind crab, not a deliberate exit turn — used by both `IsExitTurnBegun` and the post-handoff overshoot monitor's `turnBegunPH` |
| `ROLLOUT_NEAR_EXIT_FT` | 500.0 | Proximity to the chosen exit at which the speed-based handoff is allowed to fire. Matches the existing "500 ft slow down" callout — by the time the pilot hears that, they're committed to the turn |
| `ROLLOUT_OVERSHOOT_FT` | 100.0 | Along-runway distance past the chosen exit at which an overshoot is declared, triggering retarget to the next downfield exit (or graceful end if none remain) |
| `ROLLOUT_NO_EXIT_STOPPED_GS_KTS` (→ `RolloutExitGate.NoExitStoppedGroundSpeedKts`) | 3.0 | Ground speed below which the runway-end countdown treats the aircraft as stopped (`RunwayEndCountdownGate`): within `RolloutExitGate.NearRunwayEndFeet` that starts backtracking, anywhere else it gives one "Stopped on runway" notice. It also decides when the landing rollout stops silencing ground-traffic callouts (`Services/GroundTrafficSuppression`). Lower than `ROLLOUT_TAXI_GS_KTS` (30) because the countdown has no more useful callouts to make once the pilot is at a crawl |
| `RolloutExitGate.NearRunwayEndFeet` | 500.0 | How close to the far end counts as "at the end" for `RunwayEndCountdownGate` — a STOP inside it means the pavement has run out. A guidance constant of its own, deliberately not the 500 ft / 150 m runway-end SPOKEN milestone it coincides with in feet mode: that table is built from the pilot's distance-unit setting, so reading it moved this decision by ~8 ft when they switched to metres |
| `RolloutExitGate.TaxiGroundSpeedKts` | 30.0 | The speed a rollout brakes TOWARD, not through. `RolloutCalloutSupersession.ReachFeet` uses it so the reach of a one-shot sentence allows for braking at high speed without assuming heavy braking at taxi speed. `ROLLOUT_TAXI_GS_KTS` aliases it. Since 2026-09 it is also an End exit's "Slow down." line (`SlowDownAboveKts`) and the speed at or above which ground-traffic callouts stay silent on a landing-exit route (`GroundTrafficSuppression`) |
| `ROLLOUT_TONE_ACTIVE_BELOW_GS_KTS` (→ `RolloutExitGate.ToneActiveBelowGroundSpeedKts`) | 50.0 | Above this GS the rollout steering tone is `Silent` (`RolloutExitGate.SelectToneMode`) — crab/crosswind pan would be meaningless at runway speed for this heading cue. While the landing assist's centerline cue is engaged, that band is `Centerline` instead, and the cue's cross-track law covers it ([ROL-32]) |
| `ROLLOUT_EXIT_TONE_ARM_FT` (→ `RolloutExitGate.ExitToneArmFeet`) | 300.0 | Distance to the chosen exit at which `SelectToneMode` switches from `DriftCorrection` to `ExitBearing` |
| `ROLLOUT_EXIT_TONE_SILENT_DEG` / `_ACTIVATION_DEG` / `_MAX_PAN_DEG` | 1.5 / 2.5 / 15.0 | `ExitBearing`-mode tone thresholds — desired heading is the bearing to the exit's node (or `ExitBearingTrue` once the "turn now" callout has fired for a Normal exit, when `IsPlausibleExitBearing` accepts it) |
| `ROLLOUT_DRIFT_TONE_SILENT_DEG` / `_ACTIVATION_DEG` / `_MAX_PAN_DEG` (→ `RolloutExitGate.DriftToneSilentDeg` / `DriftToneActivationDeg` / `DriftToneMaxPanDeg`) | 2.0 / 3.0 / 15.0 | `DriftCorrection`-mode tone thresholds — desired heading is the runway heading itself. Fills the previously-silent middle of the rollout (beyond the 300 ft exit-tone arm, below the 50 kt tone-active ceiling) with a steer-back-to-runway-heading cue — heading only, no cross-track term |
| `RolloutExitGate.EarlyVacateForwardSlackFeet` | 600.0 | How far AHEAD of the aircraft an exit node may read and still count as the one the pilot already reached, in `MatchEarlyVacateExit` |
| `RolloutExitGate.EarlyVacateMaxPassedFeet` | 1400.0 | How far BEHIND the aircraft an exit may be and still be matched as the one vacated at. Mirrors `EXIT_COVERAGE_GAP_FT` in `TaxiGraph.GetLandingExits` — keep the two in step |
| `RolloutExitGate.HandoffReachMarginM` | 15.0 | Buffer added to a taxiway's half-width before `IsHandoffRouteReachable` refuses a handoff route. Reuses the same 15 m `TaxiGraph.GetLandingExits` adds to a runway half-width for its lateral tolerance |
| `RolloutExitGate.HandoffReachDefaultHalfWidthM` | 25.0 | Half-width assumed when the handoff's first segment carries no `PathWidth`. Deliberately generous — this guard ENDS guidance, so missing navdata width must never cause a false refusal |

## Pavement lead-in onto the first cleared taxiway

When a pilot enters a clearance like "taxi to runway 23 via A, H" while parked at gate GB/GC at CYYZ, the nearest graph node *on* taxiway A can be 200–300 m away across open apron. Without a lead-in the old code pre-snapped the route start to that distant A node, and `FindConstrainedPath`'s Step-1 A* would draw a straight beeline from the aircraft across the apron — cutting through grass, crossing taxiway AJ at an angle, and demanding a 180° pivot before the pilot had even moved.

The fix is a **pavement-following lead-in** that only activates when the gap is large (> `TaxiLeadIn.TriggerMeters` = 75 m). In that case `LoadRoute` sets the constrained route's start node to the aircraft's nearest *in-component* graph node — whatever apron taxilane or connector it is sitting on — and lets `FindConstrainedPath`'s Step-1 A\* plan a proper ground-path from there onto the first cleared taxiway. The router walks the apron network (e.g. ramp taxilane 4 → AJ) and arrives at taxiway A in the correct direction, with hold-shorts and crossings intact.

The lead-in is **accepted** only when two conditions hold:

1. The router honoured the full clearance (`ConstrainedFallbackReason == null`) — a fallback to shortest path means the lead-in segment is suspect.
2. The lead-in distance is within `gap × 2.5 + 300 m` (`TaxiLeadIn.IsAcceptable`) — this dead-end guard rejects a route that had to backtrack through a graph dead-end, which would inflate the lead-in far beyond the straight-line gap.

The lead-in distance runs to where the route meets the first cleared taxiway: its first segment of that name, or its first node on it when the router joined the taxiway exactly at its junction with the next one and no segment carries the name [RTE-38].

If either condition fails, `LoadRoute` falls back to the pre-snap behaviour (start on the taxiway) and prepends *"Could not compute a path onto taxiway A along the apron; route starts on A."* to the spoken summary. The pilot knows the route may not begin on pavement.

On success the summary names the lead-in explicitly — *"Route to Runway 23 via A, H. First taxi via 4 and AJ to reach A. …"* — using `TaxiLeadIn.Clause`, so a screen reader announces it before the constrained sequence.

**Unchanged cases:**

- Gap ≤ 75 m: the pre-snap (`FindNearestNodeOnTaxiway`) runs exactly as before — the lead-in path is never computed.
- Unconstrained routes (no user taxiway sequence): `FindNearestNodeInDirection` is still used; lead-in logic is bypassed entirely.
- `TryRecalculateRoute`: always uses the heading-aware `FindNearestNodeInDirection`; the lead-in is a `LoadRoute`-only feature.

**Parked on a stand (2026-12-26).** `FindNearestNodeInDirection` answers with the aircraft's own stand when it is parked on it (`TaxiGraph.StandParkedOn`): the stand's node within 5 m, or up to 30 m behind the tail with the stand's lead-in behind it too, while it is the nearest node of all (at a small stand, 25 m past the point, the next one's may be nearer: then the search is as before). The search ahead skips a node under the aircraft, and ahead of a parked aircraft are the terminal and the stands next door: at OTHH C8 a route began on C6's lead-in, and one to C6 could not be built. Census over 56 airports (fs2024, nose-in, 8 m past the point): 7,673 of 11,911 stands began at another stand, now 40. Three do not count: a stand more than 5 m off being passed (its lead-in lies across the nose), a stand with a way out ahead as well as another (467 of 7,629: it is left forwards, and from its own node the shorter way could be the one behind the tail), and a bridge-only stand ([RTE-3]). Such a route's first segment is the lead-in the aircraft is parked on, so while it is on that segment nose in, the route-joined latch does not set (`IsStillToBePushedBack`): else off-route detection would run from the first metre of the pushback ([RTE-7]). The segment is left 25 m before its end node, whatever the heading (at once, with a shorter lead-in); from there the latch sets as for any other route. Asked for the stand it is on, `LoadRoute` answers "You are already at C 8." (`TaxiGraph.IsAtThisStand`: within 15 m of the stand's point, or parked past it); from further back on the lead-in, where the stand is the node ahead too, the route starts where the lead-in begins on the aircraft's side (`TaxiGraph.StandLeadInStart`; at EDDM 155, 60 m before the stand, it was refused on 2026-12-27: "Could not calculate a route to the destination.", and no docking followed). So does a route to a deice pad just ahead, whose node is a point of its taxiway (`toPad`; LSZH F1 from 40 m, 2026-12-28); a pad is known by a destination heading without a runway, which a place and a landing exit do not have. The summary's distance leaves out what of the first segment is already behind the aircraft and what of the last lies beyond the stand's or pad's own point (`TaxiGuidanceManager.MetresLeft`; at EFHK pad 601 "170 metres" was said 40 m before the pad, 2026-12-28). A runway no taxiway reaches ends at the network's nearest node, and that can be the stand itself (BGBW, CYPH, CYVP): the start is then searched ahead as before (`ownStandCounts: false`), and the pilot is never told the aircraft is already at the runway.

**Verification:** verified in-sim — the CYYZ GB/GC stand → runway 23 via A, H departure (2026-06-17). The route now starts at the apron node nearest the aircraft, and the lead-in follows the AJ taxiway onto A — the steering-tone target tracks the AJ centreline within ~3 m — instead of the earlier ~64 m straight beeline across the grass north of AJ; the route summary names the lead-in. The pure helper math (`TaxiLeadIn.Extract` / `IsAcceptable` / `Clause`) is small and self-contained in `Navigation/TaxiLeadIn.cs`.

### Route start on a runway [RTE-37]

The lead-in above assumes the aircraft stands on or near the taxi network. On a runway it may not: runway pavement is not a routable corridor, and the nearest graph node can be a parallel taxiway across the infield. `RouteRunwayStart.Candidates` runs first for a plain taxi route and offers nodes on the runway's own pavement: the first cleared taxiway's node ahead, then the nodes ahead by distance, then those behind. Route loading takes the first whose route does not come back onto the runway, an exit ahead before one behind and, among those one way, one whose route follows the clearance before one the router had to fall back on. The tone aims straight at it until the aircraft arrives, so the roll stays on the pavement. The opening "Join taxiway X in N" counts that roll. A census of the fs2024 database found on-pavement taxi nodes on 939 of 947 hard runways at the 400 largest airports. Where the runway has none, the older start stands. A closed runway (both ends closed in the runway table; fs2020 only) is not a runway the aircraft rolls along: a taxiway drawn along it keeps the older start. Exits on opposite banks at about the same distance are both offered. A first cleared taxiway within 75 m keeps the usual pre-snap only when it is on the runway or at its edge; a parallel across the grass strip does not. A first-row Turn pick keeps the runway start, and a recalculation while still on the runway starts on the runway's own nodes the same way, so a pilot who rolls past the start exit is sent to the next one along the runway, not across the infield.

### Straight on, not round [RTE-49]

The router picks the junction of the first two cleared taxiways by the way there and on to the destination. It knows neither which way the aircraft points nor where the clearance goes after that. At OTHH (2026-12-24) an aircraft stopped on L9, heading 349°, was cleared "L9, K, L11, J, L10, K, G, W1" to a gate in the south: L9 meets K 177 m ahead and 140 m behind, the one behind is nearer the gate, and the route opened with *"Taxiway L9 is behind you. Turn right to come around."* although L11 is to the north. `TaxiRouter.FindConstrainedPath` now asks `RouteStraightOn.Find` whenever the cleared route's first leg points more than 120° off the nose: the same clearance is built from each junction reached by going on ahead, and the shortest that follows it is taken. The gates, and what they were measured on, are in the rule. The pilot hears nothing new; the route simply starts ahead.

### A first cleared taxiway the aircraft did not take [RTE-39]

A clearance given for one runway exit is often loaded after vacating at another, earlier or later (VTBS 02R: cleared E7, E8, D6, vacated one exit early at E10). The router then meets the first cleared taxiway only at its junction with the second, and the route runs out to that junction and straight back. `UndrivenClearanceStart.Count` finds that shape before the start node is chosen: the route never drives the first cleared taxiway and turns 150° or more at the node where it meets it. `LoadRoute` removes that taxiway from the clearance, moves the later stops and picks down with it, keeps a stop entered after a taxiway it removes with no row of its own, looked for along the whole route (`ClearanceRows.WithoutKeepingStops`, [RTE-39]), and puts *"Taxiway E7 is not on the way from here and was left out."* ahead of the summary and into `LastRouteStartWarning`, so the form's standstill utterance speaks it. A taxiway the route passes through without turning back stays, as does the last cleared taxiway, any taxiway a Turn pick is keyed to, and one followed by a Turn pick on the next row (that turn was given for arriving from it). A stop never keeps one (`UndrivenClearanceStart.TurnPicksAllow`: only a Turn pick does; until 2026-11-29 `PicksAllow` let an end-of-row stop keep one too, a stop no caller set after the step list, removed with it): the step list keeps a finished Via step in front of a stop still ahead, and a stop keyed to it once kept that taxiway and sent the route back along it behind the aircraft. The check runs from the node the route will start at, which is the runway start when the route is loaded on a runway. A first cleared taxiway that stays although the route still turns straight back at it is said instead: *"Taxiway E7 is not on the way from here. The route goes out to it and turns back the way it came."* The picks move with the clearance through `ClearanceRows.Without`, which also re-keys every pick kind when a runway used as a taxi leg is skipped.

## Taxi-Data Augmentation Pipeline (Phase 5)

**Goal:** silently fill in unnamed navdata taxi-path segments with real-world taxiway names sourced from OpenStreetMap (OSM) and the X-Plane apt.dat gateway, so ATC-clearance routing and spoken announcements work correctly at airports where the navdatareader database has unnamed segments.

### Architecture

```
IAirportDataProvider  (base — navdata SQLite)
        │
        ▼
AugmentingAirportDataProvider   (decorator — transparent to all consumers)
        │  GetTaxiPaths()
        │    ├─ cache hit  →  MergeOnto()  →  return enriched list
        │    └─ cache miss →  return navdata now
        │                      BackgroundFetch()  (fire-and-forget)
        │                           │
        │                    OsmTaxiSource  +  XplaneAptDatSource
        │                           │  FetchAsync()
        │                    TaxiDataCache  (in-memory, per session)
        │                           │  Save()
        │                    AirportDataUpdated event
        │
        ▼
TaxiDataMerger.MergeNamesOntoNavData()   (pure geometry — bearing + midpoint match)
        │
        ▼
List<TaxiPath>  (names written back BY INDEX — no object rebuild, no field loss)
```

### Key files

| File | Role |
|------|------|
| `Services/TaxiAugment/AugmentingAirportDataProvider.cs` | Decorator; the main deliverable |
| `Services/TaxiAugment/OsmTaxiSource.cs` | OSM Overpass fetch → `AirportTaxiData` |
| `Services/TaxiAugment/XplaneAptDatSource.cs` | X-Plane Gateway apt.dat fetch |
| `Services/TaxiAugment/TaxiDataMerger.cs` | Geometric name-overlay (pure) |
| `Services/TaxiAugment/TaxiDataCache.cs` | In-memory per-ICAO cache (`ConcurrentDictionary`, TTL, no disk) |
| `Services/TaxiAugment/AirportTaxiData.cs` | DTOs: `AirportTaxiData`, `MergeOptions`, `CoverageReport` |
| `MainForm.cs` | Wiring: wraps `DatabaseSelector.SelectProvider()` in the decorator |

### Wiring in MainForm

Every assignment of `airportDataProvider` goes through `MainForm.WithTaxiAugmentation` (pinned by `ProviderWrapGuardTests`): at startup, and again on EVERY database switch (`RefreshDatabaseProvider`), which builds a fresh decorator over the new navdata provider — the raw, never-rewrapped assignment there once lost online names, aliases and the route briefing's OpenStreetMap tier for the rest of the session. The online sources, the online-data cache and the merge options are fields built once at startup, so every decorator shares ONE cache across switches (online data only, never navdata). Only constructed when a base provider is available (no DB = no decoration); a database close (`CloseDatabaseConnections`, before a build) releases the provider through `WithTaxiAugmentation(null)`, which clears the decorator too. The typed `_augmentingProvider` field (the current decorator, or null) is kept for Phase 6's `PrefetchAsync` calls.

Cache: **in-memory only** (`TaxiDataCache` = a `ConcurrentDictionary` with a TTL). There is no disk cache — every session fetches fresh, so data is never stale (the user explicitly did not want a disk cache). The active flight's departure + destination are fetched force-fresh, by MainForm's triggers (the on-ground current airport when the taxi form opens, the ILS destination, visual guidance, the landing-exit planner preset, `AirportWarmUp` [SUR-5], each claimed once per airport in `_augmentPrefetched`) and by `FlightPlanManager.LoadDeparture`/`LoadArrival` (and a SimBrief plan); any other airport is fetched on first use and rides the in-session cache. The old 50 NM geofence scan was removed.

Augmentation event log: `%APPDATA%\MSFSBlindAssist\logs\taxi-augment.log` (via `AppLogs.PathFor`).

### Merge strategy

- Segment matching uses midpoint proximity (`MatchMaxMidpointMeters = 30 m`) and bearing agreement (`MatchMaxBearingDeg = 25°`).
- Name writeback is **by index** — iterates `nav[i]` and `merged[i]` together; copies `merged[i].Name` onto `nav[i].Name` only when `nav[i].Name` is blank and `merged[i].Name` is not. All other `TaxiPath` fields (`Width`, `Type`, `Surface`, `StartType`, `EndType`, `StartDir`, `EndDir`) are preserved because the original objects are mutated in place, never rebuilt.
- `TaxiDataMerger.MergeNamesOntoNavData` never overwrites an existing non-whitespace name; the navdata name is always authoritative.

### Name normalization

`TaxiDataMerger.NormalizeTaxiwayName(string)` converts a taxiway name to a canonical comparison form: uppercase, trim, remove all spaces, strip a leading `TAXIWAY` or `TWY` token. Examples: `"twy k 2"` → `"K2"`, `"TAXIWAY K2"` → `"K2"`, `"K 2"` → `"K2"`. Used **only for comparing names**, never for storing or announcing them. The stored name is always the original human-readable form from the authoritative source.

### Alias resolution

Some airports have a mismatch between navdata taxiway names and OSM/apt.dat names (e.g. navdata calls a taxiway `"HAWKER"` while OSM labels it `"K"`). Without alias resolution, a pilot entering `"K"` as their cleared taxiway would get no match.

**How aliases are collected (in `TaxiDataMerger.MergeNamesOntoNavData`):** For every navdata segment that already has a name, the merger runs the geometry match against OSM and apt.dat to find what the online sources call that same pavement. If the normalized online name differs from the normalized navdata name, the raw online name is appended to `NavSegment.Aliases` (deduped, case-insensitive). The navdata name is never overwritten.

**How aliases propagate:**
1. `TaxiDataMerger` stores them in `NavSegment.Aliases`.
2. `AugmentingAirportDataProvider.MergeOnto` copies them to `TaxiPath.Aliases` (in-memory only; not persisted to the DB).
3. `TaxiGraph.Build` reads every `TaxiPath.Aliases` list and populates `TaxiwayAliasToCanonical` (normalized alias → canonical navdata name, case-insensitive dictionary).
4. `TaxiGraph.ResolveTaxiwayName(string entered)` normalizes the entered name, looks it up in `TaxiwayAliasToCanonical`, and returns the canonical name if found — otherwise the original input unchanged.
5. `TaxiGuidanceManager.LoadRoute` passes every pilot-entered taxiway name through `_graph.ResolveTaxiwayName(...)` **before** any routing or node-snapping. This is the single choke point; all callers benefit.

**Safety invariants:**
- Aliases only affect name lookup, never geometry or steering.
- Airports with no online data behave exactly as before (empty alias lists → `TaxiwayAliasToCanonical` is empty → `ResolveTaxiwayName` is a no-op).
- The navdata name is always the canonical form stored in the graph and spoken to the pilot.

### Gate / Parking Aliases

Some sceneries use internal spot codes (e.g. `"GN 3"`) while ATC, OSM, and real-world charts use the stand number (e.g. `"47"`). Without an alias, a pilot looking for gate 47 cannot find it in the Taxi Assist destination dropdown.

**How parking aliases are collected — REWORKED 2026-06-23 (identity-matched, alias-only).** The earlier nearest-within-50 m gate-NAME fill was REMOVED: it corrupted gate identity at dense terminals (CYUL gate 15 adopted "Gate 11B" from an offset apt.dat ramp). Now the PUBLIC `AugmentingAirportDataProvider.AugmentParking(icao, spots)` flattens the online stands once and, for each authoritative gate, sets `spot.Aliases = GateAliasResolver.ResolveAliases(spot, online)` — a **pure, idempotent** resolver that:

- matches by **IDENTITY, not distance**: an online stand aliases a gate only when their **numbers match AND any letters agree** (`StandId.Parse` extracts letter/number/suffix). Navdata gate 15 never adopts a neighbour's "Gate 11B" (number mismatch); an "N" de-ice pad never adopts "S3" (letter disagreement). A **150 m** Haversine value is a sanity *backstop* only (a same-number stand kilometres away is a data error, skipped) — it is NOT the matcher.
- adds an alias **only when it carries info the identity lacks** — a concourse letter (`"A51"` for bare gate 51), a MARS suffix (`"53A"`) — a pure restatement (`"51"`, `"N3"`) adds nothing and is dropped.
- **NEVER sets a Name or position and NEVER adds a selectable gate (anti-grass).** Online data cannot move where you taxi; it only contributes searchable alternative labels. `spot.Aliases` is recomputed from scratch each call → idempotent.

- **X-Plane apt.dat is the key gate source.** Many airports have *real* gate numbers in apt.dat that navdata lacks (CYYZ "Gate 131", KATL "A12"/"B7") — these surface as identity-matched aliases.
- `AugmentParking` is **public** and called on the GSX gate list too (GSX is the gate SOURCE and bypasses `GetParkingSpots`), so GSX stands get the same aliases. Called in `TaxiAssistForm` and `GateTeleportForm` after building the GSX list.
- Empty-name gate-type spots render **`Gate {n}`** (not `Spot {n}`); a stand with no taxi node within `MAX_PARKING_TO_GRAPH_M` is kept but marked **`(no taxi route)`** and refused by the Calculate guard (was: silently dropped).
- `ParkingSpot.Aliases` is in-memory only — never persisted to the database. `StandId` (`Services/StandId.cs`) + `GateAliasResolver` (`Services/TaxiAugment/`) are pure + probe-tested (`tools/TaxiAugmentProbe`).

**How parking aliases are surfaced:**

1. **TaxiAssistForm destination dropdown** — for each spot with `Aliases.Count > 0`, the normal label (e.g. `"GN 3 - Gate Large"`) is added first, then one additional combo item per alias formatted as `"{alias} ({normalLabel})"` (e.g. `"47 (GN 3 - Gate Large)"`). Both items map to the same spot in `_destinationSpotMap`, so routing is identical regardless of which label the pilot picks. This alias loop runs at both spots where parking spots are added to the dropdown: the deice section and the regular parking section.

2. **GateTeleportForm listbox** — `ParkingSpot.ToString()` appends `" (also 47)"` when `Aliases.Count > 0`, so a screen reader reading the gate list hears the alternative name without a separate selection.

**Safety invariants:**
- Spots with no aliases produce identical behavior (empty `Aliases` list → the alias loop is a no-op in TaxiAssistForm; `ToString()` is unchanged in GateTeleportForm).
- The navdata name is always authoritative; aliases are additive display helpers only.
- Both dropdown entries for the same spot resolve to the same navdata spot object and therefore the same routing endpoint.

### Background fetch / deduplication

- `BackgroundFetch` uses a `HashSet<string> _inFlight` + `lock` so at most one fetch per ICAO is in flight at a time.
- `FetchCoreAsync` wraps both sources in `Task.WhenAll` with a 60-second `CancellationTokenSource`.
- Any exception is swallowed — background fetches must never propagate into callers.
- `PrefetchAsync(icao, force)` is the awaitable variant for Phase 6. It returns at once when `Enabled`
  is false: an explicit prefetch is an online request like any other, and until 2026-09-25 every
  prefetch site reached OSM and X-Plane Gateway with online taxi data switched off (pinned by
  `AugmentingPrefetchSettingTests`). Settings' Refresh Taxiway Names says the switch is off instead
  of reporting "No new names found".

### Settings toggle + manual refresh

`AugmentingAirportDataProvider.Enabled` (default `true`) is wired to `UserSettings.TaxiAugmentEnabled`, exposed as an in-dialog checkbox in the Taxi Guidance Options form (with visible "© OpenStreetMap contributors (ODbL) + X-Plane Scenery Gateway" attribution). The same dialog has a **"Refresh Taxiway Names"** button that force-fetches the airport the aircraft is AT (`CurrentAirport.Resolve`, within 5 NM, from a position asked of the simulator at the press — `GetFreshAircraftPositionAsync`, whose 1.5 s fallback is the cached `LastKnownPosition`) and announces how many names were added (`GetLastCoverage(icao)` → "Taxiway names refreshed for X: N added" / "No new names found"), "No airport nearby." when there is none, or "Aircraft position unavailable." when the simulator has given no position at all. It used to take the nearest four-character code within 50 NM of the cached position alone: heliport 10CL at KSNA's GA stands, and in quiet cruise, where that cache goes stale, usually the departure field.

### Dropdown presentation (taxiway + gate aliases)

Aliases are **separate, self-labeled dropdown items** — not merged into one. A taxiway navdata calls "HAWKER" but ATC calls "B" shows as TWO entries: `HAWKER` and `B (HAWKER)` (the latter at the "B" position). Gates likewise: `Gate 131 (GH 5 - …)` sits separately from `GH 5 - …`. Either resolves to the same canonical pavement/spot. This lets a pilot scroll to the name ATC actually used while still seeing what the scenery calls it.

### Licensing & data attribution (verified 2026-06)

Both online sources were checked for whether MSFSBA's use is permitted. **It is** — because MSFSBA only *consumes* names at runtime and **never redistributes the source data or any database derived from it.**

**OpenStreetMap — ODbL 1.0.** OSM data is under the [Open Database License](https://opendatacommons.org/licenses/odbl/1-0/). The license distinguishes a *Derivative Database* (redistributing the data / a database built from it → triggers **share-alike**, must be re-licensed ODbL) from a *Produced Work* (a finished output made *from* the data → **attribution only**). MSFSBA fetches OSM via Overpass, extracts only taxiway/parking **name tags**, overlays them onto the user's own navdata **in memory**, speaks/shows them, and discards them at session end — it publishes no database. Per the [OSMF Licence & Legal FAQ](https://osmfoundation.org/wiki/Licence/Licence_and_Legal_FAQ): *"If you do not make Public Use of the data, then you do not have to share anything with anybody."* So this is a **Produced Work, attribution-only, share-alike NOT triggered**. Required attribution — **"© OpenStreetMap contributors"** with a note that the data is under the ODbL — is shown in the Taxi Guidance Options dialog and the docs ([Attribution Guidelines](https://osmfoundation.org/wiki/Licence/Attribution_Guidelines)).

**X-Plane Scenery Gateway — public API, per-pack `COPYING`, no redistribution by us.** The [Gateway API](https://gateway.x-plane.com/api) is open (no authentication for downloads); its only stated condition is a courtesy: *"be considerate of our server load and avoid making unnecessary requests."* The airport data is community-contributed and each scenery pack carries its own artist-set `COPYING` license field (there is no single blanket data license). MSFSBA again **does not redistribute** the apt.dat data — it fetches per-airport on demand, extracts taxiway/gate **names** only, and holds them in memory — so per-pack redistribution terms don't bind it; attribution (**"X-Plane Scenery Gateway"**, shown in-app) is the obligation we honor. We respect the server-load courtesy by design: fetches are **on-demand (departure/destination only), cached per session, and never bulk-crawled** (the earlier full-database census tooling was removed precisely to honor this).

**Net:** name-only extraction + in-memory overlay + no redistribution + visible attribution for both sources = compliant. If MSFSBA ever changed to **bundle/redistribute** the source data (e.g. ship a prebuilt name database), the analysis changes — OSM share-alike would apply to any distributed OSM-derived database, and each Gateway pack's `COPYING` would need honoring. Don't do that without re-reviewing the licenses.

## Additional Implementation Notes (folded from CLAUDE.md, Task 1.3, 2026-07)

The bullets below were carried in CLAUDE.md until 2026-07 as a running changelog of bug fixes, named constants and airport-specific repro cases. Since 2026-10 the rules they describe live in `docs/invariants/`, which govern where the two differ, so each bullet now points at its rules and at the sections above and keeps only what is recorded nowhere else ("Recorded only here"). Condensed 2026-10-10, with the claims the code had outgrown corrected.

- **No airport-specific hardcoding.** See [RTE-1], and "Overview" and "Universal Airport Support" above.
- **Do not break the teleport → takeoff-assist flow.** See [TKO-1], and "Integration Points" (MainForm) above. Recorded only here: flight 1's runway threshold and heading survived onto flight 2 because the `HasRunwayReference` guard rejected the fresh taxi-lineup reference; across-session preservation isn't needed, since a process restart resets everything. The teleport dialog path (`OnTakeoffRunwayReferenceSet`) still calls `SetRunwayReference` unconditionally, so teleport always wins when used.
- **Where-Am-I runway-detection fallback.** See [RTE-4], [SUR-4], and "Which airport — `CurrentAirport.Resolve`" above. Recorded only here: this is take-off assist's under-aircraft probe, run from MainForm's `POSITION_FOR_TAKEOFF_ASSIST` handler with the aircraft's lat/lon and heading when neither taxi lineup nor teleport has set a runway reference; airborne CTRL+T, and an airport with no `RunwayCenterlines` (sparse navdata), fall through to the synthetic centerline in `TakeoffAssistManager.Toggle()`. Over the 56,401 runway start positions (`start` table rows) of the airports with taxi paths, the old nearest-four-character-code rule named the right airport at 50,155; `CurrentAirport.Resolve` names it at 56,289.
- **Auto-activate Takeoff Assist on lineup.** See [TKO-2], [TKO-6]. Recorded only here: `TaxiGuidanceManager` raises `RequestTakeoffAssistAutoActivate` when the aircraft enters the lineup-aligned hysteresis on a runway target (`_isRunwayLineup == true`), one-shot per route through `_autoActivateFired`, which resets on `LoadRoute` / `StopGuidance`. MainForm, when `SettingsManager.Current.TakeoffAssistAutoActivateOnLineup` is true and Takeoff Assist isn't already active, queues *"Activating takeoff assist."* behind the guidance frame's own *"Lined up, Runway 27L. Hold position."* and runs the standard `RequestPositionForTakeoffAssist` flow, whose *"Takeoff assist active, runway 27L at KLAX"* is queued too.
- **Do not announce runway info** See [RTE-5].
- **WAYPOINT_CAPTURE_RADIUS_M (25 m) must skip the last segment.** See [STR-1], and "Position tracking" and "Tuning & Constants Reference" above.
- Steering tone uses **stereo pan only**: see [STR-2], and "Steering Tone" above.
- **Taxiing tone target = continuous arc-length walk (`GuidanceGeometry.WalkTarget`), speed-scaled 6 s clamped 50–120 m.** See [STR-3], and "Tuning & Constants Reference" above. Recorded only here: `tools/TaxiGuidanceProbe` pins it with a KIAH hairpin replica as well as the KATL curve.
- **A sub-metre segment is a POINT and is skipped WHOLE, never projected onto or forced to `t = 1`** See [STR-4]. Recorded only here: projecting onto the restarted route's snap stub gave `|t|` in the hundreds and the pilot orbited the sliding target; the forced-`t = 1` step is the very teleport the `t` rule of [STR-3] exists to prevent.
- **The segment-advance scan measures ENDPOINT distance, so it needs the projection-based pin breaker beside it** See [STR-5]. Recorded only here: the bound is `SEGMENT_PASS_ADVANCE_MAX_CROSS_M` (30 m). At the tie, strict improvement keeps the stale index and the walk target freezes at (stale segment end + look-ahead) — at KLAS 26R the tone took the pilot round two full circles, then the pilot gave up. The breaker advances when the aircraft's projection is past the current segment's end AND interior on the next within that bound; the out-of-range case is the far half of a long segment, where the far endpoint wins the scan but is still beyond reach. Going through `AdvanceSegment()` makes announcements and latch resets behave like every other advance. Accepted consequence: a hold-short segment pinned this way keeps the orbit rather than risking a silent pass; fixing that needs a hold-short-aware announce path, not a wider breaker.
- **Taxiing tone is rate-lead projected** See [STR-6], and "Turn rollout anticipation (rate-lead tone, per-aircraft)" above. Recorded only here: the A380's 1.8 s override was slated for the PR-85 merge; it has since landed (`FlyByWireA380Definition.TaxiTurnLeadSeconds => 1.8`).
- **Runway lineup uses explicit thresholds, NOT width scaling.** See [STR-7], and "Steering Tone" and "Tuning & Constants Reference" above.
- **Lineup-aligned hysteresis** See [STR-8], and "Tuning & Constants Reference" above.
- **Lineup pulse mode.** See [STR-9], [STR-2], and "Runway lineup math (UpdateLineup runway branch)" and "Tuning & Constants Reference" above.
- **Runway lineup math is intercept-angle, not bearing-to-threshold.** See [STR-10], and "Runway lineup math (UpdateLineup runway branch)" above.
- **Lineup state entry must reset the heading-error smoother.** See [STR-11], and "Runway lineup math (UpdateLineup runway branch)" above. Recorded only here: the reset also sets `_headingErrorInitialized = false`.
- **No feet-quantity verbal cues for blind-pilot guidance.** See [STR-12]: the ban covers lateral (cross-track) cues only; along-track distances are required ([ROL-23], [ROL-27]).
- **Threading.** See [STR-13], and "Concurrency" above. Recorded only here: `TaxiSteeringTone._lock` also covers `UpdateHeadingErrorWithThresholds` and `SetPulse`.
- Magnetic → true heading conversion: see "Steering Tone" above.
- Off-route detection uses **perpendicular cross-track distance**: see [RTE-6], and "Position tracking" above.
- **Off-route auto-recalc is gated on a route-joined latch (`_hasJoinedRoute`).** See [RTE-7], [RTE-8], and "Off-route suppression (turn-advance grace + width cap)" and "Announcements" above.
- Hold-short node naming picks **connector-style** names: see [HLD-1] ([HLD-2] retired 2026-11), and "Graph construction" and "Runway crossings and entries" above. Recorded only here: the label policy `RouteRunwayCrossings.ComposeCrossingLabel` (2026-07, probe-tested) turns an EMPTY label into `"runway X"`, and corrects a DB name for a different pavement because TaxiGraph's 150 m nearest-centerline naming can mis-bind between close parallels; the route summary speaks entries as e.g. "entering runway 04L"; every designator compare goes through `RouteRunwayCrossings.NormalizeDesignator` (zero-padding-proof; W-suffix water runways reciprocate).
- **How a leg with no destination ends (`TaxiAssistForm`).** See [RTE-40], which replaced [RTE-9] (retired with the Terminator block, 2026-11), and "Taxi Assist Form (route entry)" above. Recorded only here: until the step list, in Progressive Taxi mode the LAST taxiway row carried `cmbTerminatorType` (Hold short of runway / Hold short of taxiway / After crossing runway / End of last taxiway, plus the named-holding-point type below), `cmbTerminatorRunway` and `cmbTerminatorTaxiway`, and the per-row "Hold short of runway" combo was hidden and reset in that mode so a stale pick could not leak into the route. The four terminators are now the last step: "Hold short of runway 04R", "Hold short of taxiway L" or "Hold short of A1 (holding point)", "Cross runway 24L", or a Via-kind step for the end of that taxiway; a Hold short entered before any Via step is the limit. There is one step list for every destination type, so there is no second combo for a pick to leak from. Mid-leg crossings still get automatic hold-shorts.
- **Progressive Taxi "Hold at named holding point" terminator (2026-07 — EGLL VIKAS ask; folded into "Hold short of taxiway or named holding point" 2026-11-14, [HLD-23], and into the Hold short of step's name list with the step list of 2026-11, see "Hold-short targets: taxiways and named holding points in one list" under Taxi Assist Form — the routing below is unchanged, only where the point is PICKED moved).** A fifth terminator type routes a progressive leg to a **published NAMED holding point** (VIKAS, HANLI, N2E, A11…) and holds there — the designators real ATC uses at complex airports ("taxi to VIKAS, hold"). Source: OSM `node[aeroway=holding_position]` fetched by `OsmTaxiSource` alongside taxiways/parking (`AirportTaxiData.HoldingPoints`; name from `ref` with `name` fallback, kind from `holding_position:type` — runway/ILS/intermediate; **unnamed painted hold lines are skipped** — only named points are pilot-selectable). `AugmentingAirportDataProvider.GetNamedHoldingPoints(icao)` exposes the cached raw points (no fetch of its own). **The augmentation safety rules apply unchanged:** the pure `Navigation/NamedHoldingPointResolver` (xUnit-pinned) attaches each name to a NAVDATA graph node — a scenery-designated hold-short node (HS/IHS) within 15 m wins over any nearer plain node (the painted line beats the centerline vertex beside it); otherwise nearest non-parking node within 30 m; no node within 30 m → the point is projected onto the taxi edge it lies on, when within `EDGE_PROJECTION_MAX_M` (5 m) of one (`NamedHoldingPointResolver.SnapOrInsert` → `TaxiGraph.InsertHoldingPointNodeOnEdge`, see [RTE-30]); **neither near a node nor on the pavement → the point is DROPPED** (a mislabeled hold is worse than an omitted one), and the route target is always the navdata node's coordinates, never the online point's. Duplicate names (parallel painted lines: EGLL A4/SATUN) collapse to one entry (designated-snap beats plain, plain beats edge-projected, then smaller snap distance). UI (2026-07 to 2026-11-14): `cmbTerminatorHoldPoint` ("Named holding &point:", Alt+P) listed `DisplayLabel`s like "VIKAS (intermediate hold)"; empty airports showed "(none available at this airport)". Today the points are in the Hold short of step's list, marked "(holding point)", re-resolved when focus reaches the name box until the online source has been seen (`_namedHoldingPointsResolved`), so a late background fetch still surfaces without rescanning the graph on every dropdown open at an airport whose points all dropped. Arrival speaks *"Hold at VIKAS. Set a new route when cleared."* (`ProgressiveTerminatorType.HoldAtNamedPoint`). **This is ADDITIVE-ONLY: it is a new route DESTINATION type and does not touch the tuned runway-crossing hold-short derivation** (`HoldShortNodeResolver` / the automatic runway hold pass, `RouteRunwayCrossings.InsertRunwayHoldShorts`) — the separate "OSM holding_position → sharpen hold-shorts" idea (feeding these positions into the hold-short DERIVATION) remains deferred per the invariant [AUG-4] in [invariants/taxi-augmentation.md](invariants/taxi-augmentation.md) — that pipeline is heavily tuned and needs its own in-sim-verified design session. Coverage varies by airport (EGLL: 96 named points, ~83 % resolvable; many airports have none — the feature silently degrades to the empty-list sentinel). **The snap radii are MEASURED, not guessed — do not tune them.** Probed 2026-07-27 against the owner's fs2024 navdata joined with live Overpass data at EGLL/EDDF/LOWW/LFPG/EHAM/KJFK: requiring a designated node for runway/ILS kinds loses 14 real points at EDDF and 3 at EHAM while gaining nothing (at EGLL every runway/ILS point already snaps designated); rejecting any snap that moves the target runway-ward rejects CORRECT designated nodes, because navdata's HS node routinely sits up to 14 m runway-ward of OSM's painted line (EDDF designated snaps 53 → 31, LOWW 22 → 6); and widening `DESIGNATED_SNAP_M` to the full `MAX_SNAP_M` leaves coverage identical but makes 4 of 7 changed points jump onto a DIFFERENT hold line — EDDF M15 (a runway hold 218 m from the centerline) lands on an HS node 23.7 m away that sits 126 m out, i.e. ~91 m runway-ward. The 15 m preference is tight so it can only pick the hold line the point actually sits on; the 30 m cap bounds worst-case runway-ward movement (26.5 m observed, all at intermediate/untagged holds far from any runway). **Reachability:** the resolved node is checked against the aircraft's `ComponentId` at Calculate time and refused with *"Cannot taxi to X from your position. Check your entry."* — this is the only terminator whose target is found by NAME across the whole graph, so unlike the others it can land on a disconnected island (LOWW/KJFK 6 components, EHAM 4, GCLP's 13-node S5 island), and `LoadRoute` snaps its start node into the DESTINATION's component with no distance bound. `SnappedToDesignatedNode` describes the chosen NODE; duplicate-name ranking keys on a separate internal `WonDesignatedPreference` flag so the two can never be conflated. Resolve outcomes (raw/distinct/resolved/dropped, plus per-point snap distance) go to `taxi_router.log`.
- **"Where Am I" (Output > `Alt+Y`)** See [RTE-11], [SUR-4], and "Output mode (press `]`)" and "Where Am I implementation" above. Recorded only here: the centerline pairing's reciprocal-heading pass accepts headings within ±15°; the chord must not collide with another output-mode chord because Win32 silently rejects duplicate-chord registrations (it went on `Alt+Y` because output `Shift+Y` was `HOTKEY_STATUS_DISPLAY`, retired 2026-06-13).
- **Landing Exit Planner (Input > `Shift+X`)** — pre-touchdown exit picker. See [EXIT-1], [EXIT-2], and "Landing Exit Planner" (Flow, "Why this is safe") above. Recorded only here: the cache EXIT-1 refuses is written by the VISUAL_GUIDANCE / TAKEOFF_ASSIST / TAXI_GUIDANCE mirror paths, by ground traffic and TCAS while their own polls run, and — since PR #230 — by `AirportSurroundingsMonitor`'s own 2 s request whenever either surroundings callout switch is on, in flight as well as on the ground; with all of those idle it stays at whatever the last active path left there (typically the departure-airport taxi-out at GS ~10 kt) through a hand-flown approach with visual guidance off. The async request adds one SimConnect roundtrip (~33 ms at 30 Hz). `_activatedThisLanding` inside ActivateGuidance plus a `HasPendingExit` recheck inside the async callback prevent a double fire if SIM_ON_GROUND bounces (oleo flicker on hard landings). The `lastKnownPosition` mirror in cases 505/506/507 of SimConnectManager stays for other consumers (TCAS altitude diff, WeatherRadarForm altitude readout); Where-Am-I now asks for a fresh position (`RequestAircraftPositionAsync`), and case 508 mirrors the flare-assist frame. `SetExit` arms `_wasAirborne` from `simConnectManager.LastKnownOnGround`, mirrored from MainForm's SIM_ON_GROUND handler and also refreshed by every `AIRCRAFT_POSITION` response in `ProcessAircraftPosition` since the GSX PR added `SIM ON GROUND` to that struct (the position-based write is typically fresher); an on-ground plan therefore waits for the next takeoff-and-landing cycle.

  **Rollout-phase tone gate and overshoot retarget (`TaxiGuidanceManager.UpdateLandingRollout`).** See [ROL-2], [ROL-3], [ROL-4], [ROL-5], [ROL-8], [ROL-9], [ROL-10], [ROL-20], [ROL-21], [ROL-22], [ROL-23], [ROL-26], [ROL-29], [EXIT-13], and Flow step 7, "Rollout exit-turn gate, drift-correction tone & early-vacate handoff", "Per-exit turn window and exit-bearing plausibility" and "Too fast to turn" above. Recorded only here: Category E rapid-exit taxiways top out at ~90 kt, so the 90 kt cap still detects legitimate high-speed exit turns; the KJFK 22L crabbed approach drifted 16° from runway heading within 2 s of touchdown at 112 kt and falsely handed off 5,077 ft before the planned exit. The two closures are split: the reachability guard sets `_landingExitVacatedEarly` ("You have left the runway short of X") only when `_landingExitVacatedEarlyPlannedName` is already set by a genuine preceding early vacate, and otherwise `_landingExitRouteUnreachable` ("Exit guidance ended: no usable route from here…", no positional claim), because the guard can also fire when the pilot vacated at or past the planned exit, where "short of" would be false. An overshoot also needs the heading still within 15° of the runway heading; `_rolloutAllExits` is cached at `BeginLandingRollout` (which takes `Runway runway` and `List<LandingExit> allExits`) from `_graph.GetLandingExits(runway)`, sorted by `DistanceFromThresholdFeet` ascending — the planner computes the list once at touchdown. For Normal and End exits (angle ≥ 50°) the extension node is too far off the runway heading for useful tone steering 300 ft before the junction: a 90° exit pans the tone to maximum at once and the rollout's own 150 ft "turn now" is silently lost because state has already moved to Taxiing — the EGNX runway 27 / taxiway M (90°) miss, tone max-left 300 ft before the M junction with no verbal cue, too late for the pilot to respond. After "turn now" a Normal exit's tone steers to `ExitBearingTrue` because the bearing to the junction fights the turn at that range (the junction is still ahead, so the heading error flips sign as the pilot turns off), while `ExitBearingTrue` decreases as the pilot aligns, giving direction and "how much more"; the smoother is reset so the pan is sharp rather than ramping from the near-zero approach residual, and the tone runs until `turnBegun` (15°). End exits are excluded from that switch: a backtaxi's ~180° turn has an ambiguous heading-error sign, and the verbal suffices. Every handoff (turnBegun / exitedLaterally / alignedWithExit / atTaxiSpeed&&nearExit) re-routes from the live position to the exit's destination node (`Navigation/LandingExitDestination.Pick`: ApronNodeId, else the furthest same-named non-End exit (multi-segment RETs, LEMD L5), else `FindExitExtensionNode`, else NodeId), replacing the touchdown route — which ends on the runway and so takes a false "hold short of runway X" tag from the automatic hold pass — with a clean 1–2 segment route. The post-high-speed-exit floor (`_postHighSpeedExitMinBearing`) is installed in `UpdatePosition` after `TryEarlyExitHandoff` so the tone stays panned to the exit side through the shallow ramp. At CYVR M1 off 26R its `ExitBearingTrue` (then the exit's first runway-edge bearing; [EXIT-6] now measures it on the branch) headed NW ~305° while M1 curves SOUTH (route bearings 256°→196°→134°→100°), so the `Math.Max/Min` clamp forced the tone right toward 305° and snapped ~115° left when `turnComplete` released it at heading 305° (reported: "took us right, then abruptly left, back right"). The sign release is `Math.Sign(headingError) == -Math.Sign(minError) && Math.Abs(headingError) >= FLOOR_OPPOSITE_RELEASE_DEG` (10°), setting the floor to 0 permanently; the shallow-RET cases it preserves are EIDW S5 and EDDB M3, where the route runs ~parallel on the exit side (same sign, `routeOpposesFloor` never fires), and the 10° margin keeps one jittery frame from killing a legitimate floor. The lateral release (half-width + `RUNWAY_CLEAR_MARGIN_M`) came with the manual-landing work: without it LOWS 15 → E went silent for 380 m at 33 kt with the aircraft on the wrong taxiway. The over-eager undershoot retarget that exposed the CYVR case (M6→M1 the instant GS dipped below the 50 kt high-speed threshold, M6 still comfortably reachable) is recorded as a separate, unfixed contributing factor.

  **`TryEarlyExitHandoff` anchors the re-route START on the chosen exit taxiway (2026-07-18).** See [ROL-9]. Recorded only here: the early handoff fires while the aircraft is still on the runway short of the exit, so re-routing from the live snapped position can grab a NEIGHBOURING exit's node. EIDW 28L vacating S6 (reproduced from the user's navdata): at handoff the aircraft was abeam the mouth of S5 (nearest graph node 26 m away) while committed to S6, so `LoadRoute`'s `FindNearestNodeInDirection` snapped onto S5 and A\* routed S5 → parallel taxiway S → S6 to reach the S6 apron node — a 628 m / 325° hairpin. The apron TARGET (`ApronNodeId`, ~44 m off the centreline) was correct; only the START snap was wrong. Fix: `TryEarlyExitHandoff` passes `startTaxiwayName: _rolloutExit.TaxiwayName` to `LoadRoute`, which — only when no `taxiwaySequence` is given (the `else` of the sequence path, so it never fights a clearance) — snaps the start to the nearest node ON that taxiway (`FindNearestNodeOnTaxiway`, `requiredComponentId`-filtered): the direct 213 m / 35° route straight up S6. Still live-position-anchored (the nearest node on the exit, ~91 m ahead), so the look-ahead tone and the first-segment sanity gate are unaffected; an unnamed exit passes `null` and keeps the legacy nearest-node snap. Only the EARLY handoff is anchored: the FINAL handoff (`turnBegun`/`exitedLaterally`, in `TaxiGuidanceManager.Rollout.cs`) fires once the aircraft is ON the exit, so its live snap already lands on the right taxiway; `RetargetLandingExit` is likewise unchanged. Needs in-sim re-verification: EIDW 28L → S6 (route straight up S6, log shows `startTwy=S6` and a low `segs=` count, no S5/parallel-S loop), plus a Normal ≥50° exit (verbal-cue path, unaffected) and an End/backtaxi exit (regression).

  **The first cleared taxiway's ENTRY node is ranked by GRAPH distance, never Euclidean (`TaxiRouter.FindNearestNodesOnTaxiway`, 2026-08-07).** See [RTE-15]. Recorded only here: the ENTRY side follows the rule `FindNearestNodeOnTaxiwayToTarget` already followed for taxiway EXITS (the KDEN M4 dead-end case); straight-line distance treats a node beyond the real junction as equally close and, when it wins by a hair, enters the cleared taxiway at the wrong end and doubles back. EVRA, clearance "taxi to 218 via C then P", 2026-08-07: C runs east-west with its F junction in the middle and a stub west to the runway hold; the C/F junction was 454.1 m away in a straight line and C's west end 452.8 m (1.3 m closer), so the route ran 111 m west past the junction to the dead end and 111 m back east (live log: consecutive segment bearings 275° then 95°); by graph distance the junction wins by those 111 m. Unreachable candidates are kept but ranked behind every reachable one by a finite `1e9` offset plus their Euclidean distance (`double.MaxValue + x` is a no-op in floating point and would tie them all). Pinned by `TaxiRouterEntryPointTests`, whose fixture uses the real EVRA coordinates so the 1.3 m near-tie is reproduced exactly.

  **Implicit-exit `ExitBearingTrue` shallow-angle override (TaxiGraph.cs).** See [ROL-11], [EXIT-6], [EXIT-13], and "Universal fallback: runways with no HS/IHS nodes" and "Exits measured by branch" above. Recorded only here: the implicit-exit path serves navdata with no `HS`/`IHS`/`HSND`/`IHSND` markers (every vanilla MSFS 2024 implicit-exit airport — EDDB, LGAV and most regional fields), where the runway-edge node's only outgoing edge is often a 30-50 m connector stub nearly parallel to the runway (EDDB 24L → M3: stub bearing 255.7° / 6.9° off the runway, real M3 end-to-end ~280° / 31° off). The override's gate was widened from `exitAngle < 5°` to `exitAngle < 20°`, mirroring the parallel HS-style override in the next block; without the `> currentAngleFwd` guard an exit whose stub points further off-runway than its eventual apron node would have its bearing narrowed. It deliberately never set `ExitAngleDegrees`, matching the HS branch (at the time a change would have touched `ExitType`, the angle-proportional overshoot margin at `:1462` and the `alignedWithExit` heading delta; those two now read `DivergenceAngleDegrees`, [EXIT-13]); since 2026-09 the branch measurement replaces the angle, the type and this bearing for every MEASURED forward exit, so the override's bearing survives only on an unmeasured exit or a recorded turnaround. Unaffected: EIDW S5 / N4 (HS-type, the parallel branch) and EGNX 27/M and other ≥20° normal exits (above the gate). LGAV 03R D8/D9, the airport the post-handoff pastExit guard at `:1448` was added for, is benign: a wider `ExitBearingTrue` makes `alignedWithExit` MORE restrictive, so A/P jitter is even less likely to false-fire alignment.

  **`exitedLaterally` combined gate (TaxiGuidanceManager.cs).** See [ROL-12], [ROL-13]. Recorded only here: the trigger is `lateral >= halfWidth + 30 ft AND (distToExitFeet <= 250 OR hdgDeltaAbs >= 8° OR pastExit)`. EDDB 24L → M3 reproduction: 129 ft lateral at distToExit=445 ft / hdgDelta=6.6° handed off BEFORE the 150 ft "turn now" cue, leaving the pilot off the runway with no directional cue. The dist gate catches "close enough that the verbal cues have fired or are about to", the 8° gate (half of turnBegun) "the pilot has clearly committed to a turn", and the pastExit gate keeps the overshoot-detector path; true shallow RETs (< 8° real exit angle) still trigger through the dist gate as they close to ≤ 250 ft. The passive-handoff `exitedLaterallyPH` check in the `_rolloutHandoffActive` block is intentionally NOT gated: it asks "has the pilot committed?" after the handoff and is not a handoff trigger, and the same gate would delay clearing the overshoot monitor and could cause spurious retarget cascades; commit b69a03d's pastExit guard handles the analogous A/P-jitter concern for the sibling `alignedWithExitPH` check.

  **Missed-exit rescue scan (`TaxiGraph.FindDownfieldExits`, 2026-08-23).** See [EXIT-4], [EXIT-5], [ROL-5]. Recorded only here: the reported case was CYYZ runway 23 (11,122 ft), 2026-08-23 — aircraft 104 ft past the planned H2, `allExits.Count=6` ending at H2, *"Missed last exit on runway 23"*; the pilot rolled to the end and turned around on the runway. The aircraft floor in `RolloutExitGate.DownfieldCutoffFeet` (needed because a rapid-exit turn can still be started late) removes only candidates already rolled past. When `FirstSuitableDownfieldExit` comes back null, `FindDownfieldExits(_rolloutRunway, downfieldCutoffFt)` is asked with that same aircraft-floored cutoff, never the bare `missedExitDistance + ROLLOUT_OVERSHOOT_FT`; it walks every corridor node beyond the cutoff whose named edges demonstrably leave the runway strip (the same `MIN_FALLBACK_EXIT_ANGLE_DEG` test, `ExitPathLeavesCorridor` BFS and tolerances as `GetLandingExits`), ignoring hold-short markers in both directions, forward-peeling only (a stub past 90° is the backtrack the scan exists to avoid). The merge drops a rediscovered node of the just-missed arc by the same name within `EarlyVacateMaxPassedFeet`, the known entry winning — steering back to one means crossing grass to a turnoff already behind the wing. Refused-site detail: S36 15 is a 40 ft runway with A 20.9 m out; `LeadsOntoRunway` takes half the taxiway's navdata width as its pavement, and a line along the runway is a walkable edge each way within 20° (`ExitBranch.RunsAlongRunway`); NC12 26's A is 26 ft wide, 20.0 m out beside a 68 ft runway, offered as "A, End" 3,261 ft past the missed exit; SC41 33's B is 20 ft wide, 27.7 m out, offered as "B, End"; a hold line also leads onto the runway, an edge crossing it is LEMD 18R's Z7, and 4AK6 19's CC is 55 ft wide, 1.1 m out. Measured over fs2024 (2026-09-26, every forward planner exit missed in turn): the overshoot answer changes on those two runway directions only, both now "Missed last exit"; of the 49,181 rescue entries with no cutoff, 53 go — 24 replaced by the same taxiway's real connector further on, 29 points on parallels 3-11 m of grass from the runway; the planner's lists are untouched. The 558 swept runway directions are at 120 large airports; the 25 it fires on include KCOS (planner list ends 821 ft down the runway, 10,172 ft and taxiway H still ahead), KLNK, WSSS, OERK, LTFM, HECA, EDDK, OLBA, KABQ and KMWH; the cost is a one-shot 0.06–0.62 ms (EGLL, 5,366 nodes) at the overshoot decision, never per frame. The logged list reads `allExits=[H2@5251/62deg H4@6727/6deg …]`; the two `DescribeExits` calls are the only channel that makes a repeat of the CYYZ report answerable.

  **Runway-end countdown after a missed-last-exit (`UpdateRunwayEndCountdown`).** See [EXIT-3], [EXIT-9], [ROL-4], [ROL-6], [ROL-14], [ROL-23], and Flow step 7 ("Runway-end countdown"), "Too fast to turn" and "Speed-aware directives" above. Recorded only here: state stays `LandingRollout` and a per-frame loop drives the three callouts from the distance to the runway end (`RunwayFrame.DistanceToEnd`, [EXIT-9]). It ends through `Navigation/RunwayEndCountdownGate` (xUnit-pinned), rules in order: laterally clear of the runway → *"Runway vacated. No route set — use the taxi planner for a route to your stand."* and `Taxiing` with `_route = null`, tone stopped first; heading ≥ 150° off the runway (turned around) → `BacktrackingOnRunway`; STOPPED within `RolloutExitGate.NearRunwayEndFeet` → `BacktrackingOnRunway`; stopped anywhere else → one *"Stopped on runway X. Runway end in N."*; otherwise the countdown continues. Backtracking says *"End of runway X. Turn around, heading H. Backtracking."* only near the end and *"Backtracking on runway X, heading H."* after a mid-runway turnaround; H is the MAGNETIC reciprocal (`RunwayHeadings.SpokenReciprocalMagnetic`, spoken 1-360) while the tone steers on the true one. The old rule — ANY stop or 15° turn handed to backtracking, which told a pilot turning off at a taxiway mid-runway to turn around — came out of the PR #236 review.
- **Connected-component-aware start-node selection.** See [RTE-13], [RTE-14]. Recorded only here: `TaxiGraph.Build` gives every `TaxiNode` a `ComponentId` by BFS (`AssignConnectedComponents`, run again after any stand bridge, see the next bullet). `LoadRoute` and `TryRecalculateRoute` pass the destination node's component as `requiredComponentId` to `FindNearestNodeInDirection` / `FindNearestNodeOnTaxiway`, and `TaxiRouter`'s private `FindNearestNodeOnTaxiway*` helpers filter by the from/target node's component the same way. `_nextNodeId` starts at 1 because `TaxiGuidanceManager` uses `_destinationNodeId = 0` as the cleared-route marker. GCLP (fs2024): taxiway S5 is an isolated 13-node island; a 03L touchdown near S5 snapped the start to an S5 node, A* could not reach R9R in the main 1075-node component, and the pilot heard "Could not calculate a route to the destination." and then silence through the rollout. With the filter the picker takes an R3 node ~187 m ahead. Applies to every `LoadRoute` caller, the gate-to-runway taxi included.
- **Stranded stand stubs are reattached; unreachable destinations are refused (OMDB B 18R, issue #228; narrowed in review 2026-09-14).** See [RTE-2], [RTE-3], [RTE-26], [RTE-27], [RTE-29] and "Unreachable-runway safety net, tone slew limiter & start cues" above. Recorded only here: the component filter above misfired at OMDB. Gate B 18R's stand and connector are one `P` lead-in row whose open end stops 12 m short of taxiway U, so the stub stayed its own component and `LoadRoute` found no start node (*"Could not find a nearby taxiway node."*).

  **The bridge.** `TaxiGraph.BridgeOrphanParkingIslands` runs at the end of `Build`, after the first `AssignConnectedComponents`, and joins an island to the main component (the largest, `TaxiGraph.MainComponentId`) with a single edge. The island end is never a stand or a hold-short node. A stand's lead-in chain is walked through two-neighbour nodes; 3 of the bridges exist only because of its 100 m cap. Navdata draws a multi-segment lead-in as taxiway rows plus a final `P` row, so a "lies only on P edges" test never sees its bends. A candidate pair whose straight line touches runway pavement (`RunwayPavement`) is skipped for the next closest pair within 50 m.

  **Why it was narrowed.** The first version bridged any component with one lead-in. Measured with the real `Build` over all fs2024 airports, that produced 1,144 bridges at 852 airports, 554 of them touching runway pavement. Route replays showed a gate route 94 m along VIJU runway 18/36 with no hold-short, a crossing hold placed on ENAT runway 11/29, a flipped landing-exit side at UKHH, false "Crossing runway" callouts at SC42 and a 4.7 km loop at KPRC.

  Narrowed, and re-run over every airport that sweep found with a stand island, it gives 248 bridges at 112 airports (re-measured 2026-09-17 against the shipped fs2024 database via the committed harness `tools/StandBridgeSweep`, which links the production `TaxiGraph`/`RunwayPavement`/`RunwayShape` sources rather than reimplementing them — re-run it before trusting any further change to the bridging rule). An earlier measurement recorded 234; none of the PR #238 review's fixes is the cause — a per-airport diff of this sweep against a second sweep built from `TaxiGraph.cs`/`RunwayShape.cs`/`RunwayPavement.cs` exactly as they stood at commit `c1403ce1` (the only three files the runway-pavement/cap fix and its follow-ups touch, confirmed by `git diff --stat c1403ce1..HEAD` over the harness's full link set), run against the SAME database, is exit 0: same 112 airports, same 248 total, in the same order. So every safety zero below is the narrowed rule's own property. The 234→248 gap is most likely the fs2024 navdata having been rebuilt between the two measurements (navdata databases are user-rebuildable, see [invariants/navdata-build.md](invariants/navdata-build.md)), but no snapshot of the database "234" was measured against exists, so it can't be confirmed either way. None is on or across a runway, or lands on a hold-short node, a stand or a lead-in chain, and no landing exit or downfield exit changes. The one backtrack-entrance difference is at WABI, where a bridged stand stub is the graph node nearest a runway end, so the entrance becomes reachable from that end. OMDB C 51L stays unbridged: the only node within 50 m of its stub is a bend on the neighbouring stand's taxiway Z lead-in. 13 network ends lie within 150 m of a runway centreline.

  **Reachability.** "On no taxi edge" means not within `PavementTolerance` of any edge. The unmapped-leg warning is delivered like the route-start turn cue; leaving an unconnected position it reads *"Your position isn't connected to the taxiway network. The first N metres to taxiway X aren't mapped."*, and a destination refused by name hears *"No taxi route to X. It isn't connected to the taxiway network you're on."* With the start grace window a callout at a standstill can no longer cut either start warning off. At LFBP, Parking 40 from taxiway N3 used to start 265 m away across runway 13/31; it is now refused. Across fs2024, 13,498 stands at 2,502 airports sit on a piece of taxi network the main one does not reach (re-measured 2026-09-17 via `tools/StandBridgeSweep`, up from an earlier 13,234 at 2,430 — the navdata-rebuild caveat above likely applies, though this figure wasn't re-diffed against the pre-fix code; the bridges bring 254 more onto it, up from 239), so a route to them from a taxiway on the main network starts with the unmapped-leg warning, or is refused when that leg touches a runway; from open apron, off every taxi edge, nothing changes.

  **Not covered.** Stubs that stop beside a taxiway's middle, more than 50 m from its nodes (KGKY RGAS 34-36), are not bridged. Edge projection is a follow-up.

  **A bridge-only stand stub must never become a route start (PR #238 review, Task 6; narrowed further in the follow-up review, Important 1).** Where real taxiway vertices sit only at junctions and bends (OMDB B 18R: the stub's connector 12 m off taxiway U, the real U vertices 40 m away), the connector can be the nearest node to an aircraft holding on that taxiway, so a route opened inside the stand lead-in and crossed the fabricated line: the first steering-tone target landed in a stand the pilot was never cleared into. `IsBridgeOnlyStandStub` membership is recorded before the post-bridge renumbering resets every `ComponentId`. The route-start callers passing `excludeBridgeOnlyStandStubs: true` are `LoadRoute`'s lead-in and primary pickers and its constrained-route sanity advisory, `TryRecalculateRoute`'s two pickers (the heading-aware fallback AND `FindRemainingSequenceByPosition`'s taxiway-name walk), `SelectFirstTaxiwayEntry`'s Euclidean-nearest AND its Dijkstra anchor, the landing-exit early handoff's exit-taxiway anchor, and `TaxiAssistForm`'s Progressive Taxi terminator start. The gate/deice destination dropdowns stay unfiltered on purpose.

  An earlier pass left `FindNearestNodeOnTaxiway` unfiltered on the reasoning that a "P" row is always unnamed, because every stand-bridge test fixture at the time used `Name = ""` for one. Named "P" rows include KNZY 503 and KCLT 119, plus LEMG/LEMD/CYVR/EPWR: `Build` adds a row's trimmed name to both endpoints regardless of `PathType`, which gives the EPWR/KCLT shape (a stub node under a name a real network node also carries). `FindRemainingSequenceByPosition` (feeding `TryRecalculateRoute`'s A* start via an unbounded 50 m name match) and three of `SelectFirstTaxiwayEntry`'s four exits (`anchor == null`, `bestId == -1`, the pre-snap distance gap — everything except the cost-ranked `best` node the Dijkstra branch returns) fed straight off that method with no exclusion, so a route cleared "via" a taxiway a bridged stub also carries could open inside the stand. `SplitEdgeAt`'s inherited membership covers a node minted on a "P" edge interior to an already-bridged island (e.g. a bend on a multi-segment lead-in, where neither endpoint is Parking-typed and the edge isn't the bridge itself); otherwise a projected holding point there would mint an unmarked escape hatch around every filter.

  `TaxiGraph.InsertHoldingPointNodeOnEdge`'s edge scan has its own, separate guard: a fabricated bridge's network end is guaranteed never a stand, so neither endpoint is ever Parking-typed and the pre-existing "a stand endpoint" guard cannot see it. It skips `IsStandBridge` edges explicitly, or a painted holding point within range could get projected onto the guessed bridge line and pin a Progressive Taxi terminator or a named holding-point departure to fabricated geometry.
- **Taxiway exit/intersection picking uses GRAPH distance, not Euclidean.** See [RTE-15], [RTE-16]. Recorded only here: `TaxiRouter.FindNearestNodeOnTaxiwayToTarget` scores candidates by `ComputeGraphDistancesFrom(destinationId)` (a Dijkstra from the destination), and `TaxiRouter.FindBestIntersection` by that distance (by the distance along the clearance still to come where more than one taxiway follows, [RTE-46]) plus a per-call Dijkstra from the entry node. Any path forward from a dead-end must round-trip through its only neighbour, and graph distance prices that in. Original bug: KDEN gate A 60 recalc with `sequence=["M4"]` — M4's northern endpoint sits 1.56 km from the gate and the southern 2.13 km, so the Euclidean picker chose the northern one, and the unconstrained final-leg A* then walked 540 m back south on M4 and looped 2.4 km round the airport. The destination-side Dijkstra is computed once per route build in `FindConstrainedPath` and passed in (`precomputedDistFromTarget`, optional; `distFromFinalDest`), saving a Dijkstra on every taxiway-transition step. `FindNearestNodeOnTaxiwayToTarget` keeps a Euclidean last resort only when Dijkstra finds no candidate (a malformed graph where the `ComponentId` filter missed a split); `FindBestIntersection`'s -1 goes to the callers' recovery (`FindRunwayBridge`, then the shortest-path fallback).
- **Last cleared taxiway is honored as the route terminus when it branches off the destination (EIDW 28R via N2, 2026-06).** See [RTE-17] and "Last cleared taxiway honored as the hold-short terminus" above. Recorded only here: at EIDW the router log showed only 4 of 5 taxiways and no `Strict 'N2'`. In `FindConstrainedPath`, `FindNearestNodeOnTaxiwayToTarget` returns the entry (`targetNode == currentNode`) and the step would `continue`; the fix sets `lastTaxiwayTerminal`, which skips the final bypass leg. The multi-taxiway loop's last step targets `FindNodeOnTaxiwayNearestPosition` (the node nearest the destination position: EIDW N2's hold-short end at 28R) and, when that is still the entry, `FindNodeOnTaxiwayFarthestFromNode` (the node farthest from the entry in a straight line; the LFPG `…R, R1` → 26R case, 2026-06). The single-taxiway step-1 path (a lone cleared taxiway, e.g. a recalc trimmed to `R1`) picks its far end the same way (`FarEndOfLastTaxiway`), never the farthest node alone. Both run for runway destinations only (`destinationIsRunway`): a gate route still continues onto the stand through the final leg. Needs in-sim re-verification at LFPG (`…R, R1` → 26R) and EIDW, plus a normal last-taxiway clearance as a regression check.
- **Post-recalc sanity gate has TWO independent indicators.** See [RTE-18] and "Recalculation hardening" above. Recorded only here: `TaxiGuidanceManager.TryRecalculateRoute` rejects the recalculated route when (a) `newRoute.TotalDistanceMeters > oldRemaining * RECALC_LENGTH_BLOWUP_RATIO + RECALC_LENGTH_BLOWUP_PAD_M` (2× + 500 m) or (b) its first segment heads more than `RECALC_BACKWARDS_DELTA_DEG` (120°) away from the straight-line bearing from the aircraft to the destination, keeping the old route with *"Off route. Could not follow clearance. <reason>. Continuing on original route."* The previous gate fired only when the constrained search fell back to shortest path (`ConstrainedFallbackReason != null`), so a constrained search that "succeeded" with a dead-end-backtrack route slipped through (KDEN: 48 segments, ~2960 m, with ~200 m remaining). (a) catches length extremes, (b) the backtrack signature at any length; AND-ing them would let "long AND going forward" recoveries through. The thresholds are named constants near the top of the class.
- **Initial constrained loads get a sanity ADVISORY; recalc never re-applies the full original clearance.** See [RTE-19], [RTE-20] and "Recalculation hardening" above. Recorded only here: `LoadRoute` with a user taxiway sequence also computes the unconstrained shortest path and, when the constrained route exceeds `direct × CONSTRAINED_WARN_RATIO + CONSTRAINED_WARN_PAD_M` (2× + 500 m, mirroring the recalc gate), PREPENDS *"Warning: route via X is …; direct route is …. [Taxiway X is … from your position.] Check taxiway selection."* to the spoken summary. The warning goes first because the queued summary is interrupted by the first `AnnounceImmediate` tactical callout once rolling, so a warning at the end was never heard (KATL "via V" 7 km tour, 2026-06-11). The route still loads (ATC can legitimately route long); the pilot decides. Motivating defect: KIAH "via FE" — FE is a cargo-area taxiway 1.5 km away across 26R, the gate was ~600 m away, and the pilot got a silent 6,094 m tour with out-and-back loops. The advisory also QUOTES the pre-truncation `fullRouteMeters`, captured before `TruncateToHoldShort` trims the tail. EHAM 18L via A12/B/N2/cross-27/E6 (2026-06-20): N2 and E6 sit north of runway 27 while the 18L lineup is south, and the navdata had no clean E6→18L path, so the route went over 27 and reversed; the truncated 852 m sat below the threshold while the full backtrack was ~1.6 km, and the pilot got a silent 180° turn at the crossing. Truncation only ever shortens, and for a normal route `fullRouteMeters` is within ~60 m of the summary total (the hold-short trim), far inside the 500 m pad, so it adds no false positive. In the same KIAH session, re-applying the full sequence on recalc gave a 126-node loop back to FE that only the post-recalc sanity gate stopped.
- **The landing-exit plan's runway is checked against the runway actually landed on (OMDB, issue #234, PR #236).** See [EXIT-3], [EXIT-8], [EXIT-9], [EXIT-10], [EXIT-12], [ROL-1], and "Landing Exit Planner" and "Why this is safe" above. Recorded only here: a pilot who planned exit M13 against the runway box's default (OMDB 12L, the airport's first runway) and landed on **30L** gave the rollout a frame rotated 179 degrees and offset onto the other runway; on its first update (`hdgDelta=179.2deg`, `signedAlongPast=+4570ft`, `lateral=1263ft`) `pastExit` and `exitedLaterally` both read true and it handed off to `Taxiing` — no touchdown callout, no approach calls, no turn cue.

  **Identification — `Navigation/LandingRunwayMatch` (xUnit-pinned).** The runway list is the one the planner form built the graph from, captured by `SetExit`, so touchdown runs no database query. Along-track, a runway end's pavement runs from 50 m before its start (300 m for the manual landing assist's check in the flare) to 50 m past its end. Without the 3-degree window an overlapping parallel pair (LFCH 25/25L) was decided by touchdown yaw. A pavement-only test read a KDCA 04 plan landed on 01 as a match and a KPHL 17 plan landed on 27R as the reciprocal end. `IsTwin` means swapped endpoints within 30 m.

  **Re-plan — `Navigation/LandingExitReplan` (xUnit-pinned).** `Matches` runs the original flow unchanged. The comfortable lead brakes down to the exit's turn-off speed (50 kt below 45°, 20 kt at 45° or more or for an unmeasured angle) and is never less than the floor — a stated assumption, not aircraft performance. The floor, `RolloutExitGate.ExitLeadFeet` (`max(200 ft, 11 ft per kt)`), is shared with the undershoot retarget scan; offline across 408 fs2024 twin runway ends, with the floor alone a pilot braking at 2 m/s² would have heard "Missed … Retargeting …" in about a third of re-planned landings. Within a pass the order is the pilot's own taxiway (reciprocal end only), else the first usable exit at or beyond the planned exit's distance from its threshold (the pilot's braking plan), else the closest one before it; a rapid exit read from the far end is a backward hairpin, hence the 90-degree limit. Because `GetLandingExits` keeps the node nearest ITS OWN threshold, only 17% of planned exits come back with the same node; a namesake on a different runway is never preferred. `Unknown` says *"Touchdown. Runway not identified. No exit guidance this landing."* `landing_exit.log` records the verdict, the chosen exit, the rule and pass (`tier=`) that chose it, and for the pilot's own taxiway whether it matched by node or by name and how far apart.

  **One utterance.** For example *"Touchdown on runway 30L, not 12L. High-speed exit taxiway M12A in 4000 feet."*, or *"… No usable exit."* for the countdown; Ctrl+Y replays it. What a retired milestone uniquely adds — "Slow down.", the turn direction, the runway-end distance — is folded in (`Navigation/TouchdownCallout`, on the time-based supersession rule shared with the crossing decline). A landing on the planned runway speaks exactly the old sentence.

  **Position stream.** Do not start the stream on every `LandingRollout` state change: the crossing-decline loop re-enters that state about once a second.

  **Manual landing assist.** `LandingFlareAssistManager` runs the same check at flare engage and at touchdown and says so once (*"Flare guidance, runway 12R, not 12L."*, or on the rollout call after a silent flare). During a landing rollout it has no handoff speed at all since 2026-10-15: it takes turns on the tone with exit guidance by ownership ([ROL-32], **Rollout centerline tone (KSEA 16R, 2026-10-15)**), the runway-end countdown included. When taxi guidance takes over, its own sentence is the one utterance, and its tone, first audible on the next frame, the only one.
- **Landing-exit fallback when initial `LoadRoute` fails: full exit-geometry rollout, not runway-end countdown.** See [ROL-15], [ROL-9], [EXIT-9], [ROL-16], [RTE-29]. Recorded only here: when `LandingExitPlanner.ActivateGuidance` cannot route from touchdown to the chosen exit (typically a disconnected taxi graph whose exit component has no nodes near the touchdown zone), it calls `TaxiGuidanceManager.BeginLandingRolloutNoGraph(exit, runwayHeadingTrue, runway, allExits, lat, lon, settings, graph, dataProvider, icao, groundSpeedKts, correction)` to enter `LandingRollout` with the exit as the geometric target. The rollout's per-frame logic — the 1500 / 900 / 500 ft callouts, steering tone, overshoot detection, undershoot retargeting — uses exit geometry, not the route, so it works without one. At handoff (turnBegun / exitedLaterally / alignedWithExit) `UpdateLandingRollout` calls `LoadRoute` from the live position, by then in the exit's component, so the re-route succeeds and normal taxi guidance follows. **The caller hands over the graph, data provider and ICAO it routed with**, stored in `_graph`, `_dataProvider` and `_icao` for that re-route. Never go back to relying on the failed `LoadRoute` having left them there: a reachability refusal restores them (null after `StopGuidance`, or another airport's objects), which silently skipped the re-route and left *"Exit reached. Route unavailable."* A missing one is logged as a `RolloutDiag` warning but does NOT bail (callouts and tone still work; the handoff re-route will fail). The handoff-failure fallback (`!handoffRerouted && _route == null` → *"Exit reached. Route unavailable. … use the taxi planner."* + `StopGuidance`) needs `_route` null: normally `OnTakeoffAssistActiveChanged` (`MainForm.Hotkeys.cs`) stops guidance when TakeoffAssist activates at departure, but a pilot who hand-flies the departure without TakeoffAssist would carry the gate-to-runway `_route` across the flight, and on a NoGraph landing whose re-route also fails `FindNearestSegmentIndexFullRoute` would drive the steering tone against the departure airport's segments. **Runway-end countdown is the secondary fallback** (mid-rollout after the `RetargetLandingExit` cascade below; at touchdown only through `BeginRunwayEndCountdownRollout`, see the runway-check bullet above). `_activatedThisLanding` is set so the fallback is final for this landing; the planner doesn't retry on oleo bounces.

- **`RetargetLandingExit` cascades through downfield exits on `LoadRoute` failure.** See [ROL-16], [ROL-17], [ROL-23], [ROL-24] and "Retargets are one utterance" above. Recorded only here: the cascade walks `NextDownfieldExit` (the first downfield exit beyond `ROLLOUT_OVERSHOOT_FT` with `ExitAngleDegrees ≤ 90°`) and retries `LoadRoute` on each candidate; only when EVERY one has failed does it announce *"Missed X. No reachable exit remaining."* (for a too-fast call, *"Too fast for X. No reachable exit remaining."*) and call `EnterRunwayEndCountdown()`. Motivating defect: a YSSY 16R retarget where one bad `LoadRoute` (a degenerate target near the runway end) dropped straight into the runway-end countdown with good earlier exits still routable. A failed iteration never sets `_route` (it is set only after the `route == null` check). The fields `LoadRoute` overwrites at its top (e.g. `_dataProvider`, `_destinationName`, `_icao`) are overwritten again by the next candidate, and an `Earlier` stop on the planned exit restores them (`CaptureLoadRouteRollback` / `RestoreLoadRouteRollback`). **Undershoot scan minimum lead**: `Math.Max(ROLLOUT_UNDERSHOOT_MIN_LEAD_FT = 200, gs · ROLLOUT_UNDERSHOOT_LEAD_PER_KT_FT = 11)`. Previously the scan picked whatever exit was nearest within `ROLLOUT_UNDERSHOOT_RANGE_FT = 1000`, which at YSSY 16R retargeted to taxiway L just 79 ft ahead at 52 kt — impossible to make — and then cascaded to a false "no exit remaining". **Implicit coupling**: at `gs ≥ 91 kt` the floor (`91 · 11 = 1001 ft`) exceeds the 1000 ft range, so undershoot retargeting no-ops. This is intentional (90 kt is the high-speed-exit ceiling, beyond which any retarget is unsafe), the inline comment near `ROLLOUT_UNDERSHOOT_LEAD_PER_KT_FT` documents it, and both constants must stay in sync if either changes.
- **900 ft RETIL-analog callout (high-speed exits only).** See [ROL-18], [ROL-24] and "Landing Exit Planner" and "Retargets are one utterance" above. Recorded only here: `UpdateLandingRollout` speaks *"`<exit name>`, 900 feet."* between 500 and 900 ft from a high-speed exit, gated by `_rolloutApproach900Announced` and `ExitType == "High-speed"`. It is the analogue of the first Runway Exit Taxiway Indicator Light (RETIL) flash at ~984 ft: sighted pilots see the lights there, so blind pilots get the equivalent verbal cue before the 500 ft call. The 1500 ft callout's lower bound was tightened from 500 to 900 ft so the two never overlap. Normal and End exits keep only the 1500 and 500 ft calls: RETIL semantics apply to high-speed exits, and a Normal exit's 500 ft call is already sufficient. `RetargetLandingExit`'s successful candidate also resets the latch, so the new target's 900 ft call can fire, unless the retarget sentence retires it.
- **`GroundTrafficMonitor.SuppressCheck` — pluggable alert silencer.** See [TRF-1], [TRF-3], [TRF-4]. Recorded only here: `SuppressCheck` is a public `Func<bool>?` on `Services/GroundTrafficMonitor.cs`; while it returns `true` the 1 s tick resets the proximity state and requests no proximity sweep. `MainForm.InitializeManagers` wires `groundTrafficMonitor.SuppressCheck = () => GroundTrafficSuppression.Suppress(takeoffAssistManager.IsActive, taxiGuidanceManager.State, simConnectManager.LastKnownPosition?.GroundSpeedKnots);` and the exit filter from `GroundTrafficSuppression.LandingExitWarningsOnly(state, gs, taxiGuidanceManager.IsLandingExitTaxiSteering)`. On the takeoff roll the pilot's hands are full on rudder and throttle and an alert can't be acted on; with no route engaged there is no actionable context (parked at the gate, mid-config, or post-stop). KMEM 36L, 2026-09-26: the two "Slow down…" calls came moments after the handoff, and the "Stop…" that still interrupts was for the A380 near the route ahead; the first, muting version also reset the proximity state. The filter logs `ev=exit-filter start` and, with how many lines it held back, `ev=exit-filter end held=N` — never per evaluation. `SuppressCheck?.Invoke()` is safe under interleaving (C# captures the property into a local first). For new suppression contexts (e.g. flare phase, hand-fly), chain predicates rather than add boolean state to the monitor. The Alt+G summary (`AnnounceNearestTrafficSummary` → `GetNearestTrafficSummary`) runs outside the `OnTick` loop, reads the same local-filtered route context (`LocalContext`), so a leftover route at another airport never shapes it, and covers behind-arc details on demand. The forward arc is `GroundTrafficLogic.ForwardArcDeg` (±120° of the nose): behind-arc threats are not actionable by braking. A withheld Caution is recorded and a withheld Warning never is (PR #247 integration review Q5: recorded at Warning, that "Stop" was swallowed, since Warning was no longer an escalation). Awareness pings ("Delta A320, behind, 500 feet, stopped.") fire in all directions. The runway watch's own gate (`RunwayWatchSuppressCheck`) keeps it running through the line-up wait (takeoff assist active, below 30 kt); see the runway-watch entry below.
- **Ground traffic: route awareness, runway watch, queue (PR #247, reviewed 2026-09-23).** The rules are [TRF-1] to [TRF-21] (`docs/invariants/ground-traffic.md`); each sub-bullet points at them and keeps only what they do not record. Recorded only here: `GroundTrafficMonitor` (`Services/GroundTrafficMonitor.cs`) is a thin sim-facing shell: it takes a `GroundTrafficRouteContext` snapshot from `TaxiGuidanceManager.GetGroundTrafficContext()` (wired as `RouteContextProvider` in `MainForm.InitializeManagers`) and the tracked AI/multiplayer traffic, calls pure, characterization-tested units (`GroundTrafficLogic`, split by area into `.Geometry.cs`/`.Runway.cs`/`.Queue.cs`/`.Motion.cs`/`.Names.cs`/`.Proximity.cs`; `RunwayWatchScopes`; `RunwayWatchLinger`; `QueueMovementPolicy`; `TrafficSpeechPolicy`), then speaks and logs the result. A max-effort review of the original PR found roughly 30 defects concentrated here (the runway watch was silent where it mattered most, several statements were wrong, and callouts cut each other off). The PR author's own fixes from simulating traffic around real taxi routes (9190e869) are merged on top: his departure-queue fix was already here (the route-end conversion, [TRF-2]); his other three (a PARKED aircraft is a route threat only near the route or very close, only the FIRST aircraft on the route ahead is called, moving away is judged from motion as well as distance) are in [TRF-4]. Review labels for [TRF-4]'s rules: PR #247 integration review Q2 (a "Stop" withheld while traffic pulls away is held), Q3 (only traffic OCCUPYING the route can be the first), Q4 (a pilot rolling at parked traffic ahead is swept every second), Q5 (a Warning withheld outside the forward arc is never recorded); integration follow-up R1 (`StopHoldFloorFt`), R2 (the readiness re-arm on resume, [TRF-8]) and R3 (only a STRICTLY more urgent interrupt cuts another off), refined by focused re-review I1.
  - **The route context** (`GroundTrafficRouteContext`, `Services/TaxiGuidanceManager.TrafficContext.cs`): see [TRF-6] (the held runway), [TRF-2] (`RouteEndMetres` is measured from the current segment's start; subtract the aircraft's own route position, `ownRouteM`, first), [TRF-5] (`AllowsQueuePrompt`) and [TRF-3] (`LandingRunway`). Recorded only here: it also carries the airport's runway centrelines and ICAO, the taxi state, the Progressive-hold runway (`ProgressiveHoldRunway()`, resolved fresh on every call, never cached), the destination label and `IsRunwayDestination`. `IsQueueRoute` = a runway destination or a Progressive leg with a resolvable hold runway, true for the WHOLE leg, not only at the hold; `AllowsQueuePrompt` = Taxiing on a route the aircraft has joined (`_hasJoinedRoute`); `IsLandingExit` feeds the watch's Vacating mode; `LandingRunway` is the rollout runway's `Runway.RunwayID`, set by the rollout entries and cleared only by `StopGuidance`, never by `LoadRoute`, null off a landing-exit route. `RouteAhead` starts at the CURRENT segment's `FromNode`, capped at `RouteAheadMaxMetres` = 3 km (as far as the queue scans, `GroundTrafficLogic.QueueScanM`; 2.5 km until 2026-11-30), and `RouteEndMetres` is null whenever that cap cut the walk short. The whole snapshot is null with no route loaded, no graph, or `TaxiGuidanceState.Inactive`.
  - **The runway watch's scope** (`RunwayWatchScopes.Resolve`): see [TRF-3] (its sources, `RunwayKey`, `RunwayWatch.Key`/`IdentityKey`; the runways under the aircraft, `RunwaysUnder`, widen the scanned list `RunwayWatch.Runways` and set the mode by rank but never change the key; a local context's own runway list) and [TRF-6] (`_heldRunwayLabel`, never assigned). Recorded only here: a designator with no centreline in the current runway list is dropped, never watched; `RunwaysUnder` contributes in any state (a crossing in progress, backtracking, stopped after landing); the spoken `Designator` still names the end the pilot is on. The Progressive hold comes from `Navigation/ProgressiveHoldRunwayResolver`: a "hold short of runway X" terminator takes X outright; a named-holding-point terminator takes the runway from the resolved node's own `HoldShortName` via `ExtractRunwayDesignators` (Build already labelled every hold node) UNLESS the node's kind is "intermediate", which never names a runway even with a label (an unconditional fallback once turned intermediate holds on parallel taxiways into runway holds); only a node of kind "runway"/"ils" with no named designator falls back to `TaxiGraph.MatchHoldShortRunwayName` at `TaxiGraph.HOLDSHORT_RUNWAY_MATCH_M` = 150 m ([HLD-1]). At EGLL that resolves A1 (139 m from the 27R centreline) and A4 (138 m) but not A3 (158 m) or A2 (186 m): CAT III holds sit further back and are labelled instead by Build's own nearest-runway-start fallback, which `ExtractRunwayDesignators` reads first.
  - **The crossing linger** (`RunwayWatchLinger`): see [TRF-7]. Recorded only here: a linger only BEGINS beside its own runway (`CanBegin`: within `MaxStartLateralM` = 250 m of the centreline and `MaxStartOutsideAlongM` = 150 m of the runway's along-track extent; a watch lost far from the runway was never a crossing). `RunwayWatchLinger.Evaluate` releases it as `ClearFarSide` (the lateral offset's sign flipped from where the linger began AND beyond half-width + `FarSideClearMarginM`, 60 m), `TurnedAway` (no flip, offset past the start value + `TurnAwayMarginM`, 30 m) or `TimedOut` (`MaxLingerSeconds`, 60 s); any active resolution replaces it at once. A normal crossing logs, in order: `ev=watch linger key=… lateral=…` (between the hold line and the pavement), `ev=watch linger-end key=… reason=resumed`, `ev=watch mode key=… mode=OnRunway` (then `ev=watch status-rearmed key=… reason=entered-runway` when that linger, the hold's release, began within `RearmAfterHoldWindowMs` (10 s) of the hold's first status being handed over, [TRF-10]); at the far edge a second `ev=watch linger key=… lateral=…` and `ev=watch mode key=… mode=Holding`, ended `ev=watch linger-end key=… reason=turned-away` (the far edge is now the side that linger STARTED on), then `ev=watch stop key=…`. Every end reason the code logs (`ev=watch linger-end key=… reason=…`): `resumed` (an active watch, same key), `new-watch` (another key), `no-watch` (the previous watch is no longer a single-runway watch), `no-runway` (the runway list has no centreline for it), `clear`, `turned-away`, `timeout`, `gate` (the watch gate closed), `airport-change` (another airport's runways were cached) and `runways-cleared` (a database switch, `ClearRunwayCache`).
  - **An airport change or a database switch ends the watch and any linger:** see [TRF-3] and [TRF-8] (a local context's own runway list, even an empty one; `RunwaySupplier` only with no local context; either change ends a suspended watch), [SUR-15] (`RefreshDatabaseProvider`, in `MainForm.AircraftSwitch.cs`, calls `ClearRunwayCache`) and [EXIT-11] (the same switch clears the landing-exit plan and disarms the flare assist, for the same reason: the two databases can name and place the same airport's runways differently). Recorded only here: the monitor caches ONE runway list at a time (`_cachedRunways`/`_cachedRunwaysIcao`); `RunwaySupplier` builds its runway-only `TaxiGraph.Build` from `IAirportDataProvider.GetRunwayStarts`/`GetRunways`, cached per ICAO so an airport the database lacks is not re-queried every tick. Loading a DIFFERENT airport's runways ends the watch, a suspended one too, and its linger (`ev=watch stop key=…`, `ev=watch linger-end key=… reason=airport-change`); `ClearRunwayCache` ends the linger at once (`reason=runways-cleared`) and forgets which airport the cache held, so the next runway load counts as an airport change and ends the watch the same way. Neither is silent: the next route or takeoff-assist runway reloads the runways, and the watch that starts on them speaks its own first status.
  - **The first status** is ALWAYS spoken, waits for an aircraft in the flare (`RunwayTrafficKind.LandingPending`) and for a sweep requested after the watch started: see [TRF-3]. Recorded only here: the deferral is `FIRST_STATUS_MAX_DEFER_MS` (3 s), past which the status goes out with whatever is known; without the sweep wait (on `_watchStartedUtc`) it would answer "no traffic on final" from a sweep whose intake had not yet widened to keep airborne traffic in view.
  - **The interrupt rule and the first-status re-arm** (`RunwayWatch.RunwayEventsInterrupt`, `RunwayWatchScopes.ShouldRearmOnModeChange`): see [TRF-3], [TRF-10] and [TRF-4] (a withheld runway event is never queued, focused re-review I1). Recorded only here: `Vacating` recognises `LandingRunway` by either end's name (by key), its hold-down to 1 kt applies to THAT SAME runway only, never leaking onto a different runway entered right after the exit, and with no `LandingRunway` nothing is `Vacating`. The `AnnounceImmediate` that cuts a queued hold status off is "Continuing.", "Entering Runway 27L…" or the backtrack instruction. [TRF-10]'s 11–15 s from Continue to `OnRunway` comes from hold lines sitting a median 64 m from the runway edge, measured over 1,926 fs2024 hold-short nodes. The release time outlives the linger's `reason=resumed` end at the runway entry, so the re-arm check at that change still reads it; the case [TRF-10]'s drop guards is a route re-planned to depart from the runway it was crossing. The re-arm logs `ev=watch status-rearmed key=… reason=entered-runway` (from `Holding`) or `reason=stopped-on-runway` (from `Vacating`), and the re-armed status waits for an aircraft in the flare like any first status.
  - **The watch's own gate** (`GroundTrafficSuppression.SuppressRunwayWatch`): see [TRF-3] (with takeoff assist on, the watch is cut at `RunwayWatchTakeoffCutoffKts` (30 kt) or more, or at an UNKNOWN speed, which counts as rolling), [TRF-1] (outside takeoff assist it is exactly `Suppress`'s rule; the fast landing exit filters speech and never suspends the watch) and [TRF-8] (a closing gate SUSPENDS the watch for `WatchResumeGraceMs`, and only `_watchStartedUtc` is re-armed on resume, by `SetWatch`'s resume branch, PR #247 integration follow-up R2). Recorded only here: the 15 s grace is inclusive and checked at the start of every tick; `ev=watch suspend key=…` is logged once; a suspended watch keeps its known occupants and finals and its first-status state; in a landing rollout the gate follows `Suppress`'s rolling line (`RolloutExitGate.NoExitStoppedGroundSpeedKts`, 3 kt); the linger is still cleared the moment the gate closes (`reason=gate`). `EvaluateRunwayWatch`'s readiness check and the Alt+G summary's both read `_watchStartedUtc`, so the R2 re-arm covers both.
  - **Attribution and classification** (`GroundTrafficLogic.ClassifyAgainstRunway(s)`, `Services/GroundTrafficLogic.Runway.cs`): see [TRF-3] (best fit among ALL runways; the 300 m + 12 % cone against 1,228 fs2024 parallel-runway pairs; `Landing` only with a KNOWN climb ≤ `LandingMaxClimbFpm` (300 fpm) and no ground contact within `LandingGroundMemorySec` (60 s)). Recorded only here: on the ground an aircraft is reported against every runway whose pavement contains it (an intersection is on both); airborne it goes to AT MOST ONE runway, the on-final/landing/landing-pending fix with the smallest lateral offset, ties broken by the smaller heading error (tested against the watched runway alone, a 28R arrival would announce as on final to 28L). Over the pavement means within the runway's along-track extent, inside half-width + 60 m laterally, no more than 300 ft above field elevation and heading aligned with either end within 30°; an unknown climb there (the aircraft's very first sample) is `RunwayTrafficKind.LandingPending`, never `Landing`. Off the pavement only ON FINAL remains, ruled out by a KNOWN climb above the limit; an unknown one does not rule it out (far out, a sample of delay costs nothing).
  - **"No traffic seen", never "clear"; known traffic, the emptying callout and the purge:** see [TRF-3] and [TRF-9] (`KnownAbsenceGraceMs`, 3 s; records by `WatchedRunway.Key` in separate occupant and final maps, PR #247 re-review M1; the per-runway emptying line, M2; the silent `IdsOutOfScope` purge, run after the scan refresh, B5 follow-up K3 and re-review follow-up). Recorded only here: the status says "Runway 27: no traffic seen on the runway or on final." (or the two clauses separately) and the emptying callout "Runway 27: no traffic seen on the runway now.", adding "Traffic still on final." only when that runway has a final; "clear" is ATC's word, and the sim's traffic list is not everything. The grace absorbs one-sample flickers (a climb-rate sample just over the line, an on-ground flag blip). The emptying line names the runway by the designator the watch uses for it now; a runway due its line that the watch is not scanning at that moment has no designator to be named by, so its line waits until it is scanned again.
  - **Sweeps:** see [TRF-3], [TRF-11] and [SIM-6] (the monitor's own rotating ids, `REQUEST_GROUND_TRAFFIC` 600–607, `GroundTrafficRequestIdCount` = 8 in `docs/architecture.md`'s request-id map; only the outstanding id counts; one sweep outstanding at a time). Recorded only here: completion comes through `GroundTrafficSweepCompleted`, never TCAS's `AiTrafficSweepCompleted` or a `REQUEST_AI_TRAFFIC` sweep, so a busy TCAS window can no longer be credited to the monitor or vice versa; a late, abandoned completion logs `ev=sweep stale id=…`; a sweep older than `SWEEP_STALE_MS` (3 s) is treated as lost and a fresh one re-issued under the next id in the rotation. The radius is `GroundTrafficLogic.SweepRadiusMeters`, just past what the intake keeps (a runway watch: 16,612 m; a queue scan: 2,000 m; otherwise 1,000 m), so the sweep always completes (the own aircraft is always inside it) without sweeping the whole 150 nm TCAS picture every second.
  - **Known limitations:**
    - A queued line's one-shot latch commits when the line is HANDED to the announcer, not when it is voiced, and the critical-only re-arm covers the watch's FIRST status only: see [TRF-4] and [TRF-3] (and [TRF-4] for why no interrupt is moved into this residual). Recorded only here: `TrafficCallout.OnEmitted` runs from `Speak` just before `Announce`; every queued line a later `AnnounceImmediate` drops unheard is an accepted residual, the same shape as the "two announcements stomp each other" pattern documented throughout this file.
    - Switching takeoff assist OFF while lined up closes the watch gate: taxi guidance has already stopped, so `SuppressRunwayWatch` falls through to `Suppress`, which silences an inactive taxi guidance. Nothing is watched from then on (the watch is suspended, then ends after the grace). This case is outside the owner's decision for the line-up wait.
    - A STAGED hold covering two runways does not linger after Continue (multi-runway watches never linger), so each runway, once the aircraft is on its pavement, starts its own watch with its own first status.
  - **Route-aware alerts and converging:** see [TRF-4] (only the FIRST aircraft OCCUPYING the route ahead, `GroundTrafficLogic.OccupiesRoute`, is called; one more than 10 m further along is queued behind it, `IsQueuedBehindFirst`, and keeps only "Stop", `WithholdsZoneBehindFirst`; head-on traffic is never queued behind it; `IsRouteThreat`; a parked aircraft off the route earns only "Stop" inside 250 ft, brought on time by `NeedsFastPoll`; converging needs the forward arc or a moving pilot). Recorded only here: "on your route" ("Delta A320 on your route, taxiway B, 800 feet ahead, coming toward you.") is for traffic within `ON_ROUTE_LATERAL_M` (30 m) of the route ahead and `ROUTE_ALERT_MIN_AHEAD_M`–`ROUTE_ALERT_MAX_AHEAD_M` (15–600 m) along it, once per episode, never while it pulls away (moving along the route and faster than the pilot by 3 kt) and, unless it is coming toward the pilot, only while the pilot rolls at `SLOW_DOWN_GS_KTS` (2 kt) or more; it re-arms once the traffic drifts more than `OFF_ROUTE_REARM_M` (50 m) off the route or falls behind the aircraft. The first is `FirstOnRouteAheadM`, the gap `QueuedBehindFirstGapM` (10 m), and two aircraft within 10 m of each other along the route are both first; a three-aircraft queue used to be announced as three "on your route" calls, then three "Slow down"s. Before Q3 a crossing aircraft inside the 30 m band, as the first, hid the aircraft stopped on the route beyond it (no "on your route", no "Slow down", only "Stop") and held head-on traffic's "coming toward you" back from 1,100 to 500 feet, about 15 s in the reviewer's run. Converging needs the traffic OFF the route ahead, so it never sees an aircraft queued behind the first. `IsRouteThreat`'s numbers: within `NEAR_ROUTE_M` (60 m) of the route ahead, inside the fixed `WARNING_FT` (250 ft), or MOVING at `MovingTrafficKts` (3 kt) or more with a predicted closest approach under `ThreatDcpaM` (60 m) within `ThreatMaxTcpaSec` (30 s); the parked closest-approach threat it dropped said "Slow down, … ahead, 160 metres" for aircraft parked 100 m beside the route. A pilot who misses a bend and rolls straight at a parked aircraft hears an Awareness ping, then "Stop", nothing between; with the 1 s sweep that "Stop" comes within one second's travel of the 250 ft line ("250 feet" in the same run). More than `OWN_ROUTE_MAX_LATERAL_M` (40 m) off the route the route maths stop and the distance-only zones, "Slow down" included, resume; otherwise a zone that is no threat drops to an Awareness-worded ping that can still escalate later (the same downgrade a Caution zone gets whenever the pilot is below `SLOW_DOWN_GS_KTS`); with no route context at all it is the old distance-only behaviour. Converging is the closest point of approach from both aircraft's headings and speeds, the target moving at ≥ `MovingTrafficKts` (3 kt), predicted within `CONFLICT_DCPA_M` (45 m) in `CONFLICT_MIN_TCPA_S`–`CONFLICT_MAX_TCPA_S` (5–40 s): one "… converging from the left, about 20 seconds." per episode, only when `GroundTrafficLogic.ConvergingAllowed`: within the forward arc (±120°) or with the pilot moving at `ConvergingOwnMovingKts` (3 kt) or more, since a stopped pilot cannot act on traffic closing from behind, which in a queue is every aircraft joining it.
  - **The motion model** (`GroundTrafficLogic.Motion.cs`): [TRF-2] states the outcome (a pushback reads by its track). Recorded only here: `EffectiveDirection` uses the nose heading unless a short position history shows the aircraft moving tail-first: `AddToHistory` keeps each aircraft's last `TrackHistorySeconds` (10 s, capped at `TrackHistoryMax` = 12 samples), `TrackAnchor` picks the newest sample at least `ReversingMinMoveM` (3 m) away and no more than `ReversingMaxGapSec` (5 s) older than the current position, and a track more than `ReversingAngleDeg` (120°) from the nose is used instead. One previous sample is not enough at the 1 s cadence (a 2–4 kt pushback covers only 1–2 m per second, under the 3 m threshold); without this a pushback toward the pilot reads as "same direction" and its predicted closest approach lands back inside the stand. The same effective direction feeds `ClassifyMotion` (the spoken "same direction"/"head-on"/"opposite direction"/"crossing left to right"/"crossing right to left"), the queue's alignment test and `ClassifyAlongRoute`, which describes motion relative to the ROUTE LEG the aircraft occupies: Stopped (below 2 kt), Along (within 45° of the leg's direction), Toward (within 45° of the reverse; "coming toward you" is never simply "opposite to my heading") or Crossing.
  - **Names** (`GroundTrafficLogic.Names.cs`), recorded only here: every callout names the aircraft the way ATC would (`SpokenName`): "Delta A320" when the airline is known, else "DAL 123, A320" (spaced callsign + type), else the type alone, else "traffic". The Alt+G summary appends the spaced callsign even when the airline named the aircraft (`SpokenNameWithCallsign`, "Delta A320, DAL 1234"): at a hub several "Delta A320"s are otherwise indistinguishable, and ATC addresses them by callsign; callouts keep the short form. Callsigns are spaced by the ONE shared formatter (`SpokenCallsign`, `^([A-Z]{2,4})(\d{1,5}[A-Z]{0,2})$`, "DAL123" → "DAL 123"); `TcasForm.FormatCallsign` delegates to it (previously its own, slightly different copy), though TCAS keeps its contract of returning a null/blank callsign unchanged rather than "". A name built before the VATSIM type lookup resolves (it loads lazily, so the first lookup for a new callsign is often empty) is rebuilt the first time a type becomes known (`NameNeedsRefresh`).
  - **The departure queue** (`GroundTrafficLogic.Queue.cs`, `EvaluateQueuePosition`): see [TRF-2] (`QualifiesForQueue`: on the route ≤ `QueueLateralMaxM` 30 m, ≤ `QueueTrafficMaxGs` 6 kt, within `QueueAlignMaxDeg` ±35° by effective direction; the contiguous line, `QueueAheadOf`, 250 m; `ReadQueue`'s wording, 150 m from the route end, both distances from the aircraft; on a queue route the intake, `KeepInIntake`, keeps ground traffic out to `QueueScanM` at taxi speed). Recorded only here: a qualifying aircraft is also between `QueueMinAheadM` (10 m) and `QueueScanM` (1,500 m) ahead; at a busy field that window can hold two separate lines. A second group past the gap adds "More traffic holding further ahead.", never once the pilot IS at the runway hold (anything further ahead there belongs to the runway watch). A reading must repeat over `QUEUE_CONFIRM_EVALS` (2) sweeps and speaks only on a change of position ("Number 3 in the departure queue.", or "First in the departure queue." once the pilot had been further back). Without the queue-route intake the queue could not see past the ordinary `TrackRangeFt` (2,000 ft) proximity range while stopped well back from the hold. EGLL 27R, fed by A1/A2/A3 as three separate full-length holding points with Tower re-sequencing between them, needs no special case: the queue counts only aircraft within `QueueLateralMaxM` of the pilot's OWN route ahead, so a lane the pilot is not routed down is already excluded, and an aircraft ahead that peels off to another holding point simply stops qualifying; nothing here follows another aircraft, which EGLL's own vMATS forbids inside the runway holding area for exactly that reason.
  - **Queue moving and "Move up"** (`Services/QueueMovementPolicy.cs`): see [TRF-5]. Recorded only here: the departure latches (`Step`) once the nearest aircraft directly ahead within the queue cone (`IsInQueueCone`) that was seen stopped is seen rolling (≥ `QueueMovingGs`, 2 kt) or opening the gap it sat in by `QueueGapOpenedFt` (60 ft) while itself moving at ≥ `QueueCreepGs` (1 kt; the pilot's own pushback must not count as the gap opening), and stays `Departed` until the call is spoken, it leaves the cone, or the pilot taxis faster than `OwnQueueGsKts` (5 kt). The monitor remembers the departed leader's object id while the nudge is armed. "Move up" constants: `NudgeStoppedOwnGsKts` (1 kt), `NudgeMinGapFt` (250 ft), `NudgeMax` (3), `NudgeIntervalMs` (20 s), `NudgeResetOwnGsKts` (2 kt). Its text names the nearest aircraft ahead ("Move up. 400 feet to the traffic ahead."), and says "Move up. The traffic ahead has taxied on." only when nothing at all is ahead. With no route to judge by it arms once the gap has grown more than 10 ft; it also disarms the moment the context stops allowing the prompt.
  - **Speech** (`Services/TrafficSpeechPolicy.cs`): see [TRF-4] (who interrupts, `InterruptProtectMs`, R3 and I1; `AlertLineSpacingMs`; latches in `OnEmitted`; the escalation rules, `EscalationRepeatWindowMs`, `EscalationReclosureFt`, `ZoneToRecordWhenWithheld`; moving away by rate or motion; the held "Stop", `HeldStopReleaseClosingMps`, `GroundTrafficLogic.LeadRateMps`, `GroundTrafficLogic.StopHoldFloorFt`; 05e5d3ea). Recorded only here: the queued kinds are Converging, on-route, Awareness, queue-moving, Move-up and the informational runway/queue lines; a candidate not chosen stays unlatched and is re-evaluated next time; while the announcer is suppressed (the aircraft-switch grace window) only an interrupt is planned. The I1 failure included a second "Stop" cut off two seconds later by a "Slow down". The rate test (`IsMovingAway`) replaced a fixed per-evaluation threshold that got three times stricter once polling sped up to 1 s; `IsOpeningByMotion` uses `MovingAwayMinOpeningMps` (1 m/s, about 2 kt) on `OpeningSpeedMps`, from the same effective direction of travel the closest approach uses, and `IsLeadGrowing` compares the lead at the previous evaluation, kept only while the aircraft was on the route ahead and only between 0.2 s and 10 s old. The per-aircraft latch is `StopHeldAfterMovingAway`; `StopHoldFloorFt` is sized like the zone thresholds themselves, roughly two widebodies' combined half-length. Only the moving-away branch releases the hold on a zone below Warning; two earlier checks withhold a zone first (traffic queued behind the first aircraft on the route, and a Caution or Warning outside the forward arc), record Caution or lower and leave the hold set, so a Warning re-entry after them stays withheld, bounded by the same releases (PR #247 focused re-review M3). The traffic leaving the Awareness distance or the tracking range, and the proximity gate closing, release it too. The leader that pulled away and stopped again ahead with no "Stop" on the rate test alone is the integration review's P1.
  - **Polling:** see [TRF-4] (`NeedsFastPoll`'s rolling case, PR #247 integration review Q4). Recorded only here: the monitor ticks every `POLL_INTERVAL_MS` (1 s) and requests a sweep every tick while it can change an answer (`NeedsFastPoll`: a runway watch active, moving ground traffic within `FastPollRangeFt` (1,500 ft), the pilot stopped or creeping in a queue with traffic in the queue cone ahead, or the pilot rolling at `FastPollOwnRollingKts` (3 kt) or more with any ground aircraft, parked included, within ±30° of the nose and inside `CAUTION_FT` plus the evaluation's own speed lead, `ZoneLeadFt`), otherwise every `SLOW_POLL_EVERY_TICKS` (3rd) tick; parked traffic beside or behind the pilot, or further ahead, never forces the fast cadence. `ev=sweep radius=…` logs only on a radius change.
  - **Headless harness** (from the PR author's 9190e869, ported onto the reviewed monitor): see [TRF-11] and [TRF-4] (`IGroundTrafficSimSource`, `TickForHarness`, the injected clock `_utcNow`, a fake sweep answered only after its request returns; which protections have a test of their own). Recorded only here: `Services/GroundTrafficSimSource.cs` holds exactly the eight members the monitor uses from `SimConnectManager` (connected, on-ground, last position, the two position requests, `RequestGroundTrafficData` returning the sweep's request id, `AiTrafficReceived`, `GroundTrafficSweepCompleted`); the public constructor wraps `SimConnectManager` in `SimConnectGroundTrafficSource`, a pass-through, and the internal one starts no WinForms timers. `tests/MSFSBlindAssist.Tests/GroundTrafficMonitorHarness.cs` answers a sweep with its entries, then the completion under the sweep's own id (or either on its own), captures speech through `ScreenReaderAnnouncer`'s virtual announce methods (`GroundTrafficHarness.Transcript`, "t=N [INT] text") and advances the clock one second per tick; on a real clock the author's queue test passed on this monitor with the defect still present. `GroundTrafficMonitorHeadlessTests` hold the author's four fixes and his "Stop" guard, plus two fast-landing-exit tests ([TRF-1]); `GroundTrafficMonitorRuleTests` pin, besides the protections [TRF-4] lists: a landing aircraft announced once; the three S7 channel tests (a first status and a new short final from sweeps requested at the hold interrupt once the pilot is on the runway; a new short final from a sweep requested while stopped after landing is queued once the pilot is vacating); "Stop" never withheld on a first Warning, after a "Slow down" inside the repeat window and while the announcer is suppressed; the aircraft queued behind the first, whose "Stop" is withheld through the first one's `InterruptProtectMs` window and interrupts 3 s later at that test's 1 s sweeps (PR #247 integration follow-up R3, M2 concern 1 / review scenario P6); the two I1 probes; the R1 floor; an aircraft crossing the route that does not hide the stopped one beyond it, and head-on traffic beyond a crossing aircraft or beyond a real first (the integration review's P3 and P4, asserted line by line against the transcripts the monitor gave before the first-on-the-route rule was ported); the leader that pulls away and stops; the queue hop (P1); following a departing leader (P2); a leader that slows to 4 kt; the missed bend toward a parked aircraft (P5); very close traffic behind a pilot who turns to face it. They cannot reach real SimConnect timing, the screen reader itself, or MainForm's wiring (the gates, the route context, the takeoff-assist runway): those still need the sim.
  - **Distances are gaps between outlines** (`GroundTrafficLogic.Hull.cs`, `GroundTrafficModelReader`, `GroundTrafficModelCatalog`, `GroundTrafficAircraftSizes`): see [TRF-12] and "Ground traffic distances are gaps between outlines" below. Recorded only here: `ev=size id=… src=Model|Table|WingSpan|Default icao=… nose=… tail=… halfSpan=… title=…` is logged when an aircraft's hull is first resolved and again when its model has been measured, `ev=own-size` likewise for the pilot's aircraft, and `ev=model-index titles=… ms=…` / `ev=model title=… result=measured|unreadable|no-model-file|not-installed` by the catalog's background thread.
  - **Diagnostics** (`ground_traffic.log`, change-only, never per tick), recorded only here: `ev=gate proximity=on|off watch=on|off reason=disconnected|airborne|suppressed|none` · `ev=context dropped reason=not-local icao=…` (the route context belongs to another airport) · `ev=runways source=supplier icao=… count=…` (a takeoff-wait runway list loaded with no taxi route; a Warn-level line with `count=0 error="…"` on failure) · `ev=watch start key=… des=… mode=…` / `ev=watch stop key=…` (a suspended one included) / `ev=watch suspend key=…` / `ev=watch resume key=…` / `ev=watch mode key=… mode=…` / `ev=watch status-spoken key=…` / `ev=watch status-rearmed key=… reason=entered-runway|stopped-on-runway` / `ev=watch first-status-deferred key=… pending=…` / `ev=watch linger key=… lateral=…` / `ev=watch linger-end key=… reason=resumed|new-watch|no-watch|no-runway|clear|turned-away|timeout|gate|airport-change|runways-cleared` · `ev=runway id=… name="…" kind=OnRunway|OnFinal|Landing|LandingPending rwy=… nm=…` (per aircraft, on a change of kind or runway) · `ev=queue pos=… atHold=… more=… end=…` · `ev=nudge armed` / `ev=nudge reset reason=gate|disarmed` · `ev=sweep radius=…` / `ev=sweep stale id=…` · `ev=stop-hold id=… name="…" state=on distFt=…` / `ev=stop-hold id=… name="…" state=off reason=stopped|closing|close|zone|far|gate` (per aircraft; `close` is the R1 floor) · `ev=exit-filter start` / `ev=exit-filter end held=…` (the fast landing exit's speech filter, [TRF-1]) · `ev=speak kind=… interrupt=0|1 text="…"` (every line actually handed to the announcer) · `ev=data-quality id=… name="…" reportedGs=… derivedGs=… onGround=…` (once per aircraft, when its reported ground speed disagrees with its position-derived speed by more than 5 kt on three consecutive samples: the SayIntentions-injected-traffic check). A route-context read that throws is logged at Debug ("Route context error: …") and never crashes the tick; an evaluation that throws (on a sweep's completion) is logged at Warn ("Evaluate error: …") and produces nothing.
- **`TaxiAssistForm` aircraft-position freshness.** See [RTE-21], and "Taxi Assist Form (route entry)" above. Recorded only here: the refresh writes `_aircraftLat/Lon/Heading`; the form's `_simConnectManager` is optional (null for callers that don't have one) but MainForm always passes it; `LastKnownPosition` is written by every position-bearing SimConnect path (visual guidance, hand-fly, etc.), so it is there even before the taxi-specific position monitor is active, though it is a cache that can be stale ([EXIT-1], [SUR-16]).
- **Heading-independent start-node selection when a taxiway sequence is given.** See [RTE-23], and "Pavement lead-in onto the first cleared taxiway" above. Recorded only here: post-pushback the aircraft can point 180° away from the first taxiway (pushed to face NE, cleared route running SW), so the heading-aware `FindNearestNodeInDirection` would pick an apron node "ahead", the approach segments would diverge from the heading and the off-route detector would fire on the first taxi frame. Snapping to the requested first taxiway (today `SelectFirstTaxiwayEntry`: `FindNearestNodeOnTaxiway`, then that taxiway's entries ranked by graph distance) honours the clearance whatever the pushback orientation; the pilot turns after pushback and the tone guides them onto the first segment. The heading-aware picker is the fallback only when no node on the first cleared taxiway is nearby.
- **ILS spatial+heading fallback for orphaned fs2024 rows.** See [EFB-9], [EFB-10]. Recorded only here: an orphan's `loc_airport_ident`, `loc_runway_name` and `loc_runway_end_id` are all NULL/empty while the row itself (ident, frequency, location, heading) is correct; KPHX, KORD and several other major airports are affected (KPHX has 5, including 07R); fs2020 has zero, so the fallback is a no-op there, and for fs2024 it re-links the orphans at query time with no navdata rebuild. `LittleNavMapProvider.GetILSForRunway` tries the direct `loc_airport_ident = ICAO AND loc_runway_name = name` query first; on a miss `GetILSForRunwayFallback` takes the unlinked rows within a 0.1° (~11 km) bounding box of the airport and hands them, with the airport's runway ends, to `OrphanIlsMatcher`, which keeps a localizer within ±5° of the runway heading (±180° wrap) before the centerline and mutual-best tests. The range rule failed because a parallel's antenna is only ~1-2 km away laterally against ~3 km along track: at KATL (five parallels, all ~090/270) it also gave 27L and 27R 26L's 108.70, and its 46 whole-database mis-assignments include LIMC, EDDT, KPHX, KDTW, LEZG, OEKF…. Cross-track separates them by ~two orders of magnitude (KATL: the right localizer 0.1-3.4 m off centerline, the nearest wrong one 305 m), and the sweep drops to 6 residuals, all stale ILS `name` labels rather than mis-assignments (ENSB's runway ends are name-swapped relative to their headings; FNLF/VAFA/ZKWS were renamed for magnetic drift). A wrong frequency is worse than none because the pilot would tune and fly the localizer for the runway beside them; the 300 m backstop also refuses KDTW's 1,901 m and ZLLL's 2,229 m. The fallback is wired into both ILS paths — `GetILSForRunway` (the ILS-guidance lookup) and `CreateRunwayFromReader` (which sets `Runway.ILSFreq/ILSHeading` from `runway_end.ils_ident`, also empty for KPHX 07R in fs2024) — and `ReadILSFromReader` is shared by the fast and fallback paths so the projection stays consistent. The EFB Airport-Lookup runway-info box (`ElectronicFlightBagForm.GetRunwayDetailedInfo`) once ran its own `SELECT * FROM ils WHERE ident=@IlsIdent LIMIT 1`, not airport-scoped, so for an ident shared across airports it showed another airport's ILS freq/heading/GS (ENSD 26 → DAUA 04); it now accepts only rows scoped to this airport (exact airport+runway preferred, then same-airport) and otherwise falls through to `GetILSForRunway` — with ~200 orphans and 498 shared idents an unscoped tie can surface a foreign row (live fs2024 cases: OMAM 31R, UIIR 32, DNMN 05, WSAT 36). Its ILS block was also gated only on `runway_end.ils_ident`, so orphan runways (KPHX 07R) showed "No ILS available"; the else-branch now falls back to `GetILSForRunway`.
- **DB operational-flag filtering — broad scenery compatibility.** `Database/Models/Runway.cs` has `IsClosed`, `IsLanding`, `IsTakeoff` flags (defaults: open / can-land / can-takeoff — PERMISSIVE). Read from `runway_end.has_closed_markings` / `is_landing` / `is_takeoff` via `LittleNavMapProvider.SafeReadBool(reader, columnName, defaultValue)` — handles missing column / NULL / int-as-bool gracefully. **TaxiAssistForm filters its destination dropdown to `!IsClosed`, and LandingExitForm filters its runway list to `!IsClosed` too.** Neither filters by `IsTakeoff` or `IsLanding`: TaxiAssistForm intentionally does NOT filter by `IsTakeoff` — some third-party sceneries incorrectly mark runways with `is_takeoff=false` (a Navigraph/scenery data quality issue, not a real-world status), which caused those runways to vanish from the taxi-destination dropdown despite being perfectly usable for departure. LandingExitForm likewise does NOT filter by `IsLanding`: `IsLanding=false` only means the navdata publishes no instrument approach, and ATC can still assign the runway for landing (EIDW 10R); the touchdown runway match (`LandingRunwayMatch.IsLandable`, [EXIT-3]) does not consult it either. Sparse DBs (most navdatareader builds) populate every row permissively → no behavior change. Rich DBs (third-party scenery, some Navigraph merges) → automatic filtering by `IsClosed` only, on both forms. When adding new DB-backed fields that may not exist on every build, ALWAYS use `SafeReadBool` (or a similar safe-read helper) with a permissive default — do NOT use `Convert.ToInt32(reader["col"])` directly.
- **The pilot's runway hold shorts (the per-row "Hold short of runway" picker until the step list of 2026-11; now Hold short of runway steps)** See [HLD-5], and "Runway crossings and entries" (The pilot's own runway holds) and "Taxi Assist Form (route entry)" above. Recorded only here: `TaxiGuidanceManager.LoadRoute` takes the picks as `userRunwayHoldShorts`, a list of (taxiway-sequence index of the Via step before it, -1 for none → `Navigation.RunwayHoldPick`: the runway designator and, since 2026-11-27, the step's At place, which then decides the crossing, see "A pick with a place" above) pairs, any number per index (a `Dictionary<int, string>`, one per row, until 2026-11; a runway string until 2026-11-27); a pick resolves to a `TaxiGraph.RunwayCenterline` matching EITHER reciprocal designator ("10R" and "28L" name the same pavement) and the route is judged against it by `RunwayRouteClassifier`. Binding to the LAST run failed at KSFO because the last D segment is already past 10R/28L, so the forward scan found nothing and rejected the correct pick as "route does not cross 10R" while auto-detect tagged the within-D crossing; comparing a closer-threshold designator with the typed one missed crossings nearer the opposite end. For a duplicate-taxiway sequence, `priorOccurrences` (the count of the same name earlier in `taxiwaySequence`) picks the run, each entry binding to a distinct maximal contiguous block of segments with that `TaxiwayName`. The auto-detector stays the primary mechanism (the FAA mandates a hold-short of every crossed runway); the picker is for confirmation and rare clearance/route mismatches.
- **Constrained-router runway bridge.** See [RTE-24]. Recorded only here: it serves clearances whose consecutive taxiways are separated by a runway crossing — *"K14 hold short 30L M17"* at OMDB, where K14 ends at the 30L hold-short on its side and M17 starts at the 30L hold-short on the other, sharing NO graph node, so the old `FindBestIntersection` failure path bailed to a whole-route shortest path and ditched the clearance. On success the constrained search routes along the current taxiway to its exit, free-A*-bridges across the runway and resumes the sequence at the entry on the next taxiway; it is applied at both the step-1 (first→second taxiway) and the inner-loop (i→i+1) intersection lookups. The same bridge links any two cleared taxiways that share no node, an unnamed link between them included, and its free leg is refined as it joins the route ([RTE-42]): it is cut where it first reaches the next cleared taxiway (`JoinWhereTheBridgeFirstReaches`), when that taxiway itself leads on from there to the node the bridge was scored for, an out-and-back or loop where a bridge leg meets the route is taken out (`AppendBridgeLeg`), and the route built with every leg as scored stands where it needed neither (`KeepAsScored`). A named taxiway the route takes between two cleared ones it never joins at a node they share is said in the route summary (`RouteTaxiwaySequence.LinkClause`: "From B, taxi via L1 to reach C."), read from the route's own nodes, so a junction a Turn pick closed counts as not met. KEWR "A11, A12, A, AA" to 04L, 2026-11-26: the bridge's score (straight-line gap plus the cost on to the destination by any path) picked the dead end of a curved A12 branch, and the free leg drove A12, over F2 and out along the branch, before the A12 leg came straight back the same way.
- **TaxiSteeringTone pulse-state reset.** See [STR-14]. Recorded only here: a leaked pulse survives into the next route because the first Taxiing-phase `UpdateHeadingError` call uses the width-scaled overload, which never touches `_pulseActive`.
- **TaxiSteeringTone volume refresh every sounding frame.** See [STR-15], and "Runway lineup math (UpdateLineup runway branch)" above.
- **Verbal turn direction is computed from aircraft heading, NOT route's static `TurnDirection`.** See [STR-16], and "Verbal turn direction (heading-based, not route-static)" above.
- **Parking listing parity with the gate-teleport dialog.** See [DCK-40], and "Convergence target: taxi guidance ends where teleport places you" and "Gate / Parking Aliases" above. Recorded only here: `ParkingSpot.Describe` → `IsGateType()` covers parking types 9/10/11/13/14, and a non-gate empty-name spot still reads `Spot {n}`; a stand with no graph node within `MAX_PARKING_TO_GRAPH_M` resolves to `nodeId = -1`, and `OnCalculateClicked` announces *"No taxi route to X. This stand can't be reached by the taxi network."* and bails instead of routing across non-pavement, so the pilot SEES the stand exists but is never sent onto the grass (anti-grass discoverability). Both added 2026-06-23 (commit `ffb4916f`); the rest of that gate-data-correctness branch is preserved on `gate-data-correctness-salvage`.
- **Destination runway hold-short — full-length by default, CAT III / ILS hold opt-in (`preferIlsHold`).** `TaxiGuidanceManager.TruncateToHoldShort(route, destinationName, preferIlsHold)` truncates a runway-destination route at the hold-short line and tags it. It scans the route backward for the latest `ILSHoldShort` (IHS/IHSND) and latest `HoldShort` (HS/HSND). **DEFAULT (`preferIlsHold == false`): hold at the line CLOSEST to the runway** — `Math.Max(truncateAtIHS, truncateAtHS)`, the full-length line (EGKK A1/M1), matching a normal ATC clearance. **CAT III / LVP (`preferIlsHold == true`): prefer the IHS over the HS ONLY when the two holds are within `SAME_APPROACH_IHS_MAX_M = 150 m` of each other** (the ILS hold genuinely just behind the CAT I hold on the same connector — EGKK A3/C3/M3, measured ~30–40 m behind the full-length line); otherwise it still takes the closest hold. The flag comes from the Taxi planner **"CAT 3 / low-visibility hold (LVP)"** checkbox (Alt+3, which it took over from Alt+L when "Left onto" needed that letter in 2026-11; `TaxiAssistForm.chkCatIiiHold`, runway-destinations only), threaded through `LoadRoute(..., preferIlsHold)` and persisted in `_preferIlsHold` so a mid-taxi recalc keeps the same hold preference. **The 150 m same-approach gate is critical in the LVP branch** — an UNCONDITIONAL IHS preference placed the hold a whole taxiway early whenever the cleared route merely *crossed* an ILS-critical-area hold on a transit taxiway before turning onto the final connector (OMDB 30R via N12, fs2024: route runs down taxiway N — which carries IHS nodes ~620 m from N12's hold — then turns onto N12; the N IHS was wrongly picked over N12's real 30R hold). **Do NOT drop the gate, and do NOT make the IHS preference the default again** — the default must stay full-length (user decision 2026-07). Note the AIP hold names (A1/A3/M3) are NOT in the navdata — hold nodes are anonymous `HSND`/`IHSND` markers; MSFSBA names them after the nearest runway centerline ("Hold short of runway 26L"), so the checkbox is a full-length-vs-CAT-III toggle, not a per-named-point picker. The automatic runway hold pass (see "Runway crossings and entries") handles every runway the route crosses or enters and skips only the route's own arrival at the destination strip, so it won't double-tag.
- **Auto-inserted runway holds: route-level classification, not per-edge intersection or point-on-pavement.** See [HLD-4], [HLD-5], [HLD-7], [ROL-27], and "Runway crossings and entries" above. Recorded only here: the original test ("next segment's endpoint within half-width of the centerline") missed every crossing whose nodes sat more than ~half-width + 5 m out — KBOS to 33L via K/B/C, where C crosses 04L with its nearest node 35 m out, 04R at 26 m and 27 at 86 m, tagged only 04R and refused the pilot's explicit "hold short 04L" pick, while `CheckRunwayIncursion` (keyed on hold node TYPE and name) called out all three.
- **Crossings-based taxiway connectivity + full-airport fallback.** See "Taxiway connectivity in the route form" above.
- **Duplicate taxiways in the entered sequence are intentional.** See [RTE-10], [HLD-5], and "Runway crossings and entries" above. Recorded only here: the KBOS example *"via C, hold short 04L, C"*. The name box leaves out only the taxiway of an immediately preceding Via-kind step (`ClearanceNameLists.Taxiways`), to catch accidental no-op double-picks; a hold short is its own step, so after one the same taxiway is listed again, and the duplicate is a legitimate "taxi to hold line, resume on far side of runway crossing" clearance (KBOS *"K, B, N, hold short 15R, N, hold short 22R, N"*) that must remain available, so never restore an "already used taxiway" exclusion. (Until the step list of 2026-11, `OnAddTaxiwayClicked` hid the previous row's taxiway unless that row held short.) The router handles consecutive duplicates as a benign no-op step: `FindBestIntersection` resolves to the current node and the `currentNode == targetNode && !bridgedAcrossRunway` short-circuit in `TaxiRouter.cs` skips the redundant A* pass.
- **Runway destination lineup uses the `start` table, not `runway_end`.** See [STR-17]. Recorded only here: `TaxiAssistForm.PopulateDestinations` matches the start rows by `RunwayID`; `Runway.StartLat/StartLon` is sourced from `runway_end.lonx/laty` (KLAS 26R has a 1407 ft displacement, putting the actual lineup point ~429 m west of the stored pavement-end coordinate). Anchoring the route destination AND the `_destinationThresholdMap` entry on the start-table position keeps taxi-lineup centerline math and `TakeoffAssistManager`'s centerline math (which reads `TaxiGraph.RunwayCenterlines`, also built from the start table) on the same physical coordinates. The symptom of a revert: the route ends on an adjacent taxiway and TakeoffAssist reports cross-track in the tens of thousands of feet.
- **Ground-speed announcer is mode-independent (every on-ground phase), not taxi-only.** See [TKO-3] and "Ground-speed announcer (configurable interval)" above (rounding, hysteresis, the silent first sample, plain `Announce`). Recorded only here: it lives in `Services/GroundSpeedAnnouncer.cs`, owned by `MainForm` and fed by the always-on `GROUND_VELOCITY` continuous base variable (registered in `BaseAircraftDefinition.GetBaseVariables`); `MainForm.HandleSpecialAnnouncements` routes `GROUND_VELOCITY` events to `groundSpeedAnnouncer.ProcessGroundSpeed(value, _lastOnGround, takeoffAssistManager.IsActive)` (while Takeoff Assist is active, `UserSettings.TakeoffAssistGroundSpeedAnnounceInterval` sets the cadence: -1 = same as taxi, the default; 0 = silent roll; 5/10 override) and returns true, suppressing the generic "value changed" announcement. `ProcessGroundSpeed` early-returns while airborne and leaves the bucket baseline FROZEN (not reset), so the first sample after touchdown announces the rollout speed immediately. `UserSettings.TaxiGuidanceGroundSpeedAnnounceInterval` (0=off, 5, 10) keeps that name to avoid a migration although the behaviour is no longer taxi-scoped.
- **Tactical and safety-critical taxi announcements use `AnnounceImmediate`, not `Announce`.** See [EXIT-10], [ROL-23], [ROL-25], [ROL-27], and the "Repeat last" row of "Announcements" above. Recorded only here: `AnnounceInstruction` (the helper for turns, hold-shorts, taxiway changes, lineup, arrival and distance countdowns) calls `_announcer.AnnounceImmediate` internally, so every tactical callout interrupts queued speech — the pilot needs the cue *now*, not after a fading "10 knots" GS callout finishes — and standalone safety callouts (speed warnings, runway-crossing alerts, off-route warnings, lineup-achieved, parking arrival) do the same. The manager's plain `_announcer.Announce` calls are (a) the `LoadRoute` route summary at the start of guidance (informational, not time-critical) and (b) `AnnounceQueuedInstruction`, which records for Ctrl+Y like `AnnounceInstruction` but queues, for the instructions [ROL-23] and [ROL-27] make follow a warning; the periodic GS announcer, now `Services/GroundSpeedAnnouncer` ([TKO-3]), also speaks plain `Announce` so it never displaces the Repeat-Last buffer. When adding new taxi callouts, default to `AnnounceInstruction` / `AnnounceImmediate`; justify any plain `Announce` call explicitly.
- **Unreachable-runway safety net + tone slew limiter + initial big-turn cue (branch `fix/taxi-route-unreachable-runway-lineup`).** See [RTE-27], [STR-18], and "Unreachable-runway safety net, tone slew limiter & start cues" and the `TaxiGuidanceManager` constants table above. Recorded only here: `LoadRoute` measures the destination node's perpendicular distance to the runway centerline with `DestinationCrossTrackMeters`.
- **Pavement lead-in onto the first cleared taxiway (large gap only).** See [RTE-13], [RTE-23], and "Pavement lead-in onto the first cleared taxiway" above. Recorded only here: the start node is `FindNearestNode(..., requiredComponentId: destComponentId)`, so `TaxiRouter.FindConstrainedPath` builds the lead-in with its Step-1 `AStarSearch`; the CYYZ GB/GC → A defect it fixed was a 297 m beeline + 180° pivot, "in the grass crossing AJ" (2026-06-17).
- **Taxi-data augmentation (online taxiway NAMES — branch `feat/taxi-data-augmentation`, separate from everything else).** See [AUG-1], [AUG-2], [AUG-3], [AUG-4], [RTE-25], and "Taxi-Data Augmentation Pipeline (Phase 5)" above. Recorded only here: every consumer (route planning, Progressive Taxi, landing-exit, Where-Am-I, docking) gets the enriched data with no caller changes; navdata authority preserves add-on AIP names like OMDB KK/KG; it works regardless of the user's database or add-ons (purely additive: sparse navdata gets more, rich navdata stays). A collision guard never remaps a name that is itself a real taxiway, and `TaxiGraph.GetAllTaxiwayNames` implements the matching dropdown skip (OMDB 2026-06): an alias label (`"Z (K)"`) whose normalized alias form is itself a real taxiway name is NOT surfaced — at rich, junction-dense airports a navdata segment's midpoint matches a DIFFERENT-named crossing online segment, producing ~hundreds of spurious cross-name aliases (OMDB: navdata `K` "aliased" to J/V1/W/Y/Z…) that cluttered the list and, if selected, mis-routed; genuine aliases ("B (HAWKER)") still surface. Freshness: the active flight's departure + destination are force-fresh (force:true) via the MainForm triggers (the on-ground current airport, the ILS and visual-guidance destination, the landing-exit preset, `AirportWarmUp`; the old 50 NM geofence scan was removed) AND `FlightPlanManager.LoadDeparture/LoadArrival`. Online stand names attach as `(online)`-tagged aliases, and `StandId` is also the parser behind `GateSearchFilter`. Each fetch logs a coverage line to `taxi-augment.log` (replacing a mass census). Internet assumed (MSFS 2024). The core taxi probes (`TaxiGuidanceProbe`/`ProgressiveTaxiProbe`) stayed green, and a 5-pass deep review found no Critical issues and confirmed the safety invariants (navdata authoritative, online-only geometry ignored, alias never remaps a real name). `TaxiAssistForm.LoadAirportDataCoreAsync` (this note called it `LoadAirportGraph`, a name the code never had) AWAITS `PrefetchAsync(icao)` before building the graph (cache hit = instant; only a never-fetched airport waits, with a status line), so the taxiway list and gate aliases include augmented names on first open when the fetch lands within its 8 s wait (`prefetchWaitMs`; a slower fetch builds from navdata and the names appear the next time that airport's form opens) — a graph built on a cache miss returned navdata only and was never rebuilt for the same airport. `MainForm`'s `AirportDataUpdated` handler calls `TaxiGuidanceManager.OnAirportDataUpdated(icao)`, which drops the cached Where-Am-I graph so Alt+Y picks up fresh names on the next query (a manual Refresh propagates too). Coverage reality (telemetry): at name-rich navdata airports augmentation adds FEW new names (OMDB: +7 — K12/K21/P2A/P4A/V5/Z8/Z9; LFPG: apt.dat fills 851 unnamed connectors, +osm=0); OSM contributes more where navdata is sparse; apt.dat wins disagreements.
- **No-op recalc suppression (taxi guidance, 2026-06).** See [RTE-22] and "Recalculation hardening (remaining sequence + diversion guard)" above.
- **Cold Temperature Altitude Correction (Output Ctrl+Shift+T) — offline calculator, aircraft-agnostic.** See [EFB-8]. Recorded only here: `Forms/ColdTemperatureCorrectionForm.cs` re-implements the FlyByWire EFB Performance-page `TemperatureCorrectionWidget` (a canvas/SimpleInput page a screen reader can't operate) as a plain accessible dialog. In cold air the pressure altimeter OVER-reads, so published minimum altitudes must be corrected UPWARD to keep obstacle clearance. Inputs: aerodrome field elevation (ft), reported temperature (°C) and a multiline list of published altitudes (one per line); output: each "Published X ft → corrected Y ft (add Z)" in a read-only results box, and a single altitude is also spoken via `AnnounceImmediate`. The math is the EUROCONTROL Doc-2940 formula in `ColdTemperatureCorrectionForm.CorrectedAltitude`, transcribed from the FBW source so the blind pilot gets the IDENTICAL number the sighted EFB gives. Pure offline arithmetic — no SimVars, no Coherent, no aircraft required; works in planning on the ground on EVERY aircraft. Wired globally as output-mode hotkey Ctrl+Shift+T (id 9250, in the offline-actions set; was Alt+T but rebound — Alt+letter global chords get swallowed by the sim/Windows menu handling, Ctrl+Shift is reliable) and listed in 8 of the 9 hotkey guides (not the TFDi MD-11's). Cross-checked: −30°C/3000 ft field-0 → +570 ft; +15°C → +0 ft; −40°C/5000 ft → +1210 ft.

## Related Documentation

- [Architecture](architecture.md) — overall system design
- [Hotkey System](hotkey-system.md) — dual-mode hotkey delegation
- [Visual Guidance](visual-guidance.md) — the other continuous-tone guidance feature, shares audio primitives
- [Development](development.md) — key files and dependencies

## Ground traffic distances are gaps between outlines

Every distance the ground-traffic monitor speaks, and its three zones, is the gap between the two aircraft's nearest points: the pilot's nose to the tail ahead, the pilot's tail to the nose behind during a pushback, wingtip to wingtip beside a stand. The rule is [TRF-12] (`docs/invariants/ground-traffic.md#trf-12`), which also records what the measurement rests on and what it cannot measure; this section is how the pieces fit.

- **The outline** (`AircraftHull`, `GroundTrafficLogic.Hull.cs`): line segments in the aircraft's own frame, X to the right of the point the simulator reports, Z ahead of it. `GroundTrafficLogic.HullGapM` places two of them by position and TRUE heading and returns the smallest segment-to-segment distance, 0 when they touch. `ExtentToward` gives how far a hull reaches in one direction: "on your route, … ahead" is the route distance less the own nose and less the other aircraft's reach back down the route.
- **A measured outline** (`GroundTrafficModelReader`): the model's glTF is read with its `.bin`, every airframe triangle is placed in model space (a skinned part in the frame its skeleton stands in, a blurred rotor as the disc inside its card) and laid over 0.25 m stations along the fuselage; each station keeps the narrower of its two half-widths (the wider for a rotor standing still), the one connected body is kept, and the profile is thinned to a closed polygon (`AircraftOutline.Polygon`, 0.25 m tolerance; a 777 is about 50 corners).
- **Which model** (`GroundTrafficModelCatalog`): the traffic sweep now carries each aircraft's `TITLE` and `WING SPAN` (`DEF_AI_TRAFFIC`). The catalog indexes every installed `aircraft.cfg` by title on a background thread (about 30,000 titles here, half a minute the first time, nothing on the UI thread), follows a livery's `base_container` and its `model.cfg` and model XML to the levels of detail, measures a model the first time one of its titles is seen and keeps the result on disk. `TryGet` never blocks: until a model is measured the aircraft is sized by its type, and the next sample picks the outline up.
- **Without a model** (`GroundTrafficAircraftSizes`): a table of published lengths and spans by ICAO designator, and a resolver that reads the designator from the title (FSLTL `FSLTL_FAIB_A20N_Aircalin`, IVAO `B738AAL2`, SayIntentions `B773UAE`), then the aircraft named in words (AIG `AIGAIM_Emirates Boeing 777-300ER - Fwd Dome`; the match that starts last wins, so an airline called "Global Jet" or "Baron Aviation" never names the type), then the ATC type and model. The same resolved type is what the callout says, so AIG traffic is "Emirates 777", no longer "Emirates $$:Boeing".
- **The audit** (`tools/TrafficModelAudit`): runs that same code over every installed model and title and prints what differs from the published size or is not recognised; `--package`, `--parts`, `--nodes` and `--profile` show how one model was assembled and measured, `--root` audits another packages folder. On 2026-11-27: 1,058 model files and 24,050 titles measured in 40 s, two unreadable (IVAO's follow-me car and invisible placeholder); the per-package figures are in [TRF-12]. Run it after touching the reader, the catalog or the size table, and compare the per-package summary: it caught a rule that had silently dropped the airframe of 200 AIG models.
- **Live check, 2026-11-26, OMDB**: an AIG Emirates 777-300ER parked beside the pilot's A350, 83.4 m centre to centre and parallel, measured as an 18.1 m gap, wingtip to wingtip.
- **Modular aircraft and the own aircraft**: an MSFS 2024 modular aircraft (iniBuilds A350, PMDG 777, Fenix A320) is assembled from its preset's attachments as the simulator assembles it, including parts another package holds and glTF scenes hung on a node by `ASOBO_unique_id`; the pilot's own aircraft is measured this way (`OwnAircraftProvider`, `ev=own-size src=Model` in `ground_traffic.log`). What the reader relies on, and how each point was verified, is [TRF-12].
- **Pushed back** ([TRF-13]): the monitor reads the own aircraft's direction of travel from its track, so "Slow down" and "Stop" are given for what is behind the tail while it moves tail-first, with the gap measured from the tail.
- **"Clear of ..."** ([TRF-14]): every "Stop" is answered once the aircraft is out of the way; the aircraft dead ahead in a line is answered by "... ahead is moving" instead. `GroundTrafficSpeedMatrixTests` pins the timing of "Slow down", "Stop" and "converging" at every own and traffic speed from 5 to 30 kt.
- **Traffic coming at the pilot** ([TRF-15]): an aircraft that is itself closing (head-on along the taxiway, or converging) widens its zones by seven seconds of its own closing speed, so two aircraft meeting at 10 kt each get "Stop" about 100 m apart instead of 65; one going the other way on the parallel taxiway gets nothing.
- **The aircraft being followed** ([TRF-15]): against traffic moving away the lead is the following distance (the reaction time, plus the difference of the two braking distances), so following another aircraft at a normal distance is not "Stop".
- **Passing beside aircraft** ([TRF-17]): what is in the way, and "very close" beside the path, is the clearance aerodromes are built to (`GroundTrafficLogic.PassClearanceM`: 5, 3 or 2 m by size, two thirds of the ICAO stand clearance) measured between the traffic's outline and the strip the own wings sweep along the route (`RouteClearanceM`). Traffic on the parallel taxiway, the aircraft on the next stand and one holding short with its nose clear of the wing are pointed out and nothing more.
- **Tell me when it has passed** ([TRF-18]): the traffic window's context menu, on an aircraft on the ground, has the monitor watch that one aircraft (`GroundTrafficMonitor.WatchUntilPassed`) for a clearance that waits for it: "Watching X: ...", "X has stopped" (it has not gone), and "Clear of X: ..., moving away." once it is 200 ft beyond the nearest it came. Pure rules in `GroundTrafficLogic.Watch.cs`. The monitor reports; it never decides.
- **With no taxi guidance** ([TRF-19]): the callouts still run for a pushback (what is behind the tail) and for an aircraft the pilot asked about, and speak nothing else.
- **Parked aircraft** ([TRF-20]): an aircraft standing on a stand (`StandSupplier`) earns no awareness line; it is still "Stop" when it is in the way.
- **What an aircraft is called** ([TRF-16]): `GroundTrafficLogic.NamingType` and `SpokenAirline`. Every type the installed traffic libraries hold has a spoken name (`GroundTrafficLogic.TypeNames.cs`: "Phenom 300", "King Air 200", "Twin Otter", "C-130"; one missing there is read as its code). A type the title does not name comes from the designator the aircraft's own package declares, and a model with no airline (every IVAO model) gets the one the installed liveries name for its callsign's code (`GroundTrafficModelCatalog.Declared`, `AirlineName`). The audit lists the installed types still without a name.
- **Live checks, 2026-11-26, OMDB, with aircraft spawned and driven over SimConnect** (the scenes a controller leaves to the pilot: "give way to", "when clear of ... behind, pushback approved", taxi up behind an aircraft and move when it moves, a line for the runway): five aircraft round the stand, each spoken distance equal to the computed gap; a pushback at 3 kt toward a 777 across the taxilane ("Slow down ... behind, 70 metres", "Stop ... behind, 25 metres", stopped with 24.5 m between tail and wingtip); crossing traffic from the right and from the left at 10 to 20 kt ("converging", "Slow down", "Stop", "Clear of"); a line of five for runway 30R joined at 12 and 15 kt ("Number 6 in the departure queue", "... ahead is moving" the second the aircraft ahead rolled, "Stop" again behind it).
