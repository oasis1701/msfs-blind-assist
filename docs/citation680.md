# Skyward Citation Sovereign+ (C680)

The Skyward Simulations Cessna Citation Sovereign+ for MSFS 2020 (package 1.0.7, measured) and
MSFS 2024; where the two differ, see the per-simulator bullets below, [C680-18] and [C680-21] (Community package
`skyward-cessna-citation-c680`, title `Cessna C680: …`, atc_model `C680+`, MSFSBA code
`SKYWARD_C680`). Select it from the Aircraft menu ("Skyward Citation Sovereign+"). Everything a
sighted pilot can reach from either seat is exposed, in the vendor checklist's own words, and
every transport below was measured on the live aircraft before it was committed — the
measurements are in [citation680-variables.md](citation680-variables.md). MSFSBA reports; it
never decides, gates or auto-completes a pilot action.

## What the aircraft is, for MSFSBA

- **No WASM.** Every switch is a plain `L:SW_SOV_*` (or a stock B:/K: input) and the systems
  simulation runs in JavaScript inside the vendor's Working Title G3000 plugins, publishing its
  outputs as L:vars. Writes go through the MobiFlight calculator path like every other add-on.
- **Every display is HTML on the Coherent debugger** (port 19999): two PFDs, the MFD, four
  touchscreen controllers (GTC 1 pilot PFD, 2 left MFD, 3 right MFD, 4 copilot PFD), the
  standby instrument, the vendor EFB, a cabin display. Each view accepts ONE inspector socket,
  so each MSFSBA window owns its view's client; the definition holds the one MFD client the
  FMA monitor, the engine strip and the synoptic reader share, and the vendor EFB's client
  (`CoherentPmdgEfbClient.ForC680()`), which the shared tablet window uses (Shift+T).
- **The vendor plugin intercepts several stock events** (generators, APU generator, autopilot
  disconnect, autothrottle, pitch trim) and keeps some switch state privately. On MSFS 2024 the
  generator and APU generator switches are driven through their own input events
  (`B:ELECTRICAL_Alternator_n_On|Off|Reset`, `B:ELECTRICAL_APU_Generator_1_Set`; MSFS 2020: below), and the
  bus lines they close (`LINE CONNECTION ON:n`) say whether each is on line. MSFS 2020 has no
  such lines: there the Electrical and APU panels read the vendor's bus-connection mirrors and
  the stock alternator and bus voltages instead, and add battery amps and the main buses' volts
  (`C680ElectricalSources`; measured in citation680-variables.md, "Electrical on MSFS 2020").
- **Switch positions the app cannot read are mirrored.** A SimConnect data definition cannot
  read a `B:` input-event value or a named circuit, so `C680SwitchMirror` runs one calculator
  string per continuous-batch cycle (about once a second) that copies them into
  `L:MSFSBA_C680_*`: the GEN and APU GEN switches, the two
  master lamps (active and not yet acknowledged, as the glareshield draws them), the course
  each PFD shows, the AUX HYD PUMP's circuit switch (circuit 81 on MSFS 2020, 120 on 2024,
  `C680ElectricalSources.AuxHydPumpCircuit`, added by `CodeFor(sim)`; whether the pump runs is the
  "Aux Pump" row), the anti-skid's circuit (40 on 2020, 275 on 2024, `AntiSkidCircuit`) and, on
  MSFS 2024 only, the Cabin Internet switch and the DUMP cover (`Fs2024Only`). On MSFS 2020 the GEN
  and APU GEN mirrors read 0 whatever the switch (a `B:` read answers nothing there), so the 2020
  panel never shows them (next bullets).
- **Writes.** Every C680 write is built in `C680Commands` ([C680-1]): `For(key, value, sim)` returns
  the calculator strings the cockpit's own click code runs for each panel control and breaker, guard
  covers included ([C680-28]), and `ForHotkey` the plain hotkey toggles. A release or a knob's return
  is a command with a delay. The definition's `Send` executes them, each on the unique path
  ([C680-24]); the plain vendor switches are calculator writes too (`{value} (>L:name)`), never
  `SetLVar`. `C680CommandListingTests` pins every string, per control and simulator, in
  `tests/MSFSBlindAssist.Tests/Fixtures/c680-commands.listing.txt`.
