# First Officer rules: Skyward Citation Sovereign+ (C680) — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/first-officer-c680.md`. Background: [first-officer.md](../first-officer.md), "Skyward Citation Sovereign+", and [citation680.md](../citation680.md).

## FOC-1

Added 2026-12-07 (the C680 First Officer). `C680FoActionExecutor.Apply` writes every control through `SkywardC680Definition.HandleUIVariableSet`, the method the panels call. That method builds each write in `C680Commands` in the running simulator's form ([C680-1], [C680-21]): the B: inputs on MSFS 2024, their K:/L: code on MSFS 2020, the conditional toggles, the held tests. A First Officer that wrote a control its own way would be right on one simulator and wrong on the other. A key the definition does not have is refused with a log line; so is one it does not claim.

The step's narration is the one voice: the write runs under `ScreenReaderAnnouncer.OwnerMute` and the row is marked through `SkywardC680Definition.UiEchoMark` (MainForm's `SuppressUiEcho`, set when the C680 becomes the current aircraft). `SpeakingKeys` is the exception: the gear handle's refusal (the voice recorder test's "done" was one until 2026-12-16, when its test row began saying passed or failed, [FOC-9]). A line the definition speaks later from its own timers (a settled reading, a press confirmation) is not covered by the mute; that double speech is known and left for later (owner's rule: operability before polish).

A test key (`C680FoTests.Keys`, since 2026-12-16) is no control and never reaches the definition: the executor runs the test, and the test's own writes (the standby power switch, the CVR test button, the APU knob, the autopilot and its yoke disconnect, the flight directors) go through `Apply` like every other.

An avionics setting (the radar, the traffic mode, `C680AvionicsSettings`) leaves through the MFD view, which answers after `HandleUIVariableSet` has returned. Until 2026-12-18 the definition sent it fire-and-forget and claimed the write, so a view that was not connected logged a line while the step was spoken and ticked as done. The definition now keeps the send (`AvionicsSendResultAsync`) and the executor awaits it: done once the view says sent, or once a send queued behind the view's listener went out within 3 s (`SendAndConfirmAsync`); otherwise the step fails and is spoken as a skip. Never a quiet success.

The engine start's abort (FOC-6) writes under the same gate and 200 ms pacing as every dispatch: a flow's stop awaits the gate; the window's close, on the UI thread with the executor detached right after, takes it if it comes within a second and paces by sleeping.

Pinned by `C680FoStructureTests.Every_control_a_step_writes_is_a_definition_variable`, `C680AvionicsSettingsTests` (the send's answers) and `C680FoStartAbortTests`. Not unit-tested: that each write lands in the sim (CORE-5).

## FOC-2 (retired: the owner replaced the vendor short-card read-backs with BA's own state read-backs, 2026-12-16; see FOC-8)

Added 2026-12-07. The package ships its checklists as data: `html_ui/Pages/VCockpit/Instruments/C680/EFB/checklists.json`, with the lists `normal_short`, `normal`, `abnormal` and `emergency`. `C680ChecklistFile.LoadShortNormal` finds the file under the same package roots the DA40's checklist reader uses and reads `normal_short` when the window opens, so a vendor update reaches the First Officer with the aircraft.

`C680FoReadback.Build` makes one `*_CL` group per checklist, its id and name from the checklist's own title, so a checklist the vendor adds appears without a code change. A line's id is its checklist and its own words (`LineId`, with an occurrence number where a checklist lists a subject twice: Parking's two parking brake lines). A flow step names the lines it delivers that way; a vendor rename only loses that link, and the line reads as a Captain line, never as a wrong tick. Dividers, notes and tables are Informational lines. No read-back line carries an action (FO-3).

The owner chose the lists on 2026-12-07: the short card is the read-back, the full normal list is what the flows spell out. The abnormal and emergency lists, the exterior inspections, go-around, quick turn, APU in-flight start, turbulent air and delay before flight are NOT in the First Officer; no merged First Officer has such lists, and they stay readable on the tablet (Shift+T).

Retired 2026-12-16: the vendor's short card listed the same actions as the flows, so reading it back checked nothing. `C680FoReadback` and its tests are gone; `C680ChecklistFile` stays, reading the full normal list for the limits the tests check (`C680VendorLimits`). The vendor's lists stay on the tablet (Shift+T).

## FOC-3

Added 2026-12-07. `C680FoPhase` is the DA40 profile's builder: one object per phase, turned into both the flow and the action group, so an action line cannot exist without the step that delivers it (FO-7). The 15 phases are the short card's 15 checklists, under its titles and in its order (the `C680FoProcedures` ids). Until 2026-12-16 a phase found its vendor read-back by that id; since FOC-8 the read-backs name the flows they follow.

The owner asked (2026-12-07) that a flow contain the steps the pilot is expected to take, called out in their place. So a Captain item is a `Captain` step and line inside the sequence, with a `done` condition where the aircraft can say it is already so (the throttles at idle, the flaps at a takeoff setting).

A flow runs in any normal condition at the pilot's discretion: a step already done is "Already set", and a source the pilot chose (external power or the APU) is left as it is. A flow refuses only a real ordering fault, with a read-only check that stops it before it writes (FO-25): APU Start and Engine Start need the batteries on; After Takeoff needs the aircraft airborne; After Landing, Parking and Shutdown need it on the ground; Shutdown also waits for both engines to read stopped. The RUN/STOP and battery ticks are left alone outside that state.

Pinned by `C680FoStructureTests`.

## FOC-4

Added 2026-12-07, reworked 2026-12-09 with the owner. The First Officer is there to lower the pilot's workload in the busy phases (line-up, takeoff, approach, landing, taxi), not to copy a two-crew workflow. The pilot runs a flow and keeps working while it runs, so anything the First Officer can do realistically and without slowing the pilot is its own. What it leaves to the Captain, and why:

- The throttles and the reverser levers; the takeoff and landing flap settings (speed-limited, and no SimBrief flap setting is read for this aircraft; in the air "Auto-manage flaps" can take them, [FOC-11], since 2026-12-26); the parking brake handle, set and released (the aircraft rolls).
- The touchscreen entries the pilot programs: the FMS, V speeds, landing elevation, minimums (FO-2), and the transponder mode in Taxi ("as required").
- External power: the EXT PWR button is a toggle that needs the cart placed. On a GPU start the Captain disconnects it in Engine Start, before the starts (`BS_EXT_PWR`); on MSFS 2020 the GPU breaks the electrical system, and the Preparation line says so.
- The fuel boost pumps: the list says NORM and the panel names only Off and On; which is NORM is not measured.
- Everything the list leaves "as required" or "as desired": anti-ice, autothrottle, and the APU after start. The owner decided the last on 2026-12-07: airliner procedures switch the APU off after start, the Sovereign+'s list does not, and the Captain decides. The Climb flow switches it off ("APU Knob, prior to climb above FL300: OFF"), the one firm line.
- What only the pilot's hands and eyes test: the brakes and nosewheel steering as the aircraft starts rolling, the flight instruments (no flag is read).

The First Officer's since 2026-12-09: the speedbrake handle to 0 in Before Landing and After Landing (always the same value); the aileron and rudder trims to zero and the stabilizer into the takeoff band after landing (`StabTakeoffDegrees`, the band's middle); the APU bleed on in APU Start; and read-only checks that speak up when they do not hold (the bus tie open after start, the takeoff configuration, antiskid, rudder bias and reversers at taxi, the speedbrakes and stabilizer at line-up). Captain items sit together at the top or bottom of a flow; a guard still comes first (FO-25) and a gear line's read-only wait still last (FO-13).

The touchscreen items, the First Officer's since 2026-12-09: NAV lights on and off, the transponder TA/RA at Line Up and 0000 and standby in Parking, the radar to weather at Line Up, standby after landing and off at shutdown. The owner programs the MFD touchscreen while a flow runs, so the First Officer NEVER presses a touchscreen page: it writes what the page would. NAV lights are the stock `K:NAV_LIGHTS_SET`, which the MFD plugin intercepts and applies; the transponder mode is the SimVar `TRANSPONDER STATE:1`, written (the `XPNDR_STATE_SET` event did nothing); the squawk is `K:XPNDR_SET`. The traffic mode and the radar live only as Working Title user settings shared between the displays, and are set on the avionics' own setting objects in the MFD view BA already holds ([C680-4], `C680AvionicsSettings`) and read back. Until 2026-12-29 they were sent as a message on the avionics event bus, which MSFS 2024 ignores: "Radar: WX" was said with the radar in standby. The message is still the fallback for a view without those objects. Touchscreen TA/RA is its "Auto" mode: the transponder at Altitude and the traffic mode Auto, in that order, since any other transponder mode resets the traffic mode to Standby. Each was measured live on MSFS 2020 on 2026-12-09, the touchscreen showing the value sent; MSFS 2024 is not measured (there the plugin does not re-send the NAV event). The write rows are `SkywardC680Definition.FirstOfficerWriteKeys`, on no panel. The steps always send; since 2026-12-16 the traffic mode is read back for the Line Up read-back from the MFD's avionics bus (`SkywardC680Definition.AvionicsBusValue`, `trafficOperatingMode`, measured readable that day), the radar mode still is not.

The one touchscreen press (owner, 2026-12-16): the System Tests (Stall Warn, Engine Fire, Smoke Detect, Annunciator, Traffic, Overspeed, HF1, HF2) start only from the MFD touchscreen's System Tests page, so the First Officer runs them there, as a press does, through the touchscreen agent (`C680SystemTests`), and reads each result off the page. It uses the OTHER seat's MFD touchscreen (the First Officer's own side), so the pilot's page never moves, and the touchscreen window's own socket when one holds that touchscreen ([C680-4]). The tests are the buttons the page shows. Each takes ONE press and ends by itself (owner, from the sim, 2026-12-16; the first version pressed Engine Fire and Smoke Detect again after 30 seconds, which was wrong): a test is never pressed a second time. It has ended when its button, the page's Status (Testing, Validating) and the vendor's test L:vars (`L:SW_SOV_TEST_STICK_SHAKER`, `_ENGINE_FIRE`, `_SMOKE_DETECT`, `_ANNUNCIATOR`, `_OVERSPEED`, 1 while testing) all stop saying it runs; then PASS or FAIL is read off the page. One still running after 60 seconds is said as "did not finish" and the next test goes on. The page is left on Home.

## FOC-5

Added 2026-12-07. With the yaw damper on, the vendor's servo holds the rudder and the rudder does not steer the nosewheel ([C680-50]). The owner flies with rudder only, no tiller, and asked for a First Officer setting, since the yaw damper is not a checklist item on the short card: `UserSettings.FOManageYawDamperEnabled` ("Manage yaw damper (Citation Sovereign+)", default on).

On: the flows switch it off where the owner's flow notes have it (Taxi, Line Up, Before Takeoff, After Landing; After Start's was dropped on 2026-12-09, as its autopilot test turns the yaw damper back on), and `C680FoAutoManager` switches it off for a landing, as the aircraft's Before Landing list orders it (autopilot off before its minimum use height, then the yaw damper before landing): on an approach (below 1,500 ft above the ground, descending, gear handle down) as soon as the autopilot reads off, once per approach; and at touchdown if it is still on. Off: nothing touches it and the flow steps say "Yaw damper left to you."

It is never switched off in the air while the autopilot reads engaged, or is unread: engaging the autopilot forces the yaw damper on, and whether switching the yaw damper off takes the autopilot with it is NOT measured on this aircraft (to measure). Touchdown ignores the autopilot: on the runway the rudder matters more.

The minimum use height itself is not in the package's checklists and was not found; the design does not need it, because the First Officer follows the pilot's own disconnect.

Pinned by `C680YawDamperLandingTests` and `C680FoStructureTests.The_apu_after_start_is_the_captains_and_the_yaw_damper_steps_follow_the_setting`. Not checked in the sim.

## FOC-6

Added 2026-12-07; since 2026-12-09 no step hides a sequence (owner: "don't obfuscate it"). An engine start is four rows of the Engine Start flow (the card's Before Engine Start), the aircraft's Starting Engines list: the starter button; the wait for 9 percent N2 (`C680FoProcedures.RunAtN2`, 40 seconds, run only when the starter was pressed this run); RUN/STOP to Run; the wait until the engine burns with the starter dropped out ("ENGINE STARTER Button: Light Extinguished", 105 seconds: 90 to stabilized idle plus 15 to light-up). Each stops the flow on failure. The executor keeps a starter a flow step pressed (`C680FoActionExecutor.Starters`) with that run's Stop; when that same run is stopped (a Stop, a start row that failed, or the window closed mid-run), `AbortStart` presses STARTER DISENG and sets RUN/STOP to Stop, unless that engine reads running, and says the start was abandoned (`ShouldAbortStart`). A run that finished, a later flow's stop, the window closed after the start, and a checklist tick's press never do: until 2026-12-10 the press was remembered for the whole flight, so a flow stopped after Parking, or after an engine lost in flight, set that engine's RUN/STOP to Stop. The timings are the list's figures, not measurements; the start has not been run in the sim yet.

The APU start is rows too: the knob to On, which is the APU fire test's row (it watches the fire light flash, about 7.5 seconds, FOC-9; a 3-second wait until 2026-12-16), Start (which springs back to On), and the wait for 95 percent RPM (90 seconds, stopping the flow). The standby power test is its test row (Test, the green light read, FOC-9; the definition holds it three seconds and lets it spring to Off), the wait for Off, then On.

Pinned by `C680FoStructureTests.An_engine_start_is_its_own_rows_each_stopping_the_flow_and_its_waits_follow_the_starter`.

## FOC-7 (retired: the owner made the parking brake a Captain item, 2026-12-14; a pushback start has it released)

- **The aux hydraulic pump for a cold parking brake is the First Officer's, and bounded.** Cold and dark the brakes have no hydraulic pressure: the handle set gives the caution PARK BRAKE LOW PRESS and `C680_PARK_BRAKE_STATE` stays Released, so Engine Start's "Parking brake holding" guard (StopOnFailure) stopped the flow (live flight 2026-12-10, 16:00). The measured fix: AUX HYD PUMP on, 2700 psi, the brake Held. Engine Start now has three flow-only rows just before that guard (`C680FoProcedures.AuxPumpForParkBrake`): the pump on, made only when the brake reads definitively released and the pump does not read on (`AuxPumpNeeded`; otherwise a SILENT skip through FO-20's null target, so a brake already holding adds nothing and a pump the pilot runs stays the pilot's); a wait for Held of at most `AuxPumpBrakeWaitSeconds` (60 s since 2026-12-13, was 45; Skip policy), which 10 s in (`ParkBrakePromptSeconds`) asks the Captain to hold the toe brakes and set the brake again (`FlowStep.CaptainPromptText`: the aircraft holds on pressure only when the handle was last set with the toe brakes pressed, measured 2026-12-13) and waits on; and the pump off. The wait and the off run only when the on was sent this run (`RunOnlyIfSent`). The guard then judges the brake as before.
- **Never longer than about a minute** (owner, 2026-12-10: the pump warns after two minutes of running). So the rows have no action lines (`C680FoPhase.SetWhen`): a tick could switch the pump on with nothing to switch it off. The executor remembers a pump a flow switched on with that run's Stop (`C680FoActionExecutor.AuxPumpKey`) until a write switches it off; a run stopped in between (its Stop, a failed step, the window closed) has `ReleaseAuxPump` switch it off and say "Aux hydraulic pump off."
- The parking brake handle stays the Captain's (FOC-4, "BS_PARK"); the handle may be set before or after the pump (both held live).
- To measure in the sim: whether the brake stays Held once the pump is off before the engines run.

Pinned by `C680FoStructureTests.A_cold_parking_brake_gets_the_aux_pump_on_a_bounded_wait_and_the_pump_off_before_the_holding_guard` and `The_aux_pump_goes_on_only_for_a_brake_read_released`.

## FOC-8

Added 2026-12-16 (the owner's phase 2 of the read-back proposal, `C680-FINDINGS/fo-checklists-2026-12-16.md`). `C680FoReadbacks` holds eleven short challenge and response lists (about 45 lines, the other aircraft's size): Before Start, Before Taxi, Before Takeoff, Line Up, After Takeoff, Descent, Approach, Landing, After Landing, Parking and Shutdown, each read after the flows it names (`C680Readback.AfterFlows`) and placed after the last one's action group. A line confirms a state that matters for the next phase; housekeeping is left out. No Climb list (its items run by themselves or in the Climb flow).

- A line BA reads is AutoDetectable and RevertToState: it ticks when the aircraft is so and un-ticks when it is not, live, whoever set it. A line BA cannot read (fuel checked, pressurization checked, landing elevation set, anti-ice as required) is a CaptainReminder the pilot ticks, never auto-ticked. Where the answer is a value the line speaks it when ticked (`LiveValue`, `C680FoWords`, invariant culture).
- No flow ticks or latches a read-back. A finished flow on every other aircraft latches its own `_CL` group, ticking every line its steps did not skip, pilot lines included (FO-7); here that would answer "Cabin door: closed" and the pilot's lines for them, so the flows set `LatchesReadbacks` off (`FlowDefinition.CompletionGroupIds` then leaves every `_CL` id out) and no step links a read-back line. A flow still names its read-back in `RelatedChecklistGroupIds`, which Run Related Flow uses.
- Reads built for it from existing data: the cabin door from the CAS (no CABIN DOOR OPEN caution), pitot heat from the CAS (no P/S COLD advisory), the altimeters agreeing within 1 hPa (pilot, copilot, standby rows), and the traffic mode at TA/RA from the MFD's avionics bus. An unread CAS or bus is NaN: no tick, never a false one.

Pinned by `C680FoReadbacksTests` and `C680FoStructureTests.No_step_links_a_readback_line`.

## FOC-9

Added 2026-12-16 (the owner: the tests the First Officer can run and read are its own). `C680FoTests`: each test is one flow row and one action line (its tick runs it); its key goes to the executor, never to the definition (FOC-1). It says "passed" or "failed: <what>", from what the aircraft shows; a failure speaks and the flow goes on. Only a test with nothing to read (the CAS not read, a reading that never came) returns false, which the flow says as a skip.

| Row | Flow | Writes | Reads (measured 2026-12-16, MSFS 2020) |
|---|---|---|---|
| Circuit breakers check | Preparation | none | every breaker of `C680BreakerTable` (since 2026-12-26; MSFS 2024): all in, or the pulled ones by name. Pushing one in stays the Captain's. Left alone on MSFS 2020, whose model has no breakers |
| Standby power test | Preparation | STBY PWR to Test | the green LED, lit 0.5 to 3.5 s into the hold; amber says failed |
| Voice recorder test | Preparation | CVR TEST held 5.5 s | the test light, lit from about 4 s |
| Hydraulic quantity check | Preparation | none | the reservoir in cubic inches against the vendor's range, read from its normal checklist (`C680VendorLimits`) |
| Oxygen pressure check | Preparation | none | the bottles in psi, said with the vendor table's full pressure for the outside temperature; no pass or fail, since the table is a servicing table and the aircraft as loaded reads about half of it |
| APU: on, fire test | APU Start | APU knob to On | the APU FIRE light on (about 2.7 s) then out (by 5.7 s) |
| Touchscreen system tests | APU Start | the System Tests page's buttons (FOC-4) | each test's result on the page |
| Autopilot test | After Start | AP on, the yoke disconnect, the flight directors and the pitch trim put back as found (the trim since 2026-12-26: the engaged autopilot trims, 2.2 to about 2.0 degrees at ESGG, under the takeoff band, and NO TAKEOFF came on the roll) | engaged, then off, and the CAS AP FAIL advisory: the autopilot engages even with AP FAIL posted, so AP FAIL decides |
| Pitot heat check | Before Takeoff | none | the CAS P/S COLD advisory gone (it clears about 0.25 s after both buttons go on) |

The watches ask the simulator for fresh reads every 250 ms, so a lamp lit for a second is not missed between the window's 1 Hz polls. Not measured: the System Tests' run times (30 s is assumed to cover every timed test), MSFS 2024.

A test's action line is a plain action (`C680FoPhase.Run` makes any test key's line Actionable), judged by what the test says, never by a switch position: the standby power test's line detected on STBY PWR at On until 2026-12-18, and since the test leaves the switch at Off (Test springs back), every hand-tick was un-ticked and heard "Unable to complete" (FO-9). The flow row keeps its field, so a flow still says "Already set" for it. A test puts back what it changed when its flow is stopped inside it: a Stop in the autopilot test presses the yoke disconnect (unless it was pressed or the autopilot read off) and restores the flight directors. The System Tests never press a test whose button already says it runs (a second press stops it): it is watched to its end. A result counts only when this run made it, the test seen running or its button changed since the press (`C680SystemTests.ResultOfThisRun`); a button still showing its old state after the start time is said "did not run".

Pinned by `C680FoTestsTests` and `C680FoPhaseTests`.

## FOC-10

The owner asked on 2026-12-07 that the First Officer press the flight director's lateral mode before takeoff, the Captain free to change it, and agreed the line on 2026-12-17: NAV with a flight plan loaded, as the Fenix First Officer sets its heading to managed; with none, the Captain's line stays. It is the one "as required" choice [FOC-4] hands to the First Officer.

Measured parked at TJSJ on 2026-12-17 (MSFS 2020, a plan just imported, engines off, flight directors on): with the PFD nav source on LOC1, left from the approach flown before, a NAV press read "Lateral: ROL, LOC armed"; with the nav source stepped to FMS it read "Lateral: FMS". So the press follows the nav source, and Line Up presses NAV only when that is the FMS.

`FmsNavReadyField` is the gate: the crew seat's PFD nav source (`SkywardC680Definition.NavSourceKey`, the switch mirror's copy: 2 or 3 is GPS/FMS) and the avionics' own distance to the active leg's end above 0 (`FmsLegDistanceKey`, `L:WT_LNavData_Waypoint_Distance`, published on the ground too). Either unread reads as not ready. Not ready, nothing is sent and the Captain's line is spoken as before, "Flight director: HDG, NAV or LNAV." The First Officer never changes the nav source: that is a touchscreen choice ([FOC-4]).

Not measured: MSFS 2024; the FMS with no plan at all (the gate keeps the press away from it).

## FOC-11

Added 2026-12-26 at the owner's request: the flaps had been the Captain's by the owner's own earlier choice ([FOC-4]), and "Auto-manage flaps" (off by default) now covers the Sovereign+ too. The owner's condition: the aircraft's numbers, never made-up ones.

Where they come from, read live over the MFD socket every 5 s while the setting is on (`SkywardC680Definition.FlapNumbersNow`, the agent's `speeds()`), 30 s old at most:

- each setting's speed: the touchscreen's Flap Speeds page (MFD Home, PERF), the G3000's FMS speed settings `fmsSpeedConfigurationLimit_<n>`; read on MSFS 2024 as Flaps 1 190, Flaps 2 160, Flaps Full 120 (the panel's defaults; the pilot can change them there);
- each setting's limit: the avionics' Configuration V-speeds f1 250, f2 200, ff 175;
- V2: only as the pilot or the accepted Takeoff Data set it, never the panel's default. The avionics can have dropped it by the climb (ESGG, 2026-12-26: 112 before the taxi, "not set" after the flight, and "Flaps up" never came), so the last one read on the ground is kept until touchdown.

A number that is not read holds the flaps. The approach: a setting comes out when the airspeed is down to its speed (within 3 knots, since a held speed hunts) and 5 knots under its limit; full only with the gear down and locked, as full flaps with the gear up sound the gear warning. Those speeds are also the FMS's own ceiling with each setting out, so with the speed source on FMS the aircraft holds 190 with flaps 1 and never reaches 160: below 1,500 ft above the ground on an established descent (300 fpm for 5 s) the next setting waits only for its limit and the gear, as the A350's does. After a takeoff the manager watched, the flaps go straight up at V2 plus 10 above 400 ft, the aircraft's own line; with V2 not set, and after a go-around, they stay the Captain's. The approach context (a descent of 300 ft from the leg's highest altitude, below 5,000 ft above the ground), the 4 s between movements and the one-way commands (a setting the pilot moved is not fought) are the FlyByWire jets'.

Known limit: that approach context takes a sink in the climb-out for an approach. On the first flight (ESGG to ESGT, 2026-12-26) one at 1,400 ft put flaps 1, 2 and full out; the FMS speed target was 80 knots, because no climb, cruise or descent speed schedule was chosen, the MSFS 2024 default. A check that the destination is near was written and taken out the same day.

Pinned by `C680FlapScheduleTests` and `C680SpeedsTests`. Flown on MSFS 2024 at KSAF, 2026-12-27, a takeoff and an ILS with the speed source Manual: up at about 400 ft, flaps 1 at 190, 2 at 160, full below 1,500 ft at 160 with the gear down. Not flown: a V2 the avionics dropped after takeoff, full at 120 above 1,500 ft, and MSFS 2020.
