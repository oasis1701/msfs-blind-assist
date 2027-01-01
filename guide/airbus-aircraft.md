---
title: "Airbus Aircraft"
---

<div class="guide-part" markdown="1">

Chapter 1 of 2 in [Part 8: Aircraft Guides](index.md#part-7-aircraft-guides) of the MSFS Blind Assist user guide.

</div>

<nav class="chapter-toc" aria-labelledby="in-this-chapter" markdown="1">

<p id="in-this-chapter"><strong>In this chapter:</strong></p>

- [FlyByWire A320neo (A32NX)](#airbus-a32nx)
- [Fenix A320 CEO](#airbus-fenix)
- [FlyByWire A380X](#airbus-a380)
- [Headwind A330-900neo](#airbus-a330)
- [iniBuilds A350](#airbus-a350)

</nav>

BA supports five Airbus aircraft: the FlyByWire A320neo (often called the A32NX), the Fenix A320 CEO, the FlyByWire A380X, the Headwind A330-900neo and the iniBuilds A350. Three of them come from the same family of code. The Headwind A330 is built on top of the FlyByWire A320, and the A380X is made by the same FlyByWire team, so once you have learned one of these three, the others will feel familiar. The Fenix is a separate product with its own way of working, and BA treats it differently in a few places. The iniBuilds A350 is separate too, but BA gives it the A380's panel names, windows and keys.

A few things are true of all five:

- BA does not switch profiles by itself: choose the aircraft from the Aircraft menu before you fly (see [Choosing Your Aircraft](getting-started.md#gs-aircraft)).
- They all need the free MobiFlight WASM module to operate switches and knobs (see [What You Need](getting-started.md#gs-requirements)).
- The FCU windows work as described in [Autopilot Windows](takeoff-climb-and-cruise.md#autopilot-windows); this chapter covers the Airbus details.
- On the A32NX, the Headwind A330 and the Fenix, the MCDU line select keys are Ctrl+1 to Ctrl+6 (left) and Alt+1 to Alt+6 (right), or F1 to F12 with the alternate setting in [FMC Settings](planning-your-flight.md#planning-fmc-settings). The A380's and the A350's MFDs have no line select keys; you arrow to a line and press Enter instead (see their sections).
- Output Ctrl+M opens the aircraft's [Monitor Manager](core-concepts.md#monitor-manager).

## FlyByWire A320neo (A32NX) {#airbus-a32nx}

The FlyByWire A32NX is a free, highly detailed A320neo, and it is the most complete Airbus in BA. Almost every switch in the cockpit is reachable from the panels, the MCDU is fully readable, the flyPad tablet is a browsable document, and you can even answer ATC datalink messages.

### Before you fly {#before-you-fly}

You need:

- The FlyByWire A32NX, installed with the FlyByWire Installer.
- The MobiFlight WASM module in your Community folder.
- A screen reader.

You do not need SimBridge (FlyByWire's companion program) for normal flying. BA reads the MCDU straight from the aircraft's own display. SimBridge is only used for MCDU printouts, and as a backup if BA cannot reach the display directly. You do not need Developer Mode or any Community-folder add-on from BA.

The aircraft's displays must be powered (battery on, or a powered preset loaded) before there is anything to read.

### How the panels are organised {#how-the-panels-are-organised}

Press Ctrl+1 to reach the Sections list and Ctrl+2 to reach the Panels list. The A32NX has four sections.

**Overhead** holds the overhead panel, in this order:

- **ELEC**: batteries 1 and 2, external power (and whether it is available), generators 1 and 2, APU generator, bus tie, AC essential feed, IDG disconnects, commercial and galley power, and the emergency generator controls.
- **ADIRS**: the three IR mode selectors (Off, Nav, Att), and the IR and ADR pushbuttons.
- **APU**: APU master switch, APU start, and the auto-extinguish test and reset.
- **Oxygen**: crew supply, passenger masks, the passenger oxygen light and the timer reset.
- **Fire**: guards and handles for both engines and the APU, the fire tests, and the agent discharge buttons.
- **Hydraulics**: engine and electric pumps with their fault lights, the PTU, the blue pump override, leak measurement valves and the RAT manual deploy.
- **Fuel**: the mode selector, the six tank pumps and the crossfeed.
- **Air Conditioning**: cockpit, forward cabin and aft cabin temperatures (type a value in degrees Celsius, 18 to 30), and hot air.
- **Bleed**: APU bleed, engine bleeds, cross bleed, pack flow, packs 1 and 2 and ram air.
- **Pressurization**: mode, manual cabin vertical speed, ditching and landing elevation.
- **Ventilation**, **Anti Ice** (wing, both engines, probe and window heat), **Wipers**, **Signs** (seat belts, no smoking, emergency exit lights).
- **Interior Lighting** (annunciator lights, dome, and flood and integral brightness levels from 0 to 100) and **Exterior Lighting** (nose, landing, strobe, beacon, wing, nav and logo, runway turn-off, plus "all landing lights on" and "all off").
- **Calls**, **GPWS**, **Flight Control Computers** (ELACs, SECs, FACs and rudder trim), **Cockpit** (cockpit door, door video, armrests, third occupant seat), **Evacuation**, **Cargo Smoke**, **Recorder and Misc**, and **Engine Start** (the FADEC ground power switches).

**Glareshield** holds:

- **FCU**: heading, speed, altitude and vertical speed values with their push and pull knobs, LOC, APPR, Expedite, autopilots 1 and 2, autothrust, the red AP disconnect, SPD/MACH and the TRK/FPA toggle.
- **EFIS Captain** and **EFIS First Officer**: ND mode and range, navaid selectors, the ILS button, the flight director, the altimeter (value, inHg/hPa unit, push and pull for QNH and standard), and the map filters (constraints, waypoints, VOR/DME, NDB, airports).
- **Warnings**: the master warning and master caution acknowledge buttons for both sides.

**Instrument** holds the main instrument panel:

- **Gear**, **Autobrake** (DIS, LO, MED, MAX, plus the brake fan), **ISIS**, **Source Switching** and **Clock** (chronometer start and stop, reset, and elapsed time).
- **PFD**, **ND**, **ISIS**, **System Display** and **Status**, which are mostly read-only status displays. This is where you read the flight instruments; see "Special windows" below.

**Pedestal** holds:

- **Flight Controls** (spoilers armed status, speed brake handle, flaps), **Speed Brake** (a combo, arm and disarm, retract, full, and a fine control), **Parking Brake**, **Engines** (engine mode selector and both engine masters), and **Thrust Levers** (set all levers, or each lever, to a detent).
- **ECAM Control Panel**: every page key (ENG, APU, BLEED, COND, ELEC, HYD, FUEL, PRESS, DOOR, BRAKES, FLT CTL), ALL, STS, RCL, T.O. CONF, EMER CANC and both CLR keys.
- **Weather Radar**, **Transponder** (mode, ATC system, altitude reporting, squawk, ident, TCAS mode and display, and the ATC message acknowledge) and **RMP**.

The **RMP** panel is where you tune the COM radios. For COM 1, 2 and 3 there is a **Standby Frequency** field, an **Active Frequency** field and an **XFER** (swap) button, followed by the RMP power and mode switches. Type a frequency such as 121.500 and press Enter. BA then announces the result, for example *"COM 1 active 121.500"*, and after a swap you hear both the new active and the new standby frequency.

There is no Doors or Ground Services panel on the A32NX. Door states are announced automatically as they change (*"Forward Left Door open"*, for example), and ground services such as the jet bridge, stairs, catering and fuel truck are handled on the flyPad's Ground page.

### Autopilot / FCU windows {#autopilot-fcu-windows}

In Input mode, each of these opens a small window with a value box, the knob's push and pull buttons, and the relevant mode toggle. Type a value in the box and press Enter, and BA confirms the value it sent, for example *"FCU heading 270, selected"*. In the altimeter window (Ctrl+B), Enter applies only from the value box; choosing a mode or a unit in its lists applies at once.

<div class="table-wrap" markdown="1">

| Key | Window |
|---|---|
| Input Ctrl+S | Speed: 100 to 399 knots or Mach 0.10 to 0.99, Speed Push (managed), Speed Pull (selected), SPD / MACH toggle |
| Input Ctrl+H | Heading: 0 to 360, Heading Push and Pull, HDG·V/S / TRK·FPA toggle |
| Input Ctrl+A | Altitude: 100 to 49,000 feet, Altitude Push (managed) and Pull (selected), Increment 100 and Increment 1000 |
| Input Ctrl+V | Vertical speed (plus or minus 6000 feet per minute) or flight path angle (plus or minus 9.9 degrees), V/S Pull (engage), V/S Push (level off) |
| Input Ctrl+P | Autopilot panel: AP 1, AP 2, LOC, APPR, EXPED, A/THR, AP disconnect, A/THR disconnect, and a Flight Director status line |
| Input Ctrl+B | Altimeter: Mode (QNH or STD), Unit (hPa or inHg), and one value that sets both sides |

</div>

The buttons in the Autopilot panel always show their live state, for example "AP 1 (on)" or "LOC (off)". The A/THR button says whether autothrust is Disengaged, Armed or Active. The altimeter window confirms with *"Altimeter set to 1013 hectopascals, both sides"*.

The engage shortcuts, the push and pull keys and the Output Shift+H, Shift+S, Shift+A and Shift+V readouts are described in [Autopilot Windows](takeoff-climb-and-cruise.md#autopilot-windows). Turning an FCU knob on hardware or in the cockpit speaks the new value as it settles.

### MCDU {#mcdu}

Open the MCDU with Input Shift+M. The window shows the screen as a list, one line at a time. It is the Captain's MCDU. The aircraft draws both MCDU screens from one instrument, so there is no separate First Officer MCDU to switch to.

To read and move around:

- Up and Down arrow read the screen line by line. Labels and values keep their left, centre and right positions, so on a braille display the right-hand values line up in one column.
- Green text (usually the active choice, or a value the FMS has accepted) is marked with a star in front of the value, so "\*10.2/0213" means that value is shown in green.
- PageUp and PageDown scroll (the flight plan, and runway lists on the departure and arrival pages). Left and Right arrow move between pages of a multi-page form such as PERF when the display list has focus. Alt+Left and Alt+Right do the same from anywhere in the window, and Alt+Up and Alt+Down scroll.

To type into the scratchpad:

1. Press Alt+S to jump to the scratchpad input field.
2. Type your entry, for example a waypoint name or a cruise level.
3. Press Enter. BA sends it to the MCDU scratchpad.
4. Press Alt+Home to return to the display, arrow to the line you want, and press its line select key.

Backspace clears the scratchpad.

The line select keys are Ctrl+1 to Ctrl+6 for the left side and Alt+1 to Alt+6 for the right side (or F1 to F12 with the alternate setting). The page keys are all on Alt:

<div class="table-wrap" markdown="1">

| Key | Page | Key | Page |
|---|---|---|---|
| Alt+I | INIT | Alt+U | FUEL PRED |
| Alt+D | DIR | Alt+K | ATC COM |
| Alt+P | PROG | Alt+M | MCDU MENU |
| Alt+F | F-PLN | Alt+A | AIRPORT |
| Alt+E | PERF | Alt+T | DATA |
| Alt+R | RAD NAV | Alt+O | OVFLY |
| Alt+Shift+F | SEC F-PLN | Alt+C | CLR |

</div>

What you hear: the page title when the page changes, and the scratchpad when a message appears there, such as an FMS warning. Once you have opened the MCDU window, it keeps reading out FMS messages such as DEST EFOB BELOW MIN even after you close it, but a closed window does not announce page changes. If SimBridge is running, printouts are read too, starting with *"Printer:"*. The window's status line says "MCDU: Connected" or "MCDU: Disconnected".

### EFB {#efb}

The FlyByWire flyPad opens with Input Shift+T, in a window called "A320 flyPad EFB", and works as described in [Aircraft EFBs](planning-your-flight.md#aircraft-efb). The current page is shown as "(current page)" in the navigation, and selected Ground tabs and options read "(selected)". The flyPad is the same on the A32NX, the Headwind A330 and the A380X. Some highlights:

- **Dashboard**: your flight, weather, and SimBrief import (set your SimBrief username in the flyPad Settings first; see [SimBrief](planning-your-flight.md#simbrief)).
- **Ground**: Services (doors, jet bridge, stairs, GPU, baggage, catering, fuel truck), Fuel and Payload. Each door tile carries the door's real name and says whether it is active. Wheel chocks and safety cones read as status lines, "placed" or "not placed". They are information only: the aircraft places them itself.
- **Payload** and **Fuel**: BA rebuilds these pages as readable lines and fields. Each payload field tells you the current and maximum values and the unit, and the refuel target is offered both as a slider and as a number field.
- **Settings**: each setting reads its name followed by its choices, with the selected one marked. The "US Units" setting switches BA's own weight readouts (gross weight and fuel) between pounds and kilograms, so what you hear matches the aircraft.
- **Performance**: the Top of Descent and Temperature Correction tabs read one box after another (Ground Speed, Data and Result; Airfield Data, Published Altitudes and Results), and every field says what it is. On Top of Descent, the buttons that tie a field to the aircraft carry the field's name: *"Current Altitude: SYNC"* reads *"Current Altitude: DESYNC"* while the field follows the aircraft, and *"Angle: Clear"* empties the angle. The result is one sentence, such as *"Start your descent about 100 NM before target"*; a temperature correction gives one line per altitude, such as *"Published 3000, Corrected 3130"*. The A32NX's Takeoff and Landing calculators have not had this treatment yet.
- **Errors and warnings**: the flyPad shows many messages as pop-ups that vanish after a second or a few seconds, such as *"Beyond Takeoff Weight Limit - Max 19943 lb"* when a takeoff calculation fails. BA speaks each one as it appears, starting with "Error:" or "Warning:". An error also stays at the top of the page with a **Dismiss** button after it that names the error, until you press that button or press the control that caused it again (for example, Calculate after you correct a value). An error that arrives a while after your press, such as a failed SimBrief download, goes only when you press Dismiss. Warnings and other notices are spoken once and are not kept. Errors written into a page, such as two throttle detents overlapping on the throttle calibration page, are spoken and listed the same way, and they go away by themselves when you fix the problem.

<div class="callout note" role="note" markdown="1">

**Note:** The flyPad's Pushback tab has not been specially adapted for screen readers, so its controls may be hard to use. For pushback we recommend GSX; see [Gates, GSX and Docking](gates-gsx-and-docking.md).

</div>

### Special windows {#special-windows}

**DCDU (datalink): Input Ctrl+Shift+D.** The DCDU is the small screen below the glareshield where controller-pilot datalink (CPDLC) messages arrive. On the A32NX it is the only place you can answer them; the MCDU only shows the message history.

Before it will work, you need a datalink connection:

1. In the flyPad Settings, choose an ACARS provider: Hoppie, SayIntentions or BeyondATC.
2. On the MCDU, go to the ATC COM pages (Alt+K) and log on to ATC. The NOTIFY key needs the ATC flight number, the ATC centre, and a FROM/TO on the INIT page.

In the DCDU window, each soft key appears as a line starting with its key number, with an arrow showing the side. "1 &lt;STBY" is left key 1, and a line ending "RECALL&gt;" is a right key. The keys use the same chords as the MCDU: Ctrl+1 and Ctrl+2 for the left keys, Alt+1 and Alt+2 for the right keys (or F1, F2, F7 and F8 in alternate mode). Long messages are split into the unit's own lines, exactly as a sighted pilot sees them.

Answering is a two-step process, just like the real unit:

1. Read the message to the end. PageDown moves to the next page of a long message, PageUp goes back.
2. Press the answer key, for example Alt+2 for WILCO. The keys change to CANCEL and SEND.
3. Press Alt+2 again to send.
4. After sending, right key 2 becomes CLOSE, which dismisses the message.

Ctrl+PageUp and Ctrl+PageDown move to older and newer messages. F5 refreshes and Escape closes.

On a long message, the answer keys stay inactive until you have paged to the end. If you press one too early, you hear for example *"WILCO not available yet. Page 1 of 2. Press page down to read on."* If a key still will not work after you have read to the end, you may hear *"WILCO not available. The message may still be transmitting."* If the window cannot reach the DCDU it shows "DCDU unavailable. Retrying...".

**E/WD window: Output Alt+E.** This opens the engine and warning display as a window: the thrust rating and limit, each engine's N1, EGT, N2 and fuel flow, fuel on board, and the ECAM memo and warning lines. Read it with the arrow keys. It refreshes by itself; F5 refreshes it at once and Escape closes it.

**PFD, ND, ISIS and System Display.** These have no window of their own. Read them from the panels in the Instrument section: the **PFD** panel (flight mode annunciator, speeds, minimums), the **ND** panel, the **ISIS** standby instruments and the **Status** panel. Press Ctrl+3 to jump straight to the status display of the panel you are on. For the System Display, open the **System Display** panel and choose a page in its **System Display Page** combo: Upper E/WD, Electrical, Hydraulics, Pressurization, APU, Air Conditioning, Wheel / Brakes, Bleed, Fuel, Doors, Engine and Flight Controls. The status box then lists that page's values. Choosing a page here only changes what BA reads, not the page on the aircraft's screen.

**First Officer: Output Shift+C.** Flows and checklists from cold and dark to securing the aircraft. See [The First Officer and Checklists](first-officer.md).

### Aircraft-specific hotkeys and callouts {#aircraft-specific-hotkeys-and-callouts}

The FlyByWire Airbuses answer the full set of [Readout Hotkeys](core-concepts.md#readouts), including Shift+1 to Shift+6 (Green Dot, S, F, VLS, VS and VFE Next), Ctrl+W (the active ND waypoint) and Ctrl+0 (approach capability). Output Ctrl+E switches the automatic E/WD callouts on and off (*"E W D monitoring enabled"* or *"disabled"*). The rest are in the [Hotkey Reference](hotkey-reference.md).

BA announces these automatically:

- Flight mode annunciator changes: vertical, lateral and autothrust modes. An armed altitude that carries an FMS constraint is announced as *"Altitude constraint armed"*, so you can tell it from an ordinary armed altitude without reading the PFD.
- ECAM warnings, cautions and memos, and master warning and master caution.
- *"Mode reversion, check FMA"*, when the flight guidance has reverted to another mode by itself, and *"Altitude discrepancy between sides"* when the captain's and first officer's altitudes disagree (the CHECK ALT flag a sighted pilot sees on the PFD).
- Altimeter changes, approach minimums, flaps and gear.
- TCAS traffic and resolution advisories, including what to fly; see [TCAS Traffic](takeoff-climb-and-cruise.md#tcas-ra).
- COM frequency changes, and *"Transmitting on VHF 1"* when you start transmitting.
- Flight phase changes, such as *"Entering Climb phase"*.
- Door states, and aircraft preset loading progress (*"Aircraft preset loading complete"*).
- *"V1"*, *"Rotate"* and *"V2"* on the take-off roll, from the MCDU PERF TAKE OFF page; see [Takeoff Speed Callouts](takeoff-climb-and-cruise.md#takeoff-vspeed-callouts). Speeds the FMS has cleared are read as "not set".

Every one of these can be muted in the Monitor Manager (Output Ctrl+M).

### Things to know {#things-to-know}

- **Wing anti-ice, the evacuation horn and other one-way controls behave like the real ones.** For example, the evacuation horn shut-off silences the horn (*"Evacuation horn silenced"*) and is not something you switch back on.
- **RTO autobrake may refuse to arm right after a flight.** That is the aircraft's own logic, not a fault; it arms normally on a fresh start.
- **Weight units follow the flyPad's "US Units" setting**; you hear *"Weight units kilograms"* or *"Weight units pounds"*.
- **There is no metric altitude on the A320.** The real A320 has no MTRS button, so BA does not offer one.
- **The A32NX is updated often.** FlyByWire's development builds sometimes rename things underneath. If a readout suddenly says "not available" after an aircraft update, update BA too and report it if it persists.

## Fenix A320 CEO {#airbus-fenix}

The Fenix A320 is a payware A320 (the older "CEO" model) with a very deep systems simulation. Fenix v3 also flies as the A319 and the A321, with CFM or IAE engines, and the "Fenix A320 CEO" profile covers them all. BA gives you access to more than 300 switches and knobs, monitors over 470 lights, gauges and switch states, and reads both MCDUs. Its own Fenix windows (Input Ctrl+Shift+F) give you the Fenix's engine readings, the flight attendant panel, failures, documents and options. BA reads the Fenix's main displays, the PFD, navigation display, E/WD, SD, ISIS and DCDU, from the Fenix's own display data into live windows, announces FMA changes, warnings, cautions and memos as they happen, and uses AI vision when it cannot read a display directly.

### Before you fly {#before-you-fly-2}

You need:

- Fenix v3, loaded and running in the simulator. Older Fenix versions (2.x) are no longer supported, so update the Fenix if you have not. The MCDU, the EFB and the Fenix windows all talk to the Fenix's own data service, which only runs while the aircraft is loaded.
- The MobiFlight WASM module in your Community folder. BA works the switches through it, and turns, pushes and pulls the FCU and baro knobs through it too.
- For the AI reads, which BA uses when it cannot read a display directly (see [Special windows](#special-windows-2)): an AI provider set up with your own API key. See [AI Display Reading and Scene Description](core-concepts.md#ai-display-reading).
- For current navigation data: either your Navigraph account connected in the Fenix's own EFB, on the Settings app's Connections page (see [EFB](#efb-2) below), or a navigation data file you import yourself on the MCDU's DATA, A/C STATUS page.

About a second after the aircraft has loaded, BA says which Fenix it is, for example *"Fenix A321, IAE engines, 2 extra tanks"*. The panels then offer only the controls that aircraft has (see below).

### How the panels are organised {#how-the-panels-are-organised-2}

The Fenix has five sections. Some controls are only on some Fenix aircraft; the lists say which, and "Controls that depend on your Fenix", after the lists, says how BA handles them.

**Overhead**:

- **Electrical**: batteries, generators, APU generator, external power, APU master and start, bus tie, AC essential feed, IDGs, galley, commercial, and the emergency generator controls and covers.
- **ADIRS**: the three IR mode selectors and the ADR pushbuttons. On the GNADIRS panel it adds the data and system display selectors and the full keypad (keys 0 to 9, Clear and Enter), so you can enter a position; on the plain ADIRS panel it adds the IR pushbuttons instead.
- **Air Conditioning and Pressurization**: bleeds, packs, hot air, ram air, ditching, pressurization mode and manual vertical speed, ventilation, cross bleed, pack flow (Econ Flow, Off or On, on the A321), the three zone temperatures, and on aircraft with aft cargo heat, Aft Cargo Hot Air and Aft Cargo Temperature (0.0 to 1.0, like the zone temperatures).
- **Fire**, **Hydraulic**, **Fuel** (six tank pumps, crossfeed, mode selector, and ACT Pump, Off or On, on aircraft with extra center tanks), **Anti-Ice**, **Signs**, **Exterior Lights**, **Interior Lights**, **Voice Recorder**, **Oxygen** (including mask tests), **Evacuation**, **Calls** (with Calls Mid and Calls Exit on the A321), **Wipers** (including rain repellent), **Cargo Smoke**, **GPWS**, **Flight Control Computers** (ELAC 1 and 2, SEC 1 to 3, FAC 1 and 2), **Engine** (manual start, and on IAE engines the N1 mode switches) and **Maintenance** (FADEC ground power, ELT, APU auto-extinguish test and reset, and more).

**Pedestal**:

- **Engines** (engine mode and both masters), **Weather Radar**, and **ECAM**: TO CONFIG, every page key, ALL, STS, both CLR keys, RCL, EMER CANC and the ECAM brightness controls.
- **Flight Controls**: parking brake, speed brake, rudder trim (left, right and reset), pitch trim (type the trim in degrees as the MCDU shows it, for example 0.3 for UP 0.3 or -0.8 for DN 0.8, and press Enter; BA answers *"Pitch trim set to up 0.3"*), the flap lever, the thrust levers (left, right or both) and the A/THR and AP disconnect buttons for both sides.
- **ATC TCAS**: TCAS and transponder modes, altitude reporting, traffic display, ident and the squawk code.
- **Radio Management Panel (RMP)**: COM 1, 2 and 3 standby frequency and transfer, and every RMP's power and mode buttons (VHF, HF, NAV, VOR, ILS, GLS, ADF, BFO and AM).
- **Audio Control Panel (ACP)**: the captain's volume knobs, transmit keys, reception switches (VHF 1 to 3, HF 1 and 2, interphone, cabin, VOR 1 and 2, marker and others), RESET, VOICE and the INT/RAD switch.

**Main Instrument Panel**: **Auto Brakes** (Low, Medium, Max, brake fan), **Landing Gear** (gear lever and anti-skid), **Clock** (see below), **Switching**, **Console Floor Lights**, **ISIS** (on aircraft with the digital ISIS: its buttons, its baro knob and ISIS Baro Push, the knob's push; Input Ctrl+B sets the ISIS baro along with both sides, and on the ISIS's bugs page the knob sets the selected bug's value), **GPWS/Terrain**, **Warnings/Messages** (master warning, master caution, ATC message and chronometer buttons for both sides), **Autoland**, **Main Instrument Lights** and **Audio** (loudspeakers).

**Glareshield**: **EFIS Left**, **EFIS Right** (ND mode and range, the baro knob's Pull (STD) and Push (QNH), baro mode and adjust, navaid selectors, map filters, flight director, LS) and **FCU** (every FCU button and the four knobs, each with decrease, increase, push and pull). The flight director and LS buttons read their state in their names, for example *"EFIS Left LS: On"*.

**Cockpit**: **Cockpit Door** (see below), **Captain Seat** and **First Officer Seat** (height, distance and armrests), **Windows and Shades**, **Standby Instruments** (the standby compass, and the attitude cage on aircraft with the round standby gauges) and **Cockpit Other** (Headset first, then the jumpseat and its headrest, the oxygen mask covers and gravity gear extension).

**Cockpit Door** holds everything about the door: **Cockpit Door** (Closed or Open; the door the First Officer closes before start and opens at shutdown), **Overhead Video** (the overhead VIDEO pushbutton) and **Pedestal Video** (the video button on the pedestal). As in the Fenix's own cockpit, the door does not open while the jumpseat is out, and the jumpseat does not deploy while the door is open: you hear *"Stow the jumpseat first."* or *"Close the cockpit door first."* The door says when it moves, whoever moves it, for example *"Cockpit Door: Open"*.

**Gravity Gear Extension** (Cockpit Other) is one control, Stowed or Extended. Choose Extended and BA raises the handle and turns the crank three times, which takes about six seconds, then says *"Gravity gear: cranked 3 turns."* Choose Stowed and it turns the crank back and stows the handle: *"Gravity gear: crank stowed."* The control keeps your choice while the crank turns; a second choice before it finishes is refused with *"Gravity gear: crank already turning."*

**Clock** (Main Instrument Panel): Chronometer Start/Stop, Chronometer Reset, Elapsed Time (Run, Stop, Reset), UTC Selector (GPS, Internal, Set) and Date. Its status display reads the chronometer on the "CLOCK CHRONO" line ("2 minutes 5 seconds") and the elapsed time on the "CLOCK ELAPSED" line ("1 hours 12 minutes"), each "Reset" when blank. Elapsed Time springs back from Reset to Stop by itself, about half a second after you choose Reset. The UTC Selector's Set position does nothing yet, because the clock's SET knob, which sets the time and date with it, is not in BA.

**Headset** (Cockpit Other, Off or On): On puts the headset on, and the Fenix's noise cancelling quiets the cockpit sound.

**Controls that depend on your Fenix.** BA offers each Fenix aircraft its own controls:

- On the A321: Econ Flow instead of Pack Flow, and Calls Mid and Calls Exit.
- With extra center tanks: ACT Pump, whose upper and lower lights are announced.
- With IAE engines: the N1 mode switches, whose lights are announced (*"Engine N1 Mode 1 Lower: On"*). CFM engines have no N1 mode switches.
- On the GNADIRS panel: the ADIRS keypad and the data and system display selectors. On the plain ADIRS panel: the IR pushbuttons.
- With the digital ISIS: the ISIS controls. With the round standby gauges: the standby attitude cage. With aft cargo heat: Aft Cargo Hot Air and Aft Cargo Temperature.

A control your aircraft does not have is left out of its panel. A panel whose controls your aircraft has none of is not listed at all, for example ISIS with the round standby gauges. Until BA knows which Fenix you are flying, it shows everything: a section you opened before then lists every panel until you move to another section and back, and a panel you opened before then shows every control until you open it again. Pressing a control your aircraft does not have says *"Not fitted on this aircraft."*

A note on the seats: the height and distance controls are three-position switches, Down, Stop and Up (or Aft, Stop and Forward). Choose Up and the seat keeps moving until it reaches its limit, then the switch returns to Stop by itself. The combo follows that, but quietly; seat movement is not announced by default.

Cargo Discharge 1 and 2 (Cargo Smoke panel) spring back to the middle like the real ones: a moment after you choose an end, the control shows Rest again, so you can choose the same end again.

### Autopilot / FCU windows {#autopilot-fcu-windows-2}

The Fenix has its own set of FCU windows, opened in Input mode:

<div class="table-wrap" markdown="1">

| Key | Window |
|---|---|
| Input Ctrl+S | Set FCU Speed: 100 to 399 knots or Mach 0.1 to 0.99, Speed Push, Speed Pull, SPD/MACH |
| Input Ctrl+H | Set FCU heading: 0 to 360, Heading Push, Heading Pull, HDG/VS TRK/FPA |
| Input Ctrl+A | Set FCU altitude: 100 to 49,000 feet, Altitude Push, Altitude Pull |
| Input Ctrl+V | Set FCU vertical speed: minus 6000 to 6000, V/S Push, V/S Pull |
| Input Ctrl+P | Autopilot window: AP1, AP2, ATHR, APPR, LOC, EXPED, and the A/THR and AP disconnect buttons for each side |
| Input Ctrl+B | Set Altimeter: Mode (QNH or STD), Unit (QNH (hPa) or Inches (inHg)) and value |

</div>

In each window, type the value and press Enter; in the altimeter window, only Enter in the value box applies it. The Fenix's FCU and baro knobs are rotary encoders, so BA turns them click by click towards your value, counting from where the knob really is, even after you have turned it in the cockpit. A big change can take a moment to finish. With the Fenix's Encoder Acceleration option on, BA turns the heading, speed, altitude and vertical speed knobs in small steps and checks the value after each one, so a big change takes a few seconds; the altimeter is not affected. You hear only where a set ends: the new FCU value once, as when you turn the knob yourself, or, if a set stops anywhere but the value you typed, a sentence such as *"Altitude set to 7100, not 7000."* Altitudes are set in steps of 100 feet; if you type 4550, BA says *"Rounding to 4500 feet"*. A vertical speed goes to the 100 feet per minute step toward zero without a word: 1050 sets 1000, minus 1050 sets minus 1000. If the V/S window shows dashes (a managed climb or descent) and still does after BA's first click, BA stops and says, for example, *"Vertical speed still dashed, not -1000."* If the knob is already where you asked, you hear for example *"Already at heading 270"*. If you press Enter in the altimeter window while the previous setting is still being dialed in, BA says *"Altimeter set in progress, press Enter again when it finishes"* and keeps the first value.

The altimeter window sets both sides. A typed value always ends in QNH, and choosing QNH or STD in its Mode list pushes or pulls both baro knobs. When the setting is done, BA reads both sides back: *"Both altimeters set: 1015, 29.97."* when both are set to the same QNH, or each side by name otherwise (a side still in STD included), for example *"Captain altimeter 1015, 29.97. First officer altimeter still in STD."*

The FCU and baro knobs and their push and pull all go through the MobiFlight WASM module, so they need it installed. If it is missing, BA says *"MobiFlight calculator path unavailable. Some cockpit controls may not respond."* about a minute after connecting, and after that a typed FCU or altimeter value answers, for example, *"Altitude not set: MobiFlight module not responding."* An FCU value typed in that first minute is tried, and if the knob does not move you hear the same sentence. The push and pull keys and the Output FCU readouts work as on the FlyByWire aircraft.

### MCDU {#mcdu-2}

Open the MCDU with Input Shift+M. The Fenix has two MCDUs and BA reads both. A selector at the top chooses between "Left (Captain)" and "Right (First Officer)", and you can switch from anywhere in the window with Ctrl+Shift+L (left) and Ctrl+Shift+R (right). You hear *"Left MCDU"* or *"Right MCDU"*, then the page title. Each MCDU keeps its own page.

Reading, typing, the line select keys and the page keys all work as in the [A32NX MCDU](#airbus-a32nx), except that there is no Alt+C key (Backspace clears the scratchpad) and Left and Right switch between page sections, such as INIT A and INIT B.

The selected option in a group is marked with a star. For example, on the failures page "←NONE/MINOR/\*ALL" means ALL is selected. The window announces *"MCDU connected"* or *"MCDU disconnected"* when the connection changes.

### EFB {#efb-2}

The Fenix tablet opens with Input Shift+T (in Output mode, Shift+T toggles trim announcements instead), in a window called "Fenix EFB". On its own, the Fenix v3 tablet cannot be used with a screen reader, so BA adds what it lacks: every app is a button you can Tab to, every switch, box and list says its name, and selections and open chapters say their state. Read it in browse mode, like a web page; the window itself is described in [The Fenix and iFly EFBs](planning-your-flight.md#the-fenix-and-ifly-efbs).

- **Getting around:** Alt+Home goes back to the EFB's home screen from anywhere, even from a text box. In an app, the "App switcher" button opens the list of apps.
- **Takeoff and Landing:** each result reads its label right before its value, for example "V1" and then "142"; a result not worked out yet says "not computed". Landing's two wind figures each follow what their arrow shows: "Crosswind from the left" or "Crosswind from the right", and "Headwind" or "Tailwind". Landing's runway condition is one Tab stop where the arrow keys choose the code, and each system's page of faults has a "Back" button, with the faults as check boxes.
- **Failures:** a failure says ", failed" or ", armed", and a chapter with an active failure says ", has failures".
- **Settings:** every on/off option is a switch named by its setting. Each "More options" button opens its menu with the focus inside it, read right after the button; Escape or the "Close menu" button closes it. Your Navigraph account, one way for Fenix v3 to get current navigation data, is connected on the Connections page; the other is importing a navigation data file on the MCDU's DATA, A/C STATUS page.
- **Quick settings** has a "Close quick settings" button. Its "Cycle sim rate" button says the rate it is on after its name, for example "NORMAL", and "AP REQUIRED" while the autopilot is off; the Fenix only lets you change the rate with the autopilot on, and until then Tab skips the button, so find it in browse mode.
- **Escape** first closes an open menu, drop-down list or the Panel States pop-up; the next Escape closes the window.
- **The MCDU and FAP pages** cannot be read with a screen reader. If you open one, BA takes you back to the home screen and tells you where to go instead: *"The EFB's MCDU can't be read with a screen reader. Use the MCDU window instead: input mode, then Shift+M."* or *"The EFB's FAP can't be read with a screen reader. Use the Fenix windows list instead: input mode, then Control+Shift+F."*
- **Charts:** the map is pictures only; it is announced as "Moving map". The buttons after it work: "Center map on aircraft position", "Track aircraft", "Zoom in" and "Zoom out". When you press "Track aircraft", the Fenix puts "Stop tracking aircraft" in its place, and the other way round.

For documents, failures and options, the Fenix windows below are quicker: they search when you press Enter, open the pinned ECAM procedure with one key, and tell you what the Fenix did.

### Special windows {#special-windows-2}

**The display windows.** BA reads the Fenix's main displays from the Fenix's own display data and lists them in live windows, in Output mode:

<div class="table-wrap" markdown="1">

| Key | Window |
|---|---|
| Alt+P | PFD (the captain's) |
| Alt+N | Navigation display (the captain's), see [The ND window](#fenix-nd-window) |
| Alt+E | E/WD (engine and warning display) |
| Alt+S | SD (system display), see [The SD window](#fenix-sd-window) |
| Alt+I | ISIS (the digital standby instrument) |

</div>

The DCDU window opens with Input Ctrl+Shift+D. All six are in the Fenix windows list too.

Each window is called, for example, "Fenix PFD", and holds a list called "PFD display", one row for each thing the display shows, in the display's own words. Colors are said after the words they belong to, for example *"Thrust: MACH, green"*, and a value the display draws as crosses reads "XX". The list follows the display every second and keeps you on your row. F5 refreshes it without a word, and Escape closes it.

While a display is dark, for example cold and dark, its key opens the window on one row, *"E/WD: not available, display off"*, and the rows appear by themselves when the display comes on.

**When BA cannot read a display.** For any other reason the key reads the display with AI vision instead, so you need an AI provider for it. BA moves the camera for you, as described in [AI Display Reading](core-concepts.md#ai-display-reading). These reads need Fenix v3: on an older Fenix the camera frames the wrong displays, so update the Fenix. Alt+N's AI read is the captain's navigation display, the one whose range and mode you set on the left EFIS. Alt+P's is the First Officer's PFD; the two PFDs differ only in the altimeter setting and in which side's autopilot and flight director are shown. With the three round standby gauges there is no ISIS to read, so Alt+I is always the AI read, and the ISIS entry in the Fenix windows list says *"This Fenix has no ISIS."* Alt+D, describing the outside scene, is always an AI read. In the rare case that a display shows something BA does not recognize, its window opens on one row saying so, rather than leave anything out.

**The Fenix version matters.** A Fenix update can change the display data, so BA reads it only on Fenix versions it has been checked against, and a Fenix update can turn the windows and announcements off until a BA update has checked the new version. When that happens, BA tells you once each time the Fenix loads, for example *"Fenix display channel not available for Fenix build 3.0.0.7613: displays use AI reading; FMA and E/WD announcements are off."* Everything else keeps working, and the display keys give the AI read. `fenix_channel.log`, in BA's logs folder, says why.

**PFD window.** The FMA by column (*"Thrust: MACH, green"*, and a message as *"FMA message: LVR CLB, white"*), the airspeed and its trend arrow, the speed target, the tape's speeds from the highest down, the Mach, the altitude with its baro setting, the vertical speed, the attitude, the flight director bars, the heading and track and the radio altitude. From your minimum down the altitude says amber, as the PFD draws it: *"Altitude 700 feet, amber, QNH 1013"*. At a BARO minimum that is the only sign the PFD gives. An instrument the PFD has lost reads its flag instead, for example *"SPD flag"*. With the LS button on come the LS information and the deviations. These name the diamond, so you cannot read them as the aircraft's side: *"Localizer diamond 0.4 dots right"*, *"Glideslope diamond 1.3 dots above"*, *"Localizer diamond at full scale, left"*, *"Localizer centered"*. With LS off and an ILS approach armed, the window adds *"LS flag: ILS, amber"*, the PFD's own reminder to press LS.

**E/WD window.** The engines, one row per value with engine 1 then engine 2, in the screen's order for your engines (N1, EGT, N2 and FF on the CFM; EPR, FF, EGT, N2 and N1 on the IAE); the thrust limit; the fuel on board; the flaps (*"Flaps: 1+F, green"*); then the warning lines and memos, in their colors. After the list come T.O CONFIG, CLR left, CLR right, RCL and EMER CANC, which press the panel's own keys, so you can press one and read what it did. Use this window for what the E/WD shows, and the Engines window for oil and air temperatures.

**ISIS window.** The speed column with each speed bug that is on and the Mach from .50, the attitude (*"Pitch 2.6 degrees up, bank 1 degree left"*), the localizer and glideslope while the ISIS's LS scales show, and the altitude with the baro setting and each altitude bug that is on. While the ISIS aligns it shows its flags and *"INIT 90 seconds"*, and *"ATT 10 seconds"* in a quick realignment: these are the lengths the ISIS draws, not a countdown. On the ISIS's bugs page, the rows list its bugs. After the list come the ISIS panel's controls: BUGS, LS, Plus, Minus, RST, Baro Inc, Baro Dec and Baro Push, so you can press one and read what it did: the bugs page, the LS scales, the baro setting. On the bugs page, Plus and Minus choose a bug, Baro Inc and Baro Dec step its value (an altitude bug by 100 feet), and Baro Push switches it on. RST holds the button for 3 seconds, as a quick realignment needs, and says *"ISIS Reset pressed"*; Baro Push says *"ISIS Baro Push pressed"*, and the altitude row shows the baro setting it left.

**DCDU window: Input Ctrl+Shift+D.** The DCDU's screen in a window called "Fenix DCDU", laid out like the MCDU and with no colors named: the header, the message and info lines, then a row for each pair of keys. On a Fenix with no DCDU you hear *"This Fenix has no DCDU."*

- **Ctrl+1** and **Ctrl+2** are the left keys, **Alt+1** and **Alt+2** the right ones (or **F1**, **F2**, **F7** and **F8** with the alternate setting in [FMC Settings](planning-your-flight.md#planning-fmc-settings)). A key with no label says *"No action on that key."* A held key presses only once.
- **Page Down** and **Page Up** scroll within a message; **Ctrl+Page Down** and **Ctrl+Page Up** go to the next and previous message. **Ctrl+P** prints.
- The **Bright** and **Dim** buttons after the list step the brightness and say the new level, for example *"Brightness 60 percent"*.
- To answer, press the answer's key twice: once for WILCO and again for SEND. BA reads back the status and each new info line (*"WILCO"*, *"SENDING"*, *"RECEIVD BY ATC"*). CLOSE clears the message.
- A departure clearance needs your callsign in FLT NBR on the MCDU's INIT page. It comes back on the DCDU as two messages, a status and the clearance, so step to the clearance with Ctrl+Page Down.

With the window open or not, BA calls each new message (*"DCDU: <header>, <first line>"*), a waiting message (*"DCDU: 3 messages"*) and every new info line. A message that arrives within 3 seconds of your own key press is not called, though the count still is. The row "DCDU messages" in the Fenix Monitor Manager mutes these.

**Fenix windows: Input Ctrl+Shift+F.** This opens a list called "Fenix windows". Each row gives a window's name and what it holds, for example "Engines. N1, EGT, N2, fuel flow, oil and air temperatures, from the Fenix's own values". Arrow to a row and press Enter: the list closes and that window opens. Escape closes the list. The list holds the display windows above and the five windows described below: Engines, Cabin, Failures, Fenix documents and Fenix options. Those five read the Fenix's own data service, so the Fenix must be loaded. None of them speaks when it opens, each has a read-only status box you can Tab to, and they all close when you change aircraft. On any other aircraft, Input Ctrl+Shift+F says *"This aircraft has no extra windows."*

**Engines window.** The Fenix's own engine readings, in a window called "Fenix engines": the same numbers its screens show, where the simulator's own engine values do not match the Fenix. The list has one value per line, with the two engines on neighboring lines: first whether each engine is running ("Engine 1: running", "Engine 2: not running"), then each engine's N1, EGT, N2, fuel flow, oil quantity, oil pressure and oil temperature ("Engine 1 N1: 22.4 percent"), then the total and outside air temperatures. Fuel flow is in the weight unit set in the Fenix EFB, kilograms or pounds per hour; oil quantity is in quarts and pressure in psi. A value the Fenix does not give reads "--". The values update every second without moving your place. F5 reads them all again and says *"Engines refreshed"*; if the Fenix gives nothing, you hear *"No engine data from the Fenix. Is the Fenix loaded?"* While the window is open, BA says *"Engine 1 running"* or *"Engine 1 stopped"* when the Fenix's own engine state changes; "running" comes when the start is complete, not at light-up. The status box names your Fenix and the fuel flow unit. Escape closes.

**Cabin window.** The Fenix's flight attendant panel (FAP), in a window called "Fenix cabin". The status box at the top says whether the cabin system has started; once it has, it reads "Cabin system ready." Below it are five tabs; Ctrl+Tab moves between them. Each tab has a list of values, one per line, with its controls after the list:

- **Status**: cabin ready, cabin lights, boarding music, doors, slides, cargo doors, temperatures, water and waste, and cautions. The **Cabin ready** check box reports the cabin ready (while the FAP does not offer it yet, you hear *"Cabin ready is not available yet."*), and the **Cabin lights** list sets Bright, Dim 1, Dim 2 or Off.
- **Audio**: boarding music on or off, its channel and volume (**Volume up**, **Volume down**); the prerecorded announcements, with **Play now**, **Add to memo**, **Remove from memo**, **Clear memo**, **Play next**, **Play all** and **Stop**; and the FAP loudspeaker volume, in 5 percent steps.
- **Doors**: each door with its slide and pressure messages. Select a door or cargo door, and the button after the list opens or closes it, for example "Open door 1 left". Doors work on the ground only, as in the Fenix EFB; above 100 feet you hear *"Doors can only be opened or closed on the ground."* A line with no door control, such as an overwing slide, has no button.
- **Temperature**: the forward and aft zones, with **Forward warmer**, **Forward cooler**, **Aft warmer**, **Aft cooler** and **Reset to the cockpit temperatures**.
- **Water**: water, the preselect (**Preselect up**, **Preselect down**), waste, service panels, lavatories and cautions.

After a press, the window speaks only what your screen reader cannot: the new volume, temperature or preselect, for example *"Water preselect: 75 percent"*, with *", unchanged"* added when nothing moved; a door's line once it has opened or closed; the announcement now playing (*"Now announcing: Safety Briefing"*); and the memo (*"Memo: After Takeoff"*). A press that cannot act says why, for example *"The Fenix is not answering."* or *"The memo is already empty."* Escape closes.

**Failures window.** The Fenix's manual failures, in a window called "Fenix failures": a tree of ATA chapters, title first ("Air Conditioning, ATA 21"), with each failure under its chapter and group, named as the Fenix names it. A failure that is failed or armed says so, for example "CPC 1, failed", "CPC 1, armed: above IAS 250" or "CPC 1, armed: fails in 30 seconds".

- **Search**: type part of a name and press Enter. BA says how many failures match and moves to the first.
- **Show**: All failures, Armed, Failed, or Armed or failed.
- **Fail now** (Alt+N), **Arm** (Alt+A, or Enter on a failure) and **Clear** (Alt+C) each ask Yes or No before anything changes, with No as the default. BA then says what the Fenix reports, for example *"CPC 1 failed."* Arm asks for its condition first, in a dialog that takes Above IAS, Above altitude AMSL, Below altitude AMSL, After event (None, V1, Take-off or Landing) and a number of seconds; it needs at least one (*"Enter at least one condition."*).
- **Refresh** (F5) reads the failures again.

The status box shows your Fenix, how many failures are armed and failed, and the Fenix's automatic failure settings, which you change in the Fenix options window. While the window is open, a failure that triggers is spoken, for example *"Failure triggered: CPC 1."* Escape closes.

**Fenix documents window.** The Fenix EFB's documents: the ECAM procedures, the QRH, checklists, delay codes, the Fenix user guide and your own documents, in folders as in the EFB, in a window called "Fenix documents". The Pinned group is always first in the tree ("Pinned (0)" when nothing is pinned). Press Enter on a document to open it in the reader, a page your screen reader reads in browse mode, where H moves by heading and T by table. Colors the Fenix shows are said as words, "(amber)" and "(red)"; the flight-phase picture reads, for example, "Flight phases: 3, 4, 5"; checklist lines are check boxes; and every section starts open. In the QRH tables, PF means Pilot Flying and PM Pilot Monitoring.

- **Ctrl+F**: the search box. Type at least 3 characters and press Enter; the results appear in the tree with how many there are.
- **Ctrl+P**: open the procedure the Fenix pinned for the latest ECAM alert. Press it again for the next pinned document.
- **Ctrl+D**: pin or unpin the selected or open document. The pin shows in the cockpit EFB too. BA reads it back, *"Pinned:"* or *"Unpinned:"* and the name, which can take a few seconds because the Fenix shows the change late.
- **F6** moves between the document, the list and the search box, and **Shift+F6** goes back. **F5** reloads the list.
- **Escape** hides the window and keeps the open document for next time.

Your own Markdown documents go in the Fenix's documents folder (C:\ProgramData\Fenix\EFB\Documents, according to Fenix's guide) and appear under My Documents. PDFs are listed but cannot be read; BA tells you so. One known issue: the first document you open with Enter after opening the window may read only "document" until you press Tab once; later documents read normally.

**Fenix options window.** Every option in the Fenix EFB's Settings, with its value in the Fenix's own words, as a tree in a window called "Fenix options". A row reads "Label: value". The first group, "Options that affect MSFS Blind Assist", holds the options that can change how BA works, each with a note on what it changes. Then come the Fenix's own setting categories, in the EFB's order, and last "Other, not in the Fenix EFB". Your Hoppie, Navigraph, Pushover and SimBrief credentials read "set, hidden".

- **Enter** on any option reads its details, which the details box (Tab) also shows: for an option in the first group its note first (*"Effect on MSFS Blind Assist: …"*), then the Fenix's own description of the option, its choices, where its value comes from (the Fenix default, your livery, this simulator session or your own permanent setting), and whether the EFB lets you change it.
- **F2** changes an on/off or choice option for this simulator session, until you change aircraft or livery, as the EFB's own switch does: choose the new value in the dialog. The five options that reshape the cockpit (Standby Instruments, ISIS, ADIRS, ACP and DCDU) then ask Yes or No before anything changes.
- **Shift+F2** makes an option your permanent setting, for every flight and livery: choose the value in the dialog.
- **Ctrl+F2** resets your change to the Fenix default.
- Shift+F2 (after you choose the value) and Ctrl+F2 always ask Yes or No before anything changes, with No as the default.
- **F5** reads the options again, for example *"Refreshed, no changes."*

After a change, BA waits for the Fenix to show it, which can take a few seconds, then updates the row, and your screen reader reads it. If the row's text did not change, for example when you make the current value permanent, your screen reader has nothing new to say, so BA reads you the row itself, the option's name and value. If the Fenix did not take the change, BA says so, for example *"Not made permanent:"* followed by the option as it now is. The status box gives the Fenix version, the three keys and, after "Not what MSFS Blind Assist is tested with", any option that affects BA and is set to a value BA was not tested with. Today that is Control Position set to First Officer, because BA's audio panel controls were only checked from the Captain seat. EFIS Linking: Baro, EFIS Linking: FD/LS, Channel Spacing and FCU Readouts work with either setting, and their notes say what was heard when they were checked; Enter on an option speaks its note. Escape closes.

**First Officer: Output Shift+C.** Flows and checklists. See [The First Officer and Checklists](first-officer.md).

### The SD window {#fenix-sd-window}

Output Alt+S opens the System Display in a window called "Fenix SD". The list starts with the name of the page the SD shows, then that page's values, then the bottom line: *"TAT °C: +17, green"*, *"SAT °C: +17, green"*, *"UTC: 18:16"* and the gross weight. After the list, Tab reaches the ECAM panel's page keys, ENG to F/CTL, ALL and STS. Each presses the panel's own key, and the list shows the new page at its next refresh. ALL moves one page per press and says *"ECAM ALL pressed"*.

- **ENG**: fuel used, oil, vibrations, and the start values during a start.
- **ELEC**: batteries, generators and transformers, and which buses are powered.
- **HYD**: the three systems' pressures, pumps and valves, and the PTU.
- **FUEL**: each tank, the pumps and valves, the fuel on board and the tank temperatures. The rows follow your aircraft: an A321 has no outer tanks, and extra center tanks have their own rows.
- **STATUS**: the STATUS text, with its colors.
- **APU**: the APU generator, AVAIL, its bleed pressure and valve, N and EGT.
- **BLEED**: pack temperatures and flow valves, the cross bleed and APU valves, and each engine's bleed pressure, temperature and valves.
- **PRESS**: landing elevation, ΔP, cabin V/S and altitude, the outflow valve and the vents.
- **COND**: each zone's temperature, duct temperature and trim valve (*"24 °C, duct 38 °C, trim valve 34 % hot"*), and hot air.
- **CRUISE**: the page the SD shows by itself in cruise: fuel used, oil and vibrations, then the cabin's pressure and temperatures.
- **DOOR**: oxygen, then every door nose to tail for your aircraft, with its slide (*"Door 1 left: closed, SLIDE armed"*).
- **WHEEL**: the gear and gear doors, steering, anti skid and brakes, auto brake, then each wheel by number (*"wheel 2: brake 204 °C, tire 205 PSI"*).
- **F/CTL**: spoilers by number from inboard (*"SPD BRK left, 1 to 5: 0°, 25°, 25°, 25°, 0°"*), ailerons and elevators up or down, the flight control computers, pitch trim and rudder.

The words are plain: valves read "open", "closed", "in transit", "failed open" or "failed closed", buses "powered" or "not powered", and pumps "running", "off" or "LO". A row says a color or a pulse only where the Fenix sends one, for example *"NORM BRK, amber"*, *"ΔP: 8.2 PSI, pulsing"* or *"LP valves: open, closed amber"*. A value BA cannot read on a page says "not available" and leaves the rest of the page alone.

### The ND window {#fenix-nd-window}

Output Alt+N opens the captain's navigation display in a window called "Fenix ND". The list says what the screen shows and where, each row starting with its place on the screen: "Top left:", "Top center:", "Top right:", "Center:", "Right side:", "Map:", "Bottom left:" and "Bottom right:". It lists only what the ND draws, so a row comes and goes as the mode and range change. The rows follow the range and mode you have set.

Where a thing is on the map reads as its distance and bearing from your nose: *"10.0 NM ahead"*, *"8.1 NM, 103° left"*, *"8.1 NM behind"*. In PLAN mode, which is north-up, it is a compass point from the center waypoint: *"5.0 NM north-west of VAKSU"*. A symbol the edge of the display cuts off ends *", at the edge"*.

The rows, top of the screen first:

- **Top left**: ground speed and true airspeed (*"GS 456 TAS 448"*), the wind (*"wind 213 / 37"*) and the green wind arrow (*"wind arrow pointing 75° right"*).
- **Top center**: the tuned ILS, and the heading under the lubber line with the track diamond (*"heading 318 under the lubber line, track diamond 4° right"*).
- **Top right**: the next waypoint, its bearing, distance and time (*"VAKSU 318; 84 NM; 17:29"*), or *"PPOS"* with no flight plan. ROSE LS and ROSE VOR show the radio block here instead (*"ILS2 110.15; CRS 186°; ICIZ"*).
- **Center and right side, ROSE LS**: the course pointer, the localizer bar (*"localizer bar 0.4 dots right"*) and the glideslope (*"glideslope diamond 1.3 dots above"*).
- **Center, ROSE VOR**: the course pointer, and the deviation bar in dots with TO or FROM (*"deviation bar 1.9 dots right, FROM"*).
- **Map, the route** (ARC, ROSE NAV and PLAN): the route line, then in route order the last waypoint passed, the TO waypoint (*"ALPHA, white diamond, 10.0 NM ahead"*) and every later one (*"green diamond"*). A white or colored ring around a waypoint is its altitude constraint, and with CSTR on the row adds the constraint as printed (*"TROYS, green diamond in a magenta ring, 30.0 NM ahead; + 3500"*). The runways, the top of climb and descent and other markers, and any hold, come where they lie along the route. Where the line leaves the display you hear *"route goes off the top edge, toward PADGT"*, and at a gap in the route *"route line ends at PADGT"* and *"route line starts again at SMTTH"*.
- **Map, a temporary flight plan**: *"temporary flight plan, yellow dashed line"* and its waypoints.
- **Map, the missed approach**: *"missed approach line, cyan solid line"* and its waypoints, listed once the ND draws it, as the approach nears.
- **Map, what needs no flight plan**: the heading bug, the track line, the cross-track error (*"cross-track error 4.7L, left of the aircraft"*), the range rings, FIX INFO, and the bearing pointers (*"VOR 1 single-line pointer, at 205 on the compass"*).
- **Map, navaids and airports**: with VOR.D, NDB, ARPT or WPT selected, each one nearest first (*"LGC, magenta circle with a cross, 45.2 NM, 103° left"*). They are magenta, and a tuned navaid is cyan.
- **Map, traffic**: *"other traffic, hollow diamond"*, *"proximate traffic, filled diamond"* and *"traffic advisory, amber filled circle"*, each with where it is, its altitude relative to you in hundreds of feet and its trend (*"3.0 NM, 90° left, +01, climbing"*). At ranges 10 and 20 the TCAS ring is listed too.
- **Bottom corners**: the radios on the EFIS's selectors (*"Bottom left: VOR1; CVG; 8.4 NM; single-line arrow"*), a failed one in red (*"Bottom right: VOR2, red"*), and at the bottom right TERR, the weather radar's mode or WXR OFF.
- **Messages**, last: the ND's own messages, for example *"Message: MODE CHANGE"*, and what its two boxes show (*"TA ONLY"*).

A color is named only where it tells you something: amber and red always, the magenta navaids against the cyan tuned one, the white TO waypoint against the green route, and the green route, yellow temporary and cyan missed approach lines.

Under the list are the captain's EFIS controls: a Mode list (LS, VOR, NAV, ARC, PLAN), a Range list (10 to 320) and the CSTR, WPT, VOR.D, NDB, ARPT and LS buttons, each reading on or off. They work as the panel's own do, and a press is heard once: your screen reader reads the button's new state, and BA does not repeat it. The Mode and Range lists follow the ND, so a change made in the cockpit shows there, even with your cursor on the list. A second Alt+N brings the window forward.

**Output Ctrl+W** reads the next waypoint, its bearing, distance and time, in the ND's order: *"VAKSU, 318 degrees, 84 nautical miles, 17:29"*, or *"No active waypoint"* with no flight plan.

With the window open or not, BA announces the ND's messages, *"ND message: GPS PRIMARY"* and *"ND message gone: GPS PRIMARY"*, and a new next waypoint while the ND shows it, *"ND: RONII, 8.1 NM"*. MODE CHANGE and RANGE CHANGE are not announced, because you just made the change. The row "ND messages" in the Fenix Monitor Manager mutes these.

### Aircraft-specific hotkeys and callouts {#aircraft-specific-hotkeys-and-callouts-2}

The usual [Readout Hotkeys](core-concepts.md#readouts) and FCU readouts work. Output Ctrl+M opens the Fenix Monitor Manager.

Output Shift+1 to Shift+6 read the captain's PFD speed tape in whole knots: Shift+1 green dot, Shift+2 S, Shift+3 F, Shift+4 VLS, Shift+5 alpha prot (VSW while the tape draws one) and Shift+6 VFE next, for example *"Green dot 237 knots"*. A speed the tape does not show says, for example, *"Green dot not available"*.

Output D and Shift+D say how far it is, and how long at your ground speed, to your destination and to the top of descent, worked out from the Fenix's flight plan: *"398 miles to destination"*, *"96 miles to top of descent: 00:12:00"*. Shift+D says *"Past top of descent"* once the descent has begun. It says *"Top of descent not available"* at the gate, where the ND draws no top of descent, before a cruise level is entered, and from glideslope capture on. With no flight plan D says *"Distance to destination not available"*.

The TO CONFIG key on the ECAM panel works like the real test. BA presses it, then watches the master warning and master caution lights. The Fenix's warning computer deliberately takes a moment to light them, so *"Takeoff config normal."* comes only once both lights have stayed dark for about two seconds. A bad configuration is announced as soon as a light comes on: *"Takeoff config: check configuration."* for the master warning, or *"Takeoff config: caution. Check the ECAM."* for the master caution. If BA could not read the lights, you hear *"Takeoff config: no result read. Check the ECAM."* The First Officer's takeoff config test says the same.

On the take-off roll, BA calls *"V1"*, *"Rotate"* and *"V2"* from the speeds on the MCDU's PERF TAKE OFF page, whether or not Takeoff Assist is on. You can enter or change the speeds any time before the roll. The Fenix itself also calls V1, so you hear V1 twice. Each call is muted with its speed's row in the Fenix Monitor Manager ("MCDU V1 Speed", "MCDU VR Speed", "MCDU V2 Speed"), which also mutes BA reading that speed when you enter it; a cleared speed is read as "not set". See [Takeoff Speed Callouts](takeoff-climb-and-cruise.md#takeoff-vspeed-callouts).

Automatic announcements cover the master warning and caution, the cockpit's annunciator lights and switch states, COM frequency changes, the altimeter, and the cockpit door (*"Cockpit Door: Open"*). The lights of Econ Flow and ACT Pump, and the lamps of the EFIS flight director and LS buttons, stay quiet right after you change their control in BA's panels, because your screen reader already says the new state. When the change comes from anywhere else, such as a click in the cockpit, the First Officer, or the other side of linked flight directors, you hear it, for example *"EFIS Right FD: On"*. The FCU vertical speed is spoken only while its window shows a selected value, with its sign, for example *"FCU VERTICAL SPEED: +300"*; a managed climb or descent stays quiet. Two things are monitored but kept silent by default: the clock's chronometer and elapsed-time counters (they tick every second) and the four seat switches. You can switch any of them back on in the Monitor Manager.

**FMA changes** are spoken once they have settled, read from the captain's PFD in its own words and colors: *"FMA: Thrust: THR CLB, green"*, *"FMA: Vertical: ALT\*, green"*, and each message as *"FMA message: LVR CLB, white"*. Column 5 (AP, FD and A/THR) is never spoken, because the FCU's lights are. The Lateral column stays silent while LAND, FLARE or ROLL OUT shows. Nothing is spoken while the PFD cannot be read. The row "FMA changes" in the Fenix Monitor Manager turns this off.

**ECAM warnings, cautions and memos** are spoken from the Fenix's own list, with the color of their line on the E/WD. A warning interrupts what is being said (*"ENG 1 FIRE, red"*); a caution waits its turn (*"ELEC GEN 1 FAULT, amber"*). The list updates about every 4 seconds, so a warning can come up to 4 seconds after the master warning, and a very short one can go unsaid. About 5 to 8 seconds after a failure leaves the E/WD you hear *"ENG 1 FIRE cleared"*. LAND ASAP is heard by its color after the failure that caused it, and memos use the E/WD's own words. The rows "E/WD warnings", "E/WD cautions" and "E/WD memos" in the Fenix Monitor Manager turn each kind off. These rows, "FMA changes", "DCDU messages" and "ND messages" all start on, and all need the display data, as [Special windows](#special-windows-2) explains.

With the Fenix loaded, BA also announces these from the cabin, whether or not the Cabin window is open:

- *"Cabin ready"*, once, when the cabin crew reports the cabin ready. In Fenix v3 the virtual purser reports it; your cabin call from the cockpit no longer makes the cabin ready.
- A passenger or cargo door opening or closing, for example *"Door 1 left open"* or *"Forward cargo door closed"*. A door you open or close in the Cabin window is said only once, by the window.
- *"Slides armed"* or *"Slides disarmed"*, when the passenger doors' slides are all armed or all disarmed.
- *"Cabin caution:"* and the caution, when one appears on the flight attendant panel. The panel shows "Waste tank not empty" only on the ground; after a landing BA says it about a minute after touchdown, so it does not talk over the landing roll.

Each has its own row at the end of the Fenix Monitor Manager: "Cabin ready", "Cabin doors opening and closing", "Cabin slides armed and disarmed" and "Cabin cautions".

### Things to know {#things-to-know-2}

- **Panel buttons are pressed and released, like a real finger press.** The aircraft's light shows the result. You do not need to "un-press" anything. Bus Tie, Service Interphone Override, Avionics Compartment Light, the weather radar's GCS, ACP PA Transmit, Calls Mechanic, All, Forward, Aft, Mid and Exit, the clock's Chronometer and Date buttons, ISIS Baro Push and Pedestal Video are buttons you press once, like the real ones. One with a light shows its state on its label and the light announces the change; one without a light says, for example, *"Calls Mechanic pressed"*.
- **ADR, IR and Bus Tie read the right way round.** Their light is the OFF legend, so the button reads "ADR 1: On" while ADR 1 works and "ADR 1: Off" once you switch it off (Bus Tie reads "Auto" or "Off"), and the light announces the same words, for example *"ADR 1: Off"* or *"Electrical Bus Tie: Off"*. Their Monitor Manager rows are named "ADR 1" to "ADR 3" and "IR 1" to "IR 3".
- **ISIS Baro Push** says it was pressed; the ISIS window's altitude row shows the baro setting it left.
- **The Fenix does not model MLS reception**, so there is no MLS switch on the audio panel.

## FlyByWire A380X {#airbus-a380}

The FlyByWire A380X is a free simulation of the Airbus A380-842 by the same team as the A32NX. Its cockpit is a newer generation than the A320's, and BA handles it differently in important ways. BA reads the real cockpit displays live, with no add-on to install and no Developer Mode. BA also ships its own detailed A380 manual, "a380-manual.html", in its Guides folder. Some of its details are older than this guide; where they disagree, this guide describes the current version.

### Before you fly {#before-you-fly-3}

You need:

- The FlyByWire A380X, installed with the FlyByWire Installer. BA follows FlyByWire's **Development** build. FlyByWire changes things underneath from time to time, and an older copy of the aircraft may not report every readout correctly, so keep the aircraft updated.
- The MobiFlight WASM module in your Community folder.
- The displays powered (battery on, or a powered preset) so there is something to read.
- For the full airport map and Brake-To-Vacate features: a Navigraph subscription, logged in inside the flyPad.

When BA first connects to the A380 it stays silent for a moment, so you are not flooded with the whole starting cockpit state. Only changes after that are spoken.

### How the panels are organised {#how-the-panels-are-organised-3}

The A380 has five sections.

**Overhead**: **ELEC** (four batteries, four external power connections, generators, IDGs, bus tie and emergency generator), **APU**, **Fuel** (tank transfers, jettison and every feed tank pump), **Hydraulics**, **Bleed Air**, **Air Conditioning** (cockpit and cabin target temperatures), **Pressurization**, **Ventilation**, **Cargo Air**, **Anti Ice** (probe and window heat, wing, four engines), **Fire**, **Oxygen**, **Calls** (including evacuation and "Signal Cabin Ready"), **Signs**, **Wipers**, **ADIRS**, **Flight Control Computers** (PRIMs, SECs, rudder trim and the nosewheel steering pedal disconnect), **Engine FADEC and Manual Start**, **Recorder and Misc**, **GPWS**, **Reset** (the computer reset buttons, such as Reset FMC A), **Interior Lighting** and **Exterior Lighting**.

**Glareshield**: **FCU**, **EFIS Captain**, **EFIS First Officer**, **Warnings** and **OIT**.

**Instrument**: **Gear** (including gravity extension), **Autobrake** (Disarm, BTV, Low, L2, L3, High, and RTO arm), **ISIS**, **Source Switching** and **Clock** (chronometer start and stop, reset, and the elapsed time knob).

**Pedestal**: **Engines** (engine mode selector and four masters), **Thrust Levers**, **Flaps and Brakes** (flaps, parking brake, anti-skid), **Speed Brake**, **ECAM Control Panel**, **Weather Radar**, **Transponder**, **RMP**, **Audio Control Panel Captain**, **Audio Control Panel First Officer**, and **Cockpit** (sliding windows, sunshades, tables, footrests, keyboard trays, the cockpit door and the seats).

**Displays**: **PFD**, **ND**, **Status**, **Speeds** and **Minimums**, which are read-only status displays.

Some A380 controls are worth knowing about:

- **EFIS**: each side has LS, V/V, constraints, airport and traffic switches, ND mode and range, navaid 1 and 2, the weather or terrain overlay, the airport map range, and one **ND Filter** control offering Off, Waypoints, VOR/DME and NDB. These are alternatives on the A380: choosing one replaces the last. Once one is chosen, the aircraft has no way to go back to showing none, so picking "Off" tells you so rather than appearing to work.
- **Flight directors**: on the A380 both flight directors are one pushbutton, as on the real aircraft. One press switches both.
- **Interior Lighting** has the main panel flood and side console dimmers as sliders, the storm light, lighting presets, and cabin brightness from 0 to 100 percent.
- **RMP** in the Pedestal is a quick read-only glance at the three radio panels. To tune radios, use the RMP window described below.
- **Audio Control Panel** lets you check and switch which VHF radios you are listening to and transmitting on, and set their volume.
- **Aircraft presets** (Cold and Dark, Powered, Pushback, Taxi, Takeoff) are loaded from the flyPad's Presets page. BA announces the progress, ending with *"Aircraft preset loading complete"*.

### Autopilot / FCU windows {#autopilot-fcu-windows-3}

The A380 has the same set of FCU windows as the A32NX, in Input mode: Ctrl+S speed, Ctrl+H heading (with HDG·V/S and TRK·FPA), Ctrl+A altitude, Ctrl+V vertical speed or flight path angle, Ctrl+P the autopilot panel and Ctrl+B the altimeter ("Set A380 Altimeter (both sides)"). Two differences:

- The Altitude window has a **Metric (MTRS)** button, which reads "Metric (MTRS) — now OFF (press for metres)" or "now ON (press for feet)". With metric altitude on, the value you type is in metres (30 to 14,935).
- The Autopilot panel has an **FD** button for both flight directors, and no EXPED button, because the A380 FCU has none.

Pushing or pulling the altitude knob announces *"Altitude Mode: Managed"* or *"Selected"*, and Output Shift+A tells you which one you are in.

The shortcut and push and pull keys are the same as on the A32NX.

### MCDU {#mcdu-3}

The A380 does not have a classic MCDU. It has two large MFDs (multi-function displays), operated with a keyboard and trackball called the KCCU. BA hides all of that: Input Shift+M opens the MFD as a flat list you arrow through, and BA drives the real display underneath. You never need the cursor or trackball.

The window title says which side you are using, for example "A380X MCDU (Captain)". The **Active MCDU side** selector switches between Captain and First Officer, which are independent on the real aircraft.

Each line ends with a word that tells you what you can do with it:

- **button**: press Enter to activate it. Flight plan waypoints and discontinuities are buttons too; Enter opens their menu.
- **edit**: a field you can type into. An empty one reads "blank".
- **combo box**: a dropdown, which also says whether it is collapsed or expanded and what is selected. Press Enter to open it; its choices then appear right underneath as "option" lines.
- **option**: a choice in an open menu. Arrow to it and press Enter.
- **dimmed**: the aircraft is not accepting that control right now. This is usually correct aircraft behaviour, not a fault.

To enter a value:

1. Arrow to the field.
2. Type the value. It goes into the scratchpad (Alt+S also jumps there).
3. Press Enter. BA sends the scratchpad to the selected field.

To clear: Backspace (or Alt+C) works like the Airbus CLR key. It clears your scratchpad first, then a displayed message (*"Info cleared"*), then the selected field. Delete always clears the selected field. A field that cannot be emptied says *"Cannot be cleared"*. A value typed into a pick list that does not offer it is reported as *"Not in list"*.

To move between pages there are three ways:

- The **Go to MFD page** combo at the top reaches every page: the ACTIVE pages (F-PLN, PERF, FUEL &amp; LOAD, WIND, INIT), POSITION, SEC INDEX and the secondary flight plans, DATA, ATC COM and SURV. Arrow to a page and it opens once your selection settles.
- The Alt page buttons: Alt+I INIT, Alt+F F-PLN, Alt+E PERF, Alt+L FUEL &amp; LOAD, Alt+R RAD NAV, Alt+P SEC FPL, Alt+D DIR, Alt+A ATC COM, Alt+V SURV.
- Ctrl+Up and Ctrl+Down (or PageUp and PageDown) step to the previous or next page and, on the flight plan, scroll it. You hear *"Previous page"* or *"Next page"*.

F5 refreshes. Alt+N switches BA's weight readouts between kilograms and pounds.

Reading the flight plan: on F-PLN each waypoint is one line that includes the leg leading to it and any constraint, for example "BI613, via BASU1D, 5 NM, track 294°, at or below 5000 feet". The page shows about a dozen waypoints at a time with the destination at the bottom, so press Ctrl+Down to see the next part of the route.

Changing the flight plan: press Enter on a waypoint to open its revision menu (direct to, insert next waypoint, delete, hold, airways, overfly, departure, arrival). Some changes create a temporary plan; scroll to the bottom and press Enter on the insert option to keep it, or the erase option to cancel it. To clear a discontinuity, press Enter on the "DISCONTINUITY" line and choose DELETE.

Loading a SimBrief route: set your SimBrief ID in the flyPad first and do not set a destination on the MSFS world map. Then on INIT (Alt+I) press Enter on "CPNY F-PLN REQUEST", wait for the scratchpad to say the company flight plan has been received, press Enter on the received flight plan, and choose INSERT.

The MFD WIND page works too. Every wind field says its phase, row and column, so you can enter winds and request, insert or clear a company wind uplink.

ATC COM (Alt+A) gives you the datalink pages: connection, message record (open it when BA announces an ATC message waiting) and D-ATIS. Some ATC COM pages are still unfinished on FlyByWire's side and show an error page.

### EFB {#efb-3}

The flyPad opens with Input Shift+T in a window called "A380X flyPad EFB". It works exactly as on the A32NX: a browsable web page with headings, links and real edit fields. See the A32NX section above and [Aircraft EFBs](planning-your-flight.md#aircraft-efb).

On the A380, the door tiles use the aircraft's real door names, such as "Main Door 1 Left" and "Upper Door 1 Left". The flyPad's own checklist page is only a tracker on the tablet; ticking things there does not touch the aircraft. For the real cockpit checklist, use the live ECL below. BA does not make the flyPad's pushback page accessible; use GSX for pushback (Input Alt+G opens the Access GSX window).

The flyPad is also where you log in to Navigraph, which the airport map needs.

### Special windows {#special-windows-3}

**Radio Management Panel: Input Ctrl+Shift+R.** This window reads the live RMP screen as text, and you operate it entirely with keys. The **Side** selector chooses Captain, First Officer or Overhead; the screen, announcements and keys all follow it. The status line shows, for example, "Live — Captain — VHF page".

To tune a VHF radio:

1. Press Alt+V for the VHF page.
2. Press Ctrl+1, Ctrl+2 or Ctrl+3 to select radio 1, 2 or 3 (or F1 to F3 with alternate keys). You hear *"Radio 1"*.
3. Type the frequency without a decimal point. It completes itself: 118500 or just 1185 both give 118.500. Backspace deletes a digit.
4. Press Enter. The frequency goes into standby and BA reads it back, for example *"VHF standby 1, 118.500"*.
5. Press Alt+1, Alt+2 or Alt+3 to swap that radio's standby and active frequencies. You hear *"Swapped"*.

Alt+C fully clears a stuck entry.

To set the squawk:

1. Press Alt+T for the transponder page.
2. Type the four digits (0 to 7). It sets on the fourth digit and reads back, for example *"Squawk 2222"*.
3. Alt+I sends IDENT.

Alt+Home returns to the screen from a button. The HF, TEL, NAV and MENU keys do nothing, because FlyByWire does not model them yet. Any message the RMP shows, such as an invalid frequency, is announced.

Note that Ctrl+Shift+R in Output mode reads your last landing rate instead.

**Live Electronic Checklist (ECL): Output Ctrl+Shift+C.** The A380's real checklists, as the cockpit uses them, including any abnormal procedure an ECAM alert raises. The checklist appears on the aircraft's display when the window opens and is hidden again when it closes.

- Up and Down arrow move the real checklist cursor and read each line, including whether it is checked.
- Enter opens the highlighted checklist from the menu, or ticks the highlighted item.
- Backspace goes back to the menu.
- The **Abnormal procedures** button lists active ECAM procedures.
- F5 refreshes and Escape closes.

Sensed items tick themselves when the aircraft detects the action. Set the parking brake, for example, and you hear the item followed by *"checked"*. If the window shows "Checklist not reachable", make sure the aircraft is loaded and its displays are powered, then press Refresh.

Output Shift+C opens the A380's First Officer, with its flows and its own checklists. See [The First Officer and Checklists](first-officer.md).

**Airport Map and BTV (OANS): Output Ctrl+Shift+B.** On the real A380 you arm Brake-To-Vacate (BTV) by tapping the runway and exit on a moving airport map. This window lets you pick them from lists instead and reads the predicted stopping distances. It never changes or zooms your navigation display. It has three tabs:

- **Map and BTV**: choose the **BTV runway** and press **Arm runway**, then choose the **BTV exit** and press **Arm exit**. **Clear BTV** removes the selection. The exit list only offers exits valid for the armed runway, closest first, each with its distance down the runway. The status box below reads back the runway and landing distance available, the exit and its distance, the predicted dry, wet and live stopping distances (worked out on approach, not on the ground), runway occupancy and turnaround times, and any runway-ahead caution. If the aircraft rejects an exit, BA tells you.
- **Airport**: type an ICAO code in **Airport code** and press **Display airport**, or use the **Origin**, **Destination** and **Alternate** buttons. You hear *"Loading airport"* and the code.
- **Status**: whether the airport database is loaded, and the AIRAC cycle.

The top line tells you what is available, for example "OANS: full" followed by the airport, or *"OANS: Navigraph maps NOT loaded — manual BTV only. Log in via the flyPad EFB (Shift+T) → Navigraph."* Without Navigraph maps, a manual BTV section lets you type a stop distance in metres and press **Apply**, then select the landing runway in the FMS. The maps only fill in once the ADIRS are aligned and an airport is loaded.

Arming BTV takes two steps, and both are needed:

1. Arm a runway and an exit in this window, choosing an exit beyond the predicted wet stopping distance.
2. Set the **Autobrake** combo (Instrument section, Autobrake panel) to BTV.

Only then does the aircraft arm BTV, and BA announces *"Brake To Vacate: Armed"*. If you never hear that, check the autobrake. For taxi directions after landing, use BA's own [Landing Exit Planner](approach-and-landing.md#landing-exit) and [Taxi Guidance](taxi-guidance.md); they do not need Navigraph.

**E/WD window: Output Alt+E.** Engine readings, memos and the active warnings with their action lines, read with the arrow keys. F5 refreshes, Escape closes.

**PFD, ND, ISIS and System Display.** Read the PFD (flight mode annunciator, approach capability, PFD messages), ND, Speeds and Minimums panels in the Displays section, and the ISIS panel in the Instrument section. For the System Display, use the **System Display Page** combo on the ECAM Control Panel (Pedestal). It lists the A380's 16 system pages. Choosing one switches the real system display and reads that page's values: per-tank fuel, temperatures, pressures, door states, engine readings and so on.

### Aircraft-specific hotkeys and callouts {#aircraft-specific-hotkeys-and-callouts-3}

The Output readouts are the same as the A32NX's (Shift+1 to Shift+6 for the characteristic speeds, Ctrl+W, D, Shift+D, B and so on), with these differences:

- Ctrl+0 reads the approach capability as LAND 2, LAND 3 single or LAND 3 dual.
- With metric altitude (MTRS) on, Q, A, Shift+A and the altitude panel fields all speak metres, and the altitude callouts come every 300 metres and say the unit, for example *"3000 meters"*. The standby ISIS always stays in feet.
- Ctrl+E switches the E/WD callouts on and off, and the choice is remembered.

The A380 announces everything the A32NX does, and also:

- Thrust lever detents as the levers reach them, for example *"All thrust levers"* followed by the detent.
- The full warning stream from the E/WD: failure titles and their action lines in the order a crew reads them, memos, and the small status reminders at the bottom of the display (status, advisory, failure pending).
- Overhead pushbutton fault lights.
- Approach capability changes.
- *"Altitude constraint armed"* or *"Cruise altitude armed"*. On the A380 the PFD marks a constraint only by a colour change, so this callout is the only way to hear it.
- Runway overrun protection: *"Runway too short"* and *"If wet, runway too short"* on approach, *"Max braking"*, *"Set max reverse"* and *"Keep max reverse"* on the rollout, and *"Runway ahead"* when taxiing towards a runway.
- During a BTV rollout, the BTV state and a countdown such as *"500 meters to exit"* and *"300 meters runway remaining"*.
- *"V1"*, *"Rotate"* and *"V2"* from the speeds entered on the PERF page.
- Speed protection, minimums set or cleared, and weight unit changes.

All of these can be muted in the A380 Monitor Manager (Output Ctrl+M); for example "BTV Distance to Exit", "Runway Remaining" and "Brake To Vacate" each have their own row.

### Things to know {#things-to-know-3}

- **The A380 is a development build.** FlyByWire marks some features as unfinished, for example parts of ATC COM, FLS approaches and the second ISIS. If something reads as an error page or does nothing, it is often the aircraft, not BA.
- **Wing anti-ice works, but the "Wing Anti-Ice Flowing" readout may still say there is no flow.** FlyByWire has not yet modelled the A380's wing anti-ice air supply.
- **Surroundings window frequencies:** on the A380, pressing Enter on a frequency in the Surroundings window does not tune it. It reminds you to tune COM 1 with the RMP window instead.
- **The A380 always keeps a destination runway.** To change the arrival, choose a different runway or approach; you cannot remove it entirely.
- **TCAS resolution advisories are inhibited on the ground and close to it.** Hearing only traffic advisories while taxiing is correct.

## Headwind A330-900neo {#airbus-a330}

The Headwind A330-900neo is a free widebody built on FlyByWire's A32NX code. BA treats it as an A32NX with a few differences, so almost everything in the A32NX section above applies here unchanged: the same panels and sections, the same FCU windows, the same MCDU, the same flyPad, the DCDU and the E/WD window. Its hotkey list is the A32NX list.

### Before you fly {#before-you-fly-4}

You need the Headwind A330-900neo, the MobiFlight WASM module, and the displays powered. SimBridge is optional, as on the A32NX. Headwind's A330 is an early release, so some of BA's features on it have been checked less thoroughly than on the A32NX. Report anything that reads wrong.

### How the panels are organised {#how-the-panels-are-organised-4}

Exactly as on the A32NX: Overhead, Glareshield, Instrument and Pedestal, with the same panels. See [the A32NX panels](#airbus-a32nx). The PFD status box leaves out a few rows the A320 shows (the stall warning and alpha protection speeds and VAPP), because the A330 does not publish them.

### Autopilot / FCU windows {#autopilot-fcu-windows-4}

The same windows and keys as the A32NX.

### MCDU {#mcdu-4}

Input Shift+M opens the MCDU, with the same keys as the A32NX MCDU. It reads the A330's own MCDU display.

### EFB {#efb-4}

Input Shift+T opens the flyPad in a window called "A330 flyPad EFB". It is the same flyPad as on the A32NX.

### Special windows {#special-windows-4}

- **DCDU: Input Ctrl+Shift+D**, exactly as on the A32NX, including the two-step answer and the need for a datalink connection.
- **E/WD: Output Alt+E.**
- **PFD, ND, ISIS and System Display** from the Instrument section panels.
- **First Officer: Output Shift+C**, with the A330's flows and checklists.

### Aircraft-specific hotkeys and callouts {#aircraft-specific-hotkeys-and-callouts-4}

The hotkeys and automatic callouts are the A32NX's, including *"V1"*, *"Rotate"* and *"V2"*. The differences are in how a few readouts get their data:

- **Altimeter (Output B):** BA reads the simulator's own altimeter on the A330, because the FlyByWire baro values do not reach BA on this aircraft. You hear for example *"Altimeter: 1013, 29.91"*, with the unit the FCU is set to read first, or *"Altimeter standard"*. Knob changes in the cockpit are announced the same way. If nothing has been read yet you hear *"Altimeter not available"*.
- **Characteristic speeds (Shift+1 to Shift+6):** the A330 still publishes its speeds the older way, and BA reads them from there, so VFE and VS keep working on this aircraft.
- **Distance to destination (Output D):** the A330 keeps this in an older place, and BA looks there too.

### Things to know {#things-to-know-4}

- **The Ctrl+B altimeter window** sets both sides as on the A32NX. Its own change is not announced twice.
- **Visual guidance and taxi guidance have settings of their own** on the A330. Visual guidance times the flare from the A330's own wheel height and starts it by 40 feet at the latest, and taxi guidance gives a slightly earlier turn cue, to suit the longer aircraft.

## iniBuilds A350 {#airbus-a350}

The iniBuilds A350 is a payware simulation of the Airbus A350-900, A350-900 ULR and A350-1000, which share one cockpit. Like the A380 it is a newer generation than the A320: two MFDs worked from a KCCU keyboard instead of MCDUs. Each pilot has two more screens of their own: an EFB tablet, and an OIS (onboard information system) on the outer display. Its displays are pictures with no text to ask for, and BA reads what every one of them shows. Nothing is written into the simulator for that, and there is no add-on to install and no Developer Mode. BA supports version 2 of the A350 and later. The older version is no longer supported.

### Before you fly {#before-you-fly-5}

You need:

- The iniBuilds A350, version 2 or later. With an older version BA reads no display: it says once that the A350 displays are not available, names the version it found, and ends *"Blind Assist needs version 2 or later."* Every display window and display status then says that same sentence in place of the display, and so does every read-out key that takes its value from a display (the gross weight, the alpha speeds, the PFD and ND read-outs, and the green dot, S and F speeds when the aircraft's own value is empty too); a read-out of an aircraft value, such as the FCU windows, keeps its own words.
- The MobiFlight WASM module in your Community folder. Every switch, knob and key BA operates on the A350 goes through it, and BA warns you a short while after connecting if it is missing.
- The displays powered (batteries on, with external or APU power, or a powered panel state from the tablet's quick menu) so there is something to read.

The first time you fly after installing or updating the A350, and after some updates of BA itself, BA prepares its display reader. You hear *"A350 displays getting ready"*, then *"A350 displays ready"*: a few seconds later on a fast PC, half a minute or more on an older one. Leave BA open until it says the displays are ready: if you close it sooner, it prepares them again at the next start. Until then a display reads *"The A350 displays are not available yet."* The next start takes a moment only.

When BA first connects, it stays silent while the aircraft's values settle, so you are not flooded with the whole starting cockpit state. Only changes after that are spoken.

### How the panels are organised {#how-the-panels-are-organised-5}

The A350 has six sections. Within a section the panels stand in the order you work them when you set the aircraft up, the order of the First Officer's flows, so you rarely have to search for one. Panels take the A380's names wherever the two cockpits share a panel. One panel in the cockpit is one panel in BA: where both pilots have controls on it, it holds the shared controls first, then the Captain's, then the First Officer's, and each of those says whose it is, for example "Captain wiper" and "First officer wiper" on **Wipers**. Only the EFIS panels, the side panels, the RMPs, the oxygen masks and the seats are a panel per pilot. A control that does nothing in this simulation has no row: among them the rain repellent buttons, the windshield defog button, the individual air vents and heaters, the cockpit door switch on the pedestal (the door is worked from **Doors and Hatches**), the OIS switches, the voice recorder's test and erase buttons and the weather radar knobs' auto and manual clicks.

**Overhead**: **ELEC**, **ADIRS**, **Oxygen**, **Fire**, **Recorder and ELT**, **Exterior Lighting**, **Interior Lighting**, **Signs**, **Wipers**, **Anti Ice**, **Air** (the bleeds first, then the temperature selectors, ram air, the packs, hot air and air flow), **APU**, **Fuel**, **Calls**, **Pressurization**, **Ventilation**, **Cargo Air**, **Hydraulics**, **Flight Control Computers**, **Engine FADEC and Manual Start**, **Cargo and Cabin Smoke**, **Evacuation**, **Surveillance**, **Cabin**, **OIS** and **Maintenance**.

**Glareshield**: **FCU**, **EFIS Captain**, **EFIS First Officer**, **Warnings** (each pilot's chrono, master caution and warning, autoland and ATC message), **HUD** (each pilot's brightness, crosswind mode and declutter, and the HUD unit itself: its cover, its combiner and its visor) and **Loudspeakers and Table Lights**.

**Instrument**: **Gear**, **Autobrake**, **ISIS**, **SND** (the standby navigation display), **Source Switching**, **Display Power**, **Display Brightness** (each of the six displays' brightness and contrast keys, 5 percent a press, each button saying the level, such as *"Captain outer display brightness decrease: 95 percent"*), **Captain Side Panel** and **First Officer Side Panel**.

**Pedestal**: **Flaps and Brakes**, **Speed Brake**, **Engines**, **Thrust Levers**, **ECAM Control Panel**, **Trim**, **Weather Radar**, **Transponder**, **Captain RMP** and **Captain RMP audio**, **First Officer RMP** and **First Officer RMP audio**, **RMP 3** and **RMP 3 audio**, **Display Transfer**, **Cockpit Lighting** (the dome, flood and integral lights, DU master and the dome light override) and **Emergency Descent**.

**Cockpit**: what sits around you rather than on a panel: **Doors and Hatches** (the cockpit door, its lock and its open and fault lights, the avionics bay hatch, and a status line for each cabin and cargo door), **Sun Shades**, **Captain Oxygen Mask**, **First Officer Oxygen Mask** and **Observer Oxygen Masks**, **Sidesticks and Tillers** (each sidestick's takeover button and each tiller's disconnect), **Captain Seat** and **First Officer Seat** (nudges forward, back, up and down, with status lines for where the seat is, the shoulder harness and the armrests), the **Observer Seat** (jumpseat and armrest), **Tables** (each pilot's sliding table, keyboard cover and footrest; stowing the table closes its cover), **EFB** (each pilot's tablet shown or hidden in the cockpit, and its charging cable) and **Printer and Pen** (tear the paper off the printer, put the torn paper away, and the pen).

**Exterior**: what a sighted pilot clicks on the walkaround:

- **Ground Services:** **HP air** (the air start unit: the Bleed page then shows its flow), **LP air** (the air conditioning unit), **External power**, the potable and waste water panels, the **Refuel panel door** (the ECAM then shows *REFUEL PNL DOOR OPEN*) and its mode selector.
- **Service Hatches:** the green and yellow hydraulic panels, the APU service door, the avionics bay door and the cargo doors' upper and lower panels.
- **Gear Bays:** the main gear door hatch, the left and right main gear doors (open the hatch first, or BA says the door did not move), the nose gear door hatch and door, the nose wheel steering panel and the nose gear interphone panel.
- **Engine Cowlings and Covers:** each engine's cowling, with a status line for the oil level its sight gauge shows, and the engine and pitot covers.
- **Refuel:** the refuel panel under the fuselage, in the order you work it.
  - Open **Refuel panel door** on Ground Services first: the panel's lights show only behind an open door. At a GSX stand GSX may shut the door again at once; the panel still fills the tanks, only the lights stay off.
  - **Refuel panel mode** counts once it has stood for a second. **Manual refuel** fills each tank whose valve is open (**Left wing**, **Center** and **Right wing refuel valve**). **Auto refuel** fills to the preselected quantity. **XFR** and **Defuel** do nothing in this aircraft.
  - **Preselected quantity increase** and **decrease** are held: press once to hold, press again to let go. The quantity moves 1 tonne a second for the first tonne, then 10 tonnes a second. The quantity starts at zero, and BA says it when you let go: *"Preselected quantity: 58200 kilograms"*. The panel's display stays blank until **Auto refuel** or **Manual refuel** has been chosen once, so before that BA cannot read it: choose **Manual refuel** with the three valves shut, which moves no fuel, then set the quantity.
  - **Refuel shutoff test** is held the same way, and lights every light on the panel.
  - The status display has the door, the mode in force, whether fuel is flowing, the preselected quantity (*"Increasing"* or *"Decreasing"* while you hold it), and the fuel in each tank and in total, in the aircraft's own unit. The **Refuel panel display** under Displays reads the panel itself, which always shows kilograms. In this aircraft a tank's **HI LVL light** is on while that tank is filling.

**Displays**: each display read as text with its colors, refreshed every second: the Captain and First Officer PFD, ND and MFD, the FCU display, the three RMP displays, the standby flight display, the standby navigation display, the BAT display, the **Refuel panel display** (each tank, the fuel aboard, the preselected quantity and the mode) and, with the option fitted and the combiner deployed, the Captain and First Officer HUD displays (the HUD's brightness, crosswind and declutter keys are on the Glareshield's HUD panel).

Some A350 controls are worth knowing about:

- **A side's own panel leaves the side out.** On a panel whose name already says whose it is, such as **EFIS Captain**, **First Officer Side Panel** or **RMP 3**, each control and status line is named without the side: "ND mode", not "Captain ND mode". The same goes for the Displays section, so the **Captain PFD** and **First Officer PFD** panels' lines both start "PFD:", and the ND, MFD and HUD display panels' lines likewise. A button you press there says its short name, for example *"OIS view offside pressed"*. Everywhere else the side stays in the name: what BA announces on its own, the A350 Monitor Manager (Output Ctrl+M), the hotkeys, the windows and the First Officer, so you always know which side changed.
- **A panel named for one unit leaves the unit's name out.** On the **ECAM Control Panel**, **Weather Radar**, **HUD**, **SND**, **ISIS**, **EFB** and **Evacuation** panels, each control, light and status line is named without the word the panel already says: "BLEED", not "ECAM BLEED"; "Menu", not "ISIS menu"; "Horn off", not "EVAC horn off". Where both pilots have controls on the panel, the pilot stays in the name: "Captain clear", "First officer gain increase", "Captain visor". A button you press there says that short name, for example *"Menu pressed"*, and a radar knob's value is read back the same way: *"Captain elevation: 3"*. Everywhere else the full name stays, as for a side's own panel.
- **A light both pilots share reads once.** The autoland light, the ATC message light and the ECAM clear light are each one light in the cockpit, shown under the Captain's key and the First Officer's. The **Warnings** panel's status display has one **Autoland light** line and one **ATC message light** line, and the **ECAM Control Panel**'s one **Clear light** line, named without a pilot. The master caution and master warning lights are each pilot's own, so they keep a line for each: "Captain master caution light", "First officer master caution light".
- **The radio panels.** Each RMP has two panels. The tuning panel (**Captain RMP**, **First Officer RMP**, **RMP 3**) holds, for VHF 1, 2 and 3, a **VHF 1 standby frequency** field and a **VHF 1 swap** button, and its status display shows VHF 1's and VHF 2's active and standby frequencies, the LOAD light and the RMP's off lights. The audio panel (**Captain RMP audio** and the others) holds each channel's microphone key, reception and volume, from VHF1 to CAB, then brightness, RAD NAV and INT/RAD. Its status display is two lines that name what is lit: **Microphone**, the channels whose microphone key is lit, and **Reception**, the channels whose volume knob is lit, for example "Microphone: VHF1" and "Reception: VHF1, VHF2, INT". A line reads "none" when nothing is lit. Each microphone key and reception row still says its own state. The keypad, the arrows, LOAD, MSG CLR, the line select and activation keys and the page keys are not on the panels: they are all in the RMP window (Input Ctrl+Shift+R, see [Special windows](#special-windows-5)).
  - **To tune**, type the frequency into the field and press Enter. The field reads digits as the RMP's own keypad does, the point and the leading 1 optional: 121.9, 121.900, 121900, 12190, 21900 and 219 all mean 121.900, 185 is 118.500, and 87 is 118.700 and 36 is 136.000, as the RMP's keypad completes them; three digits or more that already make a frequency stay as typed, so 121 is 121.000; and on a PC set to a comma decimal 121,9 works too. BA presses that RMP's own keys and reads its screen back once: *"VHF 1 standby 121.900"*. If the RMP did not take it, you hear what it shows instead, for example *"121.900: standby unchanged. VHF 1 standby 118.000"*, or *"121.900: not taken. VHF 1 standby 118.000"* when BA could not tell what it held before; if the screen could not be read, *"121.900 sent to VHF 1. The RMP could not be read."* A frequency outside the band says *"Enter a frequency from 118.000 to 136.990"*.
  - **The swap button** first clears whatever entry is left half-typed on that RMP, then puts that radio's standby into its active and reads it back: *"VHF 1 active 121.900"*. A swap that puts VHF 3 back into the datalink mode reads what the RMP shows: *"VHF 3 active DATA"*.
  - **One at a time.** While a tune or swap from a panel, or a tune from the Surroundings window, is still running, a tune or swap from any RMP panel says *"Tuning in progress, press Enter again when it finishes"* and presses nothing.
- **Sliders are in percent.** A light's brightness, a volume and each pilot's main sun shade is a slider from 0 to 100, and its name on the panel ends in "(percent)", for example "Dome light (percent)".
- **The temperature selectors are lists.** Cockpit temperature and Cabin temperature (Air panel) and Forward temperature and Bulk temperature (Cargo Air panel) each offer the eleven settings the aircraft's own knob shows, for example "21.6 C". The cabin's first setting, "PURS SEL", leaves the cabin temperature to the cabin crew's panel. A knob left between two settings with the mouse reads as the lower one, as the aircraft's own tooltip does.
- **Buttons show their state** beside their name wherever the cockpit shows one: their light (On or Off), their lit legends ("EXT 1: Available"), or what they switch ("SPD/MACH: Knots"). Each EFIS panel's baro unit is a two-position selector, a combo showing "in Hg" or "hPa", the unit that side shows. Each EFIS VOR 1 and VOR 2 key reads VOR, ADF or Off: each press steps to the next (ADF only when the ADF option is fitted), and its light is on for VOR and ADF alike. The three FIRE buttons also say "released" once they have been pressed and stand out, for example "APU fire: Off, released". The aircraft has no way to push one back in, and while the APU's is out the APU does not start.
- **The baro knobs**: on the A350 a push selects STD and a pull QNH, the other way round from the A320.
- **Typed values**: a knob whose value the cockpit shows is a field you type into, as on the other Airbus aircraft: the FCU speed, heading, altitude and V/S, each side's QNH (in that side's unit), the ISIS QNH, and the cabin altitude and vertical speed targets. Type the value and press Enter. The aircraft's own knob lands it, and BA says what the cockpit then shows, for example *"FCU speed 250, selected"*. A value the knob cannot take is refused with the reason, for example a Mach number while the window shows knots, or a QNH while that side is on STD. An ISIS QNH typed while the ISIS is on its own STD says *"ISIS not set: it is on STD."*
- **Levers**: the thrust levers, flaps and speed brake are combos with the A380's positions. The rudder and pitch trims are nudge buttons, with the trim shown on their panel ("Pitch trim: 1.3 degrees up").
- **Take-off thrust**: as on the real aircraft, set **50 percent N1** first (All thrust levers, between Idle and Climb), let the engines settle for a few seconds, then go to Flex/MCT or TOGA. The flight mode annunciator then says the take-off is set: *"MAN FLX"* or *"MAN TOGA"*, *"SRS"* and A/THR in cyan. Picked straight from Idle, the levers arm nothing: it says *"MAN FLX"* with no SRS and no A/THR, and the FMS then has no flight phases for the rest of the flight, so there is no pause at top of descent and no ACTIVATE APPR on PERF, and you fly the approach on selected speed. FLX also needs a FLEX temperature on the MFD's PERF T.O page: without one it says *"MAN MCT"*. BA says what the annunciator says, so listen for SRS.
- **Runway condition** (Autobrake panel) works as the cockpit's knob does, in three rows. **Runway condition knob pull** opens the knob's menu on the E/WD, and BA says the code it opened on: *"Runway condition menu open: 6, dry"*. The **Runway condition** combo, empty while the menu is closed, then holds the six codes from 6 dry to 1 ice, standing on the one the aircraft holds; each arrow key press is one click of the knob. **Runway condition knob push** closes the menu, and BA says the code the aircraft now holds: *"Runway condition 5, wet, good"*. A pull, turn or push made in the cockpit is followed the same way, within a few seconds. If a click did not land, the combo goes back to the item the aircraft holds and BA says, for example, *"Runway condition menu shows 6, dry"*. BA reads all this from the menu on the E/WD, so with the E/WD dark the combo stays empty and a pull says *"Runway condition menu not readable: the E/WD is dark."*
- **Options**: the HUD, the brake fans, fuel jettison and the standby navigation display are options, all shown on the tablet's Settings page. Only the HUD can be switched there (Aircraft tab); the livery decides the other three, and the tablet shows them grayed. Without one, its controls say so, for example *"HUD is not fitted. It is set on the tablet's Settings page, Aircraft tab."*
- **System display page** on the ECAM Control Panel shows the SD page and picks one. The panel's status display ends with that page's text. Right above it, **Page key lights** names the page keys that are lit, for example "Page key lights: BLEED, HYD": a key lights for the page you chose and for a system with an advisory. It reads "none" when no page key is lit. Each page key's row still says its own light.
- A switch the aircraft did not move is said once, for example *"BAT 1 did not move"*. Under a closed guard it says why: the ELT's TEST/RESET needs the ELT guard open (Armed and On do not), so *"ELT did not move: its guard is closed"*.

### Autopilot / FCU windows {#autopilot-fcu-windows-5}

The A350 has the A380's FCU windows, in Input mode: Ctrl+S speed (knots, or a Mach number such as 0.85, with SPD/MACH), Ctrl+H heading (with HDG-V/S / TRK-FPA), Ctrl+A altitude (100 to 49000 feet, with 100/1000, metric altitude and ALT level off), Ctrl+V vertical speed or flight path angle, Ctrl+P the autopilot panel and Ctrl+B the altimeter. As on the A380, each value window holds the value field, the knob's push and pull, the buttons beside it and Close; to hear what the FCU window shows, press Output Shift+S, Shift+H, Shift+A or Shift+V. A value that is no number says *"Invalid number format"*.

- A value typed into a managed or dashed window is a preset that the pull then uses, as on the real aircraft. BA tells you so, for example *"FCU speed 260, preset"*.
- The autopilot panel (Ctrl+P) holds AP 1, AP 2, LOC, APPR, FD, A/THR, ALT, the A/THR disconnect and **AP disconnect**, each labeled with its state where it has one, for example "AP 1: On". AP disconnect presses the captain's sidestick takeover button, as the AP disconnect in the A380's, the A32NX's and the Fenix's windows does.
- The altimeter window ("A350 Altimeter") is the A380's and the Fenix's: **Baro Mode** (QNH or STD), **Unit** ("QNH (hPa)" or "Inches (inHg)"), the **Altimeter value** field, where it opens, and Close. Mode and Unit set both sides and show the captain's side, following the cockpit while the window is open; opening the window presses nothing. Unlike in the Fenix's window, Unit and the Altimeter value field stay available while Mode reads STD, since both do something there on this aircraft (see the next item). Unit reads the captain's side from the aircraft and presses its unit key if it shows the other unit, then waits until that side shows the new unit, up to about 5 seconds; only then does it read the first officer's side and press its key if it still shows the other unit, waiting for it the same way, so with Link Instruments on (see the next item), where one press moves both, they are not flipped back. If a side's unit cannot be read, it says *"Baro unit not available"*; if a side does not change after its press, *"Baro unit not changed"*, and nothing more is pressed. Arrowing through the closed Unit box picks at every arrow: a pick made while one is still running waits, and only the last one is carried out, so the box ends on what you chose last. Output B and the PFD and ISIS windows read the settings.
- The altimeter value: a QNH typed once sets both sides and the ISIS, each in that side's unit. A typed QNH is checked for every baro before anything is set, so a value one of them refuses changes nothing. With **Link Instruments** on (the tablet's Settings page, Simulation tab), BA sets the captain's side and the aircraft copies it, as in the cockpit. A side on STD stays on STD: as in the cockpit, where the baro knob sets a preset QNH while on STD, the value you type there is that preset, and you hear for example *"Captain altimeter preset 1013 hectopascals"*. Setting Mode back to QNH pulls the knobs, and the preset becomes the QNH. Unit works on STD too, so in the descent you can pick inches where they are used and type the destination's QNH while still on STD, then set Mode to QNH at the transition level. While the ISIS is on its own STD, nothing can set it, so BA leaves it alone. With Link Instruments set to link the ISIS too, it comes off STD together with the sides and takes their setting, so nothing is said. Otherwise you hear *"ISIS still on STD."*: take it off STD with its STD/CHANGE key and enter the QNH again. A QNH typed into the ISIS's own box while it is on STD says *"ISIS not set: it is on STD."*

The autopilot and knob keys are the A380's: Input Shift+A autopilot 1, Ctrl+O autopilot 2, Shift+P approach, Ctrl+J autothrust and Ctrl+L localizer; Shift+1 to Shift+4 push and Ctrl+1 to Ctrl+4 pull the heading, altitude, speed and vertical speed knobs. Each one presses the FCU's own control. The five pushbutton keys then say the button's state once, as its label on the panel shows it, for example *"AP 1: On"* or *"AP 1: Off"* (*"AP 1 pressed"* if its state cannot be read); press one twice quickly and you hear its state once, as it stands. After a speed, heading or altitude knob key, a change between managed and selected is said by its mode callout (*"Speed Mode: Managed"*, see [the callouts](#aircraft-specific-hotkeys-and-callouts-5)), and the flight mode announcements tell you what the autopilot does.

### MCDU {#mcdu-5}

Like the A380, the A350 has MFDs instead of MCDUs, worked from the KCCU. Input Shift+M opens the MFD window ("A350 MFD"): the page as a list of lines, each said the way the A380's MFD window says its own: its text, then what it is (edit, button, combo box, tab, check box or radio button) and its state. No color is said. A field the FMS needs says "required", the temporary flight plan "temporary", a constraint "constraint", and a control you cannot use now "dimmed". On the PERF page the tab of the current flight phase, which the display draws green, says "active" (*"CLB, tab, active"*). BA drives the real display underneath, so you never need the cursor or trackball.

The window opens with you on its list, "MFD display"; Shift+M while it is open brings it forward and puts you back on the list, on the line you were on. The **Side** box and the **Go to MFD page** list still come first when you Tab round from the top.

- Up and Down move through the lines. Enter acts on the line: a field takes what you typed in the scratchpad box (Alt+S to it, type, then Enter), said back as it is sent; anything else is clicked. Enter on a field with the scratchpad box empty clicks nothing and says *"Type the entry first"*. Enter on a dimmed key or list item says "Unavailable". A dimmed field still takes your entry: if the FMS refuses it, you hear its message. A field that did not take your entry says *"No change"* and what it still holds, such as *"No change, ZFWCG: required %"*.
- Some fields are lists as well, and say *"combo box, editable"*, then collapsed or expanded: the OFFSET page's START WPT and END WPT are two. Enter on one with the scratchpad box empty opens its list, and its entries appear right underneath as buttons; press Enter on an entry to choose it, or Enter on the field again to close the list. You can also type the name and press Enter on the field, as on any field. Where the aircraft takes only a choice from the list, BA then chooses the entry of that name for you. If the list has none, you hear, for example, *"RIKAL is not in the list"*.
- After you choose from an open list, such as the runways or the arrivals, you are back on the box the list belongs to.
- A list longer than the screen says so on its edge rows, *"more below"* and *"more above"*. While a list is open, type an entry's first letters or digits, "TOSN" for example, and you land on that entry; the rest of the page is left out. If it is not among the entries on the screen, stop typing for a second, or press Enter: you hear *"Searching for TOSN"*, and BA pages through the whole list, about six seconds a page, until it lands on the entry. Any key stops it (*"Search stopped"*) and does nothing else. If the list has no such entry, it goes back to where it was and you hear *"TOSN is not in the list"*. Then press Enter to choose the entry.
- The A350 ignores every press on an MFD while one of its fields is still in edit mode. BA checks for that before each press and lets the field go first, so you do not notice. If it cannot, it presses nothing and says *"The MFD did not take the press: a field is still in edit mode. Press Alt+X, then try again."* Alt+X is the KCCU's ESC.
- Backspace clears, as in the A380's window: the scratchpad box's text first ("Scratchpad cleared"), then the FMS message ("Info cleared"), then the field you are on ("Cleared", with the value if the FMS puts its own there, or "Not cleared" and the value if the aircraft keeps it, as it does V1). Delete clears the field you are on. A line that is not a field says "Cannot be cleared". While the MFD is still typing your last entry, a clear that needs the MFD says so: press the key again.
- Enter on an entry of a list longer than the screen takes up to four seconds: BA moves the FMS's own cursor to that entry before it picks it, as a mouse click there can pick another one. If the cursor does not get there, nothing is chosen and you hear why.
- Page Up and Page Down page through an open list, or scroll the page, saying "Previous page" and "Next page". On a flight plan they turn a whole page: the last line shown becomes the first, you land on the first new one, and at an end you hear "End of list" or "Top of list". A page with page keys of its own, such as a long D-ATIS, is turned by those keys, and you land on the first new line. Control and an arrow press the KCCU's own arrows, which move through an F-PLN line by line and through a list's options. F5 refreshes.
- The display's arrow keys are buttons beside what they move: **Previous** and **Next** for the stored waypoints, routes and part numbers, **Scroll down** and **Scroll up** for the cruise winds' waypoints, a stored route's rows and the airways, and **Page up** and **Page down** too for the traffic list. Enter says what came up, for example *"WPT IDENT: TST02, WPT IDENT: 2/2"*, or *"No change"*, and you stay on the button to press again.
- Alt+S takes you to the scratchpad box. Escape there empties it; with the Side box or the Go to MFD page list dropped down it closes that list; anywhere else Escape closes the window.
- To delete a value, press Delete on its field: BA clicks the field and presses the KCCU's Backspace, which empties it. Do not type CLR into a field as you would on an MCDU: a field that takes a name takes CLR for one, and offers you a new waypoint of that name. For a navaid you tuned by hand on RAD NAV, do it on its ident line: the FMS tunes it again itself.
- The **Side** box picks the captain's or the first officer's MFD, and the **Go to MFD page** list opens any page the MFD's menus reach.
- Paging a long list and going to a page through the menus take a few seconds. A key pressed meanwhile presses nothing and says *"The MFD is still busy; press it again"*. The MFD, the ND and the mailbox are all worked with the same cursor and keys, so while the ND window arms an exit, this window presses nothing and says *"The ND window is still using the KCCU: try again when it is done"*. The ND and mailbox windows do the same.
- Alt and a letter presses a KCCU page key, as the page buttons after the scratchpad box do (each named as the key, for example "INIT"): Alt+I INIT, Alt+F F-PLN, Alt+E PERF, Alt+R RAD NAV, Alt+D DIR, Alt+A ATC, Alt+V SURV, Alt+C CLR, Alt+T DEST, Alt+M MAILBOX, Alt+K C/L MENU, Alt+N NOTEPAD, Alt+W OIS and Alt+X ESC. **Alt+Shift+F** is SEC, as SEC F-PLN is on the A320; its button says the key after its name.
- These keys and buttons are the keys of the A350's own KCCU and no others. A page with no KCCU key opens as in the cockpit: press Enter on one of the four menus at the top of an FMS page (ACTIVE, POSITION, SEC INDEX, DATA; each says "combo box"), then on the page in the list that opens under it. The **Go to MFD page** list reaches the same pages. FUEL&amp;LOAD is under ACTIVE, the status page under DATA.
- **The A350 has no PROG page.** It keeps a flight's progress under POSITION. POSITION/REPORT has the waypoint you passed with its time and level, the next two with their estimates, the outside temperature and wind, fuel on board, the next step climb, and the destination with its time, distance and fuel. POSITION/MONITOR has the navigation accuracy and BRG / DIST TO.
- A new page says its title once and takes you to its own first line; the window opens on that line too. Above it, every page starts with the same few lines: the menu that names the system the MFD shows (FMS 1 or FMS 2, ATC COM, SURV, C/L MENU, FCU BKUP), the flight number, then the FMS's four menus (ACTIVE, POSITION, SEC INDEX, DATA) or another system's page keys. They are still in the list: press Up, or Home for the first of them. A key that changes the rows of its own page, as a runway on DATA / AIRPORT or **NEW WPT** does, takes you to the first new row; **RWY LIST** takes you back to the runway you came from. Boxes the page draws under one name are numbered (*"PLACE 2"*, *"BRG 3"*, *"UTC DIFF H 2"*, *"AURAL ALERT 2"*).
- The title is not a line of the list: the window's own title holds it (your screen reader's "read title" key says it, with TMPY when the temporary flight plan is up). A menu that opens takes you to its first item.
- **The aircraft sometimes asks before it acts.** SURV's transponder and TCAS **STBY** and its **SURV DEFAULT SETTINGS** key each open a question of the aircraft's own on the page, such as *"SELECT XPDR IN STBY?"*, with **CANCEL** and **CONFIRM \***. The question takes you to it as it opens, so you hear it at once; the two lines under it are **CANCEL** and **CONFIRM \***: press Enter on the one you want. Nothing changes until you answer. While a question is up, the lines it covers are not in the list, as a sighted pilot cannot see them either. A question that opens over another one reads alone, and the one under it comes back, and takes you to it, once the upper one is answered. After your answer you are back on the row that asked, or on the nearest row left if the page has changed.

Reading the flight plan: each F-PLN waypoint is one line with its leg, labeled by the page's columns. A constraint says whether it is met, for example "ALT 5000 (constraint met)". Press Enter on a waypoint to open its revision menu. Type an altitude constraint there in feet (20000): the aircraft takes no FL200, and shows "FL 200" itself. To clear a discontinuity, press Enter on the "DISCONTINUITY" line, choose **DELETE**, then insert the temporary plan (**INSERT TMPY**). When the window's title already says TMPY, insert or erase that plan before you open another waypoint's menu: a menu opened over a pending plan once stopped the aircraft's systems, and only loading the flight again brought them back.

The MFD's own symbols are said in words. An arrow between two words of a key is the mode it switches to, for example "SPD to MACH". A triangle before a word is a delta, as in "delta FUEL".

FCU BKUP, the last item of the MFD's application menu (the first line of the page), is the backup of the FCU and both EFIS control panels. Its keys stay gray and do nothing while the FCU works, as in the aircraft. Keys that share a name say their column, for example "SPD SELECTED, button" and "MAG HDG MANAGED, button".

Now and then BA catches a label while the aircraft is redrawing it. It then says "unreadable" instead of the label. The window keeps showing that line as it last read it, and the next refresh, or F5, brings the label back.

FMS messages, such as *"NAV ACCURACY UPGRADED"*, are spoken as they appear: by the window while it is open, and in the background while it is closed. The background ones have their own Monitor Manager row, "FMS messages (MFD scratchpad)".

The A350's normal checklists are on the MFD's C/L MENU (Alt+K in the window, or Output Ctrl+Shift+C). In the menu a checklist you have completed says so, for example *"COCKPIT PREPARATION, button, completed"*. In an open checklist each item is a check box, *"checked"* or *"not checked"*: Enter ticks it, and sensed items tick themselves.

Two keys you know from other aircraft open the MFD window straight on the A350's own page: Input Ctrl+N on RAD NAV (the navigation radios) and Output Ctrl+Shift+C on C/L MENU (the checklists). If the MFD is still typing your last entry, BA says so and stays on the page: press the key again.

**The notepad** (Alt+N) is the MFD's place for your own notes. The same key opens and closes it, so after each press BA says which it did, *"Notepad open"* or *"Notepad closed"*, as the display shows it. While it is open it covers the scratchpad's row, so the FMS message and CLEAR INFO are hidden until you close it, for a sighted pilot too. If a message stands there when you close it, you hear that message after *"Notepad closed"*, as the row shows it again.

- *"Notepad: ..."* is its box. Type a note in the scratchpad box and press Enter on that line: it holds up to 30 characters, and only what the KCCU has keys for (letters, digits, space and / . + -). Of a longer note BA says what the box kept: *"…, cut at 30 characters"*.
- Backspace or Delete on the box empties it.
- **Saved notes** opens the list of your notes, oldest first; Enter on one brings it back into the box. The aircraft shows five of them at most.
- **Close notepad** closes it; so does Alt+N again.
- ATC COM's pages have no box: there it says *"Notepad open, no box on this page"*.

**ATC COM** (Alt+A) holds the datalink pages, each a tab:

- **CONNECT:** NOTIFY TO ATC logs on to a station, the active and next ATC, the maximum uplink delay and ADS-C.
- **REQUEST:** on the ground only CLEARANCE, DEPARTURE works: fill its GATE and D-ATIS CODE, then XFR TO MAILBOX passes it to the [mailbox](#a350-windows), where nothing goes out until you press SEND. VERTICAL, LATERAL, SPEED, WHEN CAN WE EXPECT, OTHER, ADD TEXT and the OCEANIC clearance stay gray on the ground. GENERIC is always gray on this aircraft.
- **REPORT & MODIFY** and **MSG RECORD**, the messages kept, with ALL MSG, MONITORED MSG, ERASE ALL and PRINT.
- **D-ATIS:** the airports from your flight plan, each with DEP, ARR or NONE, SEND REQUEST and AUTO UPDATE, and PRINT ALL and UPDATE ALL.
- **EMER:** MAYDAY, PANPAN and the other emergency reports, and ADS-C EMERGENCY.

### EFB tablet and OIS {#efb-5}

Each pilot has an EFB tablet and an OIS. Both open in the window the PMDG tablets use, and you read them in browse mode (see [The flyPad, PMDG and MD-11 tablets](planning-your-flight.md#the-flypad-pmdg-and-md-11-tablets)):

- **Input Shift+T** opens the captain's tablet ("A350 EFB"), and **Input Ctrl+Shift+T** the first officer's ("A350 EFB (First Officer)").
- **Input Alt+T** opens the captain's OIS ("A350 OIS"), and **Input Alt+Shift+T** the first officer's ("A350 OIS (First Officer)").

All four are also in the windows list (Input Ctrl+Shift+F). Output Ctrl+Shift+T stays the Cold Temperature Altitude Correction, as on the PMDG aircraft.

Ground services, the doors, the covers, failures and situations, saves, panel states, GSX and the aircraft's settings are on the tablet. The OIS keeps the performance pages, the loadsheet, the charts, the flight folder and the company messages. Fuel and payload load from either: the tablet's Ground Ops page or the OIS's LOADSHEET.

**No question of BA's own.** A press goes to the aircraft at once, also a press that changes the flight, such as a panel state, loading a save or starting a situation. Where the tablet or the OIS shows a question of its own, BA reads it first, in the aircraft's words, with the aircraft's own buttons. For example, a panel state from the tablet's quick menu asks *"Confirm Panel State 'Cold and Dark'"*, with **Cancel** and **Confirm**; it loads only once you press **Confirm**. A question the tablet or the OIS shows, and an OIS error line, is spoken at once, and an OIS notice that needs no answer waits for your screen reader to finish. So do the short banners the tablet slides over its top edge for three seconds, such as *"FAILED, PLEASE ENTER A SAVE NAME"* or *"Please import from Simbrief first."*. In a question's own box, such as the name of a new save, what you type counts as soon as you leave the box, with Tab or with Enter.

**Where a press leaves you.** A button that opens another page puts you on that page's title, which is read once. A button whose label changes with its result, such as COMPUTE, keeps you on it. The FAP window (Input Ctrl+Shift+F, FAP) works the same way. If the page changes just as you press, and what you pressed is gone, nothing is pressed and you hear *"The page changed, nothing was pressed."* (*"nothing was set"* for a value).

**The tablet.** Its header has three keys that are only pictures, which BA names: **Back** (to the Dashboard), **Notifications** and **Quick menu**. Its pages:

- **Dashboard:** the entries Charts, Flight Ops, Ground Ops, Throttle Calibration, Autosave, Failures & Situations, GSX, Notepad and Settings, then the cards Flight Info (with **Plan flight?**, which opens the flight planner), Performance Calculator, Weather and Ground Operations. The Weather card has a button for each airport of the flight (departure, destination, alternate), the shown one marked *"(selected)"*. Press one to show that airport's weather.
- **Flight Ops:** the SimBrief import, **Plan flight?**, the METAR and TAF, and **View Route Documents**, which opens the OFP section by section.
- **Ground Ops**, with three tabs. **Weight & Balance:** each load's planned box with its limit, and what is loaded; **Enter ZFW**, **Import Simbrief**, **Load With GSX** and **Load Aircraft**, whose choices, each with its time (for example *"Both: Real Time"*), load the aircraft. **Ground Services:** the doors (below), the connections (GPU, Chocks, A/C Cart, Air Cart, Avionics Bay Door, Avionics Bay Lights, Jetway, Ramp Truck, Luggage and Catering), each with its state, and pushback. **Maintenance:** each system with its status, then Covers & Panels, with **Covers** among its keys.
- **The doors** are in the Doors section of the Ground Services tab: first the keys **Arm All Doors** (**Disarm All Doors** once the slides are armed), **Loading Config** and **Close Doors**, then each door as a button with its state, front to back, for example *"Door 1L, closed"*, *"Door 1L, armed"* or *"FWD Cargo, in transit"*, then the RAT. Press a door's button to open or close it; its new state is read back.
- **Failures & Situations:** Situations and each ATA chapter are tabs, and only the chapter you open is read. Its name is a heading, so your screen reader's heading key moves between its parts. Each failure is a list holding its mode (Disabled, Instant or Dynamic); a failure the tablet marks as armed or active says so after its mode, for example *"Dynamic, armed"* or *"Instant, active"*. Each situation has its description and its choice. Between the tabs and the chapter come **Reset**, the key that sets all ATA chapters to dynamic, and the failure chance. While the tablet is still building its list, the window says *"Waiting for the aircraft failure list..."*.
- **Autosave:** AUTOSAVES and CUSTOM SAVES, each a heading. Each save is a button: press it to load the save. A custom save has its own keys to edit and delete it, each said with the save's name (*"DELETE JEDDAH"*). Creating a save asks *"Create New Save"*, with a box for its name.
- **Settings**, with the tabs Simulation, Aircraft, Equipment, External, Printer, EFB, Audio, Callout and 3rd Party. The aircraft may show Settings on one tablet only: if the captain's tablet has no Settings, open the first officer's (Input Ctrl+Shift+T). On 3rd Party, **Update Navdata** appears while the aircraft's navigation data is behind; once it is in, you are on the line with the new cycle. A setting the tablet grays says why, for example *"Standby Nav Display, Option managed by livery"*. A setting's line ends with the tablet's own hover text where it has one. A switch says nothing as you press it: you hear its name and its new state once the tablet has taken the press, for example *"Cabin Lights Persistence, off"*. That holds for every on/off switch of the tablet: the settings, the connections and covers of Ground Ops, and the quick menu's Noise Cancelling. A plain key, which has no state to read back, says *"Activating"* and its name as in the other tablet windows. The account boxes on the 3rd Party tab (SimBrief User ID, Hoppie Callsign and Say Intentions) follow the tablet's own **Streamer Mode** switch on that tab. With Streamer Mode off they read like any other box, with what they hold. With it on, each is a password box: you hear its name and how many characters it holds, for example *"SimBrief User ID, 13 characters"*, and you can still type into it. With Streamer Mode on or off, BA writes nothing an account box holds to its logs, and its own messages about such a box, such as *"SimBrief User ID not changed"*, name the box only. A box anywhere else that is named for an ID, a key, a logon or a password is always a password box.
- **Charts:** the lists read; the charts and the map are pictures. Enter on a chart opens it on the tablet, and its Pin button pins it or takes the pin off; the PIN category and the Pins button list the pinned charts, which are the OIS's clips. Terminal Charts needs your Navigraph account linked on the Settings page.
- **Throttle Calibration** and **Notepad**.
- **The quick menu:** Brightness, EFB Power, Noise Cancelling, Turnaround, Adjust EFB Mount, Notepad, Settings, Time Acceleration (OFF, 2x, 4x), the panel states (Cold and Dark, Ready for Takeoff, On APU, On GPU, and Custom Panel State, where you save and load your own) and Cabin Lights.
- **Notifications:** each notification with its time and its own remove key, and Clear history.

The tablet window reads only a tablet a pilot could see. While the tablet is hidden in the cockpit it says *"Tablet hidden in the cockpit"*, with that side's visibility key (for example **Captain EFB visibility**) to show it. While the tablet is switched off (its EFB Power key) it says *"Tablet off"*, with a **Switch the tablet on** button.

**The OIS.** Its FLT OPS MENU page lists every page in four columns: PERFORMANCE (T.O PERF, LDG PERF, LOADSHEET), DOCUMENTATION (OPS LIBRARY, which reads dimmed, TERML CHART, ENROUTE), MISSION (FLT FOLDER, FLT OPS STS) and UTILITIES (FLT OPS CLEAR / TURNAROUND). The menu at the top of every page holds the same entries, and eight shortcut keys that show only a picture, which BA names by the page they open: TERML CHART, ENROUTE, FLT FOLDER, LOADSHEET, T.O PERF, LDG PERF, OPTIONS and AOC.

- **T.O PERF and LDG PERF:** type your values into the boxes, and pick from the lists such as RWY COND. The AIRPORT and RWY rows open the airport and runway dialog: an ICAO box, SYNC FMS, SYNC SIMBRIEF and ACCEPT, then the runways and their intersections. After you type an airport, BA says its runways as they appear, for example *"4 runways: 12L, 12R, 30L, 30R"*, and a runway you press says *"(selected)"*. As it opens, BA says its title and puts you on its first control; as it closes, you are back on the row you pressed. Press COMPUTE: the results are spoken once they arrive, for example *"Results: V1: 144 kt, ..."*, or the OIS's error line, for example *"ERR: MISSING INPUT DATA"*. On T.O PERF, SEND TO FMS sends the speeds to the MFD's PERF page, where you confirm them.
- **LOADSHEET:** IMPORT SIMBRIEF, then SET ZFW and SET FUEL, each with four ways to load: INSTANT, REALISTIC - FAST, REALISTIC - REALTIME and LOAD WITH GSX.
- **FLT FOLDER:** the OFP, with a key for each of its sections. **FLT OPS STS:** SIMBRIEF IMPORT and what the flight holds so far; an entry still missing says so.
- **TERML CHART and ENROUTE:** the airport, clips and chart lists read; a chart is a picture. The AIRPORT, CLIPS and CHARTS keys each open a list or a panel: BA says its title and puts you on its first control, and back on the key you pressed once it closes.
  - **AIRPORT** with no airport chosen opens AIRPORT MANAGEMENT, with seven slots: FROM, TO, ALTN and ARPT1 to ARPT4. Each has a box for the ICAO code, the airport's name once it is known, a button for your flight plan's airport where there is one (*"FROM: use planned OMDB"*) and *"CLEAR FROM"*. BA says what the slot then holds, *"FROM: OMDB, Dubai Intl"*, or that the airport was not taken. **ACCEPT** closes the panel.
  - With airports chosen, **AIRPORT** opens the list of them: press one to use it, or the button *"AIRPORT MANAGEMENT"* above them to change them.
  - **CHARTS** opens the charts of the airport in use, for example *"OMDB, Dubai Intl"*: the categories, the available charts, each with SELECT and ADD CLIP, and your clips. **BACK** closes it.
- **AOC:** the company messages: inboxes, requests and reports.
- **OPTIONS:** the OIS's own options (boot time, cursor, message sound, chart sync).
- **FLT OPS CLEAR / TURNAROUND** asks the OIS's own question, *"Are you sure you want to start the turnaround?"*, with **CANCEL** and **START**.

When the aircraft pauses the simulation itself, the OIS shows why, with **RESUME FLIGHT**: press it in the OIS window to fly on; a dialog or panel left open does not hide it (see the pause call-out under [the callouts](#aircraft-specific-hotkeys-and-callouts-5)).

The OIS window reads only what a screen shows. While no screen shows that side's OIS, the window says why instead of reading the page, with one button that presses the cockpit key that brings it back: *"Screen off"* with the screen's power key (for example **Captain outer display**), *"Not shown: this screen shows the first officer's OIS"* (or the captain's) with that side's **OIS view offside** key, and *"Not shown: its screen shows the flight displays"* with that side's **display cycle** key while the key is available. A screen running its safety test says *"Screen starting: its safety test takes up to 30 seconds"*, and a failed one *"Screen failed"*, with no button. With the OIS moved to the center (OIS ON CENTER), the page reads as usual and its first line is *"On the center lower screen."*

### Special windows {#special-windows-5}

**Radio Management Panel: Input Ctrl+Shift+R.** The chosen RMP's screen as a list ("A350 RMP"): each radio's active and standby frequency and the squawk, kept up to date, and which radio this RMP transmits on (*"VHF1: active 118.575, white; standby 118.025, cyan; selected to transmit, green"*). The window opens with you on the list, "RMP screen", and the same key while it is open brings it forward and puts you back on the list. The **Side** box picks **Captain**, **First officer** or **RMP 3**. A letter typed on the list does not move you. Every key of the RMP is pressed from here: the Pedestal's RMP panels hold only the tuning fields and the audio controls (see [How the panels are organised](#how-the-panels-are-organised-5)).

You do not have to remember the window's keys. After the list, Tab reaches a **Squawk** box and then a row of buttons: **VHF**, **HF**, **TEL**, **SQWK**, **MENU** and **NAV** for the page keys, then **LOAD**, **MSG CLR**, **IDENT** and **STBY RAD NAV**. In the Squawk box, type four digits from 0 to 7 and press Enter: BA sets the code and, once the transponder shows it, says, for example, *"Squawk 4321"*. If it does not take the code, you hear what it shows instead, for example *"Squawk 4321 not set: the transponder shows 2000"*. *"Squawk unavailable"* means BA cannot write to the aircraft just now. Anything but four such digits says *"A squawk is four digits, 0 to 7."* Each button does what its Alt+letter key below does, and your screen reader says that key along with the button. IDENT opens the SQWK page, presses its IDENT key and reads the RMP's message back. The RMP's two arrows have no button: on the list, **Page Up** and **Page Down** press them, as in the MFD window.

To tune a VHF radio:

1. Press Ctrl+1, Ctrl+2 or Ctrl+3 to pick the radio line. From a button or the Squawk box these keys also bring you back to the list, where the digits are typed.
2. Type the frequency. The digits go to the cockpit RMP's keypad as you type; the leading 1 and the point are optional, so 2 1 9 is 121.900 and 8 7 is 118.700. A point you type is only for you: the A350 sets its own and ignores the keypad's. For the same reason an HF frequency below 10 MHz cannot be typed: 8.864 becomes 88.640, as the line read back tells you. The RMP never shows what you type, so Backspace deletes the last digit and tells you what is left.
3. Press Enter. The frequency becomes that radio's standby, and BA reads the line back (*"standby unchanged"* if the RMP refused it).
4. Press Alt+1, Alt+2 or Alt+3 to swap that radio's standby in. BA reads it back.

A frequency typed and not loaded is deleted when you press another key, for example *"272 cleared"*; a tune of the same RMP from its panel or the Surroundings window clears it too. Digits go to a radio only on a page that shows one, with the RMP's screen lit; anywhere else you hear *"Nothing here takes a number"* and nothing is pressed. If the aircraft stops taking the RMP's keys, *"The aircraft is not taking the RMP's keys: the entry was not finished. Type it again."* tells you that nothing was loaded; for a page key it is only *"The aircraft is not taking the RMP's keys."* Alt+T, then four digits from 0 to 7, sets the squawk on the fourth digit, wherever you are in the window. Escape cancels it, and so does going on to something else, such as another radio, line, page or RMP: you hear *"Squawk cancelled"*, and the next digits go to the radio again. Alt+I is IDENT. Alt+V, Alt+H, Alt+L, Alt+N, Alt+U and Alt+Q press the VHF, HF, TEL, NAV, MENU and SQWK page keys and read what changed (TEL has no page, so it says *"TEL page: screen unchanged"*). Page Up and Page Down on the list, or Ctrl+Up and Ctrl+Down anywhere in the window, press the RMP's arrows, Alt+O its LOAD key and Alt+C its MSG CLR key, each reading back the lines that changed, or, for example, *"LOAD: screen unchanged"*. After each of these keys BA waits up to a second and a half for the RMP's screen to change and reads it back as soon as it does; if you press several quickly, only the last is read back. F5 refreshes. Escape closes the Side box's list when it is open, else the window. The microphone keys, volume knobs and receptions are on the Pedestal's RMP audio panels.

On the other pages each line says what it is and **Enter** presses it:

- **MENU** leads to the **Datalink Router**: **INIT**, **COM STATUS** and **VHF PROVIDER**, with **RETURN** to go back.
- **NAV**: the page is titled **STBY RAD NAV**, the backup way to tune navaids on the RMP when the FMS cannot. Its **LS** and **VOR** lines read grey and do nothing until you switch STBY RAD NAV on, as described below.
- **SQWK** shows the mode and the code, and **IDENT**.

To tune a navaid on the RMP:

1. Press **STBY RAD NAV**, the last button, or Alt+R. The button shows the state of the RMP picked in the Side box, *"STBY RAD NAV: On"*; from anywhere else in the window you hear it once the aircraft has taken it. *"STBY RAD NAV not changed: Off"* means it did not, and *"STBY RAD NAV unavailable"* that BA cannot read or write it just now. On an RMP whose screen is off or has no power nothing is pressed: *"STBY RAD NAV unavailable: the RMP is dark"*.
2. Press Alt+N for the NAV page, then Enter on **LS** or **VOR**.
3. Arrow to a frequency or a course: *"LS frequency: 110.90, white"*, *"VOR2 course: not set, amber"*. Type the value and press Enter: 108.00 to 117.95 for a frequency, the point optional, 0 to 360 for a course. BA types it on the RMP and reads the line back.
4. When you no longer need it, press STBY RAD NAV again to switch it off.

**While STBY RAD NAV is on, the FMS no longer tunes the navaids**, as on the real aircraft: the ILS or VOR you hear and fly is the one set on the RMP. Always switch it off again afterwards, so that the FMS tunes your approach. If you close the window with it still on, BA says so once, for example *"STBY RAD NAV still on: Captain"*. In normal flight, tune navaids on the MFD instead (POSITION, NAVAIDS).

Note that Ctrl+Shift+R in Output mode reads your last landing rate instead.

**Display windows: Output Alt+P, Alt+N, Alt+E, Alt+S, Alt+I and Alt+Shift+N**, as on the Fenix. Each opens a live window of one display: the display as a list you read with the arrow keys, kept up to date every second while you stay on your line, then, with Tab, the cockpit controls that change it, each saying its state (*"LS: On"*) and pressing the cockpit's own button. F5 reads it now; Escape closes.

Each display is read from the screen that shows it. The A350 moves a display to another screen when one fails or you use the display transfer keys, and the window follows it:

- Shown on its own screen, the window starts with the display itself.
- Shown on another screen, the first line says where, for example *"On the center lower screen."*, and the display follows.
- While its screen starts, the window reads the screen's own words, such as its safety test notice.
- Shown on no screen at all, the window says *"Not shown on any screen."*
- While an OIS is on the center lower screen (OIS ON CENTER), it covers that whole screen: that side's MFD reads from its outer screen, for example *"On the captain's outer screen."*, and the other side's MFD says *"Not shown on any screen."* until that side's DISPLAY CYCLE key puts it on its outer screen.
- While a display is dark, its window shows one line saying so, the same line as the ND, MFD, mailbox and RMP windows: *"Dark: its screen is off or has no power."*

The E/WD and SD windows put where they are shown first too. The SD window then names the page.

If the A350's own software stops, every display freezes on its last picture and the aircraft shows its own crash window. BA reads that window out once, in the aircraft's words, for example *"The WASM module has encountered a fatal error and stopped responding. Manifest ID 1234567890. This crash has been submitted automatically."*, and while it shows, those words are the first line of every A350 display window, the MFD, RMP and mailbox windows too: the lines below them are the frozen picture, not the aircraft now. That first line also ends with the web address of iniBuilds' reporting guide, which is not spoken. Nothing in the cockpit works again until you load the flight again; once it is loaded, the windows read the displays again and a later crash is read out again.

- **PFD (Alt+P):** the flight mode annunciator first, then speeds, altitude, heading and messages. After the flaps come the speed brake and the ground spoilers, while the PFD draws them: *"Speed brake: half, green"*, *"Ground spoilers: armed, cyan"*, *"Ground spoilers: extended, green"*. With the air data or the inertial references failed, it says what the PFD then shows: *"ISIS SPD"*, *"BKUP ALT"*, *"GPS track: 039, true"* in place of the heading. Under it: FD, LS, VV, Baro STD (push), Baro QNH (pull), Baro unit and a QNH box (type, then Enter), then the **Side** box, last as in the ND window, which picks the captain's or the first officer's PFD and EFIS.
- **ND (Alt+N):** the ND with every function of it, described below.
- **E/WD (Alt+E):** the upper display alone: the engine block, with the frame the aircraft draws round an engine (*"Engine 1 alert frame: amber"* for an engine with an alert, *"Engine 1 start sequence: in progress, white"*), the ATC mailbox when it shows a message, every warning display line with its color, the ECAM cursor (*"selected"*) and each action box (*"to do"*, *"done"*). The SD page and its permanent data line are the SD window's (Alt+S). Under it: T.O CONFIG, both pilots' CLEAR and C/L, RCL LAST, RCL ALL, the EMER CANC guard and EMER CANC, ABN PROC, DEFRD PROC, MORE, DISPATCH and both pilots' wheel up and down. A wheel press says the line the cursor came to. Where the list goes on past its place, *"More above, green"* or *"More below, green"* says so.
- **SD (Alt+S):** the page shown with its values named. Under it: the page keys ENG to VIDEO and the SD knob (push, up, down). Each page is read as the SD draws it, so the list follows a page key straight away. ALL steps through the pages one press at a time, from ENG to VIDEO and then C/B, and you hear the page it came to (*"System display page: Door"*). For a few seconds after it the SD shows a menu of the pages, read as one line before the permanent data: *"Page menu: ENG, DOOR, WHEEL, …; on DOOR"*. The menu covers part of the permanent data (the temperatures, the times and the gross weight), so those lines are away until it goes. The C/B page can only be reached with ALL, and the aircraft draws no circuit breakers on it: it reads *"CB, amber"* and nothing else. On a STATUS page longer than one page, its last line is *"PRESS STS FOR NEXT STATUS PAGE"*, said without a color. On F/CTL the actuators of each surface are one line, each actuator by its hydraulic system's letter (G or Y) or *electric*, then its color, then *failed* where the page frames it in amber: *"Rudder actuators: Y amber failed, G amber failed, electric green"*. The flight control computers read the same way: *"PRIM: 1 green, 2 green, 3 green"*, with an X for a computer without power. The page draws them while a hydraulic system has low pressure, and at any time after MORE (a button under the E/WD window). On WHEEL the nose gear, the nose wheel steering, each main gear and each pair of brakes say their hydraulic supply the same way (*"Left main gear hydraulic supply: G amber"*; a pair of brakes on its accumulator reads *"Y ACCU green"*), and MORE adds each tire's pressure (*"Tire 3 pressure: 206 PSI, green"*). The A350-1000 has twelve brakes and tires, numbered 1 to 12 as the page numbers them, and says each side's brakes in one line with their two supplies, yellow then green (*"Left brakes hydraulic supply: Y green, G green"*). After a landing the page marks the hottest brake with an arc over its wheel, which reads *"Brake 12: hottest, amber"*: green, or amber when that brake's temperature is amber. In cruise the SD shows the CRUISE page by itself (it has no key): each engine's fuel flow and fuel used, the fuel check, the landing elevation, the cabin's pressure, altitude and vertical speed, and the cabin, cockpit and cargo temperatures, each named (*"Cabin altitude: 6820 FT, green"*). The cabin's temperature is a range, said as one, here and on the COND page: *"Cabin temperature: 19 TO 21 °C, green"*. While no hot air flows, as at the stand with the packs off, the COND page draws no range: it shows the cabin as seven zones, numbered from the front, each with its own temperature and an amber H over it (*"Cabin zone 3 temperature: 8 °C, green"*, *"Cabin zone 3: H, amber"*). STATUS pressed in cruise with nothing to show draws *"NORMAL"* for a moment, then the aircraft puts the CRUISE page back by itself. F/CTL also says where each surface stands, in percent of its travel to that side (*"Left elevator: up 55 percent, green"*, *"Rudder: neutral, green"*), and each wing's spoilers, numbered from the body outward (*"Left spoilers: 1 and 2 at 45 percent, green; 3 to 7 retracted, green"*). WHEEL says the gears and their doors (*"Nose gear: down, green; doors closed, green"*, *"in transit"* while they move), the spoilers, the brake pressure and the two brake accumulators (*"Yellow accumulator: 3500 PSI, green"*). HYD says how full each reservoir is (*"Green reservoir: 70 percent, green, in the green range"*). CAB PRESS says how far each outflow valve is open (*"Forward outflow valve: open 10 percent, green"*), whether the avionics extract valve is open, and the cabin altitude and vertical speed you select by hand (*"Cabin altitude target: 2000 FT, cyan"*). The electrical pages say what each transformer and external power source does and whether a battery is charging or discharging. Smoke is said with its place (*"Forward cargo: SMOKE"*). Not read yet in version 2: on F/CTL, while the flaps are out, where the ailerons rest: they droop with the flaps, and the page marks that position under each aileron.
- **ISIS (Alt+I):** the standby flight display. Its flags are said with their color (*"HDG flag, amber"*), and while it aligns, its countdown (*"INIT 41 s, red"*). Under it: STD/CHANGE, LS/DIR TO, MENU, Minus, MODE, Plus, Knob up, Knob down and the ISIS QNH box. A speed bug or an altitude bug that is on has its own row while the tape shows its place (*"Speed bug: 251 knots, cyan"*), and so has the altitude in meters.
- **SND (Alt+Shift+N):** the standby navigation display, with its keys and knob. Without the SND fitted the window, its status display and its keys say so: *"Standby navigation display is not fitted: the livery decides, and the tablet's Settings page shows it on its Equipment tab."*
- **The menus of the ISIS and the SND:** MENU opens the menu and leaves it, Knob up and Knob down go through its lines, and STD/CHANGE is the knob's push, which opens a line or confirms. The menu is the first row of the window, and after each key BA says the line that results, about 2 seconds later: *"Menu: SET SPD BUG 2, OFF"*, *"Menu closed"*. If nothing changed, you hear the same line again.
  - The ISIS's menu has two speed bugs, an altitude bug, DISPLAY METERS, SET BARO UNIT, DISPLAY NAV, DISPLAY FIX and MAINTENANCE. To set a bug, push on its line, turn the knob (1 knot or 100 feet a step), and push again. The screen does not show whether a value is being set: if a turn changes the value, it is; if it goes to another line, push first.
  - A choice names the option a push takes first, then the other. The ISIS's also say each option's color: *"DISPLAY METERS: OFF chosen, white, or ON, cyan"*. Cyan is the option that was last confirmed. It may not be what the ISIS shows now, because DISPLAY METERS, DISPLAY NAV and DISPLAY FIX switch each other off. The menu line itself (*"Menu: DISPLAY METERS, OFF"*) says whether one is on. With DISPLAY FIX on, a row gives the fix: *"Fix: 359 degrees, 59 NM, cyan"*.
  - The SND's menu inserts, edits and clears waypoints and fixes. A position is entered field by field, the knob turning the value and a push going to the next: *"INSERT WPT: N 25 15.2, E 055 21.0, setting the latitude's degrees"*, then *"CONFIRM chosen, or MODIFY"*. With waypoints in the plan already, the new one goes under the last: *"Menu: INSERT below NEXT N2615/E05521"*. The SND then has a row for each waypoint, *"FROM: N2515/E05521, green"*, *"TO: N2515/E05121, white"* and *"NEXT: N2615/E05521, green"*, one for the way to the TO waypoint, *"To waypoint: 270 degrees, 217 NM, green"*, one for the leg after it, *"Next leg: track 074 degrees true, 224 NM, green"*, and one for a fix with its distance, *"FIX: 59 NM, green"*.
  - MODE goes through three states, whichever unit's key you press: each unit shows its own display, then the two are swapped, then the SND is dark. BA says what changes on both: *"Shows the standby navigation display"*, *"SND shows the standby flight display"*, *"SND is dark"*. Each window follows its unit, and with the displays swapped its first row says so. Without the SND fitted, MODE turns the ISIS's screen dark.
  - Minus and Plus dim and brighten their own unit, 5 percent a press: *"Brightness 95 percent"*.
  - While the ISIS's menu is open, or the ISIS shows the navigation display, its knob does not set the QNH, so a typed ISIS QNH is refused and BA says why. The altimeter window then sets the two sides only.

The other displays (the FCU display, the RMPs, the BAT display, the refuel panel's display, the HUD) are in the Displays section. The FCU display reads its windows under their own labels (*"Mach: 0.38"*, *"Track: 323 degrees"*, *"Flight path angle: -3.0"*), both baros, and both EFIS control panels' keys with each key's state, as their panel rows read it (*"Captain EFIS: CSTR On, WPT Off, …"*); the bearing pointer keys are VOR 1 and VOR 2, as on the panel (*"VOR 1 Off"*). A PFD line that flashes reads *flashing* and keeps its place: QNH above the transition altitude, STD below the transition level, an FMA mode that flashes for attention such as LVR CLB. The displays' symbols are read too, not only their text: on the ND the selected heading (*"Selected heading: 284, cyan"*, or *"Selected track: 284, cyan"* while the FCU is in TRK/FPA, as the PFD says it, in the ND window and the Displays section alike) and the safe altitude (*"MORA: 2500 feet, magenta"*); on the HUD its speed, speed target, altitude, selected altitude, heading, the selected heading while it lies beyond the edge of the glass (*"Selected heading: 250, green"*), pitch, bank, QNH, ground speed, FMA, the minimum (*"Minimum: BARO 229, green"*), with METRIC ALT on both altitudes in meters, its heading and pitch scales, and where the flight path vector sits, wings level (*"Flight path vector: on the heading"*); on the standby flight display the heading; on the PFD the linear deviation from the vertical profile and the take-off trim reminder (T.O THS FOR). The PFD's symbols are read as well, each while it is drawn: on the speed tape the ends of the colored strips (*"VMAX: 340, red"*, *"VLS: 133, amber"*, *"V alpha prot: 152, amber"*, *"V alpha max: 141, red"*), the overspeed protection, the managed speed target and its margins in a descent, the short-term managed speed and the speed trend; on the attitude the flight director's bars, the slip index, the sidestick order, the yaw bar and the tail strike pitch limit; and the track and the LS course on the heading scale, the landing gear while it is down and locked, and the pitch trim, in its take-off range or out of it. On the ND they are the top of descent, the level-off in a climb, the speed changes, the decelerate point and the end of the vertical display's range, each with where it lies in the ND window (the vertical display places those it draws too: *"Vertical display: Decelerate point, magenta: 23 NM, 3500 feet"*), the LS course on the compass (*"LS course: 336, magenta"*), and the other traffic, with how far above or below you it is and whether it climbs or descends (*"Traffic KNE205, 700 feet above, descending, speed 195, white"*). Not read yet in version 2: on the system display a generator's state symbol on the ELEC pages, whether the cabin is climbing or descending, and the rudder's travel limits. The ND also reads the flap 1 and flap 2 points, the latest places to select those flaps on the approach, amber when you would be too fast there (in the ND window, where each lies), and the cross-track error (*"Cross track error: 0.6 NM right, green"*); the HUD, in flight, the vertical speed, the LS block, the guidance cue, the flight path vector's drift such as *"1.5 degrees right"*, the radio altitude and the approach slope. The marks on its speed tape read as the PFD's do (*"Green dot: 195, green"*, *"VLS: 146, green"*, *"Speed trend: decreasing to 222 knots, green"*), a speed you selected as *"Selected speed: 190, green"*, and so do the localizer, the glideslope and, with the wings level, the slip index. Beside the flight path vector the HUD draws two marks the PFD does not have: the energy chevrons (*"Energy chevrons: above the flight path vector, green"*: the aircraft has energy to gain speed; below, it is losing it) and the speed error bar (*"Speed error bar: 4 knots below the target, green"*). On the PFD and the HUD, while the vertical profile lies on the altitude tape, the linear deviation is said in feet (*"Linear deviation: 270 feet below the profile, green"*, or *"on the profile"*); beyond the tape the aircraft writes it in hundreds of feet, 99 at most, which reads *"2800 feet below the profile"* or *"9900 feet or more"*. The standby displays read the LS deviations and the standby navigation display's heading. Not yet checked in version 2, so they may read or not: on the ND the level-off in a descent and the intercept point, and on the HUD the marker beacons.

With LS on, the PFD says the localizer and glideslope deviation in dots, with the side: *"0.2 dots left of localizer"*, *"On the glideslope"*. Beyond the end of a scale it says *"More than 2 dots right of localizer"* or *"More than 2 dots below glideslope"*. The side is where the aircraft is, not the beam: *"left of localizer"* means you are left of the centerline, so fly right while you fly toward the runway (flying the opposite way, it is on your other side), and *"below glideslope"* means you are low. With no signal on a scale, for example no glideslope on the ground far from the threshold, that scale says nothing. A satellite approach, such as an RNAV approach the aircraft flies in F-LOC and F-G/S, is said in the same words, and its LS block reads *"LS: FLS, OTHH34R 3.0 degrees, 12.5 NM"*: the runway, the slope and the distance. The aircraft offers no autoland on it. The standby flight display leaves its localizer marker at the end of the scale when it receives nothing, so there you hear *"Localizer: off scale or no signal"* unless a glideslope is received too. Output N says these lines with the LS block.

**First Officer: Output Shift+C.** Flows from cold and dark to securing the aircraft, with the aircraft's own checklists as its read-backs (the same words as the MFD's C/L pages, Output Ctrl+Shift+C). It switches off again what it switched on: the After Landing flow starts with *"Weather radar: OFF"*, as on the A380 and the A32NX (each side's WX key pressed only while it is on), and the Parking flow has *"LS buttons: OFF"*. It never chooses the baro unit: hectopascals or inches is yours, set with the QNH at *"Altimeters and standby instrument: set QNH"*. Before Start reminds you to *"Start ACARS"* just before the pushback clearance, and the Before Start Checklist ends with the same line, as on the other aircraft; it is the one line that is not the aircraft's own. See [The First Officer and Checklists](first-officer.md).

### Aircraft-specific hotkeys and callouts {#aircraft-specific-hotkeys-and-callouts-5}

The Output readouts are the A380's, from what the A350 itself shows:

- Shift+H, Shift+S, Shift+A and Shift+V read each FCU window as the FCU shows it, and say whether the speed, heading or altitude is managed or selected, for example *"FCU speed managed"*, *"FCU heading 293, selected"* or *"FCU altitude 6000 feet, selected"*. A V/S window showing dashes reads *"FCU vertical speed managed"*, as on the A380.
- Shift+4 reads VLS and Shift+6 VFE next; each says *"not available"* for a speed BA cannot read yet, and *"not shown"* while the aircraft computes none. Shift+5 reads the alpha protection and alpha max speeds: the A350's PFD shows no stall speed, and its low-speed bands start there. The aircraft keeps no figure for them, so BA reads them where the PFD's speed tape draws their bands: *"Alpha protection speed 152 knots, alpha max 141 knots"*. While the tape does not show them, as on the ground or well above them, it says *"Alpha protection not available"*. Shift+1, Shift+2 and Shift+3 read green dot, S and F speed off the captain's speed tape (*"below the speed scale"* while beyond its view, *"not shown"* while not drawn).
- D reads the distance to destination along the route and the time at your ground speed; Shift+D the distance to the top of descent.
- Ctrl+W reads the ND's TO waypoint in the Fenix's form, the ND's own items without their colors: *"53N030W, 102 degrees, 283 nautical miles, 14:47"*, leaving out what the ND does not draw (*"No TO waypoint shown"* with none). Ctrl+0 reads the approach capability as the flight mode annunciator shows it, also without colors: *"Approach capability LAND3 DUAL"*. A part drawn amber or red still says so, its color kept with its own part, for example *"Approach capability LAND3, amber; DUAL"* or *"RIKAL; 102 degrees, amber; 80 nautical miles"*. The display windows keep their colors.
- F and Shift+F read the fuel on board, W and Shift+W the gross weight and center of gravity, from the system display.
- X reads the squawk code, for example *"Squawk 6523"*. While the captain's RMP shows the transponder mode beside its squawk, X adds it: *"Squawk 1272, standby"*.
- With the FCU's METRIC ALT button on, Q and A read meters and the altitude callouts come every 300 meters, for example *"3000 meters"*.
- Ctrl+E turns the E/WD callouts off and on, saying *"E W D monitoring disabled"* or *"E W D monitoring enabled"*: it unticks the three E/WD rows (warnings, cautions, memos) together, or ticks all three again when all three are off.

What the A350 says on its own, each with its own row in the A350 Monitor Manager (Output Ctrl+M):

- Switches and selectors that something other than you moves, for example *"Seat belts: On"*, and lights as the cockpit lights them (*"BAT 1 fault light on"*, *"Master caution on"*). A light that only blinks says nothing. The ATC message light is the exception, because it is your reminder that a message in the mailbox still waits for an answer: you hear *"ATC message light on"* when it starts to flash, again every 15 seconds while it flashes, and *"ATC message light off"* once it has gone out. If it lights again after you put it out with its button, you hear it at once. Its row in the Monitor Manager is "ATC message light".
- *"pressed"* after a button's name, for a button with no light or state of its own. A knob you step says the value the cockpit then shows.
- The FCU speed, heading, altitude and V/S windows and each side's baro when they change other than by your own entry: *"Speed 250 knots"*, *"Heading 270 degrees"*, *"Altitude 12000 feet"*, *"Captain altimeter 1013 hectopascals"*, *"First officer altimeter standard"*. A QNH you type on one side is confirmed once (*"Captain altimeter set 1015 hectopascals"*); the other side following it to the same value says nothing, and you hear it only if it ends at another value. A baro unit changed with the cockpit's own selector moves both sides and is said by the two altimeter sentences in the new unit (*"Captain altimeter 29.92 inches"*, *"First officer altimeter 29.92 inches"*); a side on STD with no preset in view says its unit row instead (*"Captain baro unit: in Hg"*). While the emergency descent flies, the aircraft turns the heading window itself; you hear the heading once, when it has settled. A speed or heading you dial while the window is managed is a preset, and you hear it a second or two after you stop turning (*"Speed 220 knots, preset"*).
- *"IRS aligned"*, once, as the last IR that is on finishes aligning.
- The take-off speeds as the FMS takes them (*"V1: 142 knots"*), and *"V1"*, *"Rotate"* and *"V2"* on the take-off roll.
- The approach minimums as PERF APPR takes them: *"Baro minimum 520 feet"*, *"Decision height 200 feet"*, *"No DH"*, and *"Baro minimum cleared"* when one goes, for example when you enter the other (the A350 keeps one) or change the approach. The FMS's own reset after landing says nothing.
- When the aircraft pauses the simulator itself, why and where to resume: *"Top of descent pause. The simulation has been paused. Resume with RESUME FLIGHT on the OIS."* The aircraft pauses at the top of descent when **Pause at Top of Descent** is on, on the Simulation tab of the tablet's Settings page. Open the OIS window (Input Alt+T) and press RESUME FLIGHT. Loading a save from the tablet's Autosave page also holds the simulator, for some 40 seconds, and it goes on by itself: *"Sim paused"*, then *"Sim unpaused"*. The row in the Monitor Manager is "OIS pause alerts".
- During a BTV rollout, the distance to the exit and the runway left, as on the A380: *"500 meters to exit"*, *"300 meters runway remaining"*.
- Where the thrust levers, flaps and speed brake went (*"All thrust levers Climb"*, *"Spoilers 40 percent"*).
- The runway condition knob when it is pulled, turned or pushed in the cockpit and not from BA's rows: *"Runway condition menu open: 6, dry"*, *"Runway condition menu shows 5, wet, good"*, *"Runway condition 5, wet, good"* (its own row, "Runway condition call-outs"). What BA says after you press or step its own three rows on the Autobrake panel is always said.
- The OIS's red cover banners, with its window closed, when a flight loads with the covers on: *"Engine covers are still in place."* and, on the ground, *"Pitot covers are still in place."* (row "OIS cover alerts"). Covers you put on or take off later are said once, as *"Engine and pitot covers: Fitted"* or *"Engine and pitot covers: Removed"*. Take the covers off on the tablet: Ground Ops, Maintenance tab, Covers.
- VHF 1 and VHF 2 frequencies and the squawk when they change, wherever they were changed: *"VHF 1 standby 121.900"*, *"VHF 1 active 121.900"*, *"Squawk 4321"*. A squawk you set in the RMP window is said once, by the window.
- Each door as it opens and closes, whatever moved it (the tablet, GSX): *"Door 1L open"*, *"Forward cargo door closed"*, and *"Fuel truck connected"*. The **Doors and Hatches** panel shows every door's state.
- Every E/WD line as it appears, with its color, from power-up on, behind three rows as on the Fenix: "E/WD warnings" (a line with red in it), "E/WD cautions" (amber, no red) and "E/WD memos" (everything else, the memo column whatever its color). A memo back within 10 seconds is not said again, and a line's color change is said once it has held for 3 seconds. A list you open with ABN PROC or DEFRD PROC says its title alone (*"ABNORMAL NOT-SENSED PROCEDURES, white"*), and *"NO DEFERRED PROCEDURES"* when it is empty; its items are in the E/WD window (Alt+E). On landing, *"Reverse green"* once the reversers are out (its own row, "Reverser call-outs"). If you had unticked the old single E/WD row, all three start unticked.
- A warning or caution that was said and has been gone from the E/WD for a few seconds is said once more as cleared, without its color, behind its own row: *"ENG 1 FIRE cleared"*. A memo never is. It stays quiet for a line that went just after a CLEAR, C/L or EMER CANC press made in BA (from a panel, a window, a hotkey or the First Officer), for one a new warning or caution may have pushed off the screen, and when the E/WD loses power or a list you opened takes its place. A CLEAR or C/L pressed on real cockpit hardware cannot be seen by BA, so after one the line is still called cleared.
- Each flight mode annunciator change with its colors, for example *"FMA vertical: SRS, green"*.
- Managed and selected, in the A380's words, as the speed, heading and altitude change between them: *"Speed Mode: Managed"*, *"Speed Mode: Selected"*, *"Heading Mode: Managed"*, *"Altitude Mode: Selected"*, each with its own row ("Speed Mode", "Heading Mode", "Altitude Mode"). It is said once whoever pushed or pulled the knob: its button on the FCU panel, the **Altitude push** and **Altitude pull** buttons (and their kin) in the Ctrl+S, Ctrl+H or Ctrl+A window, a hotkey, or a change you did not make. When the First Officer pushes a knob, its own step says it (*"FCU speed: managed"*) and this callout stays quiet. The knob buttons do not show the mode; Output Shift+S, Shift+H and Shift+A tell you which one you are in. A push that changes nothing says nothing. V/S has none: the flight mode annunciator says V/S as it engages.
- The FMS's flight phase as it changes, as on the FlyByWire aircraft: *"Entering Takeoff phase"*, then Climb, Cruise, Descent, Approach and Go Around (its own row, "FMS flight phase call-out"). The main window's title shows the phase too. If you do not hear *"Entering Takeoff phase"* on the take-off roll, the FMS is still in preflight, which happens on a take-off without SRS: it then gives no pause at the top of descent and no ACTIVATE APPR.
- The flags and warnings the PFD raises, with their colors, for example *"PULL UP, red"*, *"ATT, red"*, *"TCAS, amber"*, *"AUTO BRK OFF, amber"*, *"DECEL, green"*, and the automatic emergency descent's *"AUTO EMER DES IN 12 S, red"* then *"AUTO EMER DES ENGAGED, red"*. Said once as each appears, each message with its own row (for example "RWY TOO SHORT call-out", "AUTO EMER DES call-out"); the PFD's own status display shows what is up now.
- FMS messages while the MFD window is closed.
- *"Next waypoint 53N030W, 283 nautical miles, 14:47"* as the ND's TO waypoint changes in flight: the name, the distance and the time as the ND draws them, in Ctrl+W's words without the track, and only what the ND draws (*"Next waypoint NOLRU"* when it shows only the name); quiet on the ground and in the flare (its own row, "Next waypoint call-out", ticked from the start; if you untick it, it stays unticked).
- In the air, the ND's messages, as each appears and goes, with its color: *"ND message: NAV ACCUR DOWNGRADED, amber"*, then *"ND message gone: NAV ACCUR DOWNGRADED"* once it has been away for 5 seconds, so a flag that flashes says nothing (its own row, "ND messages"). On the ground they stay quiet: the flags of power-up, IRS alignment and the ADIRS going off are not announced. The ND window (Output Alt+N) still shows them. What stands as you lift off is not announced either, and nothing is said gone after touchdown. While the captain's ND is dark nothing is read from it, so its messages are not said as gone when it goes dark; after power returns, the ND shows nothing at all for about 45 seconds while it starts up, and that counts as dark too; once it shows anything, what it shows is taken quietly, and so is every change for the first 20 seconds, while its flags come up and flash. Turning the ND mode knob is quiet too, for 5 seconds while the ND redraws: Plan does not show HDG or MAP NOT AVAIL, and they are not said as gone, nor again when you turn back. A message you never heard announced, because it came up during one of these quiet times, goes quietly if it goes within half a minute. The MFD's own message line may say the same event too, as on the Fenix. MODE CHANGE and RANGE CHANGE, which follow your own knob, are never said.
- A new ATC message in the mailbox, read once: *"ATC message: 2132Z FROM VCBI."*, then the page shown, in the display's own words and without colors (its own row, "ATC uplink call-out"). A message of more than one page ends with the display's own page count, for example *"PGE 1/3"*, and only that page is read: read the others in the mailbox window (Input Ctrl+Shift+D), where **Page Down** and **Page Up** turn the page. A message that arrives behind the one shown is counted in the display's own words, *"Another ATC message, MSG 1/2"*: its Next message button brings it and says *"Message 2 of 2"*. A request you passed to the mailbox yourself is not read; *"ATC message light on"* stays on its own row.
- *"TCAS: Climb. Fly vertical speed plus 1500 feet per minute."*: the TCAS's advisories in its own words, with the vertical speed its guidance commands, as they sound; *"Traffic"* and *"Clear of conflict"* on their own.
- *"Printer: FM ACTIVE TAKE-OFF DATA"* with the printout's title, a moment after the printer runs.
- A display the aircraft moves, or a screen that fails or goes off, with nobody pressing a display key (its own row, "Display reconfiguration call-out", ticked from the start): *"Captain's inner screen failed."*, *"Center lower screen off."*, *"Engine and warning display now on the center lower screen."* It stays quiet for 5 seconds after you press a display key through BA (a failure still speaks), and when more than three screens change at once, as the aircraft powers up or down.
- *"Call-outs from the first officer's PFD."* while the captain's PFD is shown on no screen: the call-outs and the Output readouts then follow the first officer's PFD and ND, and *"Call-outs from the captain's PFD."* when they go back (same row).
- *"A350 module stopped responding: its displays and controls no longer work"* if the aircraft's own software stops (its displays freeze and nothing you press works), and *"A350 module responding again"* if it recovers. A paused simulator never counts.

**What cuts in, and what waits.** Most callouts wait for your screen reader to finish what it is saying. A few cut in at once: a new red E/WD warning, a red PFD flag such as *"PULL UP, red"*, a red ND message, a TCAS advisory that commands or watches your vertical speed (Climb, Descend, Monitor vertical speed and the others), V1, Rotate and V2 on the take-off roll, the aircraft's own pause alerts, a question the tablet or the OIS itself shows, and an OIS result or error line. When one moment brings several, the first red line cuts in, the other red lines follow right behind it and then the rest in order, so they never cut each other off; and since one failure often shows red on the E/WD and the PFD a moment apart, a red line that comes within 4 seconds of another one that cut in, or of a TCAS advisory, waits its turn, so it never cuts off the vertical speed the advisory commands. Amber lines, *"Traffic"*, *"Clear of conflict"* and the OIS's notices always wait. A muted row says nothing either way.

### The ND and its airport map (ANF) {#a350-nd-window}

**Output Alt+N** opens the ND window, with every function of the ND in one place: the A350's airport map (the ANF, its version of the A380's OANS) and Brake To Vacate live on the ND, and this window reads the ND line by line, does what a click does there, and holds every EFIS button that changes it. (Ctrl+Shift+B, the A380's airport map key, no longer opens it.) The ANF needs your Navigraph account linked on the tablet (Settings, 3rd Party tab, Navigraph Login); without it the ND says *"ARPT NAV NOT AVAIL (NAVIGRAPH)"*, and Brake To Vacate still works by distance on the LANDING tab.

- **The list comes first**, as on the Fenix's ND window; Tab moves through the controls after it: the text box, **ND mode** and **ND range**, the EFIS buttons, the BTV row, then **Side**, which picks the captain's or the first officer's ND and EFIS.
- **ND mode** and **ND range** are that side's own EFIS knobs. The range's Zoom positions show the airport map. On Arc and the Rose modes the map follows the aircraft; **Plan** lets you look anywhere, and at other airports.
- **The EFIS buttons:** CSTR, WPT, VORD, NDB, ARPT, VOR 1, WX, TERR, TRAF, VOR 2 and TAXI, each saying its light (*"CSTR: On"*) and pressing that side's own button.
- **The list** holds what the ND shows, then every name on the map with where it lies, nearest first: *"Stand A7, cyan: 2 o'clock, 75 m"*, *"Taxiway M6, yellow: north west, 75 m from the map's center"* on Plan, *"Runway end, yellow: 12 o'clock, 3.1 km"* for the name END at the runway's far end, *"Flag: 3 o'clock, 205 m"*, *"Cross on runway 16R/34L: 6 o'clock, 1.5 km, off the screen"*, which names what the cross or flag marks. A name marked *"off the screen"* is known but needs the map moved first. Traffic reads how far above or below you it is and whether it is climbing or descending, with its color and where it is (*"Traffic 900 feet above, climbing: 12 o'clock, 17 NM, white"*), and with FLT ID DISPLAY ON ND on (MFD, SURV, TRAFFIC) the flight ID, speed and wake category. The vertical display says where each waypoint lies on its scales: *"Vertical display: DB423, white: 6.9 NM, 8000 feet"*, with the altitude limit drawn at it: *"Vertical display: MISOX, green: 11 NM before the map's center, 7200 feet; at or above 6000 feet, white"*. On Plan it shows the flight plan on both sides of the waypoint the map is centered on, so each distance is before or after that center: with your weights entered, you can read the whole climb and the whole descent at the gate by moving through the F-PLN page (its **DEST** key goes to the arrival). The path's own symbols say what they are too: the speed change, the decelerate point, the top of descent, the level-off, and the points where the flaps go to 1 and 2 (*"Flaps 1 point, white"*, the figures drawn in a circle). On the ordinary ranges the list holds the waypoints the ND shows instead, with their color, clock position and distance (*"TVM, green: 3 o'clock, 190 NM"*), the radio navaids as *"Navaid ALF, cyan: 1 o'clock, 8.3 NM"*, and the **Aircraft symbol button**, which opens the same direct-to menu a sighted pilot's click on it does.
- **Enter** does on a line what a click does: a name on the map opens the ND's menu for that spot, whose items then come first in the list (SET LDG RWY, SET BTV EXIT or UNSET BTV EXIT, DECLUTTER RWY, ADD CROSS, ADD FLAG, MAP DATA, ERASE ALL CROSSES, ERASE ALL FLAGS, CENTER ON ACFT; DELETE CROSS or DELETE FLAG on a mark). A grayed item says *"grey"*: it does nothing now. Where a waypoint of your flight plan, a navaid or your own position lies on that spot, its menu opens instead and says first whose it is: *"Menu of OMDB30R, green"*. Listen for that name before you press DIR TO or DELETE, as they act on that point. DIR TO opens the DIR TO panel on the ND: the box *"DIRECT TO: DB587, yellow"* with its list button, the choices DIRECT, DIRECT WITH ABEAM, CRS IN and CRS OUT (the chosen one says *"selected"*, and a course choice brings its course box right after it, *"CRS IN: 244°"*), and **ERASE** and **INSERT** for the temporary flight plan. The last row of a menu, **Close menu**, leaves it without choosing anything; Escape still closes the whole window. When the menu closes, you are back on the line you opened it from. A list opened with a list button in the panel has no such row: press the same button again to close it. When no menu comes, you hear "No menu there". One press can open two menus over each other, the map's and a waypoint's: the one on top is read first, by its name, and the other follows as *"Menu of the map"*.
- **Functions button** opens the panel with its four tabs. **MAP DATA:** choose RWY, TWY, STAND or OTHER, then pick an item from the **Map item list button**, or type in the field; after a pick you are on the field, which shows it. MAP DATA shows the runway's lengths (*"RWY 34L TORA: 4250 M, green"*) and offers ADD CROSS, ADD FLAG and CENTER MAP ON (Plan only). **LANDING:** MODIFY RWY, LDG PERF CODE, the runway and its landing distance (*"RWY: none, green; ROW LDG DIST: none, green"* until one is set), and the distance for BTV. **ARPT SEL:** type an ICAO or IATA code or a city name, or press ORIGIN, DEST or ALTN, then DISPLAY AIRPORT (Plan only: in another mode the ND answers *"SET PLAN MODE"*; while the map loads, *"ARPT MAP LOADING"*. BA says such a message when your press brings it up); the airport's name reads yellow while it is only selected and green once shown. **STATUS:** the active and second airport databases, each heading with its value, and SWAP. While the panel is open, the Displays section and its hotkey read it in these same words. An entry that leaves a box as it was is said, as the ND itself shows nothing: *"No change, BTV EXIT AT: 435 M FROM THRESHOLD"*. The chronometer, started with the CHRONO button, reads *"Chrono: 1 minute 5 seconds"*, and past an hour *"1 hour 30 minutes"*, as the ND then shows no seconds.
- **Rose LS and Rose VOR** show no map. The list reads the receiver (*"Receiver: VOR1, 115.20, course 165, MIN, cyan"*) and then where you are, in the PFD's words: *"0.6 dots left of course"* or *"On course"* on Rose VOR, *"0.4 dots right of localizer"* and *"0.7 dots below glideslope"* on Rose LS. On a satellite approach (*"Receiver: FLS2, 3.0 degrees, course 335, OTHH34R, magenta"*) it says the glideslope only: take the localizer from the PFD. Left and right count along the course: if you fly the opposite way, a course you are left of lies on your left. While nothing is received, or with no course set, the ND draws no bar and the list has none. With **VOR 1** or **VOR 2** switched to VOR or ADF, on Arc and the Rose modes, that pointer's line says where its head stands: *"VOR1: MIN, 13.8 NM, pointer at 168 on the compass, white"* and *"ADF1: LEN, pointer at 338 on the compass, green"* give the bearing to the station. An ADF tuned to a frequency with no station reads *"ADF1: no station, green"*: the ND then leaves the needle where the last station had it, so do not steer by it.
- **The BTV row** arms Brake To Vacate in one step. It starts with the exits: **Read exits**, **BTV exit** and **Arm exit**, then **Landing runway** and **Arm runway**, then **Clear BTV**. **Read exits** fills the **BTV exit** list with the landing runway's exits, nearest first (*"Runway 22L exits: F 1052 meters, C 1338, P 1513"*). They are the aircraft's own: the exits its airport map lets you select for that runway, each at the distance the aircraft itself gives BTV for it, with END for the runway's end. They can differ from the Landing Exit window (Shift+X), which goes by the simulator's scenery. While the aircraft already holds the airport's map, the ND is not touched. If it does not, BA puts the map on the ND to make the aircraft load it: it turns that side's EFIS knobs to Plan and the Zoom range, and back, and says so first: *"Reading the exits: the ND goes to Plan, zoomed, then back to Arc, 20 NM."* Far from the airport the aircraft can take up to a minute to load the map: BA says *"The airport map is loading."* and waits, and if it takes longer than that, *"The airport map is still loading: try again in a moment."* You need not wait: **Escape** closes the window and ends what it was doing. BA then types nothing more, puts the ND back, and after **Arm exit**, **Arm runway** or **Clear BTV** says so, for example *"Stopped: the ND window was closed. ND back to Arc, 20 NM."* Should the aircraft's own exits not be readable, the list is read off the map's taxiway names instead, and BA adds *"Read off the map's names: approximate."* **Arm exit** reads them again, then arms the exit you chose: it sets the landing runway (on the map only when the LANDING tab does not already have it from your flight plan's arrival), types the exit's distance on the LANDING tab, checks that the field shows it and only then presses A/BRK, then reads the FMA back (*"BTV armed, exit B2, 2410 meters."*). When the ND's exit row shows more than the exit's distance, the read-back says it in the aircraft's own words, for example *"The ND shows TOO SHORT."*, which the aircraft shows when its stop line lies past that exit; the row is read before the ND goes back. With BTV already armed, it presses A/BRK off before it types the new exit and on again after it, so the autobrake is off for a few seconds. If the field did not take the distance, BA types it once more; if it still did not, BA leaves A/BRK alone and says so, for example *"Exit U not set: the ND did not take 1629 meters. A/BRK not pressed."*, or *"The autobrake is off now."* at its end when BTV was armed before: press Arm exit again. If the FMA does not show BTV afterwards, it says so, for example *"Exit L11 not armed: the FMA shows BRK MED, not BTV. Press Arm exit again."*: press Arm exit again. On the ground BTV cannot be armed: the A/BRK key arms the rejected takeoff autobrake there, so the FMA shows BRK RTO and the sentence ends *"BTV arms only in flight."* instead. Arm the exit once you are airborne. If the landing runway changed since your read, or the exit is gone, it says so and arms nothing: choose again. The box keeps the exit you chose, so after a refusal you can press Arm exit again. Until the BTV row's buttons are done, any other key or line of the window presses nothing and says *"The ND is still busy; press it again"*. At some airports a taxiway's name lies on top of the runway's on the map, so the map cannot set that runway; the window then says so and tells you to choose the runway in the MFD's arrival, which sets it on the LANDING tab. **Landing runway** and **Arm runway**, after the exits' controls, make another runway the landing runway; you need them only to switch, as the runway of your MFD's arrival is set already. The box lists the runways of your flight plan's arrival airport as the aircraft has them, with the landing runway selected. It holds them from the moment the window opens once the aircraft has loaded that airport's map; until then it is empty, and **Read exits** fills it. **Arm runway** sets the runway on the airport map, so the ND has to show the arrival airport: on the ground it shows the departure airport, and BA then sets nothing and says so, for example *"The airport map does not show KMIA, so runway 09 cannot be set there: choose runway 09 in the MFD's arrival."* **Clear BTV** takes the exit off and, with BTV armed, BTV with it. On the ground the aircraft keeps an exit typed as a distance, and BA says so: *"BTV off. The ND keeps the exit, 435 M FROM THRESHOLD."* Choose another exit, or take it off on the map, with the ND in Plan and a Zoom range on the arrival airport: Enter on an exit such as *"Taxiway L7"*, **SET BTV EXIT**, then Enter on it again and **UNSET BTV EXIT**. **BTV** at the end of the row says what is set.
- **The text box after the list** is for a field: type, then press Enter on the field. With nothing typed, Enter on a field clicks nothing and says *"Type the entry first"*. **Control plus an arrow** (on the list) drags the map that way (on Arc and Rose it springs back when let go, as it does for a sighted pilot). **Page Up and Page Down** are the KCCU's arrows, which move through an open list one entry at a time, also past its 4 rows; you land on each entry as it comes. **Backspace** is CLR, **Alt+X** the KCCU's ESC, **F5** reads now, **Escape** closes.

**Brake To Vacate:** select the landing runway in the flight plan, set the runway condition (Autobrake panel), set the ND to Plan and a Zoom range, press the taxiway's name on the runway and choose SET BTV EXIT, or enter a distance on the LANDING tab, then press A/BRK. The ND then shows the runway and its landing distance, the condition, the exit, the occupancy and turnaround times, and the FMA says BTV. An exit before the wet or dry stop line reads *"TOO SHORT"*.

### The FAP, the printer and the ATC mailbox {#a350-windows}

**Input Ctrl+Shift+F** opens the list of every A350 window, as it does on the Fenix: the **PFD**, **ND**, **E/WD**, **SD**, **ISIS** and **SND** display windows, the **MFD**, the **RMP**, the **Mailbox**, the **FAP**, the **Printer**, the **EFB** and **EFB (First Officer)** tablets, and the **OIS** and **OIS (First Officer)**, each naming its own key. **Enter** opens one, **Escape** closes the list.

**The FAP** is the flight attendant panel, read and pressed as a sighted pilot uses it, in the same kind of window as the OIS. It starts with its screen off: press *Wake the screen*.

- **The tabs** are Cabin Status, Lights, Temp, Doors/Slides and Water/Waste. Cabin Status also has a button for each of those pages; *Smoke Detect* has no page on this aircraft.
- **Cabin Ready** tells the cabin is ready: the button says On or Off, and the ECAM shows it. **Screen Off** turns the panel's screen off, on every page.
- **Lights:** **Zones** lists Cabin, Avionics Bay and Cargo Bay, each with its level. Press a zone, then Bright, Medium Dim, Low Dim or Off; the key at the zone's level says *current*. **Night Mode** and **Main On** set the cabin. The panel reads a level again when you come back to its page, and shows anything other than Off as Medium Dim then, for a sighted pilot too.
- **Cabin Presets**, on the Lights page, opens Lighting Presets: nine colors, from Deep Blue to Lavender Sky, then BRT, DIM and OFF and a **Brightness** slider, which moves with the arrow keys. *Light Status* under them says the selected color and the brightness. **Back** returns to the Lights page.
- **Temp:** each zone's temperature, front to back, and the requested temperature with its up and down keys, from 18 to 30 °C. With the overhead **Cabin temperature** knob away from its lowest position the panel says *"Temperature controlled by flightdeck"* in place of the keys.
- **Doors/Slides:** every door, with its state and color: locked with the slide armed (blue), locked with the slide disarmed (green), moving (amber), open (red). **Enter** opens or closes it; the panel refuses while the aircraft moves or an engine runs, and says so.
- **Water/Waste:** each waste tank and the water tank in percent, with the color its bar is painted (amber, then red, as a tank nears its limit), and **Refill Water** and **Empty Waste**, which work on the ground.

**The printer** window holds what the printer last printed, to read line by line, and shows a new printout as it arrives; **F5** reads it now, **Escape** closes. When BA cannot reach the printer, the window holds *"The printer cannot be read at the moment"* instead of staying empty, and F5 says so too. Printouts come from the MFD (ACTIVE, DATA, PRINTER: its PRINT keys and AUTO PRINT check boxes). On the Cockpit section's **Printer and Pen** panel, **Printer paper tear off** takes the paper off the printer and puts it beside the seat, and **Torn paper put away** removes it; each has a status line.

**The ATC mailbox** (**Input Ctrl+Shift+D**, the A32NX's DCDU key, or the list above, or Alt+M in the MFD window) is where the A350 shows its datalink messages, above the warning display. It opens with you on the list, and lists the message shown, line by line, with its time and station, how many messages there are (*"MSG 1/2"*), then its buttons: **Enter** presses one. A button that answers, sends, cancels or closes is pressed only for the message you last read. If another one has taken the mailbox, or you have turned to a page you have not read yet, nothing is pressed and you hear *"The message changed: nothing was pressed"*; read the message in the list, then press the button. Its lines read in the display's own words, without colors; a button the mailbox grays out says *"dimmed"*. A request you prepare on the MFD's ATC COM pages and pass over with XFR TO MAILBOX waits here with **SEND** and **CANCEL**; a message from ATC comes with its replies, such as WILCO, STANDBY and UNABLE. **SEND** and a reply go out to ATC, as they do for a sighted pilot. After you press a reply you are on **SEND**, which sends it. If another message comes while you are on one of these buttons, you are put on the new message's first line, never on a button; on **PRINT**, **RECALL** or an arrow you stay where you are. With no message the list says *"The mailbox is empty."*, above **PRINT** and **RECALL** when those are shown. **PRINT** prints the message, and the arrow buttons move between messages. **Page Down** and **Page Up** (or Alt+Down and Alt+Up) turn the pages of a longer message, saying *"Next page"* or *"Previous page"*; the list has no button for that, as in the MFD window. A longer message shows its page count as a line, for example *"PGE 1/2"*. The keys stop at the ends of the message: *"Last page"* on its last page, *"First page"* on its first, and *"No pages to scroll"* for a message of one page. *"MAILBOX NOT AVAIL"* is what it shows for the first 20 seconds after power-up and whenever the bus feeding it has no power. Output Alt+E reads its lines too. A new message from ATC is read out once whether this window is open or not (see the ATC uplink callout under [the callouts](#aircraft-specific-hotkeys-and-callouts-5)); the window itself stays silent.

### Things to know {#things-to-know-5}

- **Surroundings window frequencies:** the A350 has no stock COM radio, so Enter on a frequency in the Surroundings window tunes it as you would by hand: on the captain's RMP it goes to the VHF page and loads the frequency as VHF 1's standby, and Shift+Enter also swaps it in. BA reads the RMP back, as on the other aircraft: *"COM 1 standby 118.700"*. While one of the Pedestal's RMP panels is still tuning, you hear *"Tuning in progress, press Enter again when it finishes"* and nothing is sent; *"COM 1 unavailable"* means BA cannot write to the aircraft just now.
- **Pictures stay pictures.** The charts and maps on the tablet and the OIS are pictures. The tapes, attitude and symbols on the PFD, ND, HUD, standby and system displays are read as the values and names they show, but for the symbols version 2 does not read yet and those not yet checked in version 2 (all are listed under Displays in [Special windows](#special-windows-5)).
- **Options you have not fitted:** a control whose option is off says so when you press it, for example *"Fuel jettison is not fitted: the livery decides, and the tablet's Settings page shows it on its External tab."*: fuel jettison, the brake fans, the standby navigation display (*"Standby navigation display is not fitted: the livery decides, and the tablet's Settings page shows it on its Equipment tab."*) and the HUD.
- **A second autoland can leave the runway.** In eight autolands on version 2.0.0 the aircraft kept to the runway's centerline by itself on the first one after each of four flight loads, and swerved off at touchdown on all four later ones; two of those may have had another cause, a failure flown before. On the last one we recorded the rudder going almost fully over about a second after touchdown, with no control input seen from another program. Until this is better understood, load the flight again before the next autoland.
- **Not yet proven on version 2.** These are read or pressed as described above, but have not yet been tried in a flight on this version of the aircraft, so tell us how they go:
  - **Arm runway** in the ND window setting another runway: the one time it was tried, a taxiway's name lay on the runway's name and BA said so;
  - the pause when the autopilot drops under time compression.
- **After an A350 update, and after some BA updates,** BA prepares the displays again (a few seconds on a fast PC, half a minute or more on an older one); leave BA open until it says the displays are ready. If a display stops reading after an update, report it.

<nav class="guide-nav" aria-label="Guide chapters" markdown="1">

- [Previous chapter: Networks and Integrations](networks-and-integrations.md)
- [Next chapter: Boeing Aircraft and the MD-11](boeing-aircraft-and-the-md-11.md)
- [Guide contents](index.md)

</nav>
