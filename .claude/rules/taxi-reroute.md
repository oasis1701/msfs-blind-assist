---
paths:
  - "MSFSBlindAssist/Navigation/RerouteOffer.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.Routing.cs"
  - "tests/MSFSBlindAssist.Tests/**/*RerouteOffer*.cs"
---
# Taxi reroute offer rules

- [RTE-43] "Ask before switching" on: `TryRecalculateRoute` only OFFERS (`RerouteOffer`); Continue adopts, from the live position; one offer per excursion. Full: docs/invariants/taxi-reroute.md#rte-43
