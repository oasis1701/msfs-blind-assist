---
paths:
  - "MSFSBlindAssist/Navigation/HoldShortAbeam.cs"
  - "MSFSBlindAssist/Navigation/HoldLineNose.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.MathUtils.cs"
  - "tests/MSFSBlindAssist.Tests/HoldShortAbeam*.cs"
  - "tests/MSFSBlindAssist.Tests/HoldLineNose*.cs"
---
# Rules for where a hold short is taken: beside its node, and by the nose

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/hold-abeam.md.

- [HLD-24] A hold-short passed BESIDE its node latches through `HoldShortAbeam.IsReached`, measured by `TryMeasureHoldAbeam`, never by `AlongTrackToSegmentEnd` on the hold segment alone (a sub-metre segment reads level from anywhere); never on the final segment, whose hold is `HandleArrival`'s; fly a VirtualPilot A/B before changing a bound. Full: docs/invariants/hold-abeam.md#hld-24
- [HLD-25] The abeam capture never takes an aircraft `HoldShortAbeam.IsRollingOnBehindTheLine`: over 10 m farther from the hold's runway than the node (`MetresBehindHoldLine`) AND the tone at full pan, the turn onto the connector missed; never one test alone (KCLE latches at full pan, VHHH 21 m behind); fly VirtualPilot missturn before changing either. Full: docs/invariants/hold-abeam.md#hld-25
- [HLD-30] A hold line stops the NOSE, not the datum: with the nosewheel's distance known the countdown, the hold and the read-outs share ONE measure, the nose's own way along the route (`HoldLineNose.ToLine`), never the datum's less a nose; only ever earlier than the datum's capture, never at a taxiway stop (set back already). Full: docs/invariants/hold-abeam.md#hld-30
