---
paths:
  - "MSFSBlindAssist/Navigation/TaxiRouter.cs"
  - "MSFSBlindAssist/Navigation/RunwayReachGate.cs"
  - "MSFSBlindAssist/Navigation/EntryStubOnward.cs"
  - "tests/MSFSBlindAssist.Tests/**/*EntryStub*.cs"
---
# Entry-stub rules for the router, the reach gate and the way on

MIRRORS: copied word for word from taxi-steering.md, whose globs leave these files out: `RunwayReachGate.cs` holds STR-20's 100 m figure, `TaxiRouter.cs` its second reader (`DestinationRunways`), and `EntryStubOnward.cs` continues STR-19's stub to the runway. Change a rule there, in steering-routing-call-sites.md and here together; ClaudeContextBudgetTests fails if they differ.

- [STR-19] After Continue at a runway hold the lineup tone follows the entry stub (`LineupStubHeading`) onto pavement, handing over AT the edge; continue a short one along its own taxiway (`EntryStubOnward.Find`); keep only one reaching the destination runway. Full: docs/invariants/taxi-steering.md#str-19
- [STR-20] An entry stub ending on the destination centreline up to `ENTRY_STUB_BEYOND_END_M` (100 m, `RunwayReachGate.StubBeyondEndMeters`) past the recorded end still reaches the runway (`RunwaysOnEntryStub` fallback; `TaxiRouter.DestinationRunways` reads a destination node the same way); never widen either lateral bound past the runway's half-width. Full: docs/invariants/taxi-steering.md#str-20
