---
paths:
  - "MSFSBlindAssist/FirstOfficer/A300/**"
  - "tests/MSFSBlindAssist.Tests/FirstOfficer/A300/**"
---
# iniBuilds A300 First Officer rules

Loaded when Claude reads matching code, beside first-officer.md. Background: docs/first-officer.md (the A300 paragraph) and docs/a300.md. Full text of each rule: docs/invariants/first-officer-a300.md.

- [FO300-1] The A300 FO writes ONLY placed panel rows through `IniA300Definition.FoApply` (`IA300FoPort`, [A300-1]); a key that is not a row is refused and logged, never written another way; a button is pressed only while `A300FoKeys.PressConfirmations` says not done, and confirmed on it. Full: docs/invariants/first-officer-a300.md#fo300-1
- [FO300-2] An A300 FO write quiets ONLY its own row: its lights (`A300FoQuiet.LampsOf`), its lever call-out and its "did not move", for 5 s (the MD-11's per-control window); every other light, and the master warning and caution, still speak. Only a system test's run quiets every light (`QuietAllLightsFor`). A later call never shortens a window. Full: docs/invariants/first-officer-a300.md#fo300-2
- [FO300-3] A300 starter lines (`A300FoLine.Starter`) tick on the engine RUNNING and latch; no step ticks them. A stopped Engine Start ends its light-up watch at once and puts back only a starter the flow switched on, over a fuel lever read off (`A300FoActionExecutor.OnFlowStoppedAsync`, `ReleaseHeldPresses`). Full: docs/invariants/first-officer-a300.md#fo300-3
