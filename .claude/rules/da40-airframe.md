---
paths:
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Electrical.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Lighting.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.LampWatch.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Doors.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.DoorAnnounce.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Breakers.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Brakes.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.FlightControls.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Trim.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Flaps.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Payload.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Options.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.CabinAir.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Elt.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Annunciators.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.PowerUpAnnounce.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Audio.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.KeyPress.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40BreakerPlacards.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40Breaker*.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40AudioPanelTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40CockpitNameTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40ElevatorNeutralTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40PowerUpAnnounceTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40InteractionSurfaceTests.cs"
---
# COWS DA40 airframe rules (electrical, lights, doors, breakers, controls, options)

Loaded with the DA40 airframe partials. Full text of each rule: docs/invariants/da40-airframe.md.

- [DA40F-1] The DA40's own breakers are `L:CB_*` toggles (0 in, 1 pulled, 34 per variant) and are independent of the sim's per-bus breakers: a sim-level pulled breaker can kill a circuit while every `L:CB_*` reads in. Full: docs/invariants/da40-airframe.md#da40f-1
- [DA40F-2] `L:STATE_LIGHT_*` are save-state mirrors, not lamps; a light is lit when `CIRCUIT ON:n` is, except the flashed strobe, whose lamp is `L:STROBE_TIMMER` (0 only when unpowered). Announce a light fault in one short sentence and say nothing when it clears. Full: docs/invariants/da40-airframe.md#da40f-2
- [DA40F-3] The XLS master is a split rocker: `DA40_ELEC_ALT_MASTER` (XLS-only) applies the interlock from the state read BEFORE toggling, through `ExecuteCalculatorCodeUnique`; only `TOGGLE_ALTERNATOR1` moves it, `ALTERNATOR1_SET` is inert. Full: docs/invariants/da40-airframe.md#da40f-3
- [DA40F-4] `TOGGLE_AIRCRAFT_EXIT` goes through `ExecuteCalculatorCodeUnique` (event index = SimVar index + 1); a door announces Open or Closed on a settle, never a percentage; the canopy has no latch state to model. Full: docs/invariants/da40-airframe.md#da40f-4
- [DA40F-5] DA40 rudder trim is not adjustable: COWS writes `RUDDER TRIM PCT` every frame, so a `RUDDER_TRIM_SET` write is overwritten. Full: docs/invariants/da40-airframe.md#da40f-5
- [DA40F-6] DA40 brakes fade (authority drops above 400 C, 90 percent gone by 850 C) and there is no gauge, so per-wheel temperature and fade stay on the scan. Full: docs/invariants/da40-airframe.md#da40f-6
- [DA40F-7] Control Surfaces reads SURFACE position, never the stick inputs, and never subtracts a bias: the stick is named beside the surface when they disagree (`DescribeElevatorStickAgreement`). Full: docs/invariants/da40-airframe.md#da40f-7
- [DA40F-8] The DA40 has no computed take-off trim: the wheel's T/O mark is physical and the AFM gives no number, so never add one. Full: docs/invariants/da40-airframe.md#da40f-8
- [DA40F-9] Refuelling is a ground-only, engine-off transaction (gallons per tank, fill both), refused otherwise; gate on `SIM_ON_GROUND`, never the OnRequest `DA40_ECU_PRE_ON_GROUND`. Full: docs/invariants/da40-airframe.md#da40f-9
- [DA40F-10] The model sets `L:GSX_PARK` (on ground, brake set, <=1 kt, both pedals >=25%); which GSX services a light single gets is GSX's decision, answered with GSX running. Full: docs/invariants/da40-airframe.md#da40f-10
- [DA40F-11] The COWS options list is variant-specific (the XLS adds Engage Starter w/ Mixture and Priming Assist); both settings sets (COWS options, WT G1000 settings) are written through the display window. Full: docs/invariants/da40-airframe.md#da40f-11
- [DA40F-12] The GMA 1347 keys are on neither display, so they are Audio panel buttons named with their light ("NAV1: On"); each is written through its `AS1000_MID_*` input event BY VALUE (`KeyPressTarget`), K events only as the fallback. MKR/MUTE is `MARKER BEACON TEST MUTE`, and a key with no push node in the model is not offered. Full: docs/invariants/da40-airframe.md#da40f-12
- [DA40F-13] The COM audio keys (the MIC pair's Transmit Radio row, COM1, COM2) move each other in the sim: after MSFSBA presses one, the others' knock-on changes stay silent for `ComAudioGraceMs` (`IsComAudioSideEffect`) and still rename their buttons; a change with no write of ours behind it speaks. Full: docs/invariants/da40-airframe.md#da40f-13
- [DA40F-14] A dark lamp is a fault only with the battery master on (`LampFaulted`): every lamp is dark without power, so the master off says nothing, while a dead bus with the master on still speaks, but only after `LampVerdictWaitsForBus`: a flight load shows a dead bus seconds before the sim says it is a load. Full: docs/invariants/da40-airframe.md#da40f-14
- [DA40F-15] The autopilot's trimming is silent, including its last batch after a disconnect: the AP-off edge starts `ApDisconnectTrimQuietMs` of the own-write quiet (`TrimQuietAfterApChange`), never shortening one running. Full: docs/invariants/da40-airframe.md#da40f-15
- [DA40F-16] With the master on, a main or essential bus dying (from 10 V to under 5) or coming back speaks the bus state once, on the master's own settle (`BusCollapsedOrRestored`); a crank's dip is not a collapse, and a master switch move keeps its own read-back. Full: docs/invariants/da40-airframe.md#da40f-16
