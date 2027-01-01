---
paths:
  - "MSFSBlindAssist/Aircraft/A350/Display/A350Mailbox*.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350KccuTurn.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350MfdInput.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350NdInput.cs"
  - "MSFSBlindAssist/Aircraft/IniBuildsA350Definition.Hotkeys.cs"
  - "MSFSBlindAssist/Forms/A350/A350MailboxWindow.cs"
  - "MSFSBlindAssist/Forms/A350/A350MfdWindow.cs"
  - "MSFSBlindAssist/Forms/A350/A350NdWindow.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350Mailbox*.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350KccuTurnTests.cs"
---
# iniBuilds A350 rules: the ATC mailbox and the KCCU it shares

Loaded when Claude reads the mailbox's code or that of the ND's and the MFD's input, beside inibuilds-a350.md and inibuilds-a350-presentation.md (which hold their other rules). Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350-mailbox.md.

- [A350-42] A mailbox page key clicks a page arrow only inside the display's own page count (`A350Mailbox.PageCount`, "PGE n/m"; `A350MailboxWindow.PageTurn`): the aircraft draws both arrows with every message and takes a click past the last page ("PGE 3/2"). No count drawn: nothing pressed. Never take a drawn arrow for a page. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-42
- [A350-54] The ND, MFD and mailbox inputs share the definition's one KCCU turn (`A350KccuTurn`): each presses only while it has it, a run with waits keeps it throughout (`A350KccuUser.Hold`), else nothing is pressed and the window says whose it is (`MfdAction.HeldElsewhere`). Never give an input a turn of its own. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-54
