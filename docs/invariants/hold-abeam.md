# Where a hold short is taken: beside its node, and by the nose

Full text of the rules in `.claude/rules/hold-abeam.md`. Background: [taxi-guidance.md](../taxi-guidance.md).

## HLD-24

A hold-short the aircraft passes beside its node, outside the 25 m capture circle, is latched by `Navigation.HoldShortAbeam.IsReached`: level with the node or up to 40 m past it along the hold segment, within 75 m to the side, heading within 60 degrees of the segment's bearing. `UpdatePositionFrame` calls it after the circle and goes through `AdvanceSegment`, so the stop, its wording and the hold state are the ordinary ones.

OMDB, 2026-11-24, K4 to Runway 30R with its hold short of runway 12R: passed 35 m to the side at 8 kt, nothing latched. One "Hold short runway 12R at K4. Stop.", no hold state, a silent Continue, the index left on the hold segment for good ([STR-5] keeps the pin-breaker off a hold segment) and the tone steering at the route beyond the line.

The guardrails:

- **Measured by `TryMeasureHoldAbeam`, never by `AlongTrackToSegmentEnd` on the hold segment alone.** `AlongTrackToSegmentEnd` answers "along 0, cross 0" for a segment under 1 m, which reads as level with the node and on the line from anywhere on the airport, and `AdvanceToNearestSegment` parks the index on a hold segment it has just judged too far away to call reached. `TryMeasureHoldAbeam` takes the direction from the hold segment, or from the nearest of the two segments before it when the hold segment is under 1 m (`HoldShortAbeam.MinAxisMetres`, `AxisLookBackSegments`), and measures to the hold node either way. With no direction in that reach it measures nothing and the hold is left to the capture circle. `HoldShortAbeamTests` pins the look-back.
- **Never on the final segment.** `AdvanceSegment` on a hold segment calls `HandleHoldShort`, the stop for a hold on the way. A runway route's last segment ends at the departure runway's own hold, which must come through `HandleArrival`: that is what sets `_holdShortAtDestination`, so that Continue there is a lineup clearance and not a crossing clearance. That hold keeps its own captures (the 12 m arrival circle and the stop within 30 m at 2 kt or less), so it is still missed on a rolling pass to one side; the pilot's guide says so.
- **The bounds are measured against live passes; fly a VirtualPilot A/B before changing one.** 75 m is wider than any on-route tolerance (61 m at the widest taxiway). 40 m past is the reach of the skipped-hold announcement (`HOLD_SHORT_ANNOUNCE_MAX_DIST_M`). 60 degrees keeps an aircraft still rolling along the taxiway before a 90 degree turn onto a short hold segment from being stopped early, and still takes the live pass 43 m to the side heading 40 degrees off the segment.

What the capture does in ordinary flights (VirtualPilot, 2026-11-27, fs2024 navdata, the 100 busiest airports, 7,617 taxi, departure, runway-stop and missed-exit flights, main against this): it adds a stop beside a hold in 11 of them, 27 to 58 m from the node. Five are flights that never arrived on main, the index pinned on a hold the route doubled back on or started beside (KCLE, KSLC, KSFO, VHHH twice). No flight that completed on main gains a stop; in the others the same stop comes where the aircraft is level with the node, at KSFO before runway 01L/19R's pavement where main made it on the pavement.

Open, from the review of 2026-11-27, not measured:

- A hold segment of 1 m to a few metres takes its direction from two nodes that close together. Raising `MinAxisMetres`, or taking a chord over the last 20 m, moves the direction onto the leg before a turn and reopens the case the heading bound closes. It needs a count of hold segments that short first.

## HLD-25

