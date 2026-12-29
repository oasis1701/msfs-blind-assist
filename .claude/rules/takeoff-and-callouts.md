---
paths:
  - "MSFSBlindAssist/Services/TakeoffAssistManager.cs"
  - "MSFSBlindAssist/Services/GroundSpeedAnnouncer.cs"
  - "MSFSBlindAssist/Services/AltitudeCalloutAnnouncer.cs"
  - "MSFSBlindAssist/Services/AltitudeReadout.cs"
  - "MSFSBlindAssist/Aircraft/TakeoffVSpeedCallouts.cs"
  - "MSFSBlindAssist/Aircraft/TakeoffCalloutKeys.cs"
  - "tests/MSFSBlindAssist.Tests/**/*Takeoff*.cs"
  - "MSFSBlindAssist/Aircraft/A380TakeoffCallouts.cs"
  - "MSFSBlindAssist/Aircraft/A320TakeoffCallouts.cs"
  - "MSFSBlindAssist/Aircraft/FenixTakeoffCallouts.cs"
  - "MSFSBlindAssist/Aircraft/MD11/Md11TakeoffCallouts.cs"
  - "tests/MSFSBlindAssist.Tests/**/*AltitudeCallout*.cs"
  - "MSFSBlindAssist/Aircraft/IFly737MAXDefinition*.cs"
  - "MSFSBlindAssist/Aircraft/TFDiMD11Definition.cs"
  - "MSFSBlindAssist/Aircraft/TFDiMD11Definition.Fcp.cs"
  - "MSFSBlindAssist/Aircraft/TFDiMD11Definition.Interaction.cs"
  - "MSFSBlindAssist/Aircraft/TFDiMD11Definition.Panels.cs"
  - "MSFSBlindAssist/Aircraft/TFDiMD11Definition.State.cs"
  - "MSFSBlindAssist/Services/TakeoffRollCallouts.cs"
  - "MSFSBlindAssist/Services/UnusualAttitudeMonitor.cs"
  - "tests/MSFSBlindAssist.Tests/**/*UnusualAttitude*.cs"
  - "MSFSBlindAssist/Forms/RunwayTeleportForm.cs"
  - "MSFSBlindAssist/MainForm.Announcers.cs"
---
# Takeoff assist and flight callouts rules

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/takeoff-and-callouts.md.

- [TKO-1] Takeoff Assist's `Toggle(off)` must unconditionally clear the runway reference, or a turnaround flight silently reuses the previous flight's runway; the teleport dialog path still sets it unconditionally so teleport always wins. Full: docs/invariants/takeoff-and-callouts.md#tko-1
- [TKO-2] Auto-activate-Takeoff-Assist-on-lineup is a one-shot latch (`_autoActivateFired`) that must NOT reset on lineup drift-out; re-engaging after a deliberate manual deactivation would surprise the pilot. Full: docs/invariants/takeoff-and-callouts.md#tko-2
- [TKO-3] `GroundSpeedAnnouncer` is mode-independent (taxi, takeoff roll, landing rollout); never move it back into a per-mode manager like `TaxiGuidanceManager`, where it stopped the moment takeoff assist or touchdown took over. Full: docs/invariants/takeoff-and-callouts.md#tko-3
- [TKO-4] `AltitudeCalloutAnnouncer` fires AT the band boundary (1,000 ft; 300 m in metric altitude (A380 MTRS, A350 METRIC ALT), where a unit change re-baselines silently) and names the boundary CROSSED; re-crossing the last-announced one is ALWAYS silent with no distance window, and the ground/teleport reset must clear that latch too. Full: docs/invariants/takeoff-and-callouts.md#tko-4
- [TKO-5] Take-off calls are ONE `AnnounceImmediate` per sample via `TakeoffVSpeedCallouts.Compose`, never one per call; every definition drops the ARM, never the speeds, on reconnect AND `OnSimContextReset`, and names keys through the one `TakeoffCalloutKeys` (more: see full). Full: docs/invariants/takeoff-and-callouts.md#tko-5
