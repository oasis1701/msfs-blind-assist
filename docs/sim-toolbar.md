# The in-sim toolbar (MSFS 2024's own toolbar panels)

> **Read this when:** working on the in-sim toolbar (Extras, In-Sim Toolbar): the toolbar page and its script `Resources/coherent-sim-toolbar-agent.js`, the panel reader `Resources/coherent-sim-panel-agent.js`, or the panel lifecycle. Rules: [invariants/sim-toolbar.md](invariants/sim-toolbar.md).

MSFS 2024's toolbar opens the sim's own panels (Weather, Camera, Communication, Custom Toolbar and the panels add-ons install). Each is a Coherent page of its own, listed by the sim's debugger (`127.0.0.1:19999`) only while the panel is open; [tooling.md](tooling.md) covers the debugger.

## The toolbar page

The toolbar is one Coherent page, titled `Toolbar` (`coui://html_UI/Global/Panel.html`, the URL every panel page shares). Its `ui-panel` element carries `m_panelInfos.panelID = "PANEL_TOOLBAR_REWORKED"`. Each button is a `[name=IconButton_ToolBar]` element; its `manipulator.getData().panelData` holds the panel's `id`, its `name` (often a translation key) and its `state` (`Invisible` when closed). The shown name is the text of the button's `[name=Title]` child. A press is the button's own `manipulator._toggleVisible()`.

`coherent-sim-toolbar-agent.js` is evaluated afresh on every call and defines `window.__MSFSBA_SIM_TOOLBAR`: `identify()`, `list(ids)` and `toggle(id)`, each returning a JSON string.

## Tests

`tools/sim-panel-test` runs the page scripts in jsdom against fixtures captured from the sim (`npm test`). `capture.js` captures a page: `pwsh -File tools/coherent-eval.ps1 -Title Toolbar -ExprFile tools/sim-panel-test/capture.js`, keeping the last output line as `fixtures/<page>.html`. `-Title` matches a part of the title, so `Toolbar` also finds "Custom Toolbar" while that panel is open: capture by `-PageId` then.

A fixture is the page's `body` without scripts and styles, each element carrying as `data-` attributes what a reader needs from the live page (`capture.js` lists them). `run.js` puts them back on the jsdom elements: `manipulator`, `visualFlags`, `traits`, `m_panelInfos`, an input part's `m_options` and a virtual list's `getTotalDataSize()`. It also makes a `text-marquee` read `undefined` for `textContent` and `innerHTML`, as in the sim, so a reader that uses them fails here too. jsdom has no `innerText`.

Fixtures: `toolbar`, `custom-toolbar`, `communication`, `camera`, `camera-accordion-open` (Camera with its "Instrument" accordion open), `camera-accordion-scrolled` (the same list scrolled to its end: rows 15 to 23 of 24 in the DOM), `weather`, `weather-dropdown-open` (Weather with its AMSL/AGL dropdown open). `camera` and `camera-accordion-open` show Freelook Speed at 45.56, the state the slider measurement below left it in before it was put back; `camera-accordion-scrolled` shows 50. In jsdom a virtual list's `scrollToIndex(n)` is recorded as `'scrollToIndex:<n>'` in `window.__presses` and moves no row.

Fixtures are public. Before one is committed, each add-on panel's name, ID and icon becomes `Add-on Panel n`, `PANEL_ADDON_n` and `ICON_ADDON_n`, a saved weather preset's name `Weather Preset n`, an ATC station's name a neutral one ("SAMPLE GROUND"), each ATC frequency a made-up one (a real set of them points to the airport), and any callsign, tail number, player name or chat line a placeholder; a search for the real names and numbers then has to find none. `fixtures.test.js` checks the add-on buttons of the toolbar fixture and the add-on rows of the Custom Toolbar fixture.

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
