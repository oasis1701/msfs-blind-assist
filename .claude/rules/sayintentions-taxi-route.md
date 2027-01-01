---
paths:
  - "MSFSBlindAssist/Services/SayIntentions/SayIntentionsTaxiRoute*.cs"
  - "MSFSBlindAssist/Services/SayIntentions/SayIntentionsTaxiPathSnapper.cs"
  - "MSFSBlindAssist/MainForm.SayIntentions.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SayIntentionsTaxiRoute*.cs"
  - "tests/MSFSBlindAssist.Tests/**/SayIntentionsDestinationCandidatesTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/SayIntentionsTaxiPathSnapperTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/SayIntentionsExternalRouteTests.cs"
---
# SayIntentions taxi_route rules

Loaded when Claude reads matching code. Background: docs/sayintentions.md. Full text of each rule: docs/invariants/sayintentions-taxi-route.md.

- [SITR-1] `SayIntentionsTaxiRouteParser` gives each runway token of `taxi_route` one role: the FIRST is the runway the route starts on, never a destination or a step; only a last token that is not also the first is the destination; a middle one is dropped. Taxiway tokens are never collapsed here: "A, RWY27, A" stays two ([SITR-11]). Full: docs/invariants/sayintentions-taxi-route.md#sitr-1
- [SITR-2] Off a known arrival, taxi_route's destination runway is the FIRST candidate of `BuildSayIntentionsDestinationCandidates`, and its leading runway strikes that runway from the flight-file candidates only, never from the transcript's or the route's own trailing token; the known-arrival branch stays gates only ([SI-5]). Full: docs/invariants/sayintentions-taxi-route.md#sitr-2
- [SITR-3] When `taxi_route` names a usable taxiway the import takes the taxi-route path (`ResolveTaxiRoute`): the sequence is not checked against the transcript and no agreement walk runs; [SI-10], [SI-13] to [SI-15], [SI-21]'s cap and [SI-29]'s own-plan line govern the fallback path only (owner, 2026-12-02: a press implies a clearance). Full: docs/invariants/sayintentions-taxi-route.md#sitr-3
- [SITR-4] A `taxi_route` name is seated only resolved against the taxi graph: exact, then alias, then the ground track for that stretch (`FillFromTrack`), bounded by resolved neighbors and `IsShortEnoughToDescribe`; a resolved name is never replaced by the track, and a refused fill is spoken as "Could not apply". Full: docs/invariants/sayintentions-taxi-route.md#sitr-4
- [SITR-5] `taxi_route` is never shortened as the aircraft taxis (measured for 20 minutes): `CutLegsBehind` drops the legs before the first one the track ahead names, only when `LocateOnTrack` says Along; a doubtful cut cuts, never one losing legs the track ahead names; off the track nothing is cut, and [SITR-9] still applies. Full: docs/invariants/sayintentions-taxi-route.md#sitr-5
- [SITR-6] On the taxi-route path the transcript supplies the hold-shorts only: a failed fetch never costs the route, its reason is spoken with "No hold-shorts were read.", and the transcript's taxiway list is logged (clearanceAgrees), never spoken. Full: docs/invariants/sayintentions-taxi-route.md#sitr-6
- [SITR-7] A taxi-route summary (`BuildExternalRouteAnnouncement`) names every applied leg and every unresolved token, uncapped, and speaks each alias, track fill and left-out taxiway ([SITR-9]); it never speaks the ground-track source line, the "differs" line, the own-plan line, the off-taxiway count or the transcript parse's unknown words. Full: docs/invariants/sayintentions-taxi-route.md#sitr-7
- [SITR-8] When no `taxi_route` name can be used (no resolved leg and no fill), `ChooseImportTaxiways` takes the fallback path as if the field named no taxiway, reusing the plan's snap ([SI-25]); such a `taxi_route` never ends in "shortest path" while the ground track or the transcript can supply the route. Full: docs/invariants/sayintentions-taxi-route.md#sitr-8
- [SITR-9] A taxiway `taxi_route` names between two mentions of another ("G, H1, G") is left out with the second mention only when the list shares as many names in order with the track without the pair, and fewer without that stretch of the outer taxiway (`MarkCrossedTaxiways`: a count, never an alignment). Each left-out name is spoken. Full: docs/invariants/sayintentions-taxi-route.md#sitr-9
- [SITR-10] On the taxi-route path hold-shorts are placed by `MapHoldShortsToRoute`, never `MapHoldShortsToTaxiways` on the applied sequence: anchors are matched against every taxiway the route NAMED ahead, so a hold-short after a left-out taxiway ([SITR-9]) lands on the taxiway around it; a name the route never named still maps to -1. Full: docs/invariants/sayintentions-taxi-route.md#sitr-10
- [SITR-11] A `taxi_route` taxiway named again directly after itself is ONE leg (SayIntentions names it after each runway it crosses: "N, RWY15R, N"): `MarkTaxiwaysNamedAgain` marks the later mentions `SameTaxiwayAgain`, so `TaxiRoutePlan.Taxiways` holds it once while `NamedTaxiways` keeps every mention for the hold-shorts ([SITR-10]). Full: docs/invariants/sayintentions-taxi-route.md#sitr-11
