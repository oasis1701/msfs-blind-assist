# Synaptic A220-300 First Officer — in-sim test plan

Code: `MSFSBlindAssist/FirstOfficer/SynapticA220/`. Open with **Shift+C** (output mode). The live
ECL window stays on **Ctrl+Shift+C**, unchanged. Not yet flown: every item below is unverified until
you have heard it work.

Before you start: Settings → First Officer — leave auto flaps off (the A220 has none), keep
"Speak flow progress" on. Have `%APPDATA%\MSFSBlindAssist\logs\debug.log` ready: every FO write
the First Officer REFUSES is logged under `fo_a220`.

## A. Cold and dark at the gate (EFB start state Cold and Dark, GPU attached on the EFB)

1. Shift+C. Listen: the window opens on the tabs, title "First Officer — Synaptic A220-300".
2. Flows tab → **Power-on** → Start. Listen for, in order: "Engines stopped", parking brake,
   "Battery switches read" (up to 5 s; if they are never read the flow STOPS), battery 1 AUTO,
   battery 2 AUTO (a battery that does not read on within the verify window STOPS the flow — it never
   goes on writing into an unpowered aircraft), a 10 s wait for the displays, PTU AUTO, hydraulic pumps 3A, 3B,
   2B AUTO, landing gear lever DOWN, a Captain item "Thrust levers: IDLE", left and right run switch
   OFF ("Already set"), start mode AUTO, **external power ON**, nav lights ON, emergency lights
   ARM, then Captain items for equipment cooling and the ECL.
   - Check on the panels (Overhead → Electrical / Hydraulics; Eyebrow) that each switch moved.
   - **LIVE-VERIFY 1:** external power actually comes on line (the press is a toggle on
     `L:A22X External Power Toggle`). With NO GPU attached, the step must say "External power not
     available … left off" and nothing is pressed.
   - **LIVE-VERIFY 2:** the batteries come on (the definition toggles them). If a battery is
     already on, the step must say "Already set" and leave it on. Every switch step is now verified
     on its own read-back: a "Skipping: …" after a write means the control did NOT read back at the
     target within about 2.6 s — check that control by hand. External power is the likeliest one to
     read back slowly; note it if it says Skipping while the power did come on.
   - **LIVE-VERIFY 2b (hydraulics on the GPU):** with the pumps in AUTO on external power, check on
     EICAS (or listen) that the ACMPs behave normally — the checklist says AUTO here where the solo
     guide and the vendor's apron preset say OFF. If AUTO runs the pumps on the ground in a way you
     do not want, tell the lead: Power-on would then set OFF and Before Taxi set AUTO.
3. Checklists tab → Power-on Checklist: every line except ECL, thrust levers, APU or EXT PWR and
   equipment cooling should be ticked. Compare with the live ECL (Ctrl+Shift+C → Power-on): the two
   lists must be the same lines.
4. Run **Power-on** again with an engine running (later, after start): it must STOP at "Engines
   stopped" and touch nothing.

## B. Preflight and Before Start

1. **Preflight** flow: Captain items only (EFB, FMS uplink, fuel page, takeoff performance,
   altimeters, initial altitude, stabilizer trim). Nothing is written.
