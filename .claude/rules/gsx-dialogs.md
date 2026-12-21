---
paths:
  - "MSFSBlindAssist/Services/Gsx/Dialogs/**"
  - "MSFSBlindAssist/SimConnect/CoherentGsxDialogClient.cs"
  - "MSFSBlindAssist/Forms/GsxDialogForm.cs"
  - "MSFSBlindAssist/Utils/WindowForeground.cs"
  - "MSFSBlindAssist/Resources/coherent-gsx-dialog-agent.js"
  - "tests/MSFSBlindAssist.Tests/**/*GsxDialog*.cs"
  - "tools/gsx-dialog-test/**"
---
# GSX handler dialog rules

Loaded when Claude reads matching code. Background: docs/gsx.md. Full text of each rule: docs/invariants/gsx-dialogs.md.

- [GDLG-1] GSX's dialog page is found by its URL (`CoherentGsxDialogClient.PageUrlNeedle`), never by title or page id, and the sim lists it only while a dialog is open. Talk to it one-shot, never hold its inspector socket, and keep a read and an answer from running at the same time. Full: docs/invariants/gsx-dialogs.md#gdlg-1
- [GDLG-2] `coherent-gsx-dialog-agent.js` never focuses a GSX input: focus inside the simulator hands the pilot's keyboard to the simulator. It writes `.value` only, and answers through GSX's own `_answer`, with a mousedown on the button as the fallback. Full: docs/invariants/gsx-dialogs.md#gdlg-2
- [GDLG-3] The agent's `answer` checks the dialog number and, for a blocking dialog, the message text before it writes anything, and refuses more values than GSX shows text fields; a mismatch is refused (`gone`, `changed`), never applied to the dialog now showing. Full: docs/invariants/gsx-dialogs.md#gdlg-3
- [GDLG-4] Nothing answers a GSX dialog but the pilot's own button press in `GsxDialogForm`: no default, no timeout, no remembered answer. A dialog whose layout is not understood is never answered; it is announced once, after `GsxDialogTracker.BadReadsBeforeUnreadable` unreadable reads in a row. Full: docs/invariants/gsx-dialogs.md#gdlg-4
- [GDLG-5] `GsxDialogForm` has no `AcceptButton`, no `CancelButton` and no mnemonics, never starts with focus on a button, Esc never answers and hides only a progress bar's window, and Alt+F4 only hides it (the owner's decision, 2026-12-08): the window takes the keyboard as it appears, so a key on its way to the simulator must never answer a dialog. Full: docs/invariants/gsx-dialogs.md#gdlg-5
- [GDLG-6] `OnGsxDialogChanged`: a blocking dialog opens its window and is spoken whatever "GSX background monitoring" says, since GSX waits on it; a progress bar is speech only, by that setting or while a GSX window is open, and never opens a window or takes the keyboard. A dialog closing is silent. Full: docs/invariants/gsx-dialogs.md#gdlg-6
- [GDLG-7] A debugger that does not answer is "unknown", never "closed" (`GsxDialogTracker.Observe` with a null page), or the answer window closes and reopens over one missed poll; with a dialog open, a FAILED read neither counts toward unreadable nor clears the count; with none on record it counts only toward `FailedReadsBeforeUnreadable`. Full: docs/invariants/gsx-dialogs.md#gdlg-7
- [GDLG-8] `gsx.log`'s `ev=dialog` lines (`GsxDialogLog`) carry a text field's LABEL, never its value, whether typed or GSX's default, and speech never reads a value either; no line is written per poll or per percent tick ([GSX-8]). Full: docs/invariants/gsx-dialogs.md#gdlg-8
- [GDLG-9] After an answer GSX's page took, or one with no reply, `GsxDialogWatcher` leaves the page alone for `AnswerSettleMs`, starts no poll while an answer is on its way and drops a poll an answer overlapped: GSX takes it down then, and a read of that moment hangs. `CoherentGsxDialogClient.ReadTimeoutMs` bounds a hung read, never an answer. Full: docs/invariants/gsx-dialogs.md#gdlg-9
- [GDLG-10] A listed page with no dialog closes the dialog on record only after `GsxDialogTracker.EmptyReadsBeforeClosed` such reads in a row: the next dialog's page is listed before it has its dialog, and closing at once hides and reopens the window. While held (`HoldingEmptyPage`) the watcher polls at `FastPollMs`; an unlisted page closes at once. Full: docs/invariants/gsx-dialogs.md#gdlg-10
- [GDLG-11] After an answer GSX's page took, or one with no reply, only a read speaks: `GsxDialogWatcher.AnswerNotTaken`, raised once when a read that WORKED, begun `AnswerNotTakenMs` or more later, still shows that dialog, says `GsxDialogSpeech.AnswerNotActedOn`, never "Could not answer". `GsxDialogAnswerLock` frees the buttons on it, else silently. Full: docs/invariants/gsx-dialogs.md#gdlg-11
- [GDLG-12] The agent's `read` takes the cursor off GSX's text field (`takeCursorOff`) once per dialog, only in its first seconds and only in a text entry it understands (the owner's decision, 2026-12-09): with the cursor there, simulator keys go into GSX's field and Enter or Escape answer the dialog. Never blur later, nor focus anything ([GDLG-2]). Full: docs/invariants/gsx-dialogs.md#gdlg-12
