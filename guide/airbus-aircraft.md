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
- [Synaptic A220-300](#airbus-a220)

</nav>

BA supports five Airbus aircraft: the FlyByWire A320neo (often called the A32NX), the Fenix A320 CEO, the FlyByWire A380X, the Headwind A330-900neo and the Synaptic A220-300. Three of them come from the same family of code; the A220 is a different design (it began as the Bombardier CSeries) and works differently, so it has its own section. The Headwind A330 is built on top of the FlyByWire A320, and the A380X is made by the same FlyByWire team, so once you have learned one of these three, the others will feel familiar. The Fenix is a separate product with its own way of working, and BA treats it differently in a few places.

A few things are true of all five:

- BA does not switch profiles by itself: choose the aircraft from the Aircraft menu before you fly (see [Choosing Your Aircraft](getting-started.md#gs-aircraft)).
- They all need the free MobiFlight WASM module to operate switches and knobs (see [What You Need](getting-started.md#gs-requirements)).
- The FCU windows work as described in [Autopilot Windows](takeoff-climb-and-cruise.md#autopilot-windows); this chapter covers the Airbus details.
- On the A32NX, the Headwind A330 and the Fenix, the MCDU line select keys are Ctrl+1 to Ctrl+6 (left) and Alt+1 to Alt+6 (right), or F1 to F12 with the alternate setting in [FMC Settings](planning-your-flight.md#planning-fmc-settings). The A380's MFD has no line select keys; you arrow to a line and press Enter instead (see its section).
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
- **Visual guidance and taxi guidance use widebody settings** on the A330: a heavier, faster approach profile and a slightly earlier turn cue when taxiing, to suit the longer aircraft.

## Synaptic A220-300 {#airbus-a220}

The Synaptic Simulations A220-300 is not built on the FlyByWire code, and its cockpit is not an A320's: it has a flight control panel (FCP) instead of an FCU, an EICAS with crew alerting messages instead of an ECAM, and an FMS driven from a keyboard. BA reads its systems from the aircraft's own data link, the same data its displays are drawn from. While that link is not up (the simulator still loading, the displays unpowered), readouts say "not available" rather than guess.

### Before you fly {#before-you-fly-5}

You need the A220, the MobiFlight WASM module, and the displays powered. Choose **Synaptic A220-300** from the Aircraft menu. Output Ctrl+M opens the A220's Monitor Manager, where you can mute any announcement.

### How the panels are organised {#how-the-panels-are-organised-5}

The sections follow the cockpit: **Overhead** in the order you work it (Electrical first, then Hydraulics, APU, Equipment Cooling, Fire Protection and on to the lights and signs), **Glareshield** (including the CTP Captain and CTP First Officer altimeter and minimums panels, Transponder and TCAS, and Flight Directors), **Center Panel** (Standby Instrument, Gear and Brakes), **Pedestal** (Engines, Flaps and Speedbrake, Trim and Parking Brake, Audio Control Panel) and **Utilities** (Simulation Options, Engine Data, Doors, IRS). Each panel starts with the switches you use every flight, and every guarded switch says so.

### Autopilot / FCP windows {#autopilot-fcp-windows-5}

The A220's knobs are turned for you, a click at a time, and read back, so a window's entry reaches the value you typed or tells you where it stopped:

- **Input Ctrl+S** speed, **Ctrl+H** heading, **Ctrl+A** altitude, **Ctrl+V** vertical speed or flight path angle, and **Ctrl+P** the autopilot window (autopilot, autothrottle, modes, flight directors).
- **Input Shift+1 to Shift+4 and Ctrl+1 to Ctrl+4** stand in for the push and pull keys. The A220's knobs have no pull, so each key is the A220 control that does that job, and a key never switches off a mode that is already on.
- **Input Ctrl+B** is the altimeter and minimums window: QNH in hectopascals or inches, the unit, Standard, and the BARO or RADIO minimums, each read back.
- **Input Ctrl+N** is the radios window: the navigation source, course, both NAV presets and AUTO or MANUAL tuning. The FMS tunes an approach's ILS itself on AUTO.

### FMS {#fms-5}

**Input Shift+M** opens the FMS window. It reads the FMS pages as text you arrow through, with fields you type into. **Alt+T** in the window lists the whole route in one window, and **Ctrl+C** on a waypoint copies its name to the scratchpad; committing it on a discontinuity or another waypoint then joins the route to it, as on the aircraft.

- **Climb, cruise and descent (PERF):** near the bottom, the active maximum speed, target speed and target altitude, and the next constraints. When a speed restriction can be cleared, **Clear active speed restriction** appears as a button.
- **Position report and flight log (ROUTE):** each value is read with its own label, or *"none"* while the aircraft has no value yet.
- **Winds (FPLN, WIND/TEMP):** winds cannot be typed on this aircraft. **FPLN WIND REQ** loads them, and the page then lists the climb, waypoint and descent winds.
- **Questions from the aircraft:** at start-up the A220 may ask about crash reports or a Navigraph sign-in. BA reads the question and its choices as buttons. Escape closes BA's window without answering.

### EFB {#efb-5}

**Input Shift+T** opens the EFB tablet. Its "FMS navigation database" button updates the FMS's database from Navigraph.

### Special windows {#special-windows-5}

These four are read from the aircraft's own data, with no AI and no API key. Each is a list you arrow through; it refreshes live, and Escape closes. A value the aircraft has not sent yet is left out rather than shown as zero.

- **PFD: Output Alt+P.** The flight mode annunciator, speed and V speeds, attitude, altitude, vertical speed, heading, altimeter, minimums, radio height and any warning showing.
- **Navigation: Output Alt+N.** The next waypoint, the navigation source, both NAV radios, bearing pointers, ground speed, wind, outside air and the transponder.
- **Engine and alerts: Output Alt+E.** Every crew alerting message first, warnings first, then the engine gauges.
- **Systems: Output Alt+S.** Status, fuel, hydraulics, air and cabin pressure, the APU, flight controls and trim, gear and brakes, and doors.
- **Electronic checklist: Output Ctrl+Shift+C.** The aircraft's own checklist, read item by item, with the items BA can do for you. Where a list is longer than the screen, such as the non-normal checklists, **Page Down** and **Page Up** move through its pages.
- **First Officer: Output Shift+C.** Flows from power-on to power-off and the aircraft's own checklists, whose lines tick themselves from the cockpit (see [The First Officer](first-officer.md)).

### Aircraft-specific hotkeys and callouts {#aircraft-specific-hotkeys-and-callouts-5}

- **Crew alerting:** new warnings and cautions are spoken as they appear, advisories after them, and on connecting you hear one line with the ones already showing. **Output Ctrl+E** turns these call-outs off and on.
- **Flight mode annunciator:** read from the aircraft's own autoflight data. Armed modes are said as "armed", and a change is spoken once it has settled. An approach downgrade is called above 50 feet. Every change is also written to fma.log in the logs folder.
- **Take-off:** *"Rotate"* at VR and *"V2"* at V2. The aircraft calls V1 itself.
- **Approach:** *"Localizer alive"* and *"Localizer within one dot"*, the cue the A220's procedures use for arming approach mode.
- **Gear, engine starts, IRS alignment and doors** are announced as they change, each with its own Monitor Manager checkbox.
- **Output Shift+1 to Shift+6** read V1, VR, V2, VREF, VAC and the flap speeds from the PFD. **Alt+F** reads the flight directors and what they are commanding. **D** and **Shift+D** read the distance and time to destination and the distance to top of descent from the FMS.

### Things to know {#things-to-know-5}

- **The A220 has no readable altimeter Standard state,** so at the transition altitude and level the First Officer reminds you to set the altimeters instead of setting them.
- **The full key list** is on the File menu, under Hotkey List, when the A220 is selected.

<nav class="guide-nav" aria-label="Guide chapters" markdown="1">

- [Previous chapter: Networks and Integrations](networks-and-integrations.md)
- [Next chapter: Boeing Aircraft and the MD-11](boeing-aircraft-and-the-md-11.md)
- [Guide contents](index.md)

</nav>
