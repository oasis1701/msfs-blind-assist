---
paths:
  - "MSFSBlindAssist/Aircraft/Citation680/**"
  - "MSFSBlindAssist/Forms/Citation680/**"
  - "MSFSBlindAssist/Resources/coherent-c680-*.js"
  - "MSFSBlindAssist/Resources/coherent-gtc-agent.js"
  - "tools/c680-gen/**"
  - "tools/c680-efb-test/*.js"
  - "tests/MSFSBlindAssist.Tests/**/*C680*.cs"
  - "MSFSBlindAssist/Services/GpsWaypointSequencer.cs"
  - "MSFSBlindAssist/Services/NativeChecklistReader.cs"
  - "tests/MSFSBlindAssist.Tests/**/GpsWaypointSequencerTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/*NativeChecklist*.cs"
---
# Skyward Citation Sovereign+ (C680) rules

Loaded with the Sovereign+ code and its Coherent agents; the agents' page-reading rules are in citation680-agents.md. Background: docs/citation680.md and docs/citation680-variables.md. Full text of each rule: docs/invariants/citation680.md.

- [C680-1] Every C680 write is built in `C680Commands` (`For` per control, `ForHotkey`) as the calculator string the cockpit's own click code runs, and sent only by the definition's `Send`: never a write built in a panel handler, hotkey or window. Full: docs/invariants/citation680.md#c680-1
- [C680-28] A guarded control's write carries the model's own cover check, as its click code does: never a check or refusal of BA's own. On 2020 the DUMP cover is out of reach and hidden, so DUMP sends its ungated K: toggle there. Full: docs/invariants/citation680.md#c680-28
- [C680-2] On MSFS 2024 drive the generators by their own inputs (`B:ELECTRICAL_Alternator_n_*`, `B:ELECTRICAL_APU_Generator_1_Set`; 2020 [C680-21]), never the stock events the plugin intercepts; on line is `LINE CONNECTION ON:n` (2024) or the vendor's bus-connection mirrors (2020). Full: docs/invariants/citation680.md#c680-2
- [C680-3] Switch positions a data definition cannot read (a `B:` input value, a named circuit) are copied into `L:MSFSBA_C680_*` by `C680SwitchMirror`, one calculator string per continuous-batch cycle. Full: docs/invariants/citation680.md#c680-3
- [C680-4] Each Coherent view takes ONE inspector socket: each window owns its view's client; the definition holds one MFD client (`MfdClient`), active from the start and reconnecting itself, over which strip, panes and destination are read on demand, never a second socket. Full: docs/invariants/citation680.md#c680-4
- [C680-5] The G3000 refuses every typed speed target in FMS mode: Ctrl+S, the panel entry and the autopilot window switch the speed source to Manual before setting the target, as pressing the speed knob does. Full: docs/invariants/citation680.md#c680-5
- [C680-12] Output D is the avionics' own `L:WT_LNavData_Destination_Distance`, never a leg sum (counts the missed approach); `C680Destination.Compose` never invents one. Full: docs/invariants/citation680.md#c680-12
- [C680-15] Deliberate omissions, never added: cabin animation toys, pictures (maps, radar, charts, tapes), the PAX display and stock EFB, copilot yoke duplicates, controls this avionics does not take by event (bank limit, transponder mode, ADF entry; not units), and lamp-only reversion buttons. Full: docs/invariants/citation680.md#c680-15
- [C680-16] Verify a write through a Coherent view, never the SimConnect MCP's calculator reads (stale or garbage after K-events, a per-client registration cap). Full: docs/invariants/citation680.md#c680-16
- [C680-35] C680 variable and event names come from the package XML, never from another aircraft or a guess. Full: docs/invariants/citation680.md#c680-35
- [C680-36] Every interaction node the model declares is a control or a named omission; `C680InteractionSurfaceTests` checks it against `tools/c680-gen/enumerate-controls.js`. Full: docs/invariants/citation680.md#c680-36
- [C680-18] Which variable each Electrical and APU status row, per-simulator control and circuit reads in each simulator lives ONLY in `C680ElectricalSources`: never a per-simulator name anywhere else. Full: docs/invariants/citation680.md#c680-18
- [C680-37] The panels and Ctrl+M show only the running simulator's keys (`C680ElectricalSources.IsShownIn`, Unknown as 2024); the other simulator's key is never shown and its updates are swallowed silently. Full: docs/invariants/citation680.md#c680-37
- [C680-38] A key only one simulator knows is an on-request readout or its own subscription, never in the shared batch, where a name the other simulator refuses shifts every later value ([VAR-7]). Full: docs/invariants/citation680.md#c680-38
- [C680-39] MainForm's display-list cache (`GetPanelDisplayVarsCached`) keys on the simulator as well as the aircraft: a C680 panel can be built before the simulator is known. Full: docs/invariants/citation680.md#c680-39
- [C680-40] `SwitchAircraft` calls `AttachSimSource` as soon as the C680 is the current aircraft, before the re-registration's DoEvents pump, never only at the switch's end: a SimVar event in the pump built the display-list cache from no source, never rebuilt. Full: docs/invariants/citation680.md#c680-40
- [C680-20] `C680FmaAnnouncer` compares the spoken slot texts (`C680FmaReading`), never the raw modes. Full: docs/invariants/citation680.md#c680-20
- [C680-41] The FMA's first reading, the first after it was unreadable and the first of a new agent session are silent baselines. Full: docs/invariants/citation680.md#c680-41
- [C680-42] An FMA change speaks once it has held 300 ms, so changes that land together are one line. Full: docs/invariants/citation680.md#c680-42
- [C680-43] FMA mode names come from the page's own enums, reverse-mapped, never a C# copy of their numbers; only the PFD abbreviations are a table (`C680FmaText.Abbreviation`). Full: docs/invariants/citation680.md#c680-43
- [C680-26] While the FMA reads and "FMA Changes" is on, rows marked by `FmaModeRow` stay silent (`RowAnnounces`) and a pick or Ctrl+P press tells the FMA (`NoteFmaPress`, `PressEchoMs`), so a mode is said once; muted or unreadable, the rows announce. Full: docs/invariants/citation680.md#c680-26
- [C680-21] On MSFS 2020 a `B:` input event sent from MobiFlight does nothing: `C680Commands.For` sends its own K:/L: code. A control whose source differs by sim is a pair in `C680ElectricalSources.Switches`; a 2020 GEN control shows the line, never a switch position. Full: docs/invariants/citation680.md#c680-21
- [C680-22] `SkywardC680Definition.BuildVariables` starts from `GetBaseVariables()`, as every aircraft: a C680 row reading a base quantity uses the base key (the Gear panel's `SIM_ON_GROUND`), never a second batched copy (VAR-7). Full: docs/invariants/citation680.md#c680-22
- [C680-44] A typed pitch trim is confirmed once (also with call-outs off) by `NoteTypedPitchTrim`, which tells the call-out so the travel there is silent. Full: docs/invariants/citation680.md#c680-44
- [C680-49] Trim words come from `C680Trim` only, as the EIS TRIM gauge: stabilizer degrees with its side in words, aileron and rudder percent, "takeoff band" on the ground; the Pitch Trim row is the base `MON_ElevatorTrim`. Full: docs/invariants/citation680.md#c680-49
- [C680-23] PARK BRAKE writes the handle `L:SW_SOV_PARKING_BRAKE` only, as the cockpit click; BA never presses the brakes for the pilot nor speaks its own held/not-held result: the aircraft's CAS caution PARK BRAKE LOW PRESS is the not-held feedback. Full: docs/invariants/citation680.md#c680-23
- [C680-27] AP DISC pulses the vendor's `SW_SOV_AUTOPILOT_Push_Disconnect_1_Pressed` AND sends `K:AUTOPILOT_OFF`: the plugin owns the yoke disconnect through that `_Pressed` L:var (an exception to [DBG-10]); keep both. Full: docs/invariants/citation680.md#c680-27
- [C680-24] Every C680 calculator write goes through `ExecuteCalculatorCodeUnique` (`Send`, and the switch mirror), the plain L:var switches too, never `SetLVar`: any write can repeat byte-identical and MobiFlight drops the repeat; `C680WritePathTests` scans the code. Full: docs/invariants/citation680.md#c680-24
- [C680-25] A momentary button's press says "<name> pressed" once (`PressConfirmation`) unless it reads its own state, its handler speaks, or a row marked by `ConfirmedBy` will speak the change. Full: docs/invariants/citation680.md#c680-25
- [C680-54] A latching push is a button (`C680Pushes`): one press sends its click code, its name its row's state (modes: `C680ModeButtons.Words`); the row keeps its key. A switch stays a combo. Full: docs/invariants/citation680.md#c680-54
- [C680-53] A change to what guide/citation-sovereign.md or the guide's C680 hotkeys describe updates them in the same commit ([CORE-19]). Full: docs/invariants/citation680.md#c680-53
