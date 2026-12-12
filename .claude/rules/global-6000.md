---
paths:
  - "MSFSBlindAssist/Aircraft/IniBuildsGlobal6000*.cs"
  - "MSFSBlindAssist/Aircraft/Global6000*.cs"
  - "MSFSBlindAssist/Forms/Global6000/**"
  - "MSFSBlindAssist/MainForm.Global6000.cs"
  - "tests/MSFSBlindAssist.Tests/Global6000/**"
---
# iniBuilds Global 6000 rules

Loaded when Claude reads matching code. Background: docs/global-6000.md (measurements, write path, control inventory). Full text of each rule: docs/invariants/global-6000.md.

- [G6K-1] A Global switch write is the L:var + H: pair (`SwitchRpn`), one control per unique calculator call, unless `HandleUIVariableSet` finds another kind first (an InputEvent, `KEventWrites`, `HEventWrites`); never the L:var alone: the packs, crossfeed and autobrake move in the cockpit but drive nothing without the H: event. Full: docs/invariants/global-6000.md#g6k-1
- [G6K-2] Never read the Global's power from the stock electrical simvars: they do not report it. Read INI_AC_POWER_AVAILABLE and the INI_* bus variables. Full: docs/invariants/global-6000.md#g6k-2
- [G6K-3] Never write the APU knob back to RUN from the app (`SpringPositions` and `MomentaryHold` leave KNOB_APU out): the aircraft springs START back to RUN itself, and a RUN written during the start cuts it short. Full: docs/invariants/global-6000.md#g6k-3
- [G6K-4] Set the selected altitude with `AltitudeSetRpn` (the AUTOPILOT ALTITUDE LOCK VAR simvar), never the stock altitude set event: on the Global that steps the preselector one notch instead of setting the value. Full: docs/invariants/global-6000.md#g6k-4
- [G6K-5] `GetPanelStructure` and each panel's controls follow the manual's Normal Procedures order, a guard directly before its switch; a new control goes where the flows first name it, never at the end (`Global6000PanelTests`). Full: docs/invariants/global-6000.md#g6k-5
- [G6K-6] `Global6000SwitchBurst` counts only outside panel-switch changes: never an app echo (`NoteOwnWrite`, or the announcer's Suppressed window) and never the autopilot state or a configuration announcement, which always speak. Full: docs/invariants/global-6000.md#g6k-6
