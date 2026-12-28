---
paths:
  - "MSFSBlindAssist/Navigation/TaxiGraph.cs"
  - "MSFSBlindAssist/Navigation/RunwayEntryList.cs"
  - "tests/MSFSBlindAssist.Tests/StartOfRunwayEntryTests.cs"
---
# Start-of-runway entry rules

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/runway-start-entries.md.

- [ENT-8] Taxiways joining over 100 m (gated: 50 m) nearer the runway's start than the lineup point are offered too (`TaxiGraph.GetEntriesBehindLineup`, "start of runway"), under the piece's online name only when it has exactly one; a SayIntentions route ending with one selects it (`RunwayEntryList.IndexOfClearedStart`), never any other entry. Full: docs/invariants/runway-start-entries.md#ent-8