2. **Before Start** flow. Listen: departure briefing, seat belts ON, no device signs AUTO,
   **APU START** (the switch is held about 3 s, then "APU start released to run." may be spoken by
   the aircraft definition), "Waiting for the APU to run" (up to 2 minutes), APU generator ON,
   APU bleed ON, **external power OFF**, GPU and doors Captain items, beacon ON.
   - **LIVE-VERIFY 3:** the APU really starts from the FO (hold-to-start through the definition's
     timer). If the APU does not reach 95 % within 2 minutes the flow must STOP before external
     power goes off.
   - With the APU generator switched off on the panel, external power must be left on ("The APU
     generator is not on line…").

## C. Engine start and Before Taxi

1. **Engine Start**: "APU running with its bleed on", start mode AUTO, thrust levers Captain item,
   RIGHT run switch ON, wait (about 1 min 40 s), LEFT run switch ON, wait.
   - **LIVE-VERIFY 4 (most important):** the wait ends only when the engine is at idle (N2 at or
     above 55 %, the vendor's idle is 63 %) AND `L:A22X Engine 2 Starter` reads 0. If the starter
     variable is never written by the aircraft, the wait will still end on N2 alone — note whether
     the "running" call comes before or after ENG START DELAY / the start indication clears.
   - It must never press a run switch twice.
   - If `L:A22X Engine 2 Starter` STAYS 1 after a good start, the 180 s wait times out and the
     flow STOPS before the left engine. You then hear "Engine Start flow stopped…" followed by
     "Captain action required: the right engine start was not confirmed. If the start failed, set
     the right engine run switch OFF. The First Officer has left it as it is." Report that case:
     the starter read would then have to go.
2. **Before Taxi**: hydraulic pumps AUTO ("Already set" after Power-on), APU Captain item, left
   and right cowl and wing anti-ice AUTO (a knob you set ON must be left ON), flaps to the SimBrief
   takeoff setting (no plan: silent, then the Captain item "Flaps: set for takeoff"), flight
   controls Captain item, nose steering ON, taxi lights WIDE, then "Transponder and TCAS: set for
   taxi and departure" (a Captain item — the definition has no mode control).
   - **LIVE-VERIFY 5:** with a SimBrief plan saying flap 2, the lever goes to 2 and the
     Before Taxi Checklist's "FLAP: selected" speaks "flaps 2" when ticked. Only 2, 3 or 4 are
     accepted as a takeoff flap; a plan saying 1 (or none) gives the Captain item instead.

## D. Before Takeoff, After Takeoff, climb

1. **Before Takeoff** at the holding point: "Both engine run switches: ON", Captain items (FMS,
   trims, autobrake, thrust, cabin), strobes ON, landing lights ON (left, right, nose), runway and
   takeoff clearance.
2. After takeoff, gear and flaps up by you, run **After Takeoff**: cowl and wing anti-ice AUTO
   (a knob you set ON for icing is left ON),
   taxi lights OFF, EICAS Captain item, "Flaps: 0" and "Landing gear: UP" read-only checks (20 s
   each). Raise nothing yourself through the FO — it never moves the gear or flaps in flight.
3. Climbing through 10,300 ft: "Above ten thousand. Landing lights off." and all three landing
   lights go off.
4. Passing the transition altitude: you hear **"Transition altitude. Set standard altimeters."**
   — the A220 FO never presses STD (it cannot read whether STD is already set). This is expected.
5. Above FL350: run **High Altitude Climb** → wing anti-ice OFF.

## E. Descent, landing, after landing

1. **Descent and Approach**: wing anti-ice AUTO (left alone if you set ON), seat belts ON, Captain
   items including "Set the landing autobrake — Main Panel, Gear and Brakes, Autobrake" (the FO never
   sets it).
2. Below 9,700 ft: "Below ten thousand. Landing lights on."
3. Transition level: "Transition level. Set local altimeter pressure now."
4. **Before Landing** after gear down: altimeters, landing lights ON, flaps and cabin Captain
   items, "Landing gear: DOWN" read-only (20 s).
5. Clear of the runway, **After Landing**: on-ground check, flaps 0, strobes OFF, landing lights
   OFF, taxi lights WIDE, transponder Captain item, and "APU: start it if no external power will
   be available at the stand" — a Captain item (solo guide 19.1); the FO does not start it.
   - Started in the air (do this once, on purpose, above 1,000 ft): the flow must STOP at "On the
     ground" and leave the flaps alone.

## F. Shutdown and Power-off

1. **Shutdown** at the stand: on-ground check, parking brake ON, nose steering OFF, "APU generator
   or external power on line" (stops with the engines running after 2 minutes if neither),
   left then right run switch OFF, slides Captain item, seat belts OFF, wait for both engines to spin
   down, beacon OFF, taxi lights OFF.
   - **LIVE-VERIFY 6:** with the APU off and no GPU, the flow must stop BEFORE the run switches.
2. **Power-off**: on-ground and engines-stopped checks, ECL and equipment cooling Captain items,
   emergency lights OFF, hydraulic pumps OFF, APU OFF, "APU stopped and its door closed" (up to
   3 minutes), external power OFF, dome OFF, batteries OFF.
   - **LIVE-VERIFY 7:** `L:A22X APU Door` reaches about 0 after the APU stops (if it never does, the
     wait times out after 3 minutes and the batteries are left ON — said aloud).
3. Power-off Checklist: every sensed line ticked; compare with the live ECL Power-off list.

## G. Hand-ticks

- Tick "Left engine run switch: OFF" (Shutdown group) in flight: refused with "Engine left
  running…". Tick "Battery 1: OFF" with an engine running: refused.
- Tick "Battery 1: AUTO" right after opening the window (before the first poll): the write is
  refused (logged) and the line stays open until the battery is read. Ticking the same battery or
  external power line twice within 2 seconds: the second press is refused (logged), so a toggle is
  never undone by a stale read.
- Tick "Battery 1: OFF" (Power-off group) with the APU still running or its door open: refused
  ("Battery left on: … the APU has not read stopped with its door closed yet.").
- Tick the Before Start "APU: running" line while the APU is already spooling at RUN: START must
  NOT be pressed again; the line just waits for the APU to run.

## Sources disagree (listen for these)

- Hydraulic pumps at Power-on: the aircraft's ECL says AUTO, the solo guide and the vendor's apron
  preset say OFF until after start. The FO follows the ECL.
- Power-on "R ENG RUN — OFF": the shipped pack senses it on the LEFT run switch (vendor slip); the
  FO's line reads the right one, so the FO list may tick where the live ECL line does not (or the
  reverse).
- Descent wing anti-ice: ECL says AUTO; the FO accepts AUTO or ON.
