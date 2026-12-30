# VirtualPilot — simulated landings and taxis against the real guidance code

`tools/VirtualPilot` flies landings and taxis through the **real** `TaxiGuidanceManager`
against the pilot's own navdata DB, steering **only by what a blind pilot gets**: the tone's
pan and the spoken callouts. It exists because unit tests only pin bugs we already know and the
DB sweeps check exit *tables*, not what happens second by second as an aircraft rolls through
handoff → miss check → retarget → taxi. Built 2026-09-18 after the YPPH 21 C9 false-miss flight.

Nothing touches the pilot's machine state:

- **Time is simulated.** Every clock read in the guidance code (`TaxiGuidanceManager*.cs`,
  `TaxiSteeringTone`) goes through `Utils/SimClock.UtcNow`; the harness installs
  `SimClock.Override`, so a landing takes ~10 ms, and every cooldown, persistence window and
  grace period still sees simulated seconds.
- **No audio.** `TaxiSteeringTone.Headless` skips the audio device; `ObservedPan` reports what the
  pilot would hear (signed pan, 0 when silent or paused).
- **No log writes.** `Log.Redirect` swallows every line (trace mode captures them for display).

All three hooks are `internal` and must stay **inert in the app** — never set any of them outside
the harness. The `Legacy…ForHarness` switches (`LegacyExitAnchorForHarness`,
`LegacyReversedEntryForHarness`, `LegacyRunwayStartForHarness`, `LegacyTurnSideForHarness`,
`LegacyLineupNoLeadForHarness`, `LegacyTurnRoundForHarness`; set by `VP_LEGACY_ANCHOR`, `VP_LEGACY_REVENTRY`,
`VP_LEGACY_RWYSTART`, `VP_LEGACY_TURNSIDE`, `VP_LEGACY_LINEUPLEAD` and `VP_LEGACY_TURNROUND` `=1`) are the same kind of hook: each
restores an earlier rule for A/B measurement only. `LineupDesiredHeadingForHarness` publishes the
heading the runway lineup tone steers to, for the harness to measure against; the app never reads it.

> **On this branch.** The rounds below were measured on the owner's local build before its fixes
> were ported onto main (`feat/taxi-landing-port`); main's own designs replaced some of what they
> describe (the off-route runway warning now uses main's `RunwayIncursionWatch`; exit measurement is
> main's `ExitBranch`). Two things a fresh checkout needs: an OSM snapshot (`fetchosm`, or point
> `VP_OSMDIR` at an existing `runs/_osm`) — without one the named-holding-point (`HP`) departures are
> not flown at all and the graph has no OSM taxiway names, so the run is not comparable with one that
> had it; and the `frozen/` before-build project described under A/B is not in the repo — build the
> harness against an older checkout instead (`-p:MainApp=true` compiles the harness against plain
> main before the port).

## Running

```
dotnet build tools/VirtualPilot -c Release -p:Platform=x64
tools/VirtualPilot/bin/x64/Release/net10.0-windows/VirtualPilot.exe <mode> [options]
```

