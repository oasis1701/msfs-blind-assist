---
paths:
  - "MSFSBlindAssist/Aircraft/A350/Display/A350StandbyDisplays.cs"
  - "MSFSBlindAssist/Aircraft/IniBuildsA350Definition.Standby.cs"
  - "MSFSBlindAssist/Forms/A350/A350IsisWindow.cs"
  - "MSFSBlindAssist/Forms/A350/A350SndWindow.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350Standby*.cs"
---
# iniBuilds A350 rules: the standby units' menus

Loaded with the ISIS's and the SND's code, beside inibuilds-a350.md. Background: docs/inibuilds-a350.md. Full text: docs/invariants/inibuilds-a350-standby.md.

- [A350-62] Tell a standby unit's picture from its draw (`A350StandbyDisplays.Picture`), never from the unit: MODE swaps them. Its menu is the first line, none of it read as LS or baro. A cyan frame is what a push takes; the ISIS's cyan word is only the last confirmed: say colours. Never "set now" or "being set". Full: docs/invariants/inibuilds-a350-standby.md#a350-62
- [A350-69] Never take an "ISIS" gauge's index for the unit's number: the aircraft lists the two in either order, one load to the next. `StandbyUnit` tells them apart: the one MODE switches off, its light (`StandbyLights`) at 0, is unit 2; before that the one first on the flight display is unit 1. Full: docs/invariants/inibuilds-a350-standby.md#a350-69
- [A350-63] The ISIS's one knob turns its QNH, its menu, or the navigation display after MODE: a typed ISIS QNH is refused, and left out of the altimeter entry, while `IsisKnobTaken` names one of the last two. Its click would turn a menu line or a bug. Full: docs/invariants/inibuilds-a350-standby.md#a350-63