- **On MSFS 2020 the `B:` input events do nothing from outside the model.** The 2020 cockpit's own
  clicks use the same `B:` events, but sent from MobiFlight's calculator each one was ignored
  (measured 2026-12-05, package 1.0.7: STBY PWR, both starters, RUN/STOP, GEN L/R, APU GEN, STARTER
  DISENG). So on 2020 `C680Commands` sends what each input event's own code runs: STBY PWR the
  Asobo STBY battery template's code (battery 3 through `K:TOGGLE_MASTER_BATTERY`, the test flag,
  the position var); GEN and APU GEN `n 1|0 (>K:2:ALTERNATOR_SET)` / `3 1|0 (>K:2:APU_GENERATOR_SWITCH_SET)`
  (RESET sends OFF's code; the plugin models no reset); a starter `K:TOGGLE_STARTERn` while it is off;
  RUN `16384 (>K:MIXTUREn_SET) 1 (>K:TURBINE_IGNITION_SWITCH_SETn)` and STOP the same with 0
  (absolute, never gated); STARTER DISENG the template's guarded toggles of both starters. MSFS
  2024 keeps its measured `B:` forms. Every one of these goes through the unique calculator path.
  The STBY template writes its own idea of the position back: after a held TEST the next ON was
  undone in 3 of 5 tries (battery 3 chatters through the hold); on 2024 the first ON after a TEST
  was undone in 4 of 4 tries and the second stuck (2026-12-23). So in both simulators STBY PWR On and Off
  (and the release after TEST) are closed-loop (`C680StandbyPower`): read the position var and
  battery 3 back after a second, resend until both agree, at most four writes, then log and re-read
  the switch so the combo shows the truth. A newer pick stops an older loop or hold.
- **Some controls read a different variable on each simulator** (`C680ElectricalSources.Switches`,
  shown like the status rows: the running simulator's one, Unknown as 2024). On 2020 RUN/STOP is
  "Left/Right RUN/STOP" and reads the plugin's run input `L:SW_SOV_ENGINE_RUN:n` on its own
  subscription. 2024 reads the same input in the batch, never the mixture lever: after a cold and
  dark load it read 100 with the run input at 0, so a start skipped the RUN press and the engine
  cranked without lighting (measured 2026-12-23). No GEN or APU GEN switch position is readable on
  2020 (the plugin keeps it privately; `B:` reads answer nothing from MobiFlight), so those
  controls are "Left GEN Switch, line state" and so on: they show "On line" / "Off line" from the
  bus-connection mirrors, a pick switches the generator on or off, and the control is read again
  two seconds later, so a generator the aircraft keeps off line (the APU generator while the left
  one is on line) shows and says so instead of the pick. 2020 has no GEN Reset. The Electrical
  panel adds a "Standby Battery" row on 2020 (battery 3, what STBY PWR switches); STBY PWR itself
  reads its position var on both simulators.

## Panels (the cockpit, in the checklist's words)

Each control sits in the section and panel for where it is in the cockpit, measured on the model's node
positions (C680-FINDINGS/panel-layout-2026-12-14.md, the owner's decisions of 2026-12-14). Sections run
overhead, glareshield, instrument panel (with the yoke), the tilt panels (one section, so both sides' audio controls
share a panel), the pedestal forward to aft (with the side consoles' oxygen), then the breakers, then the cabin and options; within a panel, rows run left to right, then forward to aft. The
whole tree, controls and status rows, is one table in `SkywardC680Definition.Panels.cs`.

| Section | Panels |
|---|---|
| Overhead | Exterior Lights, Cockpit Lighting (PANEL, FLOOD, AUX and both cockpit light knobs), Emergency Lights and Passenger Signs (EMER LTS, PAX SAFETY, SEAT BELTS, the emergency lights' status row) |
| Glareshield | Autopilot and Flight Director (the GMC 7200, XFR, both COURSE knobs), Engine Fire (both ENG FIRE buttons and bottles), Master Warning and Caution (on the main panel just above each PFD, filed here by the owner's choice; its "Annunciator Test" is a silent status row: `L:SW_SOV_TEST_ANNUNCIATOR` is the output of the MFD touchscreen's System Tests annunciator test, which no cockpit control writes, so BA does not write it either; run the test on the touchscreen) |
| Instrument Panel | Standby Instrument (MENU button and baro knob; the Cabin Internet button, beside it, MSFS 2024 only), Yoke (AP DISC, CWS, IDENT; here as the MD-11 files its Yokes panel, by the owner's choice) |
| Tilt Panels | Electrical (left tilt panel), Audio and Dimming (both tilt panels' audio and dimming panels as one, merged by the owner's choice of 2026-12-14 so COM 1 and COM 2 121.5 sit together: the left side's PASS OXY, COM 1 121.5, the left MIC, the left PFD, GTC and map dimmers, then the MFD and centre GTC dimmers, which sit on the forward pedestal but go with the other dimmers; then the right side's ELT, COM 2 121.5, the right MIC, the right dimmers), Landing Gear (the gear handle, and the handles below the tilt panels: both gravity gear handles, the main one though it is on the cabin floor, nitrogen blowdown, emergency brake), Anti-Ice (right tilt panel) |
| Pedestal | Fuel, Pitch Trim and Rudder Bias (the pitch trim rows, typed trim, SEC TRIM; only here, not on the Yoke panel), Thrust and Autothrottle (levers, reversers, AT, AT DISC, TOGA), Flaps and Speedbrake, Hydraulics, Engine Start, APU, APU and Baggage Fire (with BAG HEAT), Pressurization and Bleed (DUMP under its cover; on MSFS 2020 no cover row), Oxygen (both OXY TEST buttons, both crew masks, from the side consoles: their node is absent from the 2020 model; placed after pressurization by the owner's choice), Cockpit Voice Recorder, Temperature (status rows only), Control Lock and Trim (control lock, aileron and rudder trim, CSF DISCONNECT, PARK BRAKE) |
| Circuit Breakers | One panel per bus (Left ELEC Bus 3, Left EMER Bus 2, STBY EQUIP Bus, and so on), the left sidewall's buses, then the right's (the model's own order; `C680PanelStructureTests` pins it): all 111 breakers, generated from the model by `tools/c680-gen/gen-breakers.js` and grouped by `C680BreakerBuses`. MSFS 2024 only: the section is left out on 2020 |
| Cabin and Options | Cockpit Furniture (both side windows with their handles, sun visors, crew seats and armrests, cabinet drawers, the divider curtain: "Cockpit furniture" below), Cabin Lights and Music (the GTC cabin page's overhead lights, brightness, entry light and music volume; the vanity and baggage bay lights), Aircraft Options (the EFB's Lock Throttle On Autothrottle, Separate Tiller Axis, Second Oxygen Bottle and Active Noise Cancellation, the Audio Settings headset simulation `L:SW_SOV_CONFIG_SOUND_ANC` Off / When Seated / Always, which the aircraft resets to Off each session: no cockpit node), Crew Seat |

Rules that hold everywhere: a combo shows the aircraft's live switch position (on MSFS 2020 the
GEN and APU GEN controls, having none to read, show the line and are named for it); a spring-loaded
position springs back as it does in the cockpit (STBY PWR TEST is held three seconds, GEN and
APU GEN RESET return to OFF); a guarded control acts only with its cover open (DUMP on MSFS 2024, the
hydraulic switches, rudder bias, every fire button), and a switch picked with its cover closed is still
sent (the model refuses it) and says why, once: "Left Engine Hydraulic Pump Cover closed, Left Engine
Hydraulic Pump stays ON" (`CoverClosedLine`, any row with a `_COVER` sibling); a momentary button is the press and
release the model itself makes. MSFSBA sends the pilot's input and lets the model decide: when
the model keeps the gear handle down (the anti-retraction solenoid is not energised), MSFSBA
says so.

### Cockpit furniture

The Cockpit Furniture panel (`SkywardC680Definition.Furniture.cs`, added 2026-12-25 at the owner's request) holds every
movable item of the cockpit in `SOV_Animations.xml`, template `Cabin`. Each is a plain L:var the click flips. What each
value looks like was read from the animations and node positions in `C680_Int_LOD00.gltf` (MSFS 2024 package, 1.0.7):

- **Side windows** (`L:Window_Frame_L` / `_R`, 1 open: the pane swings inward). The click moves a window, open or shut,
  only on the ground with both of its handles turned, and so does BA's write ([C680-28]). BA never turns a handle: a pick the model refuses says why, "Left Side
  Window Upper Handle locked, Left Side Window stays Closed" (`WindowStaysLine`). Handle 2 is the upper one, handle 1
  the lower. Airborne, the model's `Close_in_air` code closes both windows and leaves the handles as they are. A handle
  locked with its window open draws the window shut, but the L:var, and the outside noise the model takes from it, stay
  open; the row reads the L:var.
- **Sun visors** (`L:Sunvisor_L` / `_R`): 0 folded against the ceiling, 1 down in front of the windshield.
- **Crew seats** (`L:Cockpit_Seat_L_Base` / `_R_Base`): 0 aft, 100 forward, about 11 cm in all. The cockpit's lever steps
  the value by 0.5 while held and stops at 0 and 100; the panel's slider sets it.
- **Armrests** (`L:Cockpit_Seat_L_Armrest_L_2` and so on): 0 upright beside the seat back, 1 swung down forward.
- **Cabinet drawers** (`L:Cockpit_Cabinet_L` / `_R`), behind the seats, holding the binders: 1 slid out toward the aisle.
- **Divider curtain** (`L:Curtain`), on a rail just behind the crew seats, between cockpit and cabin. It is two meshes
  of which one shows at a time: at 0 (as the aircraft loads) `Curtain_2`, bunched at the right end of the rail, at 1
  `Curtain_1`, drawn across the doorway. So 0 is open and 1 closed. The sound events are named the other way round
  (`curtainopen` first), so the picture decided, not the names.

Every variable took a write and read it back on MSFS 2024 (2026-12-25). The 2020 package was not at hand to compare.

PARK BRAKE ([C680-23]) writes the handle only, as the cockpit click. In the vendor's realistic mode
(the EFB's parking-brake option, on by default) the brakes hold only when the pilot holds both toe
brakes with hydraulic pressure (an engine or the AUX pump, never the APU) while setting it. The
"Parking Brake Holding" row is the sim's own state (`BRAKE PARKING POSITION`, also set by chocks);
when the handle is set and the brakes do not hold, the aircraft's CAS caution PARK BRAKE LOW PRESS
says so through the CAS monitor. MSFSBA never presses the brakes for the pilot. Cold and dark there is
no pressure at all: AUX HYD PUMP on gives 2700 psi and the brake holds (live 2026-12-10). The brake holds on
that pressure only when the handle was last set with the toe brakes pressed (measured 2026-12-13: set without
them, 45 s of 2700 psi left it Released, and the caution stayed). The parking brake is the Captain's: the First
Officer's Engine Start says "Parking brake: as required." and starts the engines with the brake set or
released, as in a pushback start (owner, 2026-12-14).

Not panels, by design: whatever a touchscreen or the vendor EFB owns. Radios, squawk, baro and
the FMS are on the touchscreen windows (the hotkeys still read them); doors and service panels,
ground equipment, fuel and payload loading, water and the EFB's own options are the EFB's
Access, Services, Payload and Settings tabs, in the EFB window (Shift+T).

## Windows

| Key | Window |
|---|---|
| Alt+M / Alt+P, also Shift+M / Ctrl+Shift+R (input) | The crew seat's MFD / PFD touchscreen: the page title, its text, one row per button. Enter presses, typing presses keyboard keys, Ctrl+Left/Right walk the label bar's knobs, each said as the GTC agent's `knobText` words its label ("COM1 Freq, push: COM 1 or 2, hold: swap", "Pane, Range, push: Pan", "Data Entry, push: Enter, hold: swap"; from 2026-12-16, the user's ask: the drawn "Push:1–2 Hold:↕" read its en dash, "− Range +" read "minus Range plus"; a numeric range of two values reads "or", more "to", with the knob's own unit when the range holds its number, built from the label's parts, never a per-knob table) and Ctrl+Up/Down turn the selected one (Shift: the outer ring; Ctrl+Enter / Ctrl+Shift+Enter push / hold), speaking the row the turn changed or, for a radio volume knob, the sim's `<COM|NAV> VOLUME:n`, or for the map knob the display's range once it differs from before the turn (the MFD agent's pane reply carries its range row as `range`; at the scale's end the range as it stands; 2026-12-13: a turn said only "Pane − Range +"), and a push the knob's new job or what it changed; Ctrl+V types the clipboard on the on-screen keys, then reads the field; Ctrl+R hides or shows the radio and bottom bars, kept for every window and across restarts; Alt+arrows pan the map, Ctrl+Home / Ctrl+Backspace press Home / Back, Ctrl+G the bottom bar's message slot whatever it holds (the vendor's MSG, CPDLC and ACARS buttons share class `slot-3`, one shown by `slot3ButtonState`, SovereignGtcPlugins.js; the GTC agent's `messageSlot` / `pressMessageSlot`; it pressed only a button labelled MSG until 2026-12-13), F2 speaks the page title and its text. On Active Flight Plan each leg is one row ending "(menu)": the Applications key or Shift+F10 lists its Altitude and Speed and angle boxes. Ctrl+F / F3 / Shift+F3 search the list; the row under the cursor is spoken when it changes by itself. Ctrl+Space freezes the list and the Display stop for review ("Frozen", the user's design 2026-12-13, for the Traffic display and the Nearest lists): the client's pushes and the Display timer are ignored, F5 reads once, a press, turn or typed key still reads its result; Ctrl+Space again re-reads both silently and says "Live"; a side switch goes live. The **Window options** list (the last tab stop, a plain `ListBox`; Enter or Space does the selected line) holds a line switching to the other seat's unit (named for the side it goes to, the new title spoken) and the Ctrl+Space and Ctrl+R switches, each line ending ": on" or ": off" (the user's ask 2026-12-13: a flat list; it replaced the Side combo). A modifier counts only while physically held (`C680GtcRows.WithHeldModifiers`, `GetAsyncKeyState`): WinForms takes modifiers from the UI thread's key state, which can keep a Ctrl whose release went to another window, and a posted Enter (the dev server's) became Ctrl+Enter, a knob push read back as "COM2 Freq, push 1–2, hold swap" (2026-12-11 13:26:50). Tab moves to the **Display** stop, read live (every 1.5 s, F5 now): on an MFD touchscreen the MFD half it drives (the pane the touchscreen names, `thisGtcSelectedPane`: GTC 2 the left half, GTC 3 the right, unless the pilot moved it), on a PFD touchscreen its seat's PFD (the PFD readout below, then the rest of that PFD screen). On an MFD touchscreen a **Top strip** stop follows: the MFD's navigation data bar ("GS: 0 KT", "DTK: none", "ETA: 14:05 UTC"). In Display, Page Up / Page Down scroll what the display shows that a touchscreen page scrolls (today the map's Flight Plan Text inset: the touchscreen's Flight Plan page is opened if it is not, then its own arrow pressed) and the scrolled part is read; Enter on a segment line (an airway) presses its Expand option (Collapse when expanded); "Nothing on this display scrolls" when nothing does. |
| Alt+Shift+M / Alt+Shift+P, also Ctrl+Shift+M / Alt+Shift+R (input) | The other seat's touchscreens (for shared cockpit or a copilot), with that seat's Display stop. |
| Shift+T (input) | The vendor EFB in the shared tablet window (the flyPad's, PMDG's, MD-11's): a web page in browse mode. The page buttons ("Services (current page)") and the page's tab buttons ("Access (selected)") come first, then a heading with the tab's name and the page: service cards, doors and on/off settings are check boxes, a setting's choices are a radio group named by the setting ("Weight Units": Metric, Imperial; the EFB takes the choice stopped on), section and panel titles are headings, and each setting's description follows it. Checklists has a "Checklist" choice list of the chosen category's checklists, name first ("BATTERY AMPS L and/or R, K4"); Abnormal (243, by CAS message) first has a "Colour" list (Advisory, Caution, Warning) that narrows it to one colour; each step is a check box that ticks it on the EFB, a step with continuation lines one box, a run of memory items one "Memory items done" box. Payload leads its seats with "Passengers: 3 of 10" (every cabin seat but Pilot and Copilot; the count rides on the seat read first), then has a check box per seat ("Pilot occupied") and the FUEL QTY total, left and right as text boxes; Manual Brightness is a slider. A greyed-out control reads "dimmed" and a press says "Unavailable". A value the EFB takes on a keypad (SimBrief User ID, the ACARS keys, Cargo Bay) is a text box: type and press Enter, and BA opens the keypad, presses the keys and Set, and says what the field then reads; leaving without Enter changes nothing. Any other popup reads as its own page, its entry one text box (Enter types it), then its buttons. F5 re-reads. |
| Ctrl+P (input) | The autopilot buttons, each with an Alt letter (`C680ModeButtons.AutopilotWindow`). |
| Ctrl+A / H / S / V (input) | The typed target and the GMC mode buttons that go with it (`C680ModeButtons.ForTargetWindow`: ALT/FLC/VS/VNAV, HDG/NAV/APR/BC, FLC/Speed Source/Speed Units, VS/ALT), as the DA40 and the Boeings. The window stays open; an Alt letter first sets a typed value not yet set (`ValueInputForm.ApplyTypedValueBeforeButtons`), except Speed Units (`ToggleButtonDef.AppliesTypedValueFirst` false): it changes what the box accepts, so a value refused for its units must not block it (2026-12-10, Alt+U repeated "change Speed Units first"); the value stays in the box for Enter. A press with the button focused is read by the screen reader, so it marks the echo and tells the FMA; a press by Alt letter is read by nothing, so it does neither and the FMA line (or the row) says the result (`PressAutopilotButton`). |
| Alt+P (output) | The crew seat's PFD touchscreen window with its Display stop focused. Display starts with the PFD readout, top to bottom as the PFD: the FMA rows, "Autopilot: AP, YD, FD", the speed tape (airspeed, Mach from the panel's own `mach-threshold`, read from the package's PANEL.XML by `C680PanelFile`; the speed target in use and its source), the altitude tape (altitude for that PFD's altimeter, preselect, vertical speed, the VS target while VS holds one), heading and bug, then the crew seat's PFD course and glideslope or glidepath pointer in dots for its active nav source, the baro (the G3000's own STD flag, `L:XMLVAR_Baro{n}_ForcedToSTD`), the minimums (`L:WT_MINIMUMS_MODE` with `DECISION ALTITUDE MSL` / `DECISION HEIGHT`, msfssdk MinimumsSimVarPublisher) and the WT VNAV's target altitude, required vertical speed and top of descent (`C680PfdReadout`), read on request with each Display read. The scaling is the WT G3000's own (NAV CDI / 127, -GS error / 0.7, two dots to full scale, held at 1.25); an FMS source reads the GPS SimVars the G3000 MFD's GpsSynchronizer writes, unmeasured on this aircraft. Then what that PFD screen shows beyond the readout, read from the PFD view by `coherent-c680-pfd-agent.js` (`C680DisplayText.PfdExtras`): the COM box and flight ID, radar altitude, the HSI's nav source and scale ("Nav source: FMS, TERM") and its HDG / CRS or DTK boxes, annunciations (TA ONLY), minimums and marker beacon when shown, TAS and GS, the wind box, the active leg ("Active leg: KSAF to SAF, DIS 4.9 NM, ETE none"), NAV DME, bearing pointers when on, the timer and clock, the AOA gauge ("AOA 0.35 amber": its readout, else its needle turned back into the normalized AoA the garminsdk AoaIndicator draws) and the speed tape's VSPEEDS flag (every `.airspeed-vspeed-annunciation` box is checked: the tape holds a landing and a takeoff one, the hidden landing one first, measured 2026-12-14) and its V-speed bug numbers as drawn ("Speed bugs: 105 AP, 99 RF": the off-scale labels below the scale, the landing legends "AP 109" on it; a bug on the tape itself draws no number and is not read). The tapes, attitude, FMA and needles are the readout's; the CAS list is Alt+E's. While the PFD's preselect box shows dashes (msfssdk `AltitudeSelectManager` `initOnInput`: nothing set since power-up, the SimVar still 0) the preselect row reads "Altitude preselect: not set" (`C680DisplayText.PfdDisplay`); with the PFD Settings Meters Overlay on, the agent's `metricAlt` and `metricPreselect` (the text of `.altimeter-metric-indicatedalt-value` and `.altimeter-metric-selectedalt-text`, garminsdk MetricIndicatedAltDisplay / MetricSelectedAltitudeDisplay, number and unit as shown, "13108 M"; "" while their roots are display:none, and the preselect's while it draws dashes) follow the altitude and preselect rows as "Metric altitude: 13108 M" and "Metric preselect: 13106 M" (seen 2026-12-14 in flight); the heading and its bug read north as 360, as the PFD's boxes; and a primary flight plan with no legs (the FMS keeps one from power-up) counts as no plan, so the course row says so rather than "pointer centred" (`dest()`, 2026-12-12). |
| Alt+E (output) | The CAS list (warnings first) above the engine strip, live. Above the list, "Acknowledge caution" (Alt+C) and "Acknowledge warning" (Alt+W) press the glareshield MASTER CAUTION and MASTER WARNING acknowledge buttons through the panel's own press (same write, same feedback); the focus stays on the list, where ", new" leaves the line. |
| Alt+S (output) | The crew seat's MFD touchscreen window with its Display stop focused: the MFD half that touchscreen drives — a synoptic, the checklist, Traffic's labels and the intruders it draws, Weather's labels, or on the navigation map its labels and Flight Plan Text inset. Choose what the half shows on the touchscreen itself (MFD Home's Map, Traffic, Weather, Charts; Aircraft Systems' synoptics). |

The Crew Seat setting (Cabin and Options section, saved) decides which units the seat keys open and
which altimeter B reads. Its row is never read from the simulator (`UpdateFrequency.Never`): the
combo takes its value from the setting through `TryGetLocalControlValue`, and a pick only saves it.

Touchscreen conveniences: a page's own buttons come first and the two bars every page carries
(radios on top, XPDR / Back / Home / the message slot at the bottom) follow under "Radio bar:" and "Bottom
bar:" markers in their own stop, the Bars list (after the Display and Top strip stops; Enter presses its row). A press that relabels its own button ("Nav Source FMS" →
"Nav Source LOC1", "Bearing 1 OFF" → "Bearing 1 NAV1") speaks the new label. On MFD Home,
Map / Traffic / Weather are pane selectors: the first press shows that display in the
touchscreen's half of the MFD, the second opens its settings. Nav Source on PFD Home CYCLES the
autopilot's lateral source on every press; check the label before pressing it in NAV.

What the rows say beyond the button text (measured 2026-09-15):

- **Only the layer the pilot can touch is read.** A page sliding away and a page under a popup
  stay in the DOM (the slid page for about a second, off-screen); both are skipped, so a press
  reads the new page after 400 ms. While a popup is open (Audio & Radios, a keypad, the VNAV
  Constraint slide-out) its buttons are the only page buttons listed, and its own title is the
  page title.
- **Choices say which is selected.** A choice button (PFD map Off / HSI Map / Inset Map, Traffic
  Auto / TA Only, a map range) reads ", selected" on the chosen one, and a group title before it
  names the group: "XPDR/TCAS Mode: Auto, selected", "Navigation: On, selected", "Beacon: Off".
  A row's second button that says nothing on its own takes the first button's name: "Vapp: 117
  KT", "Traffic: Settings", "Connext Radar: 1000 NM". Captions read with their values ("VS REQ:
  blank FPM"); Nearest lists keep units with numbers ("270°, 2.9 NM, ILS, 7015 FT, EICK Cork").
- **Toggles say on or off** ("COM1: MIC, on", "Marker, off", "ACARS Enabled, on"); tabs are rows
  ("Freqs tab, selected"); a list row's text names its button ("BVI4MF, EGNX-EKCH, Ready for
  Import, Import"); a radio row carries its volume ("COM1, on, volume 100%") and its frequency
  button reads "COM1: 124.850, standby 124.850"; Initialization tasks say "completed" or "not
  completed".
- **Added by the 2026-12-14 page audit** (C680-FINDINGS/touchscreen-audit-2026-12-14.md; pinned in
  `tools/c680-efb-test/gtc-pages.test.js` against 24 pages captured live, `fixtures/gtc`):
  - A picture-only button is named by its picture's file name ("Direct To", "Minus", "Plus"); a labelled
    button whose picture is a level says it ("Map Detail, declutter 3").
  - A caption pairs with a value however the page names them: a `<label>`, `subheading`, `-header`, `-title`
    or `-label` caption; a `-value` value, a bare (unclassed) one, the one other element with text in the
    caption's field, or one whose class is the caption's without "-label" ("Status: Ready To Execute").
    A touch button that holds buttons is a group: its own text is read as text (Temperature's zones).
  - A button takes the heading over it (an h1–h6, a `<label>`, or a class ending header, heading, title,
    or label when it captions no value; nearest above, spanning the button, in the heading's own parent) and,
    when terse (a value, a state word, up to three characters), the cell of a header row (two or more short
    texts on one line, no buttons) whose centre it alone covers: "Ignition, L: Normal, selected". Never on a
    keyboard or keypad page, never in a list row. This is a heading, not a group title ([C680-30]).
  - A list under a row the page names a header (`nearest-page-header`) reads each cell with its column:
    "BRG 182°, DIS 0.6 NM, APPR/RWY ILS 11129 FT, MYNN Lynden Pindling Intl". A list row's later buttons take
    the first one's name ("Track Vector: 60 seconds"), unless either is a `gtc-directory-button`.
  - `touch-button-highlight` (a choice list's current item) and `gtc-button-selected` (MFD Home's pane
    selector) read ", selected"; a state-word toggle with no twin reads on or off ("Enable, on").
  - A `.touch-slider` is a row: its own `-slider` class or the heading over it, the thumb's share of the
    travel and the text the thumb sits on ("Cabin Rate slider: 17%, at Normal"). Read only.
  - Text with inline highlights (`<b>`) is read one row per `<br>` line (NOTAMs). A lone operator is a
    cell of its own; one inside "EGNX-EKCH" is not arithmetic. INIT (`init-button`) is listed with the
    page's buttons, as Enter is. Ctrl+G with an overlay slide-out open presses the bar's slot-1 (Back)
    first. After a press on the same layer the window keeps the cursor on the pressed button
    (`C680GtcRows.PressedRowAfter`).
- **Blank entry fields read "blank"** instead of a run of underscores or dashes, and the Weight
  and Fuel worksheet's operator cells read "plus", "minus", "equals", "at". The Garmin slashed
  zero and the direct-to glyph (Ð) are spoken as 0 and "Direct To".
- **Active Flight Plan, one row per leg**: "ABEGI, at or below 4000 feet, angle -3.00 degrees, at
  220 knots". An altitude with no restriction word is VNAV's prediction ("CH645, predicted 9821
  feet"); a constraint VNAV will not fly says "not designated"; "edited" and "invalid" follow the
  display. The active leg says "active leg", a fly-over waypoint "fly-over".
- **Opened from Utilities → Initialization**, Weight and Fuel and Takeoff Data run in a
  step-through mode whose bottom bar has Next instead of Home: use Back to leave it.
- **GPS Status** (Utilities) changes the MFD display pane, not the touchscreen page; MFD Home's
  first button then reads "Map" (press it to put the map back).

**Speed target.** The G3000 has two speed sources. In FMS mode it computes the FLC speed from
the performance plan and silently refuses every typed target (the target sat at 80 knots
whatever was entered — measured airborne). Ctrl+S, the panel entry and the autopilot window
therefore switch the source to Manual before setting the target, the same thing pressing the
speed knob does on the real aircraft; the "Speed Source" switch (FMS / Manual) is on the
Autopilot panel and in the Ctrl+P window. The target is typed in the units in use (80 to 324
knots, or Mach 0.20 to 0.80: the G5000 selector's own range, which clamps a set outside it,
measured 2026-12-10; not Vmo/Mmo, which are `C680Speeds`'): a value in the other units, or
outside the range, is refused with a spoken reason and
never sent, so the units change only by the Speed Units button (Autopilot panel, Ctrl+S Alt+U),
whose change the Speed Units row says. The button switches the source to Manual first, as the typed target
does: in FMS mode the press changed nothing (live 2026-12-23, MSFS 2024, FL380). The aircraft takes it on the ground and in flight
(measured 2026-12-10); a press that changes nothing says "Speed units did not change".

**SimBrief flight plans.** Log in once on the EFB (Shift+T → Settings → 3rd Party Options: the
SimBrief User ID text box: type the ID and press Enter; "Log In / Go to
Charts" for Navigraph). The flight plans then live where the real aircraft keeps them: MFD
touchscreen → Services → ACARS → Flight Plan Request lists the account's generated plans, one
row each ("BVI4MF, EGNX-EKCH, Ready for Request, Request"): Request fetches a plan, and once
its row reads "Ready for Import", Import loads it into the FMS. Refresh List re-reads the
account. The EFB's Flight page has its own "Fetch SimBrief OFP" button; the OFP then reads as
preformatted text, one line per row.

**The EFB, page by page** (Shift+T). Home leads with the cover alerts — "Pitot Tube Covers
installed" with "Remove Pitot Tube Covers" and "Dismiss … alert" buttons beneath it — then the
route, aircraft, weather and "Flight: ground speed 0 kts, altitude 294 ft, heading 299, fuel
3876 kg". Services → Access has a check box per door, "Main Cabin Door open", with a button
that jumps to its service tab; O2 / N2 reads "Left tank: 1814 PSI"; Payload reads the fuel
column, then the weight and balance column. Checklists read one checklist at a time: pick the
category with its tab button and the checklist in the Checklist list. Abnormal reads like the paper
book: a Colour list (Advisory, Caution, Warning, in the EFB's order, from each entry's
`cl-nav-type-*` class) picks the section and opens its first checklist, and the Checklist list
then holds that colour's checklists only. Every entry reads name first, so a letter jumps to the
message: "BATTERY AMPS L and/or R, K4", "ALT, PFD, B4". Pinned in `tools/c680-efb-test` (jsdom,
run in CI). Steps read "3. APU GEN: ON", with memory items,
conditions ("Condition: If Message Remains"), CAUTION / WARNING / NOTE and table rows marked; a
checklist headed by a PFD annunciation says so ("AP, PFD warning, A1"), and where the aircraft's
own EFB lost an item's text it says "(item missing from the aircraft's EFB)". Payload reads "Fuel
quantity: total …, left …, right …", the weight and balance table one row per line, and
Electrical "Left battery: 24V, connected, 28.0V".

**The MFD Display stop (Alt+S)** reads Summary, Hydraulics, Fuel, Electrical and the Checklist as
statements rather than diagram fragments: "Left generator: online, 28 V, 45 A", "Powered buses:
L AVN, …", "Crossfeed valve: closed", "Electric hydraulic pump: off", "Landing Gear: DOWN; VERIFY
3 GREEN, not done, current item". Temp, Propulsion, Cabin Pressure, Systems Test, Cabin
Management and Exterior Lights are touchscreen pages, not synoptics — read them in the touchscreen list.
A map pane (Traffic, Connext Weather, the navigation map) reads its labels, never its picture
(`mapRows`, measured 2026-12-11): "Orientation: HDG UP", each corner indicator ("TCAS: TA ONLY", "ADS-B:
AIRB", "UNRESTRICTED"), "Range rings: 1 NM, 2 NM". The Traffic Map then lists the intruders it draws, which are
on a canvas, from the map that draws them (`trafficRead`, from the WT G3000 v2 source 2026-12-12; live check owed):
the MFD instrument's `displayPaneContainerRef` pane, its `activeViewEntry` on `DisplayPaneViewKeys.TrafficMap`, that
view's `compiledMap.context` traffic layer (`MapSystemTrafficLayer.intruderIcons` per `DRAW_GROUPS` group its
module's `alertLevelVisibility` allows) and the Garmin icon's own skips (off-scale unless a TA/RA with `drawOffScale`;
an other or proximate intruder outside `altitudeRestrictionAbove`/`Below`, which the altitude setting sets; outside
the projected bounds); hidden outside TA ONLY, TA/RA and TEST. Each is worded by `C680TrafficText`, highest alert
then nearest: "traffic advisory, 1 o'clock, 3.0 NM, +5, descending" (the label as `drawIconAltitudeLabel` draws it,
unpadded; the arrow at `VERTICAL_SPEED_THRESHOLD`; the clock position from the projected positions on the heading-up
map, `RelativeDirection.ClockPosition`: the user's decision 2026-12-12, a pilot reads a traffic display by clock, never
in degrees),
"off scale" for an advisory beyond the outer ring, "No traffic shown" with none. The traffic map's alert-level mode is
always All (garminsdk `trafficMapInit`), so "other" traffic always shows there. Procedure Preview, Waypoint Info and Nearest leave their title bar
blank and are named by the pane's view setting (`viewName`, "Pane: Procedure preview"). Read live 2026-12-12 at KICT
over all 14 views the MFD registers (`displayPaneViewFactory.registeredViews`): the Weather Radar pane reads as statements
from its own labels (`radarRows`: "Weather radar: Off", the banner such as "RADAR FAIL", "Range: 20 NM, rings 5 NM, …",
"Tilt: UP 0.00°", "BRG: L 0°", "Gain: Calibrated", the scale in Weather mode); its returns are the sim's Bing picture,
whose pixels Coherent refuses (`getImageData` "not supported", measured), so they are not read. The vendor's Summary
synoptic reads each grid row as one line with its columns and colours (`summaryRows`: "O2 PRESSURE: left 1800 PSI, right
1700 PSI", "PARK BRAKE: CHECK amber"; `syn-value-display-warning` is #ffc760, amber). A cell with no text is said
("active on previous takeoff: amber") only when it draws a box, a size and a background or border that shows
(`drawsBox`): the vendor leaves it an empty 0 x 0 span with its row's colour class, which draws nothing (measured
2026-12-14), so the class alone never speaks; GPS1/GPS2 Status reads its tables one row per line and the satellites as one line (`gpsStatusRows`); a fuel
figure the page paints amber says so; "BUS TIE CLSD" reads "closed". The window replaced the separate Alt+S window and its
Page combo (2026-12-11): the half is chosen on the touchscreen itself, as in the cockpit. Which half is
the touchscreen's own answer: the GTC agent's `displayPane()` names `thisGtcSelectedPane` by the page's
`DisplayPaneIndex` enum (LeftMfd, RightMfd; `C680DisplayText.MfdSide`).
**Scrolling (Page Up / Page Down, Enter).** A touchscreen page that drives part of a display while it is
open carries a subject `isControlling<Part>` (WT `GtcFlightPlanPage.isControllingFlightPlanTextInset`,
true while the Flight Plan page is open on the pane's touchscreen in MFD mode; the inset then shows the
page list's top row, 500 ms after the list moves). The MFD agent names the shown inset by its class
camel-cased (`insetPart`: `.flight-plan-text-inset` is `FlightPlanTextInset`), the GTC agent finds the
page with that subject in the touchscreen's view stack (`openController`), opens it as a pilot does
(Home, then the home button whose `onPressed` handler names the page's `GtcViewKeys` key) and presses
the button bar's own arrows (`.up-button` / `.down-button`, `touch-button-disabled` at an end;
`scrollArrow`). Enter on a segment line presses the page's row of the same text and, in the options it
opens, the Expand option (Collapse when expanded; never "… All"; `pressExpand`); options with neither
are closed with Back. The page is left open afterwards: closing it hands the inset back to the active
leg. Every case found 2026-12-11 (MSFS 2020, WT G3000 1.2.4, scanning every rendered view of all four
touchscreens for `isControlling*`): the MFD Flight Plan page and the Flight Plan Text inset, on each MFD
pane's stack; nothing drives a PFD, the checklist pane's next/previous is not a GTC event on this
aircraft (MFD Home's Checklist is disabled on 2020). [C680-52]; pinned in `tools/c680-efb-test/gtc-display.test.js`.
On the navigation map the map itself is a picture ([C680-15]); Display reads its **Flight Plan Text
inset** too (`fplText` in the MFD agent, worded by `C680FlightPlanText`). The C680 runs WT
G3000 with advanced VNAV (PANEL.XML `<VNAV advanced="true">`), so the touchscreen's Flight Plan
page shows FPA and speed boxes rather than DTK and DIS: the inset is where course and distance are.
One line per row in the screen's columns: "ARS, active leg: course 192°, distance 12.3 NM, altitude
at or above 5000 feet, fuel 4210 LB, time 03:41, arrival 14:05 LCL" ("total distance"/"total time"
when the inset is cumulative). Segment and approach rows read their name only, as the screen shows
no data on them or on the plan's first leg; a half pane hides fuel and ETA. The inset follows the
touchscreen Flight Plan page's scroll (five rows). Read from the WT G3000 v2 source
(wtg3000common.js `NavigationMapPaneView`, `FlightPlanTextPanel`, `FlightPlanTextRow`; 2026-12-11):
the map root `.nav-map-pane` carries `nav-map-pane-inset-fpl` while the inset is Flight Plan Text;
any other inset reads "Flight Plan Text is off" and how to turn it on (MFD touchscreen: Home, Map Settings,
which MFD Home shows in place of Map while the map is on the pane, Inset Window tab, Flight Plan Text). Pinned in
`tools/c680-efb-test/mfd-fpl-text.test.js` and `C680FlightPlanTextTests`.
The Alt+E engine strip reads the vendor's renderEis block by block, in its order: "N1% 92.0 92.1" and
"ITT°C 700 702" (a limit colour as a word: "N1% 104.0 red, 92.1"), "T/R: left T/R ARMED, right none"
(only while a reverser shows a box), "FADEC: left TO, target 92.4, max 95.1; right TO, …" (the mode
box with its colour when not white, and the N1 target and max bugs from the plugin's eisDataProvider
while the gauge draws them), the secondary rows with IGN and colours ("N2% 30.2 IGN, 85.0"), "TRIM:
stabilizer 4.0 nose up, takeoff band; aileron 0.0, takeoff band; rudder 0.0, takeoff band" (worded
by `C680Trim.EisRow` from the plugin's values, "amber" for a pointer outside its band on the
ground), "FUEL QTY: …", "FLAPS: 1" ("between 1 and 2, selected 2" while the flaps travel), "GEAR:
nose DN, left DN, right in transit" (legs named by where their box sits; "UP" 30 s after
retraction), "SPOILER PANELS: left 3 of 5 up, right 3 of 5 up" or "all down", "APU: RPM% 100,
EGT°C 412" or "APU OFF", "HYDRAULICS: …", "RAT°C 5, SAT°C -12, ΔISA°C 3", "ELECTRICAL: BATT V
left 28, right 28; …; APU 120 A, 28 V" and "CABIN: CABIN ALT 8000 FT, 500 FPM, ΔP 8.8 PSI, LDG
ELEV 400 FMS FT" (FMS or manual, HI ELEV when shown). ITT digits are given always, also where the
gauge shows only its needle (the number is the blind pilot's needle).

## Announcements

- **CAS** ([C680-51]): a monitor over the pilot PFD's CAS system (every message, also those
  scrolled out of the 12 lines on screen) speaks each posted and cleared message with its
  severity ("Caution: FUEL IMBALANCE", "Advisory cleared: NO TAKEOFF"); a side change is one line
  ("Caution: A/I RATE FAIL R"); the takeoff and landing inhibits say nothing, and what really changed
  under them is said once they end. Alt+E ends an unacknowledged warning or caution ", new". Baseline-first: the
  first read, and the first after a power loss, say only their warnings and cautions, once (a
  caution standing at power-up such as PRI STAB TRIM FAIL); a reconnect never re-reads the list. Queued, Ctrl+E toggles it, and Ctrl+M carries one row per
  severity (CAS Warnings / Cautions / Advisories / Status Messages). A list that empties at once waits
  1.5 s (`PowerLossWaitMs`) and says its clears only if the avionics still have power
  (`SW_SOV_AVIONICS_POWER_ACTIVE`): battery off spoke five "cleared" lines as the displays went dark.
- **Master warning and caution** speak on change from the stock lamps.
- **Fire, said once** ([C680-47]): the 1.0.7 CAS posts its own fire warnings (`SovereignMfdPlugins.js`
  registers ENGINE FIRE with L and R suffixes, APU FIRE and BAGGAGE FIRE, Warning priority;
  checked 2026-12-06; the note of 2026-12-04 that it had none was wrong, which is why the checklist
  run heard each fire twice). So the ENG FIRE L/R, APU FIRE and BAGGAGE FIRE lights, the Second
  Bag Bottle light (SEC BAG BOTTLE) and the BUS TIE light (BUS TIE CLOSED) stay readable and quiet
  while the CAS shows their message in an unmuted class; they speak when the CAS cannot (unread,
  Ctrl+E off, that class muted) or posts nothing within 3.5 s (the APU fire-detect self-test at APU
  knob On). A light lit and out again inside that wait says one line, "APU FIRE Light: flashed", never
  Lit and Out in the same instant. The definition speaks them itself (`C680CasLampVoice`). The pairs are generated:
  `tools/c680-gen/enumerate-cas.js` lists the plugin's CAS messages and `C680AnnounceCasPairsTests`
  matches them against the announced lights. The bottle armed lights have no CAS message of their
  own and always speak.
- **Settled readings** ([C680-45]): values that move while they are set speak once they have held
  `C680Settle.SettleMs` (1100 ms: they arrive with the 1 Hz batch), as "Name: value" in the panel
  row's own format, several in one line in the order they moved: COM 1/2 active and standby
  ("COM 1 Active: 118.300"), NAV 1/2 active, the squawk, both PFD baros, both PFD courses (the
  switch mirror's course, formerly cached silent because it updates every second; the settle says
  only where it rests), the standby baro, the selected altitude, heading bug,
  vertical speed and the speed target in use (knots or Mach by `AUTOPILOT MANAGED SPEED IN
  MACH`), the aileron and rudder trims, the APU's RPM, the passenger oxygen flow (`L:Oxy_Flow`, which only the PASS OXY knob writes,
  said in the model's own terms with `L:Oxy_Flow_Force` and the cabin altitude: `PassengerOxygenWords`), the reversers and the
  speedbrakes ("Speedbrakes: 50 percent" / "Retracted", from `SPOILERS HANDLE POSITION`, which the
  plugin drives from its hydraulic model and every source moves: the panel lever, a joystick's
  SPOILERS events, the cockpit lever; the lever L:var is no reading of it, `K:SPOILERS_ON` left it
  at 1; formerly cached silent, C680-BUGS 2026-12-07; the panel lever's slider says nothing of its
  own, so the settled position is its one confirmation). The first
  reading is a baseline; a value turned back to what was said says nothing; each has its own
  Ctrl+M row, which the flush checks itself (it speaks from a timer, outside the mute wrap, VAR-8).
  A value Ctrl+A/H/S/V/B just confirmed (`MarkSpokenByUs`) and, for the radios, squawk and PFD
  baros, one a touchscreen window read back within 3 s (`C680GtcForm.LastReadBackUtc`) is not
  said again. A typed field and the Ctrl+P window say nothing of their own, so the settle is their
  confirmation; the Autopilot panel's typed speed and V/S fields are the exception: they speak
  Ctrl+S's and Ctrl+V's own line ("Speed set to 230 knots", "Vertical speed set to 500 feet per
  minute", the same helpers `ApplySpeedTarget` / `ApplyVerticalSpeedTarget`), once, also when the
  value is the one already set (which the settle, speaking only a change, left silent), and mark
  their rows said so the settle does not repeat it. The standby baro speaks in the standby's own unit and resolution ("1014 hPa" or
  "29.96 inHg", by `L:SW_SOV_GH3900_QNH`); a knob click the display does not show says "pressed"
  (`C680PressAwait`). The panel's status list shows each settled row in the words its settle
  speaks (`OwnFormat`, one helper for both, through `TryGetDisplayOverride`): "Aileron Trim: -0.1",
  "COM 1 Active: 118.300", "Heading Bug: 095", never the list's whole-number default ("-0"), and
  never "-0.0" for a trim back at zero (-4.7e-9 reads "0.0"). The trim rows read as the EIS TRIM
  gauge ([C680-49], below). Rows whose unit MainForm's list formats itself (the PFD baros in
  hPa) keep its form; MainForm's shared default is unchanged (any aircraft's `Format` is ignored
  there: its own item).
- **Thrust reversers** ([C680-48]): from the vendor's door position `L:SW_SOV_LH/RH_THRUST_REV_ASSY`
  (-1 overstowed, 0 stowed, 100 deployed), written by the plugin's hydraulic reverser model on both
  simulators, which the EIS reads for T/R DEPLOY (its full-deploy switch at 100) and the model
  animates the doors from: "Left Reverser: Deployed" / "Stowed" ("In transit" only if it rests
  between), settled. The stock `TURB ENG REVERSE NOZZLE PERCENT` rows are gone. The lever rows
  stay silent.
- **Gear** ([C680-46]): the C680 has no gear lights (no gear emissive in the 1.0.7 model); the
  cockpit's gear indication is the MFD engine strip's GEAR gauge (`SovereignMfdPlugins.js`), one
  box per leg from `gear_position_0/1/2` at three decimals: DN at exactly 1, UP at exactly 0, an
  empty transit box between (after 30 s all up it collapses to one "UP"). BA reads the same
  quantities, GEAR CENTER / LEFT / RIGHT POSITION, and speaks one line under the Ctrl+M row "Gear":
  "Gear in transit" at once as the legs leave an end, then "Gear down" / "Gear up" once all three
  have held still for the settle; a leg that stops short is said per leg. Never the lever, never
  the vendor's `L:SW_SOV_HANDLING_GEAR_LOCKED` (a mechanical lock state the gauge does not read).
  The Landing Gear panel's "Gear Indication" row holds the line.
- **Yaw damper on the ground** ([C680-50]): the vendor's YD servo writes the rudder axis every
  frame with no ground gate, so with the YD on the rudder barely steers the nosewheel (measured
  2026-12-07: 1 degree from 1 to 16 kt; 130 degrees in 19 s with it off). Engaging the AP turns the
  YD on and the AP button (or Z) leaves it on; the yoke AP disconnect turns it off (from the code).
  BA says "Yaw damper on, rudder won't steer" once when, with the YD on, the aircraft starts rolling
  (3 kt) or touches down; re-armed when the YD goes off, the aircraft is airborne or slows below
  1 kt (`C680YawDamperGround`, judged per batch from the cache, since the base ground speed never
  reaches the definition's update hook). Ctrl+M row "Yaw damper on the ground". BA never switches
  the YD. The hotkey guide's PANEL NOTES say how to turn it off and what Separate Tiller Axis does
  (Off: the rudder steers up to 78 degrees; On: the rudder gets 3.5 degrees, the tiller axis 78).
- **Lights and states on the generic path**: the transponder mode, the speed units, the
  glideslope rows (while the FMA is muted or unread), standby STD, the roll and pitch controls
  connected (`C680SwitchMirror.RollDisconnect` / `PitchDisconnect`: either side's flag, since a pull lets go of
  the other seat's half), the EXT PWR AVAIL light (`L:SW_SOV_EXT_GEN_AVAIL`, out once the GPU connects), FADEC RESET L/R (`L:FADEC_EXT_RESET_L/R`, the fault lights; no CAS message), the
  emergency lights (`L:SW_SOV_SAFETY_LIGHTS_ON`, Emergency Lights and Passenger Signs panel) and, on MSFS 2024,
  each generator on line (2020's GEN controls already speak the line). A key only one simulator
  reads has no Ctrl+M row on the other (`C680ElectricalSources.IsShownIn`, [C680-37]).
- **FMA (the autopilot's modes)**: each change the PFD's flight mode annunciator shows is spoken in
  its words, only what changed: "LOC armed", then "LOC" when it captures; "ALTS armed", "ALTS",
  "ALT"; "VPATH" (VNAV's V reads with its slot); "GS armed", then "GS"; the autothrottle's modes by
  their own text ("SPD"); "CWS" and "CWS off". An armed mode that clears without capturing says
  "disarmed", an active one that goes blank "off". Changes inside 300 ms are one line ("LOC, GS
  armed"). The first reading, and the first after a reconnect, are silent. Non-interrupting; Ctrl+M
  row "FMA Changes". The Autopilot panel's "Flight Mode Annunciator" row and the top of the Ctrl+P
  window hold the whole FMA, one slot per line in the window ("Autothrottle: SPD", "Lateral: FMS,
  LOC armed", "Vertical: VPATH, ALTV armed", as the 757's window) and as sentences in the panel
  row. A press in the Ctrl+P window is confirmed once: the screen reader reads the button's new
  name ("AP: Engaged", "HDG: On"); the window marks the pressed row in MainForm's echo window
  (`SuppressUiEcho`, as the PMDG and MD-11 windows), and for a mode button the FMA leaves out, for
  3 s, only the part that repeats that mode by the button's name ("ROL" when HDG goes off, or
  another slot changing, still speaks). A mode picked in the panel's combo is the same: the screen
  reader reads the pick and the FMA adds only the rest (the definition's `HandleUIVariableSet` notes
  every set of a mode row). A hotkey press has no reader, so the FMA line confirms it. The window
  closed before the pressed button showed its new name (the aircraft takes about 1.5 s; flight of
  2026-12-11, AP pressed and the window closed at once): nothing read it, so on closing the window
  hands the press to `ConfirmUnreadPresses`. A mode the FMA speaks is said in full by the FMA line
  (`C680FmaAnnouncer.ForgetPress`); a row the echo window holds back (AP, YD, AT, a mode row with
  the FMA muted) is said by BA in the row's own words ("AP: Off") when it lands, until the
  3 s echo window ends and the row speaks for itself (`C680FocusedPress.Step`). As the MD-11
  confirms its window presses once they settle ([MD11-11]). AP (the AP button row, stock `AUTOPILOT MASTER`, also the disconnect), YD and the
  autothrottle's on/off ("Autothrottle: On", `L:SW_SOV_Autothrottle_Status`, which now speaks) are
  their own rows and never in the FMA line ([C680-20]).
- **Stall warning** (2026-12-11): BA says "Stall warning", interrupting, when either stick shaker
  starts, and "Stall warning off" once both have stopped (`AnnounceStallWarning`). The aircraft's
  own warning is its shakers and their sound: sound.xml plays "shaker" on
  `L:SW_SOV_HANDLING_STICKSHAKER_L`/`_R` and has no other stall aural; SovereignMfdPlugins.js sets
  them from its two stall-warning computers (on 2020 their output, on 2024 the SHAKER circuits they
  switch), which follow the SDK's `StallWarningPublisher` at 0.8: angle of attack at or above 80% of
  `STALL ALPHA` for 500 ms, airborne. The sim's own `STALL WARNING` is not it (it came on at alpha
  7.1 in the clean test at FL250, below the shakers' 8.1). Both L:vars are read on their own
  per-frame subscription (`HighFrequency`): the user's stall at FL170 had half a second of warning,
  which the 1 Hz batch misses; their panel rows read "--" until the first change. The Systems
  Test's Stall Warn result is only on the touchscreen's event bus (its Systems Test page shows it;
  the test runs on the ground) and does not gate the shakers. One Ctrl+M row "Stall Warning"
  (`C680_STALL_WARNING`, a pseudo row like the Gear's) mutes both lines; the shakers have no row of
  their own (VAR-9). The line is an immediate one, which MainForm's mute wrap lets through, so
  `AnnounceStallWarning` checks the row itself; the FBW A320 and the HS787 also have one row for it.
- **Autopilot mode buttons, in the windows** (Ctrl+P, Ctrl+A/H; the user's ask 2026-12-11, as the DA40's): with its
  row on, NAV, APR, BC and ALT read their modes from the FMA's slot texts, nothing else
  (`C680ModeButtons.StateFromFma`): NAV and BC the lateral mode, armed first ("FMS armed"); APR the lateral mode
  and the approach's vertical one ("LOC, GS armed", then "LOC, GS": the approach slot empties as GS captures, so the
  mode last seen armed while APR is on, `ApproachVertical`, tells its capture from another vertical mode; a window
  opened after the capture reads "LOC" until the next approach arms); NAV with APR on keeps its row's word; ALT the
  vertical mode it holds or captures ("ALTS"). Since 2026-12-15 ("the autopilot buttons should read their state:
  armed, on or off; look at approach for an example", the owner) every mode button says armed, on or off where the FMA
  has nothing more (`C680ModeButtons.Words`): HDG, VS and FLC "On", or "Armed" while the FMA shows them armed only;
  VNAV "Armed" while enabled (`L:WTAP_VNav_State` 2) and "On" while the FMA flies a VNAV mode (its V before the active
  vertical mode, "VPATH"), "Off", "Disabled"; with the FMA unread a mode that is on is "On". The panel's push buttons
  and the windows say the same words through one path (`RowStateWords`); an FMA change relabels the panel's buttons
  (`C680FmaMonitor.ReadingChanged`, `BaseAircraftDefinition.ControlStateChanged`), as a row's delivery does.
- **Latching push buttons are buttons** (2026-12-15, the owner: "if a button, a button. if a switch, a switch"): every
  cockpit push that stays in or out (the GMC 7200's eleven, XFR, CWS, both ENG FIRE, the standby MENU, BATT, AVN, ELEC,
  TRU, INTERIOR, Cabin Internet, APU BLEED AIR, MAX COOL, RUN/STOP, T/R EMER STOW, PITOT/STATIC, the anti-ice pushes,
  WING XFLOW, Windshield Fan, MIC, SEAT BELTS, PAX SAFETY, PRESS MODE, DUMP, BAG HEAT, AUX HYD PUMP, BOOST PUMP: 50,
  `C680Pushes`, each with its model node and push template, pinned by `C680PushesTests` and checked against the
  installed package) is a panel button `<row>_PUSH` in its row's place, named as the row. Its press sends the click's
  own code once ([C680-54]): a vendor push flips its L:var, ENG FIRE only with its cover open, Cabin Internet and AUX
  HYD PUMP toggle their circuit, a GMC button its stock toggle, RUN/STOP and DUMP per simulator. Its label is its row's
  state ("Left BATT: On", RUN/STOP from the running simulator's row); the press marks the row (`PanelPressEcho`), so
  the screen reader's read of the new name is the one voice, and a press that moves nothing says "<name> pressed"
  (`AwaitStateRowConfirmation`). The rows keep their keys: the First Officer, the hotkeys, the checklists and Ctrl+M
  set and mute them as before. The CVR headset clickspot is a switch in the model (`ASOBO_GT_Switch_Code`) and stays a
  combo, as every Switch_, knob and multi-position selector does. The per-control table:
  C680-FINDINGS/element-types-2026-12-15.md.
- **Autopilot mode buttons** read what the WT G3000 itself writes: HDG `AUTOPILOT HEADING LOCK`,
  NAV `L:WTAP_Garmin_Nav_Mode_On` and APR `L:WTAP_Garmin_Approach_Mode_On` (mode on, armed or
  active; a press toggles on the same flag), BC `AUTOPILOT BACKCOURSE HOLD`, ALT `AUTOPILOT
  ALTITUDE LOCK` (its row "Holding or capturing": on for ALT and for the ALTS/ALTV capture), VS `AUTOPILOT
  VERTICAL HOLD`, FLC `AUTOPILOT FLIGHT LEVEL CHANGE`, VNAV `L:WTAP_VNav_State` (Disabled, Off as
  after power-up, On), the glideslope or glidepath `AUTOPILOT GLIDESLOPE ARM` / `ACTIVE`. The old
  "Approach" row (`AUTOPILOT APPROACH ARM`) is gone: the G3000 never writes it, nor `APPROACH
  HOLD`, and `NAV1 LOCK` is also on for an approach's LOC. The cockpit's own NAV and APR lamps read
  those stock variables, so they can differ from the rows. While the FMA is read and "FMA Changes"
  is on, these mode rows (and VNAV and the glideslope rows) stay readable but do not announce: the
  FMA line is the one voice for modes (CORE-7), also the confirmation of a press ("HDG"). With "FMA
  Changes" off, or the FMA unreadable, they announce as before. AP, YD, FD and the autothrottle
  status always announce (`SkywardC680Definition.FmaModeRows`).
- Every panel switch announces its background changes as on other aircraft; the Ctrl+M monitor
  manager lists them all.
- **A press is confirmed once** ([C680-25]): a momentary button with no light or state of its own
  says "<name> pressed" (FADEC RESET, Baro STD, OXY TEST, IDENT …; the pitch trim buttons instead read the
  stabiliser back 1.5 s after the last press, "Trim 3.5 nose up"); one whose
  result another row speaks stays quiet while that row speaks (AT and the Autothrottle row, a starter
  and its light, VNAV, TO/GA and the FMA, AP Disconnect and the AP row, EXT PWR and its light, COM
  swap and 121.5 and the active frequency, a COURSE knob and the course, the aileron and rudder trim
  buttons and their trims, the standby knob and the baro or STD; with the standby's menu open the
  knob says "pressed", as the standby publishes its menu cursor nowhere), and the
  CVR buttons say "… done". A momentary button is a WinForms button, whose role the screen reader
  says, so no C680 button name ends in "Button" (2026-12-14; `C680ButtonStateTests`). A button whose
  cockpit logic gives it a state shows it in its label (`ShowsState`, `TryDescribeControlState`,
  relabelled on its rows' deliveries through `StateVariables`): COM n 121.5 "On" while COM n's active
  frequency is 121.500 MHz (`C680Commands.IsOnCom121`, the model's own light test), AT and AT
  Disconnect the autothrottle state, VNAV, Speed Units, EXT PWR, the STARTER buttons, STARTER DISENG
  (either starter), FADEC RESET, the master acknowledges and the fire and bottle pushes their lights.
  The label never changes how the press is confirmed. BUS TIE keeps its `StateVariable`. A typed field says the default "Type a value and press Enter to set",
  as on every aircraft; its units and range, and what a combo or switch does beyond its name, are in
  the hotkey guide's PANEL NOTES (`C680PanelHelpTests` checks every typed field is listed there).
- **The shared call-outs** work as on every aircraft, since the definition builds on the base
  variables ([C680-22]): "Airborne" / "On ground" (Ctrl+M "Ground State"; the Gear and Brakes
  panel's ground row is the same variable), the 1,000-foot and ground-speed call-outs, the landing
  rate and peak g read-outs, "Glideslope alive" / "lost" (NAV 1, which the G3000 tunes; Ctrl+M
  "Glideslope"), hand fly and visual guidance (its profile: Vref 110, the flare datum 4 ft above the
  wheels, read from the aircraft's files (docs/visual-guidance.md, "Reading the wheel offset"), and the
  glideslope bias 50 ft). The autopilot's own trimming is spoken like a
  pilot's, as on the other aircraft (DA40 excepted).
- **Trims, as the EIS TRIM gauge** ([C680-49], `C680Trim`): the stabilizer in tenths of a degree
  with the gauge's NU / ND side, "Trim 3.4 nose up", "Trim 0.0" (the gauge writes nose up as minus,
  Alt+E "TRIM: stabilizer -3.4"); the aileron and rudder in percent (their gauges have no number).
  On the ground each adds ", takeoff band" while inside the band the gauge paints green: the
  vendor's own checks (`SovereignMfdPlugins.js`, 1.0.7: `horizontalTrimTakeoff` 2 to 5.1 degrees
  nose up, `aileronTrimOk` |pct| <= 29.8, `rudderTrimOk` |pct| < 33), which also feed NO TAKEOFF.
  The Pitch Trim row is the base call-out's `MON_ElevatorTrim` (ELEVATOR TRIM POSITION; VAR-7),
  named "Pitch Trim". Output Shift+T and Ctrl+M "Elevator Trim" turn the call-out off. A typed pitch
  trim takes degrees nose up (minus for nose down, held to the 1.2 / 6.9 stops) and is confirmed
  once, "Pitch trim set to 3.4 nose up, takeoff band"; the stabiliser's travel there is not spoken
  again ([C680-44]). Measured 2026-12-07 on 2020: 50 % of travel = 3.45 degrees, EIS "-3.4".

## Hotkeys

`HotkeyGuides/Skyward_C680_Hotkeys.txt` is the full list. Beyond the house layout: P / Shift+P
read N1, N2 and the levers / temperatures (N1 and N2 as the MFD strip shows them, the corrected spools:
docs/citation680-variables.md; new actions on the output layout; E is not used, its
fuel flow is on F and Shift+F with the fuel, in pounds and kilograms per hour), Shift+D the top of
descent from the WT VNAV's `L:WTAP_VNav_Distance_To_TOD` with the time at the ground speed (the
VNAV page's figure, measured equal in cruise 2026-12-07; "not shown yet" while
`L:WTAP_VNav_Path_Available` is 0, when the page is blank), Shift+1 and
Shift+4 the V-speeds the PFD draws, read from the G3000's own V-speed settings on the MFD view
(`coherent-c680-mfd-agent.js` `speeds()`: per speed the user value, else the FMS value set when
Takeoff or Landing Data is accepted, as WT's `VSpeedBug`; labels and order from the groups). Never
the vendor's `L:SW_SOV_TOLD_*`: its TOLD calculator rewrites them on every recalculation, accepted
or not (2026-12-11: 101/108 read against the accepted 104/111). With none set: "not set" and the
panel's defaults scaled by weight, flagged as an estimate, the weight in the avionics' unit
(garminsdk `UnitsUserSettings` `unitsWeight`; pounds when not read). Shift+5 reads the PFD's own
low-speed bands (`coherent-c680-cas-agent.js` `speedBands()`, over the CAS monitor's PFD 1 socket,
[C680-4]): the PANEL.XML colour bands resolved against the PFD instrument pane's AoA data provider as
the tape does, "Low speed: amber N, red N" (the yellow and red tops); on the ground the PFD draws no
AoA band and BA says so; never an estimate. Shift+A/H/S/V say the target, then its FMA row from
`C680FmaReading` ("Heading bug 270 degrees. Lateral: FMS, LOC armed"; Shift+S the speed source and
the autothrottle row). Shift+2, 3, 6 the limits, B the crew seat's altimeter,
Shift+G the gear with its three positions, D the FMS distance and time, Ctrl+B sets all three
altimeters, both PFDs and the standby, from one entry, or standard from its Standard button (Alt+S, or `std`).

## Deliberate omissions (each a named decision, not an oversight)

- The cabin's own moving parts (passenger seat swivels and armrests, tables, galley and lavatory
  drawers and doors, the storage door, the cabin window shades) and the novelty clickspots: plain
  L:var toggles no pilot needs. The cockpit's are on the Cockpit Furniture panel since 2026-12-25.
- Pictures: the navigation and traffic maps, weather radar, charts, the PFD tapes and rose.
- The PAX cabin display; the stock MSFS 2024 EFB (the aircraft's own EFB is in scope).
- Copilot duplicates of yoke buttons that share one variable; camera and view clickspots.
- Not settable by event on this avionics, measured: the autopilot bank limit, the transponder
  mode (the touchscreen pages own them); the ADF frequency entry (BCD layout unverified); the
  next-waypoint ident (a string SimVar the app cannot register). The IAS/Mach units are no longer
  here: Speed Units (Autopilot panel, Ctrl+S Alt+U) flips them, on the ground and in flight
  (2026-12-10), and a typed speed in the other units is refused, never switched ([C680-15]).
- The autopilot BANK button: its model code is `AP_MAX_BANK_SET` over `AUTOPILOT MAX BANK ID`,
  and on the ground (flight director on) neither that, `AP_MAX_BANK_INC` nor the button's own
  input event moved the bank limit (2026-09-27). To be measured airborne before it is offered.
- The display reversion "buttons": lamp-only variables with no clickable and no reader.
- Output Ctrl+Shift+C (it opened the MFD touchscreen on its Checklist page): on MSFS 2020 MFD Home's Checklist
  reads "(disabled)" and PANEL.XML defines no checklist, so the page never opens; removed at the user's request
  2026-12-13. The checklists are the EFB's (Shift+T) and BA's own (Shift+C); the key stays the A380's live ECL.
- The standby instrument's EFB settings (backlight mode, units, overlays). Its configured speed
  and altitude limits read 0 unless the EFB sets them, so no limits row is shown.

### MSFS 2020 package gaps (recheck on every Skyward update)

What the MSFS 2020 package (1.0.7, October 2026) cannot do, BA hides there; where its cockpit acts
through other code, BA sends that code. Read from the package on 2026-12-06 (model files under
`SimObjects\Airplanes\cessna-citation-c680\`, Asobo templates under `fs-base-aircraft-common\ModelBehaviorDefs\Asobo\`).
The hidden ones are `C680ElectricalSources.Fs2024OnlyControls`; the rerouted ones are `C680Commands.Fs2020`.
When a new package ships, open each file named below and check the line, then update the code, this list
and its tests:

- **DUMP cover: hidden.** Why: its state is only `B:PRESSURIZATION_Dump_Cover` and the component-local
  `O:PRESSURIZATION_Dump_Cover_Position` (`Asobo\Generic\Complex\PushButton.xml:178-180`, `:264-285`; used from
  `model\SOV_Logic.xml:522-544`), unreachable from outside ([C680-28]). Check: whether `SOV_Logic.xml` gives the
  cover an L:var, or a `B:` read from MobiFlight answers on 2020.
- **DUMP push: rerouted, ungated.** Sends the template's `(A:PRESSURIZATION DUMP SWITCH, Bool) 0|1 != if{ (>K:PRESSURIZATION_PRESSURE_DUMP_SWITCH) }`
  (`Asobo\Common\Subtemplates\Pressurization_Subtemplates.xml:480`, `:511`). Check: the template still sends that
  event, and the cover is still unreachable (else restore the 2024 cover check).
- **ELT: rerouted.** Sends the template's position code and its `K:ELT_ON` / `K:ELT_OFF` send
  (`Asobo\Common\Subtemplates\Safety_Subtemplates.xml:415-422`, `:439`; `SOV_Logic.xml:3583-3593`). Check: whether
  the live probe confirmed ELT_ON/OFF act from MobiFlight (fallbacks `K:ELT_SET`, then `K:TOGGLE_ELT`), and whether
  the vendor still uses `ASOBO_SAFETY_Switch_ELT_Template`.
- **Cabin Internet: hidden.** The 2020 cockpit button toggles `CIRCUIT_ID ATG_4000_BROADBAND_UT580`
  (`SOV_Logic.xml:233-240`), a 2024 circuit name `systems.cfg` does not have (its Cabin Internet is `circuit.143`,
  line 264), so the cockpit button does nothing. Check: whether the button's `CIRCUIT_ID` or the systems.cfg changes.
- **Circuit breakers: the whole section hidden.** The 2020 model has no `SOV_Circuit_Breakers.xml`, its include is
  commented out (`model\C680_INT.xml:22`, `:33`), and `systems.cfg` `[ELECTRICAL]` has no `line.` entries. Check: whether
  the file ships and the include is live; then generate a 2020 table with `tools/c680-gen/gen-breakers.js`.
- **Anti-Skid Circuit row: circuit 40 on 2020.** `systems.cfg` line 143 `circuit.40` `Anti_skid`, bus 12 L_EMER
  (its 126 is `Weather_off`, line 238). Check: the index is still 40 (`C680ElectricalSources.AntiSkidCircuit`).
- **MSFS 2024: the Anti-Skid row reads circuit 275.** PR 233 recorded 126; the 2024 `systems.cfg` (package 1.0.7,
  read 2026-12-23) names circuit 126 `ENG_AI_TEMP_SENSOR_TD001` and circuit 275 `ANTI_SKID_CONTROLLER_UT002`, as the vendor's
  2024 circuit table in `SovereignMfdPlugins.js` does.
- **Trim takeoff bands and stops (both sims; `C680Trim`, [C680-49]).** The vendor's checks in `SovereignMfdPlugins.js`:
  `horizontalTrimTakeoff` (`elevator_trim_angle` 2 to 5.1), `aileronTrimOk` (|AILERON_TRIM_POS| <= 29.8),
  `rudderTrimOk` (|RUDDER_TRIM_POS| < 33); the stops `elevator_trim_up_limit` 6.9 and `elevator_trim_down_limit` 1.2 in
  `flight_model.cfg`. Check: the same numbers in both files (search the names above), on each sim's package.
- **Earlier 2020 differences** (each kept in its own place, check them the same way): the `B:` input events that do
  nothing from MobiFlight and the K:/L: code sent instead ("What the aircraft is", [C680-21]); the controls that read
  another variable, and the Electrical and APU rows (`C680ElectricalSources.Switches`, `.Electrical`, `.Apu`, [C680-18]);
  STBY PWR's closed loop (`C680StandbyPower`); the AUX HYD PUMP's circuit 81 and both PFD courses on
  `ActiveNavSource:1` (citation680-variables.md, the AUX HYD PUMP and Course knobs rows).

- **Landing elevation row: from the avionics.** `PRESSURIZATION LANDING ELEVATION` is unknown to both simulators for
  this aircraft: SimConnect answers NAME_UNRECOGNIZED (2020 measured 2026-12-16, 2024 2026-12-23). The vendor keeps the
  value in its own avionics settings (`cabinAltitudeMode`, "FMS" by default; `cabinLandingAltitude`, -9999 unset). The
  row `C680_LDG_ELEV` is derived from those two over the MFD's avionics bus (`TryLandingElevationDisplay`), in the words
  of the First Officer's Descent read-back; its first read asks the MFD and shows "not yet read".

## First Officer reads (2026-12-16)

What the First Officer's read-backs and tests (docs/first-officer.md, FOC-8 and FOC-9) read beside the SimConnect rows,
each from data the definition already holds:

- **The CAS** (`SkywardC680Definition.CasTextsNow`): the shown messages from the CAS monitor, null while it does not read.
  CABIN DOOR OPEN (the door; a door closed before the batteries came on also shows it, as the vendor's checklist says),
  P/S COLD L-R-STBY (clears about 0.25 s after both pitot buttons go on, back about 2 s after they go off), AP FAIL
  (the autopilot's own 15 s self-test after power-up; the autopilot still engages with it posted).
- **The MFD's avionics bus** (`AvionicsBusValue`, the MFD agent's `bus()`): cached values on the WT event bus, read
  over the one MFD socket about once a second while asked for. `trafficOperatingMode` ("Auto" is TA/RA),
  `cabinAltitudeMode`, `cabinLandingAltitude`. No L:var or simvar holds the traffic or radar mode (searched the package
  and WT G3000, 2026-12-16).
- **A touchscreen for the System Tests** (`WithTouchscreenAsync`, `C680SystemTests`): the touchscreen window's socket
  when one holds that touchscreen, else a client of its own for the run ([C680-4]). The page and its state words are
  the vendor's (SovereignGtcPlugins.js); its buttons press like the window's. Every test takes one press and ends by
  itself (owner, 2026-12-16): the runner waits for its button, the page's Status and the test L:vars
  (`L:SW_SOV_TEST_*`, read in the touchscreen's view) to stop saying it runs, reads PASS or FAIL off the page, and
  never presses a test again; past 60 seconds it says "did not finish".
- **The vendor's figures** (`C680VendorLimits`): the hydraulic quantity range (120 to 700 cubic inches) and the oxygen
  table, read from the installed `checklists.json` normal list. The oxygen gauges read psi in BA (the L:vars hold
  pascals); the table is a full-bottle servicing table (953 psi read at 81 °F against its 1850).

## Development notes

- Verify a write by reading it back through a Coherent view, not the SimConnect MCP's
  calculator results: after K-events the MCP's reads came back stale or garbage (the pitch trim
  read 0 % while Coherent showed 100 %), and its execute mode silently drops writes.
- Names come from the package XML (`docs/citation680-variables.md` has the one-liner);
  values are read through a Coherent view (`tools/coherent-eval.ps1 -Title WTG3000_MFD
  -ExprFile …`) or SimConnect data definitions — never through the MCP's MobiFlight list,
  which GSX crowds out, and never through a long run of MCP calculator reads, whose per-client
  registration cap makes every new expression return 0 mid-session.
- `tools/c680-gen/gen-breakers.js` regenerates `C680BreakerTable.cs`;
  `tools/c680-gen/enumerate-controls.js` prints every interaction node the model declares, and
  `C680InteractionSurfaceTests` checks that each is either a control or a named omission.
- The agents: `coherent-gtc-agent.js` (touchscreens), `coherent-c680-cas-agent.js` (PFD CAS),
  `coherent-c680-mfd-agent.js` (the FMA, engine strip, panes and destination),
  `coherent-c680-efb-agent.js` (EFB). All ES5; the first three are installed by
  `CoherentDisplayClient`, the EFB agent by `CoherentPmdgEfbClient.ForC680()`. No Community
  package, no sim restart.
- **The FMA** ([C680-4], [C680-20]): the WT autopilot runs on the MFD view, and the agent's `fma()` reads
  `wtg3000-mfd` → `.fsInstrument.autopilot.fmaData.get()` plus the bus cache
  (`g3000_at_fma_data`, `vnav_path_mode`, `cws_active`), returning each mode by the NAME the page's
  enum gives it (`msfssdk.APLateralModes`, `APVerticalModes`, `APAltitudeModes`, `VNavPathMode`,
  `garminsdk.FmaVNavState`; a number no enum names comes back "#n"), as "key=value" rows with a
  random session id per install. It is the agent's `scrape()`, so the MFD client polls it every
  250 ms from the moment the C680 is selected; the engine strip is `eis()`, read on demand. The
  slot texts follow the Sovereign PFD plugin's FMA (`SovereignPfdPlugins.js`, WT's `Fma` with CWS
  added): `C680FmaText`. Its abbreviation table (GPSS FMS, ROLL ROL, LEVEL LVL, HEADING HDG,
  PITCH PIT, vendor 898 PIT / 899 ROL) is the one hard-coded part: the mapping lives only as
  methods of the PFD's FMA component, unreachable from any page global. Unreadable (another WT
  version, a reload): nothing is spoken and the reason is logged once. MSFS 2024 is not measured.
  Pinned by `C680FmaTests` and `tools/c680-efb-test/mfd-fma.test.js`. While BA flies the C680,
  `tools/coherent-eval.ps1` cannot attach to the MFD (its one socket is BA's).
- **GTC agent rules that must not regress** (all measured 2026-09-15):
  - Liveness is per `.gtc-view`: skip `hidden`, `occlude-hidden` and any `-close-…animation`
    class, AND every view but the topmost live popup when one is open (overlay-stack popups above
    main-stack ones, last in the DOM on top). Audio & Radios slides over PFD Home without marking
    Home at all, so class checks alone are not enough. Rect checks are useless: the slid-away
    page keeps a 480-px rect at x = -480.
  - Labels and text rows are built from TEXT NODES, not leaf elements — "4000<span>FT</span>"
    lost its number and "EGNX" "-" "EKCH" (adjacent text nodes) needs joining with no separator,
    while "Wind REQ<br>ALT" keeps its space.
  - A flight-plan leg is one row, ending "(menu)" when it has boxes; the context-menu key lists
    "Altitude: at or above 810 feet" and "Speed and angle: climb" ("none" when empty) and presses
    the chosen box by the leg's label (`A.legBoxes` / `A.legBox`). The boxes' touch buttons have
    no text, so they are named from the leg's own summary. The menu's first item is selected
    100 ms after it opens (`MenuFocusDelayMs`): NVDA drops a focus event raised in the same instant
    as the menu opens, so selecting it at once (or one message later) opened the menu silently;
    20 to 100 ms later NVDA reads it every time (NVDA's input/output log, 2026-12-03).
  - The bottom bar's Enter (WT's `enter-button`, relabelled by some pages) is listed with the
    page's own buttons, never in the bottom bar, so a lookup is confirmed in the
    list it was typed in, not in the Bars stop (2026-12-03).
  - The row under the cursor is spoken whenever it changes, also within a moment of a press,
    unless it reads exactly as the press's read-back (`C680GtcRows.CursorRowChange`). A 1.5 s
    silence after every press hid an ACARS request's "Ready for Import" (2026-12-03). Backspace
    on an entry field speaks the removed letter, then the field (queued behind the letter).
  - The meaning of the altitude display comes from the WT G3000 v2 source
    (`FlightPlanLegData.isAltitudeCyan` / `altDescDisplay`): cyan = designated, `-unused` = no
    constraint (a number there is the VNAV prediction). Do not guess colours from other Garmins.
  - State (measured in flight 2026-09-15): `touch-button-set-value` is a CHOICE and a
    `touch-button-toggle` whose text is a state word (On / Off / Normal / Auto / Standby) behaves as
    one — both read ", selected" when `toggle-status-bar-on`, nothing otherwise; only a real toggle
    reads ", on" / ", off". Never render "On, on". Twin toggles (same classes) under a group
    title with exactly one lit are one choice too (Timer "Count: Up | Down", 2026-12-03); TAWS
    Inhibit / GPWS Inhibit are untitled twins and stay on/off.
  - The knob label's ↕ (the only arrow the WT GTC uses) reads "swap": hold to swap active and
    standby. Other arrows are dropped.
  - A popup that sets no title leaves the title bar `empty-title`: the Airport / Waypoint
    Identifier Lookup's title is the `.wpt-dialog-input-label` it opened with (the label then
    names the match). An entry field's `.cursor-input-slots` read as one value ("EGLL").
  - A group title is ONLY a `<label>` or a class ending in `title`, placed BEFORE the group's first
    button. "-label" classes are value captions (Landing Data's "Landing Weight" after its buttons,
    Weight and Fuel's `wf-label-value-row`) and named unrelated buttons when they were accepted.
  - Text rows (2026-12-03, from Takeoff Data and Weight and Fuel live): a caption (class `label`,
    or ending `-label`, `-title`, `-name`) followed by a sibling value (`data`, `value`, ending
    `-value`, no button) is one row, "V1: 100 KT". A `-title` with no value over siblings holding
    such pairs is one row, "Takeoff Field Length: Available 12008 FT, Required 2763 FT". A row with
    an operator (`@ = + – -`) is read whole, buttons by label: "Passengers 8 at WT Each 210 LB
    equals 1680 LB". These rows are never joined to others at the same height. A `.gtc-panel` and
    the element beside it are read as columns, left first, so Takeoff Data's airport column no
    longer shares rows with the V-speeds. A number element followed by its unit element joins with
    a space ("12008 FT").
  - The "first button names the rest" rule applies only to a button that is a bare value or a
    generic word (`BARE_VALUE`: "117 KT", "1000 NM", "Settings") — MFD Home lays out its directory
    buttons four to a row, and "Map Settings: TAWS" was the result without that gate.
  - `press(label)` matches the spoken label first, then the button's own text (`base`), so a
    caller naming "Aircraft Systems" or a keyboard key survives any decoration.
  - Marks left on page elements (`__msfsbaGroupTitle`, `__msfsbaPair`) are stamped from a RANDOM
    start per install: they outlive a re-installed agent, and counting from 1 again collides with
    the old marks and hides content (see the EFB rule below).
- **EFB agent rules that must not regress**:
  - Checklists has its own reader over ONE `.cl-checklist-group`; never run the whole-page walk
    there (every category is pre-rendered: Abnormal ~9,800 elements, Emergency ~9,300). A read
    costs ~20 ms.
  - Reading order is by column: a container whose children include two tall blocks side by side
    is a column container (absolutely placed children count only at >= 180 x 150 px, so the
    Access door panels stay spatial); the key is the column's LEFT EDGE, not its DOM index.
  - Icon-only buttons are named from `data-tip` / `title` / `aria-label` — the Home cover
    alerts' Remove and Dismiss buttons have nothing else.
  - A paragraph with inline highlights is read whole, in markup order, or the highlights sort
    onto their own lines and leave holes in the sentence.
  - The agent speaks the shared EFB contract (`scrape()` → `{ok, page, elements}`,
    `clickElement(idx)`, `setValue(idx, text)`), read by `CoherentPmdgEfbClient.ForC680()` and
    rendered by `FbwEfbForm`. A control's idx is stamped on its element once, so a press reaches
    the control the pilot pressed, or none when it has gone, never whatever now sits at that list
    position (a removed cover's alert shifts every line below it).
  - Greyed-out controls are read from the vendor's own marks (`disabled`, the cards'
    `ground-service-disabled` / `access-panel-disabled`, the terminals' pointer-events:none, all
    set by `_applyGroundOpsState` whenever the aircraft is airborne or above 2 kt) and refused.
  - A value the EFB takes on a keypad is found by structure, never by a list of ids: a `<button>`
    whose only child is a span with an id ending `-value` (`payload-13-value`, `simbrief-id-value`,
    `cpdlc-key-value`, `siai-key-value`). It reads as an Enter-only text box named by the nearest
    title or label around it, with its unit; Enter runs `A.typeInto`: press the button, type on the
    keypad it opened, press its confirm button. A button that opens no keypad is marked and reads as a
    button again. A placeholder ("Insert Key here", "------") reads as an empty box.
  - Everything a sighted pilot can press is offered (the comparison pass over every click binding in
    EFB.js, 2026-12-03): checklist steps (`setupChecklistItems`: a step, a `.checklist-item-group`
    with its continuations, a `.checklist-memory-group` as one) and the cabin seats
    (`.cabin-switch[data-title]`, "active" while occupied) are check boxes toggled by `click()`; the
    FUEL QTY figures (`setupFuelQtyPanel`) are keypad text boxes like the value buttons; the settings
    slider is a range driven by `A.slide`, which presses, moves and releases while reading the EFB's
    own percentage, so the thumb's size is never needed; an icon-only button with no tip is named by
    its id's last word (Sim Rate "decrease" / "increase"). Left out on purpose (C680-15, pictures):
    the Home map and its zoom buttons, the Navigraph chart viewer and its chart list, pins, zoom,
    panning, search keyboard and dark-mode toggle.
  - A setting's choices (`.settings-selector-btn`) are one `radiogroup` element (FPD-14): the window
    posts only the choice the pilot stops on, and `setValue` presses that choice's button by label.
  - A keypad popup's entry is one Enter-only text box (`commit: "enter"`): `A.typeEntry` checks
    every character has a key before pressing any, presses Clear, then the keys (the string
    keyboard's CAPS to match each letter's case), and the next reads carry "… reads 4711" as an
    alert for six seconds so the typed value is spoken once.
  - `scrapeId` starts at a RANDOM value per install. Ownership marks are expando properties on
    page elements and survive a re-install; counting from 0 made read N of a new install match
    read N of the old one, and the whole Payload weight table vanished.
  - Checklist text comes from `textContent` (a header can be SVG message boxes), severity from
    `cl-cas-{warning,caution,advisory}` with `-pfd` (the PFD's own annunciation) and `-clr`
    variants — all 354 checklists were read through the agent in 62 ms with no unknown block
    kinds. `A.readChecklist(id)` reads any one without scrolling, for audits.
- **Output D (destination distance)** ([C680-12]): the avionics' own distance to go,
  `L:WT_LNavData_Destination_Distance` (the nav bar's DTG; the missed approach left out), read by
  `coherent-c680-mfd-agent.js` `dest()` with the plan, the destination ident and the active leg from the
  live FMS on the MFD view (`wtg3000-mfd` element → `.fms`). A sum of the legs counted the missed
  approach and its hold (2026-12-13). The time is `GPS ETE`, which does track the
  destination. `C680Destination.Compose` builds the sentence and never invents a distance. D says
  the destination only; the next waypoint is Ctrl+W's (user, 2026-12-03). Whether there is a plan
  is the FMS's own `hasPrimaryFlightPlan()` in the same reply (`C680Destination.HasPlan`), for D and
  for the PFD readout's "Course, FMS: no active flight plan"; the stock `GPS IS ACTIVE FLIGHT PLAN`
  read 0 with a plan loaded over ACARS and flown on LNAV (live 2026-12-10), so it is no longer read
  and its "Flight Plan" row is gone.
- **Output Ctrl+W (next waypoint)**: `GpsWaypointSequencer.ComposeReadout`, as on the DA40. Distance,
  bearing and time come from SimConnect's standing GPS frame (`LastGpsWaypoint`); the name is the
  FMS's active leg from the same `dest()` reply (`C680Destination.ActiveLegName`), with the stock GPS
  idents as fallback. Bearing on the G3000 not yet checked live.
- **MFD agent (synoptics and strip) rules**: the synoptic diagrams are unclassed SVG tspans, so
  they are read by GROUP ID (`L-GEN-OUTPUT`, `L-AVN-BUS`, `LEFT-BOOST-PUMP`,
  `FUEL-TRANSFER-VALVE`, `Frame 6`…) and colour (green `#00BF4A` = powered / running / open,
  white = off / closed; a valve's one visible line is green when open). Only the two engine
  generators have a GEN OFF box. The checklist pane is `.checklist-pane-item` (label, dot leader,
  action, complete icon, `-selected`). In the strip, HYDRAULICS values are spans with children and
  ELECTRICAL labels sit between their left and right values: both are read by class, not position.
- **Walking the touchscreens in flight** (2026-09-15, owner-authorised): never press a choice
  button (`touch-button-set-value`, state-word toggles), a pane selector (Map / Traffic / Weather,
  the synoptics), a test (Engine Fire, Smoke Detect, Overspeed, HF1/HF2), or Nav Source /
  Bearing; revert a relabelled button by its POSITION, not its label; never press inside a popup
  (most are selection lists). The first attempt broke each of these rules once — the PFD map mode,
  map orientation, Nav Source and both bearing pointers were changed and put back, and the
  system tests ran.
