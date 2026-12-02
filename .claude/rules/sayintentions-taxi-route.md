---
paths:
  - "MSFSBlindAssist/Services/SayIntentions/SayIntentionsTaxiRoute*.cs"
  - "MSFSBlindAssist/Services/SayIntentions/SayIntentionsTaxiPathSnapper.cs"
  - "MSFSBlindAssist/MainForm.SayIntentions.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SayIntentionsTaxiRoute*.cs"
---
# SayIntentions taxi_route rules

Loaded when Claude reads matching code. Background: docs/sayintentions.md. Full text of each rule: docs/invariants/sayintentions-taxi-route.md.

- [SITR-1] `SayIntentionsTaxiRouteParser` gives each runway token of `taxi_route` one role: the FIRST is the runway the route starts on, never a destination or a step; only a last token that is not also the first is the destination; a middle one is dropped. Taxiway tokens are never collapsed: a repeat ("A, RWY27, A") stays two entries. Full: docs/invariants/sayintentions-taxi-route.md#sitr-1
