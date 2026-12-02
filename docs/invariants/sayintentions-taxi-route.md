# SayIntentions taxi_route — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/sayintentions-taxi-route.md`, which Claude Code loads when it reads matching code. Background: [sayintentions.md](../sayintentions.md).

## SITR-1

- `taxi_route` in flight.json is a comma-separated string. A runway token ("RWY24", "rwy 7l", "RWY-09") can sit at either end or in the middle, and each position means something different:
  - FIRST token: the runway the route STARTS on, as in "RWY24, E7, T, G1" (written by LEIB on 2026-12-02 after a touchdown, the aircraft rolling out on 24). It is where the aircraft already is, never a destination and never a taxi step. A lone "RWY24" is therefore a leading runway, not a destination.
  - LAST token, when it is not also the first: the destination runway ("Y, Y1, W, D, D3, RWY17L", the changelog's example). "RWY24, E7, T, A, RWY24" is a taxi back to the runway landed on: leading and destination are both 24.
  - Any other position: a runway the route passes over ("A, RWY27, A"). It is dropped from the taxiways, and recorded in `MiddleRunways`.
- Taxiway tokens are kept as written and in order, nothing removed and nothing collapsed: "A, RWY27, A" gives two entries, and "T, T, G1" gives three. The clearance's raw list does not collapse a repeat either ([SI-14]). A token that is not a runway designator ("RWY", "GATE 24") is a taxiway token with its text unchanged; a string without commas is one token.
- Regexes carry `RegexOptions.CultureInvariant` ([SIC-11]); a taxiway such as "i" must survive tr-TR unchanged.

## SITR-2

- `BuildSayIntentionsDestinationCandidates` takes two optional trailing values from the parsed `taxi_route`: the destination runway (the route's trailing runway) and the leading runway (the one the aircraft just left). Off a known arrival the destination runway is the FIRST candidate. The known-arrival branch stays gate candidates only ([SI-5]); a runway token is never offered there.
- Keeping the leading token out of the list is not enough. Off a known arrival (no assigned gate, or an airport that is not `flight_destination`) the chain still ends with the flight file's own runway fields (`ClearedForTakeoff`/`DepartureRunway`/`Runway` and `ClearedForLanding`/`ArrivalRunway`). With the 2026-12-02 LEIB values (touchdown, rolling out on 24, flight file still holding 24) those would have seated runway 24, the runway just landed on. So the leading runway also STRIKES that runway from those two flight-file candidates, both sides compared through `CleanRunway`.
- It never strikes the controller's own words (the transcript's runway and gate) or the route's own trailing token: a taxi back to the runway just landed on ("RWY24, E7, T, A, RWY24") still gets its destination.
- When nothing is left, the import ends as it does today with "SayIntentions route unavailable. No usable assigned runway or gate found."
- With both values null the list is identical to the one before `taxi_route` was read.

## SITR-3

- The switch is `ParsedTaxiRoute.HasTaxiways`: when `taxi_route` names at least one taxiway, `BuildTaxiRouteFromSayIntentionsAsync` builds the sequence with `SayIntentionsTaxiRouteResolver.ResolveTaxiRoute` and the source is `TaxiwaySource.TaxiRoute` (`source=taxiRoute` in the log). An empty or missing field, or one that holds only runway tokens, takes the fallback path, which is the import as it was before: the clearance parse, the snapped ground track and `ChooseTaxiwaySource`.
- On the taxi-route path the sequence is not checked against the transcript: no agreement walk, no length guard, no "differs" line. The owner decided this on 2026-12-02: a press implies a clearance. The rules that guard the agreement between the clearance and the track ([SI-10], [SI-13], [SI-14], [SI-15]), [SI-21]'s three-name cap and [SI-29]'s own-plan line therefore govern the fallback path only.
- Why it is safe to trust the field. On 2026-12-02 (EDDF to LEIB, `flight.json` polled once a second) `taxi_route` and `taxi_path` were written together, in the same write: both appeared when `on_ground` went to 1, and both were replaced 3 s after Ground's taxi clearance. Before that clearance the field held SayIntentions' own plan for 92 seconds ("RWY24, E7, T, G1", then "T, G1"), so a press before the clearance gets that plan. The import pressed after the clearance read T, G1 from the transcript, the track and the field alike.
- The same day at EDDF the fallback logic spoke a disagreement over a correct clearance: the clearance parsed to N7, N8, N, while the track snapped to N8, N. That is what this path removes.
- The runway tokens feed the destination on both paths ([SITR-2]): a runway-only `taxi_route` still strikes its leading runway on the fallback path.

## SITR-4

- `BuildImportedSteps` seats a Via step only for a name `TaxiGraph.GetAllTaxiwayNames()` holds by ordinal comparison, so a token is first matched to the scenery's own spelling. `ResolveNames` tries, per token:
  1. Exact: a real name of the graph, compared through `SayIntentionsClearanceParser.NormalizeTaxiwayName`. An ordinally equal name wins; otherwise the ordinally smallest name with that normalized form. The real names are the `TaxiwayName`s of the graph's named edges (`GetNamedEdges`, read through `TaxiAssistForm.GetLoadedTaxiwayEdges`), not `GetAllTaxiwayNames()`, which also holds alias display labels such as "B (HAWKER)".
  2. Alias: `TaxiAssistForm.ResolveTaxiwayAlias` (`TaxiGraph.ResolveTaxiwayName`). It returns its input on a miss, so a hit is a result that differs from the token AND is a real name.
  3. Otherwise Unresolved.
- Only then, and only when a token is Unresolved and the track has points, `FillFromTrack` fills each run of consecutive Unresolved tokens from the snapped track. Each resolved leg is found in the track in order, by one forward cursor. A run's anchors are the resolved legs on either side, or the start or end of the track when the run opens or closes the route. The legs strictly between the anchors replace the run. The fill is refused when an anchor was not found, when nothing lies between the anchors, or when the fill is longer than `2n + 1` for n tokens (`SayIntentionsTaxiPathSnapper.IsShortEnoughToDescribe`, the bound [SI-15] uses, kept in one place). A refused run stays Unresolved and is spoken in "Could not apply …".
- A resolved name is never replaced by the track: the track only fills holes. The track snapped is the part ahead of the aircraft (`LocateOnTrack`), or the whole track when the aircraft is at its start or off it.
- At most one snap per import ([SI-25]): `ResolveTaxiRoute` snaps only when there is a hole or the aircraft is along the track ([SITR-5]), and the fill and the cut share that one snap. When every name resolves at the track's start, nothing is snapped (`geoPoints=-`).
- One known cost, accepted: the transcript parse hangs a hold-short on a taxiway name the scenery knows. Where the controller's name is one the scenery lacks (exactly where an alias or a fill steps in), the hold-short hangs on the previous resolved taxiway or on none, and none is spoken as "Could not set hold short of runway …". Guidance still stops before every runway, so this costs a step, not a stop.

## SITR-5

- Measured 2026-12-02 at LEIB: neither `taxi_route` nor `taxi_path` changed as the aircraft taxied; both were the same 20 minutes after the clearance (21:00:06 to 21:20:45). At KDTW in July the track still held 76 of 124 points behind the aircraft after "continue taxi via K, Q". So the import has to cut the legs already behind, or a late press routes the pilot backwards.
- `LocateOnTrack` finds where the aircraft stands on the track. The cut runs only when it says Along (the nearest point is not the first one, and within `SnapToleranceMetres`, 25 m):
  - `CutLegsBehind` takes the first leg of the snapped track ahead that the sequence also names. The sequence resumes at that leg. When the name occurs more than once, the occurrence whose remaining legs share the longest common subsequence with the track ahead wins, and a tie goes to the LATER one, since a late press means more is behind. When no leg of the track is in the sequence, the sequence is used whole.
  - AtStart and NoTrack: the sequence is used whole.
  - OffTrack (more than 25 m from every point): the sequence is used whole and nothing is said, as on the fallback path ([SI-17]). The captured points are about 28 m apart, so an aircraft following the track always has a point within about 14 m; being farther means another exit or a wrong turn without a new clearance.
- A doubtful cut cuts, because keeping a leg that is behind sends the pilot backwards (the KDTW failure), while dropping the leg the aircraft is on was measured harmless. Measured 2026-12-02 with tools/VirtualPilot through the real router, each clearance from a position on its first taxiway, against the same clearance without that taxiway: LEIB "T, G1" against "G1" (509 m), EDDF "N13, N, N-South" against "N, N-South" (1675 m), KJFK "A, K, K1" against "K, K1" (1684 m). Each pair gave the same segments, the same start node and the same length. Only the router's first sentence changed: "via T, G1" became "via G1. First taxi via T to reach G1.", so the pilot still hears the dropped taxiway.
- The same runs found a separate defect the cut does not cause: at LEIB, from a point midway along T (a single 249 m edge), the route starts at a parking node about 98 m away, 88 degrees left of the nose, and leaves T out, with the full clearance as well as the cut one.
- The cut is never spoken; the legs cut are logged (`cutBehind=[…]`, with `trackPosition=`).

## SITR-6

- The owner's decision of 2026-12-02: the transcript is still fetched, for the hold-shorts only. `ParseClearanceTaxiPlan` runs as before, and on the taxi-route path only its hold-shorts are used: `MapHoldShortsToTaxiways` hangs them on the taxi-route sequence, and an anchor the sequence lacks maps to -1 and is spoken as "Could not set hold short of runway …" ([SI-16]).
- A failed or empty fetch never costs the route: the route comes from `taxi_route`. Its reason (`GetLastTaxiClearanceAsync`'s `Error`) is still spoken, followed by "No hold-shorts were read.", for example "SayIntentions comms history timed out. No hold-shorts were read." The pilot needs to know that no hold-short step came from the clearance.
- The transcript's taxiway list is logged beside the route, never spoken: `clearanceTaxiways=[…]` and `clearanceAgrees=true|false|-`. The flag is the in-order walk of [SI-10] (collapsed clearance through the taxi-route sequence); it reads `-` on the fallback path and when the transcript named no taxiway. It exists so a later look at the logs can say how often the two differ.

## SITR-7

- After the lead and the gate line ([SI-8]), `AddTaxiRouteParts` speaks, in this order: one line per alias ("SayIntentions named taxiway B, which this scenery lists as HAWKER."); one line per track fill ("This scenery does not have taxiway X. Using B2, B from the ground track instead.", "taxiways" when the fill stands in for several tokens); the transcript's lookup problem with "No hold-shorts were read." ([SITR-6]); "Could not apply …" for the unresolved tokens, then for the names the window could not seat; "Could not set hold short of runway …"; "Via …"; "Hold short of runway … after …"; then the closing sentence. Warnings stay ahead of the route ([SI-22]). With no taxiway applied, the Via line is "No taxiways from the SayIntentions route matched this airport. Using shortest path."
- Both leg lists name every leg, uncapped: `NameLegs` caps only a `Geometry` route. These are the names the controller used, and the pilot checks them against the readback.
- Never spoken on this path: "Route from SayIntentions ground track.", "SayIntentions ground track differs from the clearance. Using the clearance.", the own-plan line ([SI-29]), the off-the-taxiways point count, and the transcript parse's unknown words (they stay in the log as `notAtAirport=[…]`). The route is `taxi_route` itself, not a ground-track fallback, so none of them describes it.
- The wording is the first proposal; the owner settles spoken wording by ear in the simulator.
