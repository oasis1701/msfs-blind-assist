# GSX handler dialogs — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/gsx-dialogs.md`, which Claude Code loads when it reads matching code. Background: [gsx.md](../gsx.md#handler-dialogs).

What the rules guard: an airport or aircraft profile for GSX can carry a handler script, and that script can ask the pilot something (a message box, a text entry, a choice) or show a progress bar. GSX draws these in a panel inside the simulator that no screen reader sees, and its Remote API publishes nothing about them. A question holds the script until it is answered, so the requested service sits at "requested" and the pilot hears nothing. MSFS Blind Assist reads the panel over the simulator's Coherent debugger, shows the dialog in an accessible window, and sends the pilot's answer back.

Measured on 2026-12-08 at EGLL with the iniBuilds profile (Couatl 3.2.0.7236), unless a section says otherwise. Only the choice dialog has been seen live; the message box, the text entry and the progress bar are built from GSX's page code and are marked as such in `tools/gsx-dialog-test/fixtures`.

## GDLG-1

- GSX's dialog page is found by its URL (`CoherentGsxDialogClient.PageUrlNeedle`, `FSDT_GSX_Dialog.html`), never by title or page id, and the sim lists it only while a dialog is open. Talk to it one-shot, never hold its inspector socket, and keep a read and an answer from running at the same time.

The page's title is `GSX`, which other GSX pages can share, and its id changes from session to session (it was 39 in the capture). Its URL ends in `ingamePanels/FSDT_GSX_Windows/FSDT_GSX_Dialog.html`. The page is in `http://127.0.0.1:19999/pagelist.json` only while a dialog is open: it was there with the dialog up and absent with none. That is what makes the poll cheap: one small request a second (4 to 37 ms, median 21 ms, 4.7 KB) says whether there is anything to read, and no socket is opened while there is nothing.

The simulator allows one inspector connection per page ([DBG-9]). A held socket would shut out GSX's own debugging and anyone else's probe, and the page goes away with every dialog anyway, so each read and each answer opens a socket, evaluates once and closes it (`CoherentEvalClient.EvalByUrlAsync`). Closing is a handshake the simulator has to answer; a simulator that has stopped answering would hold the call, the semaphore below and the pilot's answer for good, so the close waits one second at most and then aborts the socket (`CloseBoundedAsync`).

`CoherentViewOwnership.TryEnterOneShot` does not keep two one-shots apart: it refuses only a view another client has CLAIMED and merely counts one-shots. A poll's read and the pilot's answer could therefore open two sockets to the page at once, and the second would be rejected. `CoherentGsxDialogClient` serializes its own read and answer with a semaphore.

## GDLG-2

- `coherent-gsx-dialog-agent.js` never focuses a GSX input: focus inside the simulator hands the pilot's keyboard to the simulator. It writes `.value` only, and answers through GSX's own `_answer`, with a mousedown on the button as the fallback.

GSX's page asks the simulator for the keyboard when one of its inputs gets focus (`FOCUS_INPUT_FIELD` in its page code). The pilot is typing in MSFS Blind Assist's window at that moment; a focus call from the agent would move their keys into the simulator. The agent sets each input's `value` and never calls `focus()`. The jsdom tests count focus calls on every input and require zero.

The agent is not the only thing that can do this: GSX's page does it by itself. When a text entry appears, its own code focuses and selects the first field, and every field answers OK on Enter and Cancel on Escape (`FSDT_GSX_Dialog.js`; read from the code, not seen live). So while the SIMULATOR has the keyboard, keys can go into GSX's field and Enter or Escape can answer that dialog: in the second before the app's window comes forward, when Windows refuses it the foreground, and after the pilot put the window away. That is GSX's behavior with or without the app. The agent does not add to it, and it does not take it away either (by blurring the field, say): a read changes nothing in GSX's page, and whether keys reach the field without a click is unmeasured. The guide warns the pilot instead.

The answer goes through the page element's own `_answer(answer)`, which sends `dialog.answer { n, answer, values, choice }` and reads the values from the inputs in `data-index` order. Calling `_answer("cancel")` from the debugger closed the EGLL dialog, and GSX carried on within a second. When the element has no `_answer` (a later GSX build), the agent dispatches a `mousedown` on the button, which is what GSX's own click handling listens for.

