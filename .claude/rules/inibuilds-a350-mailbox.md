---
paths:
  - "MSFSBlindAssist/Aircraft/A350/A350Rmp.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350Mailbox*.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350KccuTurn.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350MfdInput.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350MfdListSearch.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350NdInput.cs"
  - "MSFSBlindAssist/Aircraft/IniBuildsA350Definition.Hotkeys.cs"
  - "MSFSBlindAssist/Forms/A350/A350MailboxWindow.cs"
  - "MSFSBlindAssist/Forms/A350/A350MfdWindow.cs"
  - "MSFSBlindAssist/Forms/A350/A350NdWindow.cs"
  - "MSFSBlindAssist/Forms/A350/A350RmpWindow.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350Mailbox*.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350KccuTurnTests.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350MfdListSearchTests.cs"
---
# iniBuilds A350 rules: the ATC mailbox and the KCCU it shares

Loaded when Claude reads the mailbox's code, that of the ND's and the MFD's input or the RMP's keys, beside inibuilds-a350.md and inibuilds-a350-presentation.md (which hold their other rules). Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350-mailbox.md.

- [A350-42] A mailbox page key clicks a page arrow only inside the display's own page count (`A350Mailbox.PageCount`, "PGE n/m"; `A350MailboxWindow.PageTurn`): the aircraft draws both arrows with every message and takes a click past the last page ("PGE 3/2"). No count drawn: nothing pressed. Never take a drawn arrow for a page. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-42
- [A350-54] The ND, MFD and mailbox inputs share the definition's one KCCU turn (`A350KccuTurn`): each presses only while it has it, a run with waits keeps it throughout (`A350KccuUser.Hold`), else nothing is pressed and the window says whose it is (`MfdAction.HeldElsewhere`). Never give an input a turn of its own. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-54
- [A350-60] A mailbox button that acts (`A350Mailbox.Acts`: answers, SEND, CANCEL, CLOSE, unknown) stays selected, and Enter presses it, only while the very message the pilot last read stands: number, header and body (`SameMessage`, the one test of `Follow`, `ButtonNow`, `ActivateAsync`, `HasLeft`); in doubt a text line or a spoken refusal. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-60
- [A350-61] Letters typed at an open MFD list search its entries alone, taken as keys (`A350MfdWindow.TypeInList`), never left to the list box, which goes over every row. Off screen, `SearchListAsync` starts once the word is typed, as one KCCU run any key stops, and reads the list only at rest. Enter on a word not found yet presses nothing. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-61
- [A350-66] Never click an entry of an MFD list longer than its rows: the aircraft tries the click on every entry, and one scrolled away keeps its last place, so another can be picked. `A350MfdWindow.PickEntryAsync` brings the box to it with the KCCU's DOWN and UP, reads it there twice, then presses ENTER. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-66
- [A350-67] Send a typed KCCU key only once the aircraft has taken the one before (`A350MfdInput.PressAllAsync`, `KccuKeyTakenAsync`): it takes the keys of one update in its own order, ENTER before the letters, so a slow frame cut entries short. Never type at a fixed pace alone. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-67
- [A350-68] Send an RMP key only once the aircraft has taken the one before (`A350Rmp.TakenAsync`, `KeyVar`), from the RMP window, a tuning panel or the Surroundings window alike: a slow frame took the line's key before the last digit. A key not taken ends the entry, never loads it. Full: docs/invariants/inibuilds-a350-mailbox.md#a350-68