| mode | what it flies |
|---|---|
| `landings` | every listed exit of every runway: once **following the tone**, once **rolling straight past** (skipped for End exits / exits < 600 m from the runway end) |
| `taxi` | per airport, K plans: gate → runway (lineup) and landing-exit vacate point → gate; each flown on the **shortest path** and again on an **ATC-style clearance** (the shortest route's taxiway names in order) |
| `wrongturn` | follows a gate → runway route, then deliberately turns into a branch that leads to a runway hold line not on the route; the app must say "off route" first |
| `missturn` | follows a route to the junction before a hold on the way, where the taxiway it came in on carries straight on off the route, and rolls straight on (once at 10 kt, once at 20 kt): the turn onto the hold's connector missed. Only where the hold node lies 25 to 150 m to the side of that taxiway. The app must answer with the off-route recalculation, not with a hold-short stop on the taxiway. `runall.sh` flies it with 40 plans per airport when named in its modes argument (it is not in the default set) |
| `rwystop` | a route loaded while stopped on a runway, midway across the widest gap between two exits, to a random gate, with and without a clearance. `VP_LEGACY_RWYSTART=1` and `VP_LEGACY_TURNSIDE=1` restore the older route start and opening turn for an A/B |
| `missedexit` | per runway, two flights where the pilot rolled past the planned exit and vacated at the next one, then loaded the gate route with the clearance given for the planned exit. The flight that prompted it (VTBS 02R, 2026-11-18) vacated one exit EARLY, which this mode does not fly; that one is replayed with `--trace ICAO:from:…`. Where the two exits are 300 m or more apart, the same clearance is also loaded while still on the runway, 150 m past the planned exit (`MISSEDEXIT_RWY`) |
| `all` | landings + taxi |
| `departures` | per runway end: named (OSM) holding-point departures (`HP`, flown free and on a clearance), intersection departures (`IX`), full-length backtracks where the runway list would say "(backtrack required)" (`BT`); per airport: gate → gate taxis across the field (`G2G`) and ATC clearances with explicit "hold short of runway X" instructions (`HSCLR`) — each also voiced as a written and a spoken-NATO clearance and fed to the SayIntentions import's own parser (`CLR_*`) |
| `approach` | visual guidance (Output Ctrl+V): 287 simulated approaches through the real `VisualGuidanceManager`, flown by a pilot who follows the two tones and the bank callouts, on four synthetic runways (no navdata database needed). See [Approaches](#approaches-visual-guidance) |
| `turnpicks` | per taxi plan, the clearance a controller would give, then, for every row and both sides, the Turn pick a pilot could set on that row (a Left onto or Right onto step for that Via step since the step list of 2026-11; a Turn list on the taxiway row before it): each is loaded as the planner loads it (`userTurnPicks`, keyed by the Via step's index) and what became of it is recorded (already made, charted, off-chart leg, or refused and why); a pick that changes the route is flown following the tone, and flown once more with the pilot taking the charted way at the junction instead. `turn_report.py runs/NAME` summarises it |
| `legends` | Progressive Taxi legs that end "hold short of taxiway B", loaded as the form loads them (`FormLegEnd`, wingspan 36 m): the junction first by taxi distance from the node ahead of the aircraft, one it would have to turn round for ranked last (`ClearanceLegEnd.NearestAhead` with `NeedsReversal`, the start's heading facing its junction), as `CalculateLegWithNoDestination` picks it. Until 2026-11-30 the harness kept the pick the mode was written with (the nearest node, `TaxiwayHoldPlacement.NearestByTaxiDistance`, no heading) after the form moved to the new one on 2026-11-25; the run of 2026-11-30 below measured what the move changed. Per airport, up to K pairs (A, B), in a seeded order: "via A" from a node on A 250 to 600 m before the nearest junction, facing it; and, where A meets B on both sides of a T at M where taxiway Z joins A, "via Z, A" from Z 150 to 400 m before M with a Left onto A step, then a Right onto A step (`userTurnPicks` {1: side}; "the Turn on A set Left, then Right" on the taxiway rows before the step list of 2026-11). The pilot brakes on any line ending "Stop." (`VP_LEG_BRAKE_ON_SLOWDOWN=1`: on the leg end's own "… Slow down." too); the flight ends at a standstill after the leg has ended. Where the leg ended and where the aircraft stood are measured by the harness, along the route and on over the graph to the junction the app holds short of (its destination node, read by reflection). One row per leg in `<out>.legends.csv` (with the countdown lines heard, the last segment's length and taxiway, and the heading against it when the leg ended); the share ended and the standstill distances are printed and written into the findings footer |
| `crossthenhold` | Progressive Taxi legs "cross runway R, hold short of taxiway B" (the KCLE shape: P across 24L, then L): per airport, up to K pairs (A, B) in a seeded order where the way along A to the A/B junction the form picks (the harness's `FormLegEnd`, as in `legends` above) crosses one runway R whose far pavement edge is 150 m or less before the junction. The start is a node on A 150 to 1,200 m before the junction, facing it, whose route as the form loads it ("via A", no destination, hold short of taxiway B, wingspan 36 m) crosses R first; the leg is flown with that crossing cleared (`clearedCrossings: [R]`) and measured as a `legends` leg, plus: HoldShort entered at R's stop, the "Crossing runway R" line, the "… cleared to cross." countdown, and where the stop for B lies against R (metres past its far edge, clear of every runway's margin, its 25 m approach clear). One row per leg in `<out>.crossthenhold.csv`; the summary is printed and written into the findings footer |
| `traffic` | per taxi plan, simulated AI aircraft placed around the real route in five scenarios (`beside`, `onroute`, and for a runway destination `queue`, `runway`, `runway_empty`), with `GroundTrafficMonitor` driven headlessly through `IGroundTrafficSimSource`, wired as MainForm wires it (`SuppressCheck`, `RouteContextProvider` = the manager's `GetGroundTrafficContext`) and ticked once per simulated second; findings under `TRAFFIC_<SCENARIO>`. Not in `runall.sh`. `VP_TRDBG=1` adds each aircraft to a trace |
| `fetchosm` | downloads the raw Overpass answer for each airport into `runs/_osm/ICAO.json` (one polite request at a time — Overpass rate-limits hard, expect ~1 airport a minute), and the X-Plane Gateway's apt.dat for it into `runs/_osm/ICAO.apt.dat`, the app's second online source. Every mode then builds the app's OWN online-augmented graph from that snapshot, the two sources in the app's order (names, holding points); a snapshot without the `.apt.dat` flies OSM alone, `VP_NOOSM=1` flies plain navdata, `VP_OSMDIR` points elsewhere. The snapshot pins the data so a before/after run measures the code, not OSM churn |

Options: `--airports N` (busiest by taxi-path count, default 100), `--icao A,B`, `--shard i/n`
(run n processes in parallel — the hooks are process-global, so parallelise by process, never by
thread), `--taxi-per-airport K`, `--out file`, `--clear-first-crossing` (`taxi` and `turnpicks`: every
flight is flown again with the first runway its route crosses cleared, below), `--crossing-keys` (`taxi` and
`turnpicks`: every flight is flown three times more, pressing Continue or the Hold short key at its first crossing,
below, "Crossing keys"), and
`--trace ICAO:RWY:EXIT[:straight]` / `--trace ICAO:taxi:N[:clearance]` for one scenario frame by
frame (speech, state changes, routes, the harness's view of the runway frame).

`--trace ICAO:from:<lat>,<lon>,<heading>:<text in the gate's name>[:A,B,C]` loads a route where a real
flight loaded it, with the clearance it had, taken from the taxi and router logs.

**Which navdata.** `--sim fs2020|fs2024` (or `VP_SIM`) picks the simulator whose database is flown,
found where the app finds it (`DatabasePathResolver`); `--db file` (or `VP_DB`) names a database by
path. With neither, the MSFS 2020 database is flown when it is installed (the rounds below up to the
fifth flew it) and the MSFS 2024 one when it is not. The run prints the choice and writes it into the
findings header. **A before/after pair only compares when both runs fly the same database**: the
airports, the plans drawn and every finding differ between the two. The two simulators draw the same
airport differently, so measure a routing or guidance change on both.

Every run writes `<out>` (findings) and `<out>.results.txt` (one outcome line per landing).
`tools/VirtualPilot/compare.py BEFORE.results.txt AFTER.results.txt` diffs two runs landing by
landing — **run it before and after any change to rollout / exit logic; "no degrades" means the
WORSE column is explained case by case.** Run outputs go under `tools/VirtualPilot/runs/` (ignored).

Trace forms: `ICAO:RWY:EXIT[:straight]` (a landing), `ICAO:taxi:N[:clearance]` (the Nth taxi
plan), `ICAO:dep:<text>` / `ICAO:any:<text>` (every departures / every taxi-or-departures scenario
whose description contains the text — e.g. `KORD:dep:IX Y4 L 5`), `ICAO:turn:<text>` (the same for
`turnpicks`, e.g. `LTFM:turn:turn Right onto N1`), `ICAO:missturn:<text>` (the same for `missturn`,
e.g. `KDTW:missturn:before the hold n2753`, with `--taxi-per-airport 40` as the run flies it), and
`ICAO:pick:<lat>,<lon>,<heading>:<runway>:<clearance>[:miss]`: one clearance from a position to a
runway, a Turn pick written `=L` or `=R` after its taxiway, `:miss` to take the charted way at the
junction instead. The KBOS incident of 2026-11-14 is
`KBOS:pick:42.363953,-71.006981,170:33L:H,C=L`. ATC's "hold short of runway X" after a taxiway is
written `@X` (`OMDB:pick:25.251047,55.363293,120:30R:K,K7@30L`): it is loaded as the hold-short pick
of that taxiway's Via step, with no place (a Hold short of runway step after it, as the SayIntentions
fill writes it; that row's pick before the step list of 2026-11), and the clearance is voiced through the
import's own parser. `ICAO:legend:<text>` flies every `legends` leg of the
airport as the run does (a stop can insert a node into the shared graph, so a leg depends on the ones
before it) and prints the matching ones frame by frame, with the graph two edges around the stop
(e.g. `KDTW:legend:turn Right onto Y hold short of V`); `ICAO:crosshold:<text>` does the same for
`crossthenhold` (e.g. `KCLE:crosshold:via S cross runway 06R hold short of L`). With
`--clear-first-crossing`, `ICAO:taxi:N` flies the plan with nothing cleared first, untraced, then traces it
cleared; in `ICAO:any:` and `ICAO:turn:` a cleared flight's description ends "[first crossing cleared]" and an
excursion flight's pick reads "[leaves the route before the turn]". With `--crossing-keys` a key flight's description
ends "[Continue after the first countdown call]", "[Hold short key after the first cleared-to-cross call]" or "[Hold
short key just past the line]" (the last two after "[first crossing cleared]"), and its trace prints the press ("KEY
EARLY: …") and its `KEYS` line. `VP_SHOWCLR=1` prints the voiced
clearances, `VP_STUBSTATS=1` the destination entry-stub length and hold label of every departure (`STUB`),
and the heading and the words of its "Entering Runway …" after Continue (`ENTER`).

### A/B against a frozen build

Comparing two runs only means something when both fly the SAME scenarios, and a harness change
(a new check, a different random draw) changes the scenarios. So the "before" is the current
harness compiled against the OLD app: freeze the harness output folder before touching the app,
then build `tools/VirtualPilot/frozen` against it (its csproj header has the four steps;
`OLDAPP` compiles out harness calls to app APIs the old build lacks) and run
`VP_EXE=tools/VirtualPilot/frozen/out/VirtualPilot.exe tools/VirtualPilot/runall.sh BEFORE`.
Scenario keys can still drift when the app's own output feeds scenario selection (the
intersection list's order picks which intersections are flown) — `compare_codes.py` prints the
"only before / only after" counts; read those rows as new scenarios, not regressions. A Turn pick
whose outcome changes is flown under another kind (`TURN_NO_LEAD` is not flown at all,
`TURN_CHARTED` and `TURN_MISS` are), so its findings land in those rows: count a code's finding
lines in both runs as well.

Each taxi scenario also writes a `ROUTE|kind|icao|key|metres|taxiway names|node hash` line beside
its `CODES` line, and `py tools/VirtualPilot/compare_routes.py runs/BEFORE runs/AFTER [n]` lists
every route that changed, with its length and taxiway names before and after and the findings
that went and came on it. A run made before the ROUTE line existed has none to compare.

The usual loop: `tools/VirtualPilot/runall.sh NAME` (landings + taxis + wrong turns + departures by
default, `all wrongturn departures`; a second argument names the modes, any of `all`, `wrongturn`,
`missturn`, `departures`, `turnpicks`; 100 airports, 6 processes (`VP_PROCS`), ~10 min — it BUILDS the harness first, because the harness is not in the solution and
a solution build leaves a stale binary), then
`py tools/VirtualPilot/compare_codes.py runs/BEFORE runs/AFTER [n]`, which lists per scenario
every finding code that disappeared or appeared. Trace one scenario with
`--trace ICAO:RWY:n<nodeId>` (exit names repeat — KMSP 04 has three B junctions) or
`--trace ICAO:taxi:N --taxi-per-airport 10` (N as numbered by the run); `VP_ALLLOG=1` adds the
app's log lines, and the landing trace prints the exit path in the runway frame.

### Runway lineup swing

Every taxi flight that reaches a runway lineup writes a
`LINEUP|kind|icao|key|first,max,swings5,panFlips,seconds,linedUp,bursts,smallBursts` line beside
its `CODES` line (`LineupSwingMeter`): the first and the largest swing of the nose past the heading
the lineup tone steers to (degrees), how many swings reached 5 degrees, how often the tone changed
side, the seconds from the first lineup frame to "Lined up", whether it came, and the tone bursts
(stretches of sounding tone), all of them and those that start with the nose within 3 degrees of the
target. A swing-through is the NOSE crossing the target while yawing at 3°/s or more; its overshoot
is how far past the nose gets before that yaw stops. A frame in which the TARGET moves more than
10 degrees (the entry stub handing over to the centerline intercept, 97° at EGLL NB2W) is the
target jumping across the nose, not a swing: it starts none and ends one being measured. Small
bursts count the tone cutting in and out through the last degrees, which side flips do not see.
`py tools/VirtualPilot/lineup_report.py runs/BEFORE runs/AFTER` pairs the lines of two runs and
prints medians, percentiles, the lined-up counts and the largest swings.
`py tools/VirtualPilot/lineup_log_stats.py <taxi_guidance logs>` measures the same swings in a
pilot's own logs (the `seg=-1` rows; `--gate` reads the gate lineups, `seg=-2`), with the lead each
swing needed (overshoot ÷ turn rate), so harness and flight compare. The log has no aircraft in it:
which aircraft flew a lineup is read by hand from `registration.log`.

Three environment variables set up the A/B:

- `VP_LEGACY_LINEUPLEAD=1`: the runway lineup tone without its yaw-rate lead, as before STR-25.
- `VP_LINEUP_REACTION=<seconds>`: the delayed lineup pilot (below). Unset flies the standing pilot.
- `VP_TURN_LEADS=<gentle>,<sharp>,<ceiling>`: the aircraft's taxi-turn leads for the flight's
  manager, which the app wires from the aircraft definition (the Fenix A320: `1.3,1.7,45`). Unset
  keeps the manager's defaults (1.2, 1.2, 30), as every earlier run flew.

`VP_NOSE=<metres>` gives the flight's manager the nosewheel's distance ahead of the position (11.6 an A320, 27.7 an A350-1000), so
holds are taken by the nose ([HLD-30](invariants/hold-abeam.md#hld-30)). Unset, no distance is known, as every earlier run flew. The
checks that measure a stop from the aircraft (`HP_HELD_AWAY_FROM_POINT`, `HOLD_FAR_BEFORE_RUNWAY`, `HOLD_FOR_RUNWAY_END`,
`DEST_RUNWAY_ENTERED_UNHELD`, `RUNWAY_CROSSED_UNANNOUNCED`) allow that much more. `VP_STOP_AT_STOP=1` flies a pilot who stops wherever
the countdown says "Stop." and waits there: `STOP_NOT_HELD` when guidance does not take that as the hold.

`VP_LINEUPTRACE=1` adds to a `--trace` the runway lineup five times a second: heading, the heading
the tone steers to, the error, the pan and the position in the runway frame.

## The pilot model

`PilotModel`: 0.3 s reaction lag; yaw rate from the pan, limited by speed (0.15 g lateral, max
15°/s) and yaw acceleration; holds heading when the tone is silent; 15 kt taxi, 9 kt on a hard
pan, 10 kt after "Slow…". In **lineup** (precision tone: 1° activation / 15° full pan) it reads the
pan as an error estimate and corrects proportionally: the turn-hard-on-any-pan taxi model
limit-cycles against a precision tone. That was first written off as a harness artifact. It is
not: the pilot's own logs of 2026-11-22 to 28 show real lineups swinging past the target (9 of 10,
KATL 27R by 53°, then 23° and 15° back and forth), which is what the lineup tone's yaw-rate lead
([STR-25](invariants/taxi-steering.md#str-25)) answers. It stops at
hold shorts and presses Continue after 2 s, stops on "Lined up", and follows the rollout tone at a
decelerating speed (Normal/End exits 18 kt at the junction, High-speed 35 kt).

**The delayed lineup pilot** (`VP_LINEUP_REACTION`, `PilotModel.Delayed`) flies the runway
lineup's opening turn the way that KATL turn was flown: a full pan commands the maximum yaw rate
(21°/s, a 10 m turn radius at low speed, 0.20 g), the pan is heard the given seconds late, the yaw
rate changes by at most 7.3°/s per second (19°/s lost in 2.6 s). Once that opening turn has
stopped (the yaw back under 0.3°/s after 3°/s or more, whether or not the nose swung past the
target) it is the standing careful pilot again, as the real corrections shrank. The whole runway
lineup is taxied at 10 kt under this variable, so the old tone and the new are flown by the same
pilot rule at the same speed. It reproduces the size of the FIRST swing, not a human's later
corrections: a pilot who stays that late and that hard never settles on any tone. Fly it at
`1.3` (that turn) and at `0.4` (a needed lead of about 1.1 s at 10°/s, the median of the 16 logged
Fenix swings).

## What it checks, and how much to trust each

| finding | meaning | confidence |
|---|---|---|
| `LANDING_FALSE_MISS` | "Missed X" / retarget while the pilot followed the tone. The detail says how far the pilot was from the route and where the route leaves the centreline | high when on-route ≤ 5 m |
| `STRAIGHT_MISS_NOT_CALLED` / `_LATE` / `STRAIGHT_ROLL_ARRIVED` | rolling straight past is not called, called > 200 m late, or reported as vacated | high |
| `LANDING_NOT_ARRIVED`, `LANDING_RAN_OFF_END` | never reached an arrival | medium — check the trace |
| `EXIT_ROUTE_HAIRPIN` | the route off the runway turns > 120° within 150 m of the handoff: an exit listed for this direction that needs a U-turn (KPHL 35 E4) | high |
| `HANDOFF_ROUTE_STARTS_BACKWARDS` | the handoff route's first leg points > 120° off the heading | high |
| `UTURN_SPOKEN_ON_RUNWAY` / `UTURN_ON_FLAGGED_TURNBACK_EXIT` | "Make a U-turn" spoken on the runway — on an unlabelled exit (a bug) or one the list labels "(sharp turn back)" (warned) | high |
| `TOUCHDOWN_NAMES_OTHER_TAXIWAY` | at touchdown the first guidance line names a taxiway that is not the chosen exit ("Taxiway A. Steering guidance active." before "…exit taxiway C9") | high (every landing) |
| `OFF_ROUTE_WARNING_ON_ROUTE` | "Warning: approaching runway X, off route" with the aircraft ≤ 15 m from its route | high |
| `HOLD_LINE_CALLED_BEHIND` | "Passing the X hold line." about a line every node of which within 45 m is behind the pilot, or "Crossing X." about one with no runway named X entered in the next 150 m | high for "Passing"; "Crossing" over-reports a route that turns round and crosses through the line, the U-turn taking more than 150 m (KORD 10L P4) |
| `CROSSING_CALLED_NO_RUNWAY` | "Crossing X." and no runway pavement in the next 200 m of travel | medium: any runway clears it, so a call naming the wrong runway (LTFM "17R at B9B" before 17L) is not caught |
| `HOLD_LINE_CALL_REPEATED` | the same hold-line call twice within 150 m with no hold stop between | medium: a route through the same line twice by design repeats it (OTHH "P6, P7, P6") |
| `NOSE_PAST_HOLD_LINE` | with `VP_NOSE`: held with the nose more than 2 m past the line, not at a line come to from its own runway ([HLD-30](invariants/hold-abeam.md#hld-30)) | high |
| `STOP_NOT_HELD` | with `VP_STOP_AT_STOP=1`: stopped at the countdown's "Stop." for 14 s and guidance still taxiing, so Continue does nothing | high |
| `RUNWAY_CROSSED_UNANNOUNCED` | a runway entered on the way (not the destination) with no "Crossing" naming it from 150 m before the entry to 100 m after | information: hundreds on every build, from routes along a runway with no stop and calls spoken earlier; read the A/B difference |
| `WRONG_TURN_SILENT` | a deliberate wrong turn reached a runway hold line with no warning | high |
| `MISSED_TURN_STOPPED_BEHIND_LINE` | `missturn`: stopped for the hold short more than 26 m from its node while more than 10 m farther from the hold's runway than the node is (the harness's own sum against `RunwayIncursionWatch.GuardedRunway`): a stop on the taxiway the pilot never left | high |
| `MISSED_TURN_STOPPED_AT_LINE` / `_HELD_IN_CIRCLE` / `_REROUTED` / `_NOTHING` | `missturn`: stopped beside the node but as near the runway as it is, or at a hold that guards no runway; stopped inside the 25 m circle; answered by the off-route recalculation ("Route changed", or "Off route." with why the route was kept); neither within 300 m | information |
| `HOLD_STOP_ON_RUNWAY_PAVEMENT` | the pilot stopped for a hold short while standing on runway pavement (`RunwayShape`) | high |
| `RUNWAY_ENTERED_UNHELD` / `DEST_…` | runway pavement entered > 250 m after the last hold (edge flicker and lineup onto the destination runway excluded) | medium |
| `CLEARANCE_ROUTE_DETOUR` | the constrained router over the shortest route's own taxiway names is 1.3× + 200 m longer — usually unnamed connectors a clearance cannot name vs the `FindRunwayBridge` 200 m cap (PGUA "via A": 450 m of unnamed connector) | medium, often by design |
| `TAXI_RECALC_WHILE_FOLLOWING` | "Route changed" while following the tone | medium |
| `TAXI_OFF_PAVEMENT`, `LANDING_OFF_PAVEMENT` | > 12 m beyond the nearest taxi edge's half-width | **low** — the graph has no apron polygons, so open aprons read as grass |
| `LINEUP_WRONG_PLACE` | "Lined up" > 120 m along the runway from where the pilot selected (the intersection's listed distance; the full-length lineup point) | medium — a precise lineup turn at 6 kt takes 30-60 m |
| `HOLD_NAMED_OTHER_RUNWAY` / `HOLD_FAR_BEFORE_RUNWAY` / `HOLD_WITHOUT_RUNWAY` | the stop named a runway other than the one then entered; it was > 220 m before it; or a runway stop was never followed by any runway | high |
| `HOLD_FOR_RUNWAY_END` | a stop naming a runway the pilot then passed round the END of, never on its pavement: within 220 m after the stop the track changed side of that runway's extended centerline, up to 150 m beyond its pavement end, where the graph has a hold line of that runway on each side of it within 200 m (`DepartureRig.HoldLineOnEachSide`; without the two lines it is a taxiway looping round an end, and the stop stays a `HOLD_WITHOUT_RUNWAY`), and did not enter that runway in the 150 m after that (a lineup that swings round the threshold stays an ordinary entry stop). The flight's last stop, when it is for the destination runway, is never relabeled: a lineup that never reaches the pavement stays `HOLD_WITHOUT_RUNWAY`. The harness's own sum from the track flown; such a stop is no `HOLD_WITHOUT_RUNWAY`, and passing the end answers a "Crossing runway X." call for that runway (no `CROSSING_CALLED_NO_RUNWAY`) | information: an end crossing between the runway's hold lines ([HLD-27](invariants/runway-end-crossings.md#hld-27)); read the A/B difference |
| `DEST_HOLD_FAR_FROM_ENTRY` | the destination hold is > 600 m of taxiing before the runway entry | high |
| `HOLDPICK_NOT_SET` | an explicit "hold short of runway X" the app could not set (it says so) | medium — the harness derives the picks from the SHORTEST route, the clearance route can differ |
| `HP_HELD_AWAY_FROM_POINT` / `HP_HOLD_NOT_NAMED` / `HP_ROUTE_MISSES_POINT[_WARNED]` | a named-holding-point departure held > 30 m from the painted line picked / held there without naming it / the route never passes it (`_WARNED`: the app said so) | medium — hold placement stays navdata-authoritative by design, and a painted line BEYOND the navdata hold is correctly never reached |
| `CLR_{WRITTEN,SPOKEN}_{TAXIWAYS,HOLDS,RUNWAY}_WRONG` | the voiced clearance parsed to different taxiways / hold shorts / runway | high for spellable names; navdata names ATC would never say ("N-North") are noise |
| `LINEUP_LEAVES_MAPPED_PAVEMENT`, `LINEUP_NEVER_ALIGNED` | the lineup intercept leaves every mapped edge; never "Lined up" in 400 m | **low** — many sceneries stop the entry taxiway at the hold line (KIAH SA), so the ground between hold line and runway is unmapped |
| `TURN_PICK_SILENT`, `TURN_PICK_BROKE_THE_LOAD` | a Turn pick was neither applied nor said; a clearance that loads without the pick fails with it | high |
| `TURN_HONORED_WRONG_SIDE`, `TURN_MET_WRONG_SIDE`, `TURN_BOTH_SIDES_MET` | the route turns the other way onto the row's taxiway than the pick it honored or called already made (the harness's own sum of heading changes along that taxiway, a contradiction of more than 25°); both sides read as already made | high for the first two; the third is a straight-on join onto a taxiway that then bends both ways |
| `TURN_TRAVELS_THE_OTHER_ARM`, `TURN_CROSSES_THE_OTHER_ARM` | a route that honored a pick later runs along, or passes a node of, the arm of that taxiway the pick turned away from (worked out by the harness from the graph; the destination node does not count) | high — refused by the app since the sixth round, so either is a regression |
| `OFFCHART_NOTE_MISSING`, `TURN_CHARTED_NOT_CONFIRMED` | an off-chart leg, or a charted pick that changed the route, with no word of it at load | high |
| `TURN_PICK_LOST_WHILE_FOLLOWING` | "was missed" or "could not be kept" while the pilot followed the tone | medium — exit→gate plans start facing away from their route, and a first-row pick at a stand is judged from the harness's arbitrary start heading |
| `OFFCHART_LEG_NOT_TAXIED`, `OFFCHART_LEG_NOT_ANNOUNCED`, `OFFCHART_LEG_OFF_PAVEMENT` | arrived without coming within 25 m of the middle of the leg; a leg of 40 m or more that is not the route's first segment taxied with no "Off-chart leg" sentence; more than 12 m beyond the nearest taxi edge while on the leg | medium; the last is **low**, as `TAXI_OFF_PAVEMENT` (the app's own pavement map has the aprons this index lacks) |
| `HOLD_COUNTDOWN_LATE` / `HOLD_COUNTDOWN_MISSING` | the first hold-short countdown line came more than 30 m (along the route) after the outer tier (15 s at the speed then, 300 to 600 ft) was crossed while taxiing, or no countdown line came before the stop at all. The harness measures the distance itself, through every segment to the next segment ending at a hold short (`CountdownTiming`). In `legends` and `crossthenhold` the next stop can also be the leg's end (judged when the leg ends) or a stop cleared across (judged once the cursor is past it), each by its own words ("Hold at", "Route ends", "Runway 04L at C in") | high |
| `HOLD_CALLED_PASSING_BEFORE_STOP` | "Passing the … hold line." or "Crossing runway …" said within 80 m before stopping at a line the countdown names the same way | high for the next stop's own node; the remaining cases are a second hold node of the same line passed before the stop |
| `TURN_NOW_WITHOUT_ADVANCE` / `TURN_ADVANCE_OTHER_WAY` | a "… now" with no advance notice heard since the previous one though more than 150 m were taxied; an advance notice whose side (left, right, "continue") is not the side of the "… now" that follows it (`TurnTiming`) | high / medium: two junctions close together, and turns near the 20 degree "slight" threshold, read as the other side |
| `TURN_MISS_SAID_MISSED` / `_SAID_NOT_KEPT` / `_NOT_SAID` / `_NO_REROUTE` / `_NOT_FLOWN` | the miss flight: the route change said so; changed with no word about the pick; never changed in 150 m (the pilot then follows the tone again); the pilot never came within 5 m of the junction | information; `_NOT_SAID` is the known limit (a pick counts as made once the segment index passes its join) |
| `LEGEND_PICK_INDEX`, `LEGEND_OFFCHART_SPLIT`, `LEGEND_ENDS_OFFCHART` | a `legends` route as loaded: a Turn pick's segment indices no longer name its departure and join nodes; two off-chart segments in a row (the stop split the leg); the route ends on an off-chart leg. A leg that ends on a kept pick's own link (no node before its turn could stop it, TWH-2) has no segment from the join and is not reported, nor is an off-chart leg that ends the route with its pick kept, so announced | high |
| `LEGEND_DROPPED_PICK_SPOKEN` | a `legends` leg ends before its picked turn (the pick is off the route, refused by nothing: `SILENT`), yet the load said "… onto taxiway A, as picked." or an off-chart note for it | high: the pilot would hear about a turn never made |
| `LEGEND_PICK_NOT_FIRST_JUNCTION`, `LEG_PASSES_B_JUNCTION`, `LEG_PICK_LINK_CROSSES_B`, `LEG_PASSES_B_IN_RUNWAY_MARGIN` | the route passes a node on B before its stop: between a pick that changed the route and the stop; without such a pick; on the charted link to the picked turn, before it; at a node inside a runway's clear margin, which the app skips by design (the leg then holds short of a later meeting) | high. Judged along the route, not by a walk of the graph, which at a Y-shaped junction goes back up the branch the route left (EGLL A9E); every node on B is classified, each with its own finding, so an informational one cannot hide a later breach |
| `LEG_NOT_ENDED`, `LEG_AT_OR_PAST_JUNCTION`, `LEG_ROUTE_REFUSED`, `LEG_JUNCTION_NOT_FOUND`, `LEG_APP_JUNCTION_UNREAD` | no `ProgressiveHold` before the time budget, or 15 s stopped after "Stop." with nothing held; ended or stood at or past the junction; the load refused; no node on B within 400 m of the stop; the app's junction (`_destinationNodeId`) could not be read, so the harness's own pick was measured to | medium: the pilot model brakes on every "Stop.", also a runway hold's |
| `LEG_ENDED_ON_RUNWAY` | a `legends` leg ended, or its countdown said "Slow down" or "Stop", with the aircraft on runway pavement (`RouteRunwayCrossings.RunwayUnder`, no margin) | high: a leg never ends on a runway, and BA never asks for a stop on one (spec 8.5, 8.8) |
| `XC_HELD_AT_CLEARED_CROSSING`, `XC_NOT_APPLIED` | a flight with a crossing cleared (`--clear-first-crossing`, `crossthenhold`) entered HoldShort at that crossing's stop, which no longer holds for any runway; the load cleared nothing | high |
| `XC_LINE_NOT_SAID`, `XC_LINE_SAID_TWICE`, `XC_STOP_NOT_REACHED` | the aircraft came within 30 m of the cleared stop and no "Crossing runway R" was said within 100 m of it once guidance was past the stop's segment; more than one was; the flight never came within 30 m of it (a route change took it elsewhere) | high for the first two |
| `XC_APPROACH_NOT_SAID` | a fully cleared stop's line came with no "… cleared to cross." countdown before it, not counting a line passed as guidance started | medium: a stop segment shorter than the 25 m capture radius can be passed before any tier is due |
| `XC_CROSSING_SAID_BEFORE_ITS_SEGMENT` | "Crossing runway R" said while guidance was still on a segment before the stop's: the incursion watch's own line for an on-route hold node within 40 m that is not yet the countdown's, which stage 1's build already speaks before an ordinary hold short | information |
| `XC_OTHER_STOPS_DIFFER` | the hold-short stops other than the cleared one are not the same, in the same order, as the same flight's with nothing cleared | high |
| `XC_RECALC_KEPT`, `XC_KEPT_TAIL_KEPT`, `XC_RECALC_STOP_BACK`, `XC_RECALC_CLEARED_ELSEWHERE`, `XC_RECALC_STOP_MOVED_SAID` / `_UNSAID`, `XC_RECALC_ENTRY_STOP`, `XC_RECALC_CROSSED_WITHOUT_STOP`, `XC_RECALC_NOT_CROSSED` | a route change before the cleared stop: the new route clears it again at the same node (with a Turn pick's kept tail: `KEPT_TAIL`); a stop again at that node; the runway cleared at another crossing; a crossing of the runway held at another node, said ("Runway R is a stop again.") or not; the new route enters the runway instead, with a stop; crosses it with no stop (which the route change must say, HLD-17); no longer meets it | `STOP_BACK`, `CLEARED_ELSEWHERE` and `_UNSAID` high; the rest information |
| `XC_EXCURSION_NOT_FLOWN`, `XC_EXCURSION_NO_REROUTE`, `XC_EXCURSION_PICK_LOST` | the excursion flight (below): the pilot never reached the junction it leaves from; left the route and guidance never changed it; the route change said the pick was missed or could not be kept | medium: the excursion is the harness's construction (not the pick outcome DETOUR, the app's "long detour" refusal, whose CODES lines are `TURN_DETOUR`) |
| `XC_B_STOP_BEFORE_RUNWAY`, `XC_B_STOP_IN_RUNWAY_MARGIN` | `crossthenhold`: the stop for B lies before R (the route never reaches R's pavement), or inside a runway's clear margin | high |
| `KEY_EARLY_NOT_CLEARED`, `KEY_EARLY_HELD_AT_STOP`, `KEY_EARLY_LINE_NOT_SAID`, `KEY_EARLY_LINE_SAID_TWICE` | `--crossing-keys`, Continue right after the first countdown call: the press did not answer "Cleared across runway R. No stop."; HoldShort was entered at that stop anyway; no "Crossing runway R" within 100 m of the stop once guidance was past its segment, or more than one | high |
| `KEY_HOLD_NOT_RESTORED`, `KEY_HOLD_NOT_HELD_AT_STOP`, `KEY_HOLD_ON_RUNWAY_PAVEMENT` | the crossing cleared, the Hold short key right after the first "… cleared to cross.": it did not answer "Holding short of …"; the stop put back was never held; held there with the aircraft on runway pavement (`RunwayUnder`, no margin, any frame of that hold) | high |
| `KEY_PAST_NOT_SAID`, `KEY_PAST_HELD_AT_STOP` | the crossing cleared, the Hold short key just past the line: it did not answer "Past the hold line of …"; HoldShort was entered at that stop after it | high |
| `KEY_EARLY_NOT_PRESSED`, `KEY_HOLD_NOT_PRESSED`, `KEY_PAST_NOT_PRESSED` | the press never came: no countdown call for the stop heard while taxiing on its segment, no "cleared to cross" for it, never more than 10 m past it; nothing else of that flight is judged | information: the stop entered in the frame of its first call, a line passed as guidance started, or a route change before the stop |

## Approaches (visual guidance)

The `approach` mode flies visual guidance the way the other modes fly taxi guidance: through the
real `VisualGuidanceManager`, with simulated time and no audio, steered only by what a blind pilot
gets. It was built on 2026-11-02 as the first stage of the visual guidance redesign, to record how
today's guidance behaves before any of it changes. Its files are in `tools/VirtualPilot/Approach/`.

### Hooks

All of them are inert in the app (VP-1):

- `VisualGuidanceManager.HeadlessForHarness`, an instance `init` flag: `Initialize` builds no tones
  and `ProcessUpdate` runs the guidance without them.
- `DesiredPitchForHarness` and `DesiredBankForHarness`: the pitch (nose up positive) and bank
  (right positive) commanded on the last update, before the tones saturate. `PhaseForHarness` names
  the guidance phase.
- `PitchDegreesFromSimConnect`, `BankDegreesFromSimConnect` and `AoaDegreesFromSimConnect`, which
  MainForm's `VISUAL_GUIDANCE_*` handlers also call, so the harness converts SimConnect's attitude
  exactly as the app does.
- Every clock read in `VisualGuidanceManager` goes through `SimClock.UtcNow`;
  `VisualGuidanceHarnessHookTests` pins it, and pins left and right on two runways.

### The runways, the aircraft and the pilot

Four synthetic runways replace the navdata database, each with 2 nm of runway past its landing
threshold. A and B fly the full matrix; C and D only the DATUM family (see "Scenarios"). The harness's
frame starts at the landing threshold and measures the path at the runway's own angle, both worked out
in `ApproachRunways` rather than taken from the app, so visual guidance aiming at the runway end, or
flying the wrong angle, shows as path error.

| runway | landing threshold | true course | variation | magnetic course | elevation | displaced threshold | ILS / PAPI angle, path |
|---|---|---|---|---|---|---|---|
| A | 47.0 N, 8.0 E | 004 | 9° E | 355 (wraps through north) | 1,400 ft | none | 3° / none, 3° |
| B | 40.0 N, 74.0 W | 268 | 13° W | 281 | 20 ft | none | 3° / none, 3° |
| C | 33.6 N, 84.4 W | 270 | 5° W | 275 | 1,000 ft | 3,471 ft (KJFK 22R's) | 3° / none, 3° |
| D | 51.5 N, 0.5 E | 093 | none | 093 | 300 ft | none | none / 4°, 4° |

The aircraft is a point mass. Bank sets the turn rate (g·tan φ / V), and wings level flies a great
circle. The flight path follows the pitch minus a fixed trim angle of attack through a first-order
lag. Speed is held, as autothrust would hold it, the wind is constant, and the terrain is flat at
the threshold's elevation. There is no ground effect.

| kind | TAS | trim angle of attack | flight-path lag | pilot roll rate | pilot pitch rate |
|---|---|---|---|---|---|
| Jet | 140 kt | 5° | 2.5 s | 5°/s | 2°/s |
| Light | 65 kt | 4° | 1.5 s | 10°/s | 4°/s |

The pilot (`TonePilot`) hears the two tones, each pinned at the profile's range (±5° of bank,
±6° of pitch by default). Inside the range the pilot flies the commanded value. Past it, both pans
pin and sound alike, so for bank the pilot uses the latest callout from the last 2 s ("3 right",
"matched"); with none, they roll until the current tone pins too, then hold. The pilot acts after
a reaction delay of 0.5 or 1.0 s, cannot hear a difference under 0.5° of bank or 0.1° of pitch,
and closes the rest with a time constant of 0.5 s (bank) and 0.7 s (pitch), capped at the roll
and pitch rates above.

The speech-led pilot (`bankBySpeech`, the GUST family's `speech` runs) stands for a pilot who
leans on the callouts: its bank target is always the latest bank callout of the last 2 s, and with
none it holds its bank, even inside the tone's range. Its pitch still follows the tone. A gust
(`TonePilot.Knock`) rolls the aircraft at once, but the pilot learns of it only through what it
hears after it, a reaction delay later: until then it steers the bank it perceives, the actual bank
less the knock it has not yet heard. Without a knock the pilot's arithmetic is the same as before
gusts existed, to the bit.

A scripted turn (`ApproachScriptedTurns`, a scenario's `Turns`) stands for a pilot obeying ATC: from
each turn's time the pilot ignores the tones and turns to the heading course + the turn's relative
heading (relative to the centreline's direction abeam the aircraft), at a bank of twice the heading
error, at most 20°, at its usual roll rate and with no reaction delay, since it turns by its own
heading. Once within 1° the turn is over: the pilot rolls level and follows the tones again, acting
on what it heard while turning. Turns run one at a time, in order. The tones and callouts still
reach the measures during a turn. A scenario's `StartBankDeg` starts the aircraft and the pilot in
that bank (a press of Ctrl+V in a turn); with no scripted turn the pilot then follows the tones.

A scripted descent (`ApproachVerticalScript`, a scenario's `Descent`, added in stage 5) stands for a
pilot obeying ATC's "descend and maintain": the run starts on the descent, and the pilot ignores the
pitch tone and holds the pitch that flies it (the trim angle of attack plus the flight path angle)
until the level-off lead, |VS| × the flight-path lag, above the level. From there the pilot maintains
the level as by the altimeter: the trim angle of attack plus 0.02° per foot still to go, at most 1°
either way (the lead leaves out the pilot's own pitch-up time, so a jet levels about 40 ft low
without the correction). Once within 20 ft of the level and under 50 fpm for 2 s, the script is done
and the pilot follows the tones again. Like a scripted turn, it has no reaction delay; the bank still
follows the tone. Each run flies its own copy of the script (`ApproachVerticalScriptRun`).

Each frame the harness feeds visual guidance in MainForm's order (AGL last, which calls
`ProcessUpdate`), records the aircraft state with the command it produced, then steps the pilot
and the aircraft.

### Scenarios

Headings are relative to the centreline's direction where the aircraft starts. "Cross" is positive
right of the extended centreline, facing the runway. A start on the course is already descending
on the runway's glide path (3°, runway D's 4°), except the vectoring and turning starts, which fly parallel to it level; a
descend-and-maintain start is on its scripted descent; the others start level. Unless a row says otherwise, the frame rate is 30 a second and the reaction delay 0.5
and 1.0 s. The light runs fly with a minimum final (`MinimumFinalNm`) of 1.0 nm, the circuit-sized
final the redesign's spec gives light aircraft, and a stable gate (`StableGateFt`) of 300 ft above the
threshold, the light aircraft's gate the owner chose on 2026-11-06, each set by reflection where the
app has the field, and a flare height (`FlareTriggerWheelHeightFt`) of 10 ft of wheel height, since a
light aircraft rounds out at about 5 to 15 ft (stage 6; the field is as old as the profile, so it is
set directly). The jets keep the A320 default's 30 ft.

| family | name pattern | start | count |
|---|---|---|---|
| Final | `FINAL-{A,B}-{JET,LIGHT}-x{0,0.2R,0.2L}-h{0,+200,-200}-d{0.5,1.0}` | jet 8 nm out, light 4 nm; on the course, offset sideways and above or below the path | 72 |
| Intercept | `INT-{A,B}-{JET,LIGHT}-{L,R}{30,45,90}-d{…}` | jet 12 nm out and 3 nm to the side, light 6 nm and 1.5 nm; cutting toward the line at the angle given; at the path's height | 48 |
| Downwind | `DW-{A,B}-{JET,LIGHT}-{L,R}-d{…}` | abeam the middle of the runway (1 nm past the threshold), jet 3 nm to the side and 2,000 ft above the field, light 1.5 nm and 1,000 ft; flying the reciprocal. Not abeam the threshold itself: there, guidance's behind-the-runway test is decided by rounding | 16 |
| Wind | `WIND-XW-A-JET-d0.5`, `WIND-TW-A-JET-d0.5` | a jet final with 15 kt from the right; a jet on a 90° base from the right with the same wind behind it | 2 |
| Frame rate | `FPS-A-JET-f{20,30,60}` | the jet final on the centreline and the path, at 20, 30 and 60 frames a second | 3 |
| Step | `STEP-A-{JET,LIGHT}` | 6 nm out on the path; at 40 s the pilot holds 1° below their pitch for 10 s | 2 |
| Speed | `SPEED-A-{JET160,LIGHT90}-{R45,x0.2R-h+200}-d0.5` | the 45° intercept and an offset final at 160 kt (jet) and 90 kt (light) | 4 |
| Noise | `NOISE-A-{JET,LIGHT}-f{30,60}` | the `FINAL-A-…-x0.2R-h+200` start with the 0.5 s pilot, at 30 and 60 frames a second, with sensor noise on what visual guidance reads | 4 |
| Gust | `GUST-A-{JET,LIGHT}-g{2,4}-{tone,speech}` | the `FINAL-A-…-x0-h0` start with the 0.5 s pilot; at 40, 80 and 120 s a gust knocks the aircraft 2° or 4° left, right, left, each spread over 0.3 s of frames; `tone` is the tone-following pilot, `speech` the speech-led one | 8 |
| Vectoring | `VEC-{A,B}-{JET,LIGHT}-{L,R}-{par,away}-d0.5` | jet 10 nm out and 2 nm to the side, light 5 nm and 1 nm; flying parallel inbound (`par`) or outbound (`away`); level at the path's height | 16 |
| Far side | `FAR-{A,B}-{JET,LIGHT}-{L,R}-d0.5` | past the runway's far end (jet 4 nm, light 3 nm past the threshold), jet 1 nm and light 0.5 nm to the side, flying back toward the field, jet 2,000 ft and light 1,000 ft above it | 8 |
| Far side at speed | `FARFAST-A-JET-{L,R}-t{210,250}-d{0.5,1.0}` | the first sim flight's start (2026-11-06): 12.5 nm past the threshold, 0.5 nm to the side, flying away from the field, level 4,000 ft above it, at 210 and 250 kt TAS held (the harness keeps the speed to touchdown, so its touchdown numbers mean nothing here; the lateral ones do). With the fixed capture gain the jets overshot final 201 to 1,739 ft; with VG-28's cap none does | 8 |
| Slowing down | `SLOW-{FAR,VEC,VEC14,VEC18,INT,INT14,INT18,DW}-A-JET-{L,R}-t{210,230}-d{0.5,1.0}` | the owner's A320 visual approaches (2026-11-06), the pilot slowing as they fly (`ApproachSlowing`: 190 kt for the turns, 180 on final, 140 from 6 to 4 nm, at most 0.75 kt/s): the far side as the first sim flight at 230; a "cleared visual" flying parallel 4 nm beside final, 12, 14 and 18 nm out, at 230; ATC's 30° intercept 12 nm out at 210 and 14 and 18 nm out at 230, descending as cleared ("descend and maintain" to 2,500, 3,000 and 3,500 ft above the threshold); a downwind abeam the runway 3 nm out, 2,000 ft above the field, at 210. Steering only: the model aircraft trims at the same angle of attack at every speed | 32 |
| Too close | `CLOSE-A-{JET,LIGHT}-{L,R}-d0.5` | jet 7.5 nm out and 2 nm to the side, light 1.8 nm and 1 nm; cutting toward the line at 45°, so crossing it at 5.5 and 0.8 nm, inside the minimum final; at the path's height | 4 |
| Turning | `TURN-A-{JET,LIGHT}-{L,R}-d0.5` | the intercept start, flying parallel, level, banked 20° toward the line, with a scripted turn at 0 s to a 30° cut (Ctrl+V pressed in the turn ATC gave) | 4 |
| Heading change | `NOCROSS-A-{JET,LIGHT}-{L,R}-d0.5` | the 30° intercept start; scripted turns parallel to the course at 20 s and to a 45° cut at 60 s (the jet's new track meets final at about 7.2 nm, outside the 6 nm minimum) | 4 |
| Shallow | `SHALLOW-{A,B}-{JET,LIGHT}-{L,R}-d0.5` | jet 20 nm out and 3 nm to the side, light 10 nm and 1.5 nm; cutting toward the line at 15°, crossing it at about 8.8 and 4.4 nm; at the path's height | 8 |
| Off the path | `VERT-A-JET-{a8-h+600,a4-h+600,a3-h-400,a6-h-250}`, `VERT-A-LIGHT-{a4-h+300,a2-h+400,a1.5-h-150,a3-h-100}` | on the centreline and the course, `a` nm out, `h` ft off the path, descending at the path's angle; "Too high" is due on a4 (jet) and a2 (light), "Too low" on a3-h-400 (jet) and a1.5 (light), neither on the others | 8 |
| Descend and maintain | `DESC-A-{JET,LIGHT}-{L,R}`, `DESCHIGH-A-{JET,LIGHT}-{L,R}` | the 30° intercept start, the jet 1,000 ft and the light aircraft 500 ft above the path, with a scripted descent at 1,500 fpm (jet) or 700 (light) to a level above the threshold: `DESC` 2,500 ft (jet) or 1,300 (light), about 275 and 160 ft above the path where the cut meets final; `DESCHIGH` 3,500 or 1,900, about 1,275 and 760 ft above it, too high for the 2° steeper path to recover by the stable gate | 8 |
| Vectoring high | `VECHIGH-A-{JET,LIGHT}-{L,R}-par` | the vectoring start flying parallel inbound, level, the jet 1,000 ft and the light aircraft 400 ft above the path | 4 |
| Vectoring wide | `VECWIDE-A-{JET,LIGHT}-{L,R}-par` | flying parallel inbound, level at the path's height for the distance along, far abeam: the jet 9 nm out and 4 nm abeam, the light aircraft 4.5 nm out and 2 nm abeam ("cleared visual" from well beside final), where the path at the along-course distance is far under the planned descent; added after the stage-5 final review, so not in the baselines (227 in all) | 4 |
| Datum | `DATUM-{C,D}-{JET,LIGHT}-{h0,h+200,h-200}`, `DATUM-{C,D}-{JET,LIGHT}-INT-{L,R}30` | on runway C (3,471 ft displaced threshold) and D (no ILS, PAPI 4°), with the 0.5 s pilot: the final start on the centreline, on the path and 200 ft above and below it, and the 30° intercept start; added 2026-11-06 with VG-30 and VG-31, so not in the baselines | 20 |

The three stage-5 families (off the path, descend and maintain, vectoring high) fly runway A with
the 0.5 s pilot; their names carry no delay.

The noise (`ApproachSensorNoise`) adds independent Gaussian noise every frame to the vertical speed
(σ 30 fpm), the angle of attack (σ 0.2°) and the ground track (σ 0.2°), from one fixed seed per run,
so a noisy run repeats exactly. These spreads are assumed for a stress case; nobody has measured
them in the sim. The noise reaches only what visual guidance reads: the aircraft, the measures and
the trace keep the true values.

A run ends when the wheels touch, which is the profile's `FlareAltitudeBiasFt` below the datum, as
visual guidance itself places them. The landing is `touchdown` on the runway (2 nm by 150 ft), or
`landedShort`, `landedLong` or `offRunway`. A run also ends when the aircraft passes the runway's
far end still airborne (`pastRunwayEnd`), when visual guidance switches itself off (`vgOff`), after
900 simulated seconds (`timeout`), or 10 s after a step (`stepDone`). A far-side start begins past
the far end, so the far end ends a run only once the aircraft has been over or before the runway.

### Measures

Each scenario writes one line to `<out>.results.txt`: `VG|<name>|key=value|...`, numbers in invariant
culture, `NA` where a measure does not apply.

| key | meaning |
|---|---|
| `endReason`, `durationS` | how and when the run ended |
| `touchdownAlongFt`, `touchdownXteFt` | the touchdown point: feet before the threshold (negative = past it), and feet right of the centreline |
| `touchdownVsFpm` | the sink rate at wheel contact, feet per minute down; `NA` for a run that does not land. The model has no ground effect, so compare it between runs, not with the sim |
| `established`, `timeToEstablishS` | whether, and when, the aircraft had been within 0.1 nm of the line and 5° of the course for 3 s |
| `overshootFt` | for starts more than 0.15 nm off the line: the farthest past it, after first crossing, before established |
| `finalXteRmsFt`, `finalXteMaxFt` | cross-track on the final segment (jet 5.0 to 0.5 nm, light 3.0 to 0.3 nm), counted once established |
| `pathRmsFt`, `pathMaxHighFt`, `pathMaxLowFt` | height against the 3° path (with the profile's glidepath bias) on the same segment |
| `pitchJitterDeg`, `bankJitterDeg` | RMS of the frame-to-frame change in the commanded pitch and bank on that segment |
| `pitchRateRmsDegS`, `bankRateRmsDegS` | RMS of the commanded pitch's (bank's) rate of change on the final segment, in degrees per second. Unlike the jitter keys it does not depend on the frame rate for a smooth command |
| `maxDescentFpm` | the largest descent rate of the run |
| `bankCalloutsPerMin`, `centrelineCalloutsPerMin`, `otherCallouts` | spoken lines by kind |
| `cutOffCallouts` | lines followed by an interrupting line before their estimated end (words / 2.5 + 0.2 s; a measure only, never an app timing, VG-1) |
| `gustCalloutDelayS` | gust runs only: the mean over the knocks of the time from a knock's start to the first bank callout after it; a knock with none within 10 s counts 10 |
| `gustRecoveryS` | gust runs only: the mean over the knocks of the time from a knock's start until the aircraft's bank has stayed within 1° of the commanded bank for 1 s, counted at the start of that second; 30 if it never does within 30 s. The band is twice the pilot's 0.5° deadband: at 0.5° the pilot settles just inside the band's edge, the slowly moving command pushes it out before the second is up, and the measure read 11 s for a jet back level 2 s after a 2° knock |
| `gustXteMaxFt` | gust runs only: the largest cross-track within 30 s after any knock |
| `selfFeedback3s`, `selfFeedback10s` | step runs only: how far the command moved, 3 and 10 s after the step, per degree the pilot pitched, against its mean over the 2 s before. Positive means the command followed the pilot down; negative means it moved the other way |
| `decided` | the first decision visual guidance made (`OnFinal`, `Joining`, `Vectoring`, `Pattern`; its `DecisionForHarness`, read by reflection) |
| `decidedBankDeg` | the aircraft's bank, either way, at the first frame with a decision |
| `establishedAlongNm` | how far out (nm along the course) the aircraft was when established, by the harness's own criteria above; measured on any app |
| `joinHoldBankMaxDeg` | the largest commanded bank, either way, while the phase is `Joining` and before "Turn onto final" is spoken, outside scripted turns |
| `countdown30ErrS`, `countdown15ErrS` | the time from "Turn onto final in 30 seconds" (15) to "Turn onto final", less 30 (15) |
| `turnToEstablishedS` | from "Turn onto final" to established |
| `maxBankCmdDeg` | the largest commanded bank of the run, either way; measured on any app |
| `notCrossingCalls` | how many times "Heading does not cross final" was spoken |
| `leftJoining` | True if the phase ever went from `Joining` to `Vectoring` |

| `joinPathErrFt` | the path error at established (+ above the path) |
| `gateErrFt` | the path error when the datum first comes down through the profile's stable gate (`StableGateFt`, 1,000 ft above the threshold, 300 on the light runs; 1,000 against an app without the field) after established; `NA` when established below it |
| `pathOvershootFt` | for runs more than 50 ft off the path at established: the farthest past the path, on the other side, after first reaching it, before the flare; `NA` when it never reaches the path before the flare (or was within 50 ft at established) |
| `maxTargetClimbDeg` | the largest climb angle the vertical cue asked for (− its `TargetDescentForHarness`) while the phase is `Final`; negative when it always asked for a descent |
| `tooHighCalls`, `tooLowCalls`, `highAtFinalCalls` | how many lines starting "Too high", "Too low" and "You'll be" were spoken |
| `firstTooHighAlongNm`, `firstTooLowAlongNm` | how far out (nm along the course) the first "Too high" and "Too low" came |
| `holdEngageS` | descend-and-maintain runs only: from the scripted level-off (the script handing back to the tones) to the first update in the vertical mode `Hold` (negative if the hold came first) |
| `holdDriftMaxFt` | the largest change of altitude while in `Hold`, from the altitude where each hold began |
| `holdBreaks` | how many times `Hold` gave way to `Follow` |
| `flareStartWheelFt` | the wheel height (the datum's height less the profile's `FlareAltitudeBiasFt`) at the first update in the phase `Flare`; `NA` when the run never flares |
| `flareCallWheelFt` | the wheel height when "Flare" was first spoken; `NA` when it never was |
| `flareCalls` | how many lines exactly "Flare" were spoken |
| `maxFlareClimbDeg` | the largest climb angle the vertical cue asked for (− its `TargetDescentForHarness`) while the phase is `Flare`; negative when it always asked for a descent; `NA` when the run never flares |

The joining keys are on every line, a value or `NA`. Against an app without a decision (before stage 4
of the redesign) every one of them is `NA` except `establishedAlongNm` and `maxBankCmdDeg`; on a
stage-4 app a timing key is `NA` when its line was not spoken. The vertical keys are on every line
too. `maxTargetClimbDeg`, `holdEngageS`, `holdDriftMaxFt`, `holdBreaks` and `maxFlareClimbDeg` need the
app's vertical mode (`VerticalModeForHarness` and `TargetDescentForHarness`, read by reflection) and are
`NA` against an app without it (before stage 5); the others are measured on any app. On a stage-5 app
`maxFlareClimbDeg` reads the target the cue had before the flare, since the fixed flare pitch sets none.

### Running and comparing

```
VirtualPilot.exe approach --selftest
VirtualPilot.exe approach [--scenario TEXT] [--out file]
VirtualPilot.exe approach --trace NAME
VirtualPilot.exe approach --trace NAME --record FILE
VirtualPilot.exe approach --scenario TEXT --record FILE
VirtualPilot.exe approach --capture-gain K [--out file]
```

`--record FILE` writes the flight recording (see "Flight recordings" below) of the traced
scenario, or of every scenario `--scenario` picks, one after another. `--capture-gain K` sets visual
guidance's capture gain (deg·kt/nm, its `CaptureGainForHarness`) for every run; it is set by
reflection and refuses to run against an app from before stage 4. Stage 4's sweep also had
`--roll-in S` for a profile field `RollInTimeS`; the sweep picked 0 s and both were removed.

`--selftest` runs 38 checks of the harness itself: turn rate and direction, the 3° descent rate,
wind drift, the SimConnect signs, the north wrap, the runway geometry, great-circle flight, the
pilot's delay, roll rate, deadband and saturation, speech timestamps, the frame-rate runs, results
under a Swedish culture, the matrix size, the step measures, wheel contact, the run ending past the
runway, mirror-image downwinds, the landing classes, the rate measure reading the same at 20, 30
and 60 Hz, the noise touching only its three values with the stated spreads, a noisy run
repeating exactly, the touchdown sink rate written for a landing and `NA` otherwise, a knock that
the pilot has not yet heard staying on the bank, the speech-led pilot holding its bank without a
callout and following "3 right", the gust measures written for a gust run and `NA` otherwise, and
the flight recording reaching the harness (`record-hook`: the hook is set by reflection, so this
check is what catches a rename; against an app from before stage 3 it fails, as expected), a
scripted turn ending on its heading and the pilot rolling level after it, a start bank reaching
visual guidance on the first frame, every results line carrying the ten joining keys, a scripted
descent levelling within 60 ft of its level and holding it within 20 ft for 10 s once it hands back
to the tones (with the tones on the aircraft's own pitch), each off-the-path start at the height its
name gives, the vertical keys that need the app's vertical mode reading `NA` without it and
numbers with it (the flare's too: on a landing `flareStartWheelFt` is a number on any app,
`maxFlareClimbDeg` one exactly when it is and the app has the hook, `flareCalls` always a count), and
the light runs flaring at 10 ft while the jets keep the profile's 30 (`light-flare-height`), and the DATUM
runways (`datum-runways`: C's runway end 3,471 ft before its landing threshold and its far end 2 nm past
it, D with no ILS angle and a 4° PAPI and path, A's and B's frames starting exactly at their runway ends). The far-end check also flies a far-side start, which must not end where it starts. The
downwind mirror check counts passing the runway's far end and touching down within 100 ft of it as
the same ending, since which line the last frame crosses first is a coincidence of that frame. `--scenario` runs every scenario
whose name contains the text. `--trace` prints one scenario every half simulated second (phase,
position, path error, commanded and actual bank and pitch) with each spoken line.

`python tools/VirtualPilot/compare_approach.py BEFORE.results.txt AFTER.results.txt` compares two
runs scenario by scenario and prints `BETTER` and `WORSE` counts with up to six examples each. A
change counts as worse when `established` goes from True to False, `endReason` leaves `touchdown`,
`finalXteRmsFt` or `pathRmsFt` rises by more than 10 % and 15 ft, `overshootFt` by 100 ft,
`maxDescentFpm` by 200, `touchdownVsFpm` by 100, `pitchJitterDeg`, `pitchRateRmsDegS`, `bankRateRmsDegS` or
`bankCalloutsPerMin` by 20 %, `|selfFeedback10s|` by
0.1, `selfFeedback10s` changes sign, the touchdown point moves more than 25 ft farther from the
centreline, `gustCalloutDelayS` rises by more than 0.3 s, `gustRecoveryS` by 20 %, or
`gustXteMaxFt` by 10 % and 15 ft, or `establishedAlongNm` falls by more than 0.5 nm to below the
minimum final (6.0 nm, 1.0 for a run whose name contains `LIGHT`), `|joinPathErrFt|`, `|gateErrFt|` or
`pathOvershootFt` rises by more than 30 ft, or `holdDriftMaxFt` by 20 % and 20 ft. Better is the mirror
of each, except that a sign change of `selfFeedback10s` is always worse when the new value is more than
0.1 from zero; within 0.1 it is noise, since the vertical path (stage 5) aims at near zero. A cue that
asks for a climb on final (`maxTargetClimbDeg` above 0.05, "asks for a climb") or in the flare
(`maxFlareClimbDeg` above 0.05, "flare asks for a climb") is worse whatever it was before, even `NA`.
A third list, `CHANGED`, has the moves with no single right direction: the
touchdown point moving more than 300 ft along the runway, the end reason changing between two
outcomes neither of which is a touchdown, `decided` changing, the counts of "Too high", "Too low",
"You'll be" and "Flare" changing, the first of each warning moving more than 0.1 nm, and `holdEngageS`
moving more than 0.5 s. The harness is deterministic: two runs of one build compare as `BETTER {}`, `WORSE {}`
and `CHANGED {}`.

### Flight recordings

Visual guidance records every approach, so a flight in the sim can be measured with the harness's
own measures instead of judged by feel (VP-2, added in stage 3 of the redesign, 2026-11-04). In the
app the lines go to `%APPDATA%\MSFSBlindAssist\logs\visual_guidance_flight.log`, through the log
channel `visual_guidance_flight`, behind the usual time stamp and tags. The file rotates at 5 MB
into `visual_guidance_flight.1.log` to `.15.log` (`VisualGuidanceFlightRecord.LogOlderParts`; other
logs keep 3 parts). Measured on the flight of 2026-11-07, 65 updates a second fill 1.4 MB a minute, so
a file lasts just under 4 minutes and the sixteen together about an hour of guidance (80 MB), less at a
higher frame rate. The file grows only while visual guidance is on. An approach usually spans several
files, so a pilot sends all of them (they zip to about a sixth). The harness writes the same lines,
without the log's prefix, with `--record FILE`.

Each line starts `VGREC` and holds space-separated `key=value` fields in the invariant culture:

| line | when | fields |
|---|---|---|
| `VGREC start` | Ctrl+V (`Initialize`) | `apt`, `rwy`, threshold `lat` and `lon`, course `crs` (true) and `crsMag`, threshold `elev`, glide path `gp`, `gsBias` and `flareBias` (the profile's glideslope and flare altitude biases); since 2026-12-21, last, `ac` (the aircraft as its definition names it, spaces as `_`), `sim` (`FS2020` or `FS2024`) and `ver` (the app's version as About shows it); `ac` and `sim` are `-` in the harness |
| `VGREC f` | every update | `t` (seconds since Ctrl+V), `ph` (the phase), `lat`, `lon`, `alt` (MSL), `agl`, `gs`, `vs`, `trk` and `hdg` (magnetic), `pitch` (nose up +), `bank` (right +), `aoa`, the commands `dPitch` and `dBank`, the vertical cue's target as a rate `tFpm` and its height error against the path `altErr` (+ high), the vertical mode `vmode` (Follow, Hold, Plan, Path, Flare), its target descent angle `tgtDesc` (degrees, + down) and the learned trim `trim` (pitch minus flight path; the last three since stage 5), cross-track `xte` (nm, + right of the centreline facing the runway) and straight-line `dist` (nm) to the threshold; since 2026-11-09, last, the sim's own glideslope needle: `gsNav` (the lowest-numbered NAV radio, 1 to 4, that has a glideslope; 0 none), `gsErr` (the sim's `NAV GLIDE SLOPE ERROR`, degrees) and `gsAng` (`NAV RAW GLIDE SLOPE`, degrees), both `NaN` with none. The needle is read about once a second, so it repeats between readings; the harness never sets it |
| `VGREC say` | everything visual guidance speaks | `t`, `imm` (1: it interrupted), `text` (last, to the end of the line) |
| `VGREC state` | about once a second, since 2026-12-21; never in the harness | `t`, indicated airspeed `ias` (knots), the flap handle's detent `flapIdx`, the flaps' angle `flapDeg` (degrees), the left main gear `gear` (percent down), the wind `windKt` and the direction `windFrom` it blows from (degrees true, to compare with `crs`). Both the handle and the surface are there because an add-on may drive only one. The autopilot is left out on purpose: the stock `AUTOPILOT MASTER` reads 0 on the BlueBird 757 with three autopilots engaged |
| `VGREC stop` | visual guidance off | `t`, then `ac`, `sim` and `ver` again: when the file rotates, a long approach loses its start line but never its last |

Latitude and longitude have 7 decimals, `t` 3, the angles (`pitch`, `bank`, `aoa`, `dPitch`,
`dBank`, `tgtDesc`, `trim`) 4, `xte` and `dist` 5, everything else 2. The record holds what visual guidance read, so in
the harness's NOISE runs `vs`, `aoa` and `trk` carry the noise.

`python tools/VirtualPilot/analyze_vg_flight.py RECORDING [--segment FROM,TO]` reads the file (with
its rotated older parts first), splits it into approaches at each `start` line and prints for each:
the runway, the duration and last phase; when it was established (within 0.1 nm and 5° of the course
for 3 s, as the harness counts it); and on the final segment from then (5.0 to 0.5 nm along the
course by default; use `--segment 3.0,0.3` for a light aircraft, as the harness does):

- `finalXteRmsFt`, `finalXteMaxFt` and `pathRmsFt`, as in the results line (the path from `altErr`);
- `pitchRateRmsDegS` and `bankRateRmsDegS`, how fast the commands moved;
- `followPitchRmsDeg` and `followBankRmsDeg`, the RMS of command minus actual: how closely the pilot,
  or the autopilot, flew the tones;
- the sensor noise: the standard deviation of `vs`, `aoa` and `trk` around their centred 1 s moving
  average, which is how the NOISE family's assumed spreads can be checked against the sim;

and for the whole approach `touchdownVsFpm`, the descent rate at the first frame whose wheels
(`alt − elev − flareBias`) are at or below the runway. The harness stops a run at wheel contact and
records no frame there, so when the last frame is above the runway but the next would reach it, that
next frame is extrapolated from the last two; an approach that never got that low reads NA. Then
bank callouts a minute, and last the seconds the vertical cue spent in each mode with the learned trim
at the end (`verticalModeS`, `trimDeg`; a recording from before stage 5 has no `vmode` and reads
`none`). The last line is the sim's glideslope needle: the radio and how long it had a glideslope, the
glideslope's angle, the range of `gsErr`, and the median `altErr` while the needle was within 0.05° of
centre, overall and by distance (8 to 5, 5 to 3, 3 to 1 and 1 to 0.3 nm). On an approach flown down
the ILS, by the autopilot or by hand, that median is how far visual guidance's path sits from the sim's
glideslope, which is what `GlideslopeAltitudeBiasFt` is meant to close.

The needle comes from four small SimConnect requests of their own, one per NAV radio
(`REQUEST_GLIDESLOPE_NEEDLE_1` to `_4`, ids 352 to 355, every second while visual guidance runs), not
from the guidance's own frame: a radio number or a name the sim refuses then costs that needle only.
Whether an add-on feeds the sim's NAV radios at all is per aircraft; one that keeps its ILS to itself
records `gsNav=0`.

Checked against the harness on 2026-11-04, a recording of `--trace` against the results line the
same run prints:

| run | measure | script | harness |
|---|---|---|---|
| `FINAL-A-JET-x0.2R-h+200-d0.5` | `finalXteRmsFt` | 20.7 | 20.7 |
| | `pathRmsFt` | 18.0 | 18.0 |
| | `pitchRateRmsDegS` | 0.0085 | 0.0084 |
| | `bankRateRmsDegS` | 0.0662 | 0.0662 |
| | `touchdownVsFpm` | 388 | 388 |
| `NOISE-A-JET-f30` | noise in `vs`, `aoa`, `trk` | 29.5 fpm, 0.197°, 0.198° | assumed 30 fpm, 0.2°, 0.2° |

The pitch rate differs by 1.2 % because the commands are recorded to 4 decimals. A NOISE run's
touchdown sink from the record (262 fpm) is not the harness's (366): the record has the noisy
vertical speed visual guidance read, the harness the true one.

### Baseline: today's visual guidance (2026-11-02)

Measured at 0463330e9, before any change to the guidance (the app's code is the same from f4a129b48,
which added the hooks, to the end of stage 1). Later stages of the redesign compare their own run
against it with `compare_approach.py`. While the harness is unchanged, the baseline is the run of
the harness built at 0463330e9. Once the harness changes (a fix, a new measure or scenario), the
baseline has to be flown again with the new harness against the stage-1 app: make a worktree at
0463330e9, copy the current `tools/VirtualPilot` over its own, build and run it there. That only
works while the harness needs no app hooks the stage-1 app lacks.

- Final tracking, jet: 0 ft RMS from a start on the centreline, about 21 ft from a start 0.2 nm off
  (24 runs). The median over every jet run with a final segment is 21.0 ft.
- Final tracking, light aircraft: median 368 ft. From 0.2 nm (1,215 ft) off at 4 nm, today's arc
  capture asks for about 3° of intercept near the line and is still about 590 ft off at 3 nm. It
  counts as established anyway, because 0.1 nm is 608 ft, so `established` is not a tracking
  result on its own. The light intercepts that land (the 1.0 s pilot) put the wheels down about
  350 ft beside the runway (`offRunway`, 12 runs, and one 90 kt run).
- Jet intercepts: established after about 172 s, no overshoot, final cross-track median 70 ft
  because the capture is still closing at 5 nm.
- Path: median `pathRmsFt` 10.0 ft over 130 runs (jet 5.5 ft, light 10.3 ft).
- Self-feedback: the jet's command moved 0.67° the other way per degree the pilot pitched after 3 s
  and 1.52° after 10 s (`selfFeedback` −0.671 and −1.524); the light aircraft's −0.415 and −0.741.
  The calculation from the code predicted about −1.2 and −0.6.
- Frame rate: `pitchJitterDeg` 0.0076, 0.0092 and 0.0127 at 20, 30 and 60 frames a second. A
  smooth command changes less per frame as the frame rate rises; this one changes more.
- Speech: median 15.0 bank callouts a minute (jet 26.5, light 12.4) and a median of 52 lines per run
  cut off by the next. Bank callouts can come one frame apart: "3 right", "6 right", "9 right"
  within 0.07 s.
- End reasons: 86 touchdowns, 46 past the runway's end, 13 beside the runway, 2 step runs.
- Light aircraft flare: 38 light runs float past the runway's far end. The flare commands a fixed
  6° of pitch against a 4° trim angle of attack, so the aircraft climbs out of the flare, falls back
  to final and repeats. Whether it lands at all depends on reaction timing: 34 of the 38 are the
  0.5 s pilot. The other 4 are the 1.0 s pilot's downwinds.
- Touchdown: the jets that reached final touched down 761 to 1,299 ft past the threshold (median
  1,147 ft, 67 runs); the light aircraft that landed, 1,780 to 2,844 ft past it.
- Downwinds: none of the 16 is established. Today's guidance says "Extending", flies them outbound,
  turns them in once they pass abeam the threshold, and says "Established on centerline" while they
  are still 3 nm to the side. They reach the runway's far end in the flare, wheels under 30 ft, 1,750
  to 1,960 ft beside it on their own side. The jets descend at up to 1,661 fpm on the way.
- Two quirks in the traces: "5 miles" is spoken on activation when guidance starts inside 5 nm, and
  the activation sentence is cut off by "On commanded path" in the same frame.

Stage 2 added the NOISE family and the two rate measures, so the baseline was flown again with the
extended harness against the same stage-1 app, at the commit "test(virtualpilot): sensor noise and a
frame-rate-independent smoothness measure" (`approach_baseline_v2`). Its 147 old lines are
identical to the stage-1 baseline's; `compare_approach.py` prints `BETTER {}`, `WORSE {}` and
`CHANGED {}` with 4 scenarios only in the new run. The 4 NOISE runs add 2 touchdowns (the jets) and
2 runs past the runway's end (the light aircraft). Stage 2's review then added `touchdownVsFpm`, so
the baseline was flown once more the same way (`approach_baseline_v3`, at b6f2b03e6's harness): its
lines are identical to v2's apart from the new key. Sink at touchdown: jet median 377 fpm (69
landings, at most 564), light median 80 fpm (19 landings).

Stage 3 added the GUST family and the three gust measures, so the baseline was flown once more
(`approach_baseline_v4`): a worktree at c2d7510df, whose app code is the stage-1 app's, with the
stage-3 harness copied in. With the three gust keys left out, its 151 old lines are textually
identical to v3's; the 8 GUST lines are new. The stage-2 code was flown with the same harness
(`approach_stage2_v2`), and its 151 old lines are identical to `approach_stage2`'s the same way.
Later stages compare against v4.

Stage 4 added scripted turns, a start bank, the six joining families and the ten joining keys, so
both were flown again: `approach_baseline_v5` (a worktree at c2d7510df, the stage-1 app, with the
stage-4 harness copied in) and `approach_stage3_v2` (a worktree at ca728302f, the stage-3 code).
With the ten joining keys left out, the 159 old lines of each are textually identical to
`approach_baseline_v4`'s and `approach_stage3_final`'s; on the old lines the joining keys are `NA`
apart from `establishedAlongNm` and `maxBankCmdDeg`. Against the stage-1 app the `record-hook` check
fails, as before. Stage 4 compares against both.

What today's guidance (the stage-3 code) does in the new families:

- Vectoring: all 16 established, but where today's laws happen to deliver them, not where a final
  would start. The jets flying parallel are established 4.3 nm out, inside the 6 nm minimum; those
  flying away are turned through about 150° and established 8.2 nm out. The light aircraft are
  established 0.3 nm (parallel) and 1.7 nm (away) out, and all 8 float past the runway's end.
- Far side: "Extending" flies the aircraft back toward the field (descending at up to 1,900 fpm on
  the jets), turns it in once it passes abeam the threshold, and says "On vertical profile" while it
  is still 1 nm to the side. The jets land 3,400 ft short of the threshold and 1,350 ft beside the
  centreline on their own side; the light aircraft count as established 1.4 nm past the threshold,
  over the runway, and float past its end. None is established before the threshold.
- Too close: the jets are established 2.5 nm out and land; the light aircraft are never established
  and float past the runway's end.
- Turning: today's guidance takes over during the scripted turn; the jets are established 5.8 nm out,
  the light aircraft 0.7 nm.
- Heading change: the jets are established 5.0 nm out, the light aircraft 0.6 nm; nothing is said
  when the heading stops crossing final.
- Shallow: more than 2 nm off, today's intercept law turns the 15° cut into its own 60° one (the
  owner's first complaint), so the jets are established 14 nm out instead of joining at 8.8 nm; the
  light aircraft at 4.7 nm.
- The largest commanded bank is 25° on the jets and 15° on the light aircraft.

- `pitchRateRmsDegS` on the clean jet final: 0.153, 0.275 and 0.761°/s at 20, 30 and 60 frames a
  second. A command that ran on real time would read about the same at all three.
- With noise, the pitch command moves at 27.6°/s RMS at 30 frames a second and 90.1°/s at 60 (jet;
  the light aircraft 27.8 and 90.2). The same final without noise reads 0.14°/s (jet) and 1.56°/s
  (light). Today's damping term divides the vertical speed's change by the frame time, so noise on
  the vertical speed reaches the tone almost undamped.
- Tracking with noise, at 30 and 60 frames a second: jet `finalXteRmsFt` 26.0 and 27.2 ft and
  `pathRmsFt` 23.1 and 23.0 ft (20.3 and 17.8 ft without noise); light 336.7 and 334.0 ft, and 43.9
  and 44.1 ft (368.5 and 41.0 ft without noise).

The model is simpler than the sim: a point mass, speed held, a fixed trim angle of attack, no ground
effect, flat terrain, a constant wind, no turbulence, and sensor noise only in the NOISE runs. A real
light aircraft at 6° of pitch with the power off would slow down and sink, so the float is larger
here than in the sim. It is still the finding it is: the fixed-pitch flare is what the redesign
replaces.

### Stage 2: real-time limits (2026-11-04)

Every rate limit, smoothing filter and derivative in visual guidance now runs on the measured frame
time (VG-20), with the numbers it was designed with at one update a second, except the flare's pitch
rate (10°/s instead of 1.5, see "The flare" below). Measured at a6092d4c3 against
`approach_baseline_v3` (`approach_stage2`): `BETTER` pitchJitterDeg down 111, pitchRateRmsDegS down
118, now touches down 7, bankRateRmsDegS down 40, |touchdownXteFt| down 12, bankCalloutsPerMin down 4,
|selfFeedback10s| down 1; `WORSE` bankRateRmsDegS up 7, maxDescentFpm up 9; `CHANGED`
touchdownAlongFt moved 31, endReason 5.

The plan's three acceptance checks:

- **A, lateral: passed.** No `finalXteRmsFt`, `overshootFt` or "no longer established" line, and no
  touchdown farther from the centreline. Jet `finalXteRmsFt` moved by −3.6 to +2.7 ft (median +0.2)
  over 70 runs; the median is 21.8 ft against the baseline's 21.2. On the 24 jet finals started
  0.2 nm off it rose by 0.1 to 0.8 ft, and their worst point on the final segment by up to 20.5 ft
  (runway A, 0.2 nm left, 1.0 s pilot: 47.3 to 67.8 ft). The largest rise is a noise run:
  `NOISE-A-JET-f30` 26.0 to 28.7 ft (+10.4 %, under the compare rule's 15 ft); its 60 frames a
  second twin improved, 27.2 to 23.6 ft.
- **B, frame rate: five of six checks passed, one failed.** On `FPS-A-JET-f{20,30,60}`,
  `bankRateRmsDegS` is 0 at all three, `finalXteRmsFt` 0.0 and `pathRmsFt` 2.4 ft at all three, and
  the noisy jet's `pitchRateRmsDegS` is 0.1073 and 0.1072 at 30 and 60. The failure:
  `pitchRateRmsDegS` on the clean finals is 0.0185, 0.0226 and 0.0313°/s (max/min 1.69, limit 1.10).
  A per-frame dump shows all of it is two steps at 1 nm, where the vertical law switches to holding
  the natural descent rate (`GLIDESLOPE_LOCK_DISTANCE_NM`): +0.043° entering the lock and −0.012°
  one second later, when that step leaves the 1 s derivative window. The steps are the same size at
  every frame rate; a fixed step adds to an RMS rate as the square root of the frame rate (√3 = 1.73,
  measured 1.69), and without the two steps the measure is 0.0002°/s at all three. Stage 4 removes
  the lock. A 0.04° step is about 2 Hz on the tone.
- **C, calmer: passed.** `pitchRateRmsDegS` with noise fell from 27.6 to 0.107°/s (jet, 30 frames a
  second), 90.1 to 0.107 (jet, 60), 27.8 to 0.135 (light, 30) and 90.2 to 0.136 (light, 60). The
  bank command with noise also calmed: `bankRateRmsDegS` 8.5 and 17.0 to 2.6 and 2.8°/s (jet), 6.6
  and 13.0 to 2.5 and 2.8 (light).

Since A passed at the design values (S0), the plan chose S0 and needed no sweep. The sweep was flown
anyway, for information, with the bank rate in the default profile and the two cross-track
constants changed. It was flown before the flare fix; its columns measure the final segment, which
ends before the flare.

| id | bank rate (°/s) | cross-track rate window (s) | its smoothing per second | median jet `finalXteRmsFt` | jet 0.2 nm finals: RMS change | worst-point change | noisy jet `bankRateRmsDegS` f30 / f60 |
|---|---|---|---|---|---|---|---|
| baseline | 3 (per update) | 5 samples | 0.85 per update | 21.2 | | | 8.49 / 16.97 |
| **S0** (chosen) | 3 | 4.0 | 0.85 | 21.8 | +0.1 to +0.8 | −0.1 to +20.5 | 2.64 / 2.80 |
| S1 | 3 | 1.0 | 0.85 | 21.8 | +0.2 to +1.0 | +0.2 to +21.1 | 2.64 / 2.80 |
| S2 | 3 | 1.0 | 0.5 | 21.4 | +0.1 to +0.4 | +0.2 to +7.7 | 2.64 / 2.80 |
| S3 | 6 | 1.0 | 0.5 | 21.2 | −0.1 to +0.6 | 0 to +3.0 | 4.64 / 5.27 |
| S4 | 10 | 1.0 | 0.5 | 21.1 | −0.2 to +0.6 | −0.9 to +1.3 | 6.48 / 8.03 |
| S5 | 10 | 0.5 | 0.2 | 21.2 | −0.1 to +0.7 | 0 to +14.3 | 6.48 / 8.03 |
| S6 | 90 | 0.15 | 0.0076 | 21.2 | −0.1 to 0 | 0 | 8.49 / 16.97 |

Every row passes A and C and fails B the same way. S6 reproduces today's lateral behaviour at 30
frames a second exactly, as expected. S2 keeps the profiles' bank rates and tracks the 0.2 nm finals
a little tighter than S0 (on the run that moved most, runway A, 0.2 nm left, 1.0 s pilot, its worst
point is 54.2 ft against S0's 67.8 and the baseline's 47.3), but speaks more bank callouts on
`FINAL-B-JET-x0.2R-*-d1.0` (13.43 a minute against S0's 11.15 and the baseline's 12.85). S3 to S5
double or more every aircraft's bank rate and make the bank command under noise 1.7 to 3 times
rougher.

**The flare.** Stage 2's review found that the flare's pitch limit, 1.5°/s in the 1 Hz design, had
become real: a jet passes the 30 ft flare height about 2.4 s before touchdown, and the cue needed
2.7 s to rise from about 2° to the 6° flare pitch, so it finished after the wheels touched. Before,
it jumped there in two frames. With `touchdownVsFpm` added, the effect measured, against
`approach_baseline_v3`:

| flare pitch rate (°/s) | landings > 100 fpm firmer | jet sink at touchdown, median / max (fpm) | light sink, median (fpm) | light landings |
|---|---|---|---|---|
| baseline (a jump in two frames) | | 377 / 564 | 80 | 19 |
| 1.5 (the design, run on real time) | 101 | 608 / 748 | 360 | 39 |
| 5 | 30 | 426 / 605 | 249 | 39 |
| **10** (chosen) | 0 | 396 / 576 | 91 | 26 |
| 999 (no limit) | 0 | 377 / 556 | 145 | 19 |

10°/s is the slowest rate tried with no landing more than 100 fpm firmer than the baseline: the jets
are 2 to 56 fpm firmer (median +28), the light aircraft 58 fpm softer to 18 fpm firmer (median +9).
The cue now reaches the flare pitch in about 0.4 s. `The_flare_cue_reaches_the_flare_pitch_within_half_a_second`
pins it. Stage 6 replaces this flare.

Every other `WORSE` and `CHANGED` line, explained:

- `bankRateRmsDegS` up (7 light intercepts): 0.0012–0.0021 to 0.0016–0.0028°/s, the 20 % rule on
  values near zero.
- `maxDescentFpm` up (the 8 jet downwinds, 1,533 and 1,661 to 1,902 and 1,993 fpm, and the 160 kt
  intercept, 1,079 to 1,340): both start level while the vertical law asks for a descent at once (the
  downwinds 2,258 ft above the path, target 1,500 fpm; the intercept about 850 fpm). The command is
  built from the smoothed vertical speed, which now has its designed 3 s smoothing instead of about
  0.1 s, so it keeps asking for more descent until the smoothed rate catches up, and the pilot passes
  the target. This is the vertical-speed law stage 4 replaces, and on the downwinds the Extending
  phase stage 4 replaces too.
- Now touching down (7: the 6 light finals starting 200 ft low with the 0.5 s pilot, and
  `NOISE-A-LIGHT-f60`): they balloon out of the fixed 6° flare as before, and now land on a later
  cycle, 6,030 to 6,640 ft past the threshold, at 249 to 274 fpm, where before they floated past the
  end.
- `endReason` pastRunwayEnd to offRunway (5 jet downwinds): they now touch down at about 190 to
  260 fpm, 1,640 to 2,060 ft beside the runway near its far end, where before they passed the end in
  the flare about as far beside it: today's Extending, which stage 4 replaces.
- `touchdownAlongFt` moved (31): the light aircraft with the 1.0 s pilot (18 finals, 12 intercepts)
  balloon out of the fixed 6° flare one more time before the wheels catch, and land about 1,800 ft
  further along (for example 2,234 to 4,077 ft past the threshold), still on the runway and at about
  the same sink; one 90 kt light run lands 400 ft further along. Jets touch down 839 to 1,197 ft past
  the threshold (761 to 1,299 before).
- `|touchdownXteFt|` down (12 light intercepts with the 1.0 s pilot): landing later on the same
  slowly converging track, they touch down about 35 ft closer to the centreline (for example 369 to
  332 ft beside it).
- Self-feedback: the jet's command moves 0.18° the other way per degree pitched after 3 s (0.67
  before) and 1.37° after 10 s (1.52); the light aircraft's 0.09 and 0.69 (0.42 and 0.74). The
  vertical-speed law still runs away from the pilot over 10 s; stage 4 replaces it.

### Gusts with today's callouts (2026-11-04)

The GUST runs flown on the stage-2 code (`approach_stage2_v2`), before stage 3 changes when bank
callouts are spoken. These are the numbers stage 3's callout gate is measured against.

| run | first callout after a knock (s) | recovery (s) | worst cross-track after a knock (ft) | bank callouts a minute | lines cut off |
|---|---|---|---|---|---|
| jet, 2°, tone | 0.09 | 1.10 | 26.8 | 29.4 | 85 |
| jet, 2°, speech | 0.08 | 2.08 | 57.5 | 11.7 | 27 |
| jet, 4°, tone | 0.07 | 1.57 | 34.0 | 26.0 | 75 |
| jet, 4°, speech | 0.04 | 10.91 | 50.3 | 14.6 | 38 |
| light, 2°, tone | 0.12 | 1.13 | 26.1 | 13.9 | 57 |
| light, 2°, speech | 0.07 | 1.13 | 30.9 | 10.7 | 39 |
| light, 4°, tone | 0.04 | 1.56 | 25.3 | 19.7 | 83 |
| light, 4°, speech | 0.04 | 11.28 | 29.2 | 16.8 | 64 |

Today's callouts answer a knock within about a tenth of a second, while it is still building: a 4°
knock is spoken as "1 right", "2 right", "3 right", "4 right" within 0.27 s, each line cutting off
the one before. The speech-led pilot takes about 11 s to recover from a 4° knock because of what
today's callouts leave out: once they have said "1 right", they stay silent while the error rounds
to the same 1, so in `GUST-A-JET-g4-speech` the pilot held about 1.4° short of the command from
41.4 to 46.6 s, until "2 right". The light runs end past the runway's far end, as their `FINAL-A`
twins do (the fixed flare's balloon).

### Stage 3: callouts, F and the recording (2026-11-04)

Since 2026-11-06 the gate described here speaks at once, the update the error changes, with no hold,
gap or wait for a steady bank (the owner's decision after the first sim flight, VG-21); this section
is stage 3's record. Bank callouts now speak through `VisualGuidanceBankCalloutGate` (VG-21), each of visual guidance's
own lines holds them back for its measured speaking time, the centreline callouts are gone, F reads
the status (VG-22), and every update is recorded (VP-2). Measured on the final code
(`approach_stage3_final`) against the stage-2 code with the same harness (`approach_stage2_v2`):
`BETTER` bankCalloutsPerMin down 129, bankRateRmsDegS down 6, |touchdownXteFt| down 4, gustRecoveryS
down 3, gustXteMaxFt down 1; `WORSE` bankRateRmsDegS up 10, gustCalloutDelayS up 8, pitchRateRmsDegS
up 7, pitchJitterDeg up 6, gustXteMaxFt up 2, finalXteRmsFt up 1, gustRecoveryS up 1,
|touchdownXteFt| up 1; `CHANGED` touchdownAlongFt moved 5, endReason 1.

How it got there. The gate as the spec and plan had it (`approach_stage3`) failed checks A and C on
the speech-led gust runs, so the stage stopped for the owner. A 3 s repeat of an unchanged callout was
then built and measured (`approach_stage3_r3`; limited to errors of 1° or more, `approach_stage3_r3b`),
and the owner removed it: "I just want the degree to be announced as soon as plane goes off course
while in final." The gate already does that: a degree off on final is spoken a quarter of a second
after the error reaches 1°. The stage's review then found the bank callouts, which interrupt, cutting
off visual guidance's own queued lines ("Visual guidance active", "Extending, turn to heading 175",
"Flare", "Touchdown", the mile calls), so each of those lines now holds the bank callouts for its
measured speaking time (VG-21).

The plan's three acceptance checks, on the final code:

- **A, final tracking: passed except for one speech-led gust run, accepted by the owner.** No
  `finalXteRmsFt`, `overshootFt` or "no longer established" line in any FINAL, FPS, NOISE, WIND-XW or
  offset SPEED run, or in any tone-led GUST run. `GUST-A-LIGHT-g2-speech` went from 14.5 to 30.9 ft: its
  pilot steers by speech alone, hears no tones, and after "1 right" sat 0.6 to 0.8° off, which the
  callouts no longer repeat. A real pilot hears that error in the tones.
- **B, quieter: passed.** No centreline callouts in any run. The median bank callouts a minute fell
  from 14.98 to 1.37, and the lines cut off by the next from 11,133 over the 159 runs (median 50) to 1
  (median 0).
- **C, gusts heard quickly: five runs passed; the three that did not are accepted.** In five GUST runs
  a knock is spoken 0.50 to 0.56 s after it starts on average (a 2° knock once, about 0.25 s after it
  settles). Three average 0.78 to 0.80 s, each from one knock in three: the light tone pilot rolls back
  so fast after its 0.5 s reaction that the error passes 4, 3 and 2 quicker than the 0.25 s hold (it
  costs that pilot nothing: recovery and tracking identical), and in the two 4° speech runs the knock
  landed on a standing error and made more than 5°, past the tone range, where the owner's rule waits
  for the bank to settle. The speech-led pilot recovers from a 4° knock far faster than with today's
  callouts (11 s to 2.5 and 2.8 s), but drifts farther in two runs (jet 4°: 50.3 to 73.8 ft; light 2°:
  30.9 to 59.6 ft), for the reason under A.

The GUST runs, today's callouts / now:

| run | first callout (s) | recovery (s) | worst cross-track after a knock (ft) | final RMS (ft) | bank callouts a minute | lines cut off |
|---|---|---|---|---|---|---|
| jet, 2°, tone | 0.09 / 0.50 | 1.10 / 1.10 | 26.8 / 26.8 | 19.2 / 19.2 | 29.4 / 2.9 | 85 / 0 |
| jet, 2°, speech | 0.08 / 0.52 | 2.08 / 1.36 | 57.5 / 41.3 | 27.6 / 19.8 | 11.7 / 9.1 | 27 / 0 |
| jet, 4°, tone | 0.07 / 0.56 | 1.57 / 1.57 | 34.0 / 34.0 | 19.8 / 19.8 | 26.0 / 2.9 | 75 / 0 |
| jet, 4°, speech | 0.04 / 0.78 | 10.91 / 2.80 | 50.3 / 73.8 | 28.5 / 32.1 | 14.6 / 8.6 | 38 / 0 |
| light, 2°, tone | 0.12 / 0.53 | 1.13 / 1.13 | 26.1 / 26.1 | 15.6 / 15.6 | 13.9 / 1.8 | 57 / 1 |
| light, 2°, speech | 0.07 / 0.51 | 1.13 / 2.09 | 30.9 / 59.6 | 14.5 / 30.9 | 10.7 / 10.1 | 39 / 0 |
| light, 4°, tone | 0.04 / 0.80 | 1.56 / 1.56 | 25.3 / 25.3 | 13.5 / 13.5 | 19.7 / 1.4 | 83 / 0 |
| light, 4°, speech | 0.04 / 0.79 | 11.28 / 2.50 | 29.2 / 28.0 | 14.5 / 18.1 | 16.8 / 10.3 | 64 / 0 |

With the repeat, the speech-led runs had tracked better than today's in every case (final RMS 16.2,
13.8, 6.2 and 15.7 ft), at a median of 5.7 bank callouts a minute and "1 right" every 3 s for about
340 s in the light 90° intercepts, where the tone pilot hovers half a degree off. The tone-led runs
fly exactly as before in every version; only what they hear changes.

Every other `WORSE` and `CHANGED` line, explained:

- `bankRateRmsDegS` up on the jet intercepts on runway B (`INT-B-JET-R30-d0.5` 0.177 to 0.316,
  `-R30-d1.0` 0.189 to 0.376, `-R45-d1.0` 0.120 to 0.145°/s): the first big callout now waits for the
  activation sentence and "Intercepting final, 3.0 miles to final" (4.4 s; "10 left" at 4.4 s instead
  of 1.0 s, while the tone already sits fully left), and in the capture turn, past the tone range, the
  pilot steers by callouts, so the path shifts. These intercepts are still closing on the centreline at
  5 nm (the baseline's finding); final cross-track 77.6 to 86.2 ft RMS on the largest, under the compare
  rule. Stage 4 replaces the capture.
- `pitchRateRmsDegS` and `pitchJitterDeg` up on the light 90° intercepts (from 0.0000 to at most 0.067°/s):
  the slow light capture is counted as established when the aircraft comes within 0.1 nm (608 ft), now
  1 to 1.4 s earlier (`INT-B-LIGHT-R90-d0.5` 300.3 to 298.9 s), so the final segment now starts just
  before 1 nm and includes the 0.04° step of the old 1 nm lock (stage 2's finding), which stage 4
  removes.
- `bankRateRmsDegS` up on light intercepts (0.0013 to 0.0027°/s): the 20 % rule on values near zero.
- The jet downwinds (`endReason` 1, `touchdownAlongFt` 5, `|touchdownXteFt|` 4 down and 1 up): today's
  Extending phase turns them past the tone range, where the pilot steers by callouts, so the new timing
  and the holds move their path. `DW-B-JET-L-d0.5` now touches down beside the runway near its far end
  instead of passing the end in the flare; four touch down 340 to 450 ft farther along and 70 to 100 ft
  nearer the centreline; `DW-B-JET-R-d0.5` lands about 1,190 ft earlier and 225 ft farther out (1,638
  to 1,863 ft). Stage 4 replaces Extending.
- `gustCalloutDelayS` up (all 8): by design. Today's callouts answer while the knock is still building
  and cut each other off; the gate speaks once, after the error has held a quarter of a second.

### Stage 4: joining final (2026-11-04)

Visual guidance now decides, once the wings are nearly level after Ctrl+V, whether the aircraft is on
final, joining (its heading crosses final at least the minimum final out: the heading is held until
the turn onto final, VG-23), vectoring (BA picks the cut), or needs the simple pattern (flown as "Unable"
until the pattern was built, below). One capture law with a speed-scaled gain turns the aircraft onto
final, and onto the pattern's downwind and base; the precision track within 0.05 nm is unchanged.

**The sweep.** The capture gain at 4200 (the old 30°/nm at 140 kt), 7000 and 10259 deg·kt/nm
(FlyByWire's), each with a roll-in time of 0, 2 and 4 s, against `approach_stage3_v2`, on the plan's
checks: A, final tracking (no `finalXteRmsFt` up, `overshootFt` up or "no longer established" on any
FINAL, FPS, NOISE, WIND-XW, STEP, GUST or offset SPEED run); B, joining holds the heading (every INT,
SHALLOW, TURN, NOCROSS, WIND-TW and SPEED R45 run decides Joining, commands under 0.5° of bank before
"Turn onto final", hears it, is established, never leaves Joining; NOCROSS hears "Heading does not cross
final" once; TURN decides under 5° of bank); C, vectoring reaches final (VEC and the light CLOSE runs
established at least the minimum final less 0.5 nm, jet, or 0.3 nm, light; no overshoot over 600 ft
outside the pattern runs; jet intercepts established 5 nm out or more; the light 90° intercepts
established sooner than at stage 3); D, the countdown (|error| median ≤ 3 s and worst ≤ 5 s at 30 s,
2 and 3 s at 15 s); E, no commanded bank over 25°. First round, with BA picking its cut as if the
aircraft already flew it:

| gain | roll-in | A | B | C | D | E | median time to establish |
|---|---|---|---|---|---|---|---|
| 4200 | 0 / 2 / 4 s | fail 1 / 6 / 27 | fail 1 | fail 18 | fail | pass | 174 / 181 / 188 s |
| 7000 | 0 / 2 / 4 s | pass | pass | fail 2 / 2 / 3 | fail (30 s call 6.6 to 8.6 s off) | pass | 139 / 147 / 144 s |
| 10259 | 0 s | pass | pass | fail 4 | pass | pass | 129 s |
| 10259 | 2 s | pass | pass | fail 2 | pass | pass | 129 s |
| 10259 | 4 s | pass | pass | fail 6 | pass | pass | 132 s |

None passed. At 10259 with no roll-in only the four jets vectored from 2 nm beside a 10 nm final,
flying parallel, fell short: established 5.43 to 5.46 nm out against 5.5. BA picked its 30° cut from a
sum (`AlongToEstablishNm`) that assumes the aircraft is already on the cut, and from parallel the turn
onto it took about 20 s and 0.7 nm along final while closing 0.13 nm. At 4200 the jets on 30° cuts were
established 4.6 nm out; at 7000 the light aircraft starting too close were never established. The
stage stopped for the owner, who chose (2026-11-04) to have BA count the turn onto its cut, from the
aircraft's own speed and bank settings (`VisualGuidanceJoin.TurnOntoCut`: rolling in and out at the
profile's bank rate to at most its largest approach bank). Second round:

| gain | roll-in | A | B | C | D | E | median time to establish |
|---|---|---|---|---|---|---|---|
| 4200 | 0 / 2 / 4 s | fail 1 / 6 / 27 | fail 1 | fail 14 | fail | pass | 170 / 176 / 184 s |
| 7000 | 0 / 2 / 4 s | pass | pass | fail 2 | fail (5.3 to 7.2 s) | pass | 139 / 147 / 144 s |
| 10259 | 0 s | **pass** | **pass** | **pass** | **pass** | **pass** | **128 s** |
| 10259 | 2 s | pass | pass | fail 2 | pass | pass | 129 s |
| 10259 | 4 s | pass | pass | fail 2 | pass | pass | 132 s |

**The pick: FlyByWire's gain, 10259, with no roll-in**, the only combination that passes all five.
The roll-in time was removed with its profile field, `--roll-in` with it (plan decision 7). Two
defects in the first round were fixed before it, each with a failing test: joining's wings-level
command followed the aircraft's bank down at the rate limit after a press in a turn, and a vectored
aircraft's countdown was timed on the few degrees it had while still turning onto its cut, which said
"30 seconds" up to 20 s late on the light 0.2 nm finals.

**The final run** (`approach_stage4`, the same as the pick's sweep run):

- A: no line. Final tracking is far tighter where the old arc capture was slow: the offset finals' median
  `finalXteRmsFt` 189.9 to 28.9 ft (`FINAL-A-LIGHT-x0.2R-h0-d0.5` 362 to 41 ft), the intercepts' 316.8
  to 19.3 ft.
- B: all 67 runs decide Joining; the largest commanded bank before "Turn onto final" is 0.00°; from
  "Turn onto final" to established a median 35.9 s, at most 56 s; every NOCROSS run hears "Heading does
  not cross final" once; the TURN runs decide at 4.93 to 5.00° (printed to two decimals; the app decides
  only under 5°).
- C: the vectored jets are established 5.64 to 8.53 nm out, the light ones 2.93 to 3.63 nm, the light
  aircraft starting too close 0.73 nm (need 5.5, 0.7 and 0.7); no overshoot outside the pattern runs; the
  jet intercepts are established 6.16 nm out or more; the light 90° intercepts in 107 s instead of 300.
- D: "Turn onto final in 30 seconds" a median 0.07 s off, worst 3.0 s (85 runs); 15 s 0.03, worst 1.23 s.
- E: the largest commanded bank in any run is 25.0°.

**After the checkpoint review** (a fresh reviewer, the same day) four things were fixed, each with a
failing test first: the turn onto final now comes whenever a joining track still meets final ahead of
the threshold, even inside the minimum final (before, the cue waited until 0.05 nm and then asked for a
sudden steep turn); "Unable" sits the pitch tone on the aircraft's own pitch, as joining does (before, it
asked for a dive toward the 3° path far below a far-side start); the mile calls are armed again once the
distance has gone 0.3 nm back above a mark; and while joining, banked 5° or more for a turn the pilot
makes on purpose, the bank callouts stay quiet. A to E are unchanged; against the run before the fixes
(`approach_stage4_precheckpoint`) only the pattern runs moved: flying "Unable" level, the 24 downwind and
far-side runs now fly on to the 900 s limit instead of meeting the ground, with fewer callouts and no
descent.

Against `approach_stage3_v2`: `BETTER` finalXteRmsFt down 94, bankRateRmsDegS down 88, bankCalloutsPerMin
down 56, establishedAlongNm up 38, maxDescentFpm down 26, pitchJitterDeg down 21, pitchRateRmsDegS down 19,
now touches down 11, |touchdownXteFt| down 9, now established 2; `WORSE` bankCalloutsPerMin up 80,
pitchJitterDeg up 76, pitchRateRmsDegS up 76, maxDescentFpm up 59, pathRmsFt up 50, bankRateRmsDegS up 36,
no longer touches down 19, no longer established 6, overshootFt up 2, |touchdownXteFt| up 1; `CHANGED`
endReason 28, touchdownAlongFt moved 17. Against `approach_baseline_v5`, the stage-1 app: `BETTER`
bankCalloutsPerMin down 173, pitchJitterDeg and pitchRateRmsDegS down 142, finalXteRmsFt down 94,
bankRateRmsDegS down 92, establishedAlongNm up 40, now touches down 17; `WORSE` maxDescentFpm up 65,
pathRmsFt up 50, bankRateRmsDegS up 39, pitchJitterDeg and pitchRateRmsDegS up 32, no longer touches down
18, gustCalloutDelayS up 8 (stage 3's, by design), finalXteRmsFt up 1 (stage 3's speech-led gust run).

Every `WORSE` and `CHANGED` line against stage 3, explained:

- **The vertical side of joining** (pathRmsFt up 50, maxDescentFpm up 59, no longer touches down 16 of the
  19, pitchJitterDeg and pitchRateRmsDegS up on the INT, TURN, NOCROSS, SHALLOW and SPEED R45 runs): by
  design. While joining, the altitude is ATC's or the pilot's, so the pitch tone sits on the aircraft's
  own pitch, and the harness's pilot, with no ATC to clear a descent, stays at the height it started:
  the path's height at 12 nm (jet) or 6 nm (light). A jet joining a 30° cut reaches final about 6.8 nm
  out some 1,900 ft above the path; today's vertical law then descends at up to 1,500 fpm and the jet
  floats past the runway (the 8 jet 30° intercepts, the jet TURN, NOCROSS and SHALLOW runs); the jets
  joining at 45° land about 3,500 ft past the threshold instead of 1,200 (touchdownAlongFt moved 17, all
  joining runs). The pitch
  measures rise for the same reason: the final segment starts while the law is still bringing the
  aircraft down. Stage 5's vertical path (the level hold while joining, the descent planned when
  vectoring, "You'll be 600 feet high at final") is the answer; the plan reports these, not judges them.
- **More bank callouts** (80 runs up; the median over all runs 1.6 to about 2 a minute, against 16 before
  stage 3): mostly the offset finals (48 runs, 1.2 to 2.3 a minute), which used to drift onto the line at
  the old arc's 30°/nm and are now vectored onto it with a real turn, and track far tighter for it (A);
  and the light 45° and 90° intercepts, whose capture is now a turn, not a drift. The most outside the
  pattern runs: 4.8 a minute on the short light runs starting too close (a steep turn in under 4
  minutes) and 3.6 on the jets vectored back from heading away. 56 runs went down, the pattern runs
  among them.
- **Lines cut off**: 33 runs count one line each "cut off" (stage 3: one run). None is: the measure
  estimates a line's length as words / 2.5 + 0.2 s, and "Turn onto final" (17), "Turn onto final in 30
  seconds" (4), "3 miles out" (1) and "1 mile out" (2) are followed by a bank callout exactly when their
  measured hold ends, which is the estimate or shorter (measured 1.11, 2.13, 0.99 and 0.85 s). The other
  5 are "On commanded path" followed by the next callout 1.0 to 1.2 s later, stage 3's fixed 1 s gap
  between callouts (VG-21), seen once at stage 3.
- `bankRateRmsDegS` up 36: the light intercepts and vectored light runs, from about 0.002 to 0.014°/s:
  the speed-scaled gain asks 158° of intercept per nm at 65 kt, so the light capture is quicker and its
  bank moves more near the line; the 20 % rule on near-zero values. The offset light finals went down
  from 0.30 to 0.005°/s.
- `pitchJitterDeg` up on the offset finals (jet 0.0002 to 0.0004°, light 0.0002 to 0.0015°): the 20 % rule
  on near-zero values.
- **The pattern runs** (DW, FAR, CLOSE jet: endReason 24 of the 28, no longer established 6, overshootFt
  up 2, no longer touches down 2): reported, not judged, until the pattern exists.
  They fly "Unable", heading and altitude held: the downwinds and far-side runs fly on beside or away
  from the field to the 900 s limit (`timeout`); the jets starting too close cut across final and fly on
  past the runway. Before the checkpoint review "Unable" followed the vertical law, which aimed at the
  path far below, and the downwinds met the ground about 8 nm out.
- `endReason` on the light 30° intercepts with the 1.0 s pilot (4, offRunway to pastRunwayEnd): they now
  reach final at their start height, as above, and float in the fixed flare (stage 6).
- `NOISE-A-LIGHT-f60` no longer touches down (Vectoring): a light run landing or floating in the fixed
  flare depends on timing; its tracking passed A.
- `WIND-TW-A-JET-d0.5` |touchdownXteFt| 25 to 54 ft: the 90° join with 15 kt behind it, turned onto final
  by the new law, touches down 54 ft left of the centreline (half the runway's width is 75 ft); established
  and tracked under A.

**The pattern** (2026-11-05, `approach_stage4_pattern` against `approach_stage4`). From the far side, or too
close in to turn straight onto final, BA flies a downwind on the aircraft's side, "Turn base", the
countdown on the base, "Turn onto final". The pass mark: every DW, FAR and CLOSE-A-JET run decides
`Pattern` and is established at least the minimum final less 0.5 nm (jet) or 0.3 nm (light), with
`overshootFt` at most 600 and `maxBankCmdDeg` at most 25.0, and no other scenario changes.

- The first run (`approach_stage4_pattern_v1`) met every join distance and missed on overshoot. The
  far-side jets, 1 nm beside the runway, got the narrowest downwind, two turn radii (1.225 nm at 140 kt):
  the base turn and the turn onto final ran into one U-turn at full bank and swung 496 to 643 ft past the
  centreline. The CLOSE jets, cutting toward final at 45° 2 nm beside it, turned 135° toward the runway
  onto their downwind, gave up about a mile of the room, met the base and final turns in the same update
  ("Turn base" never said) and swung 3,853 and 3,910 ft past. The far-side runs on runway A mirrored each
  other (540 and 643 ft, the same timings): not the north wrap.
- The owner chose two changes (2026-11-05): the downwind is at least as far out as the aircraft's own
  base turn plus the distance from final where the turn onto final comes (`PatternLeastDownwindNm`, 1.92 nm
  at 140 kt, 2.7 at 180, light aircraft still 1 nm); and the turn onto the downwind never passes through
  the heading straight at the centreline, turning away from the runway instead (`LegHeadingErrorDeg`).
  The mile calls were also held on the downwind and base (the far-side jets heard "3 miles out" flying
  over the field away from final).
- The final run passes. Established: downwind jets 6.15 to 6.18 nm, far-side jets 6.14 to 6.17, CLOSE jets
  6.16, downwind light 0.77, far-side light 0.74 to 0.75. No overshoot in any of the 26. Largest commanded
  bank 25.0° (the far-side and CLOSE turns), 23.7° on the downwinds. Every other scenario's result line is
  unchanged.
- The downwinds were established in 0 of 16 runs at the baseline (`approach_baseline_v5`), stage 3 and
  stage 4's "Unable"; now 16 of 16. 14 of the 26 pattern runs touch down (0 before); the 12 light runs end
  past the runway end, floating in the fixed flare from their start height, as the light joins do (stage 5's
  vertical path and stage 6's flare). Those floats say "Flare" each time the aircraft climbs back above the
  flare height, six times in a run; a light 30° join does the same, so it predates the pattern.
- Not judged by the pass mark: the countdown on the base is within 0.33 s at 30 s and 0.03 s at 15 s on the
  downwinds and CLOSE runs; on the far-side runs, whose base turn comes later, the 15 s call is up to 2.9 s
  off (the time is worked out as if the aircraft already flew the base at 90° to final, while it is still
  turning onto it, and their base is short: about 20 s from the base to the turn onto final). Bank
  callouts run 4.7 to 8.6 a minute on the pattern runs (median by family), the turns being real turns.

### Stage 5: the vertical path (2026-11-06)

The pitch tone now guides the altitude wherever BA owns it: on final it aims at a path angle, while
joining it holds the pilot's level-off, and while vectoring and on the pattern it flies a planned
descent. The harness changed first, so both baselines were flown before the app did:

- Three families (off the path, descend and maintain, vectoring high: 20 scenarios, 223 in all), the
  scripted descent, the light runs' 300 ft stable gate, and twelve vertical keys (see "Scenarios",
  "Measures" and "Running and comparing" above).
- `approach_stage4_h5`: the stage-4 app at 5047ace98 with the stage-5 harness. Against
  `approach_stage4_final` it compares `BETTER {}`, `WORSE {}`, `CHANGED {}`, and with the twelve new keys
  left out its 203 old lines are textually identical; the 20 new scenarios are only in the new run.
- `approach_baseline_v6`: the stage-1 app (a worktree at c2d7510df) with the stage-5 harness copied in.
  Against `approach_baseline_v5` the same: `BETTER {}`, `WORSE {}`, `CHANGED {}`, the 203 old lines
  textually identical without the new keys. Against the stage-1 app the `record-hook` check fails, as
  before.

Stage 5 compares against both from here. Its results come at the end of the stage.

**The vertical numbers on final** (the plan's Task 3, `approach --vertical`, the whole matrix each time,
checked by the stage's A to H against `approach_stage4_h5`). A spec value stays unless it fails a check
another value passes, or another passes every check and lowers the median `pathRmsFt` over the FINAL
h±200 and VERT runs by 10 % without raising any |selfFeedback|. B is |selfFeedback| at most 0.3 on the
STEP runs; E the largest descent at most 1.15 × the 5° rate on the FINAL, VERT and SPEED runs. G (a
stage-4 touchdown still touches down) failed 38 light runs at every setting: the flare, below.

| correction | trim | path angle | B | E | median pathRmsFt | selfFeedback10s jet / light |
|---|---|---|---|---|---|---|
| 15 s | 4 / 6 / 10 s | 1 s | fail 2 | fail 2 | 5.1 / 5.5 / 5.1 | −0.34 / −0.47 |
| 20 s (spec) | 4 s | 1 s | fail 2 | fail 2 | 7.1 | −0.22 / −0.33 |
| 20 s (spec) | 6 s (spec) | 1 s | fail 1 | fail 2 | 7.0 | −0.20 / −0.31 |
| 20 s (spec) | 10 s | 1 s | fail 1 | fail 2 | 7.0 | −0.21 / −0.31 |
| 27 s | 4 s | 1 s | fail 1 | fail 2 | 8.2 | −0.12 / −0.22 |
| **27 s** | **6 s** | **1 s** | **pass** | fail 2 | **8.4** | **−0.10 / −0.20** |
| 27 s | 10 s | 1 s | pass | fail 2 | 8.3 | −0.11 / −0.20 |
| 27 s | 6 s | 0.5 / 2 s | pass | fail 2 / 4 | 8.5 / 7.8 | −0.13 / −0.23, −0.03 / −0.14 |
| 27 s | 10 s | 0.5 / 2 s | pass | fail 1 / 2 | 8.5 / 8.1 | −0.14 / −0.23, −0.06 / −0.15 |

A, C, D, F and H passed at every setting. The pick: **a 27 s correction**, since the spec's 20 s fails B
on the light aircraft (−0.31) where 27 passes; 27 is 1.35 times 20, inside the two-thirds to one and a
half the owner allowed. The trim's 6 s and the path angle's 1 s stay: no other value passes a check they
fail, and none lowers the path error by 10 %. E fails at every setting on the two 45° speed intercepts
(160 kt 1,832 fpm against 1,630; 90 kt 989 against 917; stage 4's law reached 2,074 and 1,379): they
reach final about 1,300 ft high and the cue asks for the 2° steeper path at once; as the pilot pitches
down about 6°, the flight path lags, pitch minus flight path dips, and the learned trim dips nearly 2°
with it, so the cue overshoots the 5° for a few seconds.

Limiting how far one sample may move the learned trim (±0.5° from its value, tried and reverted) passed
E at 1,558 and 860 fpm with A to F and H still passing, but it would have the trim lag every real change
for 10 to 20 s, and the owner pointed out that real changes are frequent on final: flaps 1 or 2 with the
gear up 12 nm out on an A320, more flap steps on a 737, the gear, the speed coming back, and the light
aircraft's hand-flown speed. The owner chose (2026-11-06) to leave the learner as it is and treat E on
these two runs as a known limit, checked in the sim: the flight recording logs pitch, vertical speed and
the learned trim every update, from which the aircraft's real flight-path response time can be measured.
If the overshoot shows in the sim, the fix is to delay the pitch reading by that measured time so it
lines up with the flight path, not a guessed per-aircraft number. The light runs that no longer touch
down (G) all floated in the fixed flare at stage 4 too, coming down 3,215 to 6,640 ft along the runway;
the flare is stage 6.

**The checks added later.** J (Task 4): on DESC and DESCHIGH the hold engages within `LevelHoldS` + 1 s of
the scripted level-off, drifts at most 50 ft, and never breaks. K (Task 5): on VEC, VECHIGH and FAR every
run is established, joins between 250 ft below and 50 ft above the path, and the cue never asks for a
climb on final. I (Task 6): "Too high" on the two VERT starts built for it and no other FINAL or VERT run,
"Too low" on its two (1 to 3 calls) and no other, "You'll be ... high at final" only on DESCHIGH among
the descents, and no "Too low" while vectoring. C also fails now when a run that should converge (FINAL
and H's four VERT runs) never reaches the path: `pathOvershootFt` reads `NA` then, not 0 (the checkpoint
review).

**The final run** (`approach_stage5_final`, at the end of Task 6's code): A to K pass, 40 accepted (E on the
two 45° speed intercepts, G on the light runs). Before and after:

| | stage 1 (`baseline_v6`) | stage 4 (`stage4_h5`) | stage 5 |
|---|---|---|---|
| selfFeedback3s / 10s, jet (STEP) | −0.671 / −1.524 | −0.181 / −1.365 | 0.241 / −0.100 |
| selfFeedback3s / 10s, light | −0.415 / −0.741 | −0.086 / −0.685 | 0.182 / −0.201 |
| pitchRateRmsDegS, FPS jet at 20 / 30 / 60 fps | 0.153 / 0.275 / 0.761 | 0.0185 / 0.0226 / 0.0313 | 0.0002 at all three |
| median pitchJitterDeg, all runs | | 0.0015 | 0.0002 |
| median pitchRateRmsDegS, all runs (VERT) | | 0.045 (0.188) | 0.0046 (0.037) |
| median pathRmsFt, all runs (FINAL, VERT, vectoring and pattern) | | 45.3 (18.5, 95.1, 85.0) | 10.0 (8.5, 45.1, 15.0) |
| median \|gateErrFt\| (runs reaching the gate) | | 45.8 (188 runs) | 5.5 (220 runs) |

The lock's frame-rate step is gone: the pitch rate on the FPS runs is the same at every frame rate.

Every WORSE line against `approach_stage4_h5`, by cause:

- **Jets join under the path, by design.** A jet's plan is the 150 ft floor all the way to the join (a 20 s
  level lead at 140 kt needs 248 ft under the path), so vectoring, the pattern and the close cut-ins join
  120 to 220 ft low and the path law takes them up onto it from below: `|joinPathErrFt|` up on FINAL-JET
  x0.2 (vectoring, since 0.2 nm off counts as vectoring; −99 to −155), VEC-JET (−46 to −145) and CLOSE-JET
  (−106 to −170), and their `pathRmsFt` up (FINAL x0.2 2.4 to 9.5 ft, VEC 12.5 to 23.3). The same plan
  raises `maxDescentFpm` where the aircraft starts on or above the path while vectoring: FINAL-JET x0.2
  up to 1,382 fpm, SPEED-JET160 x0.2 1,580 (E allows 1,428 and 1,630), the NOISE runs 1,385.
- **Light aircraft joining high descend at the 2° limit**, where the old law dove at up to 1,500 fpm:
  `pathRmsFt` up on the INT, SHALLOW, TURN, NOCROSS and DESCHIGH light runs (for example INT-B-LIGHT-R30
  458 to 583 ft), all of which reach final 400 to 1,800 ft high with nothing guiding the altitude while
  joining, and now hear "You'll be ... high at final" and "Too high"; SHALLOW-LIGHT's gate error 564 to 595
  ft. Their `maxDescentFpm` up on FINAL-LIGHT h+200 (567 to 627), VEC-LIGHT (567 to 715) and SPEED-LIGHT90
  (756 to 868) is the path law's steeper correction, inside E.
- **The light vectoring and pattern cue now moves.** Where stage 4 sat the pitch on the aircraft (a
  near-still cue), the plan's level-offs and descents move it: `pitchRateRmsDegS` up on DW, FAR, VEC,
  VECHIGH, CLOSE and SPEED light runs, at most 0.38°/s (CLOSE-LIGHT), `pitchJitterDeg` at most 0.013°.
- **38 light runs no longer touch down** (G, accepted): the fixed flare, stage 6.

Two numbers to watch: the pattern jets join at −220 ft against K's −250 (the floor plus the correction's
lag on the floor's slope), and FINAL-JET x0.2's 1,382 fpm against E's 1,428.

**After the final review** (`approach_stage5_review`, 227 scenarios): the plan's cap at the path now applies
only past the join point and never under the floor (it had planned a jet 4 nm abeam 120 ft under the floor),
and the joining hold ends only when the pitch is 1.5° from both the cue and the learned level attitude. The
223 earlier scenarios read exactly as in `approach_stage5_final` (`BETTER {}`, `WORSE {}`, `CHANGED {}`).
The four VECWIDE starts, new, are checked by K: the jets join 147 ft under the path, descending at most
742 fpm and gate error 1 ft; the light aircraft 29 ft above it, gate error 33 ft. A to K pass, 40 accepted.
The baselines were not re-flown: the harness's earlier scenarios are unchanged, and the new ones have no
stage-4 counterpart to compare.

**The owner's choice on finding 3** (`approach_stage5_onpath`): vectored on or under the path, the plan
keeps the aircraft as far under the path as it was at the decision, along the final course, instead of
taking it down to the floor first. Against `approach_stage5_review` only runs that start on or under the
path change, and every changed measure is better or level: FINAL-JET x0.2 (on the path, 0.2 nm off) joins
4 ft under it at 742 fpm (was 123 ft under at 1,117), VEC-JET par +8 (was −145), VEC-LIGHT −32/−47 to
+5/+2, CLOSE-JET −169 to −25, CLOSE-LIGHT +16 to +3, VECWIDE jets −147 to +3 and light +29 to +5; the
light runs' pitch rate falls from up to 0.43 to under 0.001°/s. Two tries were measured and dropped on
the way: keeping the aircraft where it is each update (a light aircraft the plan had already taken 125 ft
under while cutting in close stayed there, joined 70 ft low and heard "Too low"), and measuring against
the path at the straight-line distance (higher than the final approach's beside final, so aircraft
joined lower). A to K pass, 40 accepted. Aircraft vectored from above still join from below (VECHIGH −79,
DW and FAR jets −220).

### Stage 6: the flare (2026-11-06)

The flare starts by time to touchdown, with the aircraft's flare height as the backstop, and the pitch
tone asks for a descent rate easing to 150 fpm at touchdown instead of a fixed nose-up attitude. The
harness changed first, so both baselines were flown before the app did:

- The light runs' flare height (10 ft of wheel height) and four flare keys, `flareStartWheelFt`,
  `flareCallWheelFt`, `flareCalls` and `maxFlareClimbDeg` (see "Scenarios", "Measures" and "Running and
  comparing" above); the self-test has 37 checks.
- `approach_stage5_h6`: the stage-5 app at afd1c9c15 with the stage-6 harness. Against
  `approach_stage5_onpath`, with the four new keys left out, the 116 jet lines are textually identical. The
  110 light runs that floated past the runway's end in the fixed 6° flare from 30 ft now flare at 10 ft
  and touch down (median 237 fpm, at most 413; median 979 ft past the threshold, the farthest 10,397);
  their `bankCalloutsPerMin` reads higher only because the runs are shorter. The jets touch down at a
  median 384 fpm (at most 1,043) and 1,151 ft past the threshold; 4 float past the far end.
- `approach_baseline_v7`: the stage-1 app (`D:\MSFSBA-vgbase`, c2d7510df) with the stage-6 harness copied
  in. Against `approach_baseline_v6` the jet lines differ only in `pathOvershootFt` (0 to `NA` on 10 runs:
  the stage-5 checkpoint's harness fix, flown after v6) and in the four VECWIDE starts, new since v6. The
  light runs change with the 10 ft flare: 50 touch down (19 before), 55 end off the runway, 4 float past
  the end. The `record-hook` check fails against this app, as before.

Stage 6 is checked by `check_stage6.py` (A, L, M, N, O) against `approach_stage5_h6`. On the stage-5 app
itself L fails 125 times and M 17: the jets' fixed flare lands firmer than 300 fpm or long.

**The flare as designed landed the jets harder** (`approach_stage6_t3spec`, Task 3): a median 518 fpm with
the 0.5 s pilot and 579 with the 1.0 s pilot, against the fixed flare's 382 and 553; light aircraft 283
against 237. The trace of `FINAL-A-JET-x0-h0-d0.5` shows why: the cue rises about 0.55°/s (the 2.5°/s
limit never binds), from 2.0° to 4.1° by touchdown, while the sink falls only from 742 to 519 fpm. The
cue asks for the attitude that would hold the target sink once settled, and the jet's lag here, the
pilot's reaction, the pitch (0.7 s) and the flight path (2.5 s), is most of the 4.3 s flare. Starting
earlier does not supply the lead (`--vertical FlareStartS=5.5`: 439 fpm; 7.0, 86 ft: 363). FlyByWire's
flare law also corrects for the sink error, so a gain was swept (as an uncommitted `FlareLeadGain`, the same
law as the committed `FlareCorrectionGain`; `--vertical FlareCorrectionGain=K` reproduces it), jets with the
0.5 and 1.0 s pilots, the jets' median touchdown point, light aircraft:

| | jets 0.5 s, median / max fpm | jets 1.0 s | jets along, ft | light, median / max fpm |
|---|---|---|---|---|
| fixed 6° flare (`stage5_h6`) | 382 / 903 | 553 / 1,043 | 1,151 | 237 / 413 |
| as designed (no correction) | 518 / 805 | 579 / 922 | 1,178 | 283 / 347 |
| gain 0.5 | 384 / 531 | 475 / 724 | 1,224 | 257 / 286 |
| **gain 1** | **246 / 250** | **344 / 473** | **1,325** | **240 / 270** |
| gain 1.5 | 216 / 304 | 158 / 290 | 1,618 | 238 / 284 |
| gain 2 | 298 / 326 | 154 / 290 | 1,918 | 240 / 297 |
| a 2.5 s height lead instead | 297 / 395 | 330 / 540 | 1,428 | 248 / 284 |
| start 7 s out, no correction | 363 / 725 | 403 / 834 | 1,412 | 259 / 294 |

At gain 1.5 the crosswind and tailwind jets drift 30 to 40 ft further sideways before touching and the
tailwind one ends off the runway; at 2 the cue overshoots and the jets float. The height lead is the
harness jet's own lag, a per-aircraft number the owner had turned down for check E. The owner chose gain
1 (2026-11-06). The maxima are the runs that reach the stable gate 480 to 740 ft high (INT, TURN, NOCROSS
and DESCHIGH jets, SHALLOW light), which land 3,500 to 10,300 ft along with every flare, as at stage 5.

**With the correction** (`approach_stage6_t3`, identical to the sweep's gain 1): A, L, M, N, O pass with
48 accepted (check_stage6.py's notes: the 1.0 s pilot's jets at 300 to 349 fpm, all softer than the fixed
flare's, and the runs already long at stage 5, still landing no firmer or under 300 fpm). check_stage5.py
A to K pass against `approach_stage4_h5`, 28 accepted: E's two 45° speed intercepts and G's light runs,
which now land in the zone at about 200 fpm where stage 4's long balloon landings read 76 to 93. The flare
starts at a median 53 ft on the jets (4.3 s at 742 fpm) and 25 ft on the light runs.

**"Flare" by time, once** (`approach_stage6_t4`, Task 4): the word comes 2.5 s before touchdown or at the
flare height, at a median 30 ft on the jets and 14 ft on the light runs (2.5 s at about 345 fpm, above
their 10 ft backstop), once on every landing (N). Against `approach_stage6_t3` every measure reads the
same (`BETTER {}`, `WORSE {}`, `CHANGED {}`): only when the word is said moved. A to K and A, L, M, N, O
pass, as at Task 3.

**The final run** (`approach_stage6_final`, at the end of Task 4's code): A, L, M, N, O pass with 48
accepted, A to K with 28 accepted. Before and after:

| | stage 1 (`baseline_v7`) | stage 5 (`stage5_h6`) | stage 6 |
|---|---|---|---|
| jets touched down (of 116), in the zone | 102, 101 | 111, 97 | 111, 97 |
| jets' touchdown sink, median / max fpm | 345 / 564 | 384 / 1,043 | 248 / 473 |
| jets' touchdown point, median ft past the threshold | 1,189 | 1,151 | 1,325 |
| light runs touched down (of 111), in the zone | 50, 49 | 110, 99 | 110, 106 |
| light touchdown sink, median / max fpm | 215 / 383 | 237 / 413 | 240 / 270 |
| light touchdown point, median ft | 1,004 | 979 | 1,053 |
| flare start, median wheel ft, jets / light | 30 / 10 | 30 / 10 | 53 / 25 |
| "Flare" said, median wheel ft, jets / light | 30 / 10 | 30 / 10 | 30 / 14 |
| "Flare" per landing | 0 or 1 (light) | 1 | 1 |

Against `approach_stage5_h6`: `BETTER` 118 softer touchdowns (`touchdownVsFpm down`), `WORSE {}`, and 12
touchdown points moving more than 300 ft (`CHANGED`): the softer flare floats a little longer, 400 to 460
ft on the INT jets that arrive high and the SPEED jets at 160 kt. Against `approach_baseline_v7` the WORSE
lines are stages 2 to 5's, as at stage 5, with two differences, both the flare's: the 19 firmer
touchdowns against stage 1 become 55 softer ones, and one new `|touchdownXteFt| up`, WIND-TW-A-JET (38 ft
left at stage 1, 56 at stage 5, 70 now, 5 ft inside the runway's edge). On that run, the tailwind base, the
lateral command banks about 5° left from 0.12 nm out with the aircraft already 20 ft left, on every stage's
app; the softer flare's 240 ft more float lets the drift grow. That is the lateral law near the threshold,
which stage 6 does not touch: a finding for the owner, not a flare fault. The light runs that floated past
the runway at stage 5 (110 with the fixed flare from 30 ft) all land, 106 in the zone, at most 270 fpm; the
4 outside are the SHALLOW runs that reach the gate 590 ft high and landed long at stage 5 too.

### Where the path starts and how steep it is (2026-11-06)

VG-30 measures the path from the painted landing threshold, past a displaced one; VG-31 flies the PAPI's
angle where there is no ILS angle. The harness changed first: runways C and D, the DATUM family, the
frame starting at the landing threshold, the path at the runway's own angle, and the `datum-runways`
check (38 checks). Two runs with that harness, 287 approaches each:

- `approach_datum_before`: the app at 4b4ccfb70 (the end of stage 6, in a worktree, with `Runway.PapiAngleDeg`
  added so the harness builds). Its 267 older lines are textually identical to
  `approach_datum_head`, the stage-6 harness's run of the same app.
- `approach_datum_after`: the fix. Its 267 older lines are textually identical too: A and B have no displaced
  threshold and an ILS angle, so nothing changes there.

On the 20 DATUM runs (`compare_approach.py`, before against after):

| | before | after |
|---|---|---|
| C's six finals (3,471 ft displaced threshold) | all `landedShort`, 2,004 to 2,542 ft before the painted threshold; path 158 to 190 ft RMS low | all touch down 928 to 1,462 ft past it; path within 9 ft RMS, the same numbers as runway A's |
| D's six finals (PAPI 4°, no ILS) | touch down, path 62 to 307 ft RMS off (visual guidance flying 3°) | path 3 to 9 ft RMS |
| C's four intercepts | as runway A's (they reach final high: level at the path's height 12 nm out, the altitude being ATC's while joining) | unchanged, within 7 ft |
| D's four intercepts | high at final as on A, the jets passing the far end | still high, the gate error 1,694 to 1,144 ft (jets) and 713 to 415 ft (light); the jets still pass the far end, as SHALLOW-A-JET does on 3° |

`compare_approach.py` finds only the 20 DATUM runs changed. `BETTER`: 6 now touch down, `pathRmsFt` and
`|gateErrFt|` down on 16, pitch rate and jitter down on 12. `CHANGED`: the touchdown point on 8 (C's six finals
moving from before the painted threshold to past it, D's light intercepts landing 4,800 ft earlier) and
`flareCalls` on D's two jet intercepts. `WORSE`: `bankRateRmsDegS` up on C's six finals from at most 0.0001
to 0.0004 °/s; on D's intercepts `maxDescentFpm` 1,603 to 1,922 on the jets (the path's 2° limit is now
from 4°, not 3°) and pitch rate and jitter up by a few thousandths of a degree. The touchdown sink rate
is within 3 fpm on C and 6 to 19 fpm softer on D.

## Findings of the first run (2026-09-18, 100 busiest fs2020 airports)

4,857 landing runs, 1,960 taxis, 409 wrong turns.

**Fixed:**

1. **Centreline-stub false misses** — many sceneries draw the exit taxiway down the runway
   centreline before it turns off (KORD 27L M 80 m, ZSPD 35R B7 99 m, EGLL 27L N7 40 m after a
   3 m jog). The route tone correctly said "continue"; the miss check at junction + 100 ft said
   "Missed". `LandingExitPathFollow.OnAxisRunMetres` now extends both miss detectors by that run
   (hairpins and paths that come back across the centreline excluded). **996 → 194** false misses,
   "never arrived" 227 → 48, off-pavement 671 → 466, ran off the end 226 → 50. Per-landing diff:
   ~1,550 better; 5 changed for the worse, all on broken exit geometry (KSDF 29 F, KCVG 18C K,
   PGUA 24L B: false "missed" → a different false "missed"; KLAX 25L A7 14 m off pavement).
   The trade, accepted: rolling straight past a stub exit is called "missed" later (median 59 m,
   p90 107 m, max 201 m), because until the drawn exit leaves the centreline "rolled past" and
   "following the exit" are the same position; 101 of those retargets pick a later exit (mostly
   because the old pick was 5–75 m ahead).
2. **False "approaching runway X, off route"** — the on-route set was the REMAINING route only,
   so the hold line just crossed dropped out the moment it was passed; hold lines beside the route
   (entry stubs off a parallel taxiway) tripped it too. Now: the whole route counts, a line behind
   the aircraft is not "approaching", and a line beside the route is silent while the aircraft is
   within 8 m of its route and heading along it (±30°). **1,121 → 239** of 1,960 taxis. Wrong-turn
   A/B (408 deliberate wrong turns): 0 warnings lost, 2 gained.

## Second round (2026-09-18, same 100 airports)

Every change below was A/B-measured with `compare_codes.py`; against the start of the round,
nothing new appears except what is listed as accepted.

1. **Touchdown callout named the wrong taxiway** on every landing ("Taxiway A. Steering guidance
   active." before "…exit taxiway C9") — `StartGuidance(announceStart: false)` at touchdown.
2. **U-turns on the runway at the handoff: 41 → 1** (KPHL 27R K4, a data mismatch). The
   landing-exit anchor retries a route that starts backwards, points back on its first leg or
   hairpins within 150 m (`LoadRoute`, see [RTE-32] in `docs/invariants/taxi-routing.md` for every gate and why). Exits whose own path
   turns back are labelled "(sharp turn back)" in the list, warned at touchdown and not picked by
   default (`PathTurnsBack`). Route hairpins 272 → 106.
3. **Destination hold on runway pavement** (EFHK 22R WD, KSLC 14): the stop moves back to the
   last node clear of every runway. 6 → 0.
4. **False misses 194 → 66**: the stub allowance no longer drops for an exit that loops back once
   well out on the apron (44), plus the retry above.
5. **False "off route" 239 → 115**: the on-route tracking test looks three segments back (a pilot
   stops short of a hold line and Continue moves the index past it).
6. Harness: "ran off the end" only counts inside the runway strip (End exits run on beside it).

**Accepted, recorded:**

- 260 U-turns on exits labelled "(sharp turn back)": the pilot was told at touchdown, and the
  alternatives (loops through other taxiways that hairpin 50 m later, or an 860 m detour at
  ZGGG 20L A) are worse.
- Offset stubs (OOMS 26R A, 7 m off the centreline for 87 m): widening the 6 m band trades each
  fix for a straight roll called "missed" > 200 m late. Stubs > 200 m (KLAX 25L A7) hit the cap.
- ZGGG 20L B: the retry lets the 300 ft early handoff go ahead and the pilot misses the curve at
  48 kt — disabling the retry there costs two other exits.
- ZSSS 18L (island start, uncharted crossing, B drawn over the runway) and KPHX 25R E12 (E11/E10
  drawn 260 m along 25R): the route itself runs on runway pavement.
- A geometric "hold line further from the runway than the aircraft" silence for off-route warnings
  fixed 19 and silenced two real wrong turns at RKTP 03R — removed, do not rebuild.

**Open (not fixed — each needs a decision):** the remaining 66 false misses and 115 off-route
warnings, 71 recalcs while following (mostly a harness artefact: exit→gate taxis start facing away
from their route), lineup from a set-back hold cutting across unmapped ground, clearance detours.

## Third round — taxi and departures (2026-09-18, same 100 airports)

New scenario families (`departures` mode) and the OSM snapshot. Old build vs new, frozen-build A/B,
13,774 scenarios on navdata (landings, taxis, wrong turns, departures) plus the named-holding-point
runs at the 20 airports with an OSM snapshot. Landings and wrong-turn warnings are unchanged
(25 silent wrong turns before and after, all pre-existing).

**Fixed:**

1. **Lineup from a set-back hold cut across the grass.** After Continue the intercept law steered
   for the centreline straight from the hold line (KORD 04R Y4: 95 m out, "Turn left" — 137° — at
   the line, "Lined up" 500 m past the intersection picked). The tone now follows the cut-off entry
   stub onto the pavement first (`TaxiRoute.RunwayEntryStub`, kept only when it reaches the
   destination runway). Grass lineups **2,104 → 238**, wrong-place lineups **801 → 212**,
   never-aligned 52 → 30.
2. **The destination hold was the latest hold anywhere on the route** — another runway's hold or this
   runway's far end: WIII 06 at "runway 07L at N8M" 612-868 m out, RPLL 31 2.5 km out, OTBH 16L 6 km
   out. Now only a hold within 200 m of the entry, or within 1,000 m naming this runway, counts; else
   the synthetic back-off, which must now be 10 m clear of every runway edge (VIDP 27 via D6 stopped
   on the edge). Phantom holds 207 → 107.
3. **Holds that named the wrong runway** 32 → 2: the entry stub can roll onto an intersecting runway
   before the destination (KSLC 32/35, KCOS, KSTL, KDTW) — now named at the stop ("Hold short of
   Runway 32 and runway 35") — and the countdown used the scenery's reciprocal designator
   ("Hold short runway 22L at Y4" then "Stop. Hold short of Runway 04R").
4. **Intersection distances were overstated on angled entries** (EGLL 09L AB11, KORD 04R Y4): now
   quoted from where the taxiway reaches the pavement on the aircraft's side, forward only.
5. **False "off route" warnings** 228 → 138: the on-route tolerance is 12 m, not 8 (a pilot rounding a
   junction 8-9 m wide — KORD G/G2, RPLL F5); wrong-turn A/B 391/391 still warned.
6. **Named holding points:** OSM labels that describe a hold kind ("28C APCH", "GP HOLD LINE", "ILS")
   are no longer offered as departure entries (KORD "28R APCH" stopped the pilot on runway 04R), and
   a holding point the route cannot be pinned through is now SPOKEN instead of log-only (EDDF 18 via P8).
7. Harness: the spoken-clearance check (the SayIntentions parser recovers taxiways, hold shorts and
   runway from written and NATO-spoken clearances at every airport — it does, apart from water runways
   "04W" and navdata names no controller says); a crossing through a runway intersection is one
   crossing, not two entries (CYYC C over 35L/11).

**Measured and rejected:** handing the lineup over to the centreline intercept 12 m BEFORE the
pavement edge (to shorten the lineup turn on narrow runways — YPDN 36 overshoots a 30 m runway by
2 m): 59 new findings for 24 fixed, it cuts the corner on angled entries.

**Open after this round:** see the fourth round below.

## Fourth round — the open list (2026-09-18 evening, same 100 airports)

A/B against a frozen build of the start of the round (`tools/VirtualPilot/frozen`, which now copies
the frozen dependencies itself and only compiles `OLDAPP` out with `-p:OldApp=true`).

**Harness corrections first** — each changed what a finding means, not the app:

- Taxi-planner routes are now loaded with `announceSummary: true`, as the form does. That flag also
  runs the route-start checks, so KVAD Parking 45 (a stand joined to the network only across runway
  19R) is correctly REFUSED by the app ("reaching it means crossing runway 19R where there is no
  taxiway data") — it was an artefact, not an unheld runway entry. Refusals are recorded as
  `TAXI_ROUTE_REFUSED` (31: honest island messages).
- A wrong turn the app answers by RE-ROUTING through the line is scored on the new route:
  `WRONG_TURN_REROUTED_NO_RUNWAY` (no runway beyond the line) / `_HELD` / `_UNHELD` (the only bad one).
  Scenarios whose "junction" lies beyond the lineup are skipped (KMCI).
- Rolling from one runway's pavement straight onto another's is one crossing (CYYC C over 35L/11).

**Fixed (125 findings, 0 new on navdata; on the full OSM set — 98 airports, 3,457 departures incl.
692 named-holding-point runs — 49 fixed / 12 changed, every changed one a variant of the same
scenario's old finding or a safer route: OIII 11L via B8 no longer drives onto 11L and back out to
hold; KPDX 03 via 4E no longer takes a 4.7 km detour to pass the painted point, and says so):**

1. **Clearances that repeat a taxiway** — both readings built, the one that follows the clearance
   taken unless it loops (see [RTE-33] in `docs/invariants/taxi-routing.md`). OTBH 16L "A, C, A" 9.1 → 2.9 km, ZPPP 04L "A, B, A"
   6.2 → 3.9 km, EDDF/LEMD clearances the old router abandoned for shortest path now followed.
2. **"Crossing runway X" for a hold line the route never goes past onto a runway** → "Passing the
   runway X hold line" (KDTW F, an approach-area line).
3. A holding-point route's summary read "Route to  via …" (the pinned route lost its name).
4. Water runways: "runway 04W" parsed as 04.

**Measured and rejected** (details in [HLD-15], `docs/invariants/runway-holds.md`): a dead-ahead exception to the off-route tracking
silence (204, then 148 false warnings), a cost on taxiing along runways, pinning intersection
departures through the picked taxiway, stopping at a picked painted line behind the navdata hold.

**Still open — each is the scenery or the pilot model, not a code path left unmeasured:**

- 10 silent wrong turns: a missed turn and a wide turn are the same geometry when the hold line is
  20-30 m past the junction (YPDN A2/A3 ×3, OETF, KEWR, LEMD, KATL, KPHL, KFBG, KMCI).
- Stops on runway pavement (8) and unheld entries (9) where the ROUTE drives along a runway (KLAX
  H8/H9 down 07R, KABQ along 08/26, USSS M, OOMS A): the shortest path uses runway pavement as a
  taxiway and there is no clear node to stop at.
- YBBN 19L "A6": that intersection is reached along A4S; A6's own approach lies beyond the junction.
- Painted holding points behind the navdata hold line: the stop stays navdata-authoritative.

## Painted-line hold audit (2026-09-23)

Set `VP_AMDBDIR` to an unpacked AMDB Bridge airport cache (one folder per ICAO with
`taxiwayholdingposition.geojson`; the free X-Plane-Gateway/OSM database from
github.com/Vihaan2012-cmyk/Free-Airport-Mapping-DB) and every taxi/departure also checks each hold
stop against the painted RUNWAY hold lines (catstop 1):

- `HOLD_PAST_PAINT_NAVDATA_HOLD_UNUSED` — the stop is on the runway side of every painted line for
  that runway, and our navdata HAS a hold node within 40 m of the line: our placement logic.
- `HOLD_PAST_PAINT_NO_NAVDATA_HOLD` — same, but our navdata has no hold there: the two sceneries
  disagree.
- `HOLD_WELL_SHORT_OF_PAINT` — stopped more than 120 m before the first painted line.

X-Plane positions are ~20 m off MSFS, so every comparison carries a 30 m allowance, and only lines
off the entered runway's pavement, on the stop's side, within 250 m and nearer it than any other
runway count. Unset, the audit is off and the harness is unchanged. Result and the fix it drove:
docs/taxi-guidance.md, "Runway holds on a diagonal approach".

## Fifth round — what the pilot hears (2026-09-25, same 100 airports)

New harness checks: `SPOKEN_DIRECTION_CONTRADICTS` (opposite turn directions in one frame, or
"Curving X" over a hard opposite tone) and `VP_BURST=1` (prints every frame that speaks more than
one line — each `AnnounceImmediate` cuts the previous one off, so only the last is heard). The
taxi trace also prints the route's start node and every hold line within 150 m (`HSNEAR`, with
distance from the nearest centreline).

**Fixed (0 new findings; wrong-turn warnings 385/385, same distances):**

1. **One utterance per frame** (`SpeakNow` / `ComposeFrameUtterance`). ~12,000 frames spoke 2-4
   interrupting lines; the pilot heard only the last ("In 30 metres, slight right." → "Slight right
   now." → "Slow for turn.": the direction was never heard). Safety lines go first; an advance notice
   in the same frame as its "… now" is dropped.
2. **"Curving X" deferred while the tone asks for a turn the other way ≥ 25°** — 89 → 2
   contradictions (EGLL 27R A7/A10E/AB11: "Turn left to come around." + "Curving right.").
3. **Junction callouts wait until the pilot has come round after the initial turn cue**
   (`_initialTurnPending`) — the route summary's "Turn left to come around" was cut off by "Left."
   / "Left now." for a junction behind the aircraft.
4. **Off-route runway warning**: the LOADED route's start node counts as on-route (a stand 31 m
   short of LTFM A11A; recalcs excluded — whitelisting them lost 19 wrong-turn warnings), the pilot
   standing at it is ignored, and "approaching" needs ≥ 2 kt of closing speed on the line. False
   warnings on route 147 → 77.
5. Wording: callouts capitalised, no "continue now.", no "sharp slight right … 160 degrees".
6. Hold-short countdown speaks only the deepest tier already crossed ("in 55 metres." then
   "in 55 metres. Slow down." 0.1 s apart at LTFM B9B).
7. Post-handoff, well off to the side of a leg running beside the runway with the next turn toward
   that side, the tone steers at the leg's end (KTPA 28 N: silent tone under "Sharp right now").

Follow-up the same evening (A/B against the round's end, 0 new findings, wrong turns 385/385):

8. **Vacate stops past the landed runway's own hold line on a curving exit**
   (`RunwayVacateResolver.ExtendPastOwnHoldAhead`). EGLL 09L A1 stopped 22 m short of "A1, Runway
   27R" at 141 m because the greedy walk needs every step further out and A1 curves (120 → 123 →
   120 m). Gates, each measured: a line NAMED for the landed runway, ≤ 180 m out (1,446 → 1,332
   moves before this cap; 01G was moving to 252 m), ≤ 80 m of taxiing, never more than 10 m back
   toward the runway, a ≤ 60 m hop past the line must exist (KCVG 09 C's only onward leg is 298 m
   and the planner then started the route 250 m away), and not on an exit whose path turns back
   (`LandingExitDestination.Resolve`; RJAA 34L A8, CYYC 11 A got worse). Whole DB
   (`tools/LandingExitDestinationSweep`): 497 exits at 229 airports move, all outward (+5 to +120 m,
   median 46 m), none closer, no vacate verdict changes — Heathrow's N5E/N4W/S4E/S6/N6/A6 stopped at
   ~90 m against painted lines at ~145-150 m.
9. **Handoff route anchor follows the exit's own path** (`ExitPathStartAnchor`): KCLT 18 "D6"
   leaves via R, and the nearest D6 node was on D6's other arm beside the runway — the route opened
   with a leg that panned the tone away from the exit and the pilot heard "Missed taxiway D6". Only
   where the path beyond the junction carries no node of the exit's name, and never on a turn-back
   exit (overriding every off-path anchor fixed 59 findings and made 43).
10. **The post-handoff miss retarget uses the undershoot scan's 11 ft/kt lead** — "Retargeting taxiway
    R, 25 metres ahead" at 25 kt. A junction of the missed exit's own taxiway is exempt (KSLC 35 K8
    is rescued by it), a close exit is still taken when nothing further qualifies, and
    `RetargetLandingExit` tries it last when every further exit fails to route (KEDW 23L past C).
    314 straight-roll retargets now name an exit a median 100 m ahead instead of 35 m.

## Sixth round — route starts off the pavement (2026-11-08, same 100 airports, plain navdata)

A/B with both legacy switches on and off, 6,893 scenarios. `TAXI_OFF_PAVEMENT` went away on 610 scenarios and appeared on 22. In `rwystop` alone, 843 of 1,124 flights were flagged before and 265 after, `TAXI_NOT_ARRIVED` went from 12 to 1 and stops on runway pavement from 9 to 4. Silent wrong turns stayed at 14.

The first attempt took the nearest exit whatever the route did next, which added 10 stops short of the runway just left (KFLL 10L Q); an exit whose route comes back onto the runway is now skipped. The walk target also aimed the roll beside the runway where the first segment leaves at an angle, so the tone now aims at the start node until the aircraft arrives.

Accepted: 13 new `TAXI_RECALC_WHILE_FOLLOWING` against 32 gone. `RUNWAY_ENTERED_UNHELD` in `rwystop` rose from 17 flights to 25, but 22 of the 25 name the runway the flight started on, which the check reads as an entry after drifting to the edge, not a real entry.

## Seventh round — a clearance that starts behind the aircraft (2026-11-19, 100 busiest airports of each navdata, plain navdata)

Two flights on 2026-11-18 left the pavement following the tone: VTBS 02R (cleared E7, vacated one exit early at E10 after the rollout switched to it at 20 kt) and VHHH 07L (cleared C8, stopped on the runway 600 m before it). Both replay exactly with `--trace ICAO:from:…` on the 2024 navdata. `missedexit` flies the other way round, past the planned exit and off at the next; the early case rests on the VTBS replay alone. The sixth round's runway start already covers VHHH; VTBS needed RTE-38 and RTE-39 ([route-runway-start.md](invariants/route-runway-start.md)).

A/B against a frozen build, modes `missedexit taxi rwystop departures wrongturn`, on both navdata sets:

| | 2024 | 2020 |
|---|---|---|
| scenarios | 7,974 | 8,013 |
| `TAXI_OFF_PAVEMENT` gone / appeared | 196 / 4 | 165 / 4 |
| `RUNWAY_ENTERED_UNHELD` gone / appeared | 38 / 1 | 36 / 1 |
| `HOLD_FAR_BEFORE_RUNWAY` gone | 37 | 35 |
| `missedexit` flights more than 40 m off the pavement, before / after | 135 / 30 | 144 / 46 |
| scenarios changed outside `missedexit` | 24 of 6,868 | 18 of 6,893 |

Leaving out every cleared taxiway the route does not drive was measured first and rejected: at VTBS it dropped the cleared D6 and took D7.

A review of that change found the same out-and-back on a route loaded while still on the runway past the cleared exit, where the runway start (RTE-37) had kept RTE-39 from running. `MISSEDEXIT_RWY` flies it: 603 flights on 2024 and 640 on 2020. With the check run from the runway start too, `TAXI_OFF_PAVEMENT` went away on 8 and 7 of them, and no code appeared in any of the 8,577 and 8,653 scenarios.

Accepted: 21 (2024) and 20 (2020) new `TAXI_RECALC_WHILE_FOLLOWING` against 10 and 8 gone, and the four new `TAXI_OFF_PAVEMENT` on each. In the cases traced (KIAD 19R U3, LTFM 35R C14, KATL 27R L, ZBAD 17L C4, VTBS 20R F3) the lead-in is now kept and starts behind the aircraft, so the flight opens with "Taxiway X is behind you" and a turn the pilot model swings wide on, where it used to be sent 180 to 380 m in a straight line. At ZBAD the route change during that turn has no stop left for the runway just vacated, and says so. Three 2020 `rwystop` flights gained `RUNWAY_ENTERED_UNHELD_WARNED`; the one traced, VTBS 20R, now loads a route that leaves by the exit behind it and announces that the runway it stands on has no hold short point. The other new codes were not traced one by one.

## Eighth round — review fixes to the route start (2026-11-19, 100 busiest airports of each navdata, plain navdata)

A/B of the review fixes against a frozen build of the seventh round's end, the same harness, modes `missedexit taxi rwystop departures wrongturn`: every scenario matched, 8,579 on fs2024 and 8,516 on fs2020. Kept, with no finding new on either database:

| | 2024 | 2020 |
|---|---|---|
| `TAXI_OFF_PAVEMENT` gone | 4 | 6 |
| `HOLD_WITHOUT_RUNWAY` gone | 0 | 2 |
| `RUNWAY_ENTERED_UNHELD` gone | 0 | 1 |
| `TAXI_RECALC_WHILE_FOLLOWING` gone | 0 | 1 |

The traced gains come from the near-cleared test ([RTE-37](invariants/route-runway-start.md#rte-37)): a first cleared taxiway within 75 m cancels the runway start only when it is on the runway or at its edge. KIAH 15L (WM, 43 m off the pavement before, 0 after) and KBNA 31 (K, 99 m before, 2 after) now start at an exit along the runway instead of a node across the grass.

With the OSM snapshot loaded (fs2024, modes `missedexit taxi rwystop departures`, the 37 busiest airports fetched, 3,425 scenarios), measured because RTE-38 and RTE-39 find the junction by the names on its nodes and online names add more: the review fixes against the seventh round's end, `TAXI_OFF_PAVEMENT` gone on 1, nothing new. The route-start work as a whole against the build before it (that harness compiled against the older app), `TAXI_OFF_PAVEMENT` gone on 396 and new on 13. None of the three new ones traced reads a junction wrongly from an online name: KORD 04L E is a runway start, KMSP 04 M6 flies the same route with a different opening turn, and LTFM 35R B12B leaves out a taxiway at a real out-and-back.

Measured and rejected along the way, each with its own A/B:

- Reading the turn-back over 30 m of route either side of the junction ([RTE-39](invariants/route-runway-start.md#rte-39)): 4 scenarios better and 3 worse. KDEN 07 B4 reaches the cleared taxiway by a 3.3 m spur and back, which the smoothed reading missed, and EDDB 24R K1 gained three findings. Every reversal the per-node test flagged in those flights was a real out-and-back over one edge, 3.3 to 56 m long.
- The opening turn's stand evidence from the stand rows instead of the graph's Parking nodes ([STR-24](invariants/taxi-steering.md#str-24)): more opening turns flipped, at gate departures (KMCI gates 25 and 26 on fs2020) and after an exit vacate (KPIT 28C exit C, both databases), and those flights left the pavement or were re-routed where before they had not.
- Preferring a start that follows the clearance over every start ahead: KLSV 21L took an exit behind and turned round on the runway, 99 m off the pavement. The preference now applies only among the exits one way.
- Splitting the exits by bank with the six-place cap unchanged: the two halves of a crossing took two places and KBNA 02L (fs2020) lost the only exit whose route stayed off the runway. A twin on the other bank no longer takes a place.

**Open:** OSM hold names like "C@10/28" (KTPA, KDFW, KONT, KABQ) are read out verbatim. EGLL 09R S6
→ Gate 223 routes back up S6 onto the runway and along it (the known "runway used as a taxiway"
residual).

## Sixth round — Turn picks, on MSFS 2024 navdata (2026-11-15, 100 busiest fs2024 airports)

The first round flown on `fs2024.sqlite` (`--sim fs2024`; the harness could only open the MSFS 2020
database before). Plain navdata (`VP_NOOSM=1`), 12 processes, under two minutes a run.

**No pick, before and after the Turn pick branch** (`all wrongturn departures`, the harness of the
branch's database change against base `6684fab3a`, then the final harness against the final app):
11,963 scenarios (3,705 landings, 5,835 taxis), the same in both; 18,225 result lines and 20,970
finding lines, not one different. A clearance with every Turn on Automatic routes and is guided
exactly as before.

**Every pick** (`turnpicks`): 10,008 picks on 931 clearances, 2,805 flights. No pick was dropped in
silence, none broke a load, none is honored or called already made with the route turning the other
way, and no honored route touches the arm of the taxiway it turned away from. What became of them:
already made 3,033; no such turn 3,907; does not lead there 2,029; long detour 31; honored on a
charted link 482; honored with an off-chart leg 526 (median 59 m, 90 % under 115 m, 391 of them 40 m
or longer). The sweep tries BOTH sides of every row, so most picks point away from the destination by
construction; the refusal rate says nothing about a pilot's own picks. In the 1,004 flights of
honored picks, a pick adds no runway entered without a hold, no stop on runway pavement and no
flight that fails to arrive.

**Found and fixed, each flown first:**

1. **The KBOS incident route was refused.** `KBOS:pick:…:33L:H,C=L` on the whole airport: "turning
   left onto taxiway C does not lead to Runway 33L". Taxiway C has 400 m with no name 900 m east of
   the junction, and a blocked node switched gap chaining off for its whole taxiway. The unit-test
   replica of the junction had no gap. Now only a hop over the block is refused ([TURN-5]); the route
   flies: the note, the hold short of 04R at H, "Off-chart leg. No taxi line for the next 95 metres…",
   the left turn, 33L. 30 of 396 "does not lead" refusals were this.
2. **A turn onto the next taxiway counted as this row's.** "Already made" walked 80 m along the
   route: a straight-on join followed by a left onto the next row read as "left, already made", and
   the pick vanished without a word. It now walks the row's own taxiway only.
3. **Picks "honored" by loops**, about 1,500 of the 2,515 the first cut honored ([TURN-4],
   [TURN-6]): a 153° reversal 55 m after the turn (LTFM "right onto N1"); a loop back through a node
   the route had passed (WMKK "left onto G"); a trip back up the stand's own lead-in (ZJHK "right
   onto C", where guidance then skipped the loop altogether and steered onto the charted way with the
   pick still reading as made); 116 m out along a taxiway and straight back over the same nodes (ZBAD
   "right onto L2", and 486 others); a turn and straight back past the junction on other nodes.
4. **The long way round onto the same taxiway's other arm**, which the first design allowed. Of the
   1,013 picks still honored after 3, 379 travelled along the other arm and 169 more crossed it. One
   never arrived: KCLE "left onto G7" at a runway exit went back across the runway just vacated and
   round to G7's other arm, and a recalculation on that lap began it again. By the owner's ruling the
   rest of a picked route no longer touches that arm ([TURN-6]); the pick gets "does not lead to".
5. **A pick honored along a runway.** OMDB "left onto N": onto runway 12L/30R at N8 with "Passing
   the hold line", 370 m along it, unheld and unwarned. A pick no longer adds a stretch along a
   runway ([TURN-7]); the same pick now gets a 70 m off-chart leg and flies clean.

**Measured, left as it is:**

- **What an honored pick costs.** A charted pick adds a median 204 m to the route (a quarter add
  over 610 m, 68 of 482 over 1 km); an off-chart pick a median 32 m, and 298 of 526 leave the route
  within 50 m of its charted length. The bound is twice the charted route plus 500 m.
- **A missed turn is not always called missed.** Of 512 flights where the pilot took the charted way
  at the junction, 209 heard "was missed", 142 heard "Route changed" with no word about the pick (it
  counts as made once the segment index passes its join, about 25 m before a crossing node), and in
  161 the route never changed within 150 m and the pilot followed the tone again. KBOS, taking the
  connector as on the day: the tone hard left throughout, and after 60 m "Route changed… The left
  turn onto taxiway C was missed."
- **Three rows where both sides read as already made** (RPLL G2, MMMX L): a straight-on join onto a
  taxiway that bends slightly one way and, 140 m on, the other. Nothing changes and nothing is said.
- **Three picks lost while following the tone** ("was missed" or "could not be kept"): each a
  first-row pick or an exit-to-gate plan that the harness starts facing away from its route.
- In the miss flights, three runway entries with no hold: the pilot, deliberately off the route, drove
  on at a runway the charted way leads to (KATL M6: "Warning: approaching runway 09L at M6, off
  route." was spoken, and the recalculated route said "with no hold short point").

## Leg ends and taxiway holds (2026-11-24, 2024 navdata, plain navdata)

Stage 1 of the Taxi UI Redesign: a leg with no destination is counted down and ended like a hold
short (`ProgressiveLegEnd`), never on runway pavement, and "hold short of taxiway B" stops a
wingspan-based setback before the first junction the route reaches, never on, inside or behind a
runway, nor where the 25 m before it touch a runway's clear margin (`TaxiwayHoldPlacement`; 34.8 m for
a 36 m wingspan). The setback constants are assumptions, not measured in the sim; the owner accepted them as they
are on 2026-11-30, to be tuned if a flight shows them off.

**Nothing else moved.** The branch before the stage (`f7d5c13ba`) against its end (`61a3e554f`), the
same harness in both, modes `all wrongturn turnpicks rwystop missedexit`, the 100 busiest airports:
23,940 scenarios in both runs, none only in one; 40,378 result lines and 4,726 finding lines, not one
different. No existing mode flies a leg with no destination or a taxiway hold.

**Where the legs end** (`legends --airports 40 --taxi-per-airport 3`, 38 of the 40 airports gave a
leg; 113 plain legs and 61 turn legs flown both ways; re-run after the stage's review fixes, which
moved two stops beside a runway, below, and again after the owner's "Stop before the turn" ruling of
2026-11-25, in brackets where it changed a figure):

| | without picks | with picks | picks that changed the route |
|---|---|---|---|
| legs | 113 | 122 | 42 [20] |
| ended | 112 (99.1 %) | 122 (100 %) | 42 [20] (100 %) |
| ended or stood at or past the junction | 0 | 0 | 0 |
| stood before the junction: min / median / p90 | 18.4 / 54.5 / 69.5 m | 16.4 / 56.5 / 75.5 m [32.4 / 60.1 / 81.0 m] | 16.4 / 55.6 / 82.1 m [47.9 / 60.3 / 89.2 m] |
| the leg ended: min / median | 24.6 / 62.0 m | 21.1 / 63.6 m [40.1 / 66.5 m] | 21.1 / 61.6 m [56.6 / 66.9 m] |
| the stop at load, median before the junction | 37.3 m | 35.5 m [40.8 m] | 34.8 m [40.7 m] |

Distances are along the route and on over the graph to the junction the app holds short of. What
became of the picks: already made 24 [8], charted 35 [18], off-chart leg 7 [2], no such turn 20, does
not lead there 36, and [38] dropped because the leg now ends before the turn (`SILENT` in the CSV).
No `LEGEND_*` finding: every pick's indices still name its departure and join after the stop is
placed, no off-chart leg is split or ends a route, no picked route passes a node on B between its
turn and its stop, and no pick the leg ends before is said as made (`LEGEND_DROPPED_PICK_SPOKEN`, added
with the ruling). No leg needed a route change. The run is deterministic: four shards give the same
235 rows as one process.

**Stop before the turn** (2026-11-25). A Turn pick no longer holds a taxiway stop on the picked taxiway
(TWH-2): "Left onto A" stops where "via A" does, and a leg end that would lie on, or at the far end of, a
pick's off-chart leg or connector ends at that turn's departure node when one before the turn is usable,
else stays there with the pick kept (`TaxiwayHoldPlacement.PlaceLegEnd`; no leg here needed that fallback).
The same command before (at `4741b2b5c`, byte-identical to the stage-1 CSV) and after: the plain legs and
every other pick unchanged, exactly 38 picked legs changed, all now ending on Z before the turn with the
pick dropped and nothing said about it (17 charted, 16 already made, 5 off-chart). None of the eight
picked legs that stood under 25 m from the junction still does (ZUTF "V6, K" to K2 both ways: 16.4 and
16.6 to 52.5 and 70.9 m; OTHH, WMKK, KJFK, KMIA, EGLL; ZSPD "C2, P2, left onto P2, hold short of C",
19.0 to 146.3 m: its stop is now the departure node of its 59 m off-chart leg, 128.5 m before C along the
graph). Flown with plain `Choose` for the leg end too, ZSPD ended the leg on the off-chart leg itself
(`LEGEND_ENDS_OFFCHART`), its "Off-chart leg" sentence never said; an interim fix that re-placed that stop
with the old floor kept it at the C junction, the aircraft 19.0 m from C (its point to insert 1.1 m before a
P2 node found no edge within reach).

**On a runway.** No leg ended, and no "Slow down" or "Stop." of a leg end was spoken, with the aircraft
on runway pavement (`LEG_ENDED_ON_RUNWAY`: 0). Before the review fixes the same check found two, both
plain legs that cross a runway just before B, both "Slow down" spoken on the pavement at 15 kt: RKSI
"via C9, hold short of B3" (33L; the stop was an existing node 51 m before the junction, whose 25 m
approach lay over the runway's margin) and KLSV "via A, hold short of F" (03L; an inserted point 35 m
before it). A stop is now usable only when the 25 m before it is clear of every runway's margin, and a
leg end never ends, nor says "Slow down" or "Stop", on runway pavement: RKSI now stops at a point
inserted 35 m before B3 and heard "Slow down" 40 m out, off the runway; KLSV stops at the F junction
itself (`stop_m_before_junction_at_load` 0), the leg ended 25 m and the aircraft stood 18 m before it.
Every other row of the CSV, and every CODES line, is as at the stage's end.

**Measured, left as it is** (traced with `--trace ICAO:legend:…`):

- **The countdown depends on the last segment.** It runs only while the aircraft is on the route's
  last segment, and the 25 m capture radius usually ends the leg before the "Stop." tier is due, so the
  closing sentence takes its place. Of the 234 legs that ended, 84 [93] heard "in N metres" and then "Slow
  down" (last segment median 100 m [97 m]), 115 [119] "Slow down" only (15 m), 10 [14] "Stop." only (6 m),
  and 25 [8], all turn legs, no countdown line at all before "Hold short of taxiway B. Set a new route
  when cleared." (6.5 m [7.6 m]: a stop a few metres past a node, LTFM "B7, B8A", VHHH "H, H8", which now
  stop before the turn). None heard three lines.
- **A stop less than 25 m past a turn ends the leg before the turn.** The capture is a straight line
  to the stop, so it reaches round the corner: 45 [16] turn legs ended with the aircraft still more than
  45° off the last segment (LFPG "Q2, Y6": the stop 17 m along Y6, the leg ended on Q2 before the 110°
  turn, "Taxiway Y6. Hold short of taxiway Q." spoken together; since the ruling that leg stops on Q2,
  and EGLL "A9W, A9E, left onto A9E" is one of the 16). The aircraft stops short of B either way.
- **A stop moves back before the turn onto A when the junction with B lies less than the setback past
  it.** In 46 of the 56 refused picks the route ends on Z, not A (KLSV "E, F": J is 12 m along F, the
  stop 35 m back on E; KORD "N3, N" to A10). Before the 2026-11-25 ruling a pick applied held the stop
  on A, at the junction or the first node past the turn; now it does not, and 38 more picked legs end on
  Z (83 of the 122).
- **Nine legs stood under 25 m from the junction** [one since the ruling], eight turn legs whose stop
  is at the junction or within 5 m of it: the picked turn lies less than the setback before B (ZUTF
  "V6, K" to K2, KJFK "B, MB" to P), or the setback point falls on the off-chart leg (OTHH "A5, A6";
  ZSPD and WMKK are off-chart legs too, not traced). They stood 16 to 23 m before it along the route, 15
  to 19 m in a straight line: the capture radius and the braking. All eight now stop before the turn;
  ZSPD "C2, P2", whose stop fell after its off-chart leg, at its join, B 50 m on, now ends where that leg
  starts. The one left is KLSV "via A, hold short of F", whose stop is the junction because runway 03L
  lies just before it (18.4 m). With a 36 m wingspan the nose is about 20 m ahead of the point measured,
  so at such a stop it can be on B, not just near its edge.
- **A stop before the turn is set back along the route only.** Where Z itself carries on and meets B
  just past the turn, the stop can stand close to that other meeting: LTFM "B7, right onto B8A, hold
  short of A7" stops at the B7/B8A junction n5655, 16 m along B7 from n5093 on A7; KDEN "D, right onto
  D8, hold short of WC" stops at the D/D8 junction n2742, 7 m along D from WC at n3738. These and the
  other new stops at a fork before the turn are most of the legs whose junction the harness's own walk
  finds elsewhere (below).
- **Two picked routes reach their turn over B** [one since the ruling]. The charted link to the turn
  crosses B before the join, and the leg then holds short of B a few metres on
  (`LEG_PICK_LINK_CROSSES_B`): KDEN "D, D8, right onto D8, hold short of WC" crossed WC at n3738
  ("Crossing taxiway WC.") and stopped at the WC junction n3678, 8 m from it, the aircraft 8.6 m from
  that node (now it stops before the turn, above); EGLL "A9W, A9E, left onto A9E, hold short of A"
  drives 6 m along A to its turn. The leg still stops before the first meeting with B past the turn,
  which is all the acceptance check asks.
- **A loop near the end ends the leg at its apex.** ZBAD "via Z3" reverses 165° three segments before
  the end; KDTW "K, Y, right onto Y" is a picked route that reverses about 170° 94 m after the join,
  just past TURN-4's 80 m. The straight-line capture fires as the aircraft passes near the stop on the
  way out, before the loop is driven: 112 and 99 m before the junction along the route, 63 and 56 m in
  a straight line.
- **83 [97] legs stood more than 60 m back**: an existing node up to 40 m beyond the setback is taken
  before a new one is inserted, and the capture radius ends the leg 25 m before the stop. A stop before
  the turn whose setback point falls on an off-chart leg goes back to its departure node, 91 m before
  the junction at RJAA "K, E2" and 128.5 m at ZSPD "C2, P2" (along the graph; 109 m along the route).
- **KPHL "via G, hold short of E" did not end**: it starts 34 m before the runway 17 hold line at G.
  Standing still, the runway countdown says "Hold short runway 17 at G in 35 metres. Slow down." and
  then "Hold short runway 17 at G. Stop." (the stopped-in-zone line), but the hold's standstill capture
  is 30 m, so guidance stays in Taxiing and the pilot model, braking on "Stop.", never moves. A runway
  hold's behaviour and the pilot model's, not the leg end's.
- The turn legs' starts are chosen from the graph and checked with the router alone; `LoadRoute`'s own
  route can join A elsewhere (KORD "C1, C" joins C 125 m before M), and 56 of the 122 picks were
  refused (no such turn 20, does not lead there 36). The refusals were not traced one by one.
- The junction is the app's own (`_destinationNodeId`, read by reflection): the harness's walk from
  the stop picked another node in 19 legs, all refused picks whose stop sits at a fork before the turn;
  since the ruling in 45, the 26 more all picks the leg now ends before.

### The window's leg-end pick in the harness (2026-11-30, 2020 navdata, 100 busiest airports)

`FormLegEnd` moved to the pick the window has made since 2026-11-25 (`ClearanceLegEnd.NearestAhead` from the node
ahead, a junction the aircraft would turn round for ranked last). `legends` and `crossthenhold` were flown with the
old pick and the new one, four shards each, the same airports:

- `legends`: 699 legs with the old pick, 713 with the new; 675 are the same leg in both. The other 24 and 38 are
  starts whose pick moved to another junction, so the leg is a different one (the harness keeps a start only where
  the window's pick is the junction it faces). Every leg ended in both runs; on the shared legs the standstill
  differs by 1.1 m at most; the finding codes are the same (two `HOLD_CALLED_PASSING_BEFORE_STOP` in each).
- `crossthenhold`: the same 181 legs in both, every one ended, standstill within 0.1 m, the same finding codes.

So the harness now flies the window's own leg ends, and every outcome it measured with the old pick holds with the new one.

## Cleared crossings (2026-11-25, 2024 navdata, plain navdata)

Stage 2 of the Taxi UI Redesign: a runway crossing the pilot was cleared for (`LoadRoute(...,
clearedCrossings:)`, `ClearedCrossingHolds`) loses its stop but is still counted down ("Runway 17L at C11 in 40
metres, cleared to cross."), named at its line ("Crossing runway 17L at C11."), clearable early by Continue and
put back by the Hold short key. All runs: `--sim fs2024`, `VP_NOOSM=1`, the 40 busiest airports, 3 plans each.

**Nothing else moved.** Stage 1's end (`678c943ad`) against stage 2's (`a89c3babf`), the same harness in both,
modes `taxi wrongturn turnpicks rwystop missedexit`: 3,404 scenarios in both runs, none only in one; 4,941 result
lines and 1,036 finding lines, not one different. The harness below, without its new option, flies those five
modes to the same lines again, and `legends` to the same 235 rows, codes and findings as stage 1's final run.

**`--clear-first-crossing`** (`taxi`, `turnpicks`). After each flight, the same plan is loaded once, the first
crossing not already passed is read from the route's `RunwayEvents` (route order: where the route reaches the
runway), and the plan is loaded again on a fresh manager with `clearedCrossings: [that runway]`, as the planner
hands it over. That flight has its own CODES kind (`TAXI_XC`, `TURN_CHARTED_XC`, …) and an `XC|` results line, and
is compared with the flight just flown with nothing cleared. A plan whose route crosses no runway is not flown
again. The flights with nothing cleared are byte-identical to a run without the option. For the kept-tail
recalculation, every pick that changed the route also gets an **excursion** (`TURN_EXCURSION`, then
`TURN_EXCURSION_XC`): from a junction at least 100 m into the route and 60 m before both the turn and the cleared
stop, the pilot drives a branch off the route (45 to 135 degrees off, 120 m long and 60 m away from the route, clear
of every runway) and holds that heading until guidance re-routes. The stop is then either in the kept tail (at or
after the turn's departure) or on the stretch the recalculation builds afresh.

| | flights | held at the cleared crossing | its line said once, at the line | and the watch's "Crossing runway R" before the countdown too | "… cleared to cross." before the line | other stops as with nothing cleared |
|---|---|---|---|---|---|---|
| `taxi` (shortest route and clearance) | 92 | 0 | 90 of 90 | 27 of 92 | 76 of 76 | 92 |
| `turnpicks` (no pick, charted, off-chart, miss) | 224 | 0 | 212 of 213 | 58 of 224 | 197 of 197 | 224 |
| `turnpicks` excursions | 48 | 0 | 39 of 39 | 9 of 48 | 39 of 39 | 48 |

Every first crossing cleared was a single-runway stop (352) or the route's start hold (12); none was a stop shared
with another runway. "Its line said once, at the line" counts the flights that reached the stop with the crossing
still cleared there (a route change can move it, below), and only what is said once guidance is past the stop's
segment: none of those missed it (`XC_LINE_NOT_SAID` 0, `XC_STOP_NOT_REACHED` 0). It leaves out the incursion
watch's own "Crossing runway R" said about 40 m before, while guidance is still on the segment before the stop's,
which 94 of the 364 flights heard as well, so they heard "Crossing runway R" twice (below, "Measured, left as it
is"). The countdown's "cleared to cross" is counted where a countdown is due:
not at a start hold, and not where the line was passed as guidance started (18 flights; at UUWW and KNZY the two come
in one utterance, "Runway 01 at M1 in 0 metres, cleared to cross. Crossing runway 01 at M1."). The one flight with
more than one line is a miss flight (ZSPD Gate 77, "left onto P1", taking the charted way), whose charted way
passes the cleared stop off the route: the line, then "Crossing runway 35R at P1." again 0.1 s and 10 s later from
the incursion watch, which the line latches off only for the stop's own node (the same flight with nothing cleared
hears the watch's line before its countdown and again after its Continue).

**Route changes before the cleared stop.** 34 recalculations kept a Turn pick's tail. 24 of them, all after an
excursion, cleared the stop again at its node: all 11 with the stop in the kept tail, and 13 whose stop lay on the
stretch rebuilt before the turn but came back at the same node. The other 10 kept the tail with the stop before the
turn, and the rebuilt stretch met the runway at another stop (KPHL, 6), not at all (WMKK, 2) or with no stop (OEJN,
2). 13 more (miss
flights, no tail) cleared it again at its node. 22 flights lost the clearance in all: those 10, 8 where the pick was
missed or "could not be kept" so no tail was kept, and 4 with no pick (KLAX, KPHL). The new route stops for that
runway at another node and says so, "Runway 09L is a stop again." (16); no longer meets it (3: WMKK twice, OMDB);
crosses it with no stop, said "with no hold short point for runway 34C" (2, OEJN, below); or now
enters it at B17 with a stop and a countdown, but no "is a stop again", which `DroppedOnRecalculation` says only for
a crossing (1, KLAX, a miss flight). No route change brought a stop back at the cleared node, cleared another
crossing of the runway, or moved a crossing's stop without a word.

**Cross then hold** (`crossthenhold`, stage 1's final review: KCLE, P across 24L, then hold short of L): 50 legs
at 18 airports, the runway's far edge 18 to 149 m (median 101) before the B junction. With nothing cleared, every
route stopped for the runway first. Cleared: 38 at a stop, 12 at the start hold. No leg entered HoldShort at the
runway; every leg said its "Crossing runway" line once at the line, and all 38 counted down said "cleared to
cross" first; in 4 of the 50 the incursion watch's "Crossing runway R" came before the countdown as well, so those
heard it twice; every leg ended (none at or past the junction, standstill 4.9 to 78.2 m before it, median 52.0 m);
`LEG_ENDED_ON_RUNWAY` 0. Every stop for B lies past the runway, 16.8 to 113.8 m (median 63.6) beyond its far
pavement edge, and clear of every runway's margin. KCLE "via S, hold short of L": "Runway 24L in 30 metres, cleared
to cross.", "Crossing runway 24L.", "Hold short taxiway L in 55 metres. Slow down.", "Hold short of taxiway L. Set a
new route when cleared.", the aircraft at rest 56 m before L. Four shards give the same 50 rows as one process.

**Measured, left as it is:**

- **"Crossing runway X" before the countdown.** In 94 of the 364 flights (and 4 of the 50 legs) the incursion
  watch says "Crossing runway 17L at C11." while guidance is still on the segment before the stop's, about 40 m
  out, and the line follows: "Crossing runway 17L at C11." / "Runway 17L at C11 in 40 metres, cleared to cross." /
  "Crossing runway 17L at C11." (LTFM). Stage 1's build says the same watch line before an ordinary hold:
  "Crossing runway 17L at C11." then "Hold short runway 17L at C11 in 40 metres. Slow down." The watch skips only
  the countdown's own node, the current segment's end, and the stop segments are short (20 to 40 m).
- **A recalculation that the no-op guard drops is adopted when the cleared stop is not on the new route** (the
  RTE-22 amendment). KPHL and KLAX: an early recalculation as the pilot model leaves the stand, discarded with
  nothing cleared, is adopted cleared; the new route meets the runway at another stop and says "Runway 09L is a stop
  again." (KPHL, 6 picked flights; its 2 plain flights adopt the same recalculation with nothing cleared too) or ends
  a crossing-on-the-runway artefact (KLAX, 2: the flight with nothing cleared stops on 25L's pavement at H8; cleared,
  the new route crosses once at H9).
- **Eleven `crossthenhold` stops are the B junction itself**, all where the runway's far edge is 65 m or less
  before it, as stage 1 placed KLSV "via A, hold short of F": no setback point had its 25 m approach clear of the
  margin.
  In four (LTFM "H1, G6A", KLSV "A, B", EDDF "M11, R7", KDTW "V, Z": the edge 18 to 33 m out) even the junction's
  25 m approach crosses the margin, and the aircraft stood 4.9 to 18.4 m before the junction; with a 36 m wingspan
  the nose can be on B.
- The excursion is the harness's construction: 12 of 48 never reached their junction, 3 got no route change, 3
  heard "could not be kept" (12, 4 and 3 with nothing cleared). At OEJN Parking 137 the recalculations were refused
  for 38 s ("heads backwards") and the route finally adopted crosses 34C with no stop, said "with no hold short
  point for runway 34C", before the pilot model drives onto it (`RUNWAY_ENTERED_UNHELD`, with nothing cleared too).

## Crossing keys (2026-11-25, 2024 navdata, plain navdata)

Stage 2's final review: Continue before the line and the Hold short key had no integration measurement.
**`--crossing-keys`** (`taxi`, `turnpicks`: the plain flights, the Turn pick base, and every pick that changed the
route, each after its `--clear-first-crossing` flights) flies every plan three times more at its first crossing (the
first not already passed, in route order, as `--clear-first-crossing` reads it), each with its own CODES kind
(`TAXI_KEY_EARLY`, `TURN_CHARTED_KEY_HOLD`, …) and a `KEYS|` results line (where the aircraft was at the press, the
key's answer, the holds at that stop, its lines). The key's answer is put back into the capture, so the next frame
hears it like any other line.

- **EARLY**: nothing cleared; Continue (Input Y, `ContinuePastHoldShort`) in the frame the first countdown call for
  that stop is heard ("Hold short runway 22R in 120 metres."), guidance taxiing on the stop's segment. Flown where the
  stop is the crossing's own, on a segment, for that runway alone, not the pilot's own hold and not on the route's last
  segment (what `CanClearEarly` allows). Expected: "Cleared across runway 22R. No stop.", no HoldShort there, and its
  "Crossing runway 22R." said once, at the line.
- **HOLD**: the crossing cleared at load (as `--clear-first-crossing`); the Hold short key (Input Alt+Y,
  `HoldShortOfNextClearedRunway`) in the frame of the first "… cleared to cross." naming the runway. Flown where the
  clearing took a stop off whole (not a start hold, not a shared stop). Expected: "Holding short of …", HoldShort
  entered at that stop, never with the aircraft on runway pavement.
- **PAST**: cleared as for HOLD; the key at the first frame the aircraft is more than `StopPassedToleranceMetres`
  (10 m) beyond the stop node along the route (`ClearedCrossingHolds.MetresPastStop`): just past the line as the key
  itself judges it. Within that, off the runway's pavement, the aircraft is still at the line and the key puts the stop
  back, by design (`ClearedCrossingHoldShortKeyTests`). Expected: "Past the hold line of …", no HoldShort there.

All runs: `--sim fs2024`, `VP_NOOSM=1`, `--airports 40 --taxi-per-airport 3`, `taxi` and `turnpicks` one process each.
The flights with no key (236 `taxi` and 3,339 `turnpicks` result lines, 88 and 388 finding lines) are the same, line
for line, as a run without the option.

| | key flights (29 airports) | pressed | answered | held at that stop | its line | where pressed |
|---|---|---|---|---|---|---|
| EARLY | 220 | 195 | 195 "Cleared across runway R. No stop." | 0 | said once, at the line, in 195 of 195 | 28 to 116 m from the stop node (median 56) |
| HOLD | 220 | 211 | 211 "Holding short of R. N metres." | 211, none on runway pavement | | 0 to 116 m from the stop node (median 53) |
| PAST | 220 | 214 | 214 "Past the hold line of R." | 0 | | 10.0 to 17.8 m past the stop node (median 10.4), none on runway pavement |

Re-run the same day after the owner's "Ignore it" ruling (a Continue before the line within 2 s of the Continue that
resumed taxiing does nothing, `PairedCrossingHoldWindow.IgnoresEarlyContinue`), with the "Stop before the turn" and
"Warn at Calculate" changes in the build too: every `taxi` and `turnpicks` result and finding line the same. No key
flight presses that soon after a resume: the double press the ruling settles is not flown.

`taxi` flew 87 of each (261), `turnpicks` 133 (399). Not flown: the plans whose route crosses no runway (287 per
variant), whose first crossing is a start hold (10 per variant), and in `taxi` 4 clearance flights whose probe found no
route and 1 refused route (per variant). No `KEY_` finding but the not-pressed ones:

- **EARLY, 25 not pressed.** In 23 the stop was entered with no countdown call heard while taxiing on its segment
  (in the frame its first call came, or with none), so there was no rolling approach to press in: a stop segment
  shorter than the 25 m capture radius ("Stop. Hold short of runway 09L.
  Press continue when cleared. Hold short runway 09L in 20 metres. Stop.", KPHL N; 15 m at OMDB) or an exit route
  starting at the stop (KSLC Q, KNZY F, KMIA S, KLSV E, OEJN H1, OETF C, UUWW M1). In 2 (KPHL) a route change before
  the stop took the route off it.
- **HOLD, 9.** 3 routes start at the cleared line, said as guidance starts with nothing to count down (KSLC, OEJN,
  OETF); in 6 the [RTE-22]-exception recalculation moved the cleared stop before it was reached and said "Runway 09L is
  a stop again." (KPHL 4, KLAX 2; "Measured, left as it is" above).
- **PAST, 6.** The same 6 route changes.

In 58 of the 195 EARLY flights the incursion watch also said "Crossing runway R" before the countdown (above). At
UUWW (exit M1 → Parking 82) the HOLD key came in the first frame, with "Runway 01 at M1 in 0 metres, cleared to
cross. Crossing runway 01 at M1.": the aircraft stood at the line, off the runway, so the key put the stop back
("Holding short of runway 01 at M1. 0 metres.") and it held there.

## Ninth round — a hold passed beside its node, and the missed turn (2026-11-27, 100 busiest fs2024 airports, plain navdata)

PR 369 (the hold taken beside its node, [HLD-24](invariants/hold-abeam.md#hld-24), and a route that ends far from its runway spoken as the end of the route) and its review fixes, against main: three frozen builds (main, the PR as authored, the final tree) with the same harness source. `VP_NOOSM=1`, as no OSM snapshot is on this machine; fs2024 only, as no fs2020 database is installed.

**The standing modes** (`all wrongturn departures rwystop missedexit turnpicks`), 26,571 scenarios, every one matched, main against the final tree:

| code | gone | appeared |
|---|---|---|
| `TAXI_NOT_ARRIVED` | 5 | 0 |
| `HOLD_STOP_ON_RUNWAY_PAVEMENT` | 1 | 0 |
| `LINEUP_NEVER_ALIGNED` | 11 | 0 |
| `LINEUP_LEAVES_MAPPED_PAVEMENT` | 11 | 0 |
| `HOLD_WITHOUT_RUNWAY` | 9 | 1 |
| `HOLD_NAMED_OTHER_RUNWAY` | 2 | 0 |

- The five flights that now arrive are the hold taken beside its node: KCLE, KSLC, KSFO and VHHH twice, all `missedexit` or `rwystop` routes that double back on a hold or start beside one. At VHHH the route runs out along a J5 spur and back to the hold node, a 180 degree turn; the pilot swings round 42 m from the node, main never latched the hold and the flight circled for 7 km. The stop gone from runway pavement is KSFO, where the aircraft comes at the 19R hold on C from the side and is now stopped level with it, 9 seconds before main stopped it on the pavement. The one code that appeared (KSLC 34R) is a stop at the route's start that main makes as well; the check only reports it once a flight completes.
- The 11 lineups are five routes that stop short of their runway more than 400 m to the side of it (KDEN South 14 to 17L, KNYL to 35, DABO to 34, KCOS to 13, RKSI to 34R, each on a clearance or with a Turn pick). Main and the PR as authored held short of the runway there (at KDEN, more than 1,500 m from it) and ran 400 m of lineup tone across unmapped ground. They now count down to the end of the route and stop there: "Stop. End of this route. It does not reach Runway 17L. Reprogram the taxi route, including the taxiway that connects to the runway." With an end-state readout patched into the harness for this round (not committed), 7,617 taxi, departure, runway-stop and missed-exit flights: no flight that lined up before ends this way.
- Wrong turns: 399 warned and 11 silent before and after.

**Missed turns** (`missturn`, new this round). The review's question was whether the new capture stops a pilot who misses the turn onto the hold's connector and rolls on along the taxiway. It did: 1,502 missed turns, 40 plans an airport, 751 at 10 kt and 751 at 20 kt.

| | main | the PR as authored | final |
|---|---|---|---|
| `MISSED_TURN_STOPPED_BEHIND_LINE` | 0 | 61 | 0 |
| `MISSED_TURN_STOPPED_AT_LINE` | 0 | 7 | 7 |
| `MISSED_TURN_HELD_IN_CIRCLE` | 11 | 11 | 11 |
| `MISSED_TURN_REROUTED` | 1,352 | 1,288 | 1,345 |
| `MISSED_TURN_NOTHING` | 139 | 135 | 139 |

The fix is [HLD-25](invariants/hold-abeam.md#hld-25): not taken while more than 10 m farther from the hold's runway than the hold node AND with the tone at full pan. It changes none of the 26,571 standing scenarios, and the 11 stops the capture adds to those 7,617 flights are all kept at the same places.

**Measured and rejected:**

- Holding the capture back while the off-route clock is running, so that the recalculation answers first: it took away only 24 of the 70 stops beside a hold. In the other 46 the clock was not running when the aircraft came level with the node; why was not traced.
- Either half of [HLD-25] alone. Behind-the-line alone loses the VHHH and KSFO stops (21 to 35 m behind, the tone leading the pilot round), which are three of the five flights that now arrive. The tone alone loses KCLE, where the tone is at full pan with the aircraft 45 m past the line.
- A plain distance-from-the-runway test with a wider margin: the VHHH stops (22 m behind) and the nearest missed turn (26 m behind, KORD R) are 4 m apart.

**Open:** at KDEN the clearance made of the shortest route's own taxiway names (SC, L, EA, M, EC, P, ED) is routed 1.9 km along ED past the 17L hold line and never reaches the runway, where the shortest route does in 6.6 km. That is the constrained router, on main as well; the route now at least ends as the end of the route. Not flown: a missed turn above 20 kt, and either database with an OSM snapshot.

## Tenth round — hold-line calls about a line already passed (2026-11-27, 100 busiest fs2024 airports, plain navdata)

KIAD, 2026-11-26: stopped at 01C's hold line on Y5 after landing, the pilot planned the route to the gate and, 20 m down Y5 taxiing away from the runway, heard "Crossing runway 01C at Y5." `--trace KIAD:from:38.9538724,-77.4583657,166:B 71:Y5,Y,B` reproduces it on plain fs2024 navdata (the same 23 segments and start node as the app's log). The fix is [HLD-26](invariants/runway-holds.md#hld-26). Four checks are new this round (`HOLD_LINE_CALLED_BEHIND`, `CROSSING_CALLED_NO_RUNWAY`, `HOLD_LINE_CALL_REPEATED`, `RUNWAY_CROSSED_UNANNOUNCED`, in the table above); the "before" is that harness compiled against main 21a22c81d in a scratch worktree.

**The standing modes** (`all wrongturn departures rwystop missedexit`), 14,765 scenarios, every one matched:

| finding | main | after |
|---|---|---|
| `HOLD_LINE_CALLED_BEHIND` | 485 | 56 |
| `CROSSING_CALLED_NO_RUNWAY` | 289 | 101 |
| `HOLD_LINE_CALL_REPEATED` | 363 | 219 |
| `RUNWAY_CROSSED_UNANNOUNCED` | 874 | 872 |
| `OFF_ROUTE_WARNING_ON_ROUTE` | 50 | 51 |
| wrong turns warned / silent | 384 / 11 | 384 / 11 |

Landings (`compare.py`): nothing better or worse. By scenario, 429, 188, 145 and 3 gone; appeared, one each, all traced:

- `HOLD_LINE_CALL_REPEATED`, OTHH G2G via P6, P7, P6: the route passes the P6 line twice by design. Main spoke "Passing the P7 hold line." about a line behind the aircraft between the two P6 calls; without it the two read as one call repeated.
- `RUNWAY_CROSSED_UNANNOUNCED`, KATL 26L via D, C, B, D: the second crossing's hold line was already spoken about on the curve before it ("Crossing runway 08R at D.", 39 m off, before its countdown) and is latched, so "Continue" there brings no call. Main's call at that "Continue" was about another line 24 m behind the aircraft on the loop already flown, "Crossing" only through the not-found default. The pre-countdown call is the one in the KEWR AA report (a hold line spoken about before its own countdown), on main as well.
- `OFF_ROUTE_WARNING_ON_ROUTE`, PHNL 22L vacated at E: the aircraft starts facing the wrong way 5 m short of runway 04L's hold line, which is not on its route, and rolls at it while turning round: "Warning: approaching runway 04L at E, off route." Main said "Crossing runway 04L at E." there, about a line behind the aircraft, on a route that never crosses 04L.

Built in steps, each flown, each step's new findings traced: behind the nose alone lost the crossing call after "Continue" where the hold capture stops an aircraft beside the node (57 `RUNWAY_CROSSED_UNANNOUNCED`, KFLL 28R at A6); then "Passing" said about a start line behind (UUWW 24 at A5), a set-back line guarding no runway (OEJN H1), a node behind the search window called "Crossing" (KMCO 17R exit H7, four flights) and the nose swinging back past a line already flown (KATL 08R at D). The 56 left are main's as well: 46 "Crossing" calls about a line behind the aircraft whose runway the route still runs onto, reached more than the check's 150 m of travel later, after the U-turn at the route start (KORD 10L P4, at the load) or after a stop at the next line for the same runway (UUWW 01 at M1, 20 m into the turn); and 10 "Passing" calls at the load by an aircraft standing on a line its route's first node snapped past (OEJN 16R A2). One of each traced. Extending the 20 m start ignore to cover those was flown and rejected ([HLD-26]).

**Open:** a hold line spoken about before its own countdown, then latched, gets no call after "Continue" (KATL 08R at D; the KEWR AA report); a far-side line called "Crossing" for the next runway rather than its own (LTFM "Crossing runway 17R at B9B." before 17L, `RouteReachesRunwayAfter` takes any runway); and a route whose first node snaps behind an aircraft standing on a hold line (OEJN 16R A2); a line drawn as two nodes a few metres apart can still be spoken about once per node while its crossing is under way (only the node spoken about is latched). Not flown: fs2020, an OSM snapshot.

**Not yet flown, added after this round:** a passed line the aircraft heads back at off its route is spoken about as before (`IsPassedLineBehind`); "passed on the route" needs more than 25 m of route as well as three segments; both route walks test a segment by `RunwayShape.IsRunOntoBy` (a crossing drawn with no node on the pavement counts) and count a segment that starts within 150 m; the start hold is judged first only on the first segment; `HoldLineCall` reads every sentence of the frame's utterance, so the four checks above may count more on both builds. The tables above predate these; re-fly the standing modes before reading them as this branch's.

## Eleventh round — the countdown and the turn notices measured along the route (2026-11-27, 100 busiest fs2024 airports, plain navdata)

A pilot's KEWR departures to 04L via AA heard the hold-short countdown only 84 ft out ("Hold short runway 04L at AA in 75 feet. Stop."), "Passing the runway 04L at AA hold line." about the line they were to stop at, and turns with no advance notice. The FS2024 navdata splits AA into 28, 6.4 and 2.1 m pieces at the hold, and the countdown, the turn notices and "Slow for turn" measured only to the current segment's end. They now measure along the route ([RTE-41](invariants/taxi-position.md#rte-41)). New harness checks: `HOLD_COUNTDOWN_LATE`/`_MISSING`, `HOLD_CALLED_PASSING_BEFORE_STOP`, `TURN_NOW_WITHOUT_ADVANCE`, `TURN_ADVANCE_OTHER_WAY` (table above); `--trace KEWR:pick:40.6873459,-74.1859335,177.4:04L:A10,F3,A12,A,AA` replays the 21:29 departure's start (plain navdata routes it via A11, as A10 and F3 meet only in the online data, but the approach to the 04L hold is the same).

Flown before the tenth round's change ([HLD-26]) reached main: frozen main with the same harness against the change, `taxi wrongturn turnpicks departures missturn`, 19,258 scenarios, every one matched (flights per code):

| code | main | first version | final |
|---|---|---|---|
| `HOLD_COUNTDOWN_LATE` | 4,063 | 0 | 0 |
| `HOLD_COUNTDOWN_MISSING` | 5 | 0 | 0 |
| `HOLD_CALLED_PASSING_BEFORE_STOP` | 1,586 | 354 | 355 |
| `TURN_NOW_WITHOUT_ADVANCE` | 647 | 22 | 7 |
| `TURN_ADVANCE_OTHER_WAY` | 951 | 460 | 403 |
| `OFF_ROUTE_WARNING_ON_ROUTE` | 67 | 61 | 62 |
| `SPOKEN_DIRECTION_CONTRADICTS` | 7 | 4 | 4 |
| `WRONG_TURN_WARNED` / `_SILENT` | 384 / 11 | 375 / 12 | 376 / 12 |
| `MISSED_TURN_REROUTED` / `_NOTHING` / `_HELD_IN_CIRCLE` / `_STOPPED_AT_LINE` | 1,308 / 151 / 12 / 7 | 1,307 / 153 / 11 / 7 | 1,307 / 153 / 11 / 7 |
| `RUNWAY_ENTERED_UNHELD` / `HOLD_STOP_ON_RUNWAY_PAVEMENT` | 48 / 27 | 47 / 27 | 47 / 27 |
| `TAXI_NOT_ARRIVED` | 1 | 3 | 3 |

The final column adds what a review of the first version found: a junction judged on the route over 20 m or more either side and junction points less than 10 m apart taken as one (a corner drawn as two kinks, a piece drawn off the line and back), the "… now" bend measured from the segment the aircraft is on rather than the cursor's, and the incursion guard silent about the next stop only within the countdown's 600 ft along the route or once its countdown has begun. Silencing it only once a countdown line had been said was flown too and dropped: on a curving approach the node comes within the guard's 40 m before the outer tier (EFHK 34, 97 m along the route), and "Passing the runway 34 hold line." came 0.4 s before the countdown's first line, 367 flights. The one more `HOLD_CALLED_PASSING_BEFORE_STOP` (KCLE 10 at E2) is a second hold node of that line, no longer hidden by the cooldown the first version's silent latch opened while the stop was still far along the route; the one more `OFF_ROUTE_WARNING_ON_ROUTE` (ZSPD 34L at F1, between "Slow down" and "Stop") comes with the turn changes, the flight running 2 s apart from the first version's, and is the same with either guard gate.

- `TURN_ADVANCE_OTHER_WAY` by kind (first version): an advance notice on the OPPOSITE side to its "… now" 539 → 247 scenarios, "continue" before a left or right 403 → 205. The remainder is mostly two junctions close together (the notice of the first, the "… now" of the second) and turns just past the 20 degree "slight" threshold.
- The 354 `HOLD_CALLED_PASSING_BEFORE_STOP` left are a different case: a second hold node of the same line that the route passes before its stop, about 60 m out (LTFM "Crossing runway 17R at B9B." before the stop at B9B's other node). Silencing those would widen the "Crossing …" silence [HLD-21] forbids: not done.
- The wrong-turn and missed-turn changes are flights that differ in time, not in the guard: the countdown's "Slow down" and the earlier "Slow for turn" change the pilot model's speed. The new silent ones (YPDN 18 at A2, OETF 25 at D) were flown only with the change: main's pilot passed more than 4 m from the junction and never made the wrong turn. Both are silenced by the cooldown an on-route line ("Passing the runway 18 at A2 hold line.", another node of the same line) opens, which is [HLD-19] as it stands; PHNL 26R at S is the harness driving on while guidance holds short. The two new `TAXI_NOT_ARRIVED` (OETF Parking 43 → 07) pass the 07 hold after a 150 degree hairpin 3 m wider than main's flight, outside the 12 m capture.

**Measured and rejected:** skipping the next stop's node in the incursion guard (instead of latching it in silence). It freed the false off-route warnings the wrong "Passing" line's cooldown had masked, for a neighbouring line of the same runway in the countdown's last seconds (KSLC "Warning: approaching runway 16L at G, off route." between "Slow down" and "Stop" at H): `OFF_ROUTE_WARNING_ON_ROUTE` 67 → 98, and silent wrong turns 11 → 15. And the advance notice's word from the aircraft's heading alone, said up to 300 m out: "In 120 metres, continue onto taxiway L." before "Sharp left now, taxiway L." (KATL, a right-hand curve into a sharp left), and from a stand "In 110 metres, sharp right onto taxiway E2, 120 degrees." for a sharp left (KDTW D 3): opposite-side notices fell only to 303.

Replayed from the pilot's own frames through the app's real provider stack (the same online data: 115 segments, 1,783 m), the 21:29 departure now hears "Hold short runway 04L at AA in 300 feet." at 299 ft, "… in 175 feet. Slow down." at 168 ft, "… in 100 feet. Stop." at 90 ft, and "In 400 feet, sharp right onto taxiway F3, 90 degrees." 10 s before F3; the 17:33 one "… in 350 feet." at 338 ft and "In 450 feet, sharp right onto taxiway F2, 90 degrees.".

## The countdown for leg ends and cleared crossings (2026-11-27, 40 busiest fs2024 airports, plain navdata)

Merging the eleventh round into the Taxi UI Redesign branch left that branch's own stops counted down on their own segment alone: the end of a leg with no destination ([STR-27](invariants/taxi-steering.md#str-27)) and a stop the pilot was cleared across ([CLR-1](invariants/cleared-crossings.md#clr-1)). They now take the same along-route countdown (`RouteAhead.NextCountdownStop`), Continue before the line and the Hold short key judge the countdown's stop rather than the cursor's segment ([CLR-3](invariants/cleared-crossings.md#clr-3)), and the incursion guard latches that stop in silence as it does a hold short ([RTE-41](invariants/taxi-position.md#rte-41)). `CountdownTiming` now judges the `legends` and `crossthenhold` legs too, with the leg's end and a cleared stop as next stops (the table above). The same harness was built against the merge (`cd71b8875`) and against the carry-over; `VP_NOOSM=1 --airports 40 --taxi-per-airport 3`:

| code | merge | carry-over |
|---|---|---|
| `legends` (235 legs): `HOLD_COUNTDOWN_LATE` / `_MISSING` | 136 / 7 | 0 / 0 |
| `legends`: legs ended, at or past the junction, `LEG_ENDED_ON_RUNWAY` | 233, 0, 0 | 233, 0, 0 |
| `legends`: lines heard before the end, outer and Slow down / Slow down only / Stop only / none | 92 / 121 / 12 / 8 | 231 / 1 / 0 / 0 (and 1 the outer line only) |
| `crossthenhold` (50 legs): `HOLD_COUNTDOWN_LATE` / `_MISSING` | 35 / 1 | 0 / 0 |
| `crossthenhold`: `XC_CROSSING_SAID_BEFORE_ITS_SEGMENT` | 4 | 1 |
| `crossthenhold`: "Crossing runway" lines 0 / 1 / 2+, "cleared to cross" said, held at the runway | 0 / 50 / 0, 38, 0 | 0 / 50 / 0, 38, 0 |
| `taxi --clear-first-crossing` (328 flights): `XC_CROSSING_SAID_BEFORE_ITS_SEGMENT` | 26 | 11 |

Every other code is unchanged in all three runs. The `XC_CROSSING_SAID_BEFORE_ITS_SEGMENT` left are each about another hold node of the same runway (KLAX G: a node of the 25L line on the route just before the cleared stop, which the guard latched in silence), the second-hold-node case [HLD-21](invariants/runway-holds.md#hld-21) keeps. For a leg end or a cleared stop the pass check reads the countdown's own sentence, not the frame's whole utterance, which can carry a "Passing the … hold line." about another line the route passes (EGLL A9W: "Hold short taxiway A in 60 metres. Slow down. Passing the runway 27R at A9W hold line.", the leg ending 36 m on, read as a `HOLD_CALLED_PASSING_BEFORE_STOP` before the fix); hold shorts are judged as in the eleventh round.

## Twelfth round — a bridge between cleared taxiways that never meet (2026-11-27, 100 busiest fs2024 airports, plain navdata)

The pilot's KEWR 17:33 departure, "A11, A12, A, AA" to 04L: A11 and A12 share no node, the router's bridge joined A12 at the dead end of a curved branch, and the route turned onto F2 (never cleared) and went 95 m out and back ([RTE-42](invariants/taxi-bridge.md#rte-42)). `--trace KEWR:pick:40.6825084,-74.1851425,94.7:04L:A11,A12,A,AA` replays it on plain navdata, where F2 has no name: before, "In 120 metres, sharp right, 100 degrees. … Sharp right now." onto the link and "In 100 metres, sharp right, 180 degrees." for the turn back, 1,384 m to the hold; after, "Curving right." twice along A12, 1,240 m. New in the harness this round: the `ROUTE` result line and `compare_routes.py` (above); the "before" is that harness compiled against main 2a2d7d648 in a scratch worktree.

`taxi wrongturn turnpicks departures`, 17,480 scenarios matched (304 only before, 496 only after, nearly all Turn-pick scenarios whose pick changed outcome). Of 6,889 routes compared, 325 changed at 65 airports: 259 shorter (median 82 m) and 66 longer (median 50 m). Outside the Turn-pick scenarios 126 changed, 121 of them shorter; the longer ones are RJTT "F9, T, U" to 22 (+992 m: it now reaches the runway, where it stopped at U's far end after going out to U's dead end and back), KSLC "1WN, A4, B, A9, A, A11" to 16R (+566 m: it fell back to the shortest path before and now follows the clearance, with the gap-chained A9/A spur the old routes also have), KEWR gate to gate (+55 m), KABQ (+41 m) and KDAL (+37 m). 208 findings went and 30 came in the matched scenarios, each on a route that changed; none is a stop on runway pavement, an unheld runway entry or a flight that no longer arrives:

| finding | gone | came |
|---|---|---|
| `TAXI_OFF_PAVEMENT` | 50 | 0 |
| `TURN_ADVANCE_OTHER_WAY` | 27 | 3 |
| `TAXI_RECALC_WHILE_FOLLOWING` | 26 | 2 |
| `HOLD_WITHOUT_RUNWAY` | 21 | 0 |
| `LINEUP_LEAVES_MAPPED_PAVEMENT` / `LINEUP_NEVER_ALIGNED` | 16 / 9 | 0 |
| `CLEARANCE_ROUTE_DETOUR` | 13 | 0 |
| `RUNWAY_CROSSED_UNANNOUNCED` | 9 | 4 |
| `HOLD_STOP_ON_RUNWAY_PAVEMENT` / `RUNWAY_ENTERED_UNHELD` | 4 / 1 | 0 |
| `OFF_ROUTE_WARNING_ON_ROUTE` | 4 | 4 |
| `HOLD_LINE_CALLED_BEHIND` / `HOLD_LINE_CALL_REPEATED` / `HOLD_CALLED_PASSING_BEFORE_STOP` | 0 / 3 / 4 | 4 / 3 / 1 |
| `CROSSING_CALLED_NO_RUNWAY` / `HOLD_FAR_BEFORE_RUNWAY` | 5 / 1 | 1 / 1 |
| `HOLDPICK_NOT_SET`, `HOLD_NAMED_OTHER_RUNWAY`, `TURN_NOW_WITHOUT_ADVANCE`, `RUNWAY_ENTERED_UNHELD_WARNED`, `TURN_PICK_LOST_WHILE_FOLLOWING` | 8 | 0 |
| `TURN_MISS_*` (information) | 7 | 7 |

The new ones, traced: the routes that lost an out-and-back show guidance's known open cases on their new shape. ORBD 30 exit D to Parking 15 and 16 (164 m shorter, a route change while following gone) now hear "Crossing D, Runway 12." about a line 20 m behind at the start, the tenth round's open case; OTBH 16R exit E (416 m shorter, its stop on 16L/34R pavement gone) and KFLL "B8, A5, A" with a pick hear one hold line drawn as two nodes called twice; OIII gate to gate "D, B" (947 m shorter, four findings gone) hears "Passing" about a second node of the line it then stops at. YPDN 29 exit C4 now drives the cleared Y2 and is warned "off route" 13 m from it, past the 12 m tolerance; WIII and KJFK the same with a pick or a deliberate miss. KMIA, KABQ and KPIT enter a runway with its call spoken outside the check's window (information, hundreds on every build); RKSI holds 221 m before 15R/33L (the check's line is 220 m); MMMX and YBBN with a pick now drive a cleared taxiway they skipped and hear a notice of the other side; EBBR with a pick says "Crossing C6." about a taxiway's hold line. KSLC's route change while following is its A9/A spur.

Turn picks: 298 of 10,182 changed outcome, 250 of them picks refused before as "does not lead to", whose way on went out and back ([TURN-4]) and now does not: 120 honoured with an off-chart leg, 93 charted, 22 refused as a detour and 11 already made. Those are flown for the first time, and their flights bring 6 stops for a hold on runway pavement (LTFM "turn right onto C11" twice, MMMX B6, ZSSS H4, KLAX L twice) and 5 deliberate miss flights entering a runway unheld (KMSP, KATL), the category the Turn-pick round records; the same miss flights bring 16 of the 21 new `OFF_ROUTE_WARNING_ON_ROUTE` lines (the runway warning while the pilot drives the charted way 3 to 15 m off the loaded route, as main's 18 miss-flight lines do: KATL M6 "Warning: approaching runway 09L at M6, off route."); one counts as `TURN_PICK_SILENT` only because the pick's row moved when RTE-39 left the first taxiway out (OMAA "turn left onto K5": the off-chart note is in the summary). Wrong turns 376 warned and 12 silent, before and after.

The router alone, on every clearance at those airports whose consecutive taxiways share no node (64,297 routes), is measured in [RTE-42](invariants/taxi-bridge.md#rte-42): out-and-backs in controller-style clearances 817 → 92.

Measured and changed along the way, each flown: the seam's out-and-back unwinding first had no floor, and a route that went out to its first cleared taxiway and straight back lost it altogether, so route loading refused the lead-in (ZJHK gate to gate "S2, B, B10" began 430 m away in a straight line); and the route as scored was first kept only for a fallback, which left KABQ "R, Q, P, M, B" 35 m longer with Q undriven.

After review (the same day, the same modes, airports and navdata): the shared-loop test, the leg's beginning read back from `AppendBridgeLeg` and the summary sentence's meeting read from the route. Flown again from that build (its `MSFSBlindAssist.dll` byte for byte the one committed): of 7,314 routes none changed against the first version, every finding line is the same, and against main it is the run above, scenario for scenario. The router alone changes 9 of about 105,000 routes, listed in [RTE-42](invariants/taxi-bridge.md#rte-42). With online names on, the pilot's KEWR departure, replayed from an OSM and X-Plane Gateway snapshot of 2026-11-27 (the harness's `fetchosm` now saves both), built the graph the pilot flew (2,628 nodes, 5,624 edges, the same bridge from A11 node 394 to A12 node 693): "Taxiway A12." … "Curving right." … "Crossing taxiway F2." … "Curving right." … "In 80 metres, continue onto taxiway A.", 1,240 m to the hold, where the pilot heard the turn onto F2 and the turn back; the 21:29 departure "A10, F3, A12, A, AA" needs no bridge and is the pilot's route, 115 segments and 1,783 m.

## Thirteenth round — the runway lineup tone's yaw-rate lead (2026-11-28, 100 busiest fs2024 airports, plain navdata)

The pilot's KATL 27R lineup in the Fenix A320: a turn at 21°/s that went 53° past the tone's target, then 23°, 15° and 3° back and forth; 9 of the 10 runway lineups in the logs of 2026-11-22 to 28 swung 5° or more past ([STR-25](invariants/taxi-steering.md#str-25)). The lineup tone now takes the taxi tone's yaw-rate lead, fading in from 1 to 3°/s of yaw as flown in this round (to 6°/s since the round's last section). New in the harness this round: `LineupSwingMeter` and the `LINEUP` result line, `lineup_report.py`, `lineup_log_stats.py`, the delayed lineup pilot (`VP_LINEUP_REACTION`), `VP_TURN_LEADS`, `VP_LINEUPTRACE` and the A/B switch `VP_LEGACY_LINEUPLEAD` (all above).

`taxi departures`, about 2,429 runway lineups, every one paired; only the fs2024 database was installed. Three pilots: the standing pilot on the manager's default leads, and the delayed pilot at 1.3 s and at 0.4 s on the Fenix's leads (`1.3,1.7,45`). Each flew the old tone, the lead as first built (switched on whole at 1°/s of yaw, as the Taxiing tone's is), and the lead as first shipped (fading in from 1 to 3°/s; "shipped" in the tables of this section and the next). "Lined up" came in 2,414 of 2,425 lineups (standing) and 2,418 of 2,429 (delayed) in every run, with none lost against the old tone, and `LINEUP_NEVER_ALIGNED` is 11 throughout.

| pilot, tone | first swing, median / p75 / p90 | lineups with a swing ≥ 10° | with two or more swings ≥ 5° | pan side flips, median / p90 / max | bursts starting within 3° of the target, median / p90 / max | seconds to "Lined up", median | `LINEUP_WRONG_PLACE` | `LINEUP_LEAVES_MAPPED_PAVEMENT` |
|---|---|---|---|---|---|---|---|---|
| standing, old | 0° / 0° / 0° | 3 | 0 | 2 / 4 / 16 | 2 / 5 / 20 | 51.5 | 207 | 126 |
| standing, step at 1°/s | 0° / 0° / 0° | 0 | 0 | 2 / 4 / 10 | 4 / 16 / 28 | 51.1 | 218 | 140 |
| standing, shipped | 0° / 0° / 0° | 0 | 0 | 2 / 4 / 18 | 2 / 5 / 22 | 50.7 | 216 | 136 |
| 1.3 s late, old | 36° / 71° / 88° | 1,523 | 657 | 3 / 5 / 14 | 2 / 5 / 15 | 39.4 | 360 | 578 |
| 1.3 s late, step at 1°/s | 6° / 18° / 33° | 1,048 | 71 | 3 / 6 / 15 | 4 / 8 / 23 | 38.5 | 407 | 344 |
| 1.3 s late, shipped | 8° / 18° / 33° | 1,096 | 71 | 3 / 5 / 18 | 2 / 5 / 14 | 37.3 | 376 | 347 |
| 0.4 s late, old | 0° / 28° / 44° | 911 | 320 | 2 / 4 / 12 | 2 / 4 / 13 | 36.5 | 289 | 321 |
| 0.4 s late, step at 1°/s | 0° / 0° / 0° | 14 | 0 | 2 / 4 / 12 | 4 / 9 / 22 | 37.8 | 392 | 311 |
| 0.4 s late, shipped | 0° / 0° / 0° | 14 | 0 | 2 / 4 / 12 | 2 / 5 / 12 | 36.5 | 366 | 314 |

**The step at the gate.** The lineup tone's thresholds are 0.5° and 1°. Switched on whole at 1°/s, the lead stepped the fed error by lead × 1°/s (1.3° on the Fenix), more than that whole band, so each time the yaw crossed 1°/s in the last degrees the tone cut out or back in: bursts starting within 3° of the target doubled (90th percentile 5 → 16 for the standing pilot), and that dither moved "Lined up" down the runway (the 0.4 s pilot's `LINEUP_WRONG_PLACE` 289 → 392, a median 1.3 s later). Side flips do not see it; the bursts were added to the meter for it after the branch review. With the fade the bursts are the old tone's again and the swings are those of the step build above 3°/s. A fade as the yaw rate minus 1°/s was flown too: the same bursts, a few fewer wrong-place lines (215, 364, 356), but a 10° median first swing and 1,231 lineups with a swing ≥ 10° for the 1.3 s pilot.

**What still costs.** "Lined up" comes farther along the runway with the lead: `LINEUP_WRONG_PLACE` (more than 120 m from the expected point) 207 → 216 for the standing pilot, 360 → 376 and 289 → 366 for the delayed ones, and the standing pilot's off-pavement lineups 126 → 136. A pilot who reads the pan as the error finishes a turn later on a tone that centers early. Seconds to "Lined up", shipped minus old, lineup by lineup: standing median −0.9 (sooner), 90th percentile +2.7, 189 of 2,414 later by 3 s or more; 1.3 s pilot median +0.1, 90th percentile +5.9; 0.4 s pilot median +0.7, 90th percentile +6.1 (15 m at its 10 kt is 3 s). The eleven backtrack turnarounds, a 180° turn, are a median 1.0 s, 1.9 s and 8.4 s later. Traced with `VP_LINEUPTRACE=1` on the step build (EGLL IX NB2W to 09R, KLAS IX E to 01R, KIAD IX J to 19L): the standing pilot's new wrong-place lines sat just over the check's limit (121 to 147 m), its largest new off-pavement figure (KIAD IX J, 51 m against the check's 12 m) is an intersection 60 m before the runway's END, where both flights run off the mapped end and the led one 9 m farther, and the one new `RUNWAY_ENTERED_UNHELD` (KLAS IX E, both delayed pilots) is 251 m after the last hold against the check's 250 m. The 0.4 s pilot's 77 more wrong-place lines were not traced one by one.

**Not measured: the app's frame rate.** The harness steps guidance at 10 Hz; the app runs it once per sim frame, and the heading-error and yaw-rate filters work per frame. In a steady turn the smoothed error trails the nose by about 0.3 s here and by 0.1 s or less in the app, so the same lead centers the tone about 0.2 s of turn earlier in the sim than in these tables, and the old tone is late by that much more here ([STR-25](invariants/taxi-steering.md#str-25)). None of the nine runs was flown at the app's rate.

Flown as throwaway variants on the step build, never committed, and measured with the FIRST version of the meter and the delayed pilot (target jumps still counted as swings, the delayed pilot late until a swing had stopped), so compare within this table only:

| variant | 1.3 s late: first swing median / p75, wrong place, leaves pavement | 0.4 s late: swings ≥ 10°, wrong place, leaves pavement | standing: wrong place, leaves pavement |
|---|---|---|---|
| the step build | 12° / 21°, 359, 291 | 168, 282, 182 | 218, 140 |
| slower sweep (full-pan band = 2 s of yaw, 15° to 45°) | 7° / 14°, 382, 288 | 159, 294, 187 | 218, 141 |
| no lead on the entry stub | 18° / 71°, 396, 489 | 668, 324, 235 | 219, 141 |
| lead on the closing rate (yaw rate minus the target's own rotation) | 16° / 31°, 361, 324 | 199, 252, 171 | 217, 140 |
| the last two together | 24° / 71°, 381, 488 | 668, 302, 227 | 218, 139 |

Leaving the lead off the entry stub loses most of the gain, because the opening turn happens there. None of these removes the standing pilot's rise.

Three harness lessons from this round. A pilot whose rule depends on what the tone made it do confounds the comparison: the delayed pilot first taxied at 10 kt only through its opening swing, and stayed late until a swing had stopped, so with the lead (often no swing at all) it kept the speed and the lateness to the end; the speed is now one value for the whole lineup and the lateness ends with the opening turn. A target that jumps across the nose is not the nose swinging past it: the first meter counted the entry stub's handover as a swing (first swing "46° → 12°" then, 36° → 8° of real crossings now). And `compare.py` reads any results line of ten or more pipe fields as a landing, so a new line keeps its values in one comma-joined field.

### Flown again, 2026-11-29: "Lined up" waits for the nose

The branch review found that "Lined up" could be called, and Takeoff Assist armed, in a turn sweeping through the runway heading; the pilot's takeoff_assist logs showed it in most lineups ([STR-8](invariants/taxi-steering.md#str-8): 163 armings, 113 with the nose turning at 3°/s or more, 93 more than 2° off within 4 s). The app now holds the call until the yaw is under 3°/s. The meter stops at "Lined up", so a pass that used to be called now gets measured to its end, and the tables above, flown on 2026-11-28, read a little differently on this build. The same runs again (the final build writes the same `CODES` and `LINEUP` lines as the throwaway build that flew the condition first):

| pilot, tone | first swing, median / p75 / p90 | lineups with a swing ≥ 10° | with two or more swings ≥ 5° | pan side flips, median / p90 / max | bursts starting within 3° of the target, median / p90 / max | seconds to "Lined up", median | `LINEUP_WRONG_PLACE` | `LINEUP_LEAVES_MAPPED_PAVEMENT` |
|---|---|---|---|---|---|---|---|---|
| standing, old | 0° / 0° / 0° | 3 | 0 | 2 / 4 / 16 | 2 / 5 / 20 | 51.6 | 207 | 127 |
| standing, shipped | 0° / 0° / 0° | 0 | 0 | 2 / 4 / 18 | 2 / 5 / 22 | 50.7 | 216 | 136 |
| 1.3 s late, old | 42° / 70° / 88° | 1,584 | 657 | 3 / 6 / 14 | 2 / 5 / 15 | 40.8 | 373 | 581 |
| 1.3 s late, shipped | 8° / 18° / 33° | 1,124 | 71 | 3 / 5 / 18 | 2 / 5 / 14 | 37.3 | 377 | 347 |
| 0.4 s late, old | 2° / 30° / 44° | 1,039 | 320 | 3 / 4 / 12 | 2 / 4 / 13 | 37.1 | 294 | 324 |
| 0.4 s late, shipped | 0° / 0° / 0° | 14 | 0 | 2 / 4 / 12 | 2 / 5 / 12 | 36.5 | 366 | 314 |

"Lined up" came in 2,414 of 2,425 and 2,418 of 2,429 lineups in every run, as before. Seconds to "Lined up", shipped minus old, lineup by lineup: standing median −0.9, 90th percentile +2.6; 1.3 s pilot −0.1 and +5.7; 0.4 s pilot +0.2 and +4.8.

**The condition alone**, shipped tone, before against after: the time to "Lined up" changed in 2 lineups for the standing pilot, 85 for the 1.3 s pilot (75 of them 3 s or more later) and 7 for the 0.4 s pilot; no lineup lost. Read with a throwaway meter that followed the nose after the call: a stop more than 5° off after "Lined up" in 15 lineups for the 1.3 s pilot before, none after; on the old tone 63 → 0 and 131 → 0 for the two delayed pilots. A condition at 1°/s, flown and not adopted: nearly every "Lined up" 0.3 s later, `LINEUP_WRONG_PLACE` 217, 390 and 372.

**The delayed pilot's rule.** Its delay ends when the yaw has reached 3°/s once and then fallen to 0.3°/s; a small correction on the entry taxiway does that. Read with the throwaway meter: the delay ended after under 15° of turn in 21% (old tone) and 31% (shipped) of the 1.3 s pilot's lineups, and a turn of 30° or more was then flown without it in 18% and 27% (0.4 s pilot: 25% and 24%). A rule that ends the delay only after a turn of 15° or more, flown as a throwaway variant:

| pilot, tone | first swing, median / p75 | lineups with a swing ≥ 10° | with two or more swings ≥ 5° | `LINEUP_WRONG_PLACE` | `LINEUP_LEAVES_MAPPED_PAVEMENT` | lineups delayed to the end |
|---|---|---|---|---|---|---|
| 1.3 s late, old | 46° / 71° | 1,886 | 1,011 | 394 | 593 | 20 |
| 1.3 s late, shipped | 10° / 19° | 1,490 | 83 | 348 | 292 | 98 |
| 0.4 s late, old | 24° / 36° | 1,482 | 337 | 285 | 281 | 176 |
| 0.4 s late, shipped | 0° / 0° | 15 | 0 | 346 | 272 | 546 |

A lineup with no 15° turn in it stays delayed to the end under that rule, more often on the shipped tone. So each rule flies the two tones with a slightly different pilot, in opposite directions, and the lead's gain holds under both; the committed rule stays (the owner's decision).

**A side latch at the start of a turnaround**, flown and left out: the figures are in [STR-25](invariants/taxi-steering.md#str-25).

A harness lesson: one build with the candidate changes behind environment switches, flown beside the unchanged build, costs a minute a run and shows whether a meter changed the flight (it must not: the instrumented and the committed harness wrote the same lines).

### Flown again, 2026-11-29: the fade ends at 6°/s

The pilot's second flight on the lead (an aircraft with a 1.7 s lead at KBOS 33L, [STR-25](invariants/taxi-steering.md#str-25), "The fade's end") had a clean 124° turn and then a small correction in which the whole lead, reached at 3°/s, put the tone on the far side with 4° still to go; the pilot stopped 1.8° short. The fade's end was flown at 3 (as first shipped), 4.5, 6 and 8°/s with the three pilots, from a throwaway build with the end behind a switch (the setting at 3 wrote the shipped build's lines, and the committed 6 the lines of the switch at 6). A short stop is a turn that dies with 1° to 6° still to go, counted by a throwaway meter.

| pilot | full lead from | first swing, median / p75 | lineups with a swing ≥ 10° | with two or more swings ≥ 5° | short stops | seconds to "Lined up", median | `LINEUP_WRONG_PLACE` | `LINEUP_LEAVES_MAPPED_PAVEMENT` |
|---|---|---|---|---|---|---|---|---|
| standing | 3°/s | 0° / 0° | 0 | 0 | 328 | 50.7 | 216 | 136 |
| standing | 4.5°/s | 0° / 0° | 0 | 0 | 327 | 50.8 | 216 | 134 |
| standing | 6°/s | 0° / 0° | 0 | 0 | 338 | 50.9 | 215 | 133 |
| standing | 8°/s | 0° / 0° | 0 | 0 | 364 | 51.0 | 215 | 133 |
| 1.3 s late | 3°/s | 8° / 18° | 1,124 | 71 | 3,666 | 37.3 | 377 | 347 |
| 1.3 s late | 4.5°/s | 9° / 18° | 1,185 | 80 | 3,872 | 36.7 | 367 | 348 |
| 1.3 s late | 6°/s | 10° / 18° | 1,238 | 90 | 4,040 | 36.5 | 357 | 348 |
| 1.3 s late | 8°/s | 12° / 20° | 1,295 | 112 | 4,107 | 36.4 | 339 | 344 |
| 0.4 s late | 3°/s | 0° / 0° | 14 | 0 | 2,837 | 36.5 | 366 | 314 |
| 0.4 s late | 4.5°/s | 0° / 0° | 14 | 0 | 2,706 | 36.0 | 357 | 311 |
| 0.4 s late | 6°/s | 0° / 0° | 14 | 1 | 2,314 | 35.7 | 347 | 310 |
| 0.4 s late | 8°/s | 0° / 0° | 14 | 1 | 2,225 | 35.4 | 326 | 306 |

"Lined up" came in 2,414 of 2,425 and 2,418 of 2,429 lineups in every run. Side changes of the tone within 6° of the target and bursts starting within 3° stay about as they were at every setting (within 3%). Seconds to "Lined up", 6 against 3, lineup by lineup: a median 0.8 s sooner for both delayed pilots, 0.1 s later for the standing one. So the later end gives a pilot who reacts in time back some of what the lead cost (position and time, and for the 0.4 s pilot fewer short stops), and takes from the pilot who is 1.3 s late a tenth of the swing gain: 1,238 lineups with a swing of 10° or more against 1,124, where the tone without the lead has 1,584.

The flight's own lineup, replayed row by row through each setting (the turn as logged, so the cue alone, never how the turn would have gone): the tone on the side away from the target for 1.6 s at 3, 0.7 s at 4.5, 0.1 s at 6 and never at 8; but at 8 it also never goes quiet at the end of the main turn (4.7°/s with 5° to go), so there is no cue to ease off there. 6 is the committed value.

A harness lesson: a logged lineup replays offline through `GuidanceGeometry.LeadToneError`, since the lineup rows carry the smoothed error and the yaw rate (`fed`, `yaw`). The replayed value at the flown setting matched the logged one to 0.02°. It is the cheapest check of a change to what the tone is fed, and it sees the real yaw rate, ripple included, which the harness does not.

## Fourteenth round — a runway passed round its end, between its hold lines (2026-12-05, 100 busiest fs2024 airports, plain navdata)

The pilot's KBOS taxi "E, E2, K, B, N" to 22L: taxiway N passes 27 m beyond the end of runway 15L/33R between two hold lines named "runway 15L at N", and the app counted crossings of 15R and 22R only ([HLD-27](invariants/runway-end-crossings.md#hld-27)). `--trace "KBOS:pick:42.3601804,-71.0204418,301.3:22L:E,E2,K,B,N@15R"` replays it. Before: "… crossing runways 15R at N and 22R at N.", "Passing the runway 15L at N hold line." at 335 s and again at 358 s, no stop. After: "… crossing runways 15R at N, 15L at N and 22R at N.", "Hold short runway 15L at N in 120 metres.", "… in 60 metres. Slow down.", "Stop. Hold short of runway 15L at N. Press continue when cleared.", and after Continue "Passing the runway 15L at N hold line." at the far line. The route is the same 61 segments.

New in the harness this round: `HOLD_FOR_RUNWAY_END` (above). The pilot never enters the runway of such a stop, so without it every new stop reads as `HOLD_WITHOUT_RUNWAY`, a defect's code. The "before" is this harness compiled against the app at a4d041b00. The harness change alone, on that app, against the committed harness: the same lines over the 12,201 flights of `taxi`, `departures` and `rwystop`. Two refinements came from flying it, each measured the same way: an end pass stays pending for 150 m and is dropped when that runway is entered (a lineup that swings a few metres round the threshold first: 28 lines on the old app before the refinement), and the flight's last stop for the destination runway is never relabeled (five `HOLD_WITHOUT_RUNWAY` lines at KABQ, KONT and OIII over the six modes, a lineup that never reaches the pavement, had become end passes).

`taxi wrongturn departures rwystop missedexit turnpicks`, 26,750 scenarios, none on one side only. Of 10,048 routes compared none changed. Finding lines 9,327 → 9,359: 32 came, all `HOLD_FOR_RUNWAY_END`, and two lines of those flights moved by 1 and 2 m (KABQ `RUNWAY_CROSSED_UNANNOUNCED` at 1,675 m for 1,673, KPDX `WRONG_TURN_WARNED` 76 m before the line for 77); 17 `LINEUP` result lines of those flights differ by tenths of a second. No other code came or went.

| airport | runway end | the stop | beyond the end | flights |
|---|---|---|---|---|
| OIII | 11L/29R, on D | "runway 29R" | 94 m | 13 |
| WMKK | 14R/32L | "runway 14R at P1" (8), "runway 14R at C1" (1) | 44 to 50 m | 9 |
| KPDX | 03/21, on K | "K, Runway 21" | 42 to 50 m | 6 |
| KABQ | 03/21 | "Runway 21" (2), "runway 21 at B" (1) | 81 to 82 m | 3 |
| MMMX | 05L/23R | "A1, Runway 05L" | 62 m | 1 |

Two more such stops are on both builds (KABQ, the Turn-pick flights of "E, P, M, B, F" with "turn left onto B": "Stop. Hold short of runway 21 at B." and the track 25 m beyond the end of 03/21).

The OIII flight (`--taxi-per-airport 10 --trace "OIII:any:Gate 126 - Gate Small (Jetway) -> Runway 29L"`, 94 m beyond the end of 11L/29R) showed what KBOS did not, and changed the app ([HLD-29](invariants/runway-end-crossings.md#hld-29)). Before the change: no crossing in the summary, four hold-line calls for 29R ("Passing the runway 29R at D hold line." twice, "Passing the runway 29R hold line.", "Passing the Runway 29R hold line.") and no stop. With the stop alone: "Stop. Hold short of runway 29R. Press continue when cleared.", then "Continuing. Passing the runway 29R hold line." about the line of the runway just held short of. As committed: "Route to Runway 29L via D. 2.0 kilometres, crossing runway 29R.", the two "at D" lines as before (they stand earlier along D and bracket nothing), "Hold short runway 29R in 120 metres.", "… in 50 metres. Slow down.", "Stop. Hold short of runway 29R. Press continue when cleared.", "Continuing." with "Crossing runway 29R.", and "Passing the Runway 29R hold line." at the far line. The harness counts passing the end as the answer to that "Crossing" call. At KBOS nothing is said at the near line after Continue, at the 15L stop as at the 15R and 22R ones, so its flight never reached the wording.

A harness lesson: isolate a new check before reading an A/B with it. The same harness on both builds keeps the comparison fair, but only the committed harness against the new one on the OLD app shows what the check itself relabels, and both refinements above were found that way, never in the A/B.

### Flown again, 2026-12-07: the review fixes

Three builds, the six modes above, 10 shards each: the PR as authored, the same app under the new harness, and the fixed app under the new harness. The harness now takes an end pass only where the graph has a hold line of that runway on each side of it, within 200 m of where the track changes side (`DepartureRig.HoldLineOnEachSide`): before, any change of side up to 150 m beyond an end answered a stop or a "Crossing" call naming that runway. The app holds an end crossing at its near line or not at all, keeps an entry of the runway from the far line as a passage of its own, and the briefing runs its hold pass without end crossings ([HLD-27](invariants/runway-end-crossings.md#hld-27), [HLD-28](invariants/runway-end-crossings.md#hld-28)).

All three builds give the same 8,835 finding lines, line for line, over 20,614 `CODES` lines and 10,115 routes, none changed. `HOLD_FOR_RUNWAY_END` is 34 on each (the 32 above and the two KABQ Turn-pick flights), so the stricter check takes every end crossing flown. No flight of the sweep has a recalculated route that starts at a near line, or an entry of the runway from a far line: those two fixes are pinned by unit tests alone (`RunwayEndCrossingHoldTests`). The KBOS trace above is the same 715 lines on the PR as authored and on the fixed app.

## Sixteenth round — an entry stub that ended short of the runway (2026-12-26, 56 fs2024 airports, plain navdata)

The pilot's OTHH lineup on 34R from taxiway A: after Continue the tone turned 50° left at the hold line and led across the grass ([STR-19](invariants/taxi-steering.md#str-19)). `--trace "OTHH:pick:25.2650,51.6095,338:34R:W1,W4,J,S,C,A"` replays it. Before: "Entering Runway 34R, heading 336. Turn left.", `LINEUP_LEAVES_MAPPED_PAVEMENT` 37 m, "Lined up" 86 s after Continue. After: "Entering Runway 34R, heading 336. Continue onto the runway, then turn left.", no finding, "Lined up" after 64 s.

`taxi departures`, 2,808 scenarios at the 45 airports with the most taxi paths and KVPS, KBOS, KSTL, KCOS, KDEN, LSZH, EHAM, EIDW, ENGM, KSEA and KDCA, none on one side only, no route changed of 2,436. Of 1,489 lineups 35 changed, all of them with a stub they did not have; 1,485 lined up on both builds, and none was lost.

| finding | before | after |
|---|---|---|
| `LINEUP_LEAVES_MAPPED_PAVEMENT` | 88 | 57 |
| `LINEUP_WRONG_PLACE` | 132 | 118 |
| `HOLD_NAMED_OTHER_RUNWAY` | 7 | 6 |
| `RUNWAY_CROSSED_UNANNOUNCED` | 572 | 573 |

Every other code has the same count. The one that came is KSTL 12R from taxiway D: the lineup now follows D over the corner of 06/24 onto 12R, where before it cut across the grass beside it, and the hold line now names both ("Stop. Hold short of Runway 12R and runway 06."). The check wants a "Crossing" call, which a destination hold never gives.

Of the 57 that are left, 41 had a stub before as well and are unchanged. Three got one now and are unchanged too (EHAM 06, KABQ 21 and LEMD 18L, entered for a backtrack, where the tone leads to the backtrack and not along the stub). The other 13 have no way on from the hold line that the rule allows.

`VP_STUBSTATS=1` now prints with each stub how far along the runway from the takeoff end it stops ("at") and, for an intersection, how far the exit itself lies ("want"). None of the full-length stubs that came ends more than 84 m from the end. A review then added four limits: the farther of two curves, a way on far down the runway, another runway on the cut-off tail, and an end at least 10 m inside the edge. The same sweep again gave the same codes in every scenario; 12 of the 1,499 stubs changed, the added end point making them 1 to 10 m longer.
## Fifteenth round — straight on, not round (2026-12-24, 100 busiest fs2024 airports, plain navdata)

An A350 stopped on L9 at OTHH, heading 349°, cleared "L9, K, L11, J, L10, K, G, W1", was told to turn round ([RTE-49](invariants/route-runway-start.md#rte-49)). `taxi wrongturn missedexit departures` on one build, `VP_LEGACY_TURNROUND=1` against the committed router: 1,000 wrong turns, 1,932 taxis, 1,656 missed exits, 2,838 departures. Of 5,593 routes compared 68 changed, at 42 airports: 67 of the missed exits, one of the taxis, no departure. 64 got longer and 4 shorter, from −471 to +1,171 m. The taxi: OMDB from the 12L exit at M12A 3,413 → 3,722 m, there with a new 19 m of `TAXI_OFF_PAVEMENT`.

| finding | turning round | straight on |
|---|---|---|
| `CROSSING_CALLED_NO_RUNWAY` | 91 | 87 |
| `HOLD_CALLED_PASSING_BEFORE_STOP` | 129 | 126 |
| `HOLD_LINE_CALLED_BEHIND` | 49 | 40 |
| `HOLD_LINE_CALL_REPEATED` | 189 | 187 |
| `HOLD_WITHOUT_RUNWAY` | 119 | 113 |
| `OFF_ROUTE_WARNING_ON_ROUTE` | 48 | 46 |
| `RUNWAY_CROSSED_UNANNOUNCED` | 1,137 | 1,133 |
| `RUNWAY_ENTERED_UNHELD_WARNED` | 44 | 43 |
| `TAXI_OFF_PAVEMENT` | 1,396 | 1,357 |
| `TAXI_RECALC_WHILE_FOLLOWING` | 227 | 213 |
| `TURN_ADVANCE_OTHER_WAY` | 341 | 340 |

A few flights gained a `RUNWAY_CROSSED_UNANNOUNCED` line. Two were traced (KMSP 22, KFLL 10L): both routes cross the same runway, the new one after a stop at its hold line.

The first A/B showed two faults of the change itself: a way on whose lead-in the length guard refused fell back to a straight line over the grass, and a gate that counted runway nodes refused a longer stretch of the same crossing. Both are in the rule. The figures are those after the reviews: a way on that ends short of where the turning route ends is refused (73 routes changed before it), and the taxiways to leave out are counted again when the turning route is taken after all, and an aircraft on runway pavement is never sent on along it (71 routes before that; `taxi` and `missedexit` flown again for it, both sides, the other two modes having no changed route). Only the fs2024 navdata was flown.
## "Slow for sharp turn." ten seconds out (2026-12-24, 100 busiest fs2024 airports, plain navdata)

`taxi wrongturn missedexit departures` on one build that also held the straight-on route, a change of its own that this change does not need, the advice before a sharp turn at 6 s against 10 s ([RTE-41](invariants/taxi-position.md#rte-41)). No route changed. The harness's pilot obeys the advice, so flights differ in time: `CROSSING_CALLED_NO_RUNWAY` 87 → 86, `HOLD_FAR_BEFORE_RUNWAY` 54 → 52, `HOLD_LINE_CALL_REPEATED` 188 → 192, `HOLD_STOP_ON_RUNWAY_PAVEMENT` 30 → 29, `OFF_ROUTE_WARNING_ON_ROUTE` 46 → 47, `RUNWAY_CROSSED_UNANNOUNCED` 1,127 → 1,125, `TAXI_NOT_ARRIVED` 5 → 4, `TAXI_OFF_PAVEMENT` 1,343 → 1,342, `TAXI_RECALC_WHILE_FOLLOWING` 212 → 204, `TURN_ADVANCE_OTHER_WAY` 337 → 345, `WRONG_TURN_REROUTED_HELD` 4 → 3, `WRONG_TURN_REROUTED_NO_RUNWAY` 7 → 6, `WRONG_TURN_SILENT` 14 → 15, `WRONG_TURN_WARNED` 377 → 378.

At OTHH (the flight behind the change, an A350 at 17 kt; the harness's pilot, who brakes as told) the advice came 3.5 s before "Sharp right now" with the 6 s and 7.8 s before it with the 10 s. At a steady speed the 10 s are 4.8 s before it.

### Said once for a turn (2026-12-24, review)

The advice came again after its 8 s cooldown while the aircraft was still above 8 kt. Worked out for a pilot who answers half a second after the call and brakes to 7 kt (`RouteAheadTests`, seconds before the "… now"):

| speed | 0.7 m/s² | 0.8 m/s² | 0.9 m/s² |
|---|---|---|---|
| 15 kt | 10.2 | 10.6 | 10.9 |
| 17 kt | 11.2 | 11.9 | 12.4 |
| 20 kt | 11.2 and **3.2** | 12.3 and **4.3** | 13.2 |
| 25 kt | 9.3 and **1.2** | 12.0 and **3.9** | 13.7 and **5.6** |
| 28 kt | 8.0 | 9.8 and **1.7** | 13.0 and **4.9** |

The bold ones are the repeats now left out: it is said again only above 12 kt with more than 3 s to go to the "… now", or once the aircraft has been below 5 kt ([RTE-41](invariants/taxi-position.md#rte-41); this second case, and the first advice for a junction no longer waiting out the cooldown, came after the runs below and were not flown).

Heard in the harness too, in 24 flights traced at KATL, KDFW, EHAM and OTHH. KDFW to Parking 27 (`KDFW:taxi:7`): the repeat 1.2 s before "Slight left now, taxiway C.", which without it is "Sharp left now, taxiway C.". KATL to A 29 (`KATL:taxi:3`): the repeat 1.2 s before "Sharp left now.". Both are gone. A third flight (KDFW to B 33) now hears "Slow for turn." for its next turn, which the repeat's cooldown had kept back; the other 21 speak the same.

The four modes above flown again, this branch before and after: 7,352 flights, no route changed. `RUNWAY_CROSSED_UNANNOUNCED` 1,135 → 1,137, `TAXI_OFF_PAVEMENT` 1,395 → 1,394, `TAXI_RECALC_WHILE_FOLLOWING` 220 → 219, `TURN_ADVANCE_OTHER_WAY` 347 → 351, `WRONG_TURN_WARNED` 381 → 376, `WRONG_TURN_SILENT` 15 → 16. The one new silent wrong turn (YPDN, Parking 215) is not new to the app: the harness turns off only within 4 m of the junction, and before, that flight passed it further out and never made the wrong turn.

## The nose at a hold line (2026-12-30, 15 fs2024 airports, 6 plans each, plain navdata)

[HLD-30](invariants/hold-abeam.md#hld-30): `WSSS,EDDB,LFPG,FAOR,OKKK,KEUG,EGSS,EGCC,KLBB,FACT,LICC,KPDX,LEPA,KMSY,LROP`, the app before against after, without `VP_NOSE` and with 27.7. Scenarios with no finding:

| mode (scenarios) | before | after, no nose | after, 27.7 |
|---|---|---|---|
| `taxi` (176) | 114 | 122 | 122 |
| `departures` (404) | 224 | 231 | 238 |
| `legends` (110) | 108 | 108 | 108 |
| `landings` (574) | 550 | 550 | 550 |

`RUNWAY_CROSSED_UNANNOUNCED` loses 22 lines without a nose and 27 with it: the tick the incursion guard had put on a line in silence is cleared at Continue. One `HOLD_LINE_CALL_REPEATED` came with that (KPDX E, named again at the far line).

With 27.7 the departures also lose 20 `HP_HELD_AWAY_FROM_POINT`, 5 `OFF_ROUTE_WARNING_ON_ROUTE` and 4 `HOLD_FAR_BEFORE_RUNWAY`. Sixteen `HP_HOLD_NOT_NAMED` came for flights that had `HP_HELD_AWAY_FROM_POINT` before: held at another line than the point picked, now inside the check's distance. Nine `LINEUP_LEAVES_MAPPED_PAVEMENT` came where the aircraft is held in the middle of a turn back it is cutting (EGCC VD2, LICC E to 08, KPDX 6B) or on a take-off from the wrong end the harness picked (LFPG Z1). The other new lines are flights a few metres either side of a check's bound (WSSS D5 13 m off in a hairpin, EDDB CAT3, KPDX E 13A), a runway in the data twice (KLBB S) and LROP spot 211, whose backtrack wanders on the old app too.

Before the nose had a measure of its own along the route, 32 of 141 departures at ten airports were not held at "Stop." and 22 of 116 were held with the nose past the line. A second look at other airports then found an aircraft swinging wide taken for one coming off the runway and not held (KATL N to D), and a nose outside a tight turn held 9 to 23 m over the line (EDDM A8 to 08L, KMIA M9 and Q10). With both closed, `taxi` and `departures` (549 flights at `KATL,EDDM,KMIA,KORD,KBOS,FACT,KLBB` and ten of the airports above, 6 plans each, with 27.7 and with 11.6, rolling on and with `VP_STOP_AT_STOP=1`) have no `NOSE_PAST_HOLD_LINE` and no `STOP_NOT_HELD`. With 12 plans `NOSE_PAST_HOLD_LINE` is left at KPDX holding points 0E and 6B, 5 and 12 m over, where the way goes past the line and turns back to it.

Twelve more airports with tight turns before their lines (`LLBG,KPHL,KCLE,KATL,KMIA,EDDM,KMEM,EDDH,KAUS,KPIT,VIDP,LTFM,VABB`, KATL, KMIA and EDDM again, 12 plans) showed four more: held in the middle of a U-turn (LLBG R3 to K), told "Stop." and not held once turned along the runway (KPHL E to E4, four flights), held 15 m over the line 57 m beside its node (KATL N to D, which the check missed until it measured squarely to the runway as well) and a tail left on the runway just crossed (KMIA K2). With those closed the 17 airports above are still clean, and of 758 flights here with 27.7 these are left: KMEM M4 to 18R and 36L, 6 m over in a turn of 140 degrees from a taxiway 25 m before the line, and two routes that start less than 50 m before a line pointing away from it (KPHL D4, KPIT P), 4 to 14 m over. With 11.6 also KCLE J (4 m), and one flight that stops on "Stop." at the start of a turn of 170 degrees and is held only once it rolls on (KCLE A).

`missturn` flies the same without a nose. With 27.7 one of its places goes: at KPDX C to E the turn lies nearer runway 10R's line than an A350-1000's nose is held before it.

What the traces found on the way, each fixed: a lineup tone that left the taxiway 40 m before the line, one that led round in circles (KMSY F to 29), a pilot who stopped at "Stop." and was never held, a crossing never named (KPDX 21 at B), and a stop beyond a runway with the tail still on it (KMSY B).
