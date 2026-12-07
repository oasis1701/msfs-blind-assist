---
paths:
  - "MSFSBlindAssist/Navigation/RunwayRouteClassifier.cs"
  - "MSFSBlindAssist/Navigation/RouteRunwayCrossings.cs"
  - "MSFSBlindAssist/Navigation/RolloutRunwayReCrossing.cs"
  - "MSFSBlindAssist/Navigation/RouteRunwayStart.cs"
  - "MSFSBlindAssist/Navigation/TaxiRouter.cs"
  - "MSFSBlindAssist/Navigation/Briefing/TaxiBriefingPlanner.cs"
  - "tests/MSFSBlindAssist.Tests/**/*RunwayRouteClassifier*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*RunwayEndCrossing*.cs"
---
# Runway end crossing rules

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/runway-end-crossings.md.

- [HLD-27] A runway passed round its END is a crossing for the hold pass only between two of its OWN hold lines (`RunwayRouteClassifier.AddHoldLineEndCrossings`: opposite sides, each within 150 m of the runway and of the side change, never on the pavement); never by a distance beyond the end, and never by widening the pavement test. Full: docs/invariants/runway-end-crossings.md#hld-27
- [HLD-28] Only the hold pass and the pilot's runway picks ask for end crossings (`holdLineEndCrossings`: `InsertRunwayHoldShorts`, `ApplyUserRunwayHold`); `TaxiRouter`, `RolloutRunwayReCrossing`, `RouteRunwayStart` and `TaxiBriefingPlanner` keep the pavement-only reading until each is measured. Full: docs/invariants/runway-end-crossings.md#hld-28
- [HLD-29] The stop of an end crossing is worded as the crossing it is: the incursion guard says "Crossing runway X." there (`PlannedLineIsACrossing`, `RouteRunwayCrossings.IsEndCrossingStop`), never "Passing the X hold line."; its far line and the left-behind test keep [HLD-14]'s pavement reading. Full: docs/invariants/runway-end-crossings.md#hld-29
