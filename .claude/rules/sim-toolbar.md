---
paths:
  - "MSFSBlindAssist/Resources/coherent-sim-toolbar-agent.js"
  - "MSFSBlindAssist/Resources/coherent-sim-panel-agent.js"
  - "tools/sim-panel-test/**"
  - "MSFSBlindAssist/SimConnect/*SimToolbar*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SimToolbar*.cs"
---
# In-sim toolbar (MSFS 2024's own toolbar panels) rules

Loaded when Claude reads matching code. Background: docs/sim-toolbar.md. Full text of each rule: docs/invariants/sim-toolbar.md.

- [TBAR-1] Never focus anything in a sim panel page: a press is one `click()`, a number box takes `input.value` plus a `change` event, and `A.handBackKeyboard` (a `blur()` of a field of the panel holding focus, at once and after 0, 150 and 400 ms) runs only after the reader's own press or set and at its first full read, never on any other scrape. Full: docs/invariants/sim-toolbar.md#tbar-1
- [TBAR-2] In a panel page a press is ONE `el.click()` (`A.press`), never a pointer sequence and never on an input; a control the sim marks disabled or locked (`visualFlags`, `A.isOff`), an element gone from the page or a list row that moved is refused (false), never sent. Full: docs/invariants/sim-toolbar.md#tbar-2
- [TBAR-3] Find and press the toolbar's pages and panels by panel ID (`m_panelInfos.panelID`, `panelData.id`) and part structure, never by a title or label the sim translates; the one use of a name is `FindPanelPageAsync`, matching a panel page's title to the shown name the toolbar page itself gives that panel. Full: docs/invariants/sim-toolbar.md#tbar-3
- [TBAR-4] The toolbar page is never held: `CoherentSimToolbar` evaluates its script one-shot, one call at a time under one lock, and is handed `heldPageId` on every call, so no call, the search for the toolbar page included, ever evaluates on the panel page a link holds (DBG-9). Full: docs/invariants/sim-toolbar.md#tbar-4
- [TBAR-5] The window shows at most one panel, and leaving it (another choice, the window hidden, exit) closes it in the sim, whoever opened it, on an open reading only (TBAR-13). A shown link not connected for `CloseCheckMs` while its panel reads open is dropped (`DropDeadLink`) and the panel opened again, never on that page (`StalePageOf`). Full: docs/invariants/sim-toolbar.md#tbar-5
- [TBAR-6] The payload's page is always the constant `CoherentSimToolbarClient.PageName`, and each row button carries the key `panel:<ID>`: a changed page makes the shared window announce it and rebuild its list, dropping focus off the button just pressed, and the key keeps a button whose " (open)" comes or goes. Full: docs/invariants/sim-toolbar.md#tbar-6
- [TBAR-7] The in-sim toolbar opens from the Extras menu (In-Sim Toolbar (FS2024 Native)) for EVERY aircraft, with no hotkey; opening the window presses nothing in the sim, only choosing a panel does. On MSFS 2020 it says the toolbar is MSFS 2024 only and opens nothing. Full: docs/invariants/sim-toolbar.md#tbar-7
- [TBAR-8] The panel reader never drops what it does not know: a part it has no handler for is read as its text lines, and its `clickable` elements as buttons; the panel header (Reduce, Extend, Close) is the only part left out. Full: docs/invariants/sim-toolbar.md#tbar-8
- [TBAR-9] A dropdown pick (`A.pick`) runs one sequence at a time for the whole reader, after a 300 ms settle in which a newer pick replaces it unsent; it is guarded by the dropdown's DATA (choice count, `payload.title` at the index), never a row's shown text, and sends at most one opening click, one `scrollToIndex`, one row click, one closing click. Full: docs/invariants/sim-toolbar.md#tbar-9
- [TBAR-10] A number box takes typed text only through `A.typedNumber`, which mirrors `NumberParsing.TryParseTyped` (CORE-17): a comma or a point is the decimal separator, and text that could be a thousands group is REFUSED, never guessed. Change the two together. Full: docs/invariants/sim-toolbar.md#tbar-10
- [TBAR-11] A virtual list's wrapper belongs to an index and its row elements are reused, so never mark a row element to find it again and never press an item whose row no longer sits at its scraped index showing its scraped text (`A.target`); paging is one `scrollToIndex`, computed from the rows in the page at the press. Full: docs/invariants/sim-toolbar.md#tbar-11
- [TBAR-12] A slider's number is set and read as the sim's own, never converted: Camera's sliders store a percent of their range in the sim itself (M2), and no shared setter may build that in. A range item's numbers sit on a clean decimal grid (`A.range`); the number box is the exact way in. Full: docs/invariants/sim-toolbar.md#tbar-12
- [TBAR-13] `CoherentSimToolbarClient` sends a closing toggle only on a fresh open reading, none within `CloseCheckMs` of the last one's start, none after a true answer, one repeat after a false one, hidden or not; an entry leaves `_owned` only on a list that answered. A toggle on a closed panel OPENS it: an opening toggle is owned whatever it answered. Full: docs/invariants/sim-toolbar.md#tbar-13
