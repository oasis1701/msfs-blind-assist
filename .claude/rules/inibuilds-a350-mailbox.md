---
paths:
  - "MSFSBlindAssist/Aircraft/A350/Display/A350Mailbox*.cs"
  - "MSFSBlindAssist/Forms/A350/A350MailboxWindow.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350Mailbox*.cs"
---
# iniBuilds A350 rules: the ATC mailbox

Loaded when Claude reads the mailbox's code, beside inibuilds-a350.md and inibuilds-a350-presentation.md (which hold its other rules and have no room left). Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350-mailbox.md.

- [A350-42] A mailbox page key clicks a page arrow only inside the display's own page count (`A350Mailbox.PageCount`, "PGE n/m"; `A350MailboxWindow.PageTurn`): the aircraft draws both arrows with every message and takes a click past the last page ("PGE 3/2"). No count drawn: nothing pressed. Never take a drawn arrow for a page. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-42
