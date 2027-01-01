# Skyward Citation Sovereign+ (C680) page-reading rules — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/citation680-agents.md`, which Claude Code loads when it reads the C680's Coherent agents, its windows or `C680GtcRows`. These rules moved here from [citation680.md](citation680.md) on 2026-12-06, when the C680 rule file outgrew its budget; their IDs are unchanged. Background: [citation680.md](../citation680.md).

## C680-6

- Liveness is per `.gtc-view`: skip `hidden`, `occlude-hidden` and any `-close-…animation` class, AND every view but the topmost live popup when one is open (overlay-stack popups above main-stack ones, last in the DOM on top, except that a popup carrying `occlude-darken` lies under another of its stack: Charts Options' choice lists stand before it in the DOM, 2026-12-29). Audio & Radios slides over PFD Home without marking Home at all, so class checks alone are not enough. Rect checks are useless: the slid-away page keeps a 480-px rect at x = -480. A press reads the new page after 400 ms. (Measured 2026-09-15.) → [citation680.md](../citation680.md)

## C680-7

- Labels and text rows are built from TEXT NODES, not leaf elements — "4000<span>FT</span>" lost its number and "EGNX" "-" "EKCH" (adjacent text nodes) needs joining with no separator, while "Wind REQ<br>ALT" keeps its space. → [citation680.md](../citation680.md)

## C680-8

- A flight-plan leg is ONE row, its waypoint button labelled with the whole leg and marked " (menu)" when it has boxes. Its altitude and FPA/speed boxes are kept in `A._buttons` AFTER every listed button (bar "sub"), never listed, so listed indices stay dense. The window's context menu (Applications key / Shift+F10) asks `A.legBoxes(label)` for "Altitude: …" / "Speed and angle: …" (`legSummary(item, "alt" | "spd")`, "none" when empty) and presses one with `A.legBox(label, kind)`: by the leg's LABEL, read fresh, because the list's indices go stale between polls. The boxes' touch buttons have no text, which is why they are named from the leg.
- History (2026-12-03): the A / S keys over a `{alt=N;spd=M}` suffix were replaced by rows under each leg, which took too much room; the user then chose one row per leg with a context menu. → [citation680.md](../citation680.md)

## C680-29

- The meaning of a leg's altitude display comes from the WT G3000 v2 source (`FlightPlanLegData.isAltitudeCyan` / `altDescDisplay`): cyan = designated, `-unused` = no constraint (a number there is the VNAV prediction). Do not guess colours from other Garmins. Split from C680-8 on 2026-12-06. → [citation680.md](../citation680.md)

## C680-9

- State (measured in flight 2026-09-15): `touch-button-set-value` is a CHOICE and a `touch-button-toggle` whose text is a state word (On / Off / Normal / Auto / Standby) behaves as one — both read ", selected" when `toggle-status-bar-on`, nothing otherwise; only a real toggle reads ", on" / ", off". Never render "On, on".
- The "first button names the rest" rule applies only to a button that is a bare value or a generic word (`BARE_VALUE`: "117 KT", "1000 NM", "Settings") — MFD Home lays out its directory buttons four to a row, and "Map Settings: TAWS" was the result without that gate. `press(label)` matches the spoken label first, then the button's own text. → [citation680.md](../citation680.md)

## C680-30

- A group title is ONLY a `<label>` or a class ending in `title`, placed BEFORE the group's first button. "-label" classes are value captions (Landing Data's "Landing Weight" after its buttons, Weight and Fuel's `wf-label-value-row`) and named unrelated buttons when they were accepted. Split from C680-9 on 2026-12-06.
- Not a group title: the section heading and grid column the agent's `placeName` puts before a button (2026-12-14 audit). A "-label" heading counts there only when it captions no value and spans the button inside its own parent, so Landing Data's "Landing Weight" (a caption with a value) still names nothing. → [citation680.md](../citation680.md)

## C680-10

- Marks left on page elements (`__msfsbaGroupTitle`, `__msfsbaPair`, and `__msfsbaLayer`, the top popup's number the window resets its cursor on) are stamped from a RANDOM start per install: they outlive a re-installed agent, and counting from 1 again collides with the old marks and hides content.
- EFB `scrapeId` starts at a RANDOM value per install. Ownership marks are expando properties on page elements and survive a re-install; counting from 0 made read N of a new install match read N of the old one, and the whole Payload weight table vanished. → [citation680.md](../citation680.md)

## C680-11

- Checklists has its own reader over ONE `.cl-checklist-group`; never run the whole-page walk there (every category is pre-rendered: Abnormal ~9,800 elements, Emergency ~9,300). A read costs ~20 ms. Checklist text comes from `textContent`, severity from `cl-cas-{warning,caution,advisory}` with `-pfd` and `-clr` variants. → [citation680.md](../citation680.md)

## C680-31

- Reading order is by column: a container whose children include two tall blocks side by side is a column container (absolutely placed children count only at >= 180 x 150 px, so the Access door panels stay spatial); the key is the column's LEFT EDGE, not its DOM index. Split from C680-11 on 2026-12-06. → [citation680.md](../citation680.md)

## C680-32

- Icon-only buttons are named from `data-tip` / `title` / `aria-label` (the Home cover alerts' Remove and Dismiss buttons have nothing else). A paragraph with inline highlights is read whole, in markup order. Split from C680-11 on 2026-12-06. → [citation680.md](../citation680.md)

## C680-33

- A control's idx is stamped on its DOM element once (from a random start per install, [C680-10]) and `clickElement` / `setValue` look the element up by it in the latest read: a press made against an older read reaches the same control, or answers "none" when it has gone, never whatever now sits at that position (a removed cover's alert shifts every line below it). The old window pressed by list position and spoke the result itself (`C680EfbRows`, retired 2026-12-03 with the move to the shared tablet window). Split from C680-11 on 2026-12-06. → [citation680.md](../citation680.md)

## C680-34

- A greyed-out control is read as dimmed and refused ("disabled"), never pressed: the vendor's `_applyGroundOpsState` sets `disabled` on the service-card and Access switches (their card gets `ground-service-disabled` / `access-panel-disabled`) and on the O2/N2, hydraulic, water and lavatory buttons whenever the aircraft is airborne or above 2 kt, and pointer-events:none on the battery terminals. The old window read none of this, so a press on a greyed-out card seemed to work and did nothing. Split from C680-11 on 2026-12-06. → [citation680.md](../citation680.md)

## C680-13

- **MFD agent (synoptics and strip) rules**: the synoptic diagrams are unclassed SVG tspans, so they are read by GROUP ID (`L-GEN-OUTPUT`, `L-AVN-BUS`, `LEFT-BOOST-PUMP`, `FUEL-TRANSFER-VALVE`, `Frame 6`…) and colour (green `#00BF4A` = powered / running / open, white = off / closed; a valve's one visible line is green when open). Only the two engine generators have a GEN OFF box. The checklist pane is `.checklist-pane-item`. In the strip, HYDRAULICS values are spans with children and ELECTRICAL labels sit between their left and right values: both are read by class, not position. ELECTRICAL takes only labels that are children of `.electrical-row`: the `.electrical-apu-row` nests its own "APU", "A" and "V" labels, which read as blank rows (checklist run 2026-12-05), and is read separately ("APU 120 A, 28 V"). APU's EGT value is a bare text node of its `.apu-row`, read with the row's text nodes. FLAPS carries no number: the position is the `.flaps-needle` rotation and the selection the `.flaps-cyan-carrot` rotation (`style.transform`); each SVG scale label's angle is measured from the page, as its box centre seen from the needle's pivot (offsetParent + offset + `transform-origin`; the label's SVG x/y when it has no box), and the needle is named by the nearest label. Never a copy of the vendor's angle table. → [citation680.md](../citation680.md)

## C680-52

- **What a Display stop scrolls is found on the live touchscreen** (2026-12-11, the user's Done-when and global rule: never hard-code lists, labels or data). The MFD agent names the shown map inset by its class camel-cased (`insetPart`, `.flight-plan-text-inset` → `FlightPlanTextInset`); the GTC agent finds the view whose instance carries the subject `isControlling` + that name (WT `GtcFlightPlanPage.isControllingFlightPlanTextInset`), presses Home and then the MFD Home button whose `onPressed` handler names that view's `GtcViewKeys` key, and presses the button bar's `.up-button` / `.down-button` (not the `waypoint-arrow-button` pair; `touch-button-disabled` is the end). Measured 2026-12-11 (MSFS 2020, WT G3000 1.2.4, GTC 2): one press of the down arrow moved the inset from KSAF / Enroute / SAF / airway / CIM to airway / CIM / Destination / KRTN. The inset follows the page only while it is open (`isPageOpen && isActivePaneController && activeControlMode === 'MFD'`); on close the page sends `topRowSegmentIndex: -1` and the inset falls back to the active leg, so the window leaves the page open, as a pilot scrolling it does. Enter on a segment line presses the page's row of the same text and the Expand option in the options it opens (Collapse when expanded, never the "… All" ones); the options close themselves after the press. → [citation680.md](../citation680.md)

## C680-17

- **Walking the touchscreens in flight** (2026-09-15, owner-authorised): never press a choice button (`touch-button-set-value`, state-word toggles), a pane selector (Map / Traffic / Weather, the synoptics), a test (Engine Fire, Smoke Detect, Overspeed, HF1/HF2), or Nav Source / Bearing; revert a relabelled button by its POSITION, not its label; never press inside a popup (most are selection lists). The first attempt broke each of these rules once. Nav Source on PFD Home CYCLES the autopilot's lateral source on every press. → [citation680.md](../citation680.md)

## C680-55

- **A held knob key turns one step at a time** (2026-12-17, the user holding Ctrl+Down from 128.660 to 128.100: 80 s). The window's key handler is async, and key repeat arrives every 30 ms, so each repeat started its own turn beside the ones still reading the page. Three things followed, all in that one speech log: the same H event sent many times in one frame stopped turning the knob (the standby stood at 128.575 while "STBY 128.575" was said eleven times in 0.6 s, then the knob's name, the no-change fallback, about thirty-five times in 12 s); every run compared against the page it started on, so the read-backs lagged the knob; and the runs still queued when the key was let go turned the knob on past the target, both ways.
- **`C680GtcRows.KnobTurns`** holds the run: `Begin` starts a turn or, while one runs, keeps the key as the ONE next turn; `Next` hands that turn on only when the last one changed something; `Release` (the window's `OnKeyUp` and `OnDeactivate`) drops it, so the knob stops within the turn in flight; `End` closes the run. A turn that changed nothing (a knob at its stop, a knob that does not do this, no answer) ends the run, so nothing is said twice.
- **One line per change**: each turn says what it changed, once (`TurnOnce`, `SayTurn`).
- **The settle leaves a run's values to the window** ([C680-45]): every read-back of a knob turn within the grace counts, not only the last (`TurnReadBacksWithin`), since a value the knob paused on settles after the knob has moved on ("COM 1 Standby: 128.600" with the knob at 128.575).
- **A picked knob says its value** (the user's ask the same day): Ctrl+Left/Right say the name, the value the knob turns where the screen shows one, then the actions (`KnobWithValue`): a frequency knob its radio's standby in the read-back's words ("STBY 124.300", the agent's `knobValue`, from the radio bar's own area or the page's radio row), a volume knob its level, the map knob the display's range.
- Unmeasured live as of the commit: the held run's rate, the NAV knob's standby on Audio & Radios.
