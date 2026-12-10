# The in-sim toolbar (MSFS 2024's own toolbar panels)

> **Read this when:** working on the in-sim toolbar (Extras, In-Sim Toolbar): the toolbar page and its script `Resources/coherent-sim-toolbar-agent.js`, the panel reader `Resources/coherent-sim-panel-agent.js`, or the panel lifecycle. Rules: [invariants/sim-toolbar.md](invariants/sim-toolbar.md).

MSFS 2024's toolbar opens the sim's own panels (Weather, Camera, Communication, Custom Toolbar and the panels add-ons install). Each is a Coherent page of its own, listed by the sim's debugger (`127.0.0.1:19999`) only while the panel is open; [tooling.md](tooling.md) covers the debugger. MSFSBA offers the four panels the sim itself ships, for every aircraft, in the shared tablet window (`Forms/FBWA380/FbwEfbForm.cs`, the window the flyPad, PMDG, MD-11 and sim tablets use): a row of four panel buttons, and under it the chosen panel, opened in the sim and read and operated from the window. MSFS 2020 has no such toolbar.

Not offered: Basic controls (`PANEL_CONTROLS`), the EFB (the In-Sim Tablet has its own window, [sim-tablet.md](sim-tablet.md)), active pause, the panels add-ons put on the toolbar, and the toolbar itself.

## Transport

Two kinds of connection, both over the Coherent debugger, one socket per page (DBG-9):

- **The toolbar page, one-shot** (`SimConnect/CoherentSimToolbar.cs`, TBAR-4): each call reads the page list, evaluates `coherent-sim-toolbar-agent.js` afresh with one method call after it and closes the socket. Calls run one at a time under one lock. No call evaluates on the page a panel link holds (`heldPageId`).
- **The open panel's page, held** (`CoherentPmdgEfbClient.ForSimPanel(pageId)`, the same client as the PMDG, MD-11 and sim tablets): it installs `coherent-sim-panel-agent.js` into that one page by its page id and polls its `scrape()`, as for any tablet. A new link is made for every opening, since the sim gives a panel a new page id each time it opens ("A panel page" under Measured).

`SimConnect/CoherentSimToolbarClient.cs` sits between the window and both: it is the window's `IMcduBridge`, runs the panel lifecycle on one loop (one step a second, or at once when woken by a command, the window's visibility or a link's push), and merges the row and the link's items into one payload.

## The pages

### The toolbar page

The toolbar is one Coherent page, titled `Toolbar` (`coui://html_UI/Global/Panel.html`, the URL every panel page shares). Its `ui-panel` element carries `m_panelInfos.panelID = "PANEL_TOOLBAR_REWORKED"`. Each button is a `[name=IconButton_ToolBar]` element; its `manipulator.getData().panelData` holds the panel's `id`, its `name` (often a translation key) and its `state` (`Invisible` when closed). The shown name is the text of the button's `[name=Title]` child. A press is the button's own `manipulator._toggleVisible()`.

`coherent-sim-toolbar-agent.js` is evaluated afresh on every call and defines `window.__MSFSBA_SIM_TOOLBAR`: `identify()`, `list(ids)` and `toggle(id)`, each returning a JSON string. It installs no listener and no timer.

The title is translated, so the toolbar page is found by ID (TBAR-3): `CoherentSimToolbar` asks each `Panel.html` page in the list `identify()` until one answers `PANEL_TOOLBAR_REWORKED`, skipping the held page, and keeps that page id until a call to it comes back empty or the list no longer holds it (`SimToolbarPageList` reads the page list). `list` returns the four panels in row order with the name the button shows and the state; `toggle` presses once and answers `{"ok":true,"before":…}`, or `{"ok":false,"why":"missing"}` when the button is gone. A panel is open when its state is anything but `Invisible`, `Unset` or empty (`SimPanelInfo.IsOpen`; only `Invisible` and `Detached` were seen, M12).

### A panel page

`FindPanelPageAsync` finds an opened panel's page from the page list alone, without evaluating anything: the `Panel.html` page, not the toolbar's, whose title equals the name the toolbar's `list` gave for the panel, the newest of two (TBAR-3). It is handed one page id it must never answer: the page the client last held for that panel, once an opening toggle was sent since or the link on it died (`StalePageOf`, TBAR-5). A closed panel's page stays listed for a while under the same title, and a panel opened again gets a new page ("A panel page" under Measured); for a panel that was open already and never lost its link nothing is ignored, as its page may be the one last held. The link then reads the page, and its reader reports the page's own panel ID; a link that reads another panel's ID is dropped (TBAR-3, `DropBrokenLinkAsync`).

## Reading

`coherent-sim-panel-agent.js` walks the panel's `ui-panel` in DOM order and maps each part (a `ui-resource-element`, named by the last segment of its `resource-path`) to items for the window, ES5 only. A part it has no handler for is read as its text lines and its clickable elements as buttons; only the panel header (Reduce, Extend, Close) is left out (TBAR-8). The recorded readings of the four panels, line by line, are `tools/sim-panel-test/expected/*.txt`; that is what the pilot hears.

