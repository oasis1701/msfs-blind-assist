---
title: "COWS Diamond DA40"
---

<div class="guide-part" markdown="1">

Chapter 3 of 3 in [Part 8: Aircraft Guides](index.md#part-7-aircraft-guides) of the MSFS Blind Assist user guide.

</div>

<nav class="chapter-toc" aria-labelledby="in-this-chapter" markdown="1">

<p id="in-this-chapter"><strong>In this chapter:</strong></p>

- [Before you fly](#da40-before)
- [How the panels are organised](#da40-panels)
- [The Status Display](#da40-status)
- [The G1000 windows](#da40-g1000)
- [Radios, transponder and altimeters](#da40-radios)
- [The GFC 700 autopilot](#da40-autopilot)
- [Reading the engine and the aeroplane](#da40-readouts)
- [Setting power by ear](#da40-power-calls)
- [The DA40-NG](#da40-ng)
- [The DA40-XLS](#da40-xls)
- [The First Officer and checklists](#da40-checklists)
- [Failures and simulation](#da40-simulation)
- [Things worth knowing](#da40-quirks)

</nav>

BA supports both COWS Diamond DA40 models, the **DA40-NG** (Austro diesel engine with a FADEC: one power lever, no mixture, no propeller lever) and the **DA40-XLS** (Lycoming IO-360 with mixture, propeller and magnetos). Both have the Garmin G1000 and the GFC 700 autopilot. Everything in the earlier chapters works on the DA40; this chapter covers what is different. The complete key list is in the [Hotkey Reference](hotkey-reference.md#hk-da40) and in File, Hotkey List.

## Before you fly {#da40-before}

You need the COWS DA40 1.2.0 or newer and the MobiFlight WASM module, which BA uses for the aircraft's own variables. Pick **COWS Diamond DA40-NG** or **COWS Diamond DA40-XLS** from the Aircraft menu. You do not have to pick the right one: when the simulator loads a DA40, BA switches to the model that is loaded, NG or XLS, and keeps following it if you load the other.

After a flight loads, BA waits a few seconds before it speaks the aircraft's switches, so you do not hear every switch that differs from your last flight.

## How the panels are organised {#da40-panels}

Press Ctrl+1 for the Sections list and Ctrl+2 for the Panels list. The controls are named exactly as the placards in the cockpit name them.

- **Instrument Panel**: Electrical, Engine Start, ECU (NG) or Magnetos (XLS), Fuel Pumps, Lighting Switches, Ice and Pitot, Standby Instruments, Annunciators, Radios, Audio, Flaps, ELT.
- **Center Console**: Power and Levers, Mixture and Propeller (XLS), Fuel System, Priming (XLS), Elevator Trim, Brakes, Cabin Heat and Vent, Headset (the jacks on the back of the console: Plugged in or Unplugged).
- **Flight Controls**: Stick (the electric trim switch and AP DISC) and Control Surfaces (where the elevator, ailerons and rudder are).
- **Circuit Breakers**: all 34 breakers, in six groups (Engine and Fuel, Flight Instruments, Avionics, Bus and Power, Lighting, Airframe Systems). Each one can be pulled and pushed back in.
- **Autopilot**: GFC 700 and Flight Director.
- **Cabin**: Doors and Windows, Cabin Lights, Seating and Payload.
- **Simulation**: the aircraft's whole failure set, engine damage, the reset, and the COWS options.

There is no G1000 panel: the PFD and the MFD have their own windows (see [The G1000 windows](#da40-g1000)), because everything on them is already reachable there.

## The Status Display {#da40-status}

### What it is {#da40-status-what}

On this aircraft the Status Display is the main way to read the aeroplane. Every panel has one, holding what a glance at that part of the real panel would take in: the whole electrical picture, the whole engine picture, the fuel, the breakers. A gauge with a coloured arc says its arc with its value, for example *"87 celsius, green"*, because the arc is what a sighted pilot actually sees.

### How to use it {#da40-status-how}

Press Ctrl+3 to move to the Status Display of the panel you are on, and read it with the arrow keys. F5 refreshes it without moving you from your place in it. It also refreshes itself every second.

### What you will hear {#da40-status-hear}

Switches and selectors speak when they change outside BA (moved in the cockpit, by hardware or by a failure). Numbers such as volts, temperatures and RPM do not speak, because they change all the time; read them from the Status Display. The exception is [the engine's power](#da40-power-calls), which speaks after you move the power lever or throttle. Use the [Monitor Manager](core-concepts.md#monitor-manager), Output Ctrl+M, to silence anything you would rather not hear.

## The G1000 windows {#da40-g1000}

### What they are {#da40-g1000-what}

The PFD and MFD windows are the two G1000 screens themselves, read a line at a time and worked from your keyboard. Output **Alt+P** opens the PFD. Output **Alt+M** opens the MFD, and so does Input **Shift+M**, the key that opens the MCDU on the airliners, because the G1000 keeps the flight plan, Direct-To and procedures on the MFD.

Both screens have the same keys around the edge, as on the real G1000. The MFD opens the full pages, for planning. The PFD opens small windows over the flight instruments, and it is where you tune the radios and set the altimeter and the squawk.

### How to use them {#da40-g1000-how}

Each window has these parts, in Tab order:

1. **Go to page**, a combo box of every page the G1000 has. On the PFD it lists the small windows, such as Nearest Airports and Timer and References.
2. The main list, called **Page** on the MFD and **Display** on the PFD. The window opens here. When a small window, a list or a question opens over the page, the main list shows only that.
3. **Scratchpad**, where you type.
4. **Softkeys**, the twelve keys under the screen. A key with a light says whether it is on or off, for example "Traffic, on, softkey 1".
5. **Radios and gauges**, with the radios, the data bar and the engine strip.
6. Buttons for Flight plan, Direct-To, Procedures, Menu, Clear and the map range.

You never work the G1000's own cursor. Arrow to a line and press Enter, and BA puts the cursor there for you. To type something in, go to the line, press **Alt+S**, type it and press Enter. The end of each line tells you what Enter does there, and a line that ends with none of the words below is only for reading.

- **Button**: Enter presses it.
- **Combo box, collapsed**: Enter opens its list of choices, and Enter again picks one. If you typed the name of a choice first, Enter picks that.
- **Edit**: Enter puts in what you typed.
- **Spin button**: Enter does nothing. Press **=** or **Minus** to change the value, or plus and minus on the number pad.
- **List item**: Enter selects it, or picks it in a list of choices.
- **Check box**: Enter ticks or unticks it.
- **Dimmed**: Enter does nothing, because the G1000 does not offer it now. You hear *"Unavailable"*.

These other keys work in the G1000 windows:

- **Delete** on a flight plan waypoint removes it. On a heading it removes the whole departure, arrival, approach or airway under it. The G1000 asks first.
- **Backspace** empties the scratchpad if you typed something. Otherwise it closes the small window or list that is open, and on the page Enter opened for a waypoint it takes you back to that waypoint in the flight plan. It never removes anything from your flight plan.
- **Page Up** and **Page Down** go to the previous and next page on the MFD.
- **Alt+F** is Flight plan, **Alt+D** Direct-To, **Alt+P** Procedures and **Alt+M** Menu. **Alt+K** goes to the softkeys.
- **Ctrl+Page Up** and **Ctrl+Page Down** change the map range. **F5** refreshes, **Escape** closes the window.

**To add a waypoint**, go to the waypoint it should come before, or to a line that says "blank row". Type its ident in the scratchpad and press Enter. You hear the name of what the G1000 found, and you land on an Accept line. Press Enter there to put it in the plan. If several places share the ident, a list of them opens, and Enter picks one.

**To set an altitude on a waypoint**, type a slash and the feet, for example `/5000`, and press Enter on its line. A slash alone removes the altitude. The word "blank" on a waypoint line stands for a course, distance or altitude the G1000 does not have.

**To hear an airport's weather**, press **Space** on it in the flight plan. You hear *"KABQ, highlighted"* and then its METAR, and it stays in the *"Selected Waypoint Weather"* line further down the page. The Destination heading works too, and so does the Origin heading while no departure is loaded. Only airports have a METAR: on anything else you hear, for example, *"No weather for SAF"*.

**To read the map**, open the Navigation Map page, the one the MFD starts on. Its list is what the map shows at its present range: the range and which way is up, the active leg, how far you are off the route and to which side, the next turn, the waypoints ahead with their distance and direction from your nose (*"ABQ, 38.0 NM, 10° right"*), and the traffic by the clock (*"1 o'clock, 3.0 NM, 500 feet above"*). After those come the airports and heliports, the VORs and the NDBs, nearest first within each kind (*"Airport KLAM, 6.2 NM, 27° right"*), then the airspaces with their limits (*"ALBUQUERQUE, class C, to 9400 feet"*), and then the fixes. A waypoint of your flight plan that you have passed is listed among these like any other. The last two lines say whether terrain and NEXRAD weather are drawn; those are pictures, and BA cannot read them.

Ctrl+Page Up shows a larger area and Ctrl+Page Down a smaller one. Only what the map shows is listed, so a waypoint that is missing may just be too far away, and the G1000 leaves small airports and fixes out at ranges above 25 NM. Near a big city the list can be hundreds of lines long at 25 NM; a smaller range shortens it. The list never speaks by itself. It stands still while you are on it, and your next arrow key after a pause brings it up to date and keeps your place.

**To check the descent**, read the lines under *"Active VNV Profile"* near the end of the flight plan page: the next waypoint with an altitude, the time to the top of descent, the target and required vertical speeds and how far you are off the path. *"VNV path angle"* is a line of its own above them, and = and Minus change it. With no descent to fly you hear *"Active VNV Profile: none"*.

**To load a SimBrief plan**, press **Alt+F** and then **Page Down** for the Flight Plan Catalog. Press Enter on your flight to select it, press **Alt+K** and Enter on Activate, then go back to the main list and press Enter on OK. The runways come with the plan only as part of a SID or a STAR. Without one, type the departure runway on the line under the Origin heading, and load an approach for the arrival. The cruise altitude does not come at all, so set it with Input **Ctrl+A**. Two plans for the same airports look alike in the catalog. Enter on one shows its distance and safe altitude below the list, to compare with your briefing.

**To load a procedure**, press **Alt+P** and choose Select Approach, Select Arrival or Select Departure. Pick from the lists that open, check the page, and press Enter on *Load?* near its end.

**To read the aircraft's own checklists**, choose Checklist, EIS in the Go to page box. Enter on *Checklist group* or *Checklist* opens a list to choose from, and Enter on an item ticks it. **For the emergency checklists**, press **Alt+K** on that page and Enter on EMER, which opens the emergency landing list. For the others, press Enter on *Checklist group*: the emergency groups are at the top.

A line that starts with *"condition"* says when the lines under it apply. *"One of 2"* means there are two such conditions to choose between, and *"level 2"* or *"level 3"* is a condition within the one above.

### What you will hear {#da40-g1000-hear}

After you press something you hear once what changed, or *"no change"*. A small window says so when it opens and closes, for example *"Nearest Airports page open"* and *"Nearest Airports page closed"*, and a question is read out as it opens. To hear a question again, press Up Arrow from its first button.

The PFD's list gives the autopilot's modes a line each: *"Autopilot: AP"* (or FD when only the flight director is on), *"Lateral: HDG, GPS armed"*, *"Vertical: FLC, ALTS armed"* and, while it holds a speed, *"Speed target: 85 KT"*. 

The speed tape has its own lines. *"Airspeed: 85, white and green"* is your speed and the colours beside it. *"Speed trend: 79 in 6 seconds"* is where the trend arrow ends, the speed you will have if nothing changes; the line is there only while the G1000 draws the arrow. *"Speed bands: red below 60, white 60 to 98, green 66 to 129, yellow 129 to 172, red and white stripes above 172"* gives the colours: white is the flap range, green normal flying, yellow smooth air only. The speed bugs that are switched on come with their values, for example *"Speed bugs: Vne 172, Vy 90, Vg 88, Vx 72, Vr 67"*.

The PFD's list also says where the navigation needles are, in dots, by the side the pointer is on: *"Localizer: pointer 0.4 dots right"* means the localizer is to your right, and *"Glideslope: pointer 1.3 dots above"* means the glideslope is above you. On a VOR or GPS the first line is *"Course"*, and on a GPS approach the second is *"Glidepath"*. These lines are for reading; BA does not speak them as they move.

While a small window is open on the PFD, the list shows only that window, and the needle lines are gone until you close it with **Backspace**. The PFD's flight plan is one of these. It gives courses and distances and no altitudes, which are on the MFD's flight plan page. Output **Ctrl+N** [reads your place against the path](#da40-path) whatever is open.

The CAS messages (warnings, cautions and advisories) are spoken as they appear, whether or not a window is open, and Output **Alt+E** opens a window with the ones showing now, above the engine gauges. To acknowledge them, press **Alt+A** there, the **Acknowledge** button: it says what is waiting, for example *"Acknowledge warning"*, and one press acknowledges every message, whichever softkey menu the PFD shows. In the PFD window it is the last softkey, which reads Warning or Caution until you press it. In the PFD Opt, XPDR and Map/HSI menus that softkey reads Alerts and does nothing, so go back to the first menu to use it. Mode changes on the flight mode annunciator are spoken as they happen, naming the autopilot's modes when it is engaged and the flight director's when it is not. When the autopilot engages or disconnects, or the flight director comes on, you hear all the modes. After that you hear only what changed, for example *"Flight director LOC armed, GS armed"* when you arm the approach, *"Autopilot GS"* when the glideslope captures, or *"Autopilot LOC disarmed, GS disarmed"* when armed modes go without capturing. Mode changes wait for whatever is being said to finish; a new warning or caution is still spoken at once. When the G1000 changes the course source by itself, as it does from GPS to LOC on an ILS, you hear the new source before the mode change it causes, for example *"Navigation source LOC1"*. When you switch the CDI with its softkey, the new course is said after the new source, never over it. A few seconds before the flight plan turns onto its next leg you hear the track it will fly, once, for example *"Track 275 in 5 seconds"*. When the next leg goes straight on, within 3 degrees, nothing is said, so hearing it always means a turn; untick **Turn Alert** in the Monitor Manager to silence it. When the flight plan sequences you hear the waypoint, for example *"Passing SOXOM. Next VEKIN, 14 miles."* When that takes you into another part of the flight plan, its name follows, once: *"Next CMSTR, 5.0 miles, ILS 08."* tells you that you are now on the approach. An airway, a SID or a STAR is named the same way, as the G1000's flight plan page heads it. If you activate an approach or go direct to a waypoint on it, nothing is passed, so nothing is said; Output **Ctrl+W** has the name at once, and the next passing call says it. BA never makes the radio call for you. Untick **Waypoint Passing Call** in the Monitor Manager to silence it; Output **Ctrl+W** still reads the active waypoint.

## Radios, transponder and altimeters {#da40-radios}

The G1000 tunes on the PFD, so these lines work in the PFD window. The radios are in its Radios and gauges list. The altimeter and the transponder are in the main list.

When a NAV radio receives a station, its ident follows the active frequency: *"NAV 1 active 111.90 ISPT"*. No ident means no station is received. The MFD's Radios and gauges list shows it too. It is not announced when it comes in, so read the line to check an ILS or VOR.

- **To tune a radio**, go to its standby line, type the frequency in the scratchpad and press Enter. Tuning changes only the standby frequency, so you are still on the old one until you swap.
- **To swap**, press Enter on the radio's active line.
- **To choose the radio a page tunes**, press Enter on a standby line with nothing typed. The G1000's tuning box moves to that radio, and a frequency you load from a page such as Nearest Airports goes there.
- **To set the altimeter**, type hectopascals or inches and press Enter on the Altimeter setting line. This sets the G1000's altimeter alone.
- **To set the squawk**, type four digits and press Enter on the Transponder line.

The **Radios** panel takes a typed frequency too, and Input **Ctrl+N** opens both NAV standby frequencies in one window, each filled in with its current value. Enter, or the Set button beside a box, sets that radio alone; **Set all** sets both. The window stays open, and **Swap NAV 1** and **Swap NAV 2** make the standby active.

Input **Ctrl+B** opens both altimeter settings, the G1000's and the standby's, each filled in with its current value; type hectopascals or inches. Enter, or the Set button beside a box, sets that altimeter alone; **Set all** sets both. Output **B** reads both. The transponder's mode is set with the PFD's XPDR softkeys, and Output **X** reads the code and mode.

## The GFC 700 autopilot {#da40-autopilot}

- The **GFC 700** panel has the Autopilot and Flight Director buttons, every mode button, the selected values, the course and heading bug and the pre-flight test's state. The **Flight Director** panel reads the pitch and bank the flight director is commanding.
- Input **Ctrl+P** opens the autopilot buttons window: Autopilot, Flight Director, every mode and Go around, each showing its state.
- The **go-around button** is on the power lever, so it is on the **Power and Levers** panel, and in the Ctrl+P window. It commands the flight director to wings level and 10 degrees nose up. You hear the flight mode annunciator's answer, for example *"Flight director GA, GA"*.
- Input **Ctrl+A**, **Ctrl+S**, **Ctrl+H** and **Ctrl+V** open a value window for the selected altitude, airspeed, heading bug and vertical speed, with the modes that use that value beside it. A typed altitude is rounded to the nearest 100 feet.
- Output **Shift+A**, **Shift+S**, **Shift+H** and **Shift+V** read the selected values; plain A, S, H and V read where the aircraft is.

There is no autothrottle. The autopilot's pre-flight test runs when the avionics come on and is announced, with its result. If the autopilot refuses a mode you pressed, you hear the control's name and *"no change"*, so a refused press is never silent. Every GFC 700 key is a push button, like the real keys, on the panel and in the autopilot window. Autopilot and Flight Director turn on or off. A mode key (Heading, Navigation, Approach, Backcourse, Altitude, Vertical Navigation, Vertical Speed, Flight Level Change) selects the mode, and pressed again it cancels it, even an approach with the localiser captured. The flight mode annunciator's announcement is the answer, and each mode button says what the annunciator shows for it, for example *"Approach Mode: LOC armed, GS armed"*. If the G1000 still had approach mode on with nothing armed, the Approach button says *"On, nothing armed"*; the first press clears it and you hear *"Approach Mode: Off"*, also when you press APR on a hardware panel; press again to arm. Clearing it can drop the GPS steering as well: if you hear *"Autopilot ROL"*, press Approach or Navigation again at once. The GFC 700 trims for itself while engaged, silently.

**Flight Level Change and Vertical Speed** start from what the aeroplane is doing when you press them. Flight Level Change holds the airspeed you have at that moment, and Vertical Speed the rate you have, so press the mode first and set the number after it.

**Which vertical mode to use** depends on what could go wrong with your speed.

- **To climb, use Flight Level Change.** The power is already high, so the danger is getting too slow, and this mode lowers the nose to keep your speed. Vertical Speed keeps raising the nose to hold its rate, even while the speed falls.
- **To descend with altitudes in the flight plan, use VNV.** It works out where to start down and follows those altitudes.
- **To descend without them,** for example to an altitude ATC gives you, use Vertical Speed. You choose the rate and hold the speed with power. Flight Level Change works too, but then the power sets how fast you go down.
- **On final,** the glidepath or glideslope takes over once [the approach is armed](#da40-approach).

Every one of them stops at the selected altitude, except the glidepath and glideslope. Flight Level Change and Vertical Speed do not look at the altitudes in your flight plan, so with those set each step yourself.

**Vertical Navigation (VNV)** flies the descent the G1000 worked out from the altitudes in your flight plan. In cruise, set the selected altitude to where the descent may end, then press it; the button is in the selected altitude window (Input **Ctrl+A**) and the autopilot window (Input **Ctrl+P**). You hear *"Autopilot VPTH armed"*, and *"Autopilot VPTH"* with the armed altitude when the descent starts. If you press it before the selected altitude is below you, you hear *"Vertical Navigation (VNV): On, nothing armed"*, and it arms by itself once you lower the altitude; pressed again, *"Vertical Navigation (VNV): Off"*. If you hear *"no change"*, press it once more: capturing a GPS glidepath switches VNV off and leaves the key one press behind. It also stays off while the leg you are flying is a climb or a missed approach. In the descent the autopilot follows the path and nothing else, so reduce power as it starts down and add it again as it levels off. The selected airspeed has no effect there.

### Course and vertical path on one key {#da40-path}

Output **Ctrl+N** says where you are against the path the G1000 is giving you, sideways first and then vertically. It works with every G1000 window closed.

- *"On course. 9400 feet below VNV path."* in cruise, with a descent in the flight plan. Once you have pressed VNV and it is waiting, *"armed"* follows.
- *"0.1 miles right of course. 17 feet above VNV path. More than 1000 feet below glidepath, armed."* in a VNV descent to an RNAV approach. The G1000 stops counting the glidepath at 1000 feet.
- *"On course. 2 feet below glidepath."* on an RNAV approach, and *"On glidepath"* when you are on it.
- *"0.2 dots right of localizer. 0.3 dots above glideslope."* on an ILS, in dots because that is how the G1000 has it. Full scale is 2.5 dots. Flying a back course, you hear *"back course"* in place of *"localizer"*, and left and right are still yours.
- *"No course."* when the G1000 has none, as on a leg flown on a heading, and *"No vertical path."* when there is no descent to follow.

Right, left, above and below always say where **you** are, so *"below glidepath"* means you are under it. In cruise you are below the VNV path until the descent starts, and that is where you should be. The PFD window's needle lines say where the pointer is, which is the other way round, and on the MFD's *"Vertical deviation"* line a minus means you are below the path.

Within 50 feet of the course you hear *"On course"*. The course follows the CDI, so it is the GPS, NAV 1 or NAV 2, whichever the PFD shows. Output **Ctrl+I** is a different reading. It measures you against the destination runway you chose in BA.

### Flying an RNAV approach or an ILS {#da40-approach}

The autopilot flies both down to the last few hundred feet. It cannot land the aeroplane, so you disconnect it and [land by hand with Visual Guidance](#da40-landing).

**Load the approach** at any time, even before take-off.

1. In the MFD window press **Alt+P**, then Enter on Select Approach, and pick the approach. The list gives the kind and the runway, for example *"RNAVGPS 02 LPV"*.
2. Pick a transition, which is the waypoint where you join. Choose Vectors only if ATC will give you headings to final.
3. The G1000 may ask *"Fly Course Reversal?"*, a loop that turns you round onto final. Answer No when you will arrive within about 90 degrees of the final course, and Yes when you come from the other side or ATC tells you to fly it.
4. Press Enter on *Load?*. If the airport is a waypoint of its own just above the approach's heading in the flight plan, press **Delete** on it. Left there, it takes you over the airport first and then back out to the approach.

The letters after an RNAV approach say what guides you down. **LPV** and **LNAV/VNAV** have a glidepath to a decision altitude, much like an ILS. **LNAV+V** and **LP+V** have one for advice only, so keep to the step-down altitudes and do not go below the minimum descent altitude until you can land. **LNAV** and **LP** without the V give you the course and not the descent.

**Arm it** once you are cleared for the approach.

1. Press **Alt+P** and Enter on Activate Approach, or on Activate Vector-to-Final when ATC is giving you headings. Activate Approach turns you straight towards the first waypoint of the approach, so wait until you want to go there.
2. Press **Approach** in the autopilot window (Input **Ctrl+P**) while the G1000 is still on GPS. On an RNAV approach you hear *"Autopilot GP armed"*, and on an ILS *"Autopilot LOC armed, GS armed"*. You stay on your route, or on your heading, until the final course is captured.

If you hear *"Approach Mode: no change"*, the approach is loaded and not yet active. Activate it, or press Approach again after you pass its first waypoint.

**Be level below the glidepath** before the final approach fix, so that it comes down to you. Output **Ctrl+N** tells you how far below it you are. If you are above it, it stays armed and does not capture. On vectors, keep a heading that meets the final course, because the glidepath or glideslope captures only after the course has.

**When it captures** you hear *"Autopilot GP"*, or *"Autopilot GS"* on an ILS. Reduce power, since the aeroplane now descends and nothing holds the speed for you. Then set the missed approach altitude with Input **Ctrl+A**. The autopilot does not go back to it until you go around. Do not press Approach again, because that cancels the approach.

### Landing by hand with Visual Guidance {#da40-landing}

The DA40 has no automatic landing. The GFC 700 does not flare, whatever the approach, so every landing ends with you flying it. [Visual Guidance](approach-and-landing.md#visual-guidance) gives you the tones to follow down to the runway and through the flare, so turn it on before you disconnect.

1. Set the destination runway with Input **Shift+D**, any time before the approach.
2. Once the autopilot is following the glidepath or glideslope, press Output **Ctrl+V**. You hear *"Visual guidance active"* with the runway, and then *"On final"*. The autopilot keeps flying, which gives you time to get used to the two tones.
3. Settle the flaps and the speed. There is no autothrottle, and the pitch tone only works well at a steady speed.
4. Disconnect the autopilot on short final, high enough to settle on the tones before *"Prepare to flare"*. It has trimmed the aeroplane for that speed and those flaps, so it carries on down while you take over. Match the tones from here.
5. At *"Prepare to flare"* get ready, and at *"Flare"* raise the nose smoothly with the guidance tone and bring the power back to idle. Keep matching the tone until the wheels touch.

Visual Guidance switches itself off at touchdown. If you go around, switch it off yourself with Output **Ctrl+V**, because it would keep asking you back down.

## Reading the engine and the aeroplane {#da40-readouts}

These output keys answer at once, in this aeroplane's own terms.

- **Alt+E** opens the CAS and engine window. It has the CAS messages showing now, or "No CAS messages", then every engine gauge with its arc, plus volts and amps. It keeps itself up to date and leaves you on your line. Alt+A acknowledges the messages, F5 refreshes, Escape closes.
- **Alt+S** opens the G1000 MFD window on its Engine page.
- **Alt+I** reads the standby instruments, which are airspeed, altitude, compass and attitude, with a warning if the gyro is caged or has toppled.
- **P** reads the RPM. The NG also says what the governor is targeting when it differs.
- **E** reads the power. On the NG that is the load and the power lever, and on the XLS the manifold pressure, RPM, throttle and mixture.
- **Shift+P** reads the engine temperatures. On the NG they are oil, coolant and gearbox, and on the XLS oil, hottest cylinder head and hottest exhaust. With the XLS's Lean Assist on, [the cylinder you lean by](#da40-leaning) comes first.
- **F** reads the fuel in each tank and the total, in the units set on the MFD's Aux System Setup page. While that is gallons, litres are given too.
- **Shift+F** reads the fuel flow, the endurance at that flow, and the difference between the tanks against the AFM limit, which is 9 gallons on the NG and 10 on the XLS.
- **B** reads both altimeter settings.
- **L** reads the flaps, as UP, T/O or LDG.
- **Shift+G** says "Fixed gear".
- **W** reads the gross weight and centre of gravity, with the maximum, in pounds. **Shift+W** reads them in kilograms.
- **Ctrl+N** reads [where you are against your path](#da40-path), left or right of course, then above or below the VNV path, glidepath or glideslope.
- **Ctrl+W** reads the waypoint you are flying to, with its ident, distance, bearing and time, and the approach, airway, SID or STAR it is on.
- **D** reads the distance and time to the destination. It needs the aircraft moving and says "not computed" when it is stopped.
- **Shift+D** reads the distance and time to the top of descent. It leaves the time out when the aircraft is stopped, and says "no vertical path computed" when no descent is programmed.

The speeds are on six more keys:

- **Shift+1** reads the stall speeds, with landing flap and clean.
- **Shift+2** reads manoeuvring, never-exceed and maximum cruise.
- **Shift+3** reads best glide.
- **Shift+4** reads approach and short field.
- **Shift+5** reads rotate and climb.
- **Shift+6** reads the flaps you have set with their limit, and the next setting with its own.

The speeds the G1000's speed tape shows are read from it, and like the tape they do not change with your weight. Manoeuvring, approach and, on the XLS, the climb with the flaps up are not on the tape. They come from the flight manual, for the weight you have now, and above the maximum weight they stay at the manual's last figure. If the tape cannot be read, the key says *"Speed tape not read"* and gives the manual's speeds.

Shift+F does not match the MFD's fuel totalizer, and is not meant to: the totalizer is a figure you set yourself on the Engine page, which then counts down by fuel used. F and Shift+F read the tanks.

## Setting power by ear {#da40-power-calls}

BA tells you the engine's power when you have set it, because in the air the engine sounds nearly the same at most settings.

- **After you move the power lever or throttle**, you hear the power once, when the lever has stopped and the engine has caught up. On the NG it is the load, for example *"Engine load 63 percent"*, and on the XLS the manifold pressure, for example *"Manifold pressure 23.4 inches"*. While the lever is moving BA says nothing.
- **When the power changes by itself**, with the lever still, you hear it each time it has moved 5 percent on the NG or 2 inches on the XLS from the figure you last heard. This happens in a long climb, and it can also be the first sign of an engine problem.

The engine takes a moment to follow the lever, so wait for the figure before you adjust again. If the move changed nothing, BA says nothing.

The colours are those of the gauge on the G1000. The NG's load is green up to 92 percent, the most you may use continuously, and yellow above that for take-off. You hear *"Engine load yellow, 95 percent"* there and *"Engine load green, 90 percent"* when you are back. The XLS's manifold pressure is green from 15 to 30 inches and red from 31.

Press Output **E** to hear the power at any time. These calls wait for other speech to finish. To silence them, untick **Engine Load** (NG) or **Manifold Pressure** (XLS) in the Monitor Manager.

## The DA40-NG {#da40-ng}

- **Power and Levers**: the single power lever, as a percentage of travel, and the go-around button on it. Output E and P say the load and the RPM the FADEC commands.
- **Engine Start**: the electric master, the engine master and its guard, the start key (hold it and release it, as in the real aeroplane), and the glow state: on a cold engine wait for the glow indication to go out before you crank.
- **ECU**: the ECU voter (ECU A, AUTO, ECU B) and the ECU test, which BA holds for you until the test completes, about 30 seconds, saying first any condition that is not met. At the end BA says once whether each ECU passed. With the engine master off, the same button resets latched failures and charges the batteries.
- **Fuel Pumps**: the fuel pumps and the transfer pump.
- **Fuel System**: the fuel valve with its safety wire, and refuelling. The fuel gauge stops at 14 gallons, and BA says so rather than reading it as a quantity.

## The DA40-XLS {#da40-xls}

- **Power and Levers**: throttle with its go-around button, propeller and mixture. When you move the mixture or the propeller lever with the simulator's keys or your own hardware, BA says where it ended up as soon as it stops, for example *"Mixture 60 percent"*, *"Mixture full rich"* or *"Mixture idle cut-off"*. Untick **Mixture** or **Propeller** in the Monitor Manager to silence it. When you move the throttle you hear [the manifold pressure](#da40-power-calls). The Status Display has all three positions; Output E reads the throttle and mixture, and Output P the propeller.
- **Mixture and Propeller**: **Set Best Mixture**, which lets the aircraft set the mixture and says where it settled, and **Cycle Propeller** for the run-up. To lean by hand, see [Leaning with Lean Assist](#da40-leaning).
- **Magnetos**: the ignition key (OFF, R, L, BOTH, START). START cranks until you let go: when the engine fires, choose BOTH, as you would turn the real key back, or press **Release Starter**. You hear *"Starter released, engine running"*. During a magneto check BA says the RPM drop on each side.
- **Priming**: how far the engine is primed and whether it is flooded, with Clear Flooding.
- **Fuel System**: the fuel selector (LEFT, RIGHT, OFF) and refuelling. The electric fuel pump is on **Fuel Pumps**.
- **Engine Start**: the aircraft's own auto-start and auto-shutdown, narrated step by step if you use them.

### Leaning with Lean Assist {#da40-leaning}

These are the steps from COWS's own checklist, for the cruise.

1. Set the manifold pressure, RPM and fuel flow from the power table.
2. Turn Lean Assist on: press Output **Alt+S** for the MFD's Engine page, then **Alt+K**, and Enter on the Assist softkey, number 10.
3. Pull the mixture back slowly. Output **Shift+P** says *"No peak yet"* and the hottest exhaust, which climbs.
4. When you hear, for example, *"Cylinder 3 peaked at 1484 degrees fahrenheit"*, stop. From now on Shift+P starts with that cylinder. The call comes once it is 10 °F (6 °C) past its peak, so a touch forward brings you back to *"Cylinder 3 at its peak"*. That is **best economy**, for power settings below 75 percent.
5. For **best power**, push the mixture forward until Shift+P says that cylinder is about 100 °F (55 °C) below its peak: *"Cylinder 3, 100 degrees fahrenheit below its peak"*.

Press Shift+P as often as you like while the lever moves; each press cuts off the one before. It follows the cylinder that peaked first, also when others peak after it. The **Lean Assist** line on the Mixture and Propeller panel has all four. Turn Assist off and on again to start over, for example after a power change. If you start BA when several cylinders have already peaked, Shift+P says *"First peak not known"*, and turning Assist off and on starts over here too. With it off, Shift+P reads the temperatures alone.

## The First Officer and checklists {#da40-checklists}

### What it is {#da40-fo-what}

Output **Shift+C** opens the DA40's [First Officer](first-officer.md), named for your model, "DA40-NG First Officer" or "DA40-XLS First Officer". Its flows follow the aircraft's own COWS checklist pages, in their order: Before Engine Start, Engine Start, After Engine Start, Taxi, Before Take-off, Line Up, Climb, Cruise, Descent, Approach, Final, After Landing and Shutdown. The XLS has two more starts, the page's other procedures: Flooded or Hot Engine Start, and Engine Start, Reprime.

You do not have to choose between them. **Engine Start** works for a cold, a warm and a flooded XLS: it primes only when the engine is short of fuel, and otherwise says *"Not priming: the engine has fuel enough already"*. If the engine does not catch, run **Engine Start, Reprime**.

Its checklists are those same COWS pages, read from the installed aircraft in COWS's own words, beside each flow's own list. The Weights/Speeds and Tips and help pages are there too, to read: Tips and help is where COWS writes down its operating advice (warm-up times, power settings for the circuit, how to reset failures). The pages follow the aircraft through COWS updates.

### What the First Officer does {#da40-fo-does}

It sets the switches each page lists and runs the tests the pages spell out: the flap travel test before engine start, the start itself (the key held until 500 RPM, and on the XLS the priming and the mixture run in as the engine fires), the pitot heat test, the standby altimeter set to match the G1000's, the standby horizon caged, the NG's ECU voter check and ECU test, and the XLS's propeller cycle and magneto check at 2000 RPM, during which you hear each magneto's drop. It closes a door only when it reads open.

It does not move the power lever or throttle, except to the positions the XLS start gives, and it never sets the transponder code, the QNH on the G1000, a frequency, the autopilot or the flight plan. When a page asks for a lever at a position ("Throttle: 2000RPM"), the First Officer says it and waits for you. The ground lean, power settings and anything "as required" are yours.

**The XLS's mixture at a high airfield.** Full rich is too rich in thin air: above a density altitude of 5,000 feet the engine loses power, and pushing the throttle forward quickly from idle can stop it. There the First Officer leans the mixture for the altitude, as the engine fires, before take-off and on final, and says how far: *"Mixture: 73 percent, leaned for the altitude"*. Below 5,000 feet it is full rich. If you have set best power yourself, before take-off or on final, it leaves the mixture alone and says where your lever is. Move the throttle smoothly, over two or three seconds.

Before Engine Start stops at once unless the engine reads stopped and you are on the ground, the engine starts unless the engine reads stopped, and Shutdown unless you are on the ground. A tick that switches the engine master, the mixture or the ignition off before the start, or the electric master off, is done only on the ground with the engine stopped; otherwise it is refused and the First Officer says why. The fuel pump's off lines are not refused: it is the boost pump you switch off in the climb.

### After take-off {#da40-fo-automation}

- The automatic autopilot engagement (Settings, First Officer) waits for 800 feet above the ground on the DA40, the GFC 700's own limitation, whatever height you set.
- **Auto-manage flaps** (Settings, First Officer, off by default) raises the flaps above 400 feet after take-off, once you are at the climb speed. On the way down it sets T/O below 1,500 feet above the ground and LDG below 600, each only when you are at least 5 knots under its limit. Come in faster than that and they wait for you to slow down. You hear, for example, *"Speed checked. Flaps T/O."* A setting you move yourself is left alone, and after a go-around the flaps are yours.
- **Auto-manage fuel transfer** (NG only, off by default) switches the transfer pump on in the air when the auxiliary tank holds 6 gallons more than the main, *"Auxiliary tank 6 gallons over the main. Fuel transfer on."*, and off when they are even or when you come below 1,500 feet above the ground. The manual allows 9 gallons between them. If you switch the pump off yourself, it stays off. If the switch does not move, you hear *"Fuel transfer did not come on."* and the transfer is yours.
- The DA40 has fixed gear, so the automatic gear calls never fire on it.
- At the transition altitude from your SimBrief plan, the First Officer sets both altimeters to 29.92, and at the transition level reminds you to set the local pressure. Above and below 10,000 feet it switches the landing and taxi lights.

## Failures and simulation {#da40-simulation}

The **Simulation** section holds the aircraft's whole failure set, grouped as COWS groups it, with every failure the random picker can raise, the breaker trips, engine damage and its reset, and the two force-feedback options. The other COWS options, such as random failures, state saving and the steering mode, are on the menu of the MFD's Engine page: open the Engine page with its softkey, then press **Ctrl+E**. A failure graded from 0 to 100 is spoken when it starts and when it gets worse. Engine damage survives a reload, as in the aircraft; the reset is in the same section.

## Things worth knowing {#da40-quirks}

- **Held controls.** The ECU test, the standby horizon cage and the fuel valve's safety wire are held, not clicked, and BA holds them for the right time. Press once and let it run.
- **Silent switches.** BA's panel controls make no cockpit sound. Confirm a change by reading it back.
- **Guards.** The engine master and emergency battery guards open and close, but in the simulator they do not block their switches, and the aircraft opens the engine master guard by itself when that switch is moved.
- **Steering assist.** The gear is fixed, so your toggle-landing-gear key switches the nosewheel steering assist instead, as COWS designed it, and BA says the mode: Real, Autobrake or NWS.
- **Take-off calls.** Takeoff Assist calls *"Rotate"* at the rotation speed (67 knots on the NG, 59 on the XLS) instead of the airliners' *"80 knots"* and *"100 knots"*, which would come after the aeroplane is already flying.
- **Take-off trim.** Press Centre Trim on the Elevator Trim panel: centred is the take-off position on this aeroplane, and the AFM gives no number to calculate.
- **Refuelling.** There is no fuel panel in the cockpit, so the Fuel System panel offers the transaction: type the gallons for each tank, or Fill Both Tanks (19.5 gallons each, 39 in all). It reads back in the G1000's fuel units. On the ground with the engine stopped only. With GSX, its own refuelling is the more realistic way.

<nav class="guide-nav" aria-label="Guide chapters" markdown="1">

- [Previous chapter: Boeing Aircraft and the MD-11](boeing-aircraft-and-the-md-11.md)
- [Next chapter: General Flying Concepts](general-flying-concepts.md)
- [Guide contents](index.md)

</nav>
