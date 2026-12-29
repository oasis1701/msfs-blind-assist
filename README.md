# MSFS Blind Assist
![Platform: Windows](https://img.shields.io/badge/platform-Windows-blue.svg)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
![GitHub Downloads](https://img.shields.io/github/downloads/oasis1701/msfs-blind-assist/total.svg)

> A screen reader accessible Windows application allowing totally blind flight simulation enthusiasts to control and fly aircraft in Microsoft Flight Simulator with a keyboard and their choice of peripherals.

## About

This application uses Windows standard controls, screen reader announcements and global hotkeys to give full control of supported aircraft in MSFS2020 and MSFS2024 to people who are blind or visually impaired.

## Download

- **Stable release:** [Download MSFSBA.zip (latest release)](https://github.com/oasis1701/msfs-blind-assist/releases/latest/download/MSFSBA.zip). The release notes are on the [latest release page](https://github.com/oasis1701/msfs-blind-assist/releases/latest), and older versions on the [Releases page](https://github.com/oasis1701/msfs-blind-assist/releases).
- **Preview build:** [Download MSFSBA-preview.zip (rolling preview)](https://github.com/oasis1701/msfs-blind-assist/releases/download/preview/MSFSBA-preview.zip). The preview is rebuilt every time a change lands on `main`, so it has the newest work, reviewed and tested, but with far less flying time than a release: bugs and stability problems are more likely. Everything it contains since the last release is listed on the [preview release page](https://github.com/oasis1701/msfs-blind-assist/releases/tag/preview).

Both builds come as a zip. Extract it to a folder of your choice and run `MSFSBlindAssist.exe`. To update by hand, close MSFS Blind Assist and extract the new zip over the same folder.

MSFS Blind Assist needs the **.NET 10 Desktop Runtime (x64)** from the [.NET 10 download page](https://dotnet.microsoft.com/download/dotnet/10.0). If it is missing, the app says so when you start it and points you to the download.

Once installed, the app checks GitHub for updates at startup and installs them for you. It offers release builds by default; switch to the preview channel under **Settings → Updates** to be offered previews as well. See [Updates and release channels](docs/updates.md) for the details, including how to go back from a preview to a release.

## Features
- Panels for supported aircraft that allow blind users to use their keyboard to scroll through switches, knobs, and similar controls and interact with them.
- Global hotkeys for accessing a comprehensive set of features, such as on-demand readout of heading/speed/altitude/VS and many more
- Continuous monitoring of aircraft systems and announcing changes, for example, Master Warning and Master Caution alerts and many more.
- Turn-by-turn taxi guidance with a stereo-panned audio steering tone ("taxiway localizer") and spoken announcements for turns, taxiway crossings, hold-shorts and arrivals. Enter your ATC clearance and the app routes you through the exact taxiways — works on any airport the user's database covers, not just major hubs.
- Real-world taxiway and gate names, filled in automatically. Where your scenery's database leaves taxiways unnamed or uses different names/gate numbers than ATC, the app quietly adds the real names from OpenStreetMap and the X-Plane Scenery Gateway (your database always stays authoritative). Differing names appear as their own labeled dropdown entries — e.g. pick "B (HAWKER)" or "Gate 131 (GH 5)" — so you can enter exactly what ATC says. Can be toggled off in Taxi Guidance Options.
- Accessible GSX Ground Services Pro window with screen-reader-readable menu, tooltip, service progress, invoices/receipts, and GSX settings access.
- Capability to teleport to and from gates to runways, still available for users who prefer it or for quick repositioning.
- Additional tools to assist visually impaired pilots to fly, for example, take-off assistance which announces when the pilot is deviating from the runway, as well as pitch monitoring.
- Touchdown feedback on every aircraft: read your last landing rate (touchdown vertical speed) and the peak g-force of the landing with a hotkey.
- A synthetic, audio Waypoint Flight Director for the en-route phase (Ctrl+F). Track your fixes in the 5 quick slots, optionally with crossing altitudes, and hand-fly to them by ear: a stereo-panned tone is the bank command and its pitch is the climb/descend command — you match it against a second tone of your actual attitude, the same idea as the landing guidance. Works on any aircraft with no autopilot or real flight director required; it fills the gap so you can hand-fly a climb, a vector or a leg to a fix instead of engaging the autopilot right after takeoff.
- Aircraft-specific dedicated systems. On the FlyByWire A32NX for example, blind users can hear and read all engine and display warning messages, read fuel and payload and weight/balance details in full, hear Flight Mode Annunciator messages, get on-demand information on next waypoint, etc.
- An extensive text-based location and map viewer. Configurable with filters, lets users read direction and distance to major and small cities, landmarks, terrain and water bodies while they fly, plus the sea, bay or lake they are over and how far the coast is! It works offline from free location data (GeoNames and Natural Earth) downloaded once from the settings, with no account needed.
- A full-featured flight plan route viewer that supports SID, STAR and approach procedures, with waypoint tracking during flight.
- Airport and runway lookup
- Much more

## Requirements

Windows 10 or 11 (64-bit) with the **.NET 10 Desktop Runtime (x64)**; see [Download](#download).

A screen reader: announcements are spoken (and brailled, where the screen reader supports it) through [Prism](https://github.com/ethindp/prism), which reaches NVDA, JAWS, ZDSR (Zhengdu Screen Reader), PC-Talker, Boy PC Reader, ZoomText, Sense Reader, System Access and Window-Eyes. With none running, MSFS Blind Assist speaks with Windows' built-in voice (SAPI).

### MobiFlight WASM module

To operate cockpit switches and knobs on the **FlyByWire (A32NX and A380X)**, **Fenix A320** and **iniBuilds A350** aircraft, MSFS Blind Assist needs the free **MobiFlight WASM module** installed. The app uses it to reliably set the aircraft's internal variables; without it, many controls on these aircraft will not respond (reading and announcements still work). PMDG and HorizonSim aircraft do not require it.

Download it from the [MobiFlight WASM module download page](https://mobiflight.com/download/thank-you), then place the module in your MSFS Community folder (the same place your add-on aircraft live) and restart the simulator.

## Supported Aircraft

### FlyByWire Airbus A320neo

Full accessibility support for the free FlyByWire A32NX.
- Panels fully supported across the overhead, glareshield, main instrument and pedestal sections, with read-only status fields that list live system readouts.
- All upper ECAM (E/WD) messages, cautions and memos readable and auto-announced, thanks to FBW's exposed variables; FMA (Flight Mode Annunciator) announcements.
- The PFD, ND, ISIS and System Display pages are read through the accessible panel status boxes; the E/WD also opens as a pop-out window (Alt+E).
- All FCU controls accessible, with dedicated value-entry windows (speed, heading, altitude, V/S, autopilot, altimeter) and knob push/pull.
- Fuel, payload, weight and balance details fully supported.
- MCDU accessible straight from the aircraft's own display for full FMS programming (FBW's SimBridge is optional: used for printouts, and as a fallback).
- Accessible **DCDU (CPDLC datalink) window**, opened with Ctrl+Shift+D: read ATC uplinks and answer them — WILCO, STANDBY, UNABLE, and the real two-step send — with any FBW ACARS provider (Hoppie, SayIntentions, BeyondATC).
- Spoken **TCAS guidance**: traffic and resolution advisories announce as they happen, including the "what to fly" vertical-speed instruction during a resolution advisory.
- Accessible flyPad EFB (Electronic Flight Bag), opened with Shift+T: the live flyPad tablet is rendered as a browsable document you read and operate with your screen reader — Dashboard, Ground Services, Payload, Fuel, Settings, Navigraph, Checklists and more. (This supersedes the old mouse-coordinate workaround — the EFB is now fully accessible.)
- All our shared features are integrated as well, including taxi guidance, the landing exit planner, hand-fly and visual landing guidance, route viewer, gate/runway teleport, METAR report, location info and text-based map.

### Fenix A320 CEO

MSFS Blind Assist now supports the Fenix A320. It allows totally blind individuals to hear and control this magnificent aircraft
- The application allows control of over 300+ switches and knobs across the overhead, main instrument, pedestal and glareshield sections.
- Global hotkey support for FCU operations, pulling and pushing knobs, adjusting FCU values, toggling Autopilot controls, etc.
- Monitoring over 470+ light annunciators, gauges, electrical buses and aircraft switch states for automatic announcement to screen reader software as they change.
- Using the power of Google Gemini to read Fenix displays, such as ECAM, ISIS, PFD and Navigation displays, Requires users own free AIStudio API key.
- All our previous features are already integrated to this aircraft as well, including the route viewer, gate/runway teleport, metar report, our full-featured location info and text-based map and many more.
- Comes with a hotkey list guide that shows all the global hotkeys that are currently supported through the input and output modes.
- A First Officer, opened with Shift+C in output mode: interactive checklists that tick themselves as the aircraft is set up, and flows the First Officer runs for you.

#### Fenix A320 MCDU access

The Fenix A320 MCDU is accessible directly through MSFS Blind Assist. See the Fenix hotkey guide (File menu > Hotkey List Guide inside the app, or the text file in the "hotkey guides" folder) for the relevant shortcuts. A standalone Chrome extension previously offered this functionality; the native integration supersedes it and is the recommended way to interact with the MCDU.

#### How to read Fenix's displays with our AI-powered describer
Please switch to the 8th instrument camera view by pressing Ctrl+8 on MSFS2020 or Shift+8 on MSFS2024, then:
- Output mode > Alt+E to read the engine and warning display (upper ECAM)
- Output mode > Alt+S to read the system display (lower ECAM)
- Output mode > Alt+N to read the navigation display

Switch to the 9th instrument camera view and then:
- Output mode > Alt+P to read PFD
- Output mode > Alt+I to read the ISIS display

### PMDG Boeing 777

Full accessibility support for the PMDG 777.
- Accessible panels across the overhead, glareshield, main instrument and pedestal sections for control of switches, knobs and selectors.
- MCP (autopilot) controls with dedicated dialogs for entering speed, heading, altitude and vertical speed / flight path angle, plus live engaged-mode readouts.
- Accessible CDU (Captain, First Officer and Observer) for full FMC programming.
- Radio and transponder tuning, Master Warning / Caution annunciators, and continuous monitoring of annunciator lights and system states.
- Accessible EFB (Electronic Flight Bag), opened with Shift+T — Dashboard, Preferences, Navdata, Performance, Ground Ops, Weights & Balance and Manuals.
- Cockpit furniture panels (Cockpit section): armrests, foot and shoulder heaters, sun visors, sliding windows with handle and clipboard, window shades, cockpit and crew-rest doors, cockpit curtain, and all four worktables.
- Using the power of Google Gemini to read PMDG displays. Requires the user's own free AIStudio API key.
- System Display synoptic read-outs (Displays section → System Display) — standardized status pages organized like the real Display Select Panel synoptics (Engine, Status, Electrical, Hydraulics, Fuel, Air, Doors, Gear, Flight Controls), read live from the SDK broadcast and stock simulator data with no display OCR required.
- All our shared features are integrated as well, including taxi guidance, the landing exit planner, route viewer, gate/runway teleport, METAR report, location info and text-based map.

### PMDG Boeing 737 (NG3)

Full accessibility support for the PMDG 737, covering the 737-600, -700, -800 and -900.
- Accessible panels across all systems — electrical, hydraulics, pressurization, APU, fuel, fire protection, anti-ice, lights and more.
- Full MCP (autopilot) button set (CMD A/B and every mode) with live engaged-state readouts and direct-set dialogs for speed, heading, altitude and vertical speed.
- Accessible CDU (Captain and First Officer) for full FMC programming.
- NAV radio tuning (Ctrl+N), altimeter set and readout in both hPa and inches (B / Ctrl+B), and EFIS Minimums entry.
- Spoken flap position, speed-brake lever position, real stab-trim units, fire-handle operation, and Master Warning / Caution recall.
- Boris Audio Works sound-pack panel and the full set of system test buttons.
- Accessible EFB (Electronic Flight Bag) across all four variants, opened with Shift+T — Dashboard, Preferences, Navdata, Performance, Ground Ops, Weights & Balance and Manuals.
- Using the power of Google Gemini to read 737 displays. Requires the user's own free AIStudio API key.
- All our shared features are integrated as well, including taxi guidance, the landing exit planner, route viewer, gate/runway teleport, METAR report, location info and text-based map.

### HorizonSim Boeing 787-9

Full accessibility support for the HorizonSim 787-9, including Microsoft Flight Simulator 2024.
- Accessible FMC / CDU read live with no add-on or Community-folder mod required, working in both MSFS2020 and MSFS2024, with an alternate LSK key layout (F1–F12).
- Accessible panels for IRS (with live alignment status and minutes-to-align), anti-ice, signs, lights, landing, pressurization, cooling, annunciators, APU, external power and ground services.
- A full EICAS window (Alt+E) — per-engine N1/EGT/N2/oil, fuel, gross weight, TAT and the live crew alerts (warnings/cautions/advisories) in a navigable window — plus a live system synoptic display window (Alt+S, HYD/ELEC/FUEL/AIR/APU/OXYGEN). Optional AI-vision read-outs for the ND, PFD and standby instrument.
- A 787 Monitor Manager (Ctrl+M) to silence any automatic announcement you don't want.
- Autopilot and autothrottle controls (including Flight Director, autopilot disconnect and transponder ident), ALT INTV, mach input, baro/altimeter set and announcements (in both hectopascals and inches), and TCAS gate lookup.
- All our shared features are integrated as well, including taxi guidance, the landing exit planner, route viewer, gate/runway teleport, METAR report, location info and text-based map.

### FlyByWire Airbus A380X

Full accessibility support for the FlyByWire A380X — the free, high-fidelity A380-842. **No add-on or Developer Mode is required**: MSFS Blind Assist reads the real cockpit displays live through the simulator's internal display engine, so there is nothing to install.

- The A380's second-generation cockpit — the **MFD** (multi-function display) replacing the classic MCDU, driven through the KCCU — is presented as a flat, screen-reader-friendly list you arrow through and operate with Enter. Full FMS flight planning: SimBrief route load, departure/arrival (runway, SID, STAR, approach), performance and weights, airways, holds, and clearing discontinuities.
- **ATC COM** datalink (CPDLC, D-ATIS), **SEC** secondary flight plans, and the **SURV** surveillance pages (transponder, TCAS, weather radar, TAWS).
- The **flyPad / EFB** (loading, fuel, ground services, charts, failures, settings) rendered as a real accessible web document.
- A dedicated **Radio Management Panel (RMP) window** that reads the live RMP screen as a list (VHF/HF/TEL active and standby, transmit/selected, messages) with a Captain/First Officer selector — type a frequency and it tunes the radio the realistic way, announcing the result as it auto-completes.
- The live **Electronic Checklist (ECL)** — the real cockpit checklists and any active abnormal ECAM procedure — fully interactive, with sensed items ticking themselves as you perform them.
- Accessible panels across the overhead, glareshield, pedestal and displays for every system; the **16 System Display (SD) pages** and the **E/WD** read aloud, including the full Flight Warning System stream — failure titles, action lines, memos, and the STS / ADV / FAILURE-PENDING status reminders.
- Automatic announcements: Master Warning/Caution, the full **FMA**, autopilot, approach capability, **spoken TCAS guidance** (traffic/resolution advisories with the "what to fly" vertical-speed instruction), ROW/ROP runway-overrun protection, and **OANS + Brake-To-Vacate (BTV)** with dry/wet stopping distance and rollout call-outs.
- Honours the A380's own units in MSFSBA's read-outs: **metric altitude** (FCU MTRS — every altitude reads, and the FCU altitude input is entered, in metres) and **kg/lb weight**; the clock chronometer and elapsed-time counter; pitch/rudder trim; fuel pumps; and the audio control panel.
- All our shared features are integrated as well, including taxi guidance, the landing exit planner, route viewer, gate/runway teleport, METAR report, location info and text-based map.
- A complete screen-reader-first manual ships in the `Guides` folder (`Guides/a380-manual.html`).

### iniBuilds Airbus A350

Full accessibility support for the iniBuilds A350 (A350-900, A350-900 ULR and A350-1000), version 2.0.0 or later. The A350's displays are pictures with no text to ask for; MSFS Blind Assist reads what they show, and **nothing is written into the simulator, and no add-on or Developer Mode is needed for it** (operating the controls needs the MobiFlight WASM module, above). The first start after an A350 update, and after some updates of MSFS Blind Assist, says "A350 displays getting ready" while it prepares them (a few seconds on a fast PC, half a minute or more on an older one); leave MSFS Blind Assist open until it says the displays are ready.

- Every cockpit control that does something in the simulator, one panel for each panel of the cockpit, in the order the flows work them: overhead, glareshield, instrument panel, pedestal, the displays and the cockpit around you. Each button shows its light or state; switches and lights speak when they change on their own.
- Every display read as text: the **E/WD** (warnings, cautions, memos and procedures, spoken as they appear), every **SD** page, both **PFDs** (with FMA call-outs) and **NDs**, the FCU, the RMPs, the standby displays and the BAT display.
- The **MFD**, driven through the KCCU, as a list you arrow through and operate with Enter: flight planning, performance, the checklists, radio navigation and ATC COM. FMS messages are spoken even with the window closed. The ATC mailbox has a window of its own.
- The **OIS** on both sides as an accessible web document: T.O and LDG performance with spoken results, loadsheet, flight folder and company messages.
- The **EFB tablet** on both sides: the dashboard, the SimBrief import and flight planner, weight and balance, ground services and doors, failures, autosaves and settings. Its Streamer Mode hides your account names in MSFS Blind Assist too.
- The **First Officer**: flows from cold and dark to securing the aircraft, with the aircraft's own checklists as its read-backs.
- The FCU windows (speed, heading, altitude, V/S, autopilot, altimeter) and an RMP window (type a frequency, load it as standby, swap it in; squawk).
- **Brake-To-Vacate** from the ND window: the exits the aircraft offers, armed in one step, with rollout call-outs.
- Automatic announcements: the FMA, V1, Rotate and V2 and the V-speeds as entered, the FCU altitude window and baros, IRS aligned, lever positions, Master Warning and Caution; METRIC ALT is honored in the altitude read-outs and call-outs.
- All our shared features are integrated as well, including taxi guidance, the landing exit planner, route viewer, gate/runway teleport, METAR report, location info and text-based map.

## VATSIM (vPilot)

MSFS Blind Assist can announce VATSIM network activity reported by [vPilot](https://vpilot.rosscarlson.dev/) through your screen reader: connections and disconnections, private messages, radio chatter on the frequencies you're tuned to, and SELCAL alerts.

It's off by default. Turn it on from **Settings → VATSIM**: tick the master switch and press OK, and MSFS Blind Assist finds your vPilot installation and installs the plugin for you — you just need to restart vPilot afterwards so it picks the plugin up. Mute announcements for the rest of a flight at any time with **Output mode > Alt+V**, without opening Settings.

If you used the older standalone `vPilot-to-TTS` tray application, its vPilot plugin is removed automatically the first time this feature installs its own — you only need to uninstall the old tray application yourself.

## Discord
Please join us on discord for support or to hang out with us:
https://discord.gg/7udKUYFFY7

## FAQ

### How can people use computers if they can't see anything?

Blind and visually impaired users can use screen reading software to navigate and interact with computers, as well as phones and tablets.
For more information, please see:
https://abilitynet.org.uk/factsheets/introduction-screen-readers

### What's the point of using a flight simulation software to fly if user can't see the screen properly?

This is a common question and a curiosity within the aviation community and other industries that are less accessible and exposed to people with disabilities. While I can't speak for every individual, it's worth noting that users with disabilities should not only have access to essential services and infrastructure, but also be supported in hobbies they enjoy, enabling them to engage with topics they're interested in and socialize within those communities.
In our case, a person who is totally blind or lacks the vision to interact with a simulated aircraft might enjoy a lot of the aspects of the simulation, such as:
- Executing real-life procedures to their capability
- Learning all the theories and studying documentation and subjects regarding aviation
- Flying alongside sighted users, joining communities, and conversing in the same space on the subject that they enjoy
- Using AI to describe scenery while they fly
- Collecting and logging virtual flights, just like sighted users
- and more

## Authors
Developed and maintained by Hadi Rezaei

Navdata Reader command-line tool by Alexander Barthel to build the airport and navigation databases.

## Contributors
- Francesco Tissera ([@francescotissera1211](https://github.com/francescotissera1211)) — lead contributor and the project's most prolific author. Originated and built the bulk of the FlyByWire A380X accessibility integration (overhead / electrical / hydraulic / fuel / bleed / condition / pressurization / fire panels, decoded System Display pages, the ported 1507-entry ECAM message database with colour-aware E/WD auto-announce, the accessible MCDU with full-page scraping and go-to-page navigation, OANS/BTV and RMP/audio control panels, FCU push/pull with read-back, PFD/ND/ISIS display read-outs, EGPWS and stall-warning safety aurals, ROW/ROP protection, weight units, Ground Services, and the HTML manual + checklist), plus the FlyByWire A32NX parity panels (split EFIS, ADIRS, ELEC, pressurization, ventilation, source switching, audio, thrust levers, wipers, clock and flight-control-computers panels, the Ctrl+M monitor manager, and system auto-announce). Built the Visual Landing Guidance dual-tone glideslope system (per-aircraft profiles, live-AoA nominal pitch, per-runway glideslope calibration, flare tuning, PMDG 777 FMC VREF) and its HandFly integration; turn-by-turn taxi guidance, landing exit planner and rollout phase; ActiveSky weather-radar integration and weather-update auto-announce; PMDG 777 enhancements (announcement monitor, FMC settings, alternate LSK keys, Nav Rad button, enhanced PROG-page distance); the Cold Temperature Altitude Correction calculator; time hotkeys; and hard-pan / invert-pan tone options
- Tobias Heath ([@heath-toby](https://github.com/heath-toby), &lt;heathtobias@gmail.com&gt;) — accessibility testing and bug fixes: taxiway connectivity at KSFO and similar airports, KPHX 07R ILS spatial fallback, landing-exit activation freshness, taxi steering tone pulse / continuous transition, ground-speed announcer rounding and source-field correction, turn direction from aircraft heading, ActiveSky visibility unit preservation, PMDG PROG event-path fix
- Gus Pacleb ([@kn4iee](https://github.com/kn4iee), &lt;augustu.pacleb@gmail.com&gt;) — FlyByWire accessibility contributor: the shared accessible flyPad EFB for both FBW jets (WebView2 browser mode over the Coherent DevTools transport — Ground Services / Payload / Fuel, Settings, Quick Controls, door open/closed states, throttle calibration), the FlyByWire A32NX accessible MCDU (SimBridge relay), the FlyByWire A32NX cockpit parity audit pass (decoded SD pages and Upper E/WD, weight-unit and distance/top-of-descent hotkeys, light-switch and V-speed fixes, safety aurals), and the data-only OANS/BTV rework, Fenix-style FCU windows (speed / heading / altitude / V-S / autopilot / baro), screen-faithful MFD F-PLN/PERF/SURV/D-ATIS read-outs and colour-aware E/WD auto-announce on the A380X; plus A380X systems fixes (engine-start ignition fan-out, hydraulics, fuel pumps, seats, cabin lighting, GPU and ground-service announcements, ROW/ROP and BTV rollout call-outs, distance/time-to-destination hotkeys), HorizonSim 787-9 FMC bridge FS2024 support (in-place patching, community-folder detection), PMDG 777 center/right CDU index fixes, and the Coherent-debugger developer tooling

## Usage and Documentation
See [Download](#download) above for the current release and preview builds. The complete user guide is online at [msfsblindassist.com/guide](https://msfsblindassist.com/guide/), with a separate edition for the preview build, and comes with the app as one page: Help, User Guide. Its source is the [guide](guide/) folder, which changes together with the app (see [docs/user-guide.md](docs/user-guide.md)). The app also lists every hotkey under File, Hotkey List.

## Contributing
Pure-logic changes should come with characterization tests in tests/MSFSBlindAssist.Tests (CI runs them on every PR).

To add an aircraft or a feature, follow the walkthroughs in [docs/adding-features.md](docs/adding-features.md), with the short forms in [docs/QUICK-REFERENCE.md](docs/QUICK-REFERENCE.md). Their code examples compile as part of the test suite.

## License

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)

Copyright (C) 2025 Hadi Rezaei

This project is licensed under the GNU General Public License v3.0 - see the [LICENSE](LICENSE) file for details.