A hold reached beside its node ([HLD-24](#hld-24)) is not taken while the aircraft is `HoldShortAbeam.IsRollingOnBehindTheLine`: more than 10 m farther from the hold's runway than the hold node is (`MaxBehindLineMetres`), and steering 30 degrees or more away from where the tone leads (`FullPanSteeringErrorDegrees`, the taxi tone's full pan). That is a pilot who missed the turn onto the hold's connector and rolls on along the taxiway they were on.

A connector that leaves a parallel taxiway at 30 to 60 degrees puts that taxiway inside every bound of `IsReached`: level with the node along the connector's own direction, 36 to 70 m from it, heading 29 to 60 degrees off it. The stop was then spoken on the wrong taxiway ("Stop. Hold short of runway 27R at W. Press continue when cleared." at KDTW, 38 m from the node), and Continue would have announced the crossing from there. The answer to a missed turn is the off-route recalculation, as on main.

Measured with VirtualPilot's `missturn` mode, 2026-11-27, fs2024 navdata, the 100 busiest airports, 40 plans each, 1,502 missed turns (751 at 10 kt and 751 at 20 kt):

| | main | the capture alone | with this rule |
|---|---|---|---|
| stopped behind the line | 0 | 61 | 0 |
| stopped as near the runway as the node, or at a hold that guards no runway | 0 | 7 | 7 |
| held inside the 25 m circle | 11 | 11 | 11 |
| answered by the off-route recalculation (a new route, or the route kept and the reason spoken) | 1,352 | 1,288 | 1,345 |
| nothing within 300 m | 139 | 135 | 139 |

The guardrails:

- **Both tests, never one alone.** Each of the 61 was 26 to 53 m behind the line with the tone at full pan. Of the 11 stops the capture adds to ordinary flights ([HLD-24](#hld-24)), KCLE has the tone at full pan but is 45 m nearer the runway than the node, and VHHH J5 (21 and 22 m behind, on a 180 degree turn the tone is leading) and KSFO (35 m behind) are off full pan. Behind-the-line alone drops VHHH and KSFO, the tone alone drops KCLE, and all four are flights that never arrived before the capture. With both tests all 11 stops are kept, at the same places.
- **Behind the line is measured against the runway the node guards** (`MetresBehindHoldLine`, on the node's side of the centreline; across the runway reads as past the line). The runway comes from the incursion guard's per-graph cache (`_incursionNodeGeometry`, which `CheckRunwayIncursion` builds earlier in the same position frame), never from a `RunwayPavement.BuildShapes` per frame.
- **A hold that guards no known runway is taken as before.** A stop the route placed on an ordinary node, a named holding point and a node more than 150 m from any centreline have no entry in that cache; there is nothing to judge "behind" by, and a stop too many is the safe error. One of the 7 is such a hold (LEBL K7).
- **The steering error is `_smoothedHeadingError`,** what the tone is fed, so the test is about what the pilot hears.
- **Fly `missturn` and the ordinary modes before changing either figure.** `MISSED_TURN_STOPPED_BEHIND_LINE` must stay at 0, and the 11 stops must stay.

Not flown: a missed turn above 20 kt.

## HLD-30

A runway hold line stops the whole aircraft, and the first part of it to reach the line is the nose. Every position the sim gives is the aircraft's datum, 11.6 m behind the nosewheel on an A320 and 27.7 m on an A350-1000. Taken 25 m before the line for the datum, "Stop. Hold short of ..." left an A320's nose about 8 m short and an A350-1000's 8 m past it (LROP taxiway H, 2026-12-29).

`TaxiGuidanceManager.SetNosewheelDistance` takes the distance `MainForm.UpdateNosewheelDistance` also gives docking. `HoldLineNose.AheadMetres` adds the part of the nose in front of its wheel (0.35 of the distance, 1 to 5 m). With no distance known everything is as before.

- **One measure** (`HoldLineNose.ToLine`): the nose's own position, a nose ahead of the datum on the true heading, projected onto the route; what is left is the route from there to the line. The countdown, the hold, the status, the Hold short key and the lineup all go by it. The first version took a nose off the datum's distance in the countdown and asked in the hold whether the aircraft points at the line (30 degrees). In a bend before the line the two disagreed: "Stop." came 48 m out at KPDX A2 to 10L, the aircraft that stopped there stood 38 degrees off the last piece and was not held, and Continue did nothing (32 of 141 departures at ten airports with an A350-1000's nose); one that rolled on was held with the nose up to 22 m past the line (22 of 116). More than 25 m off the route the nose is not on its way along it, and at least the straight way to the line is left. Never more than the datum's own distance.
- **Straight ahead, in a tight turn before the line.** There the nose swings out beside the route and over the line with metres of route left (EDDM A8 to 08L: "in 20 metres. Stop." with the nose 6 m over, held 23 m over). More than 10 m beside the route the way straight on along the heading counts where it is the shorter, to a line taken as parallel to the runway its node guards, crossed within 60 m of that node (`BesideTheNodeMetres`; KATL N to D: 57 m, held 15 m over the line with 45). It counts on the last bend only, with at most 60 m of route left beyond the nose (`LastBendMetres`): in a U-turn with 180 m to go the nose crosses the line's height too, and the aircraft was held 47 m aside of the route, from where Continue led it off the pavement and over the runway (LLBG R3 to K). Nearer the route it does not: where a taxiway meets the runway on a slant the line lies across the taxiway, and the straight way read 7 m short (LEPA S1 to 24L: stopped at "Stop.", 26 m out, not held). Along the runway (under 6 degrees toward it) it does not count either.
- **The countdown** to a runway hold line or a holding point, held or cleared across, counts from the nose. At a line come upon from the side with the nose already there, the last step is "Hold short runway X at Y. Stop.": "in 0 metres" says nothing.
- **The hold** (`TryHoldForTheNose`) comes when the nose is 8 m before the line (`StopShortMetres`), what an A320 always had. It goes through the ordinary stop (`HandleHoldShort`, or `HandleArrival` at the departure runway, whose Continue is a lineup clearance), so only the place moves.
- **Standing still** the nose may be up to 20 m short (`StandstillMetres`): "Stop." is said 15 m before the line, and a pilot who stops at once has to be held there. That holds at the departure runway, and on the way once "Stop." was said for that stop. An aircraft that stopped for another reason farther on is left alone. After "Stop." the nose's square distance to the line counts as well (`MetresShortOf`): braking while it turns, an A350-1000 came to a stand along the runway, where the straight way is gone and the route's was 28 m, its nose 16.5 m from the line, and was never held (KPHL E to E4).
- **Only ever earlier.** The datum's own captures (25 m, 12 m at the departure runway, [HLD-24](#hld-24)) stay. A light aircraft's are the larger ones.
- **Never at a taxiway stop** (`AtStop`): `TaxiwayHoldPlacement.SetbackMetres` already sets it back for the aircraft.
- **Never at a line come to from its own runway** (`ComesOffItsRunway`): a holding point beyond the runway just crossed (KMSY B beyond 11/29). Stopped a nose before it, an A350-1000 stood with its tail on the runway; it goes on to the line as before. Both the position and the route have to say so: nearer the runway than the line, and coming from there along the route. By the position alone an A350-1000 swinging wide in the turn before the line counted as coming off the runway and was not held at "Stop." (KATL N to D). A route that ran onto the runway in its last 200 m, counted from the line (counted from the first point clearly to one side of it, a crossing 800 m back put an A350-1000's nose 18 m past the line, KPVD A to 34), comes off it too, though its last pieces come back to the line from beyond (KMIA K2 to 08L), unless navdata drew the line on the runway itself, where every way leads over the pavement (VABB B to 09).
- **Not past the connector.** Rolling, the nose has to be within 15 m of the route (`MaxAsideMetres`) or head for the line as above: farther aside the turn onto the line's connector was missed. An aircraft that stopped at "Stop." is held wherever its nose is.
- **The Hold short key** says "Past the hold line" once the nose is more than 10 m over a cleared line, as for the datum. Judged by the datum alone an A350-1000 up to 43 m over it was told it holds short of the line with nothing left to go.

What follows from holding farther back:

- **After Continue at the departure runway** the lineup tone first leads from where the aircraft stands over the route's nodes still ahead of its nose to the line, then along the entry stub ([STR-19](taxi-steering.md#str-19)). Along the whole of the route's last pieces it led an aircraft that had cut the corner back to it, away from the line straight ahead (EGCC BD to 23R). More than 25 m from the stub's start the stub was given up at once, and the tone turned the aircraft onto the runway heading 40 m before the line. No stub, or one that leads back over the last pieces (KMSY F to 29, whose line lies beyond the runway), keeps the stub alone: led up to the line and back, the aircraft went round in circles.
- **"Crossing runway X" after Continue.** The incursion guard ticks off the countdown's next stop in silence within 40 m ([RTE-41](taxi-position.md#rte-41)), and a hold taken 37 m out was let go inside that: the crossing was never said (KPDX runway 21 at B). `ContinuePastHoldShort` now clears that tick for the stop it lets go. It was a fault without the nose too: at 15 airports 14 crossings that nobody heard named are named since.

Measured with VirtualPilot (`VP_NOSE=27.7`, fs2024 navdata, 15 airports, 6 plans each): see [virtual-pilot.md](../virtual-pilot.md), "The nose at a hold line". Before changing a figure fly `taxi`, `departures`, `legends` and `missturn` with 27.7, with 11.6 and without `VP_NOSE`, and `departures` and `taxi` with `VP_STOP_AT_STOP=1` too.
