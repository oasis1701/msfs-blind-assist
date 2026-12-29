---
paths:
  - "MSFSBlindAssist/Navigation/TaxiRouter.cs"
  - "MSFSBlindAssist/Navigation/RouteAmongStands.cs"
  - "MSFSBlindAssist/Navigation/RouteTaxiwaySequence.cs"
  - "tests/MSFSBlindAssist.Tests/RouteAmongStandsTests.cs"
  - "tests/MSFSBlindAssist.Tests/TaxiRouterBridgeJoinTests.cs"
  - "tests/MSFSBlindAssist.Tests/TaxiRouterCrossingClearanceTests.cs"
  - "tests/MSFSBlindAssist.Tests/TaxiRouterParallelLaneTests.cs"
---
# Taxi router: junctions and bridges between cleared taxiways

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/taxi-bridge.md.

- [RTE-42] A bridge between cleared taxiways sharing no node joins the next where its leg first meets it (`JoinWhereTheBridgeFirstReaches`, only if `AStarSearchStrict` leads on), never goes out and back or loops at a seam (`AppendBridgeLeg`), and yields to the route as scored where it needs neither (`KeepAsScored`); a named link is said (`LinkClause`). Full: docs/invariants/taxi-bridge.md#rte-42
- [RTE-46] The junction of two cleared taxiways is scored by the rest of the CLEARANCE, along its taxiways (`DistancesByTheClearance`), from the node the route joins the first at; never by the shortest way to the destination alone, and never one that drops a cleared taxiway the plain pick kept (`FindJunctionByTheClearance`). Full: docs/invariants/taxi-bridge.md#rte-46
- [RTE-47] A last (or only) cleared taxiway that runs on past the way on's junction and meets the DESTINATION runway itself at its START ends the route at its own hold line (`OwnEntryPastTheJunction`), but only where that way on crosses that runway, and never over a runway entry the pilot picked (`EntryPicked`). Full: docs/invariants/taxi-bridge.md#rte-47
- [RTE-48] The last cleared taxiway's leg to a stand is left before it changes over another taxiway to a lane of the same name BESIDE the first (`RunsBesideTheLaneLeft`), only with the stand within 300 m of there, 50 m and a third of the way saved, and no more uncleared metres or runways: the taxiway named is driven. Never at the leg's first node. Full: docs/invariants/taxi-bridge.md#rte-48
- [RTE-51] Metres among parking stands (`RouteAmongStands`) count twice in the router's free search only (`AStarSearch`): never in a length spoken or compared, along a cleared taxiway, for a way with more runway pavement or holding lines than the shortest (`RunwayPavementMeters`), or as a refusal: a line through stands is the only way to some. Full: docs/invariants/taxi-bridge.md#rte-51
- [RTE-52] One leg bridged over a gap in a cleared taxiway's names never drives out to a node and back (`WithoutLoops`); never cut the loops inside `AStarSearchWithGapChaining`: a leg only judged, or one to the far end of the last of several, must be refused for passing a node twice (`PassesANodeTwice`), or the route ends there, short of its runway. Full: docs/invariants/taxi-bridge.md#rte-52