- **Labels.** A control's label is the text of the `settingline*` part it sits in without its own text, else the nearest rendered text beside it, else its `name` attribute in words (M11). The sim's own narration text is empty ("The parts" under Measured: "NO ALT TEXT"), so nothing else names a control.
- **Headings.** A section title is the first `[name=Title]` holding only text in its own part (M10): Weather's "Time", "Weather", "Settings", the "Clouds" and "Wind" tool titles; Communication's tuned station. Custom Toolbar and Camera have none.
- **Switches** are check boxes (`manipulator.isToggled`).
- **A dropdown is one choice list**: its options come from the dropdown's own data (`manipulator.m_virtualFetcher.m_arrayData[i].payload`), in list order, an unavailable choice reading " (unavailable)". A choice reads as its row shows it while the row is in the DOM; once the row has left (the list is windowed, M7), as the row last showed it, which the reader keeps on the dropdown's element by the choice's index and `payload.title` together (`A.dropdownTexts`); and as the data holds it (`payload.title`, a translation key for the sim's own choices) only when its row was never seen. Its value is the current choice's option, the very same string, so the window always marks one of its options (`A.dropdownCurrent`): the choice the data marks (M4: `manipulator.m_currentItemIdx`, and `payload.selected` on one choice; both captured Weather pages carry both); where the two name different choices, the one whose text the dropdown shows (its `[name=Title]` outside the list), else the dropdown's own index; with neither, the one choice whose text the dropdown shows. Only when none of that tells is the value the shown text itself. Nothing inside the dropdown is read as separate items. Weather's two dropdowns have no text beside them and read "Dropdown".
- **A previous/next block** (`switchblocklight`: Month, Day, Year, Camera's "Camera type" and "Zoom type") is two buttons, "<label> <value>, previous" and "<label> <value>, next", keyed `step-prev:` and `step-next:` and flagged `announceChange`, so the window speaks the pressed button's new label once (MD11-26). The time block's Less and More read "Time <local time>, less" and "…, more" the same way (`step-less:`, `step-more:`).
- **A slider** is a range item; with a number box beside it, both are read, with the same label. The numbers sit on a clean decimal grid (TBAR-12): with a box, as many decimals as the box shows; without one, the decimals of the slider's own step. Weather's time slider reads "Time, minute of the day" (0 to 1439).
- **Buttons and tabs.** A text button is a button; one in a tab row (`texttab`, or a part in an element named `Tabs`) is a tab. A button or tab with the sim's `selected` flag reads " (selected)". An accordion header (Camera's view groups) reads "<title> (collapsed)" or "<title> (expanded)". A paging arrow beside a tab row reads "Tabs, previous" and "Tabs, next". Icon-only buttons are named from their `name` or icon (M11), numbered when two share a name under one heading. Weather's layer tools have no text: their bars read "<title> layer n bar" and their buttons "<title> layer n".
- **Long lists.** A virtual list holding rows the DOM lacks (Camera's views with a group open, M7) gets "Earlier rows (showing a to b of n)" before its rows and "Later rows (…)" after them; at either end the button is disabled. Only the rows in the page are read.
- Text lines: an element holding text of its own is one line with everything rendered inside it ("3:04 AM UTC+2"). The time block's two clock lines carry the keys `clock:Time` and `clock:TimeUTC`: their text changes every minute, and the window changes a keyed line in place where it would take an unkeyed one away and build it again.
- **An alert** is the reader's own sentence, not a page element: a typed number it refused (Input, below). It has the index 0, stands first, and is in one full pass only.

`scrape()` uses the tablet readers' dirty gate (a MutationObserver, a full pass every tenth poll) and answers `{ok, page, elements}`, `page` being the panel's ID.

## Input

Every press and set is one the measurements show (M1 to M7) or a sequence fixed from the page's code; nothing is ever focused, and the keyboard is handed back (`A.handBackKeyboard`) after every press and set and at the first read (TBAR-1). Every refusal returns false having sent nothing; only a refused typed number is also said.

- **A press** (`clickElement`) is one `el.click()` on a button, tab, switch, accordion header, previous/next arrow or the time's Less and More; a disabled or locked control, an input, or an item in a list row that moved is refused (TBAR-2, TBAR-11).
- **Paging** ("Earlier rows", "Later rows") is one `list.scrollToIndex(n)`, n computed from the rows in the page at the press: later, the row after the last shown; earlier, back by half the rows shown. For 500 ms after it every scrape answers "unchanged" while the rows load (M7), then a full pass follows.
- **A switch set** (`setValue` with "true" or "false") is one `click()` when the state differs.
- **A slider set**: in a slider block, `sliderblock.manipulator.setValue(v)` (M2, commits by itself 300 ms later); a bare slider (the time), `sliderelement.manipulator.setValue(v, true)`. The window's number is passed as it is, never converted (TBAR-12): Camera's sliders hold a percent of their range, as the panel itself does (M2).
- **A number box**: `input.value` plus a bubbling `change` event (M3). Typed text goes through `A.typedNumber` (TBAR-10), the rule of `NumberParsing.TryParseTyped` (CORE-17): a comma or a point is the decimal separator; text that could be a thousands group ("5,000", "1.500"), both separators, or a repeated one is refused and nothing is sent. The reader also refuses an exponent. A refused text, also one that is no number at all (letters, an empty box), is said once (`A.refuseTyped`, CORE-7): "<label>: <typed text> not entered. Type a plain number, with no thousands separator.", without "<label>: " for a box read without a label. It goes out with the next full pass as an alert item (`kind` "alert", `live` "assertive", index 0, first in the list, key `refused:<n>`), which the window speaks by itself as it does any reader's alert (PEFB-6), and the pass after it is a full one without it. The window posts a box on Enter and again when the pilot leaves it, so the box keeps the sentence it was last refused with: the same one is not said again until another text is refused or a number is accepted for that box.
- **A dropdown pick** (`A.pick`, TBAR-9): one pick sequence at a time for the whole reader. A pick waits 300 ms for a newer one (a closed choice list in the window sends one set per arrow key), the newest wins, and a replaced one is never pressed; the waiting pick is checked again against the page when it starts. It is guarded by the dropdown's data (the same number of choices, the same `payload.title` at that index as scraped), never by a row's shown text. A pick of the choice that is current already sends nothing; "current" is asked of `A.dropdownCurrent`, the function the item's value is read from, so the two always agree. The sequence: one click to open if closed; 100 ms later, if the row is not in the page, one `scrollToIndex`, then a look every 100 ms for at most 1 s; one click on the row once loaded; 400 ms later, one closing click only if the dropdown is still open. A row that never loads gets no click, and the dropdown is closed again only if this sequence opened it.

## Panel lifecycle

`CoherentSimToolbarClient`, one step at a time on its loop; commands, the window's visibility and a link's pushes only set a field and wake it (A380C-3). Its timings are `SimToolbarTimings`: a list every 1 s (`ListIntervalMs`), 20 looks for the page 250 ms apart (`OpenAttempts`, `PollMs`), 10 steps for the link's first push (`FirstPushSteps`), `CloseCheckMs` 3 s, `ExitCloseMs` 1.5 s, three unanswered lists before the toolbar counts as gone.

- **Opening the window** lists the panels and shows the row; it toggles nothing (TBAR-7). The window shows "Choose a panel." under the row.
- **Choosing a panel**: the shown one, if any, is left first. Then, before any toggle and before the search, the window is sent the row and "Opening <name>…", so the left panel's items, whose link is gone, are never shown for the search's length. The panel is toggled open only when it reads closed, and from that toggle it is the client's to close, link or no link, whatever the toggle answered: a false answer may be a delivered press whose answer was lost (TBAR-13). A press that was not delivered leaves a panel that never reads open; it is cleared at its deadline with no toggle sent. The search skips the page last held for the panel whenever an opening toggle was sent (`StalePageOf`, TBAR-5). Once the page is found it is named as held, a link is made, and the panel's items follow the row; its button reads " (current page)". A panel open in the sim but not shown reads " (open)". When the page is not found in time, or the link never pushes, keeps being refused or reads another panel, the panel is left and the pilot hears "Could not open the <name> panel.".
- **Leaving** (another choice, the window hidden, exit) and its closing toggle are TBAR-5 and TBAR-13. A panel the client must still close stays in one owner list (`_owned`) until a list that ANSWERED settles it: never a deadline alone, an exception, a cancellation or `Dispose` starting. An entry is "close when it reads open" or "closing". The closing toggle goes out only on a fresh open reading; after any closing toggle, whatever it answered, none follows for that panel before `CloseCheckMs` from its start. One that answered true is never repeated; one that answered false is repeated at most once (the real toolbar answers false both when nothing was sent and when the press was delivered but its answer was lost). A panel still open after that is spoken, "<name> panel did not close.". A panel that reads closed is never toggled to close it; a panel no longer on the toolbar's list is dropped with a warning. The log says `Closed <id>: state <state>` when one settles.
- **Opening against a pending close**: no second opening toggle within `CloseCheckMs` of the first; a panel still closing is neither toggled nor shown until it settles; a panel the pilot chooses again keeps its pending close entry until the opening has taken it.
- **Closed in the sim**: a shown panel that reads closed is dropped with "<name> panel closed." (not within `CloseCheckMs` of the client's own opening toggle, as the toolbar's state may not have turned yet).
- **The link's page gone** (`DropDeadLink`, TBAR-5): a shown link that has pushed at least once and then reads `IsBridgeConnected` false on every list for `CloseCheckMs`, while the toolbar reads its panel open, holds a page that is gone. The link is dropped, its page is remembered as one the search must not answer, and the panel, still the wanted one, goes through "Choosing a panel" again: it reads open, so no toggle is sent, the window shows "Opening <name>…", and running out of attempts ends in the usual leave and "Could not open the <name> panel.". A link not connected for a shorter time is left alone. The real link reads not connected at the latest 5 s after its last scrape that answered (`CoherentPmdgEfbClient.IsBridgeConnected`, read from its code), so up to about 9 s can pass between the page going away and the window saying "Opening <name>…".
- **The toolbar going away** (three unanswered lists) drops the shown panel with "<name> panel closed." and keeps it owned, so it is closed when the toolbar answers again; a wanted panel not yet shown is forgotten with "Could not open the <name> panel."; the window shows "Waiting for the simulator's toolbar.". Nothing opens by itself afterwards.
- **Hidden**: the shown panel is left and the choice forgotten. A hidden client reads the list only for its owner-list entries, and for each only until the first list that ANSWERS at or after the entry's deadline, at most `CloseCheckMs` past it when none answers (`OwnedPanel.ReadWhileHidden`); after that an entry waits for the next list that answers (the window shown again, or exit). So the one repeat of a closing toggle that answered false, and "<name> panel did not close.", happen with the window hidden; with nothing owned, a hidden client calls nothing.
- **Exit** (`Dispose`, from `MainForm.cs`, in a `finally` so it runs whatever the window's own `Dispose` does): marks shutdown first (no opening toggle, no notice, no payload from then on), lets a call in flight end, then closes everything owned on open readings, all within `ExitCloseMs`, and sends nothing after it returned.
- The held page id is named on every toolbar call from the moment the link exists and through the leave (TBAR-4).
- **A link's push between lists**: a step with nothing to decide but the shown link's new push (`OnlyALinkPushToMerge`: the shown panel is the wanted one, nothing is owned, no opening is waiting to read open, and the last list answered less than `ListIntervalMs` ago) builds the payload from that last list without reading the toolbar again, so the window gets the reader's items one toolbar call sooner. The step's check of the link itself (`DropBrokenLinkAsync`) still runs; a leave it starts reads the toolbar afresh before any toggle. Everything that decides a toggle reads the toolbar afresh (TBAR-13).
- **A press from an old view** (`ForwardItemCommand`): the reader numbers its items afresh on every full pass, and the window names an item by that number alone, so until the window has the reader's newest items a number can name another control (Communication's ATC choices change by themselves). A press or a set on a panel item is therefore forwarded only when the item with that index is the same one in the payload last sent to the window (`_sentToWindow`) and in the link's newest push (`_linkPush`): the same type, and the same key where both carry one, or the same text where neither does. The window knows a keyed item by its key in the same way (TBAR-6). A keyed button (previous/next, less/more, the paging buttons) holds its value in its label, so its text changes with its own press while its key stays, and a second press on it right after the first is forwarded. Missing from either, keyed in only one, or different, the command is dropped, logged at debug level and not said, and the window is sent the newest items at once. A row button's press is never dropped this way. The guard compares two snapshots the loop and the link's thread wrote; it cannot see a control that changed in the sim after the reader's last pass, and it knows a keyed button by what it does, not by the value it shows: a press on one whose value changed in the sim since the window read it is forwarded.
- Notices go to the announcer through `Notice`, marshaled to the UI thread in `ShowSimToolbarDialog`. What else is spoken is the shared window's own, as for every tablet: "Activating" and the button's name on a button or tab press ("Unavailable" on a disabled one), its once-only read-back of a button the reader flags `announceChange` (the previous/next, less/more and paging buttons), and the reader's alert for a refused typed number (Input, above). A check box, a slider and a pick say nothing more (CORE-7).

The payload's page is always "Panels" (`CoherentSimToolbarClient.PageName`), so the window never rebuilds on a panel change; the row buttons carry the key `panel:<ID>` and reserved indexes (`PanelButtonIdxBase`), and the link's items follow them, their positions in the payload shifted by the row's length and their indexes as the reader stamped them (TBAR-6).

## Opening it

Extras, In-Sim Toolbar (FS2024 Native) (`MainForm.MenuHandlers.cs`, then `ShowSimToolbarDialog` in `MainForm.Dialogs.cs`), for every aircraft, with no hotkey (TBAR-7). On MSFS 2020 it says *"The in-sim toolbar is only supported in MSFS 2024."* and opens nothing; before the sim connects the version is unknown, so the window opens and lists the panels once MSFS 2024 answers. The window's visibility drives the client (`SetActive`); F6 says "In-sim toolbar not connected. Make sure MSFS 2024 is running and a flight is loaded." until a list answers. The client lives until exit, which closes any panel it opened.

## Testing

`tools/sim-panel-test` runs the page scripts in jsdom against fixtures captured from the sim (`npm ci && npm test`, also in CI's `efb-readers` job): `toolbar.test.js` (the toolbar script), `read.test.js` (each fixture against `expected/<fixture>.txt`), `input.test.js` (presses, sets, a refused number's alert, the pick, paging, the hand-back), `fixtures.test.js` (the public-data check below). `capture.js` captures a page: `pwsh -File tools/coherent-eval.ps1 -Title Toolbar -ExprFile tools/sim-panel-test/capture.js`, keeping the last output line as `fixtures/<page>.html`. `-Title` matches a part of the title, so `Toolbar` also finds "Custom Toolbar" while that panel is open: capture by `-PageId` then. `node run.js <fixture>` prints a fixture as the reader sees it.

The lifecycle is tested in C# against a scripted toolbar and link: `CoherentSimToolbarClientTests`, `CoherentSimToolbarTests` and `SimToolbarPageListTests` in `tests/MSFSBlindAssist.Tests`. Everything else needs the sim; what has not been tried there is listed below.

A fixture is the page's `body` without scripts and styles, each element carrying as `data-` attributes what a reader needs from the live page (`capture.js` lists them). `run.js` puts them back on the jsdom elements: `manipulator`, `visualFlags`, `traits`, `m_panelInfos`, an input part's `m_options` and a virtual list's `getTotalDataSize()`. It also makes a `text-marquee` read `undefined` for `textContent` and `innerHTML`, as in the sim, so a reader that uses them fails here too. jsdom has no `innerText`.

Fixtures: `toolbar`, `custom-toolbar`, `communication`, `camera`, `camera-accordion-open` (Camera with its "Instrument" accordion open), `camera-accordion-scrolled` (the same list scrolled to its end: rows 15 to 23 of 24 in the DOM), `weather`, `weather-dropdown-open` (Weather with its AMSL/AGL dropdown open). `camera` and `camera-accordion-open` show Freelook Speed at 45.56, the state the slider measurement below left it in before it was put back; `camera-accordion-scrolled` shows 50. In jsdom a virtual list's `scrollToIndex(n)` is recorded as `'scrollToIndex:<n>'` in `window.__presses` and moves no row.

Fixtures are public. Before one is committed, each add-on panel's name, ID and icon becomes `Add-on Panel n`, `PANEL_ADDON_n` and `ICON_ADDON_n`, a saved weather preset's name `Weather Preset n`, an ATC station's name a neutral one ("SAMPLE GROUND"), each ATC frequency a made-up one (a real set of them points to the airport), and any callsign, tail number, player name or chat line a placeholder; a search for the real names and numbers then has to find none. `fixtures.test.js` checks the add-on buttons of the toolbar fixture and the add-on rows of the Custom Toolbar fixture.

## Not yet tried in the sim

These rest on reading the page's code and on jsdom only:

- the dropdown pick sequence and its timings (the 300 ms settle, 100 ms to the first look, a look every 100 ms for 1 s, the closing click 400 ms after the row's);
- a bare slider's `setValue(v, true)` (the time slider);
- a press of a previous/next block (Month, Day, Year, Camera type, Zoom type) and the time's Less and More;
- a press on a control inside a list row (Camera's views);
- paging with `scrollToIndex` from the window, and the 500 ms hold after it (M7 called `scrollToIndex` over the debugger, not from the window);
- the `blur()` in the keyboard hand-back (no field ever held focus);
- scrolling Weather's preset list;
- what Weather's layer buttons and bars do when pressed;
- the whole panel lifecycle against a real sim: open, find the page, read it through a link, close;
- how quickly the toolbar's own state turns after a toggle, in either direction, and whether a panel's page is listed before its state turns;
- whether closing on exit fits into `ExitCloseMs` (1.5 s);
- whether a dropdown's rows leave the page when its list scrolls (the preset list holds 14 choices with 11 rows in the page, M7), and so whether a choice's remembered text is ever needed;
- what a pick changes in a dropdown's `m_currentItemIdx`, in `payload.selected` and in its shown text, and in which order: the value and the pick's "already current" read the two markers first, so markers that did not follow a pick would keep the old choice as the value;
- whether a panel's page id always grows from one opening to the next, and whether a panel opened again ever gets the page id it had before (the search then never answers it, and the opening ends in "Could not open the <name> panel.");
- the dead-link recovery: what the real link reports once its page is gone, and how long the pilot waits;
- the stale-command guard: whether a press is dropped where it should be, and how often a press on a panel that changes by itself (Communication) has to be made twice;
- the spoken refusal of a typed number, from the reader's alert item to speech, and that the alert's one pass is not missed when a step takes longer than the link's poll.

## Measured

Measured on 2026-12-09 and 2026-12-10 in a live sim over the debugger: MSFS 2024 (the installed Store package `Microsoft.Limitless` reads version 1.9.24.0; the pages' user agent reads `Chrome/49.0.2623 Safari/604.1.38 CoherentGT/2.0`), English, an airliner parked with its engines off. Every press was one `el.click()` or the one call named, with nothing focused, and each was put back. The sim's own values were read through SimConnect. Add-on panels appear as further toolbar buttons with their own IDs; none was opened, and they are left out here.

Three kinds of control were NOT operated, because reading the page's code first showed that the press could not be put back by its reverse: Weather's time and date controls (M9, and with them the press of a previous/next block, M5) and a pick from Weather's AMSL/AGL dropdown (M4). What is written about them comes from the code and from reading their data.

### The toolbar page

- The sim's own buttons: `PANEL_WEATHER_REWORKED`, `PANEL_CAMERA`, `PANEL_ATC` (Communication), `PANEL_SETTINGS` (Custom Toolbar), `PANEL_CONTROLS` (Basic controls), `PANEL_EFB`, `PANEL_ACTIVE_PAUSE`.
- A button's `manipulator.getData()` returns `buttonData { id, icon, buttonVisible, buttonDisabled, order }` and `panelData { id, name, state }`. `name` is a translation key (`TT:GAME.PANEL_NAME_WEATHER`) or, for an add-on, literal text.
- M12, the state string: `Invisible` on every closed panel, also on the ones these measurements never opened; `Detached` on every open one. Nothing else was seen. The page's code also names `Unset`, `Extern` and `Collapsed`. Custom Toolbar's own page lists the toolbar itself (`PANEL_TOOLBAR_REWORKED`) as `Detached`.
- `_toggleVisible()` is the function the page registers as the button's click handler; it ends in `engine.call("TOOLBAR_BUTTON_TOGGLE", id, visible)`. It is a toggle: on a closed panel it opens it, so read the state before a closing press. Every press from outside did what it should.
- The toolbar being hidden (buttons 0 by 0 pixels) did not matter.

### A panel page

- It appears in the page list within about 2 s of the press and is gone within about 2 s of the closing press, with a new page ID on every opening.
- Its title is the panel's shown name ("Weather", "Camera", "Communication", "Custom Toolbar"), so it changes with the sim's language.
- M8: `document.querySelector('ui-panel').m_panelInfos.panelID` is the toolbar's ID for that panel, on all four.
- M8: `document.activeElement` was `body` on all four after opening (on Weather in the first evaluation, 3.3 s after the press). Each press and set below was made by a probe that returned `document.activeElement` before the call, right after it in the same evaluation, and again at the panel's next read (0.6 to 10 s after a press or set; after a scroll, eleven reads within 1.1 s). It was `body` at every one of these reads: for the switch (M1), the slider (M2), the number box (M3, where the `ui-input`'s `isInside` read false as well), the dropdown (M4), both tab presses (M6), every press of the accordion header and every scroll (M7). No panel took the keyboard, and no press left the focus in a field.
- Size: Weather 2,900 to 3,400 elements, Camera 1,400, Custom Toolbar 830, Communication 780.
- Custom Toolbar shows no header (`m_panelInfos.headerVisible` is false, the `panel_header` part is hidden); the other three show one.

### The parts

The sim's UI framework: `ui-resource-element` elements, each with a `resource-path` ending in `/<part>.uxml`, and on the element a `manipulator`, a `visualFlags` and a `traits` object.

- Shared: `settingline` (a label with a control), `toggleelement` (switch), `sliderblock` (a `sliderelement` and a `textbox` holding a `ui-input` with an `input`), `switchblocklight` with two `switchelement` named `Switch_Left` and `Switch_Right` (a value with previous and next), `dropdown` with `dropdownlistitem` rows, `textbutton_small` (also the tabs of Camera and Weather), `texttab` (Communication's tabs), `iconbutton_squared`, `iconbutton_rounded`, `separator`, `panel_header` (Reduce, Extend, Close).
- Panel-specific: Weather has `flight_conditions_time` (the time block), `flight_conditions_weather`, `weather_tool*` (cloud and wind layers), `weather_settings`, `weather_winds`, `weather_clouds`, `settingline_weather`; Camera has `accordion_empty` and `settingline_panelcamera` (a view row); Communication has `communications_*`, `chat_container`, `textbutton_small_value` (the numbered ATC choices, text like "3 - Request Taxi to Gates").
- A `settingline` carries `manipulator.m_id`, its label's translation key (for an add-on's row the literal name), and `manipulator.currentType`: `toggle`, `switch` or `slider` on the lines seen. Its label is the `text-marquee[name=Text]` that belongs to the line itself; a previous/next block inside it has a `text-marquee[name=Text]` of its own, the value.
- State: a switch has `manipulator.isToggled` and `visualFlags { disabled, locked, Toggled }`; a text button `visualFlags { selected, disabled, locked }`; an accordion header `manipulator.isWrapped` (true when closed).
- The sim's own narration text is empty: `manipulator._getAltText()` returned null or undefined on every switch and text button tried, and every icon button holds a hidden `[name=AltText]` reading "NO ALT TEXT". Names have to come from the text beside a control.
- The pages run modern JavaScript (`let`, arrow functions, classes), although the user agent says Chrome 49.

### M1: a switch

Weather's "Show 3D thermal": `[name=Settingline_3DThermal] [resource-path$="/toggleelement.uxml"]`, one `el.click()`.

- Before: `manipulator.isToggled` false, `visualFlags.Toggled` false. Right after: both true, and still true 2 s later. A second `click()`: both false, still false 2 s later.
- So `el.click()` from outside flips a switch, and the new state reads at once at `manipulator.isToggled` and `visualFlags.Toggled`. A disabled switch reads `visualFlags.disabled` true.
- The path: every pressable part has a `clickable` trait listening to the DOM `click` event, and the sim's own keyboard and gamepad "enter" calls `elt.click()`. The switch's `_onClick` runs `setCurrent(!isToggled, true)`, which calls the panel's callback. A `settingline` of type toggle passes a click on the line to its switch.
- `el.click()` from outside also worked on an accordion header (M7), tab buttons (M6) and a dropdown (M4).

### M2: a slider

Camera's "Freelook Speed" (the line with `m_id` `TT:MENU.COCKPIT_CAMERA_FREELOOK_SPEED`, range 10 to 100, step 1): `sliderblock.manipulator.setValue(51)` on the line's `sliderblock` part.

- Before: `input.value` "50", COCKPIT_CAMERA_SPEED 50. Right after: input, text box and slider 51, the commit timer pending. 3 s later: COCKPIT_CAMERA_SPEED 45.5556, and the panel showed that: input "45.56", text box "46".
- So the setter works with nothing focused and commits by itself: it sets the text and the slider, and 300 ms later calls the slider's `setValue(value, true)`, which fires the block's "Updated" callback.
- The percent trap, on Camera only: every slider line of Camera gets the same "Updated" listener (built in `Panel_CameraManipulator.onRangeValueChanged`), which sends the sim both the value and the slider's percent of its range (`TriggerSimVarChanged` with `SimVar`, `SimVarUnit`, `Percent`, `Value`). On this line the sim stored the percent, (51 - 10) / (100 - 10) x 100 = 45.5556, and the panel then showed the stored number. So to store S on this Camera line, set min + S x (max - min) / 100: `setValue(55)` stored 50 (measured, the put-back). On Camera's 0 to 100 line the percent and the value are equal (M3). These two lines are the only sliders that were set.
- This is no rule for sliders in general. What a slider stores is decided by its own panel's "Updated" listener, and that differs by panel and by line: Weather's time slider (0 to 1439) sends its value, and no percent (M9). Read the listener before setting a slider that has not been measured, and never build Camera's percent conversion into a setter that other panels share.
- Where the range reads: `sliderblock.manipulator.m_sliderData` (`rangeMin`, `rangeMax`, `nValueStep`, `clampMin`, `clampMax`, `value`: the last value the sim sent); the `sliderelement`'s `manipulator.calculator` (`MinValue`, `MaxValue`, `Step`, `ClampMinValue`, `ClampMaxValue`) and `manipulator.m_nValue`; the `ui-input`'s `m_options` (`type: "number"`, `min`, `max`, `step`).

### M3: a number box

Camera's "Zoom level" (`m_id` `TT:GAME.PANEL_CAMERA_ZOOM_LEVEL`, range 0 to 100, step 1), its `input` element: `input.value = "51"; input.dispatchEvent(new Event("change", { bubbles: true }))`.

- Before: COCKPIT_CAMERA_ZOOM 50. Right after: input, text box and slider 51. 3 s later: COCKPIT_CAMERA_ZOOM 51 and `m_sliderData.value` 51. The same call with "50": COCKPIT_CAMERA_ZOOM 50. For both calls `document.activeElement` read `body` and the `ui-input`'s `isInside` false before the call, right after it and at the panel's read 2.7 s later.
- So `input.value` plus a `change` event sets and commits a number box with nothing focused. The `ui-input` turns `change` into its "Change" callback; the slider block answers with the slider's `setValue(+text, true)`, the same commit as M2.
- Read from the code, not run: an `input` event starts the 500 ms timer `m_options.inputTimeoutDuration` and then does the same; setting `textbox.manipulator.value` only writes the text and commits nothing.

### M4: a dropdown

Weather's AMSL/AGL dropdown: the `dropdown` part with the attribute `title="TT:WEATHER.AMGL"` inside `[name=Weather_Settings]`. That attribute is the dropdown's default title, not the current choice: the shown choice is the text of its `[name=Title]` child.

- Closed, its choices read at `manipulator.m_virtualFetcher.m_arrayData[i].payload` (`title`, a translation key or text; `selected`; `disabled`), with `m_virtualFetcher.totalCount` and `manipulator.m_currentItemIdx`. The DOM also holds the rows, hidden, as `dropdownlistitem` parts in a `virtual-list-v2` under `[name=List]` (shown text "AMSL" and "AGL", `visualFlags.selected`); a long list is windowed there (M7), so the choices come from the data.
- One `dropdown.click()` opened the list (`[name=List]` and its rows visible, selection unchanged, focus still `body`); a second one closed it.
- A pick is a `click()` on a `dropdownlistitem` row. It was NOT done: the pick handler (`WeatherSettingsManipulator.updateDropdownData`) writes the choice into the whole weather preset, sends that preset to the sim as a temporary one (`updateTempWeatherPreset`) and marks the panel as changed; a pick back would send a second one, not undo the first. What a pick sends is the panel's own code, so read it per dropdown.

### M5: a previous/next block

`switchblocklight`, read on Weather's Month, Day and Year and Camera's "Camera type" and "Zoom type"; never pressed.

- Its list of choices is `manipulator.datas` (translation keys or text: twelve `TT:TIME.*` keys, "1" to "31", "1990" to "2089"), the current one `manipulator.currentDataIndex`, and `manipulator.bLoop` says whether it wraps. The shown value is the block's own `text-marquee`.
- Its two `switchelement` children are clickable (`onSwitchLeftClick`, `onSwitchRightClick`). The code also has a direct setter, `setCurrent(index)`, which the panel uses with the sim's data; it was not called.

### M6: a tab inside a panel

Camera's tab row: `textbutton_small` parts named `TextTab_ButtonSmall_Cockpit`, `_External`, `_Showcase`, `_Addon`.

- Before: `Panel_Camera`'s `manipulator.currentTab` "Cockpit", the Cockpit button's `visualFlags.selected` true, nine visible `settingline` parts inside `[name=Panel_Camera]` (read by `m_id`), four accordions in the list.
- `[name=TextTab_ButtonSmall_External].click()`: read right after the call, in the same evaluation, `currentTab` was still "Cockpit" and the External button's `visualFlags.selected` still false. From the code: the panel's own `setTab` is a wrapper that passes the call on through `requestAnimationFrame`, and the tab change behind it (`setTabInternal`) is asynchronous. At the panel's next read, 3.7 s after the click, `currentTab` was "External", the button's `visualFlags.selected` true, the visible `settingline` parts were six (the two Freelook lines now with `CHASE_CAMERA` IDs) and the list held three accordions. CAMERA_STATE, read through SimConnect about 4 s after the click, was 3.
- `[name=TextTab_ButtonSmall_Cockpit].click()`: again no change right after. 3.7 s later `currentTab` was "Cockpit", with the same nine `m_id`s as before the first click and four accordions; CAMERA_STATE, read about 4 s after the click, was 2.
- So a tab answers `click()`, and Camera's tabs move the sim's camera: a tab press is not a harmless way to look around.
- Weather's tabs are `TextButton_Small_Live` and `TextButton_Small_Custom` (`visualFlags.selected`); the code of `Panel_Weather.onSelectTab` switches live weather on or off, so they were never pressed. Communication's tabs are `texttab` parts (`TextTab_ATC`, `TextTab`, `TextTab_Intercom`, `TextTab_Group`), not pressed.

### M7: virtual lists

`virtual-list-v2.getTotalDataSize()` is the number of rows the list holds; its DOM rows are the `[data-virtual-list-index]` elements inside it.

- Camera, all accordions closed: 4 held, 4 in the DOM. One `click()` on the "Instrument" accordion header (`accordion_empty`, its title in `ui-element[name=Title]`): 24 held, 12 in the DOM (indexes 0 to 11). The list renders only the rows in view plus an overscan of 2: twelve further rows, two of them the headers of the accordions below, were not in the DOM at all. A second `click()` closed it: 4 and 4.
- So a list can hold rows the DOM lacks, and reading the DOM alone misses them. The missing rows are in the panel's own data: `Panel_Camera`'s `manipulator.m_visibleQuickCamsData[i]` holds every row in list order (`type` "Accordion" or "SettingLine_PanelCamera", `data.title` or `data.value.descriptionType`, `data.isWrapped`), `m_quickcamsData` all 38 with the closed accordions' rows. The list's own source is `list.modules.fetcher`: `getTotalCount()` and `fetchRange(first, count)`, which returns `{ index, payload }` per row (read from the code, not called).
- Opening an accordion sends nothing to the sim (the handler only rebuilds the visible rows).
- Weather: the AMSL/AGL list holds 2 and has 2 in the DOM; the preset list holds 14 and has 11. Communication's list held 0 rows (no message yet). Custom Toolbar has no virtual list: one `settingline` row with a switch per toolbar button other than its own.

Scrolling a list brings its other rows into the DOM. Measured in Camera with "Instrument" open (24 rows, viewport 438 px, rows 60 px high at a pitch of 66): `list.scrollToIndex(12)`, then `(23)`, then `(0)` on the `virtual-list-v2` element, each once. Each was read in the same evaluation right after the call, on the next four animation frames (about 65 ms apart on this page) and up to 1065 ms after it.

- The call: `scrollToIndex(n)` hands `{ index: n }` to the list's scroll manager, which computes the offset n x pitch, clamps it to the scroll's maximum (total height minus viewport: 1578 - 438 = 1140) and writes it to `scrollTop` of the `div.scroll__container` in the list's `real-scroll` parent (`[name=Accordions]`). Smooth scrolling is off on this list, so the offset is set inside the call: 792 for 12, 1140 for 23 (1518 clamped), 0 for 0, each read at once from `scrollTop`, the list's state and the scroll bar. The call returns `undefined`.
- What it sends out of the page (read from the code, `Scroll.updateScroll` and `UpdateListenerValues`): the events `SET_IS_SCROLLABLE`, `SET_AT_MIN_SCROLL` and `SET_AT_MAX_SCROLL`, with the scroll element's ID, on the sim's view listener `JS_LISTENER_VIRTUAL_SCROLL`, as on any scroll of that list and once when the panel opens. Scrolling back to 0 sends the opening values again. Nothing else; no setting and nothing about the flight.
- It focuses nothing: `document.activeElement` was `body` at every read.
- The window: on the `ui-scroll` event the list renders from two rows (the overscan) above the first row in view, ten rows in all at this size. A row already in the DOM stays while it is within two rows of that window (`cleanupInvisibleSlots`), except at the end of the list, where nothing is kept. About 200 ms after the call a second, throttled pass runs with the scroll's speed and widens the window in the scroll's direction, by more the farther the scroll went (two rows after the jump of 792 px, one after 348 px); a later pass, seen at the 665 ms read, takes that back.
- The rows in the DOM, each settled: 0 to 11 after the accordion opened; 8 to 21 after `scrollToIndex(12)` (the window 10 to 19, rows 8 and 9 kept, 20 and 21 from the speed pass); 15 to 23 after `scrollToIndex(23)`, rows 22 and 23 being the "Quickview" and "Smartcam targets" headers; 0 to 9 after `scrollToIndex(0)`, with offset, scroll bar and maximum as at opening. No single position puts rows 12 to 23 in the DOM together.
- Timing: nothing changes in the DOM inside the call. On the first frame (9 to 14 ms) the rows that left the window carry the class `hide`, and each new row has a new, empty `virtual-list-wrapper` with the class `loading`. Content then arrives two rows per frame; a wrapper loses `loading` one frame after its content is in. Every row was loaded at the 465 ms read and not yet at the 275 ms read, in all three scrolls; the hidden rows leave the DOM 300 ms after the scroll.
- A content element is complete as soon as it is in its wrapper, also while the wrapper still says `loading`: it has its `manipulator`, its `visualFlags`, `traits.clickable` and its text in every read. `list.getElement(n)` returns the row's slot (`isContentLoaded`, `wrapper`, `element`).
- Row elements: a wrapper belongs to an index, not to a row. Across a scroll, a row that stays keeps its wrapper and its content element (8 to 11, then 15 to 21); a row that left and comes back gets new ones, starting as an empty `loading` wrapper (`shouldRecycleSlot` is false); no wrapper moved to another index. Across a change of the list's data it is different, measured on the accordion's closing click with references to the twelve wrappers held: wrappers 0 to 3 stayed at their index, 0 and 1 with their content element, 2 and 3 with a new one (index 2 was "MCDU (Captain)" and became the "Quickview" header); from the code, a content element of the same kind is kept and handed the new row's data (`SetData`).
- For the reader:
  - List the rows from the panel's data, never from the DOM.
  - To bring row n into the DOM, call `list.scrollToIndex(n)`: it puts row n at the top of the view, or as far down as the list scrolls.
  - Then wait for `[data-virtual-list-index="n"]` to exist inside the list, to carry no `loading` class and to hold its `ui-resource-element`. Poll for that; it took between 275 and 465 ms here, so 500 ms is the least a fixed wait may be.
  - Find the row by that index and check its text against the data before pressing. Never mark a row element to find it again: after the list's data changes, the same element or the same index can hold another row.
  - Pressing a row was not part of this measurement. A row is a clickable part like any other (M1), which is the expected press.

### M9: time and date

Weather's time block, `[name=Flight_Conditions_Time]`. NOT pressed; the clock was never changed (it stayed within 0.7 s of the PC's UTC time).

- "Real time" is the switch `[name=Toggleelement_Live]` inside the block. With the sim on real time it read `isToggled` true and `visualFlags.disabled` true: the block disables it while `isLiveTime`, so a press cannot switch it off. Switched on, it asks the sim to reset to the system time (`ResetToSystemTime`). The block's data is `manipulator.currentTimeData` (`isLiveTime`, `utcTime`, `localTime`, `day`, `month`, `year`).
- Date: `Switchblocklight_Month`, `_Day` and `_Year` (M5); a change sends `SetDepartureDate` with "day|month|year".
- Time: `IconButton_Squared_Less` and `IconButton_Squared_More` step the slider `[name=Sliderelement_Time]` (0 to 1439, the minute of the local day) by one; the block's listener on the slider's "Updated" (`FlightConditionsTimeManipulator._onSliderDragged`) sends `SetDepartureTime` with the slider's value x 60, the minute as seconds. It uses the value and leaves out the percent the slider passes along (compare M2).
- Why none was pressed: setting a time or a date is the only way the page offers to leave real time, so the first press is expected to switch it off; nothing but the "Real time" switch, which was off limits, switches it back on; and a set time loses its seconds, so a step and its reverse do not return the same clock. This is read from the code and was not tried.
- Not measured: whether these presses work from outside, and what each changes in ZULU_TIME, ZULU_DAY_OF_MONTH, ZULU_MONTH_OF_YEAR and ZULU_YEAR.

### M10: section titles

No panel marks a title with a heading element or a class. A title is a `ui-element[name=Title]` holding plain text, and the part it sits in says what it titles:

- Weather: under `[name=Header]` of `flight_conditions_time` ("Time"), `weather_settings` ("Settings"), `weather_winds` ("Winds"), `weather_clouds` ("Clouds"), and in `panel_weather_custom` ("Weather"). The time block's "Month", "Day" and "Year" are `[name=Title]` too, each beside its previous/next block. "Real time" is `ui-element[name=Live]`, "Live Weather" `[name=LiveTitle]`.
- Camera: the accordion headers, `[name=Title]` in `accordion_empty` ("Pilot", "Instrument", ...).
- Communication: `[name=Title]` in `communications_focused`, the tuned station and frequency ("SAMPLE GROUND - 121.900 MHz" in the fixture, whose station and frequencies are made up).
- Custom Toolbar: none.
- A `dropdown` shows its current choice in a `[name=Title]` as well, so `name=Title` alone does not make a section title.

### M11: icon-only buttons

None has a usable text: name them by `name`, with the `icon` attribute (a path ending in the file named here) to tell two apart.

- Every panel header, `iconbutton_squared`: `IconButton_Squared_Reduce` (`Reduce.svg`), `IconButton_Squared_Extend` (`Extend.svg`), `IconButton_Squared_Close` (`Close.svg`), and a hidden `IconButton_Squared_Unwrap` with no icon.
- Every previous/next block, `switchelement`: `Switch_Left`, `Switch_Right`, no icon.
- Every slider, hidden, `iconbutton_rounded`: `Roundediconbutton_Less` (`Reduce.svg`), `Roundediconbutton_More` (no icon).
- Weather, `iconbutton_squared`: `IconButton_Squared_Less` (`Reduce.svg`) and `IconButton_Squared_More` (`Add.svg`) beside the time; in each `weather_tool` (`Weather_Tool_Clouds`, `Weather_Tool_Wind`) buttons named `IconButton_Squared` (`Weather/Cloud.svg`; three and one, as many as the layers shown) and one `IconButton_Squared_Add` (`Add.svg`); beside the preset list `IconButton_Squared_QuickSave` (`Save.svg`), `IconButton_Squared_Save` (`Replace.svg`), `IconButton_Squared_Settings` (`Settings.svg`) and `IconButton_Squared_Trash` (`Trash.svg`); in the hidden headers of `weather_winds` and `weather_clouds` an `IconButton_Squared_Close` (`Close_Thin.svg`). That name is the panel header's Close as well: the part it sits in and the icon tell them apart. The wind compass has two hidden `handlebutton` parts named `HandleButton`, no icon.
- The toolbar: `IconButton_ToolBar` (`iconbutton_toolbar`), one per panel, told apart by `panelData.id`.

### Traps

- `text-marquee`: its `textContent` and `innerHTML` have a setter only and read `undefined`. Read its child `span.marquee__content`, or `innerText`.
- An ancestor's `textContent` includes hidden text, such as every icon button's "NO ALT TEXT".
- Visibility by size: `entry-point`, the parent of `ui-panel`, is 1036 by 0 pixels, so "hidden unless both sides are above 0" hides the whole panel. `capture.js` calls an element hidden when both sides are 0, or when its computed style hides it.
- A row's or a dropdown's `title` and `text` attributes can be the template's placeholder ("Xxxxx", "Plcd") or a default key: the shown text is in the element's text.
- One debugger socket per page: one evaluation at a time, and let it finish.
