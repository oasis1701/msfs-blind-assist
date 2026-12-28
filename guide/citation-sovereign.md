---
title: "Skyward Citation Sovereign+"
---

<div class="guide-part" markdown="1">

Chapter 3 of 3 in [Part 8: Aircraft Guides](index.md#part-7-aircraft-guides) of the MSFS Blind Assist user guide.

</div>

<nav class="chapter-toc" aria-labelledby="in-this-chapter" markdown="1">

<p id="in-this-chapter"><strong>In this chapter:</strong></p>

- [Before you fly](#c680-before)
- [How the panels are organised](#c680-panels)
- [The touchscreen windows](#c680-touchscreens)
- [Reading the PFD and the MFD](#c680-displays)
- [CAS and engines: Alt+E](#c680-cas)
- [The autopilot](#c680-autopilot)
- [Altimeters, radios and transponder](#c680-radios)
- [Reading the aeroplane](#c680-readouts)
- [The EFB](#c680-efb)
- [Loading a SimBrief flight plan](#c680-simbrief)
- [What BA says by itself](#c680-announcements)
- [The First Officer](#c680-first-officer)
- [MSFS 2020 and MSFS 2024](#c680-sims)
- [Things worth knowing](#c680-quirks)

</nav>

BA supports the Skyward Simulations **Citation Sovereign+** (the Cessna C680), on MSFS 2020 and MSFS 2024. It is a business jet with the Garmin G5000 avionics: two primary flight displays (PFDs), one wide multi-function display (MFD), and four touchscreen controllers between them, which is where most of the avionics are operated. Everything in the earlier chapters works on the Sovereign+; this chapter covers what is different. The complete key list is in the [Hotkey Reference](hotkey-reference.md#hk-c680) and in File, Hotkey List.

## Before you fly {#c680-before}

You need the Skyward Citation Sovereign+ and the MobiFlight WASM module, which BA uses to work the aircraft's switches. Pick **Skyward Citation Sovereign+** from the Aircraft menu yourself, before or after you load the flight.

The aircraft has no MobiFlight warning: if a switch never moves, check the module first (see [What You Need](getting-started.md#gs-requirements)).

Two settings are worth a look before the first flight:

- **Crew Seat**, in the Cabin and Options section: Pilot or Copilot. It decides which touchscreens your window keys open and which altimeter Output B reads. It is saved between sessions.
- **The cover alerts** on the aircraft's electronic flight bag (EFB): the pitot, angle-of-attack and wheel chock covers are fitted on a cold aircraft. Remove them on the EFB's Home page, or on Services, Ground, before flight (see [The EFB](#c680-efb)).

**On MSFS 2020, power up on the batteries and the auxiliary power unit (APU).** External power breaks the aircraft's whole electrical system for the rest of the flight. Start the APU on the batteries (see [Cold and dark to the APU](#c680-panels-cold-dark)).

## How the panels are organised {#c680-panels}

Press Ctrl+1 for the Sections list and Ctrl+2 for the Panels list. Each control is in the section for where it sits in the cockpit, and the controls are named in the words of the aircraft's own checklist. The sections go from the overhead down to the pedestal, front to back, then the circuit breakers, then the cabin and the options. Within a panel, the controls go from left to right, then front to back.

Coming from an airliner: the Citation's overhead holds only lights and signs. The systems an airliner has on the overhead are on the tilt panels and the pedestal: electrical, anti-ice and the gear in the Tilt Panels section; fuel, hydraulics, engine start, APU and pressurization on the Pedestal.

- **Overhead**: Exterior Lights (LDG, TAXI, RECOG, PULSE, ANTI COLL, WING, TAIL FLOOD); Cockpit Lighting (the PANEL, FLOOD and AUX knobs, and the Left and Right Cockpit Light knobs); Emergency Lights and Passenger Signs (EMER LTS, PAX SAFETY, SEAT BELTS).
- **Glareshield**: Autopilot and Flight Director (the autopilot controller and both COURSE knobs); Engine Fire (both ENG FIRE buttons and their bottles); Master Warning and Caution.
- **Instrument Panel**: Standby Instrument (its menu, knob and baro), with the Cabin Internet button beside it; Yoke (AP Disconnect, CWS, IDENT).
- **Tilt Panels**, left to right: Electrical (BATT, STBY PWR, AVN, ELEC, TRU, GEN, EXT PWR, APU GEN, BUS TIE, INTERIOR); Audio and Dimming (both sides in one panel: first the left side's PASS OXY, COM 1 121.5, the left MIC button and the display dimmers, left PFD, left touchscreen and left map, then the MFD and its touchscreens; then the right side's ELT, COM 2 121.5, the right MIC button, the right PFD, touchscreen and map dimmers); Landing Gear (the gear handle, then the handles below the tilt panels: both gravity gear handles, the nitrogen blowdown and the emergency brake); Anti-Ice (PITOT/STATIC, the engine and wing anti-ice, WING XFLOW, the windshield fan).
- **Pedestal**, front to back: Fuel (the boost pumps and crossfeed); Pitch Trim and Rudder Bias (the pitch trim, the secondary trim, rudder bias); Thrust and Autothrottle (the thrust and reverser levers, and AT, AT Disconnect and TO/GA on the levers); Flaps and Speedbrake; Hydraulics; Engine Start (the starters, RUN/STOP, STARTER DISENG, FADEC RESET, T/R EMER STOW); APU (the APU knob, APU BLEED AIR, MAX COOL); APU and Baggage Fire (APU FIRE, BAGGAGE FIRE, Second Bag Bottle, BAG HEAT); Pressurization and Bleed; Oxygen (the oxygen test buttons and the crew masks, from the side consoles); Cockpit Voice Recorder; Temperature (the cockpit and cabin temperatures); Control Lock and Trim (the control lock, aileron and rudder trim, the control disconnect handle, the parking brake).
- **Circuit Breakers** (MSFS 2024 only): one panel per bus, with every breaker on it, the left sidewall's buses first, then the right's.
- **Cabin and Options**: Cockpit Furniture (the side windows and their handles, sun visors, crew seats and armrests, cabinet drawers and the curtain to the cabin: see [Cockpit furniture](#c680-panels-furniture)); Cabin Lights and Music (the cabin overhead lights and their brightness, the entry light and the music volume, as on the touchscreen's cabin page, then the vanity and baggage bay lights); Aircraft Options (options the aircraft sets on its EFB, with no cockpit switch: Lock Throttle On Autothrottle, Separate Tiller Axis, Second Oxygen Bottle, and Active Noise Cancellation, the headset simulation: Off, When Seated or Always; the aircraft starts each session without it, so set it here); Crew Seat.

Each panel has a Status Display: press Ctrl+3 to move to it and read it with the arrow keys.

What the aircraft operates on a touchscreen or on its EFB, you operate there too. Radios, the transponder, the barometric settings and the flight plan are on the touchscreen windows. Doors, ground equipment, fuel and payload are on the EFB.

### How the controls behave {#c680-panels-behaviour}

- **Spring-loaded switches spring back**, as in the cockpit. STBY PWR Test is held for three seconds, then returns to Off. GEN Reset and APU GEN Reset return to Off. The APU's Start position returns to On after a second.
- **Guarded controls need their cover open.** Both ENG FIRE buttons, DUMP, the Left and Right Engine Hydraulic Pump switches, Rudder Bias, Secondary Pitch Trim, APU FIRE, BAGGAGE FIRE and Second Bag Bottle each have a cover row: open it first. A switch moved with its cover closed tells you so and where it stays, for example *"Left Engine Hydraulic Pump Cover closed, Left Engine Hydraulic Pump stays ON"*. A push button pressed with its cover closed says *"<name> pressed"*.
- **A push button is a button, a switch is a list.** Every push button of the cockpit is a button on the panels, also the ones that stay in or out: BATT, AVN, ELEC, TRU, INTERIOR, the autopilot controller, both FD buttons, BOOST PUMP, the anti-ice buttons, RUN/STOP, both ENG FIRE buttons, MIC, PRESS MODE, DUMP, BAG HEAT, AUX HYD PUMP and the rest. One press does what one push does in the cockpit, and the button's name says where it is now: *"Left BATT: On"*, *"Left ELEC: Norm"*, *"Left RUN/STOP: Run"*. Switches and knobs (STBY PWR, GEN, the lights, the bleed knobs) stay lists you pick a position from.
- **Buttons with no light of their own** say *"<name> pressed"*, for example FADEC RESET, IDENT and Baro STD. A button whose result you hear anyway stays quiet: the COM swap is confirmed by the new frequency, a COURSE knob by the course, a trim button by the trim.
- **A button with a light or a state shows it after its name**, for example *"COM 2 121.5: On"* while COM 2 is on 121.5, *"AT: Armed"*, *"Left ENGINE STARTER: Cranking"*, *"EXT PWR: Connected"*, or *"Lit"* and *"Out"* for STARTER DISENG, FADEC RESET, the MASTER WARNING and MASTER CAUTION buttons and the fire and bottle buttons. VNAV and Speed Units show theirs too. Your screen reader says the word "button", so no name ends in it.
- **When a press changes that state**, your screen reader reads the button's new name, for example *"Speed Units (knots or Mach): Mach"*, and that is the one confirmation. VNAV is the exception: you hear the armed vertical mode from the flight mode annunciator (FMA). **When a press changes nothing**, you hear *"<name> pressed"* after about three seconds, for example *"AT pressed"* when the autothrottle cannot arm with the engines off.
- **Typed fields** take a number and Enter. The units and range of each are in the hotkey list's PANEL NOTES (File, Hotkey List).
- **BA sends what the cockpit control sends and lets the aircraft decide.** If the aircraft keeps the gear handle down on the ground, BA says so.

### Cockpit furniture {#c680-panels-furniture}

The Cockpit Furniture panel, in the Cabin and Options section, moves what sits around you. Each item says where it is now.

- **Side windows**, left and right: Open or Closed. A window moves only on the ground with its Upper Handle and Lower Handle both Unlocked. Unlock both handles, then open the window; to shut it, close the window, then lock the handles. If you pick a window while a handle is locked, you hear which one, for example *"Left Side Window Upper Handle locked, Left Side Window stays Closed"*. After takeoff the aircraft closes an open window itself.
- **Sun visors**, left and right: Stowed or Deployed.
- **Crew seats**: a slider for each, from 0 (fully aft) to 100 (fully forward), and each seat's left and right armrest, Stowed or Deployed.
- **Cabinet drawers**, left and right, behind the seats: Closed or Open.
- **Cockpit Divider Curtain**, between the cockpit and the cabin: Open or Closed. It is open when the aircraft loads.

### Cold and dark to the APU {#c680-panels-cold-dark}

In the checklist's order:

1. **Tilt Panels, Electrical**: STBY PWR Test (held three seconds; then it springs to Off), STBY PWR On, Left and Right BATT on, Left and Right AVN on.
2. **Pedestal, APU**: the APU knob On. Wait a few seconds for its self test, then Start. Watch its RPM reach 100 percent on this panel's status display.
3. **Tilt Panels, Electrical**: APU GEN On.
4. **Pedestal, APU**: APU BLEED AIR on.
5. **Tilt Panels, Electrical**: INTERIOR on.

The touchscreens and the CAS (crew alerting system) come alive once the avionics have power. The [First Officer](#c680-first-officer) can do all of this for you.

## The touchscreen windows {#c680-touchscreens}

### What they are {#c680-gtc-what}

The Sovereign+ has four touchscreen controllers: an MFD touchscreen and a PFD touchscreen for each seat. BA opens each one as a window you read and press, a line at a time: the page title, the page's text, then one row per button. The windows follow your Crew Seat.

- Input **Alt+M** (or Shift+M) opens your MFD touchscreen.
- Input **Alt+P** (or Ctrl+Shift+R) opens your PFD touchscreen.
- Input **Alt+Shift+M** (or Ctrl+Shift+M) and **Alt+Shift+P** (or Alt+Shift+R) open the other seat's.

Inside a window, the **Window options** list (Shift+Tab from the touchscreen list) has three lines. Press Enter or Space on one:

- **Switch to the copilot's touchscreen** (or the pilot's) moves the window to the other seat's unit. You hear the new window title.
- **Freeze screen updates (Ctrl+Space)** holds the list and the Display, as Ctrl+Space does. The line ends "on" while frozen.
- **Hide radio and bottom bars (Ctrl+R)** hides those two bars, as Ctrl+R does. The line ends "on" while they are hidden.

### How to use them {#c680-gtc-how}

- **Up and Down arrows** move through the page; **Enter** presses the button you are on.
- **Letters and digits** press the on-screen keys while a keyboard or keypad is up; Backspace and Space work too. **Ctrl+V** types the clipboard on the on-screen keys, then reads the field.
- **Ctrl+Left** and **Ctrl+Right** step through the page's knobs; each says its name, its value, then what it does on this page, for example *"COM1 Freq, STBY 124.300, push: COM 1 or 2, hold: swap"*: turn it to tune, push it to choose COM 1 or COM 2, hold it to swap the frequencies. A volume knob says its level. The map knob says the display's range, for example *"Pane, Range, Range: 50 NM, push: Pan"*: turn it to change the range.
- **Ctrl+Up** and **Ctrl+Down** turn the knob you have chosen, and you hear what changed. Hold the key and the knob keeps turning, one step at a time, each step said; let go and it stops there. The map knob says the range the display now shows, for example *"Range rings: 6 NM, 12 NM"*, or on a chart its zoom, *"Chart zoom: 115%"*, where 100% fits the display. **Ctrl+Shift+Up** and **Ctrl+Shift+Down** turn its outer ring, in bigger steps.
- **Ctrl+Enter** pushes the knob, and **Ctrl+Shift+Enter** pushes and holds it (to swap a frequency). You hear the knob's new job or what the push changed.
- **Ctrl+Home** is Home, **Ctrl+Backspace** Back. On a home page, which has no Home button, you hear for example *"Already on MFD Home"*. **Ctrl+G** presses the message button in the bottom bar, whatever it shows now: MSG while there are system messages, otherwise CPDLC or ACARS. With Audio and Radios open, it closes that first.
- **Alt+arrows** pan the map, on a page whose map knob is in use.
- **Ctrl+F** finds text in the list; **F3** and **Shift+F3** go to the next and previous match.
- **F2** speaks the page title and its text without the buttons. **F5** re-reads; **Escape** closes.
- **Ctrl+Space** freezes the list and the Display, so you can review a page that changes every second or so, such as Traffic or a Nearest list. You hear *"Frozen"*: nothing changes or is spoken by itself, **F5** reads once, and your own presses still read their result. **Ctrl+Space** again goes live, and you hear *"Live"*.
- **Ctrl+R** hides or shows the two bars every page carries: the radio bar at the top, and XPDR, Back, Home and the message button (MSG, CPDLC or ACARS) at the bottom. They are listed after the page's own buttons. INIT, which shows in the bottom bar while the preflight Initialization is not accepted, stays listed with the page's buttons. Your choice is kept for every touchscreen window, also after a restart.

### What the rows say {#c680-gtc-rows}

- A toggle says *"on"* or *"off"*. A choice says *"selected"* on the chosen one, with its group's name, for example *"XPDR/TCAS Mode: Auto, selected"*; so does the current item of a choice list (PFD Settings, Wind) and, on MFD Home, the display this touchscreen's half shows. A tab says *"tab"*, and *"selected"* on the open one; after you press a tab, the cursor stays on it. An empty entry field says *"blank"*.
- A button starts with the heading it sits under, and on a table page with its column: *"Ignition, L: Normal, selected"* on Propulsion, *"Cockpit: Minus"* on Temperature, *"Lights: Overhead, off"* on Cabin Management. A value beside a named setting says the setting: *"Track Vector: 60 seconds"*, *"COM1: MIC, on"*. A button that is only a picture is named by it, for example *"Direct To"* on Active Flight Plan.
- A button that steps a value says the new value, for example *"Cockpit slider: 30%. Selected: 22 ° C"* after *"Cockpit: Plus"* on Temperature. At its stop it says the button's name again.
- A caption reads with its value: *"BRG: 182 °"*, *"Status: Ready To Execute"*. A list under column headings reads each value with its heading, for example on Nearest Airport *"BRG 182°, DIS 0.6 NM, APPR/RWY ILS 11129 FT, MYNN Lynden Pindling Intl"*. A slider reads where it sits, for example *"Cabin Rate slider: 17%, at Normal"*. A NOTAM message reads one NOTAM per row.
- While a popup is open, such as Audio and Radios or a keypad, only the popup and the two bars are listed, and the page title is the popup's.
- When the row you are on changes by itself, its new text is spoken.
- On **Active Flight Plan**, each leg is one row, for example *"ABEGI, at or below 4000 feet, angle -3.00 degrees, at 220 knots"*. *"Predicted"* is VNAV's own estimate, not a constraint, and *"not designated"* is a constraint VNAV will not fly. A leg's row ends *"(menu)"*: press the Applications key, or Shift+F10, to choose its Altitude or its Speed and angle box. Enter on a leg opens its waypoint options.
- From Utilities, Initialization, the Weight and Fuel and Takeoff Data pages show Next instead of Home in the bottom bar. Use Back, Ctrl+Backspace, to leave them.

<div class="callout warning" role="note" markdown="1">

**Warning:** On PFD Home, **Nav Source** changes the autopilot's lateral source (FMS, LOC1 and so on) on every press. Read the button's label before you press it with NAV engaged.

</div>

On MFD Home, **Map**, **Traffic** and **Weather** choose what this touchscreen's half of the MFD shows. The first press shows it; a second press opens its settings.

## Reading the PFD and the MFD {#c680-displays}

### What it is {#c680-displays-what}

Each touchscreen window has a **Display** list after its buttons: what the screen that touchscreen drives is showing, kept up to date. Press **Tab** to reach it. **F5** reads it again at once.

- Output **Alt+P** opens your PFD touchscreen with the cursor already in its Display.
- Output **Alt+S** opens your MFD touchscreen with the cursor already in its Display.

### The PFD {#c680-displays-pfd}

A PFD touchscreen's Display starts with the PFD itself, top to bottom:

- The flight mode annunciator, one line per slot, for example *"Lateral: HDG, LOC armed"*, then which of AP, YD and FD are on.
- The speed tape: airspeed (with Mach as the PFD shows it), and the speed target with its source, for example *"Speed target: 250 knots, Manual"*.
- The altitude tape: altitude, the altitude preselect (*"not set"* while the PFD shows dashes, until the preselect is first turned after power-up), the vertical speed, and the vertical speed target while VS holds one. With Meters Overlay turned on in the PFD's settings, the altitude and the preselect are each followed by their metres as the PFD shows them, for example *"Metric altitude: 13108 M"* and *"Metric preselect: 13106 M"*.
- Heading and the heading bug, north as 360 as the PFD shows it.
- The course pointer for the PFD's nav source, and the glideslope or glidepath pointer, in dots as the PFD draws them, for example *"Glideslope: pointer 1.2 dots above"*. A pointer above means the glideslope is above you: fly up.
- The baro, the minimums, and while VNAV has a path its target altitude, required vertical speed and the top of descent.

After those come the rest of the PFD screen: the angle-of-attack gauge (*"AOA 0.35"*, with amber or red when the gauge shows it), the VSPEEDS flag while not every V-speed bug is shown, the V-speed bug numbers the speed tape shows (*"Speed bugs: 105 AP, 99 RF"* on the ground), the active leg, the HSI's nav source and its boxes, the bearing pointers when they are on, the wind, true airspeed and ground speed, the radios, the timer and the clock.

### The MFD {#c680-displays-mfd}

An MFD touchscreen drives one half of the MFD, and its Display reads that half: a systems synoptic, the checklist, the Traffic page's labels and aircraft, the Weather page's labels, the navigation map's labels and its Flight Plan Text inset, or a chart's name and zoom. Choose what the half shows on the touchscreen itself, as in the cockpit: MFD Home's Map, Traffic, Weather and Charts, or Aircraft Systems for the synoptics.

- **Synoptics** read as sentences, for example *"Crossfeed valve: closed"*, with a figure's colour when it is amber or red (*"Right tank: 240 LBS amber"*). The Summary page reads each table row as one line, for example *"STABILIZER TRIM: CHECK amber"*.
- **GPS Status** reads its tables one row per line (*"EPU: 0.4 NM"*) and the satellites as one line.
- **Traffic** reads its labels, then each aircraft the page draws, one per line, the most urgent first and then the nearest: what it is (resolution advisory, traffic advisory, proximate traffic or other traffic), where it is as a clock position (12 o'clock is straight ahead), its distance, its altitude tag in hundreds of feet above (+) or below (-) you, and climbing or descending when it shows an arrow. For example *"traffic advisory, 1 o'clock, 3.0 NM, +5, descending"*. An advisory beyond the outer ring adds *"off scale"*. The list follows the page's range and its altitude setting (Normal, Above, Below or Unrestricted, on the touchscreen's Traffic Settings), and updates while you listen. With nothing drawn you hear *"No traffic shown"*.
- **Weather Radar** reads its mode, range, tilt, bearing line, gain and any banner such as *"RADAR FAIL"*.
- **The map** is a picture, so BA reads its labels and its **Flight Plan Text** inset: one line per leg with its course, distance, altitude, fuel, time and arrival. To turn the inset on, on the MFD touchscreen press Home, Map Settings, the Inset Window tab, then Flight Plan Text.
- **A chart** is a picture too. BA reads its name, its zoom and which way you have turned it, for example *"Chart turned: 90 degrees right"*.
- **Page Up** and **Page Down** scroll the Flight Plan Text inset: BA opens the touchscreen's Flight Plan page if it is not open, presses its own arrows, and reads the new lines. Where nothing scrolls, you hear *"Nothing on this display scrolls"*.
- **Enter** on an airway line expands it (or collapses it) and reads it again.

After the Display, an MFD touchscreen has a **Top strip**: the MFD's navigation data bar, for example ground speed, desired track and arrival time.

## CAS and engines: Alt+E {#c680-cas}

Output **Alt+E** opens the CAS window: the CAS messages, warnings first, above the engine indications, kept up to date. A warning or caution you have not yet acknowledged ends *"new"*.

- **MASTER CAUTION Acknowledge** (Alt+C) and **MASTER WARNING Acknowledge** (Alt+W) press the glareshield's MASTER CAUTION and MASTER WARNING buttons. Your cursor stays on the list.
- The engine indications follow the engine display block by block: N1, ITT, the FADEC modes and thrust targets, N2 and the oil, the trims, fuel, flaps, gear, the spoiler panels, the APU, hydraulics, temperatures, electrical and cabin. ITT is given as a number even where the gauge shows only a needle.
- **F5** re-reads and **Escape** closes.

The CAS messages are also spoken as they appear (see [What BA says by itself](#c680-announcements)). Output **Ctrl+E** turns those call-outs on and off.

## The autopilot {#c680-autopilot}

### The autopilot window {#c680-ap-window}

Input **Ctrl+P** opens the autopilot window: the flight mode annunciator, then every button of the autopilot controller with its state. An Alt letter presses each one from anywhere in the window:

AP Alt+A, YD Alt+Y, AT Alt+U, FD Left Alt+F, FD Right Alt+R, HDG Alt+H, NAV Alt+N, APR Alt+P, BC Alt+B, ALT Alt+E, VS Alt+V, FLC Alt+L, VNAV Alt+G, TO/GA Alt+T, AT Disconnect Alt+I, AP Disconnect Alt+D, Speed Source Alt+M. Close with Alt+C or Escape.

A button you press with Space reads its new state. One you press by its Alt letter is confirmed by the flight mode annunciator.

Each mode button says armed, on or off, in the annunciator's own words where it has more, in the Ctrl+A and Ctrl+H windows too: APR says *"LOC, GS armed"* while the approach is armed, then *"LOC, GS"* once both are captured; NAV says, for example, *"FMS armed"*; ALT says *"ALTS"* while it captures the altitude; HDG, VS and FLC say *"On"*, or *"Armed"* while the annunciator shows them armed only; VNAV says *"Armed"* while it is enabled and *"On"* while it flies its path. AP, YD and both FD buttons say *"On"* or *"Off"*.

The controller's buttons are also on the **Autopilot and Flight Director** panel (Glareshield section), with the XFR button and both COURSE knobs, and say the same there: *"AP: On"*, *"HDG: On"*, *"APR: LOC, GS armed"*. TO/GA, AT and AT Disconnect are on the thrust levers, so they are on the Pedestal's **Thrust and Autothrottle** panel. AP Disconnect is on the yoke, on the **Yoke** panel (Instrument Panel section).

### Setting targets {#c680-ap-targets}

Input **Ctrl+A**, **Ctrl+H**, **Ctrl+S** and **Ctrl+V** open a window for the altitude preselect, heading bug, speed target and vertical speed target. Each has the mode buttons that go with it, with their Alt letters, and stays open until Escape. Type a value and press Enter. An Alt letter sets a value you have typed but not yet set, then presses the button: a level change is Ctrl+A, the altitude, then Alt+L for FLC.

- **Altitude**: 100 to 47,000 feet, rounded to 100. Buttons: ALT Alt+H, FLC Alt+L, VS Alt+V, VNAV Alt+N.
- **Heading**: 0 to 359. Buttons: HDG Alt+H, NAV Alt+N, APR Alt+P, BC Alt+B.
- **Speed**: 80 to 324 knots, or Mach 0.20 to 0.80, in the speed units in use. Buttons: FLC Alt+L, Speed Source Alt+M, Speed Units Alt+U.
- **Vertical speed**: negative for down. Buttons: VS Alt+V, ALT Alt+H.

### The speed target {#c680-ap-speed}

The G5000 has two speed sources. With **FMS**, the aircraft works out its own speed and ignores a typed target. So setting a speed, from Ctrl+S or the panel, switches the source to **Manual** first, as pressing the speed knob does in the aircraft.

The target is taken only in the speed units in use. A Mach number while the units are knots, or the other way round, is refused and you hear why; press **Speed Units** (Alt+U in the Ctrl+S window, or on the Autopilot panel) to change them. Like a typed target, Speed Units switches the speed source to Manual first. The value stays in the box, so Alt+U, then Enter, sets it in the new units.

### Reading the targets {#c680-ap-reading}

Output **Shift+A**, **Shift+H**, **Shift+S** and **Shift+V** read the altitude preselect, heading bug, speed target and vertical speed target, each followed by its line of the flight mode annunciator, for example *"Lateral: FMS, LOC armed"*. Shift+S also says the speed source and the autothrottle's modes.

### Quick keys {#c680-ap-keys}

Input **Shift+A** turns the autopilot on and off, **Ctrl+L** NAV, **Shift+P** APR, and **Ctrl+J** arms or disconnects the autothrottle.

The autopilot will not engage on the ground. Engaging it turns the yaw damper on, and switching the autopilot off with its button leaves the yaw damper on. AP Disconnect on the yoke turns both off.

## Altimeters, radios and transponder {#c680-radios}

- Input **Ctrl+B** sets all three altimeters, both PFDs and the standby, from one entry: hectopascals (948 to 1084) or inches (28.00 to 32.01). You hear, for example, *"Altimeters set to 1013, 29.91"*. The **Standard** button, Alt+S, or typing *std*, sets all three to standard.
- Output **B** reads your seat's altimeter.
- The radios, the transponder code and mode, and the minimums are set on the touchscreens, as in the aircraft: the radio bar is on every page, and PFD Home has the Minimums page. Output **X** reads the squawk and the transponder mode.

## Reading the aeroplane {#c680-readouts}

These output keys answer at once, in this aeroplane's own terms.

<div class="table-wrap" markdown="1">

The table lists the Sovereign+'s own output keys and what each reads.

| Key | What it reads |
|---|---|
| P | N1, N2 and the thrust lever positions, both engines. |
| Shift+P | ITT, oil pressure and oil temperature. |
| F | Fuel left, right and total, and fuel flow, in pounds. |
| Shift+F | The same in kilograms. |
| W, Shift+W | Gross weight: W in pounds, Shift+W in kilograms. |
| L | Flap position, with degrees. |
| Shift+G | The gear handle and the three gear legs. |
| B | Your seat's altimeter setting. |
| X | Squawk and transponder mode. |
| Shift+1 | The takeoff V-speeds as the PFD shows them: V1, Vr, V2 and Vfto. |
| Shift+4 | The landing V-speeds as the PFD shows them: Vapp and Vref. |
| Shift+2 | Vmo and Mmo. |
| Shift+3 | The flap and gear limits. |
| Shift+5 | The PFD's low-speed bands, for example *"Low speed: amber 112, red 98"*. On the ground the PFD draws none, and BA says so. |
| Shift+6 | Vfto and the gear limits. |
| D | Distance and time to the destination along the flight plan, as the avionics give it (the missed approach is not counted). |
| Ctrl+W | The next waypoint: name, distance, bearing and time. |
| Shift+D | The top of descent: distance and time. *"Not shown yet"* until VNAV has a descent path. |

</div>

The V-speeds come from the touchscreen's Takeoff Data and Landing Data once you accept them, or from its Speed Bugs page. Until you set them, Shift+1 and Shift+4 say they are not set and give an estimate for your weight, clearly called an estimate.

## The EFB {#c680-efb}

### What it is {#c680-efb-what}

Input **Shift+T** opens the aircraft's own tablet in BA's tablet window, the same window as the other aircraft's tablets. It reads as a web page, in browse mode: press H to move by heading. Its pages are Home, Services, Flight, Checklists and Settings.

### How to use it {#c680-efb-how}

- The page buttons come first, under the heading *"Pages"*, for example *"Services (current page)"*. The open page's tab buttons follow under a heading with the page's name, for example *"Access (selected)"*. Then a heading with the tab's name starts the page itself. Press H to move between the three.
- Service cards, doors and on/off settings are **check boxes**: Space toggles them.
- A setting's choices are a **radio group**, for example "Weight Units": Metric, Imperial. The tablet takes the one you stop on.
- A value the tablet takes on its own keypad, such as the SimBrief User ID, the ACARS keys or the cargo bay, is a **text box**: type it and press Enter, and BA types it on the keypad and says what the field then reads. Enter is what sends it.
- A greyed-out control reads *"dimmed"*; ground services are greyed out in flight or while moving.
- **F5** re-reads; **Alt+F4** closes.

### Its pages {#c680-efb-pages}

- **Home** lists the cover alerts first, each with a Remove and a Dismiss button, then the route, aircraft, weather and flight data.
- **Services** has a check box per door on Access, the oxygen and nitrogen pressures, and **Payload**: a check box per seat ("Pilot occupied"), and the fuel quantities as text boxes.
- **Ground power needs its access door open too** (MSFS 2024 only; on MSFS 2020, don't use external power). Ticking **Ground Power Unit** on Ground only brings the cart, and the sound you hear is the cart. Also tick **GPU open** on Access; when BA says *"EXT PWR AVAIL Light: Lit"*, press **EXT PWR** on the Electrical panel. The other carts don't need a door open.
- **Checklists** reads one checklist at a time. Pick the category with its tab button, then the checklist in the **Checklist** list. Each step is a check box that ticks it on the tablet. **Abnormal** first has a **Colour** list (Advisory, Caution, Warning) that narrows the Checklist list to that colour; its entries start with the CAS message, so a letter jumps to it.
- **Settings** has the tablet's options, and the 3rd Party Options where you log in to SimBrief and Navigraph.

## Loading a SimBrief flight plan {#c680-simbrief}

1. Once only: on the EFB (Shift+T), open Settings, 3rd Party Options, type your SimBrief User ID in its text box and press Enter.
2. Generate your plan on SimBrief as usual.
3. On the MFD touchscreen (Alt+M), go to Home, Services, ACARS, **Flight Plan Request**. Each of your plans is one row, for example *"BVI4MF, EGNX-EKCH, Ready for Request, Request"*. If the page is **Link Navigraph Account** instead, the aircraft is not signed in to Navigraph: open navigraph.com/code in a browser, sign in, and type the code the page shows.
4. Press **Request** on your plan. When its row reads *"Ready for Import"*, press **Import** to load it into the FMS.

**Refresh List** reads your account again. The EFB's Flight page also has a **Fetch SimBrief OFP** button, which shows the briefing to read.

## What BA says by itself {#c680-announcements}

Each of these has its own row in the Monitor Manager, Output **Ctrl+M**, where you can silence it.

- **CAS messages**, as they are posted and cleared, with their severity, for example *"Caution: FUEL IMBALANCE"*. During the aircraft's takeoff and landing inhibits nothing is said; what changed is said once they end. Each severity has its own Ctrl+M row, and Output Ctrl+E turns them all off.
- **Master warning and master caution**, when they light.
- **The flight mode annunciator**: only what changed, in its own words, for example *"LOC armed"*, then *"LOC"* when it captures. Changes that land together are one line. Ctrl+M row "FMA Changes". The autopilot, yaw damper and autothrottle buttons speak on their own rows.
- **Values you set**, once they have held still for about a second, whoever changed them: COM and NAV frequencies, the squawk, the baros, the courses, the altitude preselect, heading bug, vertical speed and speed target, the aileron and rudder trims, the passenger oxygen flow after you turn PASS OXY (*"Passenger Oxygen Flow: Automatic, flows above a 14,500 foot cabin"*), the reversers and the speedbrakes. For example *"COM 1 Active: 118.300"*. A value you have just confirmed in a BA window is said once, by that window.
- **Gear**: *"Gear in transit"* as the legs leave, then *"Gear down"* or *"Gear up"*, as the engine display's gear gauge shows them; a leg that stops short is said on its own.
- **Pitch trim**, as the engine display's trim gauge shows it, for example *"Trim 3.4 nose up"*. On the ground it adds *"takeoff band"* while the trim is inside the band the gauge paints green. Output **Shift+T** turns the trim call-outs on and off.
- **Waypoint passing**: when the flight plan moves on to its next leg, *"Passing KATOK. Next BEANO, 21 miles."*, the names spelled out. Ctrl+M row "Waypoint Passing Call". The call is for the plan's own sequencing; a Direct To or a change to the plan stays quiet.
- **PFD message indicator**: while a system message, a CPDLC message or an ACARS message waits, the PFD shows a flashing indicator in its top-left corner with the word MSG, CPDLC or ACARS. Blind Assist says *"PFD CPDLC: flashing"* when it appears, again every 5 seconds while it flashes, and *"PFD CPDLC: off"* when it goes. Ctrl+G on a touchscreen opens the message. Ctrl+M row "PFD Message Indicator".
- **Stall warning**: *"Stall warning"* when the stick shaker starts, and *"Stall warning off"* when it stops.
- **Yaw damper on the ground**: *"Yaw damper on, rudder won't steer"*, once, when you start rolling or touch down with the yaw damper on (see [Things worth knowing](#c680-quirks)).
- **Fire lights**: the ENG FIRE, APU FIRE and BAGGAGE FIRE lights stay quiet while the CAS shows their message, so you hear each fire once.
- **Switches** that change outside BA, as on every aircraft.

## The First Officer {#c680-first-officer}

### What it is {#c680-fo-what}

Output **Shift+C** opens the "Citation Sovereign+ First Officer" (see [The First Officer and Checklists](first-officer.md)). Its flows follow the 15 checklists of the aircraft's own short normal card: Preparation, APU Start, Engine Start, After Start, Taxi, Line Up, Before Takeoff, After Takeoff, Climb, Descent, Approach, Before Landing, After Landing, Parking and Shutdown. Engine Start is the card's Before Engine Start, renamed because it starts both engines.

### The checklists {#c680-fo-checklists}

After the flows come eleven short challenge and response checklists, each to read at a pause once its flows have run. Each line confirms something that matters for what comes next:

- **Before Start**, after APU Start: batteries, electrical power, fuel, throttles.
- **Before Taxi**, after After Start: cabin door, engines, generators, gust lock, flaps, altimeters.
- **Before Takeoff**, at the holding point after Taxi: flaps and speedbrakes, trims, antiskid, thrust reversers.
- **Line Up**, after the Line Up and Before Takeoff flows: anti-collision lights, landing lights, pitot static heat, transponder at ALT with traffic at TA/RA.
- **After Takeoff**: gear, flaps, landing lights, pressurization.
- **Descent**: landing elevation, anti-ice, cabin signs, recognition and taxi lights.
- **Approach**: altimeters, minimums, fuel crossfeed.
- **Landing**, after Before Landing: gear down and three green, flaps full, speedbrakes, landing lights.
- **After Landing**: speedbrakes, flaps, trims, pitot and wing anti-ice off, landing and recognition lights off.
- **Parking**: engines stopped, anti-ice off, taxi and recognition lights off, transponder at standby and 0000.
- **Shutdown**: avionics, APU, emergency lights, exterior lights, batteries.

A line the First Officer can read ticks itself when the aircraft is set that way, and unticks if it changes. The cabin door reads closed when the CAS shows no CABIN DOOR OPEN, and the altimeters when all three agree. Tick the other lines yourself (fuel, pressurization, landing elevation, anti-ice). When you tick a line whose answer is a value, the First Officer says it: the battery volts, the fuel total, the flap setting, the stabilizer trim, the altimeter setting, the minimums, the transponder code and traffic mode, the cabin altitude. Only the aircraft's state and you tick a checklist line; the flows leave them to you.

### What the First Officer does {#c680-fo-does}

It sets the switches each phase needs, one at a time: the standby power test, the batteries and emergency lights, the APU start with its generator and bleed, avionics and interior power, the signs, both engine starts, the generators, bleeds and crossfeed, the lights at each phase, pitot heat, the gear after takeoff and before landing, the speedbrakes in before takeoff and before and after landing, the flaps and trims after landing, the transponder and the radar. Each engine start is shown step by step: the starter, the wait for N2, RUN, and the wait for idle.

Engine Start begins with *"Parking brake: as required."*: set it or leave it released as your departure needs, for example released for a pushback. The starts go ahead either way.

Before ACARS it reminds you to set the speed, heading and initial altitude, and to choose the climb, cruise and descent schedules if you fly in FMS speed. On the MFD touchscreen, press Home, Flight Plan, VNAV, then choose one on each of the Climb, Cruise and Descent tabs. On MSFS 2024 none is chosen to begin with, and the FMS then holds only 80 knots. After choosing them the first time, reload the flight: until then the FMS speed can stay wrong. The aircraft remembers your choice, so you only do this once.

In Parking it stops the engines after two minutes at idle. In Shutdown the batteries go off 30 seconds after everything else.

At line-up it presses NAV for you when the flight plan can be followed: the FMS is your PFD's nav source and has an active leg. You hear *"Flight director: NAV"*, and you can change the mode after. With another nav source, or no flight plan, the line stays yours: *"Flight director: HDG, NAV or LNAV."*

It also checks, and tells you when something does not hold: the parking brake in Parking, the bus tie after start, the takeoff configuration, and at line-up the stabilizer trim in its takeoff band.

### The tests it runs {#c680-fo-tests}

Each test is one step of its flow and says *"passed"* or *"failed"* with what it saw. After a failed test the flow goes on.

- **Preparation:** the circuit breakers: *"Circuit breakers: all in."*, or the name of each one that is pulled. Push it in yourself on its panel in the Circuit Breakers section. (In MSFS 2020 this aircraft has no circuit breakers.) Then the standby power test (the green light), the voice recorder test (its test light), the hydraulic quantity against the aircraft's own range, and the oxygen pressure, said with the full-bottle pressure for the outside temperature from the aircraft's own table.
- **APU Start:** turning the APU knob to On is the APU fire test: the fire light must come on and go out. Once the avionics have power it runs the touchscreen System Tests (Stall Warn, Engine Fire, Smoke Detect, Annunciator, Traffic, Overspeed, HF1 and HF2) on the other seat's MFD touchscreen, so your own touchscreen page does not move, and says each result. It presses each test once and waits for it to end by itself, then says "passed" or "failed"; a test still running after a minute is said as "did not finish", and it goes on to the next.
- **After Start:** the autopilot test. It engages the autopilot, disconnects it with the yoke button and puts the flight directors and the pitch trim back as they were: an engaged autopilot moves the trim, and you hear *"Trim back to"* and the setting when it did. The result is the aircraft's own autopilot self-test: it fails while the CAS shows AP FAIL.
- **Before Takeoff:** the pitot heat check: P/S COLD must be gone once the heat is on.

The tests that stay yours: the crew oxygen masks, the APU oil level, the lights by eye, and the brakes, steering, flight controls and instruments by hand.

### What stays yours {#c680-fo-yours}

Throttles, flap settings (unless you turn on automatic flaps, below), the parking brake handle, payload and fuel on the EFB, the takeoff trims, the FMS, V-speeds and minimums, external power, ACARS and the clearances, and anything "as required". These are spoken as Captain items in their place in the flow. The APU after start is yours too; the Climb flow switches it off before flight level 300.

APU Start and Engine Start stop unless the batteries are on, After Takeoff unless you are airborne, and After Landing, Parking and Shutdown unless you are on the ground.

### Automation {#c680-fo-automation}

- The automatic autopilot engagement (Settings, First Officer) waits for at least 400 feet above the ground on the Sovereign+, whatever height you set.
- At 10,000 feet it switches the recognition and taxi lights. At the transition altitude from your SimBrief plan it sets all three altimeters to standard, *"Transition altitude. All three altimeters set to standard."* At the transition level it takes them out of standard again, *"Transition level. Altimeters set to local QNH. Set local pressure now."*; if you set standard yourself, it only reminds you to set the local pressure.
- **Auto-manage flaps** (Settings, First Officer, off by default) moves the flaps in the air, on the aircraft's own numbers. You hear, for example, *"Speed checked. Flaps 1."*
  - **After takeoff:** up at V2 plus 10 knots and above 400 feet. This needs V2 set, by accepting the Takeoff Data or on the Speed Bugs page; without it, raise them yourself.
  - **On the approach:** each setting comes out once you have slowed to its speed on the touchscreen's **Flap Speeds** page (MFD Home, PERF): 190 knots for flaps 1, 160 for flaps 2 and 120 for full, unless you change them there. Full flaps also wait for the gear to be down and locked.
  - **Below 1,500 feet, coming down steadily,** the next setting no longer waits for its speed, only for its limit and the gear. In FMS speed the autothrottle holds 190 knots with flaps 1 out, so set a manual speed if you want flaps 2 earlier.
  - It starts once you have come down at least 300 feet and are below 5,000 feet above the ground. Takeoff flaps and a go-around are yours, and it does not undo a setting you change yourself.
- **Manage yaw damper** (Settings, First Officer, on by default) is this aircraft's own setting. The flows switch the yaw damper off for taxi and takeoff. On an approach it is switched off once you have disengaged the autopilot, and at touchdown if it is still on; you hear *"Yaw damper off."*. In the air it stays on while the autopilot is engaged. Turn the setting off to leave the yaw damper to yourself.

## MSFS 2020 and MSFS 2024 {#c680-sims}

**On MSFS 2020, power up on the batteries and the APU.** External power breaks the whole electrical system for the rest of the flight. The First Officer's Preparation flow says so too.

BA works on both simulators and picks the right controls for the one you run. The MSFS 2020 aircraft has fewer working parts, so BA offers there only what works:

- The **Circuit Breakers** section is MSFS 2024 only.
- The DUMP cover and the Cabin Internet button are MSFS 2024 only. On MSFS 2020, DUMP acts directly.
- The generator controls show whether each generator is on line rather than a switch position: they are named "Left GEN Switch, line state" and so on, and read *"On line"* or *"Off line"*. Picking one switches the generator, and the control reads again two seconds later. There is no GEN Reset.
- The Electrical panel has a **Standby Battery** row.

## Things worth knowing {#c680-quirks}

- **Yaw damper and steering.** While the yaw damper is on, it holds the rudder and the rudder barely steers the nosewheel. Turn it off before taxi and after landing, with the YD button on the Autopilot panel or AP Disconnect on the yoke (which turns off the autopilot too). The yaw damper stays as you set it, unless the First Officer's Manage yaw damper setting switches it.
- **Separate Tiller Axis** (Cabin and Options section, Aircraft Options panel): keep it Off, the default, unless you have a tiller axis bound. Off, the rudder steers the nosewheel up to 78 degrees; On, the rudder gets only 3.5 degrees.
- **The parking brake** holds only with hydraulic pressure. On a cold aircraft there is none: set it with the toe brakes held, then switch the AUX HYD PUMP on until the brake holds. If you set it without the toe brakes, hold them and set it again: the pump's pressure holds the brake only when it was set with them held. If the handle is set and the brakes do not hold, the CAS caution PARK BRAKE LOW PRESS tells you. The Parking Brake control moves the handle, as the cockpit's does; the toe brakes are yours to hold.
- **The APU generator** comes on line only with the APU at 100 percent, the left generator off line and no engine start in progress.
- **Speedbrakes** need hydraulic pressure to move; with none, they stay where they are.
- **A thrust reverser lever** at Stowed puts its thrust lever back to idle.
- **CABIN ALT** on the Pressurization and Bleed panel is spring-loaded: Up or Down drives the cabin for as long as it is selected. Select Center to let go.
- **Not offered, on purpose**: the maps, weather radar, charts and tapes as pictures (their labels and data are read), the passenger cabin display, and the cabin's decorative moving parts (passenger seats, tables, drawers and window shades).

<nav class="guide-nav" aria-label="Guide chapters" markdown="1">

- [Previous chapter: Boeing Aircraft and the MD-11](boeing-aircraft-and-the-md-11.md)
- [Next chapter: General Flying Concepts](general-flying-concepts.md)
- [Guide contents](index.md)

</nav>
