---
paths:
  - "MSFSBlindAssist/Services/GroundTrafficModel*.cs"
  - "MSFSBlindAssist/Services/GroundTrafficAircraftSizes.cs"
  - "MSFSBlindAssist/Services/GroundTrafficLogic.TypeNames.cs"
  - "tools/TrafficModelAudit/**"
  - "tests/MSFSBlindAssist.Tests/**/*GroundTrafficModel*.cs"
---
# Ground traffic: measuring aircraft models rules

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/ground-traffic-models.md.

- [TRF-22] An aircraft added to BA is audited before it ships (`tools/TrafficModelAudit`): every model of it measured (OK, or a VARIANT of its own making; never UNREADABLE or NOT USED), every NOTES line understood, its type in `GroundTrafficAircraftSizes` with a `SpokenTypes` name. Most add-ons needed a `GroundTrafficModelReader` fix first. Full: docs/invariants/ground-traffic-models.md#trf-22
