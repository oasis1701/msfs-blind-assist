# iniBuilds Global 6000

> **Read this when:** working on the iniBuilds Global 6000 (the "iniBuilds Global Jet"): its cockpit panels, switch writes, autopilot, or the measurements behind them.

Status (2026-12-12): the panels project (project 1 of 3) is built: every switch in a flow-ordered panel tree, background announcements with a burst gate and a Ctrl+M list, and a Ctrl+P autopilot window. Project 2 (the MFD/FMS mirror over a Community package) and project 3 (guided tasks) come after it. Rules: `.claude/rules/global-6000.md` (G6K), full text in [invariants/global-6000.md](invariants/global-6000.md).

## Sources

- **iniBuilds' L:var sheet:** "IniBuilds Global Jet -- Interior Mappable LVars (v1.0)", a PDF the owner holds (`iniBuilds Global - LVAR List_1.0.pdf`). **Never commit it**; it is excluded in `.git/info/exclude`. The sheet's one rule, in its own words: toggle the H: event of the same name as well as the L:var, so the animation and the systems both update.
- **The aircraft manual:** "IniBuilds Global Jet Manual v1.0" (the owner's copy, never committed). *Cockpit Layout* (pp. 10-16) gives each panel's physical place; *Normal Procedures* (pp. 166-179) gives the flow order the panel tree follows.
- **The package is encrypted** (`.fsarchive`): its behaviour XML can't be read. The sheet and the manual stand in for the source check (DBG-7), and every control is measured in the sim.
- **The display-unit script** (`coui://html_ui/pages/vcockpit/instruments/ini-g6000-du/ini-g6000-du.js`, about 7.5 MB) is readable over the Coherent debugger. Its H: event map is the source for the FCP, CTP and yoke button events listed under the autopilot.
- **The 2026-12-07 measurements:** `docs/superpowers/specs/2026-12-07-inibuilds-global-6000-design.md` (git-ignored working notes). Their open questions are answered below.

## How it was measured

Live, on 2026-12-11, with the owner's sim running, through the simconnect MCP and the Coherent debugger (`127.0.0.1:19999`).

- **Writes** went through the calculator as `<value> (>L:X) (>H:X)`, the same string the app will send.
- **Reads** came from the `INI_G6000_FUEL_PANEL` view (`SimVar.GetSimVarValue`). Each test took a snapshot of about 500 variables (every sheet L:var, every `INI_*` name the DU script uses, and the stock simvars for lights, fuel, hydraulics, engines, electrics and autopilot). It wrote the control, waited 4-5 seconds, and diffed. Analog noise (temperatures, pressures, flows) was set aside.
- **Every control was put back** after its test, and the full sheet was diffed against the session's starting state to prove it.
- **Two power states:** engines running on the ground, then cold and dark (the EFB preset), battery on, APU running.

## What the app does

### The write path (G6K-1)

`IniBuildsGlobal6000Definition.HandleUIVariableSet` picks one kind of write per control, in this order, and sends it through the MobiFlight calculator with `ExecuteCalculatorCodeUnique` (MobiFlight drops a string identical to the one before it):

1. An InputEvent, where the definition names one the aircraft lists.
2. A stock K: event (`KEventWrites`): the FCP buttons and the navigation, strobe and logo lights, which have no sheet L:var.
3. A bare H: event (`HEventWrites`): the yoke and thrust-lever buttons, the EDM button, the autothrottle and CPL.
4. Otherwise the pair, `<v> (>L:X) (>H:X)`, invariant-formatted (`SwitchRpn`): the sheet's rule, and measured, since several systems follow only the pair (see Phase 0).

Without MobiFlight every write refuses aloud: "Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global." Push-buttons and spring positions are released by the app after a hold (`MomentaryHold`: 250 ms, the CVR and oxygen tests 2000 ms, the spring toggles 1000 ms back to their middle), cancelled if the pilot switches aircraft. `KNOB_APU` is never released (G6K-3). The selected altitude writes the simvar (G6K-4). VNAV is `L:XMLVAR_VNAVButtonValue` alone; the 1/2 BANK button is `AP_MAX_BANK_INC` or `_DEC` by the current `AUTOPILOT MAX BANK ID`; heading sync is the InputEvent `AUTOPILOT_HEADING_SYNC` (unmeasured, an owner check).

### The panel order (G6K-5)

Sections Overhead, Glareshield, Main Panel, Pedestal. Panels in a section by their first visit in the manual's Normal Procedures (Cockpit Safety Check, Cockpit Preparation, then Before Start through Securing); controls in a panel in flow order, then the unnamed ones in physical order. A guard comes directly before its switch, panels the flows never visit go last, and each control appears once. `Global6000PanelTests` pins the section, panel and guard order. A new control goes where the flows first name it, not at the end.

### Announcements and the burst gate (G6K-6)

Panel switches and the autopilot state announce from `ProcessSimVarUpdate` (the HS787/MD-11 shape), as "<name>: <position>". The first value of each is seeded silently and an unchanged one is skipped, as on the generic path. A change with `announcer.Suppressed` set (MainForm's echo window for a pick the pilot made, or a Ctrl+M mute) is kept silent and never counted. The definition also holds back the read-back of its own writes for 1.5 s (`NoteOwnWrite`): MainForm uses up its echo on the press's own delivery, so a spring or push-button release would otherwise speak as an outside change.

`Global6000SwitchBurst` gates the panel switches only: each change speaks until more than 5 come within 1.5 s of the one before (an EFB panel-state preset flips 30 or more); then they are held, and after 1.5 s of quiet one line gives the total, "34 cockpit switches changed", counting the spoken ones too. A 250 ms UI timer takes the summary, started at a burst and disposed on switch-away. Both numbers are tunable in the sim. The autopilot state never passes the gate.

An announced switch's open combo follows an outside change through `RefreshControlWhenDefHandled`, accepting only its listed positions.

### The Monitor Manager

Ctrl+M (`Global6000MonitorManagerForm`) lists every panel switch and autopilot state. `UserSettings.Global6000DisabledMonitorVariables` reaches the definition's announcements through `DefAnnounceMuteSets` (the `Suppressed` wrap), and the generic gate in `MainForm.Announcers.cs` covers anything left to the generic path.

### The autopilot window

Ctrl+P (`Global6000AutopilotWindow`): read-only boxes for the lateral and vertical modes (from the stock `AUTOPILOT *` locks and `WTAP_VNav_State`) and the autothrottle (not published), the four targets with Set buttons opening the Ctrl+H/S/A/V dialogs, then one button per control in `FcpOrder`, the manual's left-to-right order, then the thrust levers. A button whose state can be read shows it, refreshed from the cache on a 500 ms UI timer; a press marks MainForm's echo window first, and a control with no state says "<name> pressed". The autopilot hotkeys (Shift+A, Shift+P, Ctrl+J) press the same controls through `PressFcp`. `Global6000Modes` holds the FMA and autothrottle names for project 2's bus reader.

## Phase 0 results

### The write path

- **The pair is the write.** For many controls the L:var alone moves the switch in the cockpit but drives nothing: the packs, trim air, the fuel crossfeed, hydraulic pump 3A, continuous ignition, the wing landing lights and the autobrake. With the H: event added, each one drove its system. Other controls (taxi and nose landing lights, cowl anti-ice, windshield heat, the right primary fuel pump, the aft transfer, the bleeds, the temperature knobs, the pressurization settings) already follow the L:var alone. The app sends the pair for every control, as the sheet says.
- **One calculator call must stay short.** The MCP's calculator path refused strings longer than about four pairs ("negative count"). The app sends one control per call, so this does not bite it, but a batch writer would have to split.
- **InputEvents (B: events): 804 found** (dump of 2026-12-11 23:47, the last block in `%APPDATA%\MSFSBlindAssist\logs\input_events.txt`; its header says "iFly 737 MAX8" because that was the aircraft selected in the app, but the events are the Global's). None was fired yet; the pair stays the write path for everything measured.
  - **Autopilot:** `AUTOPILOT_AP_1`, `_FD_1_MODE`/`_FD_2_MODE`, `_HEADING_MODE`, `_HEADING_SYNC`, `_NAV_MODE`, `_APPROACH_BUTTON`, `_BACKCOURSE_BUTTON`, `_FLC_BUTTON`, `_VS_MODE`, `_VNAV_MODE`, `_YD_BUTTON`, `_SPEED_MODE`, `_SPEEDMACH_MODE`, `_ALTITUDE_BUTTON`, `_BANK_BUTTON`, the `_HEADING`/`_ALTITUDE`/`_SPEED` knobs, `_GLOBAL_CTP_n_BARO(_STD)`.
  - **Thrust levers:** `INSTRUMENT_AT_TOGGLE_ENG_n_TT`, `INSTRUMENT_AT_DISCO_ENG_n_TT`, `INSTRUMENT_TOGA_ENG_n_TT`, `INSTRUMENT_TOGA_ENG_TT`, `INSTRUMENT_TOGA_FD_TT`. Worth trying where the H: event failed (TOGA) or a state is unreadable.
  - **Overhead and pedestal:** one `INSTRUMENT_SWITCH_*`/`TOGGLE_*`/`KNOB_*`/`GUARD_*`/`LEVER_*` `_IE_ID` per control (generators, packs, fuel pumps, bleeds, anti-ice, lights, signs, pressurization, RAT, emergency DC, gear down-lock, park brake, spoiler latch and others), plus `AIRLINER_*` for the hydraulics and oil system.
  - **Keypads and displays:** 251 `INSTRUMENT_BUTTON_*` (120 MKP, 44 EMS, 34 CTP, 21 ACP, 10 CCP, and ISI, PFD reversion, oxygen and CVR tests), 57 `INSTRUMENT_CB_*` circuit breakers, 118 `AIRLINER_KNOB_*`.
  - **Cabin and exterior:** 65 `COMMON_CAB_*`, 44 `COMMON_EXT_*`, seats, visors, sunshades, tablets.

### Electrical and APU (the open question from 2026-12-07, settled)

- **The stock electrical simvars don't report the Global.** `EXTERNAL POWER *`, `APU GENERATOR *`, `ELECTRICAL MAIN BUS VOLTAGE` stay at 0 while the aircraft is powered. Use `L:INI_AC_POWER_AVAILABLE` for AC power, and the `INI_SSPC_n`, `INI_GLC_n_RELAY`, `INI_GTC_*`, `INI_TLC_*` and `INI_ADCPD_BOX_n_RELAY` vars for the buses.
- **APU start:** from OFF, write START (2) once and nothing after it. The aircraft springs the knob back to RUN by itself. Writing RUN straight after START cuts the start short and leaves the APU stuck (`INI_APU_STATE` 1, RPM 0); OFF, then START, recovers it. Spin-up takes about 40 s.
  - `L:INI_APU_STATE`: 0 off, 1 starting, 2 running, 4 shutting down.
  - `L:INI_APU_RPM_PCT`, `L:INI_APU_EGT_C`, and `L:INI_APU_READY_TO_LOAD` (1 at 100%).
- **APU generator:** at its normal position (0, ON) the generator takes the load by itself once the APU is ready. `INI_AC_POWER_AVAILABLE` goes to 1. Setting the switch to 1 (OFF) drops AC power, and 0 restores it. No reset cycle is needed; the 2026-12-07 reading came from the stock vars.
- **External AC** works only once the GPU is connected in the EFB (dashboard "GPU" switch or Ground Operations). Then `SWITCH_EXT_AC` 1 gives AC power and 0 removes it.

### Guards

**The aircraft doesn't enforce guards.** `SWITCH_AIR_RAM` moved, and the pneumatics followed, with `GUARD_AIR_RAM` closed. The panels can write a guarded switch directly. Whether to open the guard first, for realism, is a design choice, not a need.

### Outside changes

- **The EFB's panel-state presets move the switches.** "Cold and Dark" (EFB dashboard → Panel States, then the visible "Confirm" button; the page also holds hidden "Confirm" buttons) set `L:INI_EFB_PANEL_STATE` from -1 to 0 and changed 67 variables over about 30 seconds. These included the engine run switches, the battery, every exterior light, the fuel and hydraulic pumps, the packs, the HUD, nose steering and the signs.
  - The L:vars the app watches change with it, so outside-change announcements will hear presets.
  - This is the case the burst summary is for.
- **Cockpit clicks: not checked yet.** The owner is blind, so a cockpit click needs another way in; the EFB preset covers the controls it moves.

### Autopilot

- **Stock K: events drive the Global's autopilot** (each fired from the debugger and its simvar read back, engines running, on the ground):
  - `AP_MASTER` → `AUTOPILOT MASTER`.
  - `TOGGLE_FLIGHT_DIRECTOR` → `AUTOPILOT FLIGHT DIRECTOR ACTIVE:1`.
  - `AP_PANEL_HEADING_HOLD` → `AUTOPILOT HEADING LOCK`.
  - `FLIGHT_LEVEL_CHANGE` → `AUTOPILOT FLIGHT LEVEL CHANGE`.
  - `AP_ALT_HOLD` → `AUTOPILOT ALTITUDE LOCK`.
  - `AP_PANEL_VS_HOLD` → `AUTOPILOT VERTICAL HOLD`.
  - `AP_MAX_BANK_INC` and `_DEC` → `AUTOPILOT MAX BANK ID` 0↔1 (30° and 17°, the 1/2 BANK button).
- **In flight** (2026-12-11, the builder flying through the sim connection: the EFB's "Ready for Takeoff" preset, then the aircraft placed at 10,000 ft on the active route CYWG-CYYZ, then on a 12 nm final to CYWG ILS 36 on 109.90):
  - `AP_NAV1_HOLD` → FMS NAV: FMA lateral 3, `AUTOPILOT NAV1 LOCK` 1, tracking the route.
  - **VNAV:** `1 (>L:XMLVAR_VNAVButtonValue)` → `L:WTAP_VNav_State` 2 and FMA VNAV state 2; the FMS showed "ACTIVE SEL CLB". No stock event or H: event for it was found. Write 0 to turn it off.
  - `FLIGHT_LEVEL_CHANGE` → FMA vertical 3, altitude capture armed.
  - `AP_PANEL_VS_HOLD` → FMA vertical 2. It syncs the target to the current rate; `AP_VS_VAR_SET_ENGLISH` sent afterwards, on its own, sets the target.
  - `AP_APR_HOLD`, with NAV1 tuned and the PFD source on NAV → localizer active (lateral 6), glideslope armed (approach-armed 7), `L:INI_FCP_APPR_LAMP` 1. The glideslope then captured (vertical 7).
  - `AP_BC_HOLD` → back course armed (lateral armed 7), `AUTOPILOT BACKCOURSE HOLD` 1. Pressing it again disarms it.
  - **`AP_PANEL_HEADING_HOLD` toggles.** Pressed while HDG is active, it drops to ROLL (lateral 1). The app must not send it to "make sure" HDG is on.
  - **TOGA is the stock `AUTO_THROTTLE_TO_GA`:** go-around on both axes (lateral 11, vertical 10) and autothrottle mode GA. `H:INI_PUSH_TOGA_1` registered (the bus counter `afcs_toga_press_seq` rose) but gave no go-around, clean or with flaps 6, and neither did `L:INI_TOGA_SWITCH`.
  - **Autothrottle engages with `H:INI_PUSH_AT_TOGGLE_1`** → mode SPD, target the speed bug. The stock `AUTO_THROTTLE_ARM` does nothing. `AP_SPD_VAR_SET` sets the speed target the autothrottle flies.
  - **Yaw damper:** `YAW_DAMPER_TOGGLE` turned the yaw damper off, and the autopilot disconnected with it, as on the real aircraft. `AUTOPILOT YAW DAMPER` reads 0 whatever the state, so the app can't show the yaw damper.
  - **CPL:** `H:INI_PUSH_CPL` swaps the coupled side; `L:BUTTON_FCP_cpl_SEQ1` follows it (0 captain, 1 first officer).
  - **EDM:** `H:BUTTON_FCP_EDM` with the guard open registered (`afcs_edm_press_seq`) but stayed inactive at 11,000 ft. The real EDM works only at high altitude; untested there.
  - **Altitude:** writing `AUTOPILOT ALTITUDE LOCK VAR` moves the aircraft's own selected altitude (`afcs_ap_altitude_selected_ft` on the bus followed it).
  - **NAV source:** `H:Global_CTP_1_SRC_NAV` switched the captain's source from FMS to NAV (`GPS DRIVES NAV1` 1 → 0). `NAV1_RADIO_SET_HZ` tunes NAV1.
- **What the sim variables can and can't show:**
  - **Active modes:** the stock `AUTOPILOT *` locks show HDG, NAV, APPR, B/C, FLC, ALT and V/S; `WTAP_VNav_State` 2 shows VNAV.
  - **Armed modes:** `AUTOPILOT GLIDESLOPE HOLD` reads 1 both armed and captured, so only the FMA data tells them apart.
  - **The autothrottle and its mode:** not shown by any sim variable tried (`AUTOPILOT THROTTLE ARM`, `MANAGED THROTTLE ACTIVE`, `AUTOTHROTTLE ACTIVE` all stayed 0).
  - **The bus has all of it:**
    - `fma_data` gives the Working Title mode codes, active and armed, for both axes. Lateral: 1 roll, 3 FMS, 4 HDG, 6 LOC, 7 B/C, 11 GA. Vertical: 2 V/S, 3 FLC, 4 ALT, 7 GS, 10 GA.
    - `afcs_at_oem_mode` gives the autothrottle mode ("OFF", "SPD", "GA").
    - `ipc_afcs_state` has the coupled side, EDM and the button-press counters.
    - `ap_diag_event` logs the last K: and H: events the aircraft saw, with yaw damper and autopilot state.
  - **So:** the panels can show the active modes from sim variables. Armed modes, the autothrottle and the yaw damper need the bus, which means project 2's package.
- **The MCP's calculator path drops a string identical to the one before it** (a second `(>H:INI_PUSH_AT_TOGGLE_1)` never arrived). The app's `ExecuteCalculatorCodeUnique` exists for this; every Global write must use it.
- **H: events in the DU script's button map:**
  - FCP: `INI_PUSH_AP`, `INI_PUSH_FD_1`/`_2`, `INI_PUSH_CPL`, `BUTTON_FCP_EDM` (+ `Long`).
  - Thrust levers: `INI_PUSH_TOGA_1`/`_2`, `INI_PUSH_AT_TOGGLE_1`/`_2`, `INI_PUSH_AT_DISC_1`/`_2` (+ `Long`).
  - Yokes: `INI_PUSH_MSTR_DISC_1`/`_2`, `INI_PUSH_FPV_CAGE_1`/`_2`, `INI_PUSH_TCS_1`/`_2`, `INI_PUSH_SVS_1`/`_2`.
  - Others: `INI_PUSH_MACH_1`/`_2`, `BUTTON_RSP_12` (+ `Long`), and the CTP keys `Global_CTP_n_{PFD_FULL, PFD_MAP, RNG_PLUS, RNG_MINUS, SRC_FMS, SRC_NAV, BARO_SMALL_INC, BARO_SMALL_DEC, BARO_PUSH, BARO_INHG, BARO_HPA}`.
- **Proven H: events:** `INI_PUSH_MSTR_DISC_1` silenced the autopilot disconnect warning (the owner heard it stop). A momentary yoke button needs only its H: event.
- **State vars seen:** `L:INI_FCP_APPR_LAMP`, `L:INI_TOGA_SWITCH`, `L:XMLVAR_VNAVButtonValue`, `L:WTAP_VNav_State`, `L:WTAP_VNav_Path_Mode`, `L:XMLVAR_Autopilot_1_Status` / `_2_Status`, `L:BUTTON_FCP_cpl_SEQ1`, `L:INI_ALT_KNOB_MODE`.
- **The FCP's own script** (`coui://html_ui/pages/vcockpit/instruments/ini-g6000-fcp/ini-g6000-fcp.js`, 83 KB) is a display. Its buttons are handled in the encrypted behaviour code. It reads `L:INI_AFCS_SWITCH`, `L:INI_FCP_ALT_PRESELECT_SET`, `L:INI_FCP_FPA_PRESELECT`, `L:INI_MSTR_DISC_SWITCH`, `L:INI_SVS_SWITCH` and `L:INI_MACH_PUSH_1`.

### Configuration

- **Parking brake:** `L:INI_PARKING_BRAKE`; `A:BRAKE PARKING POSITION` follows both ways.
- **Autobrake:** `L:KNOB_AUTOBRAKE_SEL`; `A:AUTO BRAKE SWITCH CB` reads the selection + 1.
- **Gear:** stock `GEAR_UP` works, and `A:GEAR HANDLE POSITION` follows.
- **Slats and flaps:** stock `FLAPS_INCR` / `FLAPS_DECR` work. The bus topic `ac_slats_flaps_detent` names the detent ("IN", "OUT_0", "OUT_6" …).
- **Not yet measured:** flight spoilers and ground lift dumping. Nose steering moved with the preset but has no read-back.

### Pressurization in flight

- **Emergency depressurization** (`SWITCH_EMER_DEPRESS` 1) opened both outflow valves (`INI_OFV_1_POS`/`_2_POS` 5 → 95) and the cabin climbed at 5,500 ft/min (`INI_CAB_RATE_FPM`). Setting it back to 0 closed them.
- **Ditching** (`SWITCH_DITCHING` 1) shut both packs (`INI_PACK_n_FCV` 1 → 0, flow 0) and the trim air. Setting it back to 0 restored them.

### Generators in flight

- **`SWITCH_GEN_1` 1** opened its line contactor (`INI_GLC_1_RELAY` 0 → 2, `INI_GTC_5_GTC_4_RELAY` 0 → 2). Setting it back to 0 closed it. Generators 2-4 are assumed to match (`INI_GLC_n_RELAY`).

### Irreversible or latched

- **RAT deploy is latched.** `RAT_MAN_DEPLOY` 1 deploys the RAT. The aircraft opens `GEAR_MANUAL_RELEASE_COVER` by itself and sets `INI_RAT_GEN_OFFLINE` to 1. Setting the handle back to 0 does not stow the RAT, and neither does a panel-state preset. The EFB's Ground Operations → Ground Services → "Retract RAT" button stows it (`INI_RAT_GEN_OFFLINE` back to 0; the aircraft logs an `H:RAT_STOW` event). The panel must say this before the pilot deploys it.
- **Fire bottle discharge** (`INI_LEVER_FIRE_*_TURN`) was not tested, by choice. Handle pulls were tested and reverse cleanly.

## Control inventory

How to read the table:
- **Flow** is the first Normal Procedures step that names the control: CSC Cockpit Safety Check, CP Cockpit Preparation, BS Before Start, ES Engine Start, AS After Start, TX Taxi, TO Takeoff, CL Climb, DES Descent, LDG Landing, AL After Landing, PK Parking, SEC Securing. "Physical" means the flows never name it, and it follows the named controls in panel order.
- **Write** is `Pair` (`<v> (>L:X) (>H:X)`) unless it says otherwise.
- **Read-back** is the variable that showed the system following. "Owner check" means no variable shows it, so the owner checks it by ear or eye in the in-sim test plan.
- **Outside** says whether an outside change was seen on the L:var: "preset" means the EFB's Cold and Dark preset moved it. "Untested" means no outside change was tried.
- **Draft** marks controls the 2026-12-07 draft definition lacks ("added").

### Overhead

| Panel (flow order) | L:var | Spoken name | Flow | Positions | Read-back | Outside | Status |
|---|---|---|---|---|---|---|---|
| Fire Protection | `INI_LEVER_FIRE_ENG_L` | Left Engine Fire Handle | CSC | 0 stowed, 1 pulled | `A:FUELSYSTEM VALVE SWITCH:1` closes | untested | works |
| | `INI_LEVER_FIRE_ENG_L_TURN` | Left Engine Fire Bottle | physical | -1 discharge 1, 0 centred, 1 discharge 2 | not tested (irreversible) | untested | owner check |
| | `INI_LEVER_FIRE_ENG_R` | Right Engine Fire Handle | CSC | as left | not tested (symmetric with left) | untested | owner check |
| | `INI_LEVER_FIRE_ENG_R_TURN` | Right Engine Fire Bottle | physical | as left | not tested | untested | owner check |
| | `INI_LEVER_FIRE_APU` | APU Fire Handle | CSC | 0 stowed, 1 pulled | APU shuts down (`INI_APU_STATE` 4), AC lost | untested | works |
| | `INI_LEVER_FIRE_APU_TURN` | APU Fire Bottle | physical | as engines | not tested | untested | owner check |
| Hydraulics | `TOGGLE_HYDRAULIC_1B` | Hydraulic Pump 1B | CSC | 0 on, 1 off, 2 auto | none seen | preset | owner check |
| | `TOGGLE_HYDRAULIC_2B` | Hydraulic Pump 2B | CSC | as 1B | none seen | preset | owner check |
| | `TOGGLE_HYDRAULIC_3B` | Hydraulic Pump 3B | CSC | as 1B | none seen | preset | owner check |
| | `TOGGLE_HYDRAULIC_3A` | Hydraulic Pump 3A | CSC | 0 off, 1 on | `A:HYDRAULIC SWITCH:3` | preset | works |
| | `GUARD_L_HYD_SOV` | Left Hydraulic Shutoff Valve Guard | physical | 0 closed, 1 open | none | untested | owner check |
| | `SWITCH_L_HYD_SOV` | Left Hydraulic Shutoff Valve | physical | 0 open, 1 closed | not tested | untested | owner check |
| | `GUARD_R_HYD_SOV` | Right Hydraulic Shutoff Valve Guard | physical | as left | none | untested | owner check |
| | `SWITCH_R_HYD_SOV` | Right Hydraulic Shutoff Valve | physical | as left | not tested | untested | owner check |
| Electrical | `TOGGLE_BAT_MASTER` | Battery Master | CSC | 0 off, 1 EMS (emergency battery), 2 on | `INI_SSPC_4/5/8` on | preset | works |
| | `SWITCH_EXT_AC` | External AC Power | CSC | 0 off, 1 on | `INI_AC_POWER_AVAILABLE` (GPU connected in EFB) | untested | works |
| | `SWITCH_EXT_DC` | External DC Power | CSC | 0 off, 1 on | not tested | untested | owner check |
| | `SWITCH_APU_GEN` | APU Generator | physical (AS checks it) | 0 on, 1 off/reset | `INI_AC_POWER_AVAILABLE` | untested | works |
| | `SWITCH_GEN_1` … `_4` | Generator 1 … 4 | physical (AS checks them) | 0 on, 1 off/reset | `INI_GLC_n_RELAY` (generator 1 measured in flight) | untested | works |
| | `GUARD_EMER_DC` | Emergency DC Guard | physical | 0 closed, 1 open | none | untested | owner check |
| | `SWITCH_EMER_DC` | Emergency DC | physical | 0 off (normal), 1 on | `INI_ADCPD_BOX_n_RELAY`, `INI_SSPC_7/8` | untested | works |
| | `GUARD_RAT` | RAT Generator Guard | physical | 0 closed, 1 open | none | untested | owner check |
| | `SWITCH_RAT` | RAT Generator | physical | 0 on (normal), 1 off/reset | none with the RAT stowed | untested | owner check |
| External Lights | `K:NAV_LIGHTS_SET` (also `STROBES_SET`, `LOGO_LIGHTS_SET`) | Navigation Lights (also Strobe, Logo) | CSC | 0 off, 1 on | `A:LIGHT NAV` / `STROBE` / `LOGO` | preset | works (measured 2026-12-12, no sheet L:var) |
| | `TOGGLE_LX_BEACON` | Beacon | BS | 0 white, 1 off, 2 red | `A:LIGHT BEACON` 1 for white or red | preset | works |
| | `TOGGLE_LX_TAXI` | Taxi and Wingtip Lights | AS | 0 wingtip, 1 off, 2 taxi + wingtip | `A:LIGHT RECOGNITION`, `A:LIGHT TAXI` | untested | works |
| | `TOGGLE_LX_NLG` | Nose Gear Landing Light | CP (external lights) | 0 pulse, 1 off, 2 steady | `A:LIGHT LANDING:1/2` | preset | works |
| | `TOGGLE_LX_L_WING` | Left Wing Landing Light | CP | as nose | `A:LIGHT LANDING:3` | preset | works |
| | `TOGGLE_LX_R_WING` | Right Wing Landing Light | CP | as nose | not tested (symmetric) | preset | owner check |
| APU | `KNOB_APU` | APU Master | CSC | 0 off, 1 run, 2 start (aircraft springs back) | `INI_APU_STATE`, `INI_APU_RPM_PCT` | untested | works |
| | `KNOB_APU_BLEED` | APU Bleed | SEC | 0 off, 1 auto, 2 on | not tested | preset | owner check |
| Cabin Systems | `SWITCH_MISC_CABIN_OUT` | Cabin Outlets (see the open questions) | CP | sheet: 0 off, 1 on (SATCOM ground transmit) | none | preset (0→1 at cold and dark) | owner check |
| | `SWITCH_MISC_CABIN_PWR` | Cabin Power | CP | 0 on, 1 off | none | preset | owner check |
| Aural Warning | `GUARD_AURAL_WRN_1` | Aural Warning 1 Guard | CP | 0 closed, 1 open | none | untested | owner check |
| | `SWITCH_AURAL_WRN_1` | Aural Warning 1 | CP | 0 normal, 1 muted | none | untested | owner check |
| | `GUARD_AURAL_WRN_2` | Aural Warning 2 Guard | CP | as 1 | none | untested | owner check |
| | `SWITCH_AURAL_WRN_2` | Aural Warning 2 | CP | as 1 | none | untested | owner check |
| | `SWITCH_HORN_MUTE` | Horn Mute | physical | 0 normal, 1 muted | none | untested | owner check |
| Fuel | `SWITCH_FUEL_PRI_L` | Left Primary Fuel Pump | CP | 0 auto, 1 off | not tested (the right one drives `A:FUELSYSTEM PUMP SWITCH:4-6`) | untested | owner check |
| | `SWITCH_FUEL_PRI_R` | Right Primary Fuel Pump | CP | 0 auto, 1 off | `A:FUELSYSTEM PUMP SWITCH:4/5/6` | untested | works |
| | `SWITCH_FUEL_AUX_L` | Left Auxiliary Fuel Pump | CP | 0 auto, 1 off | none | untested | owner check |
| | `SWITCH_FUEL_AUX_R` | Right Auxiliary Fuel Pump | CP | 0 auto, 1 off | none | untested | owner check |
| | `SWITCH_XFEED_SOV` | Fuel Crossfeed | CP | 0 closed, 1 open | `A:FUELSYSTEM VALVE SWITCH:5` | untested | works |
| | `SWITCH_FUEL_RECIRC_L` | Left Fuel Recirculation | CP | 0 auto, 1 off | none | untested | owner check |
| | `SWITCH_FUEL_RECIRC_R` | Right Fuel Recirculation | CP | 0 auto, 1 off | none | untested | owner check |
| | `KNOB_FUEL_WING_XFR` | Wing Fuel Transfer | CP | 0 auto, 1 to right, 2 off, 3 to left | none | preset | owner check |
| | `KNOB_AFT_XFR_MODE` | Aft Fuel Transfer | CP | 0 off, 1 auto, 2 on | `A:FUELSYSTEM VALVE SWITCH:6/7` | untested | works |
| Engine | `SWITCH_IGNITION` | Continuous Ignition | CP | 0 normal, 1 on | `A:TURB ENG IGNITION SWITCH EX1:1/2` 1→2 | untested | works |
| | `KNOB_ENG_START` | Engine Start Selector | CP | 0 left crank, 1 auto, 2 right crank | not tested | untested | owner check |
| | `TOGGLE_ENG_L_MODE` | Left Engine Control Mode | CP | 0 EPR, 1 N1 | none | untested | owner check |
| | `TOGGLE_ENG_R_MODE` | Right Engine Control Mode | CP | 0 EPR, 1 N1 | none | untested | owner check |
| Temperature, Bleed and Air Conditioning | `KNOB_COCKPIT_TEMP` | Cockpit Temperature (added) | CP | 0-100 (0 = 15 °C, 50 = 25 °C, 100 = 35 °C) | `INI_ECS_ZONE_SEL_n` | untested | works |
| | `KNOB_FWD_TEMP` | Forward Cabin Temperature (added) | CP | as cockpit | `INI_ECS_ZONE_SEL_n` | untested | works |
| | `KNOB_AFT_TEMP` | Aft Cabin Temperature (added) | CP | as cockpit | `INI_ECS_ZONE_SEL_n`, `INI_TRIM_VLV_*` | untested | works |
| | `SWITCH_L_PACK` | Left Pack | CP (switches out) | 0 auto, 1 off | `INI_PACK_1_FCV`, `INI_PACK_1_FLOW` | untested | works |
| | `SWITCH_R_PACK` | Right Pack | CP | 0 auto, 1 off | `INI_PACK_2_FCV` | untested | works |
| | `SWITCH_AIR_TRM` | Trim Air | CP | 0 on, 1 off | `INI_TRIM_FLOW_CKPT` | untested | works |
| | `SWITCH_AIR_RECIRC` | Recirculation Fans | CP | 0 on, 1 off | none | untested | owner check |
| | `GUARD_AIR_RAM` | Ram Air Guard | CP | 0 closed, 1 open | none | untested | owner check |
| | `SWITCH_AIR_RAM` | Ram Air | CP | 0 closed, 1 open | pneumatic junction pressures (analog) | untested | works |
| | `GUARD_AUX_PRESS` | Auxiliary Pressurization Guard | CP | 0 closed, 1 open | none | untested | owner check |
| | `SWITCH_AUX_PRESS` | Auxiliary Pressurization | CP | 0 off, 1 on | not tested | untested | owner check |
| | `KNOB_PACK_CTRL` | Pack Control | CP | 0 normal, 1 high, 2 manual, 3 low | `INI_EPR_LIMIT` moved | untested | works |
| | `TOGGLE_L_TEMP` | Left Pack Manual Temperature | physical | 0 colder (spring), 1 neutral, 2 hotter (spring) | not tested | untested | owner check |
| | `TOGGLE_R_TEMP` | Right Pack Manual Temperature | physical | as left | not tested | untested | owner check |
| | `KNOB_L_ENG_BLEED` | Left Engine Bleed | CP | 0 off, 1 auto, 2 on | `INI_BLEED_SOURCE_L`, `INI_PACK_1_FCV` | untested | works |
| | `KNOB_R_ENG_BLEED` | Right Engine Bleed | CP | as left | `INI_BLEED_SOURCE_R` (preset) | untested | works |
| | `KNOB_XBLEED_MODE` | Crossbleed | physical | 0 closed, 1 auto, 2 open | `INI_BLEED_SOURCE_L` | untested | works |
| Anti-Ice | `KNOB_ICE_L_COWL` | Left Cowl Anti-Ice | CP | 0 off, 1 auto, 2 on | `A:ENG ANTI ICE:1` | untested | works |
| | `KNOB_ICE_R_COWL` | Right Cowl Anti-Ice | CP | as left | not tested (symmetric) | untested | owner check |
| | `KNOB_ICE_WING` | Wing Anti-Ice | CP | 0 off, 1 auto, 2 on | not tested | untested | owner check |
| | `KNOB_WING_XBLEED` | Wing Anti-Ice Crossbleed | CP | 0 from left, 1 off, 2 from right | not tested | untested | owner check |
| Pressurization | `SWITCH_PRESS_MAN` | Pressurization Mode | CP | 0 auto, 1 manual | `INI_CPC_CABIN_ALT_TARGET_FT` | untested | works |
| | `TOGGLE_PRESS_MAN_ALT` | Manual Cabin Altitude | physical | 0 up (spring), 1 neutral, 2 down (spring) | not tested | untested | owner check |
| | `SWITCH_EMER_DEPRESS` | Emergency Depressurization | CP | 0 off, 1 on | `INI_OFV_1_POS`/`_2_POS`, `INI_CAB_RATE_FPM` (in flight) | untested | works |
| | `SWITCH_OUTFLOW_VLV_1` | Outflow Valve 1 | CP | 0 normal, 1 closed | `INI_CPC_CABIN_ALT_TARGET_FT` | untested | works |
| | `SWITCH_OUTFLOW_VLV_2` | Outflow Valve 2 | CP | as 1 | not tested | untested | owner check |
| | `SWITCH_EMER_DEPRESS_GUARD` | Ditching Guard | CP | 0 closed, 1 open | none | untested | owner check |
| | `SWITCH_DITCHING` | Ditching | CP | 0 off, 1 on | `INI_PACK_n_FCV` close (in flight) | untested | works |
| | `TOGGLE_LDG_ELEV_MAN` | Landing Elevation Mode | CP | 0 FMS, 1 manual | `INI_CPC_CABIN_ALT_TARGET_FT` | untested | works |
| | `TOGGLE_LDG_ELEV_UP` | Manual Landing Elevation | physical | 0 up (spring), 1 neutral, 2 down (spring) | not tested | untested | owner check |
| | `TOGGLE_PRESS_RATE` | Cabin Rate Limit | CP | 0 normal, 1 high | `INI_CPC_CABIN_ALT_TARGET_FT` | untested | works |
| Windshield Heat | `KNOB_WINDSHIELD_HT_L` | Left Windshield Heat | CP | 0 off/reset, 1 on | `A:WINDSHIELD DEICE SWITCH` | untested | works |
| | `KNOB_WINDSHIELD_HT_R` | Right Windshield Heat | CP | as left | `A:WINDSHIELD DEICE SWITCH` | untested | works |
| Passenger Signs and Emergency Lights | `TOGGLE_EMER_LIGHTS` | Emergency Lights | CP | 0 on, 1 off, 2 arm | none | preset | owner check |
| | `TOGGLE_PAX_BELTS` | Seat Belt Sign | BS | 0 on, 1 off, 2 auto | none | preset | owner check |
| | `TOGGLE_PAX_SMKG` | No Smoking Sign | BS | 0 on, 1 off, 2 auto | none | preset | owner check |
| Standby Compass | `SWITCH_STANDBY_COMPASS` | Standby Compass | CP | 0 retracted, 1 extended | none | untested | owner check |
| Reading Lights | `TOGGLE_JUMP_LIGHT` | Jump Seat Reading Light | physical | 0 off, 1 on | none | untested | owner check |
| ELT | — | ELT | CP | — | no sheet L:var | — | gap |
| Oxygen (location uncertain) | `KNOB_PAX_OXY_SEL` | Passenger Oxygen | CP (first step) | 0 closed, 1 normal, 2 override | none | untested | owner check |
| | `SWITCH_THERA_OXY` | Therapeutic Oxygen | physical | 0 off, 1 on | none | untested | owner check |
| Recorders (location uncertain) | `BUTTON_CVR_TEST` | Voice Recorder Test | CP | held 2 s | none (green light after 5 s) | untested | owner check |
| | `BUTTON_CVR_ERASE` | Voice Recorder Erase | physical | held 2 s | none | untested | owner check |
| | `BUTTON_EVENT` | Flight Data Recorder Event | physical | held | none | untested | owner check |

### Glareshield

The FCP's controls live in the autopilot window (see the design). The tree's Glareshield section holds only the CTP controls this project covers; the rest of the CTP waits for project 2.

| Panel | L:var or event | Spoken name | Flow | Positions | Read-back | Outside | Status |
|---|---|---|---|---|---|---|---|
| Captain's Tuning Panel | `ROTARY_CTP_BARO_BIG_1` | Captain Baro Units | CP (BARO) | 0 inHg, 1 hPa | none | untested | owner check |
| | `XMLVAR_Baro1_ForcedToSTD` | Captain Baro Standard | CL | 0 QNH, 1 STD | none seen | untested | owner check |
| First Officer's Tuning Panel | `ROTARY_CTP_BARO_BIG_2` | First Officer Baro Units | CP | as captain | none | untested | owner check |
| | `XMLVAR_Baro2_ForcedToSTD` | First Officer Baro Standard | CL | as captain | none seen | untested | owner check |
| Autopilot window (FCP) | `K:TOGGLE_FLIGHT_DIRECTOR` | FD | CP | toggle | `AUTOPILOT FLIGHT DIRECTOR ACTIVE:1` | untested | works |
| | `XMLVAR_SpeedIsManuallySet` | Speed FMS or Manual | CP | 0 FMS, 1 manual | `AUTOPILOT AIRSPEED HOLD VAR` | untested | works |
| | `XMLVAR_AirSpeedIsInMach` | Speed IAS or Mach | physical | 0 IAS, 1 Mach | none | untested | owner check |
| | `K:AP_PANEL_HEADING_HOLD` | HDG | physical | toggle | `AUTOPILOT HEADING LOCK` | untested | works |
| | `K:AP_NAV1_HOLD` | NAV | physical | toggle | `AUTOPILOT NAV1 LOCK`; FMA lateral 3 | untested | works |
| | `K:AP_APR_HOLD` | APPR | physical | toggle | `AUTOPILOT APPROACH HOLD`, `INI_FCP_APPR_LAMP`; FMA LOC 6, GS armed 7 then active 7 | untested | works |
| | `K:AP_BC_HOLD` | B/C | physical | toggle | `AUTOPILOT BACKCOURSE HOLD`; FMA lateral armed 7 | untested | works |
| | `K:AP_MAX_BANK_INC` / `_DEC` | 1/2 Bank | physical | 30° / 17° | `AUTOPILOT MAX BANK ID` | untested | works |
| | `K:AP_MASTER` (or `H:INI_PUSH_AP`) | AP | physical | toggle | `AUTOPILOT MASTER` | untested | works |
| | `K:YAW_DAMPER_TOGGLE` | YD | physical | toggle (off also disconnects the AP) | none: `AUTOPILOT YAW DAMPER` always 0; bus `ap_diag_event.ydOn` | untested | works, no read-back |
| | `H:INI_PUSH_CPL` | CPL | CP | press, swaps side | `L:BUTTON_FCP_cpl_SEQ1` 0 captain, 1 first officer | untested | works |
| | `BUTTON_FCP_EDM_GUARD` | EDM Guard | physical | 0 closed, 1 open | none | untested | owner check |
| | `H:BUTTON_FCP_EDM` | EDM | physical | press (guard open) | bus `afcs_edm_active`; inactive at 11,000 ft | untested | high-altitude check |
| | `XMLVAR_Autopilot_Altitude_Increment` | Altitude Step | physical | 100 or 1000 ft | none | untested | owner check |
| | `INI_ALT_KNOB_MODE` | Altitude Units | physical | 0 feet, 1 metres | none | untested | owner check |
| | `K:FLIGHT_LEVEL_CHANGE` | FLC | physical | toggle | `AUTOPILOT FLIGHT LEVEL CHANGE` | untested | works |
| | `K:AP_ALT_HOLD` | ALT | physical | toggle | `AUTOPILOT ALTITUDE LOCK` | untested | works |
| | `L:XMLVAR_VNAVButtonValue` 1 / 0 | VNAV | physical | on / off | `WTAP_VNav_State` 2 | untested | works |
| | `K:AP_PANEL_VS_HOLD` | V/S | physical | toggle | `AUTOPILOT VERTICAL HOLD` | untested | works |
| | `WT_AP_FPA_Target:1` | FPA Target (added) | physical | -9.9 to 9.9° | not tested | untested | owner check |
| | `INI_FCP_MAN_SPD_KNOB_STEPS` | (speed knob counter, added) | physical | step counter | not tested; the stock speed set may be enough | untested | owner check |
| Thrust levers (in the autopilot window) | `H:INI_PUSH_AT_TOGGLE_1`/`_2` | Autothrottle | TO | press | none in sim vars; bus `afcs_at_oem_mode` | untested | works, no read-back |
| | `K:AUTO_THROTTLE_TO_GA` | TOGA | TX | press | FMA lateral 11, vertical 10; bus autothrottle mode GA | untested | works (go-around); takeoff untested |

### Main Panel

| Panel | L:var | Spoken name | Flow | Positions | Read-back | Outside | Status |
|---|---|---|---|---|---|---|---|
| Landing Gear | `SWITCH_GEAR_DOWN_LOCK` | Gear Down-Lock Release | physical | 0 normal, 1 released | none on the ground | untested | owner check |
| | `KNOB_AUTOBRAKE_SEL` | Autobrake (location uncertain) | DES | 0 off, 1 low, 2 medium, 3 high | `A:AUTO BRAKE SWITCH CB` = selection + 1 | untested | works |
| | `BUTTON_BTMS_RESET` | Brake Temperature Reset | physical | held | not tested | untested | owner check |
| HUD | `SWITCH_HUD` | HUD | CP | 0 stowed, 1 deployed | none | preset | owner check |
| | `ROTARY_HUD_CPT` | HUD Brightness (added) | CP | 0-100 % | not tested | untested | owner check |
| | `ROTARY_HUD_CPT_MODE` | HUD Vision Mode | CP (CVS) | 0 HUD, 1 + EVS, 2 + SVS, 3 + CVS | none | untested | owner check |
| | `ROTARY_CVS_CPT` | CVS Contrast (added) | CP | 0-100 % | not tested | untested | owner check |
| | `INI_HUD_COVER` | HUD Cover | physical | 0 removed, 1 fitted | none | untested | owner check |
| Standby Instrument | `BUTTON_ISI_STD` | Standby Baro Standard | CP (ISI) | press | not tested | untested | owner check |
| | `BUTTON_ISI_BRT_PLUS` / `_MINUS` | Standby Brightness Up / Down | CP | press | not tested | untested | owner check |
| | `BUTTON_ISI_CAGE` | Standby Cage | CP | press | not tested | untested | owner check |
| TAWS | `SWITCH_TAWS_GS` | Glideslope Inhibit | CP (all out) | 0 normal, 1 inhibited | none | untested | owner check |
| | `SWITCH_TAWS_FLAPS` | Flap Inhibit | CP | as above | none | untested | owner check |
| | `SWITCH_TAWS_TERRAIN` | Terrain Inhibit | CP | as above | none | untested | owner check |
| Pilot side panels (see the open questions) | `TOGGLE_STALL_PUSHER_1` | Captain Stall Pusher | CP | 0 off, 1 on | none | untested | owner check |
| | `TOGGLE_STALL_PUSHER_2` | First Officer Stall Pusher | CP | 0 off, 1 on | none | untested | owner check |
| | `CHRONO_CHR_1`, `_MODE_1`, `_RST_1`, `_SEL_1` | Captain Clock CHR, MODE, RST, SEL | physical | press | none | untested | owner check |
| | `CHRONO_CHR_2`, `_MODE_2`, `_RST_2`, `_SEL_2` | First Officer Clock CHR, MODE, RST, SEL | physical | press | none | untested | owner check |
| | `BUTTON_OXY_TEST_1`, `BUTTON_OXY_MASK_TEST_1` | Captain Oxygen Test, Mask Test | BS | held 2 s | none | untested | owner check |
| | `BUTTON_OXY_TEST_2`, `BUTTON_OXY_MASK_TEST_2` | First Officer Oxygen Test, Mask Test | BS | held 2 s | none | untested | owner check |
| | `TOGGLE_NOSE_STEER` | Nose Steering | CSC | 0 off, 1 armed | none | preset | owner check |
| Yokes | `MASTER_DISCO_003` / `H:INI_PUSH_MSTR_DISC_1` | Captain Autopilot Disconnect | physical | press | silenced the AP warning (owner heard) | untested | works |
| | `MASTER_DISCO_2` / `H:INI_PUSH_MSTR_DISC_2` | First Officer Autopilot Disconnect | physical | press | not tested | untested | owner check |
| | `INI_FPV_CAGE_SWITCH` | Flight Path Vector Cage | physical | 0 uncaged, 1 caged | none | untested | owner check |

### Pedestal

| Panel (flow order) | L:var | Spoken name | Flow | Positions | Read-back | Outside | Status |
|---|---|---|---|---|---|---|---|
| Engine Run | `TOGGLE_RUN_ENG_1` | Left Engine Run | CSC | 0 off, 1 run | `GENERAL ENG COMBUSTION:1` (preset) | preset | owner check (write) |
| | `TOGGLE_RUN_ENG_2` | Right Engine Run | CSC | as left | `GENERAL ENG COMBUSTION:2` (preset) | preset | owner check (write) |
| Thrust Levers | `REV_THRUST_1` | Left Reverse Lock (added) | TX | 0 locked, 1 lifted | not tested | untested | owner check |
| | `REV_THRUST_2` | Right Reverse Lock (added) | TX | as left | not tested | untested | owner check |
| | `AT_DISCO_ENG_1` / `H:INI_PUSH_AT_DISC_1` | Left Autothrottle Disconnect | physical | press | not tested | untested | flight check |
| | `AT_DISCO_ENG_2` / `H:INI_PUSH_AT_DISC_2` | Right Autothrottle Disconnect | physical | press | not tested | untested | flight check |
| Flight Spoiler | `INI_FSCL_UNLATCH` | Flight Spoiler Unlatch (added) | CSC | 0 locked, 1 released | not tested | untested | owner check |
| RAT and Gear Release | `GEAR_MANUAL_RELEASE_COVER` | Gear and RAT Release Cover | CSC | 0 closed, 1 open | the RAT handle opens it itself | untested | works |
| | `RAT_MAN_DEPLOY` | RAT Release | CSC | 0 stowed, 1 deployed (latched) | `INI_RAT_GEN_OFFLINE` | untested | works (one way) |
| Cockpit Lights | `TOGGLE_LX_MASTER_INTEG` | Master Integral Lights | CSC (cockpit lights) | 0 on, 1 auto, 2 off | none | untested | owner check |
| | `TOGGLE_LX_PB` | Push-Button Brightness | CSC | 0 bright, 1 dim | none | untested | owner check |
| | `SWITCH_DOME_LIGHT` | Dome Light | CSC | 0 off, 1 on | none | untested | owner check |
| | `TOGGLE_LX_FOOT` | Footwell Lights | CSC | 0 off, 1 on | none | untested | owner check |
| | `TOGGLE_LX_EYE_REF` | Eye Reference Light | CSC | 0 off, 1 on | none | untested | owner check |
| Parking Brake | `INI_PARKING_BRAKE` | Parking Brake | CSC | 0 released, 1 set | `A:BRAKE PARKING POSITION` | untested | works |
| Reversion Switch Panel | `KNOB_RSP_DISPLAYS_MODE` | Displays | CP | 0 normal, 1 reversion | none | untested | owner check |
| | `KNOB_RSP_TUNE` | Radio Tune Mode | CP | 0 VHF2 121.5, 1 normal, 2 display inhibit | not tested | untested | owner check |
| | `BUTTON_L_PFD_ADC` / `_IRS` | Left PFD ADC / IRS Source | CP | press | `INI_RSP_PFD1_ADC_SOURCE` (seen changing with power) | untested | owner check |
| | `BUTTON_R_PFD_ADC` / `_IRS` | Right PFD ADC / IRS Source | CP | press | `INI_RSP_PFD2_ADC_SOURCE` | untested | owner check |
| | `BUTTON_RSP_12` | Autopilot Coupled Side | physical | press | not tested | untested | owner check |
| Ground Lift Dump | `INI_GLD_SWITCH_POS` | Ground Lift Dump | CP | 0 manual arm, 1 auto, 2 off | none | untested | owner check |
| Trims | `SWITCH_STAB_CH1` | Stabilizer Trim Channel 1 | CP (stab trim) | 0 on, 1 off | none | untested | owner check |
| | `SWITCH_STAB_CH2` | Stabilizer Trim Channel 2 | CP | as 1 | none | untested | owner check |
| Crew Area (end of section) | `KNOB_DATA_UPLOAD` | Data Upload (added) | physical | positions 1-3 | none | untested | owner check |

## Waiting for the MFD project

Project 2's Community package, over the aircraft's EventBus, brings these; until then Shift+M says "Global FMS not available yet." and the EFB key "Global EFB not available yet.":
- The MKP, CCP, EMS and ACP keys and knobs, and the CTP's tune knobs, keys and menus: radios, transponder and audio panels. The shared radio hotkeys (Ctrl+N, N, X) are not yet checked on the Global.
- CAS messages, EMS pages (circuit-breaker status, tests), synoptics, the FMS, and the FMA's exact mode wording.
- Cosmetic controls: yoke visibility, visors and window shades, map lights, EFB mounts and brightness.
- The aft circuit breakers (`CB_*`, 21 of them) and the oil replenishment panel (`SWITCH_OIL_*`): maintenance controls the flows never name. Listed here so the owner can pull them into the tree if wanted.
- The yoke TCS and FPV cage buttons (TCS is inoperative per the manual).

## Known gaps

`IniBuildsGlobal6000Definition.KnownGaps` lists the controls left out of the tree for having no working write; `Global6000PanelTests` checks each is named in this section.

- **ELT** (`KnownGaps`): no write found.

**No L:var for a control the flows name:**
- **The ELT** (CP "ELT ARM").
- **Cockpit flood and display lights** (pedestal item 14), the **master warning/caution** switch, and **DU brightness** (RSP): none of them is on the sheet.

**Still to check in flight or on the ground:**
- The RAT generator switch with the RAT out, and the gear down-lock release (no read-back found).
- EDM at high altitude, and TOGA for takeoff (on the ground, autothrottle armed).
- Flight spoiler and ground lift dump readouts.

**Read only over the bus (project 2's package), not from sim variables:**
- Armed modes (glideslope armed and captured look the same in `AUTOPILOT GLIDESLOPE HOLD`), the autothrottle and its mode, and the yaw damper.
- Until project 2, the autopilot window shows the active modes from sim variables, and leaves the autothrottle and yaw damper without a state.

**Still open, needing the owner:**
- **"Owner check" controls:** each one goes in the PR's in-sim test plan, to be heard or seen in the cockpit.

## Open questions for the panel tree

1. **A fifth section?** The manual places some controls on the pilot side panels and side console, not on the four areas the tree uses: the stall pushers, the clocks, nose steering and the oxygen mask tests. The inventory puts them under Main Panel → Pilot Side Panels. A fifth section, "Side Consoles", would match the manual more closely.
2. **Uncertain locations:** passenger and therapeutic oxygen and the recorders (CVR, FDR event) aren't in *Cockpit Layout*'s overhead list. The inventory puts them at the end of the Overhead. The autobrake selector's place isn't given either; the inventory puts it with the landing gear.
3. **`SWITCH_MISC_CABIN_OUT`:** the sheet calls it "Ka-Band SATCOM Ground Transmit, 0 off, 1 on". But the Cold and Dark preset set it to 1, and the flow's "CABIN OUTLETS ON" sits next to Cabin Power. Is it the cabin outlets switch, with 1 meaning off? Check by ear, or against the EFB's maintenance page.

## Rules this doc backs

G6K-1 to G6K-6 are in `.claude/rules/global-6000.md`; the measurements behind the others:

- **The write is the pair** `<v> (>L:X) (>H:X)`, invariant-formatted, one control per calculator call.
- **The stock electrical simvars don't report the Global:** read `INI_AC_POWER_AVAILABLE` and the `INI_*` bus vars.
- **Never send RUN after APU START.** The aircraft springs the knob back, and an app spring-back cuts the start short.
- **RAT deploy is latched:** say so before deploying; the EFB stows it.
- **Guards aren't enforced;** writing a guarded switch needs no guard write.
- **The stock autopilot K: events drive the FCP** for AP, FD, HDG, NAV, APPR, B/C, FLC, ALT, V/S, 1/2 BANK and the yaw damper; TOGA is `AUTO_THROTTLE_TO_GA`. The autothrottle is `H:INI_PUSH_AT_TOGGLE_n` (the stock arm event does nothing). VNAV is `L:XMLVAR_VNAVButtonValue`.
- **`AP_PANEL_HEADING_HOLD` toggles:** never send it to make sure HDG is on.
- **Yaw damper off disconnects the autopilot,** and no sim variable shows the yaw damper.
- **The stock altitude set event steps the preselector** (2026-12-07). Write `AUTOPILOT ALTITUDE LOCK VAR` instead; the aircraft's selected altitude follows it (measured in flight).
