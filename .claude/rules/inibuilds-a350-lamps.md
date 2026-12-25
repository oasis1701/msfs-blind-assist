---
paths:
  - "MSFSBlindAssist/Aircraft/A350/A350LampReminder.cs"
  - "MSFSBlindAssist/Aircraft/A350/A350LampSpeech.cs"
  - "MSFSBlindAssist/Aircraft/IniBuildsA350Definition.Announcements.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350LampReminderTests.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350LampSpeechTests.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350AnnouncementTests.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350UplinkCalloutTests.cs"
---
# iniBuilds A350 rules: the lights that speak

Loaded when Claude reads the code that speaks the A350's lights, beside inibuilds-a350.md and inibuilds-a350-presentation.md (which have no room left). Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350-lamps.md.

- [A350-43] The ATC message light is the owner's reminder that a message waits, never netted to one sentence: `A350LampReminder` says "on" at once and again every `RepeatMs` (15 s, his figure) while it flashes or stays lit, "off" once after 6 s dark (a flash is dark up to 3.5 s). Its turns never go to `A350LampSpeech`. Never "fix" the repeat. Full: docs/invariants/inibuilds-a350-lamps.md#a350-43

Mirrored from inibuilds-a350-panels.md (it governs the twins `FindEchoLamps` finds here; change it there and here together):

- [A350-50] A light both pilots' keys share (one rule lights both lamps: ECAM CLR, ATC MSG, AUTOLAND) is ONE status line on their panel, the captain's lamp's, labeled by its spoken name without a pilot (`IniBuildsA350Definition.SetPanelLabels`); the first officer's lamp stays a variable. The master lights, a variable each, keep a line each. Full: docs/invariants/inibuilds-a350-panels.md#a350-50