A script that throws comes back from the debugger with `result.wasThrown = true`, not with `exceptionDetails` (measured against the simulator's "transition" page). `CoherentEvalClient.ExtractValue` reads that flag.

## GDLG-3

- The agent's `answer` checks the dialog number and, for a blocking dialog, the message text before it writes anything, and refuses more values than GSX shows text fields; a mismatch is refused (`gone`, `changed`), never applied to the dialog now showing.

Up to a second passes between the read the pilot's window was built from and the button press, and a handler script can replace one dialog with the next in that time. An answer meant for "Use the profile's pushback?" must not land on whatever follows it. GSX numbers its dialogs (`dialog.n`); the agent compares that number, and for a question also the exact message text, before it selects a choice or writes a value. All checks come first, so a refused answer changes nothing on the page. A progress bar's message changes while it runs, so its Cancel is checked by number alone.

The window then says "GSX no longer shows this dialog." and follows the next poll: it closes, or is rebuilt for the dialog that is there now.

## GDLG-4

- Nothing answers a GSX dialog but the pilot's own button press in `GsxDialogForm`: no default, no timeout, no remembered answer. A dialog whose layout is not understood is never answered; it is announced once, after `GsxDialogTracker.BadReadsBeforeUnreadable` unreadable reads in a row.

A profile may store an answer for good. In the nine handler scripts looked at, OK stores the chosen mode with `setGlobalPersistentVariable` (the eight iniBuilds airports share one key), and the question never returns. An answer given for the pilot could therefore not be taken back from inside the sim. So the app answers nothing by itself, however obvious the choice looks. (`GsxDialogWatcher.AnswerTimeoutMs` is not a timeout of that kind: it gives up on DELIVERING an answer the pilot pressed, after eight seconds, and the window then says "Could not answer the GSX dialog.")

The agent understands a layout only when it finds the message element, at least one answer button or a gauge, and GSX's own number on every choice row and input. Anything else is reported as unreadable with its plain text. One bad read says nothing: GSX rebuilds its layout between dialogs, and a frame can be slow. After three in a row (`BadReadsBeforeUnreadable`) the pilot is told once that GSX shows a dialog the app cannot answer, with its text when the page had any, whatever the background-monitoring setting says: without that, they wait for a service that will not start.

## GDLG-5

- `GsxDialogForm` has no `AcceptButton`, no `CancelButton` and no mnemonics, never starts with focus on a button, and Esc and Alt+F4 only hide it (the owner's decision, 2026-12-08): the window takes the keyboard as it appears, so a key on its way to the simulator must never answer a dialog.

The window opens by itself, in front of whatever the pilot is doing (the owner's choice: "Open its window"). They may be pressing Enter, Escape, Space or a letter for the simulator at that instant. With a default button, that key would answer a question they have not heard, and the answer may be stored for good ([GDLG-4]). Asked whether Enter and Escape should answer, the owner said: "No, buttons only."

So: no `AcceptButton`, no `CancelButton`, `UseMnemonic = false` on every button and label, first focus on the choice list, else the first text field, else the message, never a button. Typed letters do not move the choice list's selection (list boxes search by letter). Escape does nothing on a question and hides a progress bar's window; Alt+F4 hides the window without answering, and opening Access GSX brings it back. The pilot answers by tabbing to a button and pressing it.

The rule covers the app's window, which is all the app controls. GSX's own text field inside the simulator answers on Enter and Escape while the simulator has the keyboard ([GDLG-2]).

## GDLG-6

- `OnGsxDialogChanged`: a blocking dialog opens its window and is spoken whatever "GSX background monitoring" says, since GSX waits on it; a progress bar is speech only, by that setting or while a GSX window is open, and never opens a window or takes the keyboard. A dialog closing is silent.

"GSX background monitoring" (Announcements tab) decides whether GSX's running commentary is spoken while the Access GSX window is closed. A question is not commentary: the service the pilot asked for does not start until it is answered, so a pilot who has that setting off must still get the window and hear the message. A progress bar holds nothing up. It follows the setting like GSX's other background speech, its message is spoken when it appears and when it changes, its percent is never spoken, and it never opens a window: taking the keyboard for something that needs no answer would only interrupt. Its window exists for a pilot who opens Access GSX while it runs, for instance to press its Cancel.

Nothing is said when a dialog closes. After an answer, the window going away and GSX's next menu or status line say it ([CORE-7]).

When Windows refuses to bring the window to the front, the whole dialog is spoken instead (caption, message, choices, text field names, buttons) and ends with "Open Access GSX to answer."

## GDLG-7

- A debugger that does not answer is "unknown", never "closed" (`GsxDialogTracker.Observe` with a null page), or the answer window closes and reopens over one missed poll; with a dialog open, a FAILED read neither counts toward unreadable nor clears the count.

The page list is asked once a second over HTTP. A request that times out, or a simulator busy loading, says nothing about whether GSX still shows its dialog. Treated as "no dialog", one missed poll would close the pilot's window, give the keyboard back to the simulator, and open the window again a second later with their typed text gone. `Observe(null, ...)` therefore changes nothing.

A read that fails outright (the socket refused, the agent returned an error) is the same kind of non-answer: with a dialog on record it neither counts toward the three bad reads of [GDLG-4] nor resets them. Only a layout positively seen and not understood counts. The watcher never polls fast after a bad read, so three of them span seconds.

GSX's own connection dropping is no answer either. The watcher starts LOOKING for a dialog only while the Remote API is connected, but once it has reported one (`GsxDialogTracker.HasDialog`), only the simulator's page list says it is gone: the Remote API's socket can drop for a second and come back with the dialog still on screen. The tests `A_dropped_GSX_connection_keeps_the_dialog_the_sim_still_shows` and `A_dropped_GSX_connection_keeps_an_unreadable_dialog_on_record` pin this.

## GDLG-8

- `gsx.log`'s `ev=dialog` lines (`GsxDialogLog`) carry a text field's LABEL, never its value, whether typed or GSX's default, and speech never reads a value either; no line is written per poll or per percent tick ([GSX-8]).

A text entry can ask for anything a profile author thinks of, and the default GSX shows can be the pilot's own earlier entry. Logs get attached to bug reports, and speech is heard by whoever is in the room. The log records that a dialog opened (kind, number, caption, message, the choice rows, the button labels, the text fields' labels), which button answered it and which row was chosen, that it closed, and an unreadable layout's text and markup with every input's value attribute removed. The window is the only place a value is shown.

`ev=dialog` is its own tag ([GSX-12]); values are quoted with `GsxDiagnosticLog.Quote`. One line per event: a progress bar ticking from 40 to 41 percent writes nothing, and neither does a poll that found nothing new.
