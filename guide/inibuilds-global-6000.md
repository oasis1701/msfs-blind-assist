---
title: "iniBuilds Global 6000"
---

<div class="guide-part" markdown="1">

Chapter 3 of 3 in [Part 8: Aircraft Guides](index.md#part-7-aircraft-guides) of the MSFS Blind Assist user guide.

</div>

<nav class="chapter-toc" aria-labelledby="in-this-chapter" markdown="1">

<p id="in-this-chapter"><strong>In this chapter:</strong></p>

- [Before You Fly](#g6k-before)
- [How the Panels Are Organised](#g6k-panels)
- [What You Will Hear](#g6k-announcements)
- [The Autopilot Window](#g6k-autopilot)
- [Hotkeys](#g6k-hotkeys)
- [What Does Not Work Yet](#g6k-gaps)

</nav>

This chapter covers the iniBuilds Global 6000 business jet for Microsoft Flight Simulator 2024. Pick **iniBuilds Global 6000** from the Aircraft menu. Its support is new and comes in stages: this first stage gives you every cockpit switch, background announcements and an autopilot window. The flight management system, the displays and the radios come in a later stage; see [What Does Not Work Yet](#g6k-gaps). The complete key list is in the [Hotkey Reference](hotkey-reference.md#hk-global6000).

## Before You Fly {#g6k-before}

The Global needs the **MobiFlight WASM module** in your Community folder: BA operates every switch through it. Without it, a control you change says *"Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global."* See [What You Need](getting-started.md#gs-requirements) for where to get it.

The Global has no First Officer yet, so Output Shift+C says *"No checklist for this aircraft."*

## How the Panels Are Organised {#g6k-panels}

Press Ctrl+1 for the Sections list and Ctrl+2 for the Panels list. The Global has four sections, and their panels are in the order the aircraft's Normal Procedures visit them: work down the list and you follow the flows.

- **Overhead**: Fire Protection, Hydraulics, Electrical, Exterior Lights, APU, Cabin Systems, Aural Warning, Fuel, Engine, Temperature, Bleed and Air Conditioning, Anti-Ice, Pressurization, Windshield Heat, Passenger Signs and Emergency Lights, Standby Compass, Reading Lights, Oxygen, Recorders.
- **Glareshield**: Captain's Tuning Panel, Flight Control Panel, First Officer's Tuning Panel.
- **Main Panel**: Pilot Side Panels, HUD, Standby Instrument, TAWS, Landing Gear, Yokes.
- **Pedestal**: Engine Run, Flight Spoiler, RAT and Gear Release, Cockpit Lights, Parking Brake, Reversion Switch Panel, Ground Lift Dump, Trims, Thrust Levers, Crew Area.

Within a panel, the controls are in flow order too, and a guard always comes directly before the switch it covers: open the guard, then set the switch.

Some things to know about the controls:

- **Push-buttons say "pressed".** A button with no state you can read, such as a test button, says *"Voice Recorder Test pressed"*. BA holds it for you: a quarter of a second for an ordinary button, two seconds for the voice recorder and oxygen tests.
- **Spring-loaded switches come back by themselves.** The manual pressurization and pack temperature switches spring back to their middle position about a second after you move them, as on the aircraft.
- **The APU start.** Set the APU knob to Start and leave it: the aircraft returns it to Run by itself once the start begins. Do not set it back to Run yourself during the start, or the start stops.
- **The RAT.** RAT Release deploys the ram air turbine, which stays out until you retract it from the aircraft's EFB.

## What You Will Hear {#g6k-announcements}

When a switch changes in the cockpit, whether you clicked it in the simulator or the aircraft moved it, BA says its name and new position: *"Beacon: Red"*. A change you make in BA's own panels is not repeated, because your screen reader has already read it.

The autopilot is announced as it changes: the autopilot itself (*"Autopilot: Engaged"*), the flight director, each lateral and vertical mode (*"Heading Mode: On"*), half bank, the side the autopilot is coupled to, and VNAV.

When many switches change at once, for example when you set a panel state from the aircraft's EFB, you hear the first five, then a pause, then one line with the total: *"34 cockpit switches changed"*.

Use [The Monitor Manager](core-concepts.md#monitor-manager), Output Ctrl+M, to silence any of these. A switch you silence is not counted in the total either.

## The Autopilot Window {#g6k-autopilot}

Press Input Ctrl+P. The window opens on the lateral modes. From the top:

- **Lateral modes**: the lateral modes engaged now, such as *"Heading"* or *"Approach"*, or *"None"*.
- **Vertical modes**: the same for altitude hold, flight level change, vertical speed, glideslope and VNAV.
- **Autothrottle**: the aircraft does not publish whether the autothrottle is engaged, so this says so.
- **The four targets**: heading, speed, altitude and vertical speed, each followed by a **Set** button that opens the same dialog as Input Ctrl+H, Ctrl+S, Ctrl+A or Ctrl+V.

Then come the flight control panel buttons, in the panel's own left-to-right order, followed by the thrust lever buttons: Autothrottle, Autothrottle Disconnect and Go-Around. A button whose state BA can read shows it, for example *"Heading: On"* or *"Coupled Side: Captain"*. The Yaw Damper, the Autothrottle, the Heading Sync and the push-buttons cannot be read, so they say *"pressed"*.

<div class="callout note" role="note" markdown="1">

**Note:** Turning the yaw damper off also disconnects the autopilot, as on the real aircraft.

</div>

The altitude you type is rounded to the nearest 100 feet. Escape closes the window.

## Hotkeys {#g6k-hotkeys}

The Global uses the general hotkeys, with these:

- **Input Shift+A**: autopilot on or off.
- **Input Shift+P**: approach mode.
- **Input Ctrl+J**: the autothrottle, through the thrust lever button.
- **Output Shift+H, Shift+S, Shift+A**: the selected heading, speed and altitude.

## What Does Not Work Yet {#g6k-gaps}

These need a separate add-on package for the Global, which is still being built:

- **The FMS.** Input Shift+M says *"Global FMS not available yet."*
- **The EFB.** Input Shift+T says *"Global EFB not available yet."*
- **The displays**: the PFD, the CAS messages, the synoptic pages and the engine display.
- **The radios, the transponder, the audio panels and the tuning panel menus.**
- **The armed autopilot modes and the autothrottle mode.** The aircraft shows a glideslope that is armed and one that is captured the same way, so BA calls it *"Glideslope Armed or Captured"*.

Not working yet: the **ELT** switch, which is left out of the panels.

<nav class="guide-nav" aria-label="Guide chapters" markdown="1">

- [Previous chapter: Boeing Aircraft and the MD-11](boeing-aircraft-and-the-md-11.md)
- [Next chapter: General Flying Concepts](general-flying-concepts.md)
- [Guide contents](index.md)

</nav>
