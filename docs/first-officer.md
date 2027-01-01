# First Officer Automation

Screen-reader First Officer (flows + checklists) for the PMDG 777, PMDG 737 NG3, Fenix A320, FlyByWire A380, FlyByWire A32NX, iFly 737 MAX8, HeadwindSim A330-900neo, TFDi MD-11, BlueBird 757-200 and iniBuilds A350. This is the detailed reference (the 757's profile is described in [docs/b757.md](b757.md#first-officer), and the 757's own rules load with its code). Its rules load with the code from `.claude/rules/first-officer.md` (shared: flows, checklists, the window), `first-officer-automation.md` (auto-flaps, the auto-autopilot, the 10,000 ft lights, the transition altimeters; split out 2026-10-18), `first-officer-boeing.md` (PMDG 777/737, iFly 737 MAX8, centre fuel pumps) and `first-officer-airbus.md` (Fenix, FBW A32NX/A380, Headwind A330, iniBuilds A350); their full texts are in `docs/invariants/` under the same names. The per-aircraft in-sim test plans (`docs/*-first-officer-test-plan.md`) were removed before merge, once the owner had passed every check in them (2026-10-20); a test plan or one of its Parts named in an older comment, design note or commit message is in those files, last present at commit `411f157cf`.

## Overview

**Feature (branch `feature/777-first-officer`):** a screen-reader First Officer that runs procedural **flows** (sequenced switch actions) and tracks **checklists** for the PMDG 777 and PMDG 737 NG3. One shared, aircraft-agnostic window `Forms/FirstOfficer/FirstOfficerForm.cs` (`FirstOfficerForm<TExec,TState>`) with two tabs — **Checklists** (a `NativeAccessibleTreeView`) and **Flows** (ListBoxes). Opened with **Shift+C** in output mode or the one **File → First Officer** item, which shows only on an aircraft that has a First Officer and is read with that aircraft's name; `FirstOfficerWindows` decides both (FO-24, 2026-10-17; until then each aircraft had its own File menu item). See "Opening the window: Shift+C" below. The First Officer automation settings live in the unified Settings dialog (File → Settings… → **First Officer** tab, `Forms/Settings/FirstOfficerPanel.cs`, 2026-07 — the standalone "First Officer Settings" menu item and `FirstOfficerSettingsForm` are retired) and the tab is visible for every aircraft.
**Fenix A320 First Officer (branch `feature/fenix-first-officer`):** a third profile, `FirstOfficer/Fenix/`, rides a new aircraft-agnostic **`FirstOfficer/Generic/`** L:var layer built for this and future FBW reuse — `LVarActionExecutor` (a per-key dispatch table of `LVarDispatchKind`s: held write, momentary pulse, K-event, H-event, all serialized through one gate) and `LVarStateEvaluator` (cache-read that returns NaN until a field is seen, plus `OnRequestPollFields` polled onto the cache by the FO window's 1 s timer, since most Fenix `S_`/`A_` controls are OnRequest-only). Fenix-specific gotchas baked into `FenixActionExecutor`/`FenixFlowDefinitions`/`FenixChecklistDefinitions`: momentary buttons are `SetLVar 0 → 200 ms → SetLVar 1 → 200 ms hold → SetLVar 0` pulses (the panel's proven `ExecuteButtonTransition` convention; the release matters, a level-triggered test such as TO CONFIG must not stay held); fire tests are HELD switches (1 → 3 s → 0), not pulses, with the fire bell as the blind-pilot verification cue; FCU managed pushes go through the atomic single-string calculator RPN `{seq} 0 * (L:S_FCU_SPEED) 1 - (>L:S_FCU_SPEED)` — never a second app-side counter, because the panel's own push/pull handler (`FenixA320Definition.HandleUIVariableSet`) writes the same L:var independently and two absolute counters would desync (the panel's altitude push joined the same atomic write on 2026-10-06, so for speed, heading and altitude alike the panel, the hotkeys and the First Officer share one mechanism); ground spoilers ARM is `A_FC_SPEEDBRAKE == 0`; landing lights OFF is value **1** (0 is Retract, 2 is On); there is deliberately **no auto-flaps** (the Fenix publishes no flap speed schedule to follow, VAPP being only on the MCDU's PERF APPR page, which the crew fills in (the Descent checklist's `DC_MCDU` reminder), so `FenixFOAutoManager.AutoFlapsEnabled` is stored from settings but never acted on; that is the speed-based flap schedule, and the takeoff flap setting itself is still set from SimBrief in the After Start flow, with a Captain reminder when no plan is loaded); the MCDU's PERF TAKE OFF page is a different thing: its V1, VR, V2 and flex temperature are L:vars (`N_MISC_PERF_TO_V1/VR/V2/FLEX`) that the app reads for the take-off calls and the Before Start checklist's takeoff-speeds line (below); and EFIS baro STD is a push/pull COUNTER, not a per-side state: the First Officer's `SetBaroStdBoth` steps `S_FCU_EFIS1_BARO_STD` and `S_FCU_EFIS2_BARO_STD` by +1 (STD, a pull) or -1 (QNH, a push) from the sim's own value (`FenixA320Definition.CounterStepCode`, sent with `ExecuteCalculatorCodeUnique`, the panel's mechanism, [FNX-5]), and the state is read from the EFIS QNH light `I_FCU_EFIS1_QNH` (0 STD, 1 QNH, `FenixStateEvaluator.BaroText`), never from the counter, which holds any number after cockpit pulls and pushes (it read 3 in STD, 2026-10-21). The Cockpit Preparation and Approach checklists' "Baro reference: SET" lines read STD or QNH from that light, so they stay right after the knob has been pulled and pushed several times.

**Fenix A320 First Officer on Fenix v3 (2026-10-22; [FOA-13], [FOA-14], [FNX-4], [FNX-10]).** Six values come from the Fenix's own data service instead of L:vars (`FenixFoLiveReadings`, attached through `FenixStateEvaluator.AttachFenix` and `SimConnectManager.CurrentAircraft`): both engines' N2 and running flag, the cabin-ready flag and the total fuel in kilograms. The subscription streams four of them and the evaluator POLLS the two N2s once a second, because the subscription sends an engine's N2 once, when it opens, and never again ([FNX-10]: until 2026-10-22 the First Officer had never had the Fenix's N2, every trace line read "Fenix N2 unread, source stock"). A value the service has not sent reads NaN, never 0 or false ([FNX-1]); an N2 older than 5 s (`N2StaleAfterMs`, a failing poll) reads NaN too, a Fenix null (an engine that is off) replaces the number at once, and the flags and fuel are not aged.
- *Engines.* "Running" is the Fenix's own `running` flag (`FO_ENGn_RUNNING`, as the A32NX's `RunningFrom`), N2 of 55 % or more only while the flag is unknown (`FenixStateEvaluator.EngineRunningN2`, above the starter cut-out of about 50 % and below both idles measured on the Fenix, 59.3 % on the CFM A320 and 62.3 % on the IAE A321); "stopped" (`FO_ENGINES_OFF`) stays on N2 below 20 %, the Fenix's own while fresh and the stock `TURB ENG N2` only for an engine whose Fenix value is unknown or more than 5 s old, and unknown is never "engines off". The stock N2 is a generic engine model that does not follow the Fenix (an IAE A321 at idle: stock 72.4 % on both engines against the Fenix's 62.3 %) and it falls to 0 one second after a master goes off. Measured on the IAE A321 with two ACTs and a 30 s crank (2026-10-22, the owner flying the flows, a recorder polling twice a second beside a raw subscription): master ON to the Fenix `running` flag about 66 s per engine (fuel after a 27 to 29 s dry crank at N2 26 %; the flag at N2 62.1 and 62.4 %, 6.3 and 6.8 s after N2 passed 55 %), so the Engine Start flow's 180 s wait per engine (`EngineStartTimeoutSeconds`, sized for the 50 s `iae_crank_type` option) holds and the next engine starts when the Fenix itself says the start is complete, on CFM and IAE alike; on a shutdown the `running` flag dropped at once, stock N2 went from 72.9 % to 0 within a second while the Fenix's took about 20 s to fall below 20 %, so before this change "Engines stopped" passed 5 and 7 s early and the fuel pumps went off with the engines still turning. Shutdown's "Engines stopped" now waits for the spool-down inside its 120 s wait. APU: the START `_L` light lit through the start, then `_U` lit and `_L` went out at AVAIL, so `_U` is AVAIL on v3 as on v2 ([FO-11] holds).
- *Variants* ([FOA-14]). A step only some variants have gates on `FenixStateEvaluator.Variant`, never on the config L:vars. The A321 has no PACK FLOW selector (its overhead has an ECON FLOW button), so Preflight's `PF_PACKFLOW` returns no target there and is a silent skip ([FO-20]); an unknown variant behaves as the A320. The checklist line keeps reading the system value, and a hand-tick on an A321 would write a knob it does not have (harmless: the name reads 1 and nothing moves). ECON FLOW is left to the Captain with no new reminder; the ACT PUMP stays in its normal AUTO.
- *Cabin ready* ([FOA-13]). In v3 a cockpit cabin call no longer makes the cabin ready; the virtual purser reports it. The Line-up and Landing "Cabin: READY" lines get the live value `FO_CABIN_READY` through `CabinReadyText`, "reported ready" or "not reported", and stay pilot-confirmed Reminders; the First Officer never speaks cabin ready (`FenixCabinReadyMonitor` does). So a line can read Complete before the purser has reported: the Line-up call step links the line (FO-6) and a finished Line-up or Landing flow ticks and latches every line of its group (FO-7). The owner chose to keep that (2026-10-22): the tick means the call went out and the live value says whether the cabin reported. A read-only `FO_CABIN_READY` check delivering the line instead is not built (it would need the Fenix to clear the flag after departure, and edits to three shared A320-family parity tests).
- *Smaller reads.* The Cockpit Preparation Checklist's fuel line uses the Fenix's `aircraft.fuel.total.amount.kg` (which counts the extra center tanks, inferred from its `total.capacity` of 23,342 kg on the IAE A321 being the wing and center tanks plus 2 x 2,349 kg; whether the stock weight counts them is unmeasured) with the stock weight as the fallback. Before Start's "Takeoff speeds and thrust: SET" reads V1, VR, V2 and flex from the PERF TAKE OFF page (`AirbusReadbackFormat.TakeoffSpeeds`) and says "not set" until they are entered; it was silent unless the discontinued FenixQuartz tool ran. `FenixFoNameSweepTests` keeps the First Officer off every name v3 renamed or removed (checked 2026-10-21: all 110 cockpit names the First Officer used then exist in v3, 109 answering on the data service and `S_COCKPIT_DOOR` in the package model). Other timings are unchanged (APU master then START after 3 s, the 180 s AVAIL wait, Securing's 120 s APU-flap wait, Shutdown's 120 s power and spool-down waits).
- *Not checked in the sim:* the new start and shutdown timing heard in a flow, the Engines window moving without F5, the purser's report with the doors closed and whether it clears after departure, and the A321 pack-flow skip.
**iniBuilds A350 First Officer (2026-10-30; [FOA-15]):** a ninth profile, `FirstOfficer/A350/`, the A380's twelve phases and flap schedule on the A350's own rows. It writes only panel rows, through `IniBuildsA350Definition.ApplyForFirstOfficer` (the panels' `HandleUIVariableSet`, under a suppressed announcer), so a flow moves a switch exactly as the pilot's panel does, and a key that is no row is refused, never written as an L:var. Row values are the rows' own state values. `A350ActionExecutor` has few names of its own: `EXTERNAL_POWER` (the EXT 1 and 2 buttons), `BARO_STD` and `BARO_QNH` (both knobs' PUSH and PULL, each pressed again no change, live 2026-10-30), and the held `FIRE_TEST` (3 s: its warnings come after 2.5 s) and `TO_CONFIG_TEST` (2 s). A button that flips what it switches (EXT, A/BRK, APU START, WX) is pressed only on a definite mismatch, and an unread state refuses and presses nothing. No step chooses the baro unit (the owner, 2026-12-21: Cockpit Preparation's "Baro reference: hectopascals" was wrong wherever inches are used): hectopascals or inches is the Captain's, with "Altimeters and standby instrument: set QNH", as the Fenix's one line. "Start ACARS" is a Captain reminder before the pushback clearance in the Before Start flow and action list and the last line of the Before Start Checklist, as on every other aircraft (the owner, 2026-12-21): the one read-back line that is not the aircraft's own ([FOA-15]). On 2.0.0 the ADR, IR and display power keys show their state only on lamps or a display unit: each is pressed once, only when its panel label reads the other way, and its state awaited ([FOA-16]); an ND mode or range knob steps to its position and succeeds only when a later read shows it there. `A350StateEvaluator` reads the rows by key; what no row streams is an input (`A350StateEvaluator.Inputs`), streamed by the definition under the key `KeyForInput` names and read through `FO_*` fields: `ENGINE_n_AVAIL` for a running engine (the Engine Start flow starts engine 2 only once engine 1 reads it, Stop at 180 s), both N2 below 10 % for stopped, `INI_APU_AVAILABLE`, `INI_APU_FLAP_PERCENT` for Securing's flap wait ([FOA-10]), the stock gear positions for the read-only gear checks ([FO-13]; the legs at 98 %, 2 %). The speeds for the flap schedule are `FMGEC_GD_SPD`, `FCPC_S_SPEED`, `FCPC_F_SPEED` and `INI_VFE_SPEED`; the CONF 3 cap reads `INI_LANDING_CONFIG` (2 FULL, 1 CONF 3). A go-around is the levers moved forward to MCT or TOGA on the approach (`FO_GA_THRUST` after a movement within the last 10 s, seen once is enough, the levers may be back at CL before the height is regained; levers already at MCT when the approach arms, as on one engine, are no go-around: review 2026-11-04) with the A380's climb and 200 ft: ALT taking back a 200 ft sag at 1000 fpm read as one and took the flaps up at 9 NM (live 2026-10-30). For 10 s after each movement of the levers into go-around thrust (past CLB, or MCT to TOGA) no flap extends (`GoAroundLeverHoldSeconds`): a go-around still sinks for seconds. The hold counts from the movement itself, never from the first time the levers were past CLB, as an approach with an engine out is flown at MCT and its go-around is a movement of its own; and the levers are watched before the approach arms as well, as a go-around begun just above the arming height (300 ft under the leg's highest altitude) sinks through it with its levers already forward. Extension comes within 3 kt of GD, S and F (`ExtendWithinKts`: the managed speed holds at what the next flap waits for, 191 with green dot at 190.6, level at 4000 ft, live 2026-10-30), once the approach context arms: on a real descent below 5000 ft AGL, or on the FMS's own approach phase on a level segment, never while climbing, with a 10,000 ft AGL ceiling in that phase (`FmsApproachCeilingAglFt`: level at 5000 ft over a field near sea level read 4999 to 5008 ft AGL and flaps 1 waited at green dot, live 2026-11-02); every step came within 3 kt of its target on plan 05's flight, none above VFE next (`VfeNextMarginKts`, 5 kt). On a descent below 1500 ft AGL (`LandingFlapsGateAglFt`), past 300 fpm for 5 s, only VFE next and the gear hold it: at idle on the glide path the speed settled at 154 with F at 152.9, so the landing flaps never came (live 2026-10-30). F itself is the takeoff F until phase 6 ([docs/inibuilds-a350.md](inibuilds-a350.md)), so flaps 3 and FULL by F come only in the approach phase. The retraction waits for 1000 ft AGL (`RetractionMinAglFt`): on the A350 F and S sit below the speeds of a heavy takeoff, so the A380's rule alone took the flaps up at lift-off (live 2026-10-30, `The_A350s_flaps_wait_for_the_acceleration_height`). `FCPC_F_SPEED` is the takeoff configuration's F until the FMS leaves its preflight phase, which a takeoff without SRS never does: flaps 3 then waits for a speed below VAPP (docs/inibuilds-a350.md, "Flying the aircraft from a script"; the 1.2.8 measurements are in that file's history). The steps follow the walk-through in the iniBuilds manual (Airbus A350 Manual 1.5, "Walk-through Guide"): the exterior lighting panel as its cockpit preparation sets it, ground power and chocks off and doors closed on the tablet's Ground Ops page (the OIS's GROUND page on 1.2.8), the WX keys on the EFIS panels for the weather radar, the LS buttons on the approach, the engines in any order (the flow's 1 then 2), nose light off after takeoff, seat belts to AUTO above 10,000 ft. Surveillance is on the MFD's SURV page, which no row reaches: reminders only ([FO-2], as the A380's), the manual's DEFAULT SETTINGS before start. The read-backs are the aircraft's own checklists (A35K.CHECKLISTS, the MFD's C/L pages, 1.2.7), in its order, its abbreviations spelled out: Before Start, After Start, Before Takeoff (latched by Lineup), After Takeoff, Approach, Landing, After Landing, Parking, Securing the Aircraft; a blank is SET with the value read where one is. "T.O data" and "V1, VR, V2 and thrust rating" read the FMS's values from the display reader (`A350TakeoffSpeeds`, as INI_V1, INI_VR and INI_V2 are never written), as the A380's do: "V1 142, VR 143, V2 148, flex 67", "not set" until entered. Pinned by `A350FoStructureTests`, `A350StateEvaluatorTests`, `A350ActionExecutorTests` and the sweeps (`FoCutGuardSweepTests`, `FoDepartureGroupsTests`, `FirstOfficerWindowsTests`); All twelve flows ran live on a flight from VCBI to OMDB on 2026-10-30, and the automation at 10,000 ft, at the transition altitude and on the approach's flaps 1 and 2.

**FlyByWire A380 First Officer (branch `feature/first-officer`):** a fourth profile, `FirstOfficer/FBWA380/`, mirrors the Fenix profile over the same generic L:var layer but delegates every control write to `FlyByWireA380Definition.ApplyUIVariable` (the panels' verified write path) under a suppressed-announcer wrap, so the FO's own step narration stays the single voice; RTO-arm detects on the latched `A32NX_AUTOBRAKES_RTO_ARMED` (the `_IS_PRESSED` var is a self-resetting momentary); spoiler-arm writes the Act key `A380X_MSFSBA_SPOILERS_ARM` but all state reads use `A32NX_SPOILERS_ARMED`; TAKEOFF flap setting and landing-autobrake selection are Captain items by design, but the opt-in **auto-flaps schedule** (FOAutoFlapsEnabled) DOES act on the A380: extension/retraction timed by the published speed-tape L:vars (GD/S/F + a VFE-next overspeed guard — the FAC's `V_FE_NEXT` word on the A32NX, `A32NX_SPEEDS_VFEN` on the A380 and the Headwind A330), capped at flaps 3 when `A380X_FM_LANDING_CONF3` (MFD PERF APPR CONF 3; each airframe has its own variable since 2026-10-09, FOA-6) is set, gear-down gate on the final landing step, Airbus-SOP go-around one-step retraction (the step fires ONLY on the primary GA signature vs > 500 fpm AND +200 ft above the approach's minimum AGL — never bare VS, which a gust fakes; the 737-style fallback (an ESTABLISHED climb, above +200 fpm for 10 s of clock time, above 3000 ft AGL) is a latch-clear ONLY: it never moves the lever and never arms a retraction (until 2026-10-18 one climbing sample did both, so a gust on a high final took the pilot's flaps 1 up); a dwell-blocked GA step is retried next tick, never lost), monotonic per phase so a pilot override is never re-fought. **Extension ARMS only on a real descent below 5000 ft AGL: a descending sample at least 300 ft below the leg's highest MSL altitude** (`ApproachArmDescentFt`, `_peakMsl`; AGL until 2026-10-18, so a level departure over rising ground armed it; one-way until GA/touchdown) — without that gate a departure level-off with takeoff flaps out reads as "extension" (IAS < F is true by construction until retraction completes) and would extend flaps on climb-out while blocking its own retraction; arming also stops the FO retracting a pilot-flown configuration on a level deceleration segment. Until 2026-10-18 one descending sample armed it, so an ALT* overshoot or a gust at a departure level-off extended flaps. Retraction runs only while DISARMED, and only after a takeoff or a primary-signature go-around the manager watched, until the flaps first read up in the air, whoever moved them (`_retractionArmed`, set by a ground sample or a detected go-around): a window first opened in flight, or Auto Flaps switched on there, used to retract an arrival's flaps at once, and until 2026-10-18 a climb-out the pilot cleaned up by hand left it armed, so a flaps 1 selected level on the arrival came up. Flap calls are queued (`Announce`), never interrupting (2026-10-18: they cut off a flow's Captain reminder). The A32NX and Headwind A330 managers carry the same gates. Pinned by `FbwFamilyAutoManagerSecondReviewTests` and `FbwFamilyAutoFlapArmingTests`. **Read-backs (2026-10-09):** the nine read-back lists are FlyByWire's A380X electronic-checklist (ECL) normal checklists, in the ECL's words: Cockpit Preparation, Before Start, After Start, Taxi (with the takeoff memo), Line-up, Approach, Landing (the landing memo), Parking and Securing the Aircraft; there is no Before Takeoff, After Takeoff, After Landing or Departure Change list. A line whose ECL answer is a blank says SET and, where the First Officer reads the value, speaks it (`LiveValue`: fuel, baro, takeoff speeds and flex, anti-ice, flap CONF, minimum, autobrake, parking brake; "T.O runway: SET" speaks nothing). Every line the app can read or act on in a group a flow latches has a step behind it: each write completes its own action line and any read-back line it sets, and read-only checks (the Cockpit Preparation seat-belt wait, the After Start rudder-trim check, the Taxi memo, the Line-up packs, the Landing memo, the Landing gear-down check, last in its flow, and the Parking engines-off wait) complete the lines only a later condition makes true, such as "Rudder trim: NEUTRAL" after the reset. So a skipped step's lines that do not already read right stay open and follow the aircraft ([FOA-9]).
**FlyByWire A32NX First Officer (branch `feature/first-officer`):** a fifth profile,
`FirstOfficer/FBWA320/`, is a **hybrid** of the two profiles above — procedures and phase/checklist
structure are reconciled from the **Fenix A320** profile (same Airbus SOPs, 2-engine layout, same
phase count), while the write mechanism and auto-flaps schedule are reused from the **FBW A380**
profile: the executor delegates every control write to `FlyByWireA320Definition.ApplyUIVariable`
(a new thin public wrapper around the def's existing `HandleUIVariableSet`, added because the A320
def previously exposed no public apply-path), under the same suppressed-announcer wrap. A32NX-
specific divergences from the A380 template: **baro STD/QNH polarity is PULL=STD/PUSH=QNH — the
OPPOSITE of the A380's PUSH=STD/PULL=QNH** (`A32NX.FCU_EFIS_L/R_BARO_PULL`/`_PUSH`, state off
`A32NX_FCU_EFIS_L_DISPLAY_BARO_VALUE_MODE`, since the `_IS_STD` L:vars are dead); **ECAM SD pages
are selected by pressing the page's ECP key** (`ECAM_PAGE_ENG/APU/BLEED/COND/ELEC/HYD/
FUEL/PRESS/DOOR/WHEEL/FCTL/STS` → `A32NX_ECP_<key>_PRESSED`, then `_RELEASED`; a page the SD
already shows is left alone, because a second press of a selected page returns the SD to
automatic. Since FBW #10700 the SD reads `A32NX_ECAM_SD_PAGE_TO_DISPLAY`, a DMC output, so the
direct `A32NX_ECAM_SD_CURRENT_PAGE_INDEX` write the FO made until 2026-10-18 lit the key and
moved nothing; the A380 and the Headwind A330 still write that index, which their SDs read),
while the Fenix pulses its own
`S_ECAM_*` page pushbuttons; both select the same pages at the same flow points (door, APU,
engine, status, door), and no flow selects the F/CTL or WHEEL page (the takeoff-config test only
fires the test); landing gear is the stock `GEAR_SET` event; seatbelt signs are genuinely
2-position ON/OFF (no AUTO, unlike the A380); and cabin notify is a release-pulse of
`PUSH_OVHD_CALLS_ALL` (a stuck 1 is an endless mechanical horn). Every held press (the fire,
CVR and T.O CONFIG tests, the cabin call) releases through the SimConnect manager it pressed
through, and the window's close releases it at once (`IFoActionExecutor.ReleaseHeldPresses`,
`HeldPresses`), before MainForm disconnects on app exit (2026-10-18; on the A380 and the A330 too,
and the same for the Fenix's held tests and pulses and the PMDG 777's held transmit tests). Until
then an exit inside a hold left the test held in the sim after MSFSBA had closed. The same close
puts a running PMDG weather radar test back (777 and 737: WX mode, then the overlay off, owed from
the overlay press on; at most about 0.65 s on the UI thread), since every press after the detach
is refused and the radar stayed in TEST with its overlay on; and it aborts an engine start a
stopped flow left short of its fuel (the MD-11's START switch pushed in, claimed once against the
light-up watch since the switch toggles; the iFly's start switch to OFF).
The A32NX also gets a **richer cockpit-lighting scene** than the A380's single ANN knob — ANN
(Test/Bright/Dim), dome, standby-compass light, and six analog flood/integral knobs
(`BRIGHT_{PEDESTAL,MAINPANEL,GLARESHIELD_CAPT,GLARESHIELD_FO,GLARESHIELD_INTEG,OVERHEAD_INTEG}_SET`),
applied as a coordinated per-phase scene via `SetCockpitLighting`; the three discrete controls
auto-detect as normal checklist items, while the six analog knobs surface as one `ActionManual`
grouped item (no clean revert-detectable target for a potentiometer). The opt-in **auto-flaps
schedule is reused near-verbatim from the A380** (same `A32NX_SPEEDS_*` L:vars for GD/S/F, since
both aircraft share the FBW speed-tape implementation — except VFE-next, which the A32NX reads from
the FAC's `V_FE_NEXT` word through its evaluator's `FO_VFE_NEXT` field, because FBW #10890 stopped
publishing `A32NX_SPEEDS_VFEN` there) — the settings checkbox now reads "Auto-manage
flaps (FBW A380, A32NX, Headwind A330)." Three flow changes since 2026-10-06, each bringing it level with
the Fenix: **engine start waits for each engine to run** (FlyByWire's own
`A32NX_ENGINE_STATE:n` = 1, On, rather than a raw N2 threshold or the old fixed 60 s; 120 s,
and a timeout stops the flow), **takeoff flaps are set from SimBrief** in After Start (a
Captain reminder, "Flaps: set for takeoff", speaks unless the lever then reads a takeoff
position: no plan, or a write that did not take), and **gear up after
takeoff is confirmed from the gear legs** (`FbwA320GearConfirmation`: the handle up and all
three `A32NX_GEAR_*_POSITION` under 5 %; "down" is the handle down and all three over 95 %,
which backs the Landing memo's gear line).

**A320 read-backs and flows, one card (2026-10-06):** the read-back (`*_CL`) checklists of the
Fenix A320, the FlyByWire A32NX and the Headwind A330 are now ONE list, the current Airbus A320
normal checklist (November 2021): Cockpit Preparation, Before Start, After Start, Taxi,
Line-up, Approach, Landing, After Landing, Parking and Securing, with the two ECAM memos spoken
line by line (the six takeoff-memo lines in Taxi, the five landing-memo lines in Landing).
There is no After Takeoff, Before Takeoff or Departure Change checklist and no "down to the
line" marker; the Fenix's old JD's-Guide lists are gone. Group ids, item ids, order and labels
are the same on the three aircraft except the memo's signs line (A32NX and A330 "seat belts",
Fenix "signs"), and `A320FamilyParityTests` keeps the Fenix and A32NX equal, every difference
being a named allow-list entry with a reason (the A330 stays tied to the A32NX by
`HwA330ParityTests`, and follows every A32NX change). A line whose Airbus response is a blank
speaks the real value when the pilot ticks it ("Flaps setting: SET, flaps 1: checked")
through `ChecklistItem.LiveValue`; the tree text never changes. The flows were brought
together at the same time: engine start waits for the engine to run on all three (the Fenix on
its own `running` flag, N2 of 55 % or more only while that flag is unknown, with the stock N2 only
as a per-engine fallback; see "Fenix A320 First Officer on Fenix v3" above), takeoff flaps come from SimBrief on all three, all three select the same ECAM
pages (door, APU, engine, status, door) and set the cockpit-lighting scene (power-up bright,
after start dim, shutdown bright, securing off) as flow steps at the same points, the Fenix
pushes the FCU altitude like the A32NX, the A32NX and A330 confirm gear up from the legs as the
Fenix does from its lights, both A320s say "APU: ON and available" (the A32NX's APU lines now
detect AVAIL and hold their tick open until it lights, and on all three the flows complete them
from the AVAIL wait, never the master write, [FO-11]), and "TCAS: STANDBY"
(Shutdown) and "External power: OFF" (Securing) became action-group lines on both, so the
pilot can hand-tick the two flow steps that had none. **Taxi and Line-up (2026-10-09):** the one
Before Takeoff flow is now two flows, each with its action group just above its own checklist
(`A320FamilyTaxiAndRunwayEntryFlowTests` pins the flows and the tree order): **Taxi** (autobrake
MAX, weather radar and predictive windshear with a read-only check that both read ON and AUTO,
transponder AUTO, a read-only check of the takeoff-memo items set earlier
(spoilers and flaps in After Start, the signs in Preflight and Before Start) through the
evaluators' `FO_TAXI_MEMO_OK`, then the takeoff config test, last) and **Line-up** (the one cabin
call, moved from Taxi with its "Cabin: READY" line on 2026-10-19, then TCAS TA/RA, strobes, runway
turn-off, nose and landing lights, then "Obtain takeoff clearance"); "Run Related
Flow" starts each from its checklist (`RelatedFlow.For`). The config test ticks "T.O config:
NORMAL" when it is pressed, whatever the result (owner, 2026-10-09): the aircraft's own config
warning still sounds, and on the Fenix the First Officer also speaks the result, in the same words
as the panel's TO CONFIG key ("Takeoff config normal.", "Takeoff config: check configuration.",
"Takeoff config: caution. Check the ECAM." or "Takeoff config: no result read. Check the ECAM.").
The words come from `FenixTakeoffConfigVerdict.WatchAsync` ([FNX-4]), a watch of fresh reads timed
from the press the First Officer sees (it waits up to 30 s for it): Fenix v3's warning computer lights
the master warning about 0.8 to 1.0 s after the press, so "normal" is spoken only once both master
lights have stayed dark for 2.1 s, and a lit warning is spoken as soon as it comes on; so a "normal"
comes 2.1 s or more after the press, where the v2 code read the cached lights once after a 1.5 s hold. With the flaps still up (no SimBrief plan, or
held for icing) the memo check times out after 5 s and is skipped aloud: the lines that read wrong
stay unticked and out of the latch, following the aircraft ("Flaps: T.O" until the lever is at a
takeoff position), "Flaps setting: SET", a line only the pilot can confirm, waits for the pilot's
tick, and the lines already reading right ("Spoilers: ARMED" and the seat-belts or signs line, which
the window ticks every second) latch with the rest. A finished flow still ticks and
latches its own read-back, now made honest: every line the app can read in a list a flow latches
has a step behind it (the Approach flow now sets the seat belts, completing the Approach
checklist's "Seat belts: ON"; each engine-start wait completes its "Engine n: running" line; the
A32NX and A330 power-up gear-lever check reads the lever), so a skipped step keeps a line that
reads wrong unticked and following the aircraft, while the lines only the pilot can confirm are
ticked by the flow. `A320FamilyReadbackLinkTests` audits it. Sources, the owner's 13 choices on the
points the evidence could not settle and the live-value rule:
[FOA-8](invariants/first-officer-airbus.md#foa-8). In-sim checks: the three per-aircraft test
plans. **Landing (2026-10-16):** After Takeoff disarms the ground spoilers and nothing armed them
again, so a pilot landed with them disarmed while After Start's line stayed ticked as the record of
the departure. A **Landing** flow, between Approach and After Landing and run on final once the
gear is down (FlyByWire's order, as on the A380), arms them with After Start's own write, then
checks the landing memo's seat belts and flaps (`FO_LDG_MEMO_OK`) and the gear, read only, and
latches its one-line Landing group and the Landing Checklist. Over an extended speed brake the arm
is left alone and says "Speed brake extended, ground spoilers not armed. Left as it is.": on the
FlyByWire jets the arm snaps the handle back to retracted (measured), and the Fenix's moves its
lever to ARM. [FOA-11](invariants/first-officer-airbus.md#foa-11).

**iFly 737 MAX8 First Officer (branch `feature/first-officer`):** a sixth profile,
`FirstOfficer/IFly737/`, is a step-for-step port of the **PMDG 737 NG3** profile — same 13 flow
phases, same 24-group checklist structure, same procedures, ids and step order — but with a
different write approach from every profile above it: rather than a second aircraft-specific
command table, `IFly737ActionExecutor` delegates writes to
`IFly737MAXDefinition.ApplyUIVariable`, the panels' own already-verified write path (the FBW
A380/A32NX pattern), under a suppressed-announcer wrap — with **two** sanctioned bypasses. The
first is the pressurization altitudes, sent directly via `SendDirect`/`Sdk.SendCommand` because
the def's NumSet path fires an unsuppressible `AnnounceImmediate` that would talk over the flow's
own step narration. The second (added 2026-08) is **altimeters to standard**, set by VALUE
through the stock `KOHLSMAN_SET` event — the mechanism the aircraft's own Ctrl+B altimeter
dialog already uses and has live-verified — because the EFIS STD control cannot be driven
closed-loop at all: `BARO_STD_Status` is **momentary**, not latched (v1.5 `SDK_Defines.h`
documents it as "0:switch released / 1:switch pressed", the same phrasing iFly uses for its
genuinely momentary press-buttons; the cockpit STD button is a momentary clickspot with no
persistent STD-mode variable anywhere in the model XML; and the SDK command is a toggle click
with no `_SET` variant). Read as a latch it made the FO press BOTH sides on every push — which,
against a toggle, takes an already-standard side back to QNH — and then announce "Altimeter
standard did not set" on every success. A value-set is idempotent, so it skips when already
standard, retries safely, and stays silent on success (the def's monitored `ALTIMETER_SETTING`
var announces the confirmed value with dedup, exactly as it does for Ctrl+B). This aircraft
earned that approach more
than any other: its official SDK (shared memory reads + WM_COPYDATA writes, see
[docs/ifly-737.md](ifly-737.md)) has the **fleet's densest set of live-verified
encoding traps** — inverted start levers, a reversed FO display selector, landing-light command
values that don't match their status field, guarded switches needing a Value3 bypass, two
spring-loaded electrical momentary families that only actuate via click commands, and no
absolute SET at all for several controls (squawk entry, RTP standby frequencies, ADF frequency).
Reusing the panels' write path means the FO inherits every one of those fixes for free instead
of re-discovering them in a second table; the executor's own doc comment explains the one
deliberate difference from the A380 pattern — there is **no SetLVar fallback** for an
unrecognized key, because nothing on the iFly is ever written as an L:var, so a key
`ApplyUIVariable` doesn't recognize is a mapping bug to surface, not a control that needs another
path. `IFly737StateEvaluator.IsLit` (the 0-5 switch+light composite lit test, `value % 3 > 0`) is
the one genuinely new piece the port needed beyond wiring existing PMDG-737-shaped executor
method names to their iFly equivalents.

Deviations from the PMDG 737 template, each because this airframe's own switches don't have the
PMDG's shape: the **gear
lever has only Up/Down, no OFF detent** (so the After Takeoff step and its checklist twin are
worded "Gear lever: UP", never "OFF"); **emergency exit lights are a four-position switch where
0 means the guard is closed** — treated as ARMED consistently everywhere the FO reads it, not
just at one call site; **speedbrake ARM is now a First Officer action here too** (2026-09-30: a
verified arm, as on the PMDG 737, since main's PR #261 measured the lever write — the Captain
reminder this paragraph used to describe was a stance taken while the write's scale was
unverified), while **landing autobrake stays a Captain reminder** (a Captain item fleet-wide
already); **the weather-radar test is a reminder by choice, not by absence**
— an earlier grep hunted for a WXR test *click* and wrongly concluded the SDK had none, but
`FMS_WXR_SYS_CTRL_SET` ("Value2: 0:switch TEST; 1:switch NORM") is documented in v1.5
`key_command.h` and readable back via `Weather_Radar_System_Control_Switch_Status`; it is left
unwired because this airframe has a documented class of test switches that accept commands and
do nothing (the A/P and A/T disengage-light TEST switches, live-tested), so driving TEST blind
risks latching an unmodelled or un-releasing mode — an in-sim probe could upgrade it later;
**engine
start gates on the start switch springing back plus N2 only** — there is no starter-valve field
to wait on between GRD and the N2 gate, the one intermediate confirmation every other Boeing
profile has (since 2026-10-18 the executor runs those waits, `IFly737ActionExecutor.StartWaitAsync`:
60 s for N2 and 120 s for the cutout, their clock restarting while the LEAP-1B's bowed rotor
motoring reads active, up to 300 s more, said once, ended at once by Stop, and held by Pause with
the time paused not counted; a fixed FlowManager wait stopped a start held in BRM mid-way. An N2
wait that ends without the fuel point, timed out or stopped, puts the start switch back to OFF
when the start lever reads CUTOFF and the switch GRD, as the MD-11's light-up watch does; it was
left at GRD, the starter motoring a dry engine. A start a flow began, its start switch to GRD, is
recorded with the run until the lever goes to IDLE, so a Stop in the 2 s before the lever step
(`OnFlowStoppedAsync`) and the window's close (`ReleaseHeldPresses`, before the detach) abort it
the same way; a checklist tick's or the pilot's GRD is never aborted). **On the MAX the start lever
goes to IDLE once motoring is done, never at a fixed 25 % (owner, 2026-10-19):** the N2 wait ends
only with N2 at the motoring point AND bowed rotor motoring no longer reading active
(`IFly737ActionExecutor.StartWaitDone`), and a tick of "Engine n start lever: IDLE (when motoring
is done)" is refused while that engine's BRM reads active. And **APU availability comes from the
`APU_GEN_OFF_BUS_Light_Status` annunciator, because there is no EGT field** to fall back on the way
the PMDG NG3's `AircraftStateEvaluator.ApuRunningEgt` does (since 2026-10-19 through `FO_APU_ON`,
which also counts buses carried off the engine generators with no ground power available). Since the PR #160 second review the
gear lever goes UP only when SIM ON GROUND reads airborne (step, line and executor), and Shutdown
first waits (120 s, Stop) for the APU generator or ground power to be able to take the buses
(`FO_SHUTDOWN_POWER`), presses APU GEN only with APU GEN OFF BUS lit, and cuts the levers only
once the buses are off the engine generators: After Landing's APU start has no on-line wait, and
an APU not yet on line left the aircraft on the battery. A code review flagged several
LIVE-VERIFY items it could not settle statically
(the APU-generator-light polarity, a Before-Start re-run
that is expected to time out and abort today, the pressurization LED-window blank/minus padding,
the ND range 0..10 scale, and the LNAV switch's value-3 composite edge case); they were checked
in the sim with the rest of PR #160 (owner, 2026-10-20).

**PMDG 737 and iFly 737 Secure end cold and dark (owner, 2026-10-14):** after "APU: OFF" and
"Ground power: OFF" the flow waits out the APU cool-down (PMDG: a fixed 60 s, then until APU EGT is
below 300 °C, then 40 s; iFly: a fixed 120 s, its SDK has no APU EGT), then sends "Battery: OFF",
which ticks and latches the Electrical Power Down list as on the 777. "APU: OFF" is skipped
("Already set") when the APU selector reads OFF, and every fixed wait runs only after an APU this
run switched off (`FlowStep.RunOnlyIfStepSent`), so an APU that was already off costs no wait. The
battery is left alone, said aloud, unless both engines read below 10 % N2. Sources and
judgements: [FOB-22](invariants/first-officer-boeing.md#fob-22). **The PMDG 777's Secure (PR #160
second review)** keeps PMDG's Electrical Power Down order: "APU: OFF" is "Already set" over a
selector reading OFF, its 30 s cool-down runs only after a switch-off this run sent, and "Battery:
OFF" follows a read-only wait for `APURunning` off (`SEC_APU_STOPPED`, up to 3 minutes; on a
timeout the battery stays on, said aloud). It used to follow a fixed 30 s that confirmed nothing,
also when the APU had never run. And, as on the 737 and the iFly, the battery is left alone, said
aloud, unless both engines read below 10 % N2. Pinned by `Pmdg777SecondReviewTests`.

**PMDG 737 and iFly 737 Shutdown never cut the engines onto the battery (PR #160 second review).**
Both flows first wait (120 s, Stop) for a source that can take the buses: the APU generator up, or
a bus already carried without its engine generator (`FO_SHUTDOWN_POWER_READY` on the PMDG,
`FO_SHUTDOWN_POWER` on the iFly). The PMDG then verifies the APU generator transfer on
`FO_LOAD_OFF_ENGINES` (Stop) before the levers; the iFly presses APU GEN only with APU GEN OFF BUS
lit and leaves the levers alone unless the buses are off the engine generators. After Landing
starts the APU with no on-line wait, so a Shutdown soon after it once pressed APU GEN to no effect,
cut the levers and said "Shutdown flow complete" over an aircraft on its battery. Details:
docs/pmdg-737.md and docs/ifly-737.md.

**Airbus Securing: APU flap before external power (owner, 2026-10-14):** the Fenix, A32NX, A330 and
A380 Securing flows now run FlyByWire's own order: APU bleed OFF, APU master OFF, wait for the APU
flap to close ("APU flap to close"), then external power OFF and the batteries OFF, because the flap
needs APU or external power to close. The FlyByWire jets wait on the published flap position
(`A32NX_APU_FLAP_OPEN_PERCENTAGE`, up to 150 s; an APU that never ran passes at once); the Fenix
publishes no flap, so it waits a fixed 2 minutes, and only after an APU master this run switched off.
The A32NX and A330 no longer skip "External power: OFF" on a switch they could not read, and the Fenix,
A32NX and A330 Securing now tick and latch the Securing Checklist, "Batteries: OFF" included (left open
if a battery step is skipped). The A380's order differs from its shipped checklist text by this
decision. Sources and judgements: [FOA-10](invariants/first-officer-airbus.md#foa-10).

**HeadwindSim A330-900neo First Officer (branch `feature/first-officer`):** a seventh
profile, `FirstOfficer/HWA330/`, is a **duplicate** of the A32NX profile — not a
shared-data variant and not a widened aircraft check. `HeadwindA330Definition` inherits
`FlyByWireA320Definition`, so an A330 instance already satisfies every type the A32NX FO
requires and one relaxed line in `MainForm.AircraftSwitch.cs` would have produced a
working window the same afternoon; it would also have been mislabelled and unaudited. The
duplicate buys the A330 maximum freedom to diverge, and the price is a drift hazard this
repository has already paid once (FBW #10855 renamed `A32NX.FCU_TO_AP_HDG_PUSH`, the A380
*definition* was migrated and `FbwA380ActionExecutor` was not, because it sat in a
directory the migration never visited — and a K-event nobody registered is swallowed
silently by the sim). The mitigation is a test, not vigilance: `HwA330ParityTests` fails
whenever the two profiles drift apart on checklist group ids, item ids, flow ids, step
order or the fired-event set, unless the difference is named in its
`KnownStateFieldDivergences` allow-list **with a reason** — and it fails again, from the
other side, when an allow-list entry stops being a divergence, so the list cannot rot into
a blanket exemption.

The A339X is a near-exact fork of the A32NX — FBW's own machine-readable procedure file
(`config/a339x/a330-941/aircraft_preset_procedures.xml`) is byte-identical between the two
aircraft apart from a single step, the fuel system is a byte-level `flight_model.cfg`
clone, the flap detents and the whole `A32NX_SPEEDS_*` speed tape transfer unchanged, and
of the 67 `A32NX_*` names the A320 FO references literally exactly one is absent — so the
profile diverges in **five** measured places, each corrected and none of which may be
"harmonized" back to the A320:

- **Nav & logo lights.** `A32NX_LIGHTS_NAV_LOGO` does not exist in the A339X package (A32NX:
  14 occurrences; A339X: 0). `A330_NEO_INTERIOR.xml:2054-2069` binds
  `SWITCH_OVHD_EXTLT_NAVLOGO` to stock `LIGHT LOGO` / `LIGHT NAV` through
  `LOGO_LIGHTS_SET` / `NAV_LIGHTS_SET` at **index 0**. The A320 write path already wrote the
  stock simvars, so only the *state read* was dead — the pilot who set the lights by hand
  left the item un-ticked and the FO re-commanded them. `HeadwindA330Definition` keeps the
  key and repoints it at stock `LIGHT NAV`, with a `HandleUIVariableSet` branch writing the
  A330 form; keeping one key app-wide means the panel combo and the FO stay one control, and
  incidentally fixes that combo, which was misreading for the same reason.
- **ECAM system-display page indices.** The A330 splits ElecAC/ElecDC and adds a CB page,
  shifting everything above `Fctl`: `Eng=0 Bleed=1 Press=2 ElecAC=3 ElecDC=4 Hyd=5 Apu=6
  Cond=7 Door=8 Wheel=9 Fctl=10 Fuel=11 Crz=12 Status=13 CB=14`. The A320 table maps
  `STS=12`, `HYD=4`, `FUEL=5`, which on this airframe select **Cruise**, **ElecDC** and
  **Hyd**. `HwA330ActionExecutor.EcamPageIndexMap` carries the A339X indices — all of them,
  including the entries no step uses yet, so a future A330 step cannot inherit a silent
  mis-selection.
- **Seat-belt sign.** Same L:var name, opposite encoding: the A32NX
  (`A320_NEO_INTERIOR.xml:1756-1762`) is two-position `1=On`/`0=Off`, the A339X
  (`A330_NEO_INTERIOR.xml:1817-1823`) three-position **`0=On`/`1=Auto`/`2=Off`**. Worse, the
  AUTO position's own block re-drives the stock simvar from engines-running and
  slats-or-gear on an `Update Frequency="500"`, so the A320's guarded stock toggle was
  fought back within half a second whenever the switch sat in AUTO, while the cockpit switch
  never moved at all because nothing wrote the position var. The fix is two steps **in this
  order** — write the position (0 for ON, 2 for OFF), which moves the physical switch and
  takes the airframe out of AUTO so nothing contends, then run the existing guarded stock
  toggle to reconcile the lamp. Detection stays on the sign lamp
  (`CABIN SEATBELTS ALERT SWITCH`), never on the switch position — the A380 invariant. The
  reconcile step is **load-bearing, not belt-and-braces** — this was written as belt-and-braces
  and the live A339X session on 2026-08-30 (item L1) came back the other way: `CODE_POS_0`/
  `CODE_POS_2` fire on a **cockpit click only**, never on an external L:var write. Writing
  position 2 with the sign lit moved the switch to OFF and left the lamp **ON**; only the
  toggle extinguished it. So the position write alone changes nothing a pilot can hear, and
  the toggle alone is undone by AUTO — both steps are required, in that order. The same
  session confirmed AUTO's grip directly: with the lamp off, selecting AUTO re-lit the sign
  by itself.
- **Landing lights.** The A32NX has two `Retractable` switches (RETRACT/OFF/ON) whose state
  lives in `L:LIGHTING_LANDING_2`/`_3`; the A339X has **one** two-position ganged switch on
  stock `LIGHT LANDING` indices 2 and 3 (`A330_NEO_INTERIOR.xml:2022-2034`), and
  `LIGHTING_LANDING_2` appears nowhere in its package outside the preset procedure file. The
  write actuated already; the read was dead and the RETRACT position `AL_LANDING_OFF` tested
  for does not exist. The A330 reads `LIGHT LANDING:2` and its after-landing item commands
  **OFF**, not RETRACT — the two allow-listed parity divergences, and the only two.
  Live-measured 2026-08-30 (L5), the read is worse than "dead": `LIGHTING_LANDING_2` returned
  `0` with the lights **on** and `0` with them **off**. Since the A32NX item accepts `0` as ON,
  the unported profile does not merely fail to tick — it reports **"Landing lights: ON"
  permanently, including when they are off**, a false positive on a before-takeoff checklist.
  That is the sharpest argument in this whole port for not simply reusing the A320 profile.
- **Cockpit-lighting scene.** The A320 scene writes six analog knobs; on the A339X
  potentiometers 10 and 11 are not glareshield floods but the Captain's **ceiling** and **map**
  lights (`A330_NEO_INTERIOR.xml:271-283`), and both are binary click-toggles whose
  `LEFT_SINGLE_CODE` flips `L:A339X_CEILING_LIGHT_CAPTAIN` / `L:A339X_MAP_LIGHT_CAPTAIN` and
  drives the pot to 100 or 0. The scene's intermediate value (50 for DimFlight) is not a
  valid state there, and writing the pot directly would leave a lamp lit while its own L:var
  still read off — a desync no cockpit interaction resolves. `HwA330ActionExecutor.CockpitLightingKeys`
  therefore writes **four** pots, not six; the A330 has no glareshield floods at all, and
  wiring the real ceiling/map lights is deliberately not done (crew-comfort lamps, in no
  normal procedure, and a toggle pair rather than a level).

One further fix rides along and is **not** A330-specific: `A32NX_SPEEDS_LANDING_CONF3` is
read in three places by the FBW-family auto-flaps schedule to cap extension at CONF 3, but
`FlyByWireA320Definition` never registered it (only the A380 did), so it read NaN and the cap
could never engage on the A32NX either. It is now registered once in the A320 definition and
polled by both FBW-family evaluators, which fixes both aircraft together. Since 2026-10-09 the
name is per airframe (FOA-6): FlyByWire renamed it to `A32NX_FM_LANDING_CONF3` on the A32NX
(#10890) and the A380 reads `A380X_FM_LANDING_CONF3`, while the Headwind A330 still writes the
old name and registers it itself.

Static package evidence proves *absence* reliably and proves nothing about *function*, and
this airframe is its own proof of that: the FlyByWire baro display words are present in its
`fbw.wasm` and never reach MSFSBlindAssist's cache, which is why `HeadwindA330Definition`
reads the stock Kohlsman altimeter instead. So every finding above is a necessary condition
that was checked, never a sufficient one, and the nine LIVE-VERIFY items are part of this
work rather than an optional follow-up; they were checked in the sim with the rest of PR #160
(owner, 2026-10-20).

**TFDi MD-11 First Officer (branch `feature/first-officer`):** an eighth profile,
`FirstOfficer/MD11/`, with its OWN switch-manipulation code (owner request — the PMDG/Fenix
pattern of an own dispatch table, not the panels' `SetControl` path). The MD-11 has no L:var to
set: every actuation is a CEVENT id, and `Md11FoActionExecutor` sends every one through the live
definition's single paced bus (`Md11DefinitionFoTransport` → `TFDiMD11Definition.FoFireEvent` /
`FoPress` / `FoHoldAsync`), never a writer of its own — a second writer would break the `{seq}`
anti-coalescing prefix and the 60 ms pacing, and two writes landing in one frame lose one event.
Each returns false when the bus did not take the event (`Md11EventBus.TryFire` /
`TryFirePressRelease` / `TryPressAndHoldAsync`: closing, or its 256-id queue full), so a dropped
one-shot press or held test is never reported done (2026-10-18).
The only non-CEVENT writes are the closed set `TFDiMD11Definition.IsFoExternalWriteAllowed`
names: TFDi's `MD11_EXTCTL_*` command inboxes (the altimeters, set by value) and the Dial-A-Flap
wheel's own var (one direct write; a CEVENT walk jams the wheel at an end stop).

The executor decides which id, how many steps, the order, when to hold and release, and how to
verify. Every write is read back, and nothing is pressed on an unread value — a toggle clicked on
a stale read reverses the switch. `Md11FoControls` is its verified table, one of six kinds per
control:

- **Latch** — the button's own var is the state (battery, the system selectors, APU bleed,
  windshield heat). Pressed only when it differs.
- **Single-event toggle** — each click toggles (IRS, fuel switches, parking brake, altitude
  reporting). Clicked once, only when it differs.
- **Stepped** — one position per event, clamped (emergency power and lights, the signs, landing
  and nose lights, cargo temperatures, EVAC, GPWS, autobrake, transponder).
- **Lamp-read toggle** — a momentary whose system toggles a hidden state, read back on its lamp
  (external and APU power, the AUX pump, ignition, packs, ECON, exterior lights, anti-ice).
- **Hold-to-test** — DOWN, hold, UP (fire, cargo fire, voice recorder, fuel quantity, emergency
  lights, oxygen, TCAS, standby display, annunciator).
- **One-shot** — a timed test, a reset or a page select, pressed once (hydraulic test, cargo door
  test, fuel used reset, master warning reset, weather radar TEST and OFF, and the system display
  CONFIG button, which steps pages and must never be pressed twice).

Every id is pinned to the generated control map (`Md11FoControlsTests`) and every step direction
to TFDi's own handlers decoded from `md11host.wasm` — never the panel walker's learned polarity,
which guesses the opposite on a fresh install. What the table relies on: RIGHT raises every
overhead stepped control; the EVAC and GPWS covers gate the INCREASE above position 1 while
closed, so Off↔Armed and Test↔Normal work cover-closed and ON / FLAP OVERRIDE stay unreachable —
the FO never opens a cover, and GPWS TEST is reached by stepping DOWN from NORMAL; guarded
push-buttons (battery, hydraulic test) work through a CEVENT with the cover closed; the START
switches pop in by themselves at cutout; and the packs are inert in Air AUTO, so Packs OFF first
puts the Air system in MANUAL. The stepped walk re-reads after every step and watches for the
whole step ceiling, never one early read (a CEVENT lands a frame or more after it is sent); a step
that moves the WRONG way is undone at once and the correction remembered for the session; a
no-move at an end stop tries the other event once and remembers that only when it then moves the
control toward the target.

**One voice.** An FO actuation opens the definition's quiet window
(`TFDiMD11Definition.NoteFoActuation` → `Md11AnnouncementGate.NoteQuietActuation`, 5 s): the lamp
and latch changes it causes are recorded, not spoken, because the flow step already said it. The
annunciator light test lights about 488 lamps at once, so it is held only under a lamp-speech mute
(`MuteLampSpeechFor`: the hold, the 1 Hz batch and the dark settle); the raw test key is routed
through the same composite, so a checklist naming it cannot bypass the mute. The spoiler
read-outs honour the quiet window as well — mid-stow the pull reads 1 and would announce "armed".

**Preflight runs every system test the MD-11 has:** engine and APU fire, annunciator lights, cargo
fire, the cockpit voice recorder, hydraulic (a ~100 s timed test, started only in hydraulic AUTO
with power on and the engines stopped; the flows wait for it to finish before the AUX pump,
because an AUX pump press aborts it, and the executor keeps the same rule for a hand-tick), fuel
quantity, emergency lights, GPWS (TEST and back to NORMAL, cover closed), the weather radar (TEST,
then OFF, verified on the OFF button's own var, read under the FO's own key `MD11_FO_WXR_OFF`,
and done only on a DELIVERED OFF: until 2026-10-18 a press on an unread mode was called done),
both oxygen masks, the standby display (where fitted), TCAS and the cargo doors. The throttle
travel and aural warning check is a Captain item. Both fire tests light the master warnings, so
ONE master warning reset follows the cargo fire test, the later of the two, in the flow and the
Preflight checklist alike (owner decision, 2026-10-06; TFDi's order otherwise kept). The checklist
used to reset only after the engine fire test, so a cargo test ticked there left the warning on.

**Flaps are the Captain's in flight** (owner decision). The FO sets the Dial-A-Flap from the
SimBrief takeoff flap at Preflight (without a plan the step fails rather than ticks); its Captain
reminder speaks unless the WHEEL reads the plan's setting (`FO_DAF_TAKEOFF`), never keyed on the
plan, so a write that did not take is followed by the reminder, not a false "Already set"
(2026-10-18). It moves the handle to the Dial-A-Flap detent after start and UP after landing —
ON THE GROUND ONLY, one detent per wheel event, each read back; the flap read-out stays quiet
while it walks, and a walk that stops short (a lost wheel event, TFDi's gate at 28) speaks the
detent it rests in, since the flow says only "Skipping". It sets Dial-A-Flap 15 at the
transition altitude, refused while the handle sits in the Dial-A-Flap detent (the wheel would
then move the flaps). There is no auto-flap schedule: `FOAutoFlapsEnabled` is stored and never
acted on. The wheel's direction is not in TFDi's mechanical table; the default (77830 extends) was
measured live, and a wrong-way detent is undone and remembered.

**Ground spoilers are the FO's in every phase:** arm, disarm and the stow after landing are each
one lever click (77829). From deployed the click drops the pull 2 → 1 and TFDi's own lever spring
runs the lever to RET and zeroes the pull — decoded, not yet flown ([docs/md11.md](md11.md) §12).
Arming from deployed stows first. An extended speedbrake is the Captain's lever: never moved, and
it refuses an arm.

**Before Takeoff ends with NAV, PROF and AUTO FLIGHT, each the FO's own press** (owner,
2026-10-06: on this aircraft the checklist is run at lineup, and AUTO FLIGHT before takeoff arms the
autothrottle; TFDi's page ends "NAV: ARMED, PROF: ARMED, AUTOFLIGHT: PRESS after LINEUP"). NAV and
PROF export no armed state, so their presses cannot be read back (like the master warning reset);
a second press leaves them armed, so a re-run presses them again harmlessly. AUTO FLIGHT engages
"both ATs and one AP", and the autopilot is refused below 100 ft, so on the ground only the
autothrottle comes on: it is pressed only when `MD11_AP_STATE` and `MD11_ATS_STATE` both read
definitely off (a press with an autopilot on swaps AP 1 and AP 2, it never disengages) and is done
when either reads on (`Md11FoSwitching.AutoFlightOn`, the same rule as the `FO_AUTO_FLIGHT_ON`
read-back lines). Each of the three steps also links its read-back line, so a press that fails
leaves "NAV: Armed", "PROF: Armed" or "Auto Flight: On" unticked rather than latched by the flow.
The autopilot itself still engages after takeoff at the auto-engage height (400 ft floor).

**Engines start 3, 1, 2.** The flow first waits for all three N2s (engine 3's is a new SimConnect
request, `FO_ENG3_N2`, request 386, fed through `IFoEngine3N2Sink`), the APU running with its
bleed on, and ignition selected. Each START switch is pulled only when it reads in and N2 is below
15 %, and never clicked twice — a second click aborts the start. Fuel goes ON at 15 % N2. An engine
that does not reach 15 % within 60 s has its START switch pushed back in and the flow stops, so a
stopped flow never leaves a starter engaged. Then the flow waits for the switch to pop in and N2
to reach 55 %. A Stop during the light-up wait ends it at once, START pushed back in (the one
MD-11 step that takes the flow's Stop, `ExecuteStepAsync(step, stop)`); a Stop, or a Stop-policy
failure, after it and before that engine's fuel is on is undone by `OnFlowStoppedAsync`: the
START switch the flow pulled goes back in when the fuel switch reads OFF — never with the fuel
on, never a pull the pilot or a checklist tick made, never on an unread value; detached or
unable to reach the aircraft, it only logs (2026-10-18). Detached means the window closed, and its
close already pushed the switch in (`ReleaseHeldPresses`, from the cache, before the detach): each
pull is taken out first by whichever of the three gets it, the close, the light-up watch or
`OnFlowStoppedAsync`, so it is pushed once; a second push would pull it again.

**Other rules the executor keeps**, each from TFDi's code or a live measurement. External power is
decided by its ON lamp, read fresh and first: connect only with AVAIL lit or on the battery alone,
disconnect only with APU power ON — so a Before Start hand-tick never leaves the aircraft on its
battery. Shutdown is the exception (owner, 2026-10-13): its "External power: OFF" step and line
(`ExtPowerShutdown`, after the APU has stopped, before the battery) disconnect without APU power,
because the battery alone is the point there, and only on the ground with every engine below 10 %
N2 (unread refuses), skipped when the ON lamp is dark or nothing powers the busses
(`FO_EXT_POWER_OFF`). `FO_EXT_POWER_ON` is its exact complement (a definite 0 on the battery
alone, 2026-10-18), so Power Up's "External power: ON" ticked with no GPU reverts with "Unable to
complete". One press, read back on the ON lamp. Measured 2026-10-13 (on the ground at
the gate, GPU connected and ON, battery on, APU off, one CEVENT press 90142/90143): TFDi DOES drop
external power when it is the only source — ON dark, AVAIL still lit, AC1 and DC1 OFF lit, bus
24 V on the battery — so an earlier note here saying TFDi refuses was wrong, and
[docs/md11.md](md11.md) §9 stands. The press back on reconnected it, though one of the two
reconnect presses changed nothing (cause unknown: the measuring tool's write or TFDi), which is why
every press is read back: a press that does not take reports "Skipping" and the flow still turns
the battery off. The APU is shut
down only with its bleed closed (an open bleed restarts the shutdown timer) and APU PWR ON lit (a
press with it dark REQUESTS APU power). Before Start's "APU: start" is "Already set" only while the
APU starts or runs with its power on; running with APU PWR ON dark and AVAIL lit (started from the
aft-overhead APU START button, or external power connected over it) the FO requests APU power —
one press after two matching readings 3 s apart — instead of the flow waiting 60 s and stopping
(2026-10-18; modelled, not measured). An aft-overhead start still in progress when "APU: start"
reads it gets the same request once it runs, from Before Start's "APU power: ON" step (`BS_APU_PWR`,
`ApuPower`, "Already set" when APU PWR ON is lit), and After Landing's "APU: start" is no longer
"Already set" over an APU running with its power off. After Landing still says "Already set" over
one that is starting, so Parking requests its power before its power-source guard ("APU power: ON
once the APU runs", `PK_APU_PWR`): silent (FO-20) unless no power source reads on and the APU is
starting or running; in a flow `ApuPower` first waits out a start (`ApuStartToFinishAsync`, read
only, outside the gate, up to 180 s, held by Pause, ended by Stop). Until then Parking's guard
waited two minutes and stopped with the engines running. APU PWR is never pressed over a running
APU unless every engine reads stopped ([MD11-29]). Measured 2026-12-16 at a gate with all three
engines at idle, the APU started from APU PWR by After Landing: it ran with AVAIL lit and APU PWR
ON dark for as long as an engine generator carried the busses (six minutes), one APU PWR press
there shut it down (stopping at once, off within 25 s), and at the fuel cut it took the busses by
itself, ON lit within 10 s. Parking's `PK_APU_PWR` had made that press on two arrivals (13 and 16
December 2026), shutting down the APU After Landing had started. So with an engine read running
(N2 50 % or more) such an APU is standing by (`FO_APU_STANDING_BY`): After Landing's "APU: start"
is "Already set" over it, `ApuStart` and `ApuPower` are done with nothing pressed, and Parking's
guard and its "Fuel switches: OFF" tick accept it (`FO_POWER_SOURCE_READY`). With an engine
neither read running nor read stopped, nothing is pressed and the step is not done. An APU
started from the aft-overhead APU START button shows the same lamps with its power not requested
(measured the same evening: at the fuel cut the aircraft went dark and the APU stopped), so
standing by also needs that button's latch read 0 (`FoApuStartLatchKey`) and the aft-overhead APU
ON lamp lit. Otherwise nothing is pressed, the step is not done, and Parking stops before the
fuel cut. The press with every engine stopped is measured too: ON lit at once. Engine, wing and tail anti-ice are left alone in AUTO —
TFDi toggles them only in MANUAL, and this install reads AUTO. The autobrake goes to T.O. or OFF
only; a landing setting is refused as the Captain's. The gear lever is clicked only at rest at one
end (two matching readings: a click while it travels reverses the pilot's own command), and up
only when definitely airborne. There is no fallback for an unmapped key — that is a mapping bug,
logged, never a write to guess at.

**Cold-and-dark guards.** Power Up and Shutdown stop before their first switch unless every engine
reads stopped (N2 below 10 %; unread counts as not stopped), and Shutdown also unless on the
ground. Found live: Power Up started with the engines running cut all three fuel switches, and
Shutdown switched the IRS and the battery off. Parking never cuts the fuel without APU or external
power (2026-10-18): it waits up to two minutes for `FO_POWER_SOURCE_READY` (read only: APU or
external power on the busses, or the APU standing by under the engine generators) and otherwise
stops with the engines running; its last reminder asks only for ground power if
required.

**Checklists.** Action groups mirror each flow, and TFDi's normal checklist is carried as eleven
read-back groups in its order: Cockpit Entry, Preflight, Before Start, Engine Start, After Start,
Before Takeoff, After Takeoff, Before Landing, After Landing, Parking and Shutdown. TFDi's in-flight
pages — Passing 10,000 Feet, Passing Transition Altitude, Cruise, Passing Below Transition Level and
Descending Below 10,000 Feet — are left out on purpose (owner, 2026-10-13): the automatic modes
below cover them (landing lights, standard altimeters and Dial-A-Flap 15, the transition-level
call; the Cruise page's FMA and FMS checks are the Captain's own), and the Descent flow and its
action group stay for the landing autobrake, local QNH and sterile chime reminders. Never re-add
them as missing TFDi pages. The read-back groups are
CONDENSED (owner request, 2026-10-01), not verbatim: TFDi's Preflight ran 92
lines and its Engine Start 16, most of them lamps lighting during a test, gauge readings (EGT, oil,
fuel flow) and panel inspections a blind pilot cannot perform. Each list now holds only switch
positions the app reads back (auto-tick) and Captain items reachable from MSFSBA (MCDU, altimeters,
radios, flight controls, the throttle check, whose warnings are aural) — Preflight 23 items,
Engine Start 4. The system tests are one "System
Tests: Complete" line; the FO still runs every one of them in the Preflight flow. Never re-add a
check the pilot has no way to perform. The START switch items latch on N2 like the other start
selectors; the fuel switch items stay `RevertToState`.

Each read-back list keeps its own TFDi page's lines, in TFDi's order (owner request, 2026-10-06),
so a line repeats across phases only where TFDi repeats it (spoilers armed before takeoff and
before landing, autobrake RTO at Preflight and Before Takeoff). Removed then as not on that page:
After Start's spoilers and autobrake, Before Takeoff's transponder, Before Start's pushback
clearance, Parking's anti-ice and Shutdown's packs; engine anti-ice moved to After Start. Two
deliberate differences stay: After Start reads "APU Bleed: Off" where TFDi says "APU: Off" (closing
the bleed lets the APU shut itself down), and Shutdown reads "APU: Off" where TFDi says "As
required" (the flow turns it off). TFDi's one-line Takeoff page ("TOGA Power: Set") is left out.
One line is not on TFDi's page by the owner's word: "Start ACARS" (`BSC_ACARS`, a Captain reminder) ends
Before Start (owner, 2026-10-14: "Put it in the last item of the actual checklist itself, not the flow or
action group"), the named exception to "its own TFDi page's lines". Before Start's pushback clearance stays
out of the read-back; the flow and action list are unchanged, and the finished flow ticks the line.
A finished flow ticks and latches its read-back list too (`FlowDefinition.CompletionGroupIds`), so
never add a live read-back line the flow does not deliver: it would read done with the switch
untouched. The action groups list the same lines in the same order as their flows
(`EveryActionGroup_ListsTheSameLinesInTheSameOrderAsItsFlow`).

**Automatic modes.** Passing 10,000 ft the landing lights retract climbing and come on descending
(`FOAutoLights10kEnabled`). Passing the transition altitude climbing, the FO sets all three
altimeters to standard BY VALUE into TFDi's external inboxes (the Ctrl+B path — the STD push state
is unreadable) and the Dial-A-Flap to 15, then speaks ONE sentence saying what it did and what it
leaves to the Captain. The transition level descending is announce-only. Seat-belt signs follow
`FOAutoSeatbeltMode`. Gear and autopilot engagement are the universal automation's; the MD-11
engages through AUTO FLIGHT (never the stock `AUTOPILOT_ON`, which the MD-11 disables), confirmed
on `MD11_AP_STATE` and floored at 400 ft AGL.

**Diagnostics.** Every flow step's outcome is logged (`FlowManager`, category `FO`: done, already
set, skipped, failed), and every MD-11 FO actuation with its result and the reason for a refusal
(`Md11FoActionExecutor.Set`, category `MD11 FO`). debug.log is the first stop for "the First
Officer skipped X".

**Verified live on 2026-09-26** (MD-11F GE at CYYZ, MSFS 2024, driven through the real window):
Power Up, Preflight with every test, Before Start, Engine Start (3, 1, 2), After Start, Before
Takeoff, both cold-and-dark guards, and most Shutdown steps (from an accidental run with the
engines turning, before the guards existed). Not yet flown then: After Takeoff, Descent, Before
Landing, After Landing (the spoiler stow), Parking, and the automatic modes; those were checked
in the sim with the rest of PR #160 (owner, 2026-10-20).

**BlueBird 757 First Officer:** a ninth profile, `FirstOfficer/BBS757/`, registered in
`Forms/FirstOfficer/FirstOfficerWindows.cs` under the aircraft code `BBS_757`. Like the MD-11's,
its executor has no writer of its own: `Bbs757FoActionExecutor` sends every write through the
live definition (`Bbs757DefinitionFoTransport` → `BBS757Definition.FoSetAsync` / `FoPressAsync` /
`FoSpringTestAsync`), a silent, awaitable twin of the panel's write path that reuses the panel's
own decisions (`Bbs757Write`, `Bbs757Guarded.Plan`) and reports a switch done only once two reads
in a row show its target, within 3 s. Twelve flows from BlueBird's simplified procedures (Power
Up, Preflight with eleven of BlueBird's tests, Before Start, Engine Start, After Start, Before
Takeoff, After Takeoff, Descent, Before Landing, After Landing, Shutdown, Final Securing), an
action group for each, and BlueBird's one-page Normal Checklist as eight read-back groups. The
arrival is two flows, as on the MD-11: Descent and Before Landing, with BlueBird's In Range and
Approach cards as one "Descent and Approach Checklist" (`DESCENT_CL`). Both engine variants (PW
and RR) are one profile; the variant comes from the aircraft title, then from
`L:B757_ENG_VARIANT`, and decides the fuel control switches, the EEC switches and the running N2.
The flap lever, the gear lever, the landing autobrake and the FMC are the Captain's. Automatic
modes: the 10,000 ft landing lights, the altimeters to standard by value at the transition
altitude, the seat-belt signs, and, shared with the other Boeings, the 400 ft LNAV/VNAV push and
the center fuel pump management (both below). Its own rules: "APU: OFF" is judged by the APU
switch, never the APU's state ([B757-60]); the parking brake is never sent SET without brake
pressure ([B757-61]); the center-pump ON gate sits at `Bbs757FoActionExecutor.DispatchAsync`
([B757-62]); the 400 ft push says only what a press did ([B757-63]). Every mechanism, spoken
string and measurement: [docs/b757.md](b757.md#first-officer).

**Architecture — everything aircraft-specific is injected via `IFoProfile<TExec,TState>`.** The form is identical across aircraft; the profile (`FirstOfficer/Pmdg777FoProfile.cs`, `FirstOfficer/PMDG737/Pmdg737FoProfile.cs`) supplies the executor, state evaluator, checklist + flow data, auto/phase managers, window title, and the data-manager binding. Generic engine pieces: `ChecklistManager` (toggle / auto-detect / revert), `FlowManager` (step runner + events), `FlightPhaseMonitor`, `FOAutoManager`; per-aircraft: `AircraftActionExecutor` (PMDG switch dispatch), `AircraftStateEvaluator` (reads PMDG data fields), `PMDG7x7ChecklistDefinitions`, `PMDG7x7FlowDefinitions`. Interfaces live in `FirstOfficer/IFo*.cs`; models in `FirstOfficer/Models/` (`ChecklistItem`, `ChecklistGroup`, `FlowDefinition`, `FlowStep`).

**Two-layer checklist model (per aircraft):**
- **STATE / ACTION groups** (e.g. `ELEC_POWER_UP`, `PREFLIGHT`, `BEFORE_START`, `BEFORE_TAKEOFF`, `AFTER_TAKEOFF`, `SHUTDOWN`, `SECURE`) mirror what each flow sets — **ticking an item FIRES the switch** via its `CheckAction`, and the item also **auto-ticks from live sim state** (`ChecklistManager.EvaluateAutoDetection`).
- **READBACK `*_CL` groups** (e.g. `BEFORE_START_CL`, `BEFORE_TAKEOFF_CL`) are the challenge-response checklists — **action-free**: ticking a readback item fires **no** switch (the state/action group or flow does the work), and the item auto-ticks from live sim state as the real switch reaches position. **Invariant: no `*_CL` group item has a non-null `CheckAction`.** (737 `_CL` groups were authored action-free; the 777 `_CL` groups had CheckActions and were stripped 2026-06, all but the Landing Checklist's "Speedbrake: ARMED", whose arming moved to the 777's new Landing section, `LDA_SPEEDBRAKE`, on 2026-10-09.) **Every phase that has a flow has BOTH layers** — Before/After Takeoff, Descent, Approach (+ 737 Landing) action groups were added 2026-06 so each flow phase has an action group above its readback; the 777 Landing, the last readback-only phase, got its action group (`LANDING`) on 2026-10-09. Don't reintroduce actions into a `*_CL` group.

**Flows** (`FlowManager`) run a `FlowDefinition`'s steps: `SetSwitch` / `SetSwitchMultiple` (PMDG events), `WaitSeconds`, `WaitForCondition` (poll a PMDG field), `CaptainReminder` (announced, never automated — the FO can't observe a visual test result blind). `Skip` predicates no-op a step the aircraft is already in; consecutive steps are `InterStepPauseMs` (2 s, FO-5) apart, and each executor spaces its own writes (a per-step `PostActionDelayMs`, always shorter than the pause and so never used, was removed on 2026-10-18); `CompletesChecklistItemId` ticks a checklist item on step success; `UsesMouseFlag` marks FD/AT toggles. **Captain-set / runtime-data items** (altimeters, trim, MCP courses, ILS freqs, pressurization alts) are reminders by design.

**SimBrief + auto-managers.** **Load SimBrief** is on BOTH tabs (the checklist-tab button was added 2026-06) → sets transition altitude/level (`FlightPhaseMonitor`) + takeoff flaps (`IFoStateEvaluator.SetTakeoffFlaps`, aircraft-agnostic). **737 pressurization altitudes are FO-SET from SimBrief (2026-07-01):** Load SimBrief also pushes `SetPlannedPressurizationAltitudes(cruise, destElev)` (interface method; 777 = no-op — its pressurization is FMC-automatic and stays untouched). The 737 evaluator rounds/clamps at storage (FLT nearest 500 / LAND nearest 50 ft — matches the PR #120 knob steps so the event-side round-down is a no-op) and serves synthetic match keys `FO_PRESS_ALTS_MATCH` / `FO_PRESS_LAND_ALT_MATCH` (window vs plan, strictly < one knob step). The Preflight flow sets both via `EVT_OH_PRESS_FLT/LAND_ALT_SET` using the new `FlowStep.TargetValueProvider` (resolved at dispatch; **null = SILENT SKIP, never a success** (FO-20, owner decision 2026-10-06) — nothing sent, no announcement, and like any skipped step its linked checklist lines are not marked and stay out of the flow's completion latch, its id counts as skipped for `RequiresStepId`, and the Steps list marks it "→" — paired with a Captain fallback step SkipCondition'd away when a plan exists, so the pilot still hears the no-SimBrief case; the PMDG 737's and the iFly's pressurization, the A320s' takeoff flaps and the MD-11's Dial-A-Flap fallbacks are keyed on what the aircraft reads, never on the plan alone, so a write that did not take is followed by the reminder, not a false "Already set". Until 2026-10-06 null was a quiet SUCCESS, which on the A320s ticked and latched After Start's "Flaps: takeoff setting" over a lever at 0; the 737's two pressurization steps linked no line, so the Preflight line "Flight and landing altitudes: SET" (`PF_PRESS`) was still latched with no plan; since later that day both name it, and the iFly's single `PF_PRESS_ALTS` pseudo-key step is plan-gated by a provider and names it too, so with no plan the line stays open and only the Captain fallback speaks — FO-20's full text). Preflight SETS, descent only VERIFIES (`DC_PRESS` auto-ticks off the land match key, action-free per the `*_CL` invariant); `PF_PRESS` tick fires `SetPressurizationAltitudesAsync` (spaced writes). **Auto-gear and auto-AP-engage are UNIVERSAL (2026-07-12): moved out of the per-aircraft `FOAutoManager`s into `MSFSBlindAssist.Automation.UniversalAutomationService`** (constructed in `MainForm`, driven by a 1 Hz `AircraftPositionReceived` feed), which actuates the gear through stock SimConnect events `GEAR_UP`/`GEAR_DOWN` and therefore runs on **every aircraft** (incl. HS787), **independent of whether the First Officer window is open**. The autopilot engage is **aircraft-routed**, not a stock event on every aircraft: the PMDG jets press their own switch, the FlyByWire family presses AP 1 (a toggle, so only on a definite OFF), and only an aircraft with no engage of its own gets the stock `AUTOPILOT_ON` (see the "Auto-AP-engage is aircraft-routed" bullet in the gotchas below, and FO-21). It reads the same settings from `SettingsManager.Current` each tick — `FOAutoGearUpEnabled`/`FOAutoGearDownEnabled` and `FOAutoApEnabled` + the **user-configurable AP height** `FOAutoApEngageAltitudeAgl` (default **350 ft AGL**, one global value, validated 100–3000 in the First Officer settings panel — the announcement speaks the configured number). All three default off, so nothing actuates unless the user opts in (no separate master switch). The `FOAutoManager` layer is **retained** but now carries only FLAPS: the **FBW A380 and A32NX and Headwind A330** speed-tape flap schedules (`CheckFlaps`) and the **737's fixed 400 ft LNAV/VNAV push** (`PMDG737/FOAutoManager.CheckLnavVnav`, annunciator-guarded, gated on `FOAutoApEnabled`, FO-window-driven — the one AP behavior NOT universalised because it is not a stock event). The **BlueBird 757 makes the same push** (`BBS757/Bbs757FoAutoManager`, the same setting, the same pure rules `LnavVnavPushHeight` reused from the `PMDG737` namespace, guarded on its MCP lights `BBS757_MCP_LIGHT_LNAV`/`_VNAV`); its flap lever stays the Captain's, so its manager stores the auto-flaps setting and never acts on it. The PMDG 737/777 speed-scheduled flap logic remains **REMOVED (2026-07-08, do not re-add)**; the Fenix never acted on flaps; the "Auto-manage flaps" checkbox is labeled "(FBW A380, A32NX, Headwind A330)" (the A330 was missing from it until 2026-10-18, though its manager always acted on it). **Auto seat-belt signs (2026-07-12):** a new `UserSettings.FOAutoSeatbeltMode` (0=Disabled/1=at-10k/2=off-at-TOC/on-at-TOD) drives the shared `FirstOfficer/SeatbeltAutomation.cs` state machine owned by each `IFoPhaseMonitor`, actuated through each aircraft's own `SetSeatbeltSign(bool)` executor method — aircraft-specific, so FO-aircraft-only (unlike gear/AP, seatbelts are never stock SimConnect). `FlightPhaseMonitor` pushes STD/QNH at the transition alt/level (the STD push is SimBrief-sourced only — there is NO default transition altitude). A plan that gives only one of the two uses it for both, either way round (PR #160 second review: with the level alone, "Transition altitude 0 feet" was spoken and neither crossing armed). The 777's STD buttons are toggles and its one reading, the Captain's setting at 29.92, cannot tell STD from a QNH of 29.92, so since the second review it pushes STD on the climb only from a setting that is NOT 29.92 and at the transition level takes back only its own push (`Pmdg777TransitionStd`); any other crossing pushes nothing and says so. Every monitor's altimeter writes are gated by `UserSettings.FOAutoAltimetersEnabled` (default ON, 2026-10-16, FO-23): off, no monitor touches an altimeter and `TransitionAltimeters` speaks a reminder at each crossing instead; the MD-11 still sets Dial-A-Flap 15. The checklist tree is **single-expand** (expanding one top-level group collapses the others). **Gear auto-management is split into two independent settings (2026-06-28): `UserSettings.FOAutoGearUpEnabled` (raise on positive rate / climb) and `FOAutoGearDownEnabled` (lower on a descent below 2000 ft AGL)**; since 2026-10-18 gear up needs a takeoff the service watched (a ground sample; switching it on in the air disarms it until the next takeoff), and gear down needs a descent between 100 and 2,000 ft AGL at least 300 ft below the leg's highest point, re-armed by the gear handle going up, so a climb-out wobble never lowers the gear and a circuit or touch-and-go gets it again. Since the PR #160 second review that descent is measured in altitude (MSL), never height above ground (ground rising under a level segment read as one), the gear does not come down above 250 kt IAS (`GearDownMaxIasKts`, the A320 family's and A380's VLO: a descent over high ground is under 2,000 ft AGL far from any runway) or the aircraft's own limit where it gives one (`IAircraftDefinition.GearDownMaxIasKts`; only the C680 does, 210 kt from its avionics), and a gear the pilot raises on the descent stays up: the handle going up re-arms the gear down only when not descending, else at the next climb — exposed as two checkboxes in the Settings dialog's First Officer panel (`Forms/Settings/FirstOfficerPanel.cs`) and read directly by `UniversalAutomationService` from `SettingsManager.Current` (2026-07-12; formerly gated per-aircraft in `IFoAutoManager` — those members were removed). The legacy single `FOAutoGearEnabled` is kept ONLY for deserialization; `SettingsManager.MigrateFOGearSplit` seeds both new flags from it once (guarded by `FOAutoGearSplitMigrated`). The `FOAuto{Flaps,Ap}Enabled` flags are unchanged; `FOAutoApEngageAltitudeAgl` (2026-07-08) needs no migration — a new key with default 350.

**Auto seat-belt signs (`SeatbeltAutomation`, every First Officer profile; Settings → First Officer, Disabled / 10,000 ft / TOC-TOD).** One shared, aircraft-agnostic state machine; each phase monitor wires it to its own `SetSeatbeltSign(bool)`. ⚠️ **TOC/TOD was rewritten 2026-09-29 (owner report: long arrivals with several level-offs toggled the signs).** The old machine took ANY level-off above 10,000 ft as Top of Climb and re-armed whenever the altitude dipped below 10,000 ft, so a climb held at an intermediate level turned the signs off early, an arrival that dipped below 10,000 ft and then levelled at a restriction just above it heard "Cruise. Seat belt signs off.", and so did any state started during the descent (a SimBrief load resets the automation). Now: Top of Climb is a sustained level-off above 10,000 ft AT the leg's peak (within 500 ft — a level-off below the peak is a step on the way down, or a climb stepped down for traffic, and that rule alone keeps arrival level-offs silent) AFTER a real climb (3,000 ft gained this leg, so a state started at cruise or in the descent — the window first opened there, or a SimBrief load, which resets it — never switches signs the pilot may have set for a reason). How long it must hold: 20 s within 2,000 ft of the SimBrief cruise (`IFoPhaseMonitor.SetPlannedCruiseAltitude`, fed from the OFP's initial altitude and kept across `Reset`), 10 minutes when a plan is known but the level is further below it (ATC kept the aircraft low), 3 minutes with no plan — judgements, not measurements. The plan is for ONE flight: it is forgotten after a landing (on the ground below 40 kt IAS, after the aircraft has flown at 100 ft AGL and 50 kt or more) and on every flight load, so a stale plan's cruise cannot match the next flight's climb step (Load SimBrief sets it again). The automatic fetch when the window opens never reloads the plan just flown: it says "SimBrief still has the flight just flown. Generate the next flight plan, then press Load SimBrief." (compared by `SimBriefOFP.IdentityKey`: SimBrief's request id, else when it was generated, else the route); a press of Load SimBrief loads whatever SimBrief has. Until the PR #160 second review the first ground sample after any airborne one forgot it, so a GSX warp or a teleport at the gate (single not-on-ground samples at about 0 ft and 0 kt) forgot a plan just loaded for the flight about to be flown, and after a landing the next automatic fetch loaded the plan just flown straight back. The 10,000 ft crossing latch follows the aircraft under every mode, as the 10,000 ft landing-light latch does (FO-19): tracked only in the 10,000 ft mode, a switch away and back acted on a crossing long past ("Above ten thousand. Seat belt signs off." in cruise). An airborne altitude at or below 0 ft is ignored. A first cut of this rewrite also latched "descending" 1,000 ft below the peak; it was redundant with the peak rule and wrongly ended TOC detection for a climb stepped down and back up (review, 2026-09-29), so it is gone. Top of Descent is unchanged (after TOC, 15 s below −500 fpm AND 1,000 ft lost). The leg re-arms ONLY on the ground (`Update`'s `onGround`). Every duration is CLOCK time, never a sample count — `AircraftPositionReceived` fires for every position answer whichever feature asked (the FO window, the universal automation timer, TCAS), so counting deliveries made "20 seconds" a few. Pinned by `SeatbeltAutomationTests`.

**NO FMC programming (deliberate, do NOT re-add).** The FO does NOT program the CDU — `FmcProgrammingService`, the `ProgramFmc` flow-action type + handler were deleted and `Load SimBrief` is **load-only**. Keep checklist text + V-speed read-outs + SimBrief load; never reintroduce CDU-keystroke automation. (User decision; mirrored in project memory `project_no_fmc_programming`.)

### Center fuel pump auto-management (PMDG 737 + 777 + iFly MAX8 + BlueBird 757)

Opt-in via `FOAutoCenterPumpsEnabled` (First Officer settings, **default OFF**;
Boeing jets only; the checkbox reads "Auto-manage center fuel pumps (PMDG 737/777, iFly MAX8
and BlueBird 757)"). This section describes the **QUANTITY-BASED** design shipped 2026-08-16
after the annunciator-based design (low-press debounce) failed in the field TWICE and was
retired — see `docs/superpowers/specs/2026-08-16-center-pump-quantity-off-design.md` for
the full defect history if you need it; the earlier
`docs/superpowers/specs/2026-07-15-center-pump-corrective-redesign.md` is HISTORICAL, kept
only as a record of the annunciator model this replaced.

**Why the annunciator model was replaced.** Two independent field failures:
1. **2026-08 flicker defect.** The PMDG center LOW PRESSURE annunciator does not latch
   steadily lit as the tank empties — it cycles on for a second or two and back out — which
   defeated a reset-to-zero debounce (OFF became unreachable on a genuinely dry tank). The
   corrective redesign fixed this with a cumulative/hysteretic debounce over the annunciator.
2. **2026-08-16, log-proven, the annunciator model's terminal failure.** Even the
   cumulative debounce depends on the annunciator being observable evidence at all. A live
   `center_pumps.log` capture showed center fuel quantity fall 922→304→0 lbs with the
   pumps running continuously — a genuine, unambiguous depletion — and the debounced dry
   signal never accrued a single second of evidence: the annunciator simply was not lit
   often enough at the policy's ~1 Hz sample rate to ever cross the confirm threshold. The
   pilot switched the pumps off by hand. This is what forced the annunciator OFF trigger
   out entirely, not just a further debounce tuning.

**The fix: read the fuel gauge instead of the light.** Center fuel quantity from the
aircraft's own data (PMDG CDA / iFly SDK; on the BlueBird 757 the center tank's gallons times
the fuel density) is monotone and reliable in the same log where
the annunciator signal was absent. **Never reintroduce an annunciator term
(dry/credible/low-press) into this policy** — see the design doc for why that path is a
dead end, not merely under-tuned.

Runs in the per-aircraft `FOAutoManager.Update` via the shared, pure, unit-tested
`CenterFuelPumpAutomation` policy (`MSFSBlindAssist/FirstOfficer/CenterFuelPumpAutomation.cs`).
Signature:

```csharp
public Action Update(
    bool enabled, bool dataReady, bool onGround, double centerQtyLbs,
    bool centerPumpsOn, bool wingPumpsOn, double rawElapsedMs)
```

`Update` is called on each position-update tick (~1-2.7 Hz, driven by
`AircraftPositionReceived` — NOT a fixed per-frame rate), so the timing windows are
**wall-clock seconds, not tick counts** (`QtyOffConfirmSeconds`) — each adapter owns a
`System.Diagnostics.Stopwatch` and passes the measured `elapsedMs` into `Update`; the
policy defensively clamps it to `MaxElapsedMs` (2000 ms, rejects a first-call/sim-pause/hitch
spike without affecting a normal tick). A clamped maximum-length tick equals the whole 2 s
confirm window, so a single below-threshold sample after a ≥2 s hitch satisfies the
confirm on that one tick — accepted, because quantity is stable and the clamp only needs
to ride out a single anomalous tick, not guard against a genuinely fast crossing. `onGround`
is `pos.SimOnGround >= 0.5` from the position feed (not an AGL threshold). The policy itself
is pure and touches no SimConnect state.

**Invariants:**

- **Arm ON is ground-only** and gated on the wing pumps already being ON (fuel-panel
  setup has begun) AND center quantity above `ArmThresholdLbs` (1500 lbs) — never fires
  cold-and-dark, never in flight, and never arms a tank it would immediately switch back off.
- **OFF trigger is QUANTITY-based: center quantity confirmed below `OffThresholdLbs`
  (1000 lbs) for `QtyOffConfirmSeconds` (2 s) continuously** — **with no `onGround` gate**,
  so the tank is correctly switched off if it drains in cruise, not just on the ground.
  - The confirm is a plain **CONTINUOUS** run — any valid reading at/above the threshold, or
    any invalid reading (NaN/negative/Infinity), resets it to zero. Unlike the retired
    annunciator, quantity does not flicker, so this is deliberately simple: it exists only
    to ride out a single anomalous tick, not to accrue evidence across gaps the way the old
    debounce had to.
  - `qtyValid` rejects NaN/negative/Infinity so an invalid reading can never fire OFF and
    always resets the confirm window (pinned by
    `InvalidQuantity_ResetsConfirm_NeverFiresOffOnInvalidTick`). The PMDG adapters route NaN
    through `FuelSystemLogic.SafeRoundToInt` → 0 before it ever reaches this policy, so this
    guard mainly protects non-PMDG callers — the iFly MAX8 adapter passes NaN through
    unconverted, and so does the BlueBird 757's (`Bbs757FoAutoManager`), which also holds
    `dataReady` false until the tank, both center pump switches and all four wing pump
    switches read.
  - The 500 lb gap between `OffThresholdLbs` (1000) and `ArmThresholdLbs` (1500) is
    deliberate hysteresis: it is what stops the automation from arming a tank it would
    immediately switch back off, and it is what the 2026-08-16 log-captured arm-at-922-lbs
    defect (fixed by raising the arm floor above the off floor) exists to prevent.
- **Two clearable arm-suppressor latches, sharing one floor and one clear path:**
  - `_switchedOffThisLeg` — the dry-off latch, now set by the QUANTITY-based OFF trigger
    (formerly set by the annunciator debounce).
  - `_manualOffLatch` — set on an *unrequested* falling edge (someone else switched the
    pumps off) while the wing pumps are still on; it records the intent "a human turned
    this off, don't re-arm automatically."
  - Both share one ratcheting floor, `_qtyFloor` (NaN iff neither latch is set — enforced
    structurally every tick, not just at latch-set time). While either latch is set the
    floor only ever ratchets **down** to track a draining/steady tank, never up.
  - **`ClearPolicyLatches()` clears BOTH latches together** and fires on exactly three
    edges: (1) a genuine ground refuel, `centerQtyLbs > _qtyFloor + RefuelMarginLbs` (250
    lb margin above the ratcheted floor); (2) the `FOAutoCenterPumpsEnabled` settings
    false→true edge; (3) a full `Reset()` (aircraft switch). Note the asymmetry: the center
    **switch's own rising edge** (pumps observed going off→on) clears only
    `_manualOffLatch` (C-A — "someone re-armed by hand or via Before-Start, the old
    off-intent is stale"), **not** `_switchedOffThisLeg` — a manual/checklist re-arm after
    a dry-off does not by itself un-latch the dry-off state; only a real refuel, the
    settings edge, or a reset does.
  - Inferring a refuel from "qty is now above `ArmThresholdLbs`" is unsound — after a
    dry-off the tank stops draining, so the quantity freezes near whatever tripped the
    threshold, and a threshold-only test passes vacuously on the very next tick with no
    real fuel truck involved, oscillating the pumps on/off indefinitely. The
    floor-plus-margin design is what replaced it, and it survived the quantity-off rewrite
    unchanged.
- **The center-pump policy's OFF branch never reads `_switchedOffThisLeg`** — it is
  written there, never read as a guard on that branch (documented in code as THE TRAP). An
  earlier revision *did* narrow the OFF condition on it, which meant a single dry-off
  permanently prevented the OFF branch from ever firing again for the rest of the leg — the
  trap this design avoids. The only thing that suppresses re-issuing an OFF write is the
  self-clearing `_pendingCommand` latch below; the two arm-suppressor latches gate ON only.
- **Pending-command latch (write-then-verify):** after commanding TurnOn/TurnOff, the
  policy sets `_pendingCommand` and returns `Action.None` on every subsequent tick until
  either (a) the observed `centerPumpsOn` matches the commanded direction (readback
  landed), or (b) `CommandConfirmSeconds` (30 s, a failure-path bound only, not a retry
  schedule) elapses with no matching readback — there is **no retry budget**; on an
  unstuck timeout the policy simply becomes eligible to re-evaluate on the next tick. Under
  a permanently broken write path this bounds the residual to roughly one announcement
  attempt per 30 s window (≈2/min) — a named, accepted residual, not assumed away.
- Both actions announce (background state change): "Center fuel pumps on." /
  "Center tank low. Center fuel pumps off." Thresholds (`ArmThresholdLbs` = 1500 lb,
  `OffThresholdLbs` = 1000 lb, `QtyOffConfirmSeconds` = 2 s, `RefuelMarginLbs` = 250 lb) are
  tune-in-sim consts. The BlueBird 757 says the same two sentences, but queued and only once
  its write has landed; when it did not: "Center fuel pumps did not switch on." / "Center tank
  low. Center fuel pumps did not switch off."
- **Diagnostics: `%APPDATA%\MSFSBlindAssist\logs\center_pumps.log`** (`CenterPumpDiagnostics`,
  one instance per FO adapter). Records the inputs the adapter passed to `Update` plus the
  policy's internal state (`CenterFuelPumpAutomation.Diagnostics`) and the resulting action.
  The line shape changed with the quantity-off rewrite — it now reads
  `qty= dt= ready= gnd= pumps= wing= belowMs= dryOffLatch= manualOffLatch= floor= pending=
  -> Action`; there is no more `dry=`/`cred=`/`dryMs=` (the annunciator fields are gone).
  **Change-triggered, not per-tick** — a line is written only when an action fires or the
  state key moves, and center quantity is excluded from that key (it changes every tick
  while draining and would defeat the suppression), so a quiet cruise costs a handful of
  lines while a depletion event is traced tick by tick. Silent while the feature is disabled.
  This exists because the OFF trigger is otherwise invisible from the cockpit — the only
  observable is whether the announcement happened, which is what made both the 2026-08 and
  the 2026-08-16 defects require a diagnostic trace to root-cause. `center_pumps.log` is
  still the trace to ask for when a pilot reports the center pumps not switching off —
  check `belowMs` accrual and the `-> TurnOff` line.
- **iFly MAX8 quantity source is the STOCK SIM fuel system, not the SDK gauge (2026-08-18
  fix).** The iFly plugin writes BLANK (code 10) into every
  `Fuel_Quantity_Indicator_Status` digit cell for the whole powered flight
  (live-verified: the 2026-08-17 `center_pumps.log` shows `qty=NaN` on every tick of a
  flying session, and `IFlySdkProbe fuel` shows all 15 cells at 10), so the gauge-text
  read (`IFly737FoComposition.CenterQuantityLbs`) is NaN forever — the automation could
  never arm, and `CenterPumpGate` suppressed the Before-Start flow's center-pump ON
  writes (`debug.log`: "centre-pump ON suppressed"). The FO background timer now also
  requests `FUEL TANK CENTER QUANTITY` × `FUEL WEIGHT PER GALLON` via SimConnect
  (`RequestFOCenterFuelLbs` → `SimVarUpdated "FO_CENTER_FUEL_LBS"` →
  `IFly737StateEvaluator.SetSimCenterFuelLbs`, iFly profile only), and
  `CenterQtyLbs()` falls back to that pushed value whenever the gauge text is
  blank/unparseable (the gauge still wins when readable — it is the aircraft's own
  gauge). The stock vars ARE authoritative for this aircraft: the iFly WASM stomps its
  own fuel state back into them (see the GSX-refuel note in `docs/ifly-737.md`). Same
  SimConnect-push pattern and SDK-dropout independence as the engine-N2 cache.
- **BlueBird 757 adapter (`BBS757/Bbs757FoAutoManager.UpdateCenterPumps`).** The same policy
  and the same `center_pumps.log` (`CenterPumpDiagnostics("BBS757")`), with its own
  stopwatch. The quantity is the evaluator's synthetic `FO_CENTER_FUEL_LBS`
  (`Bbs757FoStateEvaluator.CenterFuelLbs`): the center tank's gallons times the fuel density
  the 757's loadsheet reads, or 6.7 lb/gal (`FallbackPoundsPerGallon`) until that density
  reads, so an unread density never leaves the tank unknown and the pumps unarmable; NaN
  while the gallons are unread. "Pumps on" is either center pump switch ON; "wing pumps on"
  is all four wing pump switches ON. Both settings are read live from
  `SettingsManager.Current`. The writes go through `Bbs757FoActionExecutor.SetCenterFuelPumps`
  and so through the gate below. Its Before Start flow and tick decide each center pump from
  `FO_CENTER_FUEL_FOR_PUMPS` (above `OffThresholdLbs`: ON, else OFF; unread: nothing sent),
  and its "Fuel panel: SET" lines read `FO_FUEL_PANEL_SET` with the same threshold. Detail:
  [docs/b757.md](b757.md#first-officer).

**Consolidation (§6 of the original design doc, unchanged by the quantity-off rewrite) —
ONE "Fuel pumps" checklist item per phase, on both PMDG jets:**

- Preflight: one item turns wing + center pumps off (`SetWingFuelPumps(0);
  SetCenterFuelPumps(0);`).
- Before-Start: one item turns wing pumps on and turns center pumps on **iff center fuel
  is loaded**, gated by the single synthetic condition `FO_FUEL_PUMPS_BS_OK` →
  `FuelSystemLogic.BeforeStartFuelPumpsOk(wingOn, centerOn, centerQty >
  OffThresholdLbs)`. Threshold UNIFICATION (quantity-off rewrite): this "has fuel" test now
  shares `OffThresholdLbs` (1000 lb) with the OFF trigger, rather than `ArmThresholdLbs`
  (1500 lb) — both express "the center tank is meaningfully not-empty," and using the same
  const the OFF trigger uses keeps the two decisions from disagreeing about what "empty"
  means. There is no separate `FO_CTR_PUMPS_*` item and no standalone `BS_CTR_PUMPS_ON` —
  those were folded into the one merged item.
- Shutdown: one item turns wing + center pumps off, in that call order —
  `SetWingFuelPumps(0); SetCenterFuelPumps(0);` — on both jets, in both the state/action
  group and the `_CL` readback-detection twin.
- **Every center-pump ON write — the background automation, a flow's `Multi` step
  bundle, and a checklist action alike — is gated at the executor's `DispatchCoreAsync`,
  the single chokepoint all three dispatch paths funnel through**, on `centerQty >
  OffThresholdLbs` (`CenterPumpGate.ShouldSuppressCenterOn`, keyed on
  `EVT_OH_FUEL_PUMP_L_CENTER`/`EVT_OH_FUEL_PUMP_R_CENTER` with the ON param only — OFF,
  param 0, is never gated; same threshold unification as the Before-Start synthetic above).
  This means the merged Before-Start item TICKS correctly on an empty-center flight (the
  wing half of the write still succeeds, so the flow/checklist reports success) while the
  center pumps themselves never spin dry — RULING A. Gating only
  `ExecuteSingle`/`Fire`/`FireBoth` would have missed this: a flow's `Multi` steps never
  call those, they call `DispatchCoreAsync` directly, so gating anywhere else leaves the
  flow path able to dry-run the center pumps on an empty tank. The same gate, in the same
  list (`CenterPumpGate.IsCenterOnEvent`), covers the iFly MAX8's
  `Fuel_CENTER_L_Switch_Status`/`Fuel_CENTER_R_Switch_Status` and the BlueBird 757's map
  nodes `B757_OVHD_C_PUMPS_L_BUTTON`/`B757_OVHD_C_PUMPS_R_BUTTON`. The 757's chokepoint is
  `Bbs757FoActionExecutor.DispatchAsync`, which every flow step, flow tuple, checklist tick
  and automation write passes ([B757-62]); it hands the gate `FO_CENTER_FUEL_LBS`, and an
  unread tank (NaN) is not gated, which is safe because nothing asks for a center pump ON
  over an unread tank (the manager's `dataReady`, the policy's NaN guard, and a Before Start
  target that is null while the tank is unread).

**Accepted residuals (not defects):**

- **Ruling D — wing-pumps-already-on preflight load.** If the pilot loads with the wing
  pumps already switched on, Preflight's "all off" item can produce one revert plus one
  "Center fuel pumps on." announcement before it self-settles. Bounded to once, and
  self-correcting; not worth special-casing.
- **HISTORICAL — retired with the annunciator model.** Two residuals documented under the
  annunciator design no longer apply and are recorded here only so a reader of the git
  history isn't confused by their absence: "the per-bus gap" (a single failed center pump
  whose bus had also dropped could read as `centerTankDry` on an otherwise full tank and
  announce a false "Center tank low") and "continuously-lit low-press during an active
  ground refuel" (a stuck-lit annunciator could cycle the arm/off decision during a fast
  refuel). Both depended on reading the low-press annunciator; the quantity-based trigger
  reads the fuel gauge directly and has no low-press dependency at all, so neither residual
  has an equivalent under the current design.

**GOTCHAS (each was a real bug on this branch):**
- **The 737 refuses CMD engagement below 400 ft RA — auto-AP-engage is now FLOORED and CLOSED-LOOP (2026-08, user report: "the announcement fires but CMD A does not engage; L and V NAV do without issue").** Two compounding defects. **(1) The floor.** `UniversalAutomationService` pressed at the user setting (`FOAutoApEngageAltitudeAgl`, default **350 ft AGL**), but the 737 NG AFDS **INHIBITS CMD engagement below 400 ft RA after takeoff** (SDS 4.20 / FCTM) — the transport accepted the press, the aircraft rejected it. With the ~1 Hz position feed the first sample ≥ 350 lands in **[350, 400) on essentially every takeoff**, so it failed deterministically, and LNAV/VNAV looked fine precisely because their push height is the fixed 400 ft that IS the engage floor. Fixed by `IAircraftDefinition.MinimumAutopilotEngageAltitudeAgl` (**737 = 400**, 777 = 200, base 0), pushed into the service by MainForm's 1 Hz timer and on every aircraft switch (`PushUniversalAircraftLimits`), and applied as `EffectiveApEngageAltitudeAgl = max(setting, floor)`; the announcement speaks the EFFECTIVE height. **Do not lower the 737 floor.** **(2) The lie.** The service announced "Autopilot engaged" unconditionally on the press and set `_apEngagedThisLeg`, so a rejected press was never retried and a blind pilot — who cannot see the MCP — was told the AP was on when it was off. Now: `IAircraftDefinition.IsAutopilotEngaged` returns the engage annunciator (737 `MCP_annunCMD_A`, 777 `MCP_annunAP_0`), and where it is non-null the service presses, **announces only once the readback confirms**, retries a definitive-false up to `MaxApEngageAttempts` (5, ≈5 s at the feed rate on the PMDG jets, 15 s on the FlyByWire family, which spaces its attempts 3 s apart, FO-21), and otherwise announces *"Autopilot did not engage. Captain action required: engage the autopilot."* (or, on the FlyByWire family when it never pressed or the latest reading is unknown again, *"Autopilot state unknown. Captain action required: check the autopilot."*; the success confirmation, "{height} feet. Autopilot engaged.", is spoken without interrupting so it does not cut off the aircraft's own call, FO-21). A stock aircraft has no engaged state, so it returns null and keeps the announce-on-press behaviour — there is nothing to verify against. Since 2026-10-18 every First Officer aircraft reads one (FO-18): the Fenix its FCU AP lights, the HS787 its AUTOPILOT MASTER (PR #160 second review), and the iFly 737 CMD A/B and CWS A/B once its SDK is ready (CWS joined in the second review: the service pressed CMD A over a pilot's CWS). The toggles among them wait for a definite reading instead of pressing on a null. The FlyByWire family reads `A32NX_AUTOPILOT_1/2_ACTIVE`, where null means "not read yet": its definitions set `AutopilotEngageWaitsForState`, so the service waits for a definite reading instead of pressing a toggle blind (FO-21). **`IsAutopilotEngaged` MUST return null, never false, before the first CDA snapshot** (`IsReady`): `GetFieldValue` yields the 0.0 unknown sentinel then, and the PMDG engage switches are TOGGLES, so a guessed false would make the retry **disconnect** an engaged autopilot. Once pressing has started the verification deliberately no longer requires the climb gate, so a level-off can't strand the leg unresolved; a pilot who engaged the AP before the trigger height latches the leg **silently** (no press, no call-out). Pinned by `UniversalAutomationServiceTests`.
- **Transition altitude/level crossings use TWO INDEPENDENT edge detectors (`FirstOfficer/TransitionCrossingDetector.cs`), never one shared "in STD zone" latch (2026-07-15).** All five phase monitors previously tracked a single `_prevInStd` with a trailing `if (nowAboveTrans) _prevInStd = true; else if (nowBelowTrans) _prevInStd = false;`. That silently spammed the "set local QNH" call-out on descent whenever the **destination transition LEVEL sat more than ~600 ft above the origin transition ALTITUDE** (very common in Europe, e.g. TA 4000 / TL 6000) — the two ±300 ft hysteresis bands then OVERLAP, and in the overlap the QNH branch fired every tick while the `nowAboveTrans` arm re-set the latch to true (and flip-flopped STD/QNH if the aircraft levelled off in the band). The shared detector tracks each threshold with its own arming latch (`_belowTa` arms climb→STD, `_aboveTl` arms descent→QNH), so the two crossings can never contradict. It is pure logic with characterization tests (`TransitionCrossingDetectorTests`). Each monitor keeps its own aircraft-specific baro action + wording and just asks the detector for the `Crossing`. Do NOT reintroduce a single `_prevInStd`-style latch. **After the descent's QNH crossing the climb threshold is the destination transition LEVEL (2026-10-18, PR #160 second review):** a climb back above the origin transition altitude is then a go-around, flown on QNH. Measured from the origin altitude (EHAM 3,000 ft to EDDF FL70), a go-around to 5,000 ft set standard, and the second approach, never back above FL70, never re-armed the QNH crossing, so the aircraft landed on standard. Now a climb sets standard only back above the transition level, which re-arms the QNH crossing; `Reset` (a new plan or flight) climbs on the transition altitude again. (`pos.Altitude` is `PLANE ALTITUDE` = true MSL, so it does NOT jump when the FO flips STD/QNH — the overlap was the whole cause.)
- **"Run Related Flow" matches by phase base, not exact group id (2026-07-15).** `RunRelatedFlow` → `RelatedFlow.For(flows, groupId)` (`FirstOfficer/Models/RelatedFlow.cs`, moved out of the form on 2026-10-09 so `RelatedFlowTests` can pin it) resolves a flow by: exact `RelatedChecklistGroupIds.Contains`, then `flow.Id == RelatedFlow.BasePhaseId(groupId)` (strip a trailing `_CL`), then any related id's base phase. This fixed the **A380** (its flows list only the `_CL` readback groups, so selecting an ACTION group like `COCKPIT_PREP` reported "No related flow found") and hardens every aircraft against the same action-vs-readback mismatch. `flow.Id` is always the phase base (`COCKPIT_PREP`, `BEFORE_START`, …), which is what makes the fallback safe.
- **A completed flow marks its checklist section(s) complete (2026-07-15), with a per-item exemption for anything the flow could not deliver (2026-08-25).** `OnFlowCompleted` iterates `RelatedGroupIdsFor(flow)` (the declared related ids PLUS the action group `flow.Id` and readback `flow.Id + "_CL"` when they exist; no read-back at all where `FlowDefinition.LatchesReadbacks` is off, the Citation Sovereign+ only, FOC-8) and calls `ChecklistManager.MarkGroupComplete(groupId, excludeItemIds)`, which ticks every non-Informational item NOT named in `excludeItemIds`, sets `HasParticipation`, and unconditionally latches the group. `excludeItemIds` names the steps the flow announced as skipped (e.g. "Skipping: Speedbrake: ARMED"), plus, silently, a step whose `TargetValueProvider` had no value (FO-20: the A320s' "Flaps: takeoff setting" with no SimBrief plan) — those are neither ticked nor force-latched over; each is instead marked `ChecklistItem.ExemptFromCompletionLatch` so it alone keeps mirroring live state inside the otherwise-latched group (full exemption rules under the Group-completion latch bullet below). Without the original marking, the checklist header stayed at a partial "N of M" after a flow ran (the phase's Captain-reminder items never auto-tick from state); without the exemption, a step that failed and said so out loud was force-ticked two seconds later and frozen by the latch, so a blind pilot reading the checklist on final could be told the speedbrake was armed when it was not. This is consistent with the group-completion-latch philosophy: a run flow IS the FO working the phase, so its checklist stands as the phase's historical record — for every step it actually performed. Only `FlowCompleted` marks — a cancelled/failed flow does not.
- **Auto-AP-engage is aircraft-routed for the PMDG jets (2026-07-15).** `UniversalAutomationService` takes an injected `engageAutopilot` delegate; MainForm wires it to `currentAircraft.EngageAutopilot(simConnectManager)`. The base `IAircraftDefinition.EngageAutopilot` fires stock `AUTOPILOT_ON`; the **737 overrides to press CMD A** (`EVT_MCP_CMD_A_SWITCH` via `SendPMDGMomentaryToggle` — stock AUTOPILOT_ON engages the basic AFDS, not CMD) and the **777 overrides to press A/P L** (`EVT_MCP_AP_L_SWITCH` via `SendPMDGEvent(...,1)`). Both are **guarded on their engaged annunciator** (737 `MCP_annunCMD_A`, 777 `MCP_annunAP_0`) so re-engaging a toggle-style switch can't disconnect an already-engaged AP. **The FlyByWire family (A32NX, A380, Headwind A330) overrides to press AP 1** (`A32NX.FCU_AP_1_PUSH` through `FbwAutopilotEngage`, 2026-10-09), because FlyByWire captures the stock `AUTOPILOT_ON` into a flag nothing reads. That push is a toggle too, so it goes out only on a definite OFF read from `A32NX_AUTOPILOT_1/2_ACTIVE` (the service waits for a reading rather than press blind), never into the calc-path probe queue on the A32NX and A330, 3 s apart, and is verified closed loop (FO-21). The universal service still fires stock `GEAR_UP`/`GEAR_DOWN` for gear on every aircraft.
- **BOTH FO executors now serialize + frame-pace EVERY CDA write (737 2026-07-02, 777 same day).** The 777 pass closed the long-documented latent bug for real: its `ExecuteStepAsync` fired every `Multi()` flow bundle in ONE frame (only the last switch of bus-ties/anti-ice/demand-pumps/fuel-pumps/... actually moved) and its multi-write convenience methods did the same. Both executors route all dispatch through a `SemaphoreSlim` gate with a `PaceAsync` that enforces `CdaWriteSpacingMs` between ANY two writes — callers need no per-call delays. The 777 executor also forces `MOUSE_FLAG_LEFTSINGLE` for every `EVT_CONTROL_STAND_FLAPS_LEVER_*` dispatch at the core (the flows' flap steps were built momentary and were dead). 777 checklists follow the 737 conventions: all state-group items RevertToState, evaluator NaN-gated until the first CDA snapshot, GPU detection via the `FO_ANY_GPU_ON` synthetic with toggle-guarded connect/disconnect actions (press only the side whose annunciator disagrees), LNAV/VNAV tick-actions annunciator-guarded. Audit fixes: the EPU battery flow step's `CompletesChecklistItemId` was a nonexistent id; `CP_GENERATORS`' skip read the BACKUP-gen fields (mains are `ELEC_Gen_Sw_ON_0/1`, evaluator `IsGen1On/IsGen2On`).
- **PMDG CDA same-frame write coalescing.** The PMDG SDK polls the control CDA once per frame, so **two `SendPMDGEvent`/CDA control writes issued in the SAME frame (one synchronous lambda) lose the first — only the LAST survives.** Symptoms: a checklist action that pushed both ground-power buttons synchronously disconnected **only one GPU**; an APU "ON then START" fired synchronously never started; on the 737, **generators and probe heat "didn't come on"** (GEN 1 / PROBE 1 lost). **Fix: SPACE the writes** with `await Task.Delay` (`CdaWriteSpacingMs = 350`; `ApuOnToStartMs = 2000`). The 777 spaces only `PushBothGroundPowerAsync` / `StartApuAsync` (its FLOWS use separate steps, so they were unaffected; its checklist convenience methods like `SetGenerators` are a latent same-bug, unreported). **The 737 is DIFFERENT: its flows use `Multi()` bundles (`SetSwitchMultiple` → `MultiAsync`) AND its checklist convenience methods fire 2–4 events**, so BOTH were affected. 737 fix (2026-06-28): `MultiAsync` `await Task.Delay(CdaWriteSpacingMs)` **between** actions (covers every `Multi(...)` flow step), plus a `FireSpaced(...)`/`FireSpacedAsync` background-spaced helper that every multi-write convenience method (`FireBoth`, `SetGenerators`, `SetProbeHeat`, `SetWingFuelPumps`, `SetWindowHeat`, …) routes through. **Plus a `SemaphoreSlim _dispatchGate` SERIALIZES all 737 dispatch** (`MultiAsync`/`FireSpacedAsync` hold it across their whole sequence incl. the inter-write delays; single writes via `DispatchAsync` hold it for one write; sequences call the non-locking `DispatchCoreAsync` to avoid re-entrant deadlock) — without it, two *concurrent* spaced sequences (a checklist tick landing while a flow's `MultiAsync` is mid-spacing, or two quick multi-write ticks) could interleave their writes into one sim frame and re-coalesce. **Rule: never fire >1 CDA write in one synchronous CheckAction lambda OR one same-frame `Multi`/loop — space them; and keep all dispatch behind the gate so concurrent sequences can't interleave.** (Tunable: raise `CdaWriteSpacingMs` if a value needs nudging in-sim.)
- **737 momentary MCP/EFIS pushes need `SendPMDGMomentaryToggle`, NOT a bare CDA param (2026-06-28).** On the NG3, momentary MCP/EFIS buttons (MCP **CMD A**, RECALL) commit ONLY via a LEFTSINGLE+LEFTRELEASE pair (`SendPMDGMomentaryToggle`); a bare `SendPMDGEvent(name,id,1)` plays the click but never commits (the proven `_simpleEventMap` momentary branch in `PMDG737Definition`). Fixed via a `FireMomentaryToggle(eventName)` helper. The **777 is the opposite** — its momentary convention IS `SendPMDGEvent(...,1)` (per the PMDG 777 patterns). Don't harmonise the two. **⚠️ EXCEPTION — EFIS baro-STD is NOT set via the momentary toggle anymore (2026-07-03).** Live-probed: the `EVT_EFIS_*_BARO_STD` toggle commits only INTERMITTENTLY (an identically-shaped press/release pair engaged STD once and silently failed another time), has NO readback (no struct field; the stock `KOHLSMAN SETTING STD` flag never moves), and while STD is engaged the baro knob is MASKED — so a missed toggle is invisible and the transition announcement lied ("altimeters set to standard" with nothing set, the reported bug). The 737 FO now sets standard by **ROTATING both EFIS baro knobs** (`SetAltimetersStandardAsync`, the Ctrl+B dialog's verified mechanism: `EVT_EFIS_CPT/FO_BARO` transmit clicks, RIGHTSINGLE=up / LEFTSINGLE=down, 1 hPa / 0.01 inHg per click) to 1013/29.92 — deterministic, no-op when already standard. The stock KOHLSMAN indexes are GANGED on the NG3 (FO knob moved `:1` and `:2` together — no per-side readback), so the executor rotates the captain knob, waits ~1.5 s for the 1 Hz batch to refresh `ALTIMETER_SETTING`, then rotates the FO knob by the residual (0 under ganging — no double-apply). Since the PR #160 second review that rotation IS the Ctrl+B dialog's (`PMDG737Definition.RotateAltimetersToStandardAsync`: one click count, one guard, P737-5), and it records that the knob reads 29.92 with STD off, so a Ctrl+B QNH entry after it rotates instead of pressing STD, which had SELECTED standard behind the mask. Descent through transition level is ANNOUNCE-ONLY (local QNH is unknowable; the pilot uses Ctrl+B).
- **737 engine-start detection needs real N2, NOT the fuel-valve byte (2026-06-28).** The PMDG NG3 data struct has **no N1/N2**, and `FUEL_annunENG_VALVE_CLOSED` reads `0` ("valve open / run") BOTH when running AND when cold/unpowered — so the old `ES_E1/ES_E2` detection (`< 0.5`) auto-ticked at cold-and-dark and `StayComplete` latched it falsely complete. Fix: the FO reads the stock `TURB ENG N2:1/2` via a new `SimConnectManager.RequestFOEngineN2()` (mirrors `RequestFOAltitudeAGL`), the form pushes it into the 737 `AircraftStateEvaluator.SetEngineN2`, which serves it through the **synthetic `GetValue` keys `FO_ENG1_N2`/`FO_ENG2_N2`** (not in the CDA struct). The checklist's "running" verification rows (`ES_E1_STAB`/`ES_E2_STAB`) were removed from both the 737 and iFly MAX8 Engine Start groups (2026-08-16, user request) — Engine Start is pilot-paced start-switch + start-lever items only now, and nothing in the checklist reads `EngineRunningN2` any more. The N2 feed still does real work: the Engine Start flow gates fuel introduction on N2 ≥ `EngStartFuelN2` (20) via a `WaitForCondition` between the GRD step and the start-lever step. **That N2-gate step uses `FailurePolicy.Stop` (the `WaitForField` `onTimeout` param), so a starter/bleed failure where N2 never builds ABORTS the flow instead of introducing fuel into an under-rotating engine (hung/hot start).** The N2 cache (`_eng1N2`/`_eng2N2`) is written/read across threads via `Volatile.Read/Write` (double can't be `volatile`). Thresholds + the N2 unit (percent vs ratio) are tunable in-sim. `IFoStateEvaluator.SetEngineN2` exists on both aircraft (777 stores it as a no-op). ⚠️ **CORRECTION (2026-09-28, measured live on the NG3): the N2-before-fuel gate could never pass and stopped every 737 start.** The NG3 writes the stock `TURB ENG N2` only from LIGHT-OFF: with engine 2 on GRD, the start valve reading open and 40 psi of duct pressure it read 0.0 for over four minutes of motoring (the sim's own `GENERAL ENG STARTER:2` and `GENERAL ENG COMBUSTION:2` read 0 too — the crank lives entirely in PMDG's model), then 15.5 % on the first read after the start lever went to IDLE and 46.6 % ten seconds later. So the `ES_E1_N2`/`ES_E2_N2` waits timed out at 60 s and, being Stop, aborted the flow ("Unable to complete: Engine 2 motoring") on a healthy start every time. They are replaced by a fixed motoring time, `PMDG737FlowDefinitions.EngStartMotorSeconds` (15 s, what the pilot-side add-ons give it), counted from the start-valve wait passing — that valve wait is still what refuses a start the starter never engaged; a stalled crank with the valve open is not detectable and never was. `EngStartFuelN2` is deleted; `EngineRunningN2` (50) is unaffected, because once fuel is in the stock N2 is live. Pinned by `Pmdg737EngineStartMotoringTests`. The iFly MAX8 keeps its N2 gate (`IFly737StateEvaluator.EngStartFuelN2`, 20, a `Stop`-policy `WaitForField` in its Engine Start flow), but NOT because its SDK publishes N2: the iFly First Officer reads the SAME stock `TURB ENG N2:1/2` as the 737 — `FirstOfficerForm`'s 1 s timer calls `SimConnectManager.RequestFOEngineN2()` for every profile and pushes the answer into `IFly737StateEvaluator.SetEngineN2`, which serves `FO_ENG1_N2`/`FO_ENG2_N2`. Whether that stock N2 is live during an iFly CRANK (before light-off) is UNVERIFIED in the sim (2026-09-29); if the iFly, like the NG3, writes it only from light-off, its start would stop at the N2 wait exactly as the 737's did.
- **777 transponder = `EVT_TCAS_MODE`, NOT stock `XPNDR_SET`.** `XPNDR_SET` is the stock SQUAWK-CODE (BCD) event — passing a mode index there set the squawk to `0002`. The 777 executor's `SetTransponderMode` dispatches the PMDG `EVT_TCAS_MODE` (`0=Stby,1=AltRptgOff,2=Xpndr,3=TA,4=TA/RA`), matching the 737 and the 777 flows. (777-only — the 737 was always correct.)
- **737 transponder mode is a CLICK-WALKED rotary; the walk is CLOSED-LOOP over AWAITED-FRESH snapshots (2026-07-03, live-probed; freshness + suppression reworked same day after review).** On the NG3, `EVT_TCAS_MODE` ignores BOTH the CDA write with a position param AND the engine-start-style transmit-with-target. Only transmit mouse-clicks move it, ONE DETENT per click: LEFTSINGLE steps DOWN (2→1 verified), RIGHTSINGLE steps UP (1→2 verified) — the INVERSE of `WalkSelectorViaClicks`' TFM convention. **PMDG also DROPS detent clicks probabilistically**, and the NG3 Data-CDA snapshot refreshes ONLY via a 1 Hz `PERIOD.ONCE` poll — so any re-read paced faster than the poll is STALE, and a stale read fires an extra click past the target (middle-detent overshoot/oscillation; end stops mask it by clamping). The shared walk `PMDGNG3DataManager.WalkSelectorClosedLoop` (wrapper `SimConnectManager.WalkPMDGSelectorClosedLoop`, returns success bool) therefore AWAITS a fresh snapshot before EVERY read (`RequestFreshSnapshotAsync` — one-shot CDA request completed by `ProcessClientData`), 300 ms click pacing, 12-attempt budget. The FO executor's `Dispatch.WalkedSelector` DELEGATES to it. Per-detent monitor callouts are suppressed while `PMDGNG3DataManager.AnyWalkInProgress` (static, try/finally-cleared walk counter — NOT a detent count; the old `XpdrWalkSuppressCount` detent counter desynced against 1 Hz-coalesced snapshot diffs and is REMOVED). The PANEL's `XPDR_ModeSel` combo port to the same walk (a 4b `HandleUIVariableSet` branch + landed-position readback, `XPDR_ModeSel` removed from `_simpleEventMap`) is MERGED into `feature/first-officer` (was branch `fix/737-panel-transponder-mode`). `tools/CDUTest` takes optional `count`+`gapMs` args on the transmit method for probing multi-click sequences at real timing.
- **737 position lights (`EVT_OH_LIGHTS_POS_STROBE`) are the SECOND CDA-deaf walked rotary (2026-07-06, live-probed).** The CDA position write AND transmit-with-target are silent no-ops (probe heat moved via the IDENTICAL CDUTest CDA write in the same session, so the transport itself was proven good); only transmit mouse-clicks move it, one detent per click, RIGHTSINGLE up / LEFTSINGLE down (the `EVT_TCAS_MODE` convention — verified 0→1→2 and back). This is why the BTKO_STROBE/AL_STROBE checklist ticks reverted permanently and the Before Takeoff / After Landing flows' position-light steps silently no-op'd. FO executor: `Dispatch.WalkedSelector` (StateField `LTS_PositionSw`). PANEL: since main's #316 was merged in (2026-10-19), one absolute send (`HandleUIVariableSet` 4a, parameter counted from the other end, [P737-3]); main's sweep showed transmit-with-target works when reversed, which the 2026-07-06 probe most likely missed. The per-detent suppression case in `ProcessSimVarUpdate` still reads `XpdrWalkInProgress` (that FO static counts BOTH walked selectors) for the FO's walk. **A 2026-07-06 live CDA sweep of every other checklist-fired switch (beacon, autobrake, EFIS mode/range, IRS, seatbelts, isolation valve, landing-light retractables, probe heat) confirmed they all accept the CDA position write** — these two rotaries are the only known CDA-deaf members. ⚠️ Instrumentation: the simconnect MCP's `send_pmdg_event` Control-CDA write SILENTLY FAILS on the NG3 (every switch "looked" CDA-dead until re-tested through `tools/CDUTest cda`, the app's real path) — never conclude CDA-deaf from the MCP; probe with CDUTest.
- **A hand-tick never re-does work the pilot already did (2026-09-04 — the Fenix “APU: ON and available” report).** `ChecklistManager.ToggleItem` fired an item’s `CheckAction` unconditionally, so a pilot who had started the APU themselves — outside the First Officer window — and then ticked the item had the FO re-run the whole start sequence on a live APU: `StartApuAsync` re-wrote MASTER and re-pulsed the START pushbutton, then sat on the 180 s AVAIL poll before the item reverted with *“Unable to complete: APU: ON and available”*. ⚠️ This is the SAME asymmetry recorded for the APU wait below — the FLOW never had it, because `FlowManager` honours a step’s `SkipCondition` and says *“Already set”* instead of re-issuing the write (and the Fenix APU block’s own `Skip` predicates exist for exactly this), while the hand-tick path had no equivalent. `ToggleItem` now skips the action — and the `AwaitingActionConfirmation` mark with it, so no failure can be announced for a request that was never made — when the item’s OWN state condition already reads DEFINITELY true. Judged by the item’s own condition so it can never disagree with what the item claims to be about; an indeterminate (NaN) read still runs the action, the standing “indeterminate is not a failure” contract. The skip is safe because such an item is one `EvaluateAutoDetection` would tick unaided on its next 1 s pass anyway — which is what makes running its action pure side-effect on the aircraft. It is gated on `IsAutoDetectable`, so an ACTIONABLE item with no state field (the preflight TCAS / WXR / GPWS self-tests — “press this and listen”) still fires on every tick; those exist to be re-run and no state check may authorise skipping one. Pinned by `FoAlreadySatisfiedTickTests`. Since the PR #160 second review a hand-tick whose action would run while the executor is unavailable (the sim not connected) is refused aloud, "Sim not connected — cannot perform: {label}", and the line stays unticked: it used to tick over a write that never went out (FO-12's full text; `FoUnreachableTickTests`). ⚠️ Known gap, deliberately left open: this guard evaluates the item’s condition, so it does NOT cover an APU that is still SPOOLING (AVAIL not yet lit) — a tick there still pulses START mid-start. The signal to close it with is now known and free: `I_OH_ELEC_APU_START_L` is the ON legend, lit exactly while a start runs (see the lamp bullet below), and is already registered `Continuous`.
- **Checklist manual-tick revert grace is ACTION-AWARE (2026-07-06 — the "transponder / strobe won't stay ticked" fix).** The fixed 10 s tick-time grace lost to (a) the closed-loop walks (4–20+ s with dropped clicks and per-detent fresh-snapshot awaits) and (b) ANY write queued behind a walk on the executor's serialized dispatch gate — `EvaluateAutoDetection` read real intermediate detents (non-NaN, definite false) and un-ticked fresh ticks mid-action. `ChecklistManager.ToggleItem` now routes the CheckAction through `RunCheckActionWithGraceAsync`: `ChecklistItem.ActionSettling` (a COUNTER — overlapping untick/re-tick tasks must not strip each other's protection) suppresses RevertToState from tick until the action completes AND `IFoActionExecutor.WaitForDispatchDrainAsync()` drains (acquire+release of the serialize gate, FIFO — implemented on all four executors: 737, 777, generic LVar, A380), then `StampActionGraceUtc()` re-arms the 10 s grace so the ~1 Hz CDA readback gets a full window. A genuinely failed action still surfaces (settling clears → grace expires → revert). Drain wait capped 45 s so a wedged gate can't suppress revert forever. Do NOT "simplify" this back to a bigger fixed grace — that masks real reverts without covering the unbounded walk.
- **737 speed-brake lever detents are SDK mouse-click events (2026-07-03, live-verified; SAME on the 777).** `EVT_CONTROL_STAND_SPEED_BRAKE_LEVER_{DOWN,ARM,50PCT,FLT_DET,UP}` (sub-detent ids 6791–6795, the same family as the flaps' 7141–7149) commit ONLY with `MOUSE_FLAG_LEFTSINGLE` — the FO's old bare-param dispatch was a silent no-op, so "Speedbrake: ARMED" never armed. Verified: CDA+LEFTSINGLE on `_ARM` lit `MAIN_annunSPEEDBRAKE_ARMED`. Both executors now force the flag (737 via `Dispatch.MouseFlag` table entries, 777 via the same core prefix-check that fixes the flap detents; the trailing underscore keeps the bare drag-axis `SPEED_BRAKE_LEVER` event out).
- **Speed brake is judged by the lever, and a deployed one is left alone (2026-09-30).** `FirstOfficer/SpeedbrakeLeverState` judges the PMDG 737, PMDG 777 and iFly 737 MAX levers on main's measured tables (PR #261; `Aircraft/PmdgSpeedBrakeLever`, `IFly737SpeedBrakeLever`): Down is anything short of ARM, Armed is EXACTLY ARM, Deployed is anything past it, Unknown is not read yet. ARM is 100 on the 737 (`L:switch_679_73X`, key `MON_PMDG737_SpeedBrake`), 200 on the 777 (`L:switch_498_a`, key `FCTL_Speedbrake` — never the SDK byte), 34 on the iFly (`Spoiler_Lever_Status`). "Speedbrake: ARMED" on the 737 and iFly is `FO_SPEEDBRAKE_ARMED`, the lever exactly at ARM AND the ARMED light (the 737's light alone stays lit to about 342, the iFly's from 34 to 224); the 777 has no such light and uses `FO_SPEEDBRAKE_LEVER` for both of its Landing speedbrake lines (since 2026-10-09: the Landing section's arming line "Speedbrake: ARM", `LDA_SPEEDBRAKE`, the one a hand-tick arms and is refused over a deployed lever, and the Landing Checklist's read-only "Speedbrake: ARMED", `LDG_SPEEDBRAKE`; the flow's `LD_SPEEDBRAKE_ARM` completes the first and links the second, as `LD_SPDBRK` does for the PMDG 737's `LDA_SPDBRK`/`LDC_SPDBRK` pair). All three Landing flows arm through the verified `SPEEDBRAKE_ARM` pseudo-key, and every executor refuses to click or write over a deployed or unread lever, because ARM over a deployed speed brake retracts it. The engine rule is `FlowStep.LeaveAloneWhen` / `LeaveAloneText` and `ChecklistItem.LeaveAloneWhen` / `LeaveAloneText`: when the speed brake is deployed the First Officer does nothing and says *"Speedbrake extended, not armed. Left as it is."* A flow checks it AFTER `SkipCondition` (an armed lever is "Already set", the truer answer) and keeps the step's lines out of the completion latch, so they keep mirroring the lever. A hand-tick is refused, and that reason is spoken in place of the window's "Label: checked" line. A CAPTAIN REMINDER note elsewhere in this file about the iFly's "Speedbrake: ARMED" is history.
- **737 window-heat ON annunciators are default-silenced (2026-07-03).** `ICE_annunON_0..3` ("Window N Heat On") are real annunciators the window-heat controller CYCLES thermostatically as each window reaches temperature — most visibly on the ground — so the auto-announce spoke random on/off pairs while no switch moved (the reported "random window heat announcements"). They're seeded once into `PMDGDisabledMonitorVariables` (`SettingsManager.SeedPmdgMonitorDefaults`, guarded by `PmdgMonitorDefaultsSeeded` — the Fenix clock-counter pattern); re-enable in the PMDG Announcement Monitor. The OVERHEAT annunciators and the window-heat SWITCH vars stay announced.
- **737 Engine Start flow waits for STARTER CUTOUT on the start SWITCH (2026-07-03).** After each start lever goes to IDLE, the flow waits for `ENG_StartSelector_{1,0}` to spring back to OFF (the GRD position is solenoid-held and releases at cutout) before touching the next engine — the old `ENG_StartValve` byte wait released early, so engine 1's GRD was set while engine 2's starter was still engaged (user report). This also matches the pilot-paced checklist's semantics.
- **FD / AT Arm are mouse-flag TOGGLES** (`UsesMouseFlag`, no absolute target) — firing one while already in the desired state flips it the wrong way. Flow steps carry a `SkipCondition`; `SetFDLeft/Right` / `SetATArm(target, state)` read current state and no-op if already correct (panel parity).
- **777 Preflight / Before Start ORDER follows PMDG's own shipped `B777_Checklist.xml` (2026-08-29, owner report: "the flows feel very off and all over the place").** That file — in the aircraft package under `SimObjects/Airplanes/PMDG 777-300ER/presets/pmdg/.../checklist/` — is the procedure authority, and it settled two things at once. **Trim** is the LAST operational block of the Before Start Procedure (after the transponder), not the third item after the MCP setup: it used to be flow step 3 of 17, ahead of the entire APU start and of every hydraulic pump, so the pilot was asked to set a stabiliser the hydraulics could not move. It also appeared a THIRD time in Before Taxi, where the vendor has no trim checkpoint at all (nor in Before Takeoff) — deleted; `BSCL_TRIM` in `BEFORE_START_CL` is the read-back. Smaller vendor-order corrections: fuel pumps OFF next to crossfeed, baro in the forward-panel block, beacon OFF before nav ON, gear DOWN before autobrake RTO. **Ground power** is not one of the vendor's lines: its Before Start pages never disconnect it (FOB-4's full text lists the disconnect among the non-PMDG steps the owner keeps), but the flow and the checklist disconnect it at the same point — they used to disagree by four mirrored pairs. **The first sanctioned divergence is the oxygen tests**: the vendor runs them in the forward-panel block, MSFSBA runs them before the fire test so the oxygen-flow sound never sits under the fire bell — flow and checklist must AGREE on that position. They did not: when the single `PF_OXYGEN` item was split per side it kept the old item's slot, leaving the pair at #44/#45 of 49 while the flow ticked them 7th. **Seat belts ON rather than the vendor's AUTO is a second, owner-ruled divergence** (2026-08-29) — both 737 profiles already select ON, and the 777's own `SetSeatbeltSign` automation writes only ON/OFF, so AUTO contradicted the automation that followed it. That ruling is the Before Start position (PMDG's Before Start Procedure reads AUTO): since 2026-10-09 Cockpit Prep sets the selector OFF, as PMDG's Preflight Procedure reads, and Before Start's `BS_SEAT_BELTS` turns it ON (owner). **Three vendor Before Start lines are owner-ruled OMISSIONS** (2026-09-22, "not needed there"): LNAV arm, VNAV arm and the clearance to pressurize the hydraulics — Before Takeoff's "Verify armed" pair, which presses a mode that is unarmed, is the First Officer's only LNAV/VNAV handling. A last kind (2026-10-09) is the steps and reminders PMDG's pages do not have: the owner keeps them, and FOB-4's full text lists each. All pinned by `Pmdg777FlowOrderingTests`.
- **777 emergency lights are armed in Cockpit Prep, under a Preflight line (2026-10-19, owner report).** PMDG's Preflight Procedure (First Officer) reads "EMERGENCY LIGHTS switch: Guard closed" after the backup generators, and its Secure Procedure turns the switch OFF, so every turnaround must re-arm it. The First Officer armed it only in Electrical Power Up (a page that does not list it), with no checklist line, so a flight started from a powered panel never re-armed it, and the Boris Audio Works soundpack, which plays passenger chatter only with the switch ARMED or ON (`switch_49_a` ≥ 50), stayed silent. `CP_EMER_LIGHTS` (verified on `LTS_EmerLightsSelector`) now delivers `PF_EMER_LIGHTS`, right after the backup generators; pinned by `Pmdg777EmergencyLightsTests`. An audit of every page of `B777_Checklist.xml` the same day found it the only switch a normal Shutdown and Secure leave in a non-departure position that the departure side did not restore. It also found one mislabeled line: Preflight's "Indicator Lights master: ON" and Cockpit Prep's "Lights master: ON" moved the INDICATOR LIGHTS switch (TEST/BRT/DIM, PMDG's "As needed") to BRT, and nothing set or read PMDG's "MASTER BRIGHTNESS switch: ON". They are now that line, `PF_MASTER_BRIGHT` and `CP_MASTER_BRIGHT` on `LTS_MasterBright_Sw_ON`, a push button pressed only over a switch read as off; pinned by `Pmdg777MasterBrightnessTests`. The PMDG preflight switches nothing in a normal flight moves (guards, cutouts, the autopilot disengage bar, fire switches) stay out by the owner's choice: "they're never touched".

- **The PMDG 737 against PMDG's own `B738_Checklist.xml` (2026-10-19, owner request).** The 700, 800 and 900 ship the same file. Unlike the 777, the 737 flows come from FSFO's flow data, so its divergences from PMDG's pages are not a recorded list. The audit found no round-trip gap (Preflight re-arms the emergency exit lights after Secure), and added the three lines a normal flight needs that nothing did: After Landing's "Speed brake lever: DOWN" first (`AL_SPDBRK_DOWN` → `AL_SPDBRK`, PMDG 18.1, verified on the lever, never clicked while unread), Shutdown's "Anti-collision light: OFF" right after the belts (`SD_ANTICOL_OFF` → `SD_ANTICOL`, 19.8) and "Flight directors: OFF" before the transponder (`SD_FD1`/`SD_FD2` → `SD_FD`, 19.21, mouse-flag toggles pressed only over a switch read on). Before Taxi's "Lower display unit: SYS" is now "Lower display unit selector: NORM", what its write always did, and the After Landing description no longer promises "autothrottle/FD off". Pinned by `Pmdg737AfterLandingShutdownTests`. The iFly 737 lacked the same three and got them the same day as its own change, from its own switches: the lever written to 0 through the panel's lever write (`Spoiler_Lever_Status`, the scale the verified ARM writes 34 on), the beacon and both flight directors as absolute SETs (`IFly737AfterLandingShutdownTests`); so `Pmdg737IFly737ReadbackLinkTests` still lists no difference between the two 737s for them. The same day (owner) Shutdown's hydraulic panel follows PMDG's page on all three Boeings: both 737s set the ENGINE hydraulic pumps ON and then the electric pumps OFF (`SD_HYDENG_ON` → `SD_HYDENG`, 19.14-19.15; they used to switch the engine pumps OFF), and the 777 no longer turns its engine primary pumps OFF (`SD_ENG_PUMPS` and `SD_ENG_PUMPS_OFF` removed; FOB-4 lists it among the removed steps).
- **Both 737s' Preflight sets No Smoking to AUTO (2026-10-20, owner request).** Nothing on either 737 set the sign, so a cold-and-dark departure left it OFF; every other First Officer aircraft already sets it in Preflight or Cockpit Prep. PMDG's Preflight page lists only FASTEN BELTS, and its Before Start Checklist reads "Passenger Signs: AUTO/ON". `PF_NOSMOKE` comes right before the belts, as on the panel, and writes AUTO through the CDA write, the one #323 measured as absolute on this switch: the NG3 models only OFF and AUTO, never the SDK header's ON (P737-3). The write is verified on `COMM_NoSmokingSelector`, so one that does not take is heard skipped and keeps the line out of the latch. Pinned by `Pmdg737NoSmokingPreflightTests`. The iFly 737 gained the same step the same day from its own switch: `No_Smoking_Switch_Status` (0 Off, 1 Auto, 2 On) through the panel's `GENERAL_NO_SMOKING_SET` write, verified on the same field, where only Auto ticks the line (`IFly737NoSmokingPreflightTests`); so `Pmdg737IFly737ReadbackLinkTests` lists no difference between the two 737s for it.

- **A checklist item with no flow step behind it is still TICKED AND LATCHED when its flow finishes.** `ChecklistManager.MarkGroupComplete` excludes only the lines of steps the run SKIPPED — a Skip-policy step that failed, a leave-alone, a dependency (`RequiresStepId`) or an FO-20 no-value skip (`FlowManager._unfinishedChecklistItemIds`), so an item no step ever references is not exempt — it is ticked and frozen as a historical record of something that never happened. On the 777, `BS_TRANSPONDER` and `BS_CANCEL_RECALL` had no step in the Before Start flow, so "Transponder: XPNDR" read complete with the selector untouched and a blind pilot had no way to catch it. **The fix is to add the delivering step, never to lean on the exclusion set** — a missing step never reaches it. When auditing a state group, check every actionable item has a step whose `CompletesChecklistItemId` names it. Related: a flow step must tick its OWN group's item, not a read-back (`*_CL`) one — except where the flow's own state group has no matching item: then the `*_CL` read-back item is the right target, and the link is load-bearing, because it is what keeps a skipped step's line out of the latch (the 737's `AT_GEAR_UP_CHECK` → `ATC_GEAR`, `LD_GEAR_DOWN_CHECK` → `LDC_GEAR`) — `BS_BEACON` was the only step in all thirteen 777 flows that did. (Correction, 2026-09-25: the 777 After Takeoff flaps WRITE `ATKOF_FLAPS_UP` did too — it completed the checklist's `ATKOF_FLAPS` and left its own group's `ATKO_FLAPS_UP` undelivered, so a skipped write still latched "Flaps: UP". It now completes `ATKO_FLAPS_UP`, and a read-only `ATKOF_FLAPS_UP_CHECK` completes `ATKOF_FLAPS` — the gear's shape; see docs/pmdg-777.md. `Pmdg777AfterTakeoffFlapsTests` pins that no After Takeoff write step completes an `AFTER_TKOF_CL` line.) A CAPTAIN REMINDER never delivers the state its line claims, so a state line whose only step is a reminder is latched ticked whatever the switch is doing (history: the iFly's "Speedbrake: ARMED" was the example until 2026-09-30, when the First Officer began arming it; the read-only `LD_SPDBRK_CHECK` that stood in for that arm since 2026-09-25 is gone). Where ONE step delivers a line that appears in both the action group and the read-back checklist, name the second in `FlowStep.AlsoCompletesChecklistItemIds`: FlowManager marks and, on a skip, excludes every id in `LinkedChecklistItemIds`, so both lines stay out of the latch together. The Fenix, FBW A32NX and Headwind A330 do this for the write steps that set a line of their own flow's `_CL` read-back (`BS_BEACON` → `BSC_BEACON`, `AS_RUDDERTRIM` → `ASC_RUDDER`, and since 2026-10-09 `TX_AUTOBRAKE` → `TXC_MEMO_AUTOBRK`, `TX_CONFIG` → `TXC_MEMO_TOCFG`, `LU_CABIN` → `LUC_CABIN` (`TX_CABIN` → `TXC_MEMO_CABIN` in Taxi until 2026-10-19), `LU_TCAS` → `LUC_TCAS`, `AP_SEATBELTS` → `APC_SEATBELTS`); the Fenix's `ASC_RUDDER` is a Reminder and is linked all the same. Their After Landing read-back line "Radar and predictive windshear: OFF" (`ALC_WXR`) is true only with both switches off, so neither radar write completes it: the read-only `AL_WXR_PWS_CHECK` right after `AL_WXR_OFF` and `AL_PWS_OFF` does (5 s, Skip, never writes; the gear's shape). Linked to the writes, the radar write's success ticked the one-line read-back and latched it with the windshear still on (fixed 2026-10-06). The Taxi flow's read-only `TX_WXR_PWS_CHECK` completes "Radar and predictive windshear: ON and AUTO" the same way, and its `TX_MEMO_CHECK` the four Taxi checklist lines that answer what Preflight, Before Start and After Start set (2026-10-09). All of it is pinned by `A320FamilyReadbackLinkTests`, whose audit also holds the set of lines latched with no step behind them empty on all three. On the PMDG 737 every switch-WRITE step now names the line it sets (2026-09-25; before, only a handful did, so any failed write was latched complete on its line): its own group's line as `CompletesChecklistItemId` and, where the verified write also achieves the phase's read-back line, that one via `AlsoCompletesChecklistItemIds` (`LD_SPDBRK` → `LDA_SPDBRK` + `LDC_SPDBRK`, `AT_PACKS` → + `ATC_PACKS`, `LD_START_CONT` → + `LDC_START`). The engine-start selector lines are never linked (StayComplete on N2 — a GRD write is not a completed start). Audited by `Pmdg737FlowChecklistLinkTests`, which derives each step's lines from the fields its events drive and pins the few lines still latched with no step behind them.
- **The iFly 737 MAX8 links every switch-write step too (2026-09-25),** audited by `IFly737FlowChecklistLinkTests` over the SAME matching rule as the PMDG 737 (`FlowChecklistLinkAudit` in the test project) but against the groups a finished flow really latches, `FlowDefinition.CompletionGroupIds` (related groups + the flow's own group + its `_CL` read-back — the one definition `FirstOfficerForm` now uses) — see docs/ifly-737.md. The two 737s are compared by `Pmdg737IFly737ReadbackLinkTests` (2026-10-06 audit, no read-back link was missing): the same fifteen write steps complete a `_CL` read-back line on both (a failed one leaves both its lines unticked and out of the latch on a real FlowManager), both latch the same lines with no step behind them, and the lines their steps deliver differ only where a control exists on one of them (the PMDG's EFIS range, lower DU, weather radar and crew oxygen tests; the iFly's gear lever UP, FOB-5). Reminders the flow cannot deliver stay unlinked ("Oxygen: TESTED, 100%", "Fuel: quantity checked, pumps ON", "Hydraulic panel: set").
- **The PMDG 777 links every switch-write step too (2026-09-25),** audited by `Pmdg777FlowChecklistLinkTests` over the same shared rule and `CompletionGroupIds` (on the 777 that is exactly each flow's related groups: every group named after a flow, the Landing section `LANDING` included, is among them). Before, only about a quarter of its write steps named a line, so e.g. Electrical Power Up's verified nav-lights and ADIRU writes were latched complete on a failure. Three 777-specific points: a line whose CheckAction spans switches the flow writes as SEPARATE steps is named by every one of those steps (both wiper sides, the four window heats, the four EFIS selector steps, left/right FD and A/T ARM, the GPU sides), so either failing keeps it live; a line a READ-ONLY step of the same flow completes belongs to that check, not the write (After Takeoff "Flaps: UP"/"Landing Gear: UP"); and the target-less TOGGLE presses fired toward OFF (the GPU disconnects, Shutdown's FD OFF) are declared in the test. The engine-start selector writes no longer link `ES_ENG{1,2}_START_SEL` (StayComplete on N2). The After Landing APU line (`AL_APU`) is completed by the read-only `AL_APU_RUNNING` wait. The Before Taxi takeoff-flaps steps are deliberately NOT linked: they are gated on the SimBrief plan, so the four not planned skip as "Already set" and would tick `BT_FLAPS` whatever the planned one did; since 2026-10-09 the read-only lever check after them (`BT_FLAPS_CHECK`) completes it. **Since 2026-10-09 every 777 line the First Officer can read or act on has a step behind it** (FO-7: a finished flow ticks and latches every line of its groups, so each such line needs a step; FO-6: a step links the lines it delivers, and a skipped one keeps them out of the latch; FO-8: a freed line follows its switch again): a write that links it — the passenger signs in Before Start (`BS_SEAT_BELTS`), autobrake RTO (`BT_AUTOBRAKE_RTO`) and RECALL (`BT_RECALL`) in Before Taxi, RECALL (`DSC_RECALL`) in Descent Setup, the fuel pumps OFF in Cockpit Prep (`CP_FUEL_PUMPS_OFF`) — or a read-only check: the flap lever before each flaps line (`BT_FLAPS_CHECK`, `BTKOF_FLAPS_CHECK`, `LD_FLAPS_CHECK`, `SD_FLAPS_UP_CHECK`; each 20 s, Skip, never writes) and Cockpit Prep's opening `CP_POWER_UP_CHECK` (battery, ADIRU, demand pumps, nav lights and gear, one synthetic, `FO_POWER_UP_OK` from `Pmdg777PowerUpCheck`). A check that cannot confirm is heard skipped and keeps its lines out of the latch. What is still latched with no step behind it is the engine-start selectors, the Before Start APU start and Manual lines only the pilot can confirm (`Lines_latched_with_no_delivering_step_are_the_known_set`). See docs/pmdg-777.md.
- **"<flow> flow complete" is NON-INTERRUPTING (2026-09-22).** It runs straight after the last step with no pause, and the old `AnnounceImmediate` interrupted the screen reader and cancelled its buffered speech, so the last step of a flow was routinely cut off on every aircraft. That included every flow-final Captain reminder and, worst of all, a skipped wait's "Timed out waiting for… / Skipping…" (the PMDG 737 gear checks), heard as silence and then "flow complete". It is now `Announce`, so the last step's words come first. Pinned by the source-text guard `FlowManager_FlowComplete_IsNonInterrupting` (FoPr160ProcedureFixTests), since FlowManager cannot be unit-tested.
- **PMDG 777 checklist gear lines confirm the PHYSICAL gear (2026-09-25).** The 777 SDK exposes no gear-indication lights, so the After Takeoff Checklist's "Landing Gear: UP" (`ATKOF_GEAR`) and the Landing Checklist's "Landing Gear: DOWN" (`LDG_GEAR`), and the read-only checks that end their flows (`ATKOF_GEAR_UP_CHECK`, `LD_GEAR_DOWN_CHECK`), read synthetic `FO_GEAR_UP`/`FO_GEAR_DOWN` from `Pmdg777GearConfirmation`: the CDA lever AND the stock `GEAR LEFT/CENTER/RIGHT POSITION` SimVars (UP = lever up and every leg ≤ 1 %, DOWN = lever down and every leg ≥ 99 % — the System Display Gear page's thresholds), via the shared `GearLightRules` with each leg standing in for its light, NaN while the lever or any leg is unknown. The leg positions reach the evaluator the same way engine N2 does: `FirstOfficerForm`'s 1 Hz timer calls `RequestFOGearPositions()` (777 profile only) and pushes the three `FO_GEAR_*_POS` updates into `AircraftStateEvaluator.SetGearPosition`. The action group's "Gear: UP" (`ATKO_GEAR_UP`) stays on the lever its write step moves, and since the PR #160 second review that write goes out only when SIM ON GROUND reads airborne (`AircraftStateEvaluator.IsDefinitelyAirborne`, read from SimConnect's cache: the CDA has no air/ground field): on the ground or unread, the step and the line are left alone with "Not airborne, so the gear stays down." and the executor refuses `EVT_GEAR_LEVER` UP for every caller, as the MD-11's and the iFly's do. After Takeoff's "Flaps: UP" step and line are left alone the same way ("Not airborne, so the flaps stay where they are.", `FlapsUpLeaveAloneText`): run on the ground they retracted the takeoff flaps on the runway. Only those two: After Landing's flaps up is a ground step, so the executor refuses no flap write. A synthetic of the same kind serves Cockpit Prep's opening check (2026-10-09): `CP_POWER_UP_CHECK` waits on `FO_POWER_UP_OK` (`Pmdg777PowerUpCheck`), 1 when the Preflight lines "Battery switch: ON", "ADIRU switch: ON", "Demand pump selectors: OFF", "Navigation light: ON" and "Landing gear lever: DOWN" all hold on their own fields, 0 when one does not, NaN while any input is unread; the one step completes `PF_BATTERY` and links the other four. Details: docs/pmdg-777.md.
- **777 Cockpit Prep sets FD ON and BOTH A/T ARM switches armed (2026-07-17, user report).** The old flow set FD/AT **OFF** as a "cold preflight state", directly contradicting the PREFLIGHT checklist's "Flight Director switches: ON" — running the flow visibly turned the FDs off. Now `CP_FD_L`/`CP_AT_ARM_L`/`CP_AT_ARM_R`/`CP_FD_R` (physical MCP left-to-right order) match the Boeing preflight procedure, `PF_FD_ON` is Auto-detected on `MCP_FD_Sw_On_0/1`, and the previously-missing `PF_AT_ARM` item Auto-detects `MCP_ATArm_Sw_On_0/1`. Shutdown's `SD_FD_L/R` OFF steps are unchanged. Pinned by `Fo777McpPreflightTests`.
- **FO window auto-loads SimBrief on open (2026-07-17, all aircraft).** `ShowForm` calls `LoadSimBrief()` when no OFP is loaded yet, the SimBrief username is configured, and no fetch is in flight (the load-button-enabled guard) — mirroring the EFB's Shift+E auto-load, so transition altitudes/takeoff flaps/pressurization plan are set without pressing Load SimBrief. Loaded-once semantics: reloads stay manual via the buttons.
- **PMDG inverted / positional params** — read each executor's inline value comments before changing a number: fuel-control levers logical `0=Cutoff/1=Run` map to inverted PMDG param (`1=Cutoff/0=Run`); engine start selector `0=Start/GND, 1=Norm`; **777 gear `0=UP/1=DOWN`** but **737 gear `0=UP/1=OFF/2=DOWN`**; 737 battery is byte **1** (not a phantom byte 2). Position values were audited against each panel's authoritative `ValueDescriptions`. The `SetGearLever` value convention still matters for the 777's **pilot-triggered checklist/flow gear actions** (`0=UP/1=DOWN`); the 737 First Officer's flows and checklists move no gear lever at all (auto-gear, below, uses stock events). **Auto-gear no longer uses `SetGearLever` (2026-07-12):** the universal service commands the absolute stock `GEAR_DOWN` event, which sidesteps the 737 OFF-detent entirely (the old `SetGearLever(1)=OFF` auto-lower bug can't recur). Relatedly, the After Takeoff Checklist's "Landing gear: UP" item no longer reads the lever alone: it reads `FO_GEAR_UP` (`GearConfirmation` — lever not DOWN AND all nine gear lights out, "gear up, lights out"; 2026-09-22), which a lever a pilot moves to OFF by hand still satisfies once the gear is up, and the After Takeoff flow's last step waits for it (see docs/pmdg-737.md).
- **737 ground power state is NOT reliably readable — the GPU checklist items are STATELESS press actions (2026-07-02).** The raw `ELEC_GrdPwrSw` struct bool reads **TRUE even with no GPU at the stand** (live-verified), and even the `FO_GPU_ON` composite (`ELEC_annunGRD_POWER_AVAILABLE && (ELEC_BusPowered_9 || ELEC_BusPowered_10)`) **false-POSITIVES whenever a GPU is plugged in while the APU/engines power the buses** (live-verified at the gate: AVAILABLE lit + ground-svc buses hot on APU power) — both made "Ground power: ON" skip as *"Already set"* / pre-check, so external power never came on. Resolution mirrors the panel's two-button design ("no reliable state signal that distinguishes their source from other AC sources on shared buses"): the checklist "Ground power: ON"/"OFF" items are `ActionManual` (tick = directional press, idempotent on repeats), and the power-up FLOW presses ON unconditionally. `FO_GPU_ON` survives only where its ambiguity is benign: the power-up flow's 10 s post-press wait (announces a timeout when no GPU exists; typical cold-and-dark has no other AC source so the composite is accurate there) and the Before Start ground-power-OFF skip. The **engine generators are read from their GEN OFF BUS lights** (2026-10-12): the raw `ELEC_GenSw_0/1` bool reads ~1 at rest, and #295 removed the locally remembered GEN state (`NotifyLocalSwitchState`), which started Off on every load and missed cockpit clicks and APU GEN trips. `GeneratorBusState` publishes `FO_GEN1_ON_BUS`/`FO_GEN2_ON_BUS`: the light `ELEC_annunGEN_BUS_OFF_x` DARK and the generator's transfer bus (`ELEC_BusPowered_7`/`_8`) powered, so an unpowered aircraft (every light dark) never reads "on", and an APU-fed bus reads "off" (the engine generator's light stays lit). "Generators: ON" (`BT_GEN`, `BTC_GEN`) reads them. `_lastDerivedValues` is guarded by `_derivedLock` (the FO flow threads read it off the UI thread through `GetFieldValue`).
- **A SLOW state field needs its CheckAction to hold open — `ManualTickGrace` cannot cover it (2026-09-03, Fenix APU).** `ChecklistManager` suppresses `RevertToState` while an action is settling plus a fixed 10 s grace, and its own remarks state the rule: *"SLOW actions are covered by ActionSettling, not by inflating this constant."* The Fenix `BS_APU`/`AL_APU` items detect on the START pushbutton's AVAIL legend, `I_OH_ELEC_APU_START_U` (`FenixActionExecutor.ApuAvailField`; this account first said `_L`, which was the wrong legend and is corrected by the measurement at the end of this item), which lights only once the APU reaches ~95% N, roughly 45 s after START — while `FenixActionExecutor.StartApuAsync` pressed MASTER, dwelled 3 s, pulsed START and returned. That is ~13 s of protection against a ~45 s condition, so a hand-tick un-ticked itself, `ItemActionFailed` fired, and the pilot heard *"Unable to complete: APU: ON and available"* over an APU starting perfectly — then watched it silently re-tick half a minute later. Reported live as "we get the unable-to-complete message despite things working as expected". `StartApuAsync` now polls the lamp for up to `ApuAvailTimeoutMs` (180 s — deliberately the SAME budget as the Before Start flow's `WaitForField`, so the two paths give up at the same point), which puts the whole spool-up inside `ActionSettling`. The failure path is unchanged and now truthful: on timeout the action returns, the grace expires, and the item reverts with the same message. The dispatch gate is released between writes (`DispatchAsync`/`PulseAsync` each acquire and release), so the wait never blocks `WaitForDispatchDrainAsync`, and the FLOW is untouched — it never called `StartApuAsync`. ⚠️ **The FLOW never had this bug**; the asymmetry between a flow that waits in its own step and a hand-tick that does not IS the bug, and it is the shape to look for on any future item whose state field is a lamp rather than a switch. ⚠️ The Fenix was the first profile in this position, and since 2026-10-06 the FBW A32NX and the Headwind A330 share it: their `BS_APU`/`AL_APU` detect `A32NX_OVHD_APU_START_PB_IS_AVAILABLE` (their executors' own `ApuAvailField`), and their own `StartApuAsync` holds the tick open to the same 180 s `ApuAvailTimeoutMs`. The FBW A380 still detects `A32NX_OVHD_APU_MASTER_SW_PB_IS_ON`, an instant switch position. ⚠️ Since 2026-10-19 the PMDG 737 and the iFly detect a running APU (`ApuOnField`), no longer the selector, and the iFly showed the same bug at once (2026-10-20, After Landing, ticked by hand): its line turns true when the blue APU GEN OFF BUS light comes on, measured 60 s after START, while its `StartApuAsync` returned at START. It now holds the tick open to `ApuOnLineTimeoutMs` (120 s, the budget of its flows' own waits), pinned by `IFly737ApuOnLineWaitTests`. The PMDG 737 showed it the same day (owner, 2026-10-20: "Unable to complete" about 10 s after a hand-tick, over an APU starting normally): its line turns true at an APU EGT of 100, while its `StartApuAsync` returned at START. It now holds the tick open to its own `ApuOnLineTimeoutMs` (120 s, the budget of After Landing's `AL_APU_RUNNING`), pinned by `Pmdg737ApuOnLineWaitTests`. Measured the same evening (ground, cold APU): the EGT went from 19 to 357 between 23 and 28 s after START. Do not "harmonize" a lamp profile onto the master switch: gating on AVAIL before external power is dropped is the whole point of the item. On all three lamp profiles the flows complete the line from their AVAIL wait, never from the APU master write, so an APU that never becomes available is never ticked or latched by a flow. `A380NdKnobAndFenixApuTests` pins the executor's lamp and budget against the checklist item and the flow step so the two can never drift. MEASURED live 2026-09-04 (Fenix A319, cold APU started in flight, both legends polled throughout): at the START press `_L` goes 1 and `_U` stays 0; when the APU becomes available ~50 s later they EXCHANGE and stay that way — `_U` 1, `_L` 0. So `I_OH_ELEC_APU_START_L` is the TRANSIENT ON legend and **`I_OH_ELEC_APU_START_U` is the PERSISTENT AVAIL legend**, which is what every “is the APU available” read uses — through the single `FenixActionExecutor.ApuAvailField`, never a repeated literal. ⚠️ That is REVERSED against the real A320 (upper = ON, lower = AVAIL) AND against the Fenix’s own APU MASTER pushbutton, measured in the same session as `_U` = FAULT dark / `_L` = ON lit, matching the real jet exactly — so the suffixes look trustworthy right up until this button. Both readings have now shipped once each on reasoning alone (`_U` originally and per the 2026-07-06 audit, `_L` from 2026-08-26), each reproducing the other’s bug, because nobody had read either lamp in the sim; the 2026-08-26 swap’s supporting argument — “matches this repo’s own panel control” — was circular, that control’s `_L` coming from an April blanket flip of 17 unrelated controls under “Airbus upper = fault, lower = status”, a rule that does not even apply to a START pushbutton (it has no FAULT legend). The rule that survives: **on the Fenix a legend’s meaning is NEVER inferred — not from its suffix, not from the real aircraft, not from a sibling pushbutton — it is read in the sim.** Re-read on Fenix v3 (2026-10-22, IAE A321, an engine-start session): the START `_L` light lit through the start, then `_U` lit and `_L` went out at AVAIL, so `_U` is AVAIL on v3 as on v2. The old warning that the convention “is REVERSED on EXT PWR” named the wrong button and had no source. Pinned by `FoPr160ProcedureFixTests` (which now forbids the `_L` literal in both Fenix FO definition files) and `FenixApuAvailWaitTests`.
- **737 FO state groups are ALL `RevertToState` — do NOT reintroduce `StayComplete` (2026-07-02).** StayComplete latched items checked whenever the target state coincidentally matched an EARLIER phase (isolation valve AUTO at cold-and-dark, "APU: OFF" before it was ever started, the whole Shutdown/Secure set at session start) and then showed complete while the switch was NOT in the stated position — the reported "falsely checked, fixes itself on untick+retick" bug. Two supports make RevertToState safe: (a) `AircraftStateEvaluator.GetValue` returns **NaN for every CDA field until `IsReady`** (pre-snapshot zeros used to false-match every OFF condition; ChecklistManager treats NaN as indeterminate — no tick, no revert), and (b) the shared `ChecklistManager` grants a **~10 s manual-tick grace** (`ChecklistItem.LastManualCheckUtc`) so a fresh tick isn't reverted while its frame-spaced writes land.
- **737 executor write pacing is GLOBAL (2026-07-02).** `DispatchCoreAsync` paces EVERY write `CdaWriteSpacingMs` from the previous one (`_lastWriteUtc`, inside `_dispatchGate`), so two back-to-back single `Fire()` calls in one CheckAction lambda (e.g. "start switches: CONT" firing both selectors) can no longer share a frame and coalesce. `MultiAsync`/`FireSpacedAsync` no longer carry their own inter-write delays — the pacing is the single mechanism; don't add per-call `Task.Delay`s back.
- **Flap-lever events are SDK mouse-click events (2026-07-02): the per-detent `EVT_CONTROL_STAND_FLAPS_LEVER_*` events commit ONLY with `MOUSE_FLAG_LEFTSINGLE`** — a bare CDA param=1 is silently ignored (the 777 panel's proven `FCTL_Flaps` convention). Both FO executors' `SetFlapsPosition` and the flows' flap steps dispatch the mouse flag (737 via `Dispatch.MouseFlag` table entries) — the executor plumbing stays. **The PMDG auto-flap SCHEDULE that consumed it was REMOVED 2026-07-08 (user decision — never reintroduce a 737/777 flap schedule):** the per-leg V2/VREF caching (`CaptureVSpeeds`) and the level-segment extend/retract scheduling no longer exist in either PMDG `FOAutoManager` (`AutoFlapsEnabled` is stored but inert, the Fenix pattern); the pilot moves flaps, and the After Takeoff / After Landing flows carry the pilot-triggered lever steps. The "Auto-manage flaps" checkbox is labeled and acts **FBW A380 and A32NX only** (`FbwA380FOAutoManager`'s speed-tape schedule is unaffected).
- **FO AP engagement height is the user setting `FOAutoApEngageAltitudeAgl` (default 350 ft AGL, one global value, 2026-07-08)** — read by `UniversalAutomationService` (2026-07-12; formerly `FOAutoManager.CheckAp`, now removed), which engages once climbing through it (aircraft-routed — see the CMD-A gotcha above) and speaks the **effective** height, i.e. the configured number raised to the aircraft's own `MinimumAutopilotEngageAltitudeAgl` floor where it has one. The **737's LNAV/VNAV push height (400 ft AGL) is deliberately FIXED** (Boeing SOP), independent of the configurable AP height, stays in `PMDG737/FOAutoManager.CheckLnavVnav` (FO-window-driven, gated on `FOAutoApEnabled`), and each push is annunciator-guarded (`MCP_annunLNAV`/`MCP_annunVNAV` definitively unlit; NaN = unknown = skip — the pushes are toggles and a blind press while armed would disengage). The **BlueBird 757 pushes at the same fixed height** (`BBS757/Bbs757FoAutoManager`, gated on `FOAutoApEnabled`, FO-window-driven): `LnavVnavPushHeight.Feet`, `Armed` and `ShouldBurnLatch` are the 737s' own, reused from the `PMDG737` namespace, so the push fires only on a climb the manager watched from the ground or from below 400 ft, and the leg's one attempt is spent only by a push or by both lights read. Each press (`Bbs757FoActionExecutor.PushMcpAsync`) reads its MCP light fresh, presses only over a light read OUT, then watches the light for up to 3 s. Its words are queued and say only what a press did ([B757-63]): "400 feet. LNAV and VNAV on.", "400 feet. LNAV on. VNAV did not come on."; a light found lit or unread is not pressed and not mentioned, and "on" is used, never "engaged", because a lit light is armed or engaged.
- **Flow pacing is deliberately slow (2026-07-08, user request):** `FlowManager` enforces a 2 s minimum between steps (`InterStepPauseMs`), INCLUDING after "Already set" and, since 2026-10-18, after every "Skipping" (a Skip-policy failure once went straight on to the next step's words and write) — do not remove or shrink it as an optimization; it is announcement pacing for a screen-reader pilot, layered on top of (never replacing) the executors' CDA write spacing.
- **"Speak flow progress" is a user setting (2026-10-19, user request):** `UserSettings.FOSpeakFlowProgress` (default ON, Settings → First Officer) → `FlowManager.SpeakProgress`, seeded in the FO form ctor and pushed by `ApplySettings()`, read at each line so a change applies mid-flow. Off, ONLY the step-by-step lines go quiet (`FlowManager.AnnounceProgress`): the step's own words, "Already set: …", "Waiting for: …" and "Waiting N seconds: …", plus the iFly's "Waiting for engine N bowed rotor motoring to finish." (the FlowManager hands its executor the setting, `IFoActionExecutor.AttachFlowProgressSpeech`). What needs the pilot always speaks: "flow started", Captain actions, every "Skipping" and leave-alone reason, "Timed out waiting for", "Sim not connected", "flow stopped. Unable to complete", "flow complete" and "flow cancelled", Pause/Resume/Stop answers, the Fenix T.O CONFIG verdict and the iFly's "Altimeter standard did not set." The 2 s pause (FO-5) stays. Off, the Steps list highlight also stops following the running step: with focus there, each moved selection was read out and cut off the screen reader. Why: a pilot reading something else during a flow heard a line every 2 s and had it broken up. The Flows tab once had an unwired "Speak flow progress" checkbox (removed 2026-09-25). Pinned by `FlowManagerQuietProgressTests` (FO-26).
- **Stop is answered at once (2026-10-18, PR #160 second review).** A Stop lands at the run's next token-aware wait, but an executor step takes none: it is atomic (the PMDG weather radar test runs about 25 s and always restores the radar), so a Stop pressed during one was silent until the step returned. `FlowManager.IsInExecutorStep` and `IsStopping` let the window answer the press: "Stopping after the current step: {step}", said again on a second press, and Start says "The last flow is still stopping. Start again when it has stopped." until the run has unwound. The executor is handed the run's stop token (`IFoActionExecutor.ExecuteStepAsync(step, stop)`; the default ignores it, the MD-11's engine light-up watch and the iFly's engine-start waits end on it), and the cancellation exit awaits `IFoActionExecutor.OnFlowStoppedAsync` before "flow cancelled", so an executor can put back what a flow must never be left between (the MD-11 pushes a pulled START switch back in). A Stop-policy failure ends the run part-way too: it cancels the run's token and awaits the same clean-up before "flow stopped. Unable to complete" (a skipped fuel step and a timed-out wait after it once left the MD-11's START pulled with the fuel off). The FlowManager also hands its executor its Pause (`IFoActionExecutor.AttachFlowPause`): a step that waits inside the executor (the iFly's engine-start waits) holds on it and does not count the time paused, where a Pause past the wait's limit once stopped the flow under "Paused". The window's close releases every press the executor holds at once (`IFoActionExecutor.ReleaseHeldPresses`, before it detaches the executor), so an app exit inside a held test no longer leaves it held after MainForm disconnects. Pinned by `FlowManagerCancelAndVerifyTests` and `FoHeldPressReleaseTests`.
- **Landing autobrake is a CAPTAIN item on ALL FOUR aircraft (2026-07-08, user decision):** no descent/approach flow step or checklist action may SET the autobrake — the 777 Descent `SetAutobrake(6)` write and the Fenix Descent MED pulse were converted to Captain/Reminder items whose text names the app's panel location (777: Forward Panel → Brakes → Autobrake Selector; 737: Forward Panel → Autobrake; Fenix: Main Instrument Panel → Auto Brakes; A380: Instrument → Autobrake) with NO suggested setting. RTO arming before takeoff and autobrake OFF after takeoff/landing STAY automated.
- **Checklists tab button order (2026-07-08 order, Toggle Item removed 2026-07-11):** Run Related Flow → Reset Section → Reset All → Load SimBrief — keep flow start ahead of the reset buttons. The Toggle Item button was removed as redundant (Space / the checkbox itself toggles the selected item); don't re-add it.
- **Group-completion latch (2026-07-11), with a per-item exemption for undelivered steps (2026-08-25):** `ChecklistManager` freezes a group's RevertToState un-ticking once the group reaches 100% complete AND `ChecklistGroup.HasParticipation` is set (a user manual tick or a flow `MarkComplete` touched it) — a completed checklist is a historical record of its phase, not a live mirror, so later flows moving the same switches (After Takeoff disarming the spoilers armed in After Start, etc.) no longer un-tick finished checklists. Coincidental auto-ticks alone never latch (that would be the group-shaped StayComplete false-latch: e.g. Fenix After Takeoff is all-auto and can coincidentally complete at cold-and-dark — it must stay a live mirror until a flow/user works it). Arming is DEFERRED while any item is inside its action-settling / manual-tick grace window, so a failed group-final tick (switch never moves) still reverts — surfaces — instead of being frozen; don't move `TryLatch` back into `ToggleItem`'s checked branch. `ResetGroup`/`ResetAll` clear both flags; a manual untick clears the latch. Do NOT replace this GROUP latch with item-level StayComplete or an unconditional 100% latch — that warning is about the group as a whole and is a DIFFERENT thing from the per-item exemption below: `MarkGroupComplete`'s group latch stays UNCONDITIONAL even when its `excludeItemIds` names a step the flow could not deliver (the completed steps are still a flight-long historical record), and the one undelivered item is exempted individually via `ChecklistItem.ExemptFromCompletionLatch` so it alone keeps mirroring live state — every other item in the group still gets the full historical-record protection above.
  The exemption is set (in `MarkGroupComplete`'s excluded branch) whenever the flow did not itself deliver the item — it is un-checked, OR it is checked only because the pilot hand-ticked it (`AwaitingActionConfirmation` still set) while reacting to the "Skipping: ..." announcement before the flow finished, OR it is ticked but its own live state now reads definitively FALSE — never NaN — a stale tick, above all a GO-AROUND re-running the Landing flow before gear down, where the first approach's `MarkGroupComplete` already latched the gear line ticked. Its clear — a real delivery via `MarkComplete` or the non-excluded branch of `MarkGroupComplete`, or the live state agreeing in `EvaluateAutoDetection` — must be UNCONDITIONAL, never gated on `!item.IsChecked`: a hand-tick checks the item without clearing the exemption (a tick alone isn't evidence the switch moved), so gating the clear behind "not yet checked" leaves an item that later succeeds — via a real re-delivery or the state simply agreeing — permanently exempt, un-ticking itself every time the switch later moves even though it did exactly what was asked. It is deliberately NOT cleared by the manual tick itself.
  When an exempted item's `RevertToState` un-tick fires while it was still `AwaitingActionConfirmation`, `ChecklistManager` raises `ItemActionFailed` and the form speaks `"Unable to complete: {label}"` — the only channel that reaches a blind pilot who has navigated away from the checklist tree, where the correction is otherwise silent and visual-only. This fires the same way inside a latched group (for the one exempted item) as outside one; an ordinary revert (the pilot moved the switch back themselves, `AwaitingActionConfirmation` never set) stays silent either way.
- **Go-around latch hole closed (2026-09-22).** A ticked, excluded item is now exempted from `MarkGroupComplete`'s latch when its own live state reads definitively FALSE, not only when unchecked/`AwaitingActionConfirmation` — the go-around case: the first approach's Landing flow latches a gear line ticked, and a re-run before gear down (excluded, timed out) now lets the next `EvaluateAutoDetection()` un-tick it. NaN (unknown) never exempts — only a definite false.
- **Pause now reaches a flow's final wait and its completion (2026-09-22).** `FlowManager` previously checked Pause only at the top of the step loop, so pausing during the last `WaitForCondition` step (e.g. the 737/iFly gear checks) was announced but ignored — paused time still counted toward `TimeoutSeconds` and the flow still completed and latched while the window showed Paused. The shared pause-wait helper (`WaitWhilePausedAsync`) now also runs on every `WaitForCondition` iteration, before the condition is read, and once more immediately before `FlowCompleted?.Invoke`. Since 2026-10-18 the wait reads at 0, 1, … `TimeoutSeconds` seconds, its last read AT the timeout after its own pause check: ending on the count after the last 1 s delay, a Pause pressed in the final second still timed the wait out, and a condition that came true in it was reported as timed out. `WaitSeconds` dwells and `SetSwitchMultiple` writes honour Pause only at the next step boundary, so a pilot can hear "paused" and then hear a dwell finish; paused time changes no outcome there, because there is no timeout and no exclusion.
- **Start Flow re-enables the moment a flow ends (2026-09-22).** `OnFlowCompleted`/`OnFlowCancelled`/`OnFlowFailed` fire while `FlowManager.IsRunning` is still true (the run task hasn't unwound yet), so the bare `UpdateFlowButtonStates()` call left "Start Flow" disabled until the pilot changed the flow selection. All three now pass `UpdateFlowButtonStates(runningOverride: false)`.
- **Checklist tree checkboxes are custom state images — NEVER `TreeView.CheckBoxes = true` (2026-07-16 fix, supersedes the 2026-07-11/12 hidden-checkbox rounds).** The tree sets `NativeAccessibleTreeView.CheckboxStateImages = true` (a private native `TVSIL_STATE` image list laid out like the system checkbox list: 0=none, 1=unchecked, 2=checked, theme-drawn, DPI-scaled) and registers each tickable leaf with `ShowCheckBox(node)` after adding it in `BeforeExpand`; headers/separators are registered with `HideCheckBox` (now mostly a WndProc-interceptor guard — nothing stamps state images on them unsolicited without TVS_CHECKBOXES). **Why: in a TVS_CHECKBOXES tree, any item that is currently selected or was ever expanded reports MSAA role CHECKBUTTON to NVDA even with its state image forced to 0** (probe-verified 2026-07-16: `accRole`=CHECKBUTTON while `TVM_GETITEMSTATE` said state image 0; two independent layers — the managed `TreeNodeAccessibleObject` hardcodes `Role => CheckBoxes ? CheckButton : OutlineItem`, and the native serving misreports selected/expanded-once items even with WinForms' WM_GETOBJECT bypassed). Since the focused item is by definition selected, every group header the user landed on announced "check box not checked" — the 2026-07-12 state-image interception could never fix that role. Without the style, NVDA derives checkable/checked purely from the state image (`(TVM_GETITEMSTATE >> 12) & 3` — its sysTreeView32 overlay), so headers (state image 0) are plain collapsible tree items and leaves announce "checked/not checked" (the installer-feature-tree pattern). `TreeNode.Checked` still writes state image 1/2 natively with CheckBoxes=false (verified in the .NET 10 WinForms source), so Space toggling, the Before/AfterCheck events, and programmatic `child.Checked` writes all keep working; `ShowCheckBox` re-applies leaf state images after handle recreation (Realize does NOT restore them without TVS_CHECKBOXES). Mouse users toggle via `ChecklistTree_NodeMouseClick` (hit-test on the state image — the native control no longer self-toggles without the style). Never set `.Checked` programmatically on a header/separator (it would stamp a checkbox image; the WndProc interceptor guards registered nodes against exactly that). The "Loading..." placeholder is deliberately registered with NEITHER (it is removed on first expand; registering its handle would risk suppressing a real leaf's state image once comctl32 reuses the freed HTREEITEM). Space is still swallowed on non-tickable nodes in `ChecklistTree_KeyDown`, and `ChecklistTree_AfterCheck` self-heals by re-hiding. The Fenix `Info` builder is `ManualCompletionAllowed = false`.
- **10 k landing-light switching is a user setting (2026-07-11):** `UserSettings.FOAutoLights10kEnabled` (default ON) → `IFoPhaseMonitor.AutoLights10kEnabled`, seeded in the FO form ctor and pushed by `ApplySettings()`. It gates ONLY the `Check10kCrossing` actions/announcements in all four monitors — the crossing latch keeps tracking while disabled (so re-enabling mid-flight can't fire a stale crossing), and the transition-altitude baro pushes + the 18,000 ft no-transition reminder are never gated.
- **Checklist trim (2026-07-11, user request):** visual/briefing items were removed from the Before Takeoff / Descent / Approach / Landing groups on all four aircraft (flight-control-check, briefings, ECAM-review items, cabin-advised and runway-confirmed readbacks; the 737 "green light"/"three green" labels reworded to remove visual references). Don't re-add visual-verification items a blind pilot can't perform; the Fenix "— Below the line —" separators stay, checkbox-free. The 777's read-backs are the exception since 2026-10-09: they follow PMDG's checklist pages line for line (FOB-4), so the Descent Checklist has PMDG's "Notes" and "Approach Briefing" lines again, as Reminders the pilot ticks.
- **A380 FO tracks the PR #139 faithful-switch rework (2026-07-09):** the A380 def's `SEATBELT_SIGN` key is now the 3-position SWITCH `XMLVAR_SWITCH_OVHD_INTLT_SEATBELT_Position` (**0=On / 1=Auto / 2=Off** — writing 1 selects AUTO, not ON), and the old on/off `LIGHT_TAXI_OVHD` key was REPLACED by the 3-position `NOSE_LIGHT` selector (`LIGHTING_LANDING_1`: **0=T.O. / 1=Taxi / 2=Off**). FO conventions: every "Seatbelt signs: ON" step writes switch position **0** and every skip/detect/wait condition keys on the separate sign readout **`SEATBELT_SIGN_LIGHT`** (stock `CABIN SEATBELTS ALERT SWITCH` 0/1) so AUTO-with-sign-lit also counts; Parking writes position **2**. Nose-light steps write `NOSE_LIGHT` (After Start / After Takeoff / After Landing → 1 Taxi, Parking → 2 Off); Lineup's "Landing and nose lights: ON" is now TWO writes — `LIGHT_LANDING` 1 (wing LDG LT, indexed `LIGHT LANDING:2`) plus `NOSE_LIGHT` 0 (T.O.) — because the indexed landing-light fix means the wing switch no longer drives the nose beam. The phase monitor's 10 k crossing mirrors this (`SetNoseLight(2)` above / `SetNoseLight(0)` below; `SetTaxiLight` is gone). `FD_1_CTL`/`FD_2_CTL` and `WING_ANTI_ICE_OVHD` kept their keys (backing vars corrected inside the def) — no FO change was needed for them then (⚠️ `FD_1_CTL`/`FD_2_CTL` were later retired — see "A380 FO tracks FBW #10855" below). Never revert a seatbelt write to `Set("SEATBELT_SIGN", 1)` ("on" in the old encoding, AUTO in the new) and never detect seatbelts on the switch position — the checklist would false-negative under AUTO.
- **A380 FO refinements (2026-07-12):** (1) the five **ECAM-page** items are now REAL writes of `A32NX_ECAM_SD_CURRENT_PAGE_INDEX` (door=5, APU=1, engine=0, F/Ctl=11; the index sticks — live-verified) instead of Captain reminders — a manual SD page overrides Airbus auto-page until the next auto event, acceptable for the checklist's explicit callout. (2) **Cockpit lights** are wired to the annunciator + integral light knobs (`A380X_OVHD_ANN_LT_POSITION` + `A32NX_OVHD_INTLT_ANN`, 0=Test/1=Bright/2=Dim): prep + parking = Bright (1), After Start = Dim (2). SOP is "as required"; these are the only L:var-settable cockpit lights on this build (dome/flood/pedestal knobs are not) — `CP_INSTRBRT` stays a reminder (no instrument-brightness L:var). (3) The **Climb** phase (flow + checklist group) was DELETED — its autobrake-disarm moved into **After Takeoff** (`AT_AUTOBRAKE`) and the seatbelt item dropped. (4) **Cabin-crew notify** added: `LU_CABIN` (Lineup flow + action group) and `AP_CABIN` (Approach action group), both firing the verified `A380X_MSFSBA_SIGNAL_CABIN_READY` (pulses `PUSH_OVHD_CALLS_ALL`); `LINEUP_CL`'s `LUC_CABINCREW` was a read-back reminder until the 2026-10-09 ECL rebuild (FOA-9); `AP_CABIN` has had a flow step since. Transponder/TCAS items were already Captain reminders (MFD-driven) — unchanged.
- **Cabin-crew notify is cross-aircraft (2026-07-12):** advise the cabin before takeoff AND before landing, mirroring the Fenix (`LU_CABIN` — `BT_CABIN` until 2026-10-09, when the Before Takeoff flow became Taxi and Line-up, then `TX_CABIN` in Taxi until 2026-10-19, when the owner moved it to Line-up — and `AP_CABIN`, `CabinCall("S_OH_CALLS_ALL")`). 737: new `AircraftActionExecutor.CabinCall()` fires `EVT_OH_ATTND_CALL_SWITCH` (the overhead ATTEND pushbutton, CDA param-1 momentary chime, live-verified in the def's Calls panel) — added as `BTKO_CABIN` (Before Takeoff flow + group) and `AP_CABIN` (Approach flow + group). A380 as above. **777: NO cabin-crew item** — the PMDG 777 SDK has no cabin/attendant chime button (its CALL panel is ground/crew-rest/supernumerary/cargo only; the cabin is reached via an interphone code, not a single button), so cabin-notify is deliberately absent on the 777 (user decision) — do not add a reminder.
- **A380 FO tracks FBW #10855 (2026-09-25, ported when #251 reached this branch):** two cockpit-prep items had to move with the aircraft. (1) **Flight directors** are ONE FCU pushbutton now (`A380FlightDirector`): `CP_FD` sets `A380FlightDirector.StateKey` (`A32NX_FCU_FD_LIGHT_ON`) to 1 ONCE and detects on that light; the definition presses `A32NX.FCU_FD_PUSH` only when the pick differs, and the flow step also skips as "Already set" when the light is lit. The per-side `FD_1_CTL`/`FD_2_CTL` it used to write 200 ms apart are gone from the definition — and a write to an unregistered key falls through to `SetLVar`, which creates a bogus L:var and REPORTS SUCCESS, so the step would have announced done with the flight directors off. (2) The **baro unit** is the EFIS-CP's own `A32NX_FCU_EFIS_{L,R}_BARO_IS_INHG`, whose polarity is the OPPOSITE of the dead `XMLVAR_Baro_Selector_HPA_{1,2}` — 1 is inHg, so `CP_BARO` writes and detects **0** for hectopascals; keeping the old 1 would set every pilot to inches. Pinned by `FoA380Fbw10855PortTests`; the class of bug by `FbwA380FoKeyRegistrationTests`, which fails any A380 FO read or write, and any A32NX or A330 FO read, of a key the definition does not register (the dead-name scan cannot see a key MSFSBA itself retires).
- **A32NX seat-belt sign now moves from flows and checklists (2026-09-29).** The Before Start, Descent and Shutdown flow steps (`BS_SEATBELTS`, `DC_SEATBELTS`, `SD_SEATBELTS_OFF`) and their three checklist actions wrote the stock TOGGLE EVENT `CABIN_SEATBELTS_ALERT_SWITCH_TOGGLE` as a varKey. `FlyByWireA320Definition.HandleUIVariableSet` has no branch for it, so since the unclaimed-Event refusal the executor refused it: the flow said "Skipping: Seatbelt signs: ON" and the checklist item never ticked, while the panel control (which sends the stock event itself) worked. It is the fifth instance of the dead-write shape, found by `FoFbwUnclaimedEventKeyTests` on the day it was written and parked in `KnownUnclaimedWrites` until now. The fix is the Headwind A330's shape: the flows write the `SEATBELT_SIGN` pseudo-key (`FbwA320ActionExecutor.SeatbeltSignKey`, target 1 = ON, 0 = OFF), the checklists call `SetSeatbeltSign(bool)`, and the executor's dispatch switch routes the key to a GUARDED set that fires the toggle only when `CABIN SEATBELTS ALERT SWITCH` (0=Off/1=On) differs from the target (`SeatbeltToggleNeeded`; an unknown reading counts as differing, the phase monitor's original behaviour). A bare toggle would not be a fix: the steps mean 1 = ON and 0 = OFF, and toggling an already-lit sign switches it off. `SetSeatbeltSign` now goes through `DispatchAsync`, so the phase monitor's write is serialized and paced with every other FO write. The A32NX needs no position write first (2-position, no AUTO — unlike the A339X). With both profiles writing `SEATBELT_SIGN`, the three seat-belt steps left `HwA330ParityTests.KnownFlowStepActionDivergences`. Pinned by `FbwA320SeatbeltSignWriteTests`. The Approach flow's `AP_SEATBELTS` step and line (2026-10-09) take the same route on the A32NX and A330, pinned by the same test and `HwA330DivergenceTests`.
- **737 checklist engine start is PILOT-PACED (2026-07-02, user request — 777 convention; supersedes the short-lived monolithic `StartEngineAsync` tick).** The ENGINE_START group has separate items per engine: "start switch: GRD" (`ActionManual` — the GRD detent is solenoid-held and springs back at starter cutout, so no state condition), "start lever: IDLE (at 25 percent N2)" (`Auto` on the derived `ENG_StartLever_n` field, 1=RUN from the fuel-valve annunciator — a lever moved in the cockpit/panels auto-ticks too; ticking fires `SetFuelControl{1,2}(1)`). The "running" verification row (`Auto` on `FO_ENGn_N2` ≥ `EngineRunningN2`) was removed 2026-08-16 (user request), from both the 737 and iFly MAX8 groups — the pilot times the fuel introduction and judges the start themselves. The monolithic tick was removed because its background N2 wait was SILENT on the checklist path (no announcer) — it felt frozen after the starter moved. The Engine Start FLOW remains the automated path: skip-if-on "APU bleed: ON" insurance, a 15 s **start-valve-OPEN wait (`FailurePolicy.Stop`) right after each GRD**, and the fuel introduction after a fixed motoring time — a starter that never engages aborts fast and clearly. (⚠️ CORRECTED 2026-09-28: this used to read "the N2-gated fuel introduction (`EngStartFuelN2` = 20, const on the evaluator)". That gate is gone on the PMDG 737: the NG3 writes the stock N2 only from light-off, so the wait never passed and stopped every start. It is now `PMDG737FlowDefinitions.EngStartMotorSeconds`, a fixed 15 s from the start-valve wait passing — see the "737 engine-start detection needs real N2" bullet. The iFly MAX8 still gates on N2.) **Neither shutdown flow waits for spool-down after cutoff** (777's fixed 60 s pause + the 737's instant-no-op start-valve wait both removed — nothing downstream needs the engines stopped). Recall is actionable: `PressRecall()` fires `EVT_SYSTEM_ANNUNCIATOR_PANEL_LEFT` via the momentary-toggle pair (Before Taxi + Descent groups); the readback `*_CL` "Recall: checked" items stay reminders (action-free invariant).
- **APU-start gating (2026-07-06, all four aircraft): Before Start never drops ground power until the aircraft's REAL "APU available" signal, and a timeout ABORTS the flow (Stop) with ground power connected.** Signals: 777 = the SDK `APURunning` bool (the SD's field — `ELEC_APU_Selector` reads 1 immediately after the ON command and proves nothing; the old fixed 90 s wait is gone); 737 = selector spring-back (starter cutout, Stop) THEN the blue `ELEC_annunAPU_GEN_OFF_BUS` annunciator (generator actually available — cutout happens while the APU is still spooling) before the GEN transfer buttons; Fenix = the `I_OH_ELEC_APU_START_U` AVAIL light (now Stop) — `_U` is correct, confirmed by live measurement 2026-09-04 after a 2026-08-26 swap to `_L` and back; read it through `FenixActionExecutor.ApuAvailField`; A380 = master → dwell → **START PB press** (`A32NX_OVHD_APU_START_PB_IS_ON` — master alone never starts the FBW APU; the old flow left it master-only and dropped EXT PWR onto batteries) → `A32NX_OVHD_APU_START_PB_IS_AVAILABLE` wait → defensive START release (no evidence FBW auto-clears the latched PB). The 737 generator wait is deliberately Skip (light-off is ambiguous with "already on the buses" on a re-run — do NOT add a running-and-light-off SkipCondition; that is exactly the normal just-past-cutout state) and its budget is **120 s, measured, not the 30 s it shipped with**: live on the NG3 (2026-09-28, warm APU) the blue light came on 25-40 s after the selector sprang back, and the flow only starts counting once its own 1 s poll has seen the spring-back, so a healthy start sat on the old line and the pilot heard "Timed out waiting for the APU generator" — after which the Skip policy pressed the transfer buttons to no effect and DROPPED GROUND POWER with nothing else on the buses. That second half is closed structurally: `BS_APUGEN` and `BS_GPU_OFF` carry `FlowStep.RequiresStepId = "BS_APU_GEN_AVAIL"`, a generic FlowManager dependency (a step whose named predecessor was skipped in the same run is skipped too, speaking `RequiresStepSkipText` — "…so ground power stays connected." — with its checklist lines kept out of the latch). The state cannot carry that dependency (the light is off both before the generator is up and after a completed transfer), only the wait's own outcome can. Pinned by `Pmdg737ApuGeneratorGateTests`. After Landing APU waits are Skip by design (engines running, no hazard). 737 `IsApuRunning()` is EGT-based (`ApuRunningEgt`, tunable) — the selector position only proves where the switch is.
- **Preflight fire / warning tests are HELD self-completing tests on all four aircraft (2026-07-12, Fenix parity).** Pseudo-keys intercepted in each `ExecuteStepAsync` (Fenix `FIRE_TEST_*` precedent); flow steps tick their `ActionManual`/`Actionable` checklist items via `CompletesChecklistItemId` (no persistent "test performed" state exists — do NOT convert them to Auto items). 737 (live-probed): `EVT_FIRE_DETECTION_TEST_SWITCH` CDA position write HOLDS the spring switch (0=FAULT/INOP, 1=neutral, 2=OVHT/FIRE — write 2, hold `FireTestHoldMs` 2 s, write 1; the release write is mandatory, nothing auto-releases), and the stall/Mach-IAS warning-test buttons are transmit-only (`SendPMDGEventViaTransmitWithTarget` LEFTSINGLE → hold 3.5 s/1.5 s → LEFTRELEASE; no CDA state, no CDA actuation — audio is the only feedback). 777: `EVT_OH_FIRE_OVHT_TEST` uses the same transmit press/hold/release (3 s) — NEVER a CDA 1→0 pair; 777 CDA param 0 is a press, not a release. A380: `FireTestAsync` writes `A32NX_OVHD_FIRE_TEST_PB_IS_PRESSED` 1 → 3 s → 0 through the def's dedicated branch, whose release write auto-pulses the MASTERAWARN acknowledge — don't bypass `ApplySilent`/`ApplyUIVariable` for it. Hold times are user-tuned constants on each executor.
- **PMDG system self-tests (TCAS / WXR / GPWS) are transmit press/release ONLY — on BOTH aircraft (2026-07-13, live-verified).** The 777's usual CDA param-1 momentary is SILENT for `EVT_TCAS_TEST` (the panel's `XPDR_Test` was a silent no-op until it moved to a dedicated transmit branch in `HandleUIVariableSet`, removed from `_simpleEventMap`); the 737's buttons were probed the same day and driven via the FO executor's existing `WarningTestAsync` held-transmit helper. Pseudo-keys: 737 `GPWS_TEST` (reads `FOGpws737LongTest` at DISPATCH — short = 150 ms quick press, long = 5 s hold of the same `EVT_GPWS_SYS_TEST_BTN`; both variants are always available as panel buttons, the setting only picks the flow/checklist variant so a change needs no window reopen), `TCAS_TEST`, `WXR_TEST`; 777 `TCAS_TEST`, `WXR_TEST` (NO GPWS — the 777 SDK has no self-test button, only inhibit/override switches). The **WXR/PWS test is a managed sequence** because the EFIS WXR overlay is a blind toggle with NO readable state in either SDK and the radar TEST mode LATCHES: overlay on → settle 4 s (1 s was silent) → `EVT_WXR_TEST` (aural "MONITOR RADAR DISPLAY … WINDSHEAR") → wait ~20 s → `EVT_WXR_L_WX` (never leave TEST latched) → overlay off. Assumes the overlay starts OFF; a pre-toggled-ON overlay makes the run silent but the restore keeps state consistent for a re-run. There is no PWS enable option anywhere in the NG3 options/airframe inis — the callout is built in, gated only on the overlay being on. Checklist items are `ActionManualAsync` ticks (no persistent "test performed" state — never convert to Auto). **The three test steps are deliberately SEPARATED in the flow, NOT grouped (2026-07-13, user request), because each test's audio plays for many seconds after the flow's 150 ms press + 2 s inter-step pause moves on** — grouped, TCAS's ~8 s "TEST PASS", the GPWS callouts and the WXR sequence talked over each other. Layout: TCAS test stays with the warning tests (737: after the overspeed tests; 777: after the fire test), and the remaining tests are the LAST flow/checklist steps — the ~15 preflight steps in between give TCAS's callout room to finish. **737 end order is WXR then GPWS (GPWS concluding), and that order matters:** WXR's managed sequence is fully AWAITED (the flow blocks the whole ~30 s incl. the windshear callout, so its audio is done before the next step), whereas GPWS only fires-and-returns with its callouts trailing for up to ~30 s (long variant) AFTER the step — so GPWS must be LAST, with nothing after it to collide with. The 777 has only WXR at the end (no GPWS). `FoSystemTestsStructureTests` pins this ordering; keep them separated and keep GPWS after WXR. The panel buttons on both aircraft (`GPWS_SysTest` short + `GPWS_SysTestLong`, `WXR_Test`, `XPDR_Test`/`XPDR_TcasTest`) fire-and-forget the same held-transmit mechanism (`HeldTransmitAsync`/`WxrTestSequenceAsync` in each def) and add NO app-side announcement — the aircraft audio is the verification. The one exception (PR #160 second review): a second press of the Weather Radar Test (both aircraft) or the 737's GPWS System Test (Long) while one runs is refused aloud ("Still running the weather radar test, please wait." on the 737, "Weather radar test still running, please wait." on the 777), since two interleaved sequences left the test silent; the sequences now stay on the UI thread (no `ConfigureAwait(false)`).

**Verification:** no automated test project (SimConnect-driven UI). Build the SOLUTION x64 (`dotnet build MSFSBlindAssist.sln -c Debug`); behavior is human-verified in the sim. Pure-logic invariants (e.g. the `*_CL` action-free rule) are checked structurally.


## Engine-start SELECTOR items latch on N2 (2026-08-27)

The Boeing ENGINE_START selector items — PMDG 737 / iFly 737 `ES_E1_GRD`, `ES_E2_GRD`, and
PMDG 777 `ES_ENG1_START_SEL`, `ES_ENG2_START_SEL` — auto-tick once the engine is actually
running, off the synthetic `FO_ENG{1,2}_N2` field against each profile's
`EngineRunningN2` (50.0 on all three), latched `RevertBehavior.StayComplete`.

They were `ActionManual` (Actionable, no `StateFieldName`, no `AutoCompleteAllowed`), so
nothing could ever tick them but a hand tick. A pilot who started the engines from the
MSFSBA panel or in the cockpit got three of the five 737 items ticking (packs off, both
start levers) and the group sat permanently at 3/5. **The Airbus profiles were never
affected** — Fenix / A32NX / A380 engine masters and mode selector are persistent switch
positions that auto-detect on any start path.

Two things make this shape mandatory rather than a preference:

- **Not `RevertToState` on the switch position.** The start selector is held by the starter
  solenoid and springs back to OFF/NORM at cutout, so a condition on its own position would
  un-tick itself the moment the start succeeded. That is why the items were action-only in
  the first place — the original comment says so.
- **Not `RevertToState` on N2 either.** A start is a HISTORICAL event. Latched, the tick
  survives N2 falling again at shutdown or on the next leg's secure.

**This is the ONE sanctioned `StayComplete` in these state groups** (owner-approved
2026-08-27) and the reason the blanket rule exists does not apply here. That rule guards
against an item whose target state coincidentally matches an EARLIER phase — packs OFF at
cold-and-dark, APU OFF before it was ever started, the whole Shutdown/Secure set at session
start — latching complete while the switch is not where the item claims. "Engine running"
is false at cold-and-dark and cannot be reached without a start having actually happened,
so there is no coincidental match to latch on.

It is **not** a reintroduction of the separate "Engine 1/2: running" items removed by user
request 2026-08-16 and pinned out by `EngineStartChecklistShapeTests` — no item is added;
N2 is the DETECTION for the existing selector item. Hand-ticking still fires the selector
(`CheckAction` is unchanged), and the start-LEVER / fuel-control items stay `RevertToState`
live-state mirrors — the latch must not spread across the group.

The 777 evaluator needed wiring first: its `SetEngineN2` was a deliberate no-op ("not used
by the 777 evaluator") even though the shared `FirstOfficerForm` feeds it for every profile.
It now stores both values and serves `FO_ENG{1,2}_N2` **ahead of the `CdaReady` gate** —
N2 comes from SimConnect, not the PMDG CDA, so gating it would return NaN for the whole
session whenever the CDA snapshot has not landed, which is precisely when a start happens.
Both start NaN, never 0: before the first push N2 is genuinely unknown, not "engine
stopped", and `ChecklistManager` treats NaN as "skip both auto-tick and revert".

Pinned by `EngineStartSelectorLatchTests`; `IFly737ProfileStructureTests` names the two
latched ids explicitly so a third cannot appear silently.

## Opening the window in flight (2026-10-14)

When MSFSBA or the First Officer window starts with the aircraft already flying, or a flight is
loaded in the air, every checklist from power-up through After Takeoff (action lists and
read-backs, on all ten profiles) is marked complete and latched, as a finished flow latches it,
and the First Officer says "In flight: checklists through After Takeoff marked complete." once,
queued. Descent onwards stay open (owner: "Through After Takeoff"). A takeoff the window watched
changes nothing; Reset Section / Reset All still work. `InFlightStartDetector` decides (flying at
first sight, or 500 ft and 50 kt within 5 s of the first flying-speed sample after the ground), `FoDepartureGroups` holds the
departure and arrival group ids, `FirstOfficerForm` wires them (FO-22).

In-sim check (owner runs): load a flight in cruise and open the First Officer window; hear the
announcement, find the lists through After Takeoff complete and Descent and later open.

## Opening the window: Shift+C (2026-10-17)

Shift+C (output mode) opens the current aircraft's First Officer window, as does File → First
Officer; on an aircraft without one (today the HorizonSim 787) Shift+C says "No checklist for this
aircraft." and the menu item is hidden. `Forms/FirstOfficer/FirstOfficerWindows.cs` holds one row
per First Officer aircraft, keyed on the exact aircraft code (FO-24): `NameFor` gates Shift+C and
the menu item and names it, `Create` builds the window, and MainForm keeps one
`IFirstOfficerWindow`, disposed on every aircraft swap. Shift+C works before the sim connects; the
window re-wires on connect.

Shift+C used to open a plain text checklist (`ChecklistForm`, `Checklists\*.txt`, chosen by
`IAircraftDefinition.ChecklistFileName`). Every aircraft that had one also had a First Officer, so
the owner retired that window, its five files and the property on 2026-10-17.

The first open, by either route, starts the First Officer for the rest of the aircraft session:
its phase and auto managers run whether the window is visible or hidden (Escape hides it), so the
10,000 ft lights and transition altimeters (both on by default) and the in-flight catch-up (FO-22)
apply from then on. Escape or closing the window gives focus back to the window it was opened
from, usually the simulator (`NativeForeground`, which exists because the CLR refuses a P/Invoke in
a generic type).

## Skyward Citation Sovereign+ First Officer (2026-12-07)

An eleventh profile, `FirstOfficer/C680/`, registered in `FirstOfficerWindows` as "Citation Sovereign+ First
Officer". Its rules are FOC-1, FOC-3 to FOC-6 and FOC-8 to FOC-10 (`.claude/rules/first-officer-c680.md`; FOC-2 and FOC-7 retired); the
aircraft itself is [citation680.md](citation680.md). Every flow was run from cold and dark on MSFS 2024 on
2026-12-23 (package 1.0.7).

**The flows are the aircraft's own.** The package ships its checklists as data
(`html_ui/Pages/VCockpit/Instruments/C680/EFB/checklists.json`). The 15 flows are the 15 checklists of its
short normal card, under its titles: Preparation, APU Start, Before Engine Start, After Start, Taxi, Line Up,
Before Takeoff, After Takeoff, Climb, Descent, Approach, Before Landing, After Landing, Parking, Shutdown. One
flow is renamed: Before Engine Start is "Engine Start", since it starts both engines (owner, 2026-12-09). Each
flow's steps are the full normal list for that phase, one control at a time, with the Captain's own steps
called out in their place (FOC-3). The abnormal and emergency lists stay on the tablet (Shift+T).

**The read-backs are BA's own (FOC-8, owner 2026-12-16).** Until then each flow had the vendor's short-card checklist
under it as its read-back (FOC-2, retired); it listed the same actions as the flow, so reading it checked nothing.
Now eleven short challenge and response lists (`C680FoReadbacks`, 47 lines, the other aircraft's size), each read
at a pause after the flows it names, confirm the STATE that matters for the next phase:

| Read-back | Read after | Lines (P: the pilot answers; LV: speaks a value) |
|---|---|---|
| Before Start | Preparation, APU Start | Batteries on, 24 volts minimum (LV volts); Electrical power on line (LV sources); Fuel checked (P, LV total); Throttles idle, RUN/STOP at stop |
| Before Taxi | Engine Start, After Start | Cabin door closed; Engines running; Generators on line; Gust lock released; Flaps set for takeoff (LV); Altimeters set, cross-checked (LV) |
| Before Takeoff | Taxi | Flaps and speedbrakes set for takeoff (LV); Trims set for takeoff (LV); Antiskid on; Thrust reversers stowed |
| Line Up | Line Up, Before Takeoff | Anti-collision lights on; Landing lights on; Pitot static heat on (and no P/S COLD); Transponder ALT, TA/RA (LV) |
| After Takeoff | After Takeoff | Landing gear up; Flaps up; Landing lights off; Pressurization checked (P, LV cabin altitude and rate) |
| Descent | Descent | Landing elevation set (P, LV); Anti-ice as required (P, LV); Cabin signs on; Recognition and taxi lights on |
| Approach | Approach | Altimeters set, cross-checked (LV); Minimums set (LV); Fuel crossfeed off |
| Landing | Before Landing | Landing gear down, three green; Flaps full; Speedbrakes retracted; Landing lights on |
| After Landing | After Landing | Speedbrakes retracted; Flaps up; Trims set for takeoff (LV); Pitot static and wing anti-ice off; Landing and recognition lights off |
| Parking | Parking | Engines stopped; Anti-ice all off; Taxi and recognition lights off; Transponder standby, 0000 (LV) |
| Shutdown | Shutdown | Avionics off; APU off; Emergency lights off; Exterior and NAV lights off; Batteries off |

A line BA reads auto-ticks and mirrors the aircraft live; a pilot line is never auto-ticked. Unlike every other
aircraft, no flow ticks or latches a read-back (`FlowDefinition.LatchesReadbacks` off): a latched read-back would
answer the pilot's lines and freeze the state lines when the flow ends. No Climb read-back: its items run by
themselves (FO-19, `C680TransitionStd`) or in the Climb flow. Every Shutdown read was measured answering with the
batteries off (2026-12-16).

**The First Officer's tests (FOC-9).** Each is one row of its flow that says passed or failed: the circuit breakers (all
in, or the pulled ones by name; MSFS 2024 only, the 2020 model has none), the standby power test (the green light), the voice recorder test (its light), the hydraulic quantity (against the vendor's range, read from
its normal checklist) and the oxygen pressure (said with the vendor table's full pressure; no pass or fail) in
Preparation; the APU fire test (the knob to On, the fire light on then out) and the touchscreen System Tests in APU
Start; the autopilot test in After Start (engaged, the yoke disconnect, the flight directors put back, and the CAS
AP FAIL advisory, which decides: the autopilot engages even when its self-test failed); the pitot heat check (P/S
COLD gone) in Before Takeoff. The System Tests run on the other seat's MFD touchscreen through its agent, each pressed
once and left to end by itself, its result read off the page (FOC-4, owner 2026-12-16; never a second press). Timings were measured on MSFS 2020 on 2026-12-16
(`C680-FINDINGS/fo-checklists-2026-12-16.md`). What stays the Captain's to test: the crew oxygen masks, the APU oil
level, the lights by eye, brakes, steering, flight controls and instruments by hand, the avionics cooling fans.
A test's checklist line is a plain action judged by what the test says, never by a switch position its test moves
through (the standby power switch springs from Test to Off). A Stop inside the autopilot test disconnects the
autopilot it engaged and puts the flight directors back. A System Test already running on the page is watched, never
pressed, and a test that never showed it ran is said "did not run", never given the button's old result (2026-12-18).

**A slow line holds its tick (FO-11).** A hand-ticked line whose state comes slowly (APU: start, an engine's starter,
APU generator: on, Both generators: on) presses, then holds the tick open until its state reads done, as long as the
flow's own wait on that state allows (`C680FoPhase.TickHolds`: 90 s, 105 s, 20 s, 30 s), so the 10-second grace never
says "Unable to complete" over a start going normally. After Start waits for both generators on line (30 s, run only
when it switched them) before the bus tie read.

**An avionics setting is done once the view took it (FOC-1).** The radar and the traffic mode go out over the MFD view
(`C680AvionicsSettings.SendAndConfirmAsync`); the step waits for the view's answer, and a send it did not take, or one
still queued behind its listener after 3 s, is a failed step, spoken as a skip, never a quiet success.

**A write is said once, by the step.** The executor mutes the definition's own speech for the write and marks its
echo; the row that reads the write back is kept quiet for it too (`SkywardC680Definition.NoteFirstOfficerWrite`),
found from the definition (`CurrentValueSourceKey`: a typed field's current value, a First Officer write's own row),
never a list in the executor: a settled reading (the trims, the squawk) is marked said now and again after
`OwnWriteGraceMs`, since its travel can outlast one grace; any other row (the transponder mode) goes into MainForm's
echo window with the value written. Before this, After Landing said "Aileron and rudder trim: zero" and then the two
trim rows, and Parking "Transponder: 0000, standby" and then the mode and the squawk (2026-12-13).

**Its purpose** (owner, 2026-12-09): to lower the pilot's workload in the busy phases, line-up, takeoff,
approach, landing and taxi, not to copy a two-crew workflow. The pilot runs a flow and keeps working while it
runs. No step hides a sequence: every write and every wait is its own row (FOC-6).

**What the First Officer does.** Emergency lights, batteries, the standby power test, the ELEC buttons, the
voice recorder test, the hydraulic and oxygen checks; the APU start with its fire test, its generator and bleed; the
touchscreen System Tests; the autopilot test; avionics and interior power; the signs; both engine
starts (starter, the wait for 9 percent N2, Run, the wait for idle, FOC-6); the generators, bleed knobs,
crossfeed and gust lock; the exterior lights at each phase; pitot heat; the gear handle after takeoff and before
landing, each confirmed by a read-only wait; the speedbrakes to 0 before and after landing; flaps up and the
trims reset after landing; NAV lights, the transponder (TA/RA at Line Up, 0000 and standby in Parking) and the
radar (weather, standby, off), written without pressing the touchscreen the pilot is using (FOC-4,
`C680AvionicsSettings`); RUN/STOP to Stop in Parking after two minutes at idle (`C680IdleTimer`); the
power-down, with the batteries 30 seconds after the rest. It reads, and speaks up when one does not hold: the
parking brake holding in Parking, the bus tie open after start, the takeoff configuration,
antiskid, rudder bias and reversers at taxi, the speedbrakes and the stabilizer in its takeoff band at line-up.

**What stays the Captain's** (FOC-4), together at the top or bottom of each flow: throttles, flap settings, the
parking brake handle (Engine Start says "Parking brake: as required." and starts with the brake set or released, as
in a pushback start; owner, 2026-12-14, which retired FOC-7's aux pump rows), payload and fuel on the EFB with the takeoff trims right after them (APU Start: the
trims depend on the load, though the card lists them under Preparation), the FMS, V speeds and landing elevation, external power, the boost
pumps, the brake, steering and instrument checks, ACARS and the clearances, and all "as required" items. The
APU after start is the Captain's by the owner's decision; Climb switches it off before FL300. Approach adds the
full list's "Minimums: Set" (the short card has no line for it): baro DA or MDA on the PFD touchscreen's Minimums
page, done once the PFD minimums read anything but Off (`FO_MINIMUMS_SET` over `L:WT_MINIMUMS_MODE`). The
2026-12-10 flight had them Off, a likely reason the aircraft made no height call-outs.

**Guards** (FO-25): APU Start and Engine Start stop unless the batteries read on; After Takeoff unless
airborne; After Landing, Parking and Shutdown unless on the ground; Shutdown also waits for stopped engines.

**Automation.** The universal auto-autopilot is floored at 400 ft above the ground, the list's own figure
(FO-17), and confirmed on `AUTOPILOT MASTER`. The phase monitor switches the recognition and taxi lights at
10,000 ft (the card's "when passing 10,000", FO-19), sets all three altimeters to standard at the SimBrief transition
altitude and, at the transition level, takes them out of standard again only when that climb set them, as the
PMDG 777 does (`C680TransitionStd`, user 2026-12-12), else reminds (FO-23), and runs the seat belt sign mode on the SEAT BELTS
button. "Auto-manage flaps" runs on the aircraft's own Flap Speeds page, limits and V2 (FOC-11). "Manage yaw damper" is this aircraft's own setting (FOC-5).

**In-sim test plan** (CORE-5), on MSFS 2020 and 2024, cold and dark at a gate: each of the 15 flows once in
order, hearing each step and finding the control moved, each test saying passed, and each read-back ticking its
state lines after its flows; an engine start that is stopped part-way putting the
start back; a flight through 10,000 ft and the transition altitude with a SimBrief plan loaded; an approach
with the autopilot disengaged by hand, hearing "Yaw damper off."; a landing with the yaw damper left on;
Shutdown refusing in the air. To measure first: whether switching the yaw damper off disengages the autopilot.
