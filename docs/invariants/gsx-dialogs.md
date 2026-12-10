# GSX handler dialogs — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/gsx-dialogs.md`, which Claude Code loads when it reads matching code. Background: [gsx.md](../gsx.md#handler-dialogs).

What the rules guard: an airport or aircraft profile for GSX can carry a handler script, and that script can ask the pilot something (a message box, a text entry, a choice) or show a progress bar. GSX draws these in a panel inside the simulator that no screen reader sees, and its Remote API publishes nothing about them. A question holds the script until it is answered, so the requested service sits at "requested" and the pilot hears nothing. MSFS Blind Assist reads the panel over the simulator's Coherent debugger, shows the dialog in an accessible window, and sends the pilot's answer back.

Measured on 2026-12-08 at EGLL with the iniBuilds profile, and on 2026-12-09 at WSSS with a test handler script that showed every kind of dialog, ten in a row (GSX's engine for MSFS 2024, `couatl64_MSFS2024.exe` 5.0.0.7271; its dialog page files of 2026-12-03), unless a section says otherwise. Every layout in `tools/gsx-dialog-test/fixtures` is a capture from the simulator. The app's own window has not been run against these dialogs in the simulator yet: the 2026-12-09 run read and answered them with a separate tool, through the agent's selectors and answer routes.

## GDLG-1

- GSX's dialog page is found by its URL (`CoherentGsxDialogClient.PageUrlNeedle`, `FSDT_GSX_Dialog.html`), never by title or page id, and the sim lists it only while a dialog is open. Talk to it one-shot, never hold its inspector socket, and keep a read and an answer from running at the same time.

The page's title is `GSX`, which other GSX pages can share, and its id changes with every dialog: each dialog gets a page of its own (39 at EGLL; 50 to 59 for the ten dialogs of 2026-12-09). Its URL ends in `ingamePanels/FSDT_GSX_Windows/FSDT_GSX_Dialog.html`. The page is in `http://127.0.0.1:19999/pagelist.json` only while a dialog is open: it was there with the dialog up and absent with none. That is what makes the poll cheap: one small request a second (4 to 37 ms, median 21 ms, 4.7 KB) says whether there is anything to read, and no socket is opened while there is nothing.

The simulator allows one inspector connection per page ([DBG-9]). A held socket would shut out GSX's own debugging and anyone else's probe, and the page goes away with every dialog anyway, so each read and each answer opens a socket, evaluates once and closes it (`CoherentEvalClient.EvalByUrlAsync`). Closing is a handshake the simulator has to answer; a simulator that has stopped answering would hold the call, the semaphore below and the pilot's answer for good, so the close waits one second at most and then aborts the socket (`CloseBoundedAsync`). Measured 2026-12-09 over 374 closes in two runs: 10 to 73 ms, medians 33 and 34. The close is awaited, never fired and forgotten: a connection opened to the page before the previous socket's close had completed was refused.

`CoherentViewOwnership.TryEnterOneShot` does not keep two one-shots apart: it refuses only a view another client has CLAIMED and merely counts one-shots. A poll's read and the pilot's answer could therefore open two sockets to the page at once, and the second would be rejected. `CoherentGsxDialogClient` serializes its own read and answer with a semaphore.

Two dialog pages in the list at once have not been seen: in the 2026-12-09 run the old page was gone from the list before the next one appeared ([GDLG-9]). Whether that always holds was not measured, so `CoherentEvalClient.ResolvePageIdByUrl` does not take the first match: of several pages whose URL matches it takes the one with the highest id. The simulator numbers its pages upward, so that is the newest, the next dialog's page and not the one GSX is taking down.

## GDLG-2

- `coherent-gsx-dialog-agent.js` never focuses a GSX input: focus inside the simulator hands the pilot's keyboard to the simulator. It writes `.value` only, and answers through GSX's own `_answer`, with a mousedown on the button as the fallback.

GSX's page asks the simulator for the keyboard when one of its inputs gets focus (`FOCUS_INPUT_FIELD` in its page code). The pilot is typing in MSFS Blind Assist's window at that moment; a focus call from the agent would move their keys into the simulator. The agent sets each input's `value` and never calls `focus()`. The jsdom tests count focus calls on every input and require zero.

The agent is not the only thing that can do this: GSX's page does it by itself. When a text entry appears, its own code focuses and selects the first field, and every field answers OK on Enter and Cancel on Escape (`FSDT_GSX_Dialog.js`). Measured 2026-12-09: the first field had the cursor when the dialog was read, and a key pressed in the simulator, with no click, replaced its content. Enter and Escape are read from the code and were not pressed live, since each would have used up the dialog under test. So while the SIMULATOR has the keyboard, keys go into GSX's field and Enter or Escape can answer that dialog: in the second before the app's window comes forward, when Windows refuses it the foreground, and after the pilot put the window away. That is GSX's behavior with or without the app. The agent does not add to it, and since the owner's decision of 2026-12-09 it takes it away: the first read that finds the cursor in one of the dialog's fields takes it off, once per dialog ([GDLG-12]). What remains is the time before that first read, up to about a second, and the guide tells the pilot.

The answer goes through the page element's own `_answer(answer)`, which sends `dialog.answer { n, answer, values, choice }` and reads the values from the inputs in `data-index` order. Calling `_answer("cancel")` from the debugger closed the EGLL dialog, and GSX carried on within a second. When the element has no `_answer` (a later GSX build), the agent dispatches a `mousedown` on the button, which is what GSX's own click handling listens for. Both routes were used on 2026-12-09, `_answer` for nine dialogs and the mousedown for one, and the handler script received every answer: the button (a message box returns 1 for OK, 2 for Cancel, 6 for Yes, 7 for No), three values written without focus in field order, and the chosen row of a choice.

A script that throws comes back from the debugger with `result.wasThrown = true`, not with `exceptionDetails` (measured against the simulator's "transition" page). `CoherentEvalClient.ExtractValue` reads that flag.

## GDLG-3

- The agent's `answer` checks the dialog number and, for a blocking dialog, the message text before it writes anything, and refuses more values than GSX shows text fields; a mismatch is refused (`gone`, `changed`), never applied to the dialog now showing.

Up to a second passes between the read the pilot's window was built from and the button press, and a handler script can replace one dialog with the next in that time. An answer meant for "Use the profile's pushback?" must not land on whatever follows it. GSX numbers its dialogs (`dialog.n`); the agent compares that number, and for a question also the exact message text, before it selects a choice or writes a value. All checks come first, so a refused answer changes nothing on the page. A progress bar's message changes while it runs, so its Cancel is checked by number alone.

The window then says "GSX no longer shows this dialog." and follows the next poll: it closes, or is rebuilt for the dialog that is there now.

## GDLG-4

- Nothing answers a GSX dialog but the pilot's own button press in `GsxDialogForm`: no default, no timeout, no remembered answer. A dialog whose layout is not understood is never answered; it is announced once, after `GsxDialogTracker.BadReadsBeforeUnreadable` unreadable reads in a row.

A profile may store an answer for good. In the nine handler scripts looked at, OK stores the chosen mode with `setGlobalPersistentVariable` (the eight iniBuilds airports share one key), and the question never returns. An answer given for the pilot could therefore not be taken back from inside the sim. So the app answers nothing by itself, however obvious the choice looks. (`GsxDialogWatcher.AnswerTimeoutMs` is not a timeout of that kind: it ends the WAIT for the reply to an answer the pilot pressed, after eight seconds. What is said after an answer, delivered or not: [GDLG-11].)

The agent understands a layout only when it finds the message element, at least one answer button or a gauge, GSX's own number on every choice row and input, and a whole number as the dialog's own number (`dialog.n`). The last matters because an answer is refused unless that number matches ([GDLG-3]) and `GsxDialog.Parse` reads anything else as 0: a dialog with a number of another kind would open a window whose every button says "GSX no longer shows this dialog." Anything else is reported as unreadable with its plain text. One bad read says nothing: GSX rebuilds its layout between dialogs, and a frame can be slow. After three in a row (`BadReadsBeforeUnreadable`) the pilot is told once that GSX shows a dialog the app cannot answer, with its text when the page had any, whatever the background-monitoring setting says: without that, they wait for a service that will not start.

A read that FAILED (no reply, a timeout, a script error) is not a layout seen and not understood. With no dialog on record it counts only toward a longer limit, `GsxDialogTracker.FailedReadsBeforeUnreadable` (eight bad reads in a row, of either kind): a simulator that stutters while the dialog's page appears fails a few reads and then shows a dialog that reads fine, and as first built three such reads announced a dialog the app "cannot answer" just before that dialog's window opened. A page whose reads never work is still announced, after eight seconds or more.

That announcement is made once, and a key press cuts speech off. So for as long as GSX shows the dialog, Access GSX's status line ends with "GSX is showing a dialog that MSFS Blind Assist cannot answer." (`GsxDialogWatcher.UnreadableShowing`, `GsxDialogSpeech.UnreadableStatusSuffix`), the way it says "Waiting for an answer to a GSX dialog." for a question.

## GDLG-5

- `GsxDialogForm` has no `AcceptButton`, no `CancelButton` and no mnemonics, never starts with focus on a button, Esc never answers and hides only a progress bar's window, and Alt+F4 only hides it (the owner's decision, 2026-12-08): the window takes the keyboard as it appears, so a key on its way to the simulator must never answer a dialog.

The window opens by itself, in front of whatever the pilot is doing (the owner's choice: "Open its window"). They may be pressing Enter, Escape, Space or a letter for the simulator at that instant. With a default button, that key would answer a question they have not heard, and the answer may be stored for good ([GDLG-4]). Asked whether Enter and Escape should answer, the owner said: "No, buttons only."

So: no `AcceptButton`, no `CancelButton`, `UseMnemonic = false` on every button and label, first focus on the choice list, else the first text field, else the message, never a button. Typed letters do not move the choice list's selection (list boxes search by letter). Escape does nothing on a question and hides a progress bar's window; Alt+F4 hides the window without answering, and opening Access GSX brings it back. The pilot answers by tabbing to a button and pressing it.

The rule covers the app's window. GSX's own text field inside the simulator answers on Enter and Escape while it has the cursor and the simulator has the keyboard ([GDLG-2]); the reader takes the cursor off it ([GDLG-12]).

## GDLG-6

- `OnGsxDialogChanged`: a blocking dialog opens its window and is spoken whatever "GSX background monitoring" says, since GSX waits on it; a progress bar is speech only, by that setting or while a GSX window is open, and never opens a window or takes the keyboard. A dialog closing is silent.

"GSX background monitoring" (Announcements tab) decides whether GSX's running commentary is spoken while the Access GSX window is closed. A question is not commentary: the service the pilot asked for does not start until it is answered, so a pilot who has that setting off must still get the window and hear the message. A progress bar holds nothing up. It follows the setting like GSX's other background speech, its message is spoken when it appears and when it changes, its percent is never spoken, and it never opens a window: taking the keyboard for something that needs no answer would only interrupt. Its window exists for a pilot who opens Access GSX while it runs, for instance to press its Cancel.

Nothing is said when a dialog closes. After an answer, the window going away and GSX's next menu or status line say it ([CORE-7]).

When Windows refuses to bring the window to the front, the whole dialog is spoken instead (caption, message, choices, text field names, buttons) and ends with "Open Access GSX to answer."

## GDLG-7

- A debugger that does not answer is "unknown", never "closed" (`GsxDialogTracker.Observe` with a null page), or the answer window closes and reopens over one missed poll; with a dialog open, a FAILED read neither counts toward unreadable nor clears the count; with none on record it counts only toward `FailedReadsBeforeUnreadable`.

The page list is asked once a second over HTTP. A request that times out, or a simulator busy loading, says nothing about whether GSX still shows its dialog. Treated as "no dialog", one missed poll would close the pilot's window, give the keyboard back to the simulator, and open the window again a second later with their typed text gone. `Observe(null, ...)` therefore changes nothing.

A read that fails outright (the socket refused, the agent returned an error) is the same kind of non-answer: with a dialog on record it neither counts toward the three bad reads of [GDLG-4] nor resets them. Only a layout positively seen and not understood counts. The watcher never polls fast after a bad read, so three of them span seconds. With no dialog on record a failed read counts, toward the longer limit of [GDLG-4] only.

GSX's own connection dropping is no answer either. The watcher starts LOOKING for a dialog only while GSX runs: its Remote API is connected, or GSX's engine says it has started (`GsxService.CouatlStarted` or the simulator variable behind `SimConnectManager.GsxCouatlStartedLVar`, the test [GSX-20] names). Reading and answering go through the simulator's debugger and need no Remote API, so a connection that is down for a while (after Restart GSX, or with a port conflict) does not hide a profile's question; as first built the watcher looked only while the Remote API was connected. Once it has reported one (`GsxDialogTracker.HasDialog`), only the simulator's page list says it is gone: the Remote API's socket can drop for a second and come back with the dialog still on screen. The tests `A_dropped_GSX_connection_keeps_the_dialog_the_sim_still_shows` and `A_dropped_GSX_connection_keeps_an_unreadable_dialog_on_record` pin this.

## GDLG-8

- `gsx.log`'s `ev=dialog` lines (`GsxDialogLog`) carry a text field's LABEL, never its value, whether typed or GSX's default, and speech never reads a value either; no line is written per poll or per percent tick ([GSX-8]).

A text entry can ask for anything a profile author thinks of, and the default GSX shows can be the pilot's own earlier entry. Logs get attached to bug reports, and speech is heard by whoever is in the room. The log records that a dialog opened (kind, number, caption, message, the choice rows, the button labels, the text fields' labels), which button answered it and which row was chosen, that GSX kept a dialog after taking an answer ([GDLG-11]), that the cursor was taken off GSX's text field ([GDLG-12]), that it closed, and an unreadable layout's text and markup with every input's value attribute removed. A readable dialog that turns unreadable gets its closed line before the unreadable one, so every opened line has its closed line. An answer's `result=` is `ok`, `gone`, `changed`, `failed`, or `unknown` for one that went out and got no reply ([GDLG-11]). The window is the only place a value is shown.

`ev=dialog` is its own tag ([GSX-12]); values are quoted with `GsxDiagnosticLog.Quote`. One line per event: a progress bar ticking from 40 to 41 percent writes nothing, and neither does a poll that found nothing new.

## GDLG-9

- After an answer GSX's page took, or one with no reply, `GsxDialogWatcher` leaves the page alone for `AnswerSettleMs`, starts no poll while an answer is on its way and drops a poll an answer overlapped: GSX takes it down then, and a read of that moment hangs. `CoherentGsxDialogClient.ReadTimeoutMs` bounds a hung read, never an answer.

Measured 2026-12-09 at WSSS, on one PC, by asking the page list and the page about ten times a second after each of nine answers:

- At once: the old page still answers. When another dialog follows, it can already carry that dialog's number (after the answer to dialog 3, page 52 reported number 4).
- 214 to 235 ms after the answer: a connection to the old page is refused; once the read hung instead.
- 375 to 393 ms: the page is no longer listed, or, when another dialog follows, a NEW page is listed that has no dialog yet ([GDLG-10]).
- 589 to 731 ms: the new page has its dialog. After a progress bar's Cancel everything came later: the old page answered until 356 ms, and the new one had its dialog at 1023 ms.
- In two earlier runs that day, every read started about 270 ms after an answer hung until its one-second limit, 8 of 8.

As first built, the watcher polled 250 ms after an accepted answer, which is that window. `CoherentEvalClient` allows 4 s to connect and 5 s for the reply, so such a poll could hold the loop for seconds while the window's own three-second timer ran out and said "Could not answer the GSX dialog." over an answer that had worked ([GDLG-11]). This follows from the timings and the code; the app's window was not run against these dialogs.

So, in `GsxDialogWatcher`:

- No poll starts before `AnswerSettleMs` (800 ms) has passed since the acceptance. An answer that went out and got no reply counts as accepted here ([GDLG-11]): GSX's page may have taken it and be on its way down. `NextDelayMs` returns what is left of it, and `RunAsync`, woken by the answer, starts its wait over instead of polling at once. At 800 ms the first poll finds no page (the window closes), the new page with its dialog (the window is rebuilt), or a new page still empty, which [GDLG-10] holds.
- No poll starts while an answer is on its way, and a poll that was under way when an answer went out is dropped (`_answerEpoch`): what it read is the page GSX is about to take down.
- After the settle time the polls come at `FastPollMs` until the dialog changes or `FastPollWindowMs` after the acceptance, so the window follows GSX within a quarter of a second.

`CoherentGsxDialogClient.ReadTimeoutMs` (1.5 s for the page list, the connection and the reply together) is for the PC where GSX takes its page down later than 800 ms: the read that lands in it gives up after a second and a half instead of nine. A list request and a read together stayed under 0.2 s in the run. A read that runs out is a failed read and says nothing about the dialog ([GDLG-7]). The answer keeps the watcher's `AnswerTimeoutMs` (8 s): an answer cut short has no result, and the pilot waits for the next read that works to learn what became of it ([GDLG-11]), so the wait for its reply is the long one.

The numbers come from one PC and one GSX build. They are a floor to tune against, not a contract.

## GDLG-10

- A listed page with no dialog closes the dialog on record only after `GsxDialogTracker.EmptyReadsBeforeClosed` such reads in a row: the next dialog's page is listed before it has its dialog, and closing at once hides and reopens the window. While held (`HoldingEmptyPage`) the watcher polls at `FastPollMs`; an unlisted page closes at once.

Every dialog gets a page of its own. When one follows another, the simulator lists the new page about 0.2 s before its element carries a dialog: listed at 375 to 393 ms after the answer with `dialog` null, dialog there at 589 to 731 ms (681 and 1023 ms after a progress bar). The agent reports that moment as `{"present":false}`, which parses to `GsxDialogState.NoDialog`.

As first built, `GsxDialogTracker.Observe(true, NoDialog)` returned `Closed` on the first such read. A poll landing in that gap would have hidden the answer window, handed the keyboard to the simulator, and brought the window back a moment later for the next dialog; a key pressed in between goes to the simulator, or into GSX's own text field ([GDLG-2]).

So, with a dialog on record (an unreadable one too), a listed page with no dialog only counts. The fourth such read in a row closes (`EmptyReadsBeforeClosed`), and while the count runs the watcher polls at `FastPollMs`, so a page that stays empty closes about a second after it was first seen empty. A dialog arriving in that time is `Replaced`, with no close in between. A failed read neither counts nor clears the count ([GDLG-7]). With nothing on record there is nothing to hold.

A page no longer LISTED closes at once, as before: that is the simulator saying the dialog is gone. A listed page that stays empty for good has never been seen; the count is there so the window does not stay up if it happens.

## GDLG-11

- After an answer GSX's page took, or one with no reply, only a read speaks: `GsxDialogWatcher.AnswerNotTaken`, raised once when a read that WORKED, begun `AnswerNotTakenMs` or more later, still shows that dialog, says `GsxDialogSpeech.AnswerNotActedOn`, never "Could not answer". `GsxDialogAnswerLock` frees the buttons on it, else silently.

The agent's `{"ok":true}` says GSX's page took the call: `_answer` ran, or the mousedown was dispatched. Whether GSX acted on it shows only in the page: the dialog goes away or another takes its place.

As first built, `GsxDialogForm` waited three seconds after an accepted answer and, when it still showed the same dialog, said "Could not answer the GSX dialog." That is a claim made by the clock. With the reads after an answer hanging ([GDLG-9]), the window had no news of the dialog at three seconds although GSX had taken the answer, and the pilot would have been told the opposite of what happened.

Three results of an answer are told apart (`GsxDialogAnswerResult`):

- The page refused it (`Gone`, `Changed`) or it never went out (`Failed`: no connection, no such button, a script error). That is known at once and said at once: "GSX no longer shows this dialog." or "Could not answer the GSX dialog." The buttons take a press again.
- The page took it (`Ok`).
- It went out and no reply came back (`Unknown`): the simulator hitched, the socket dropped, or the watcher's wait of `AnswerTimeoutMs` ran out. GSX's page may have run it all the same. `CoherentEvalClient.EvalByUrlAsync` tells its caller when the expression has gone out on the socket (`onSent`), and `CoherentGsxDialogClient.AnswerAsync` returns `Unknown` for an empty reply after that. As first built this was `Failed`, and "Could not answer the GSX dialog." was said over an answer GSX may have taken.

After `Ok` or `Unknown` nothing is said, and the watcher keeps the answer on record (the dialog's number and the time) and looks at it on every poll:

- The dialog changed (opened, replaced, closed, unreadable, another number): the answer worked. The record is dropped and nothing is said ([CORE-7]).
- A read that worked (`GsxDialogState.Readable`), begun `AnswerNotTakenMs` (3 s) or more after the answer, still shows that number: `AnswerNotTaken` is raised once, `gsx.log` gets `ev=dialog what=not-taken n=<N>`, and the window says "GSX has not acted on your answer yet." and takes a second press. It is said with the window put away too: the pilot pressed a button and GSX still waits.
- A read that failed or ran out is no evidence either way and raises nothing.

The sentence does not say the answer failed, because that is not known. A progress bar's Cancel is acted on only when the profile's script next looks at it, which can be well after three seconds, and a busy GSX can act on a question late; "Could not answer", as first said here, told the pilot to press again or restart GSX over an answer that was already recorded. A second press does no harm: on a dialog that is gone meanwhile the agent refuses it ([GDLG-3]).

The buttons (`GsxDialogAnswerLock`, unit-tested in `GsxDialogAnswerLockTests`) take one answer at a time. From a press until its result they are locked. After `Ok` or `Unknown` they stay locked until the watcher's verdict (`AnswerNotTaken`), which comes at most about five and a half seconds after the answer when reads work (`AnswerNotTakenMs`, then one poll and its read); as first built they unlocked at three seconds, before that verdict, and a press in the gap restarted the wait. When reads keep failing there is no verdict, so the lock opens by itself after `UnlockWithoutVerdictMs` (8 s), silently. The lock belongs to the dialog the window holds, not to the window being on screen: bringing the window back with Access GSX while an answer is on its way does not unlock the buttons, and putting it away does not swallow the answer's result. As first built `ShowFor` did both, so a second answer could go out and a failure went unspoken. Only the window holding another dialog, or none, frees the buttons and drops a result still to come.

`Stop` forgets the record with everything else.

A GSX that takes an answer and keeps its dialog for good has not been seen. The rule exists because the first-built code claimed it without looking. Not checked in the simulator: how long a profile's script takes to act on a progress bar's Cancel, and an answer whose reply is lost.

## GDLG-12

- The agent's `read` takes the cursor off GSX's text field (`takeCursorOff`) once per dialog, only in its first seconds and only in a text entry it understands (the owner's decision, 2026-12-09): with the cursor there, simulator keys go into GSX's field and Enter or Escape answer the dialog. Never blur later, nor focus anything ([GDLG-2]).

The owner's decision of 2026-12-09 ("Yes, take it off"), made on that day's measurement at WSSS, with a text entry of one field open and the simulator in front:

- When the dialog was read, GSX's first field had the cursor. GSX's own page code puts it there (`first.focus(); first.select()`).
- The owner pressed 7 in the simulator, with no click. The field's content, 15000, became 7.
- `blur()` on the field, sent through the debugger, moved the cursor to the page body. The owner pressed 7 again and the content did not change. GSX did not put the cursor back in the 61 seconds until the dialog was answered.
- From GSX's page code, not pressed live: every field answers OK on Enter and Cancel on Escape, and a field's blur handler tells the simulator to take its keys back (`UNFOCUS_INPUT_FIELD`).

Why it matters: [GDLG-5] keeps any single key from answering a dialog in the app's window. GSX's own field undid that for a text entry whenever the simulator had the keyboard (the second before the app's window comes forward, when Windows refuses it the foreground, after the pilot put the window away), and keys meant for the simulator went into the field instead of reaching it.

What the agent does: `read`, after it has read the values and only for a layout it understood, checks whether `document.activeElement` is one of the dialog's text fields. If it is, it calls `blur()` on it. It keeps a note on GSX's page element (`__msfsbaCursor`: the dialog's number, when the agent first read that dialog, and whether the cursor was taken off), since the script is evaluated afresh on every call. So this happens once per dialog, and only while the dialog is new:

- What is taken off is the cursor GSX put there itself. GSX's page code focuses the field from a timer with no delay, right after it has drawn the dialog, so that cursor is there within the first reads. The agent looks for it for three seconds from its first read of a dialog (`CURSOR_WATCH_MS`) and not after.
- A later click on the field is left alone, whether or not a cursor was taken off before. Someone typing in GSX's own panel must not have the cursor pulled away. As first built the note was made only when a blur happened, so in a dialog where the field did not have the cursor at first, the first later click was undone once.
- Within those seconds a field that keeps the cursor is tried again on the next read, and a field GSX focuses only after the first read loses the cursor on the read that finds it there.
- A layout that was not understood is left alone ([GDLG-4]), and so is anything on the page that is not one of the dialog's fields.
- A `blur()` that throws does not fail the read.

Once the cursor was taken off, EVERY read of that dialog carries `"cursorOff":true` (`GsxDialog.CursorTakenOff`), and `GsxDialogWatcher` writes `ev=dialog what=cursor-off n=<N>` to `gsx.log` once per dialog, after the dialog's opened line, from the first read that brings the flag. As first built only the read that did the blur carried it, and that read's reply can be lost (cut at `ReadTimeoutMs`, or dropped because an answer overlapped it), which left a dialog whose cursor was taken off with no line. That line is the only sign that it happened: nothing is spoken and the window does not change.

What it does not cover: the time before the first read. The watcher asks the page list once a second, so for up to about a second after a text entry appears, a key pressed in the simulator still goes into GSX's field. Closing that gap would mean polling faster all the time.

The cost: a sighted user who wants to type in GSX's own panel clicks the field first.

Not verified: the agent's `read` doing this in the simulator. The measurement used a separate command with the same check and the same `blur()`. The three-second limit is not measured either; it rests on GSX's page code, which focuses the field at once.
