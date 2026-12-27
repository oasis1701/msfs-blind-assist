---
paths:
  - "MSFSBlindAssist/FirstOfficer/C680/**"
  - "MSFSBlindAssist/Aircraft/Citation680/SkywardC680Definition.FirstOfficer.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/C680SystemTests.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/C680Speeds.cs"
  - "tests/MSFSBlindAssist.Tests/FirstOfficer/C680/**"
---
# First Officer rules: Skyward Citation Sovereign+ (C680)

Loaded when Claude reads matching code, on top of first-officer.md. Background: docs/first-officer.md ("Skyward Citation Sovereign+") and docs/citation680.md. Full text of each rule: docs/invariants/first-officer-c680.md.

- [FOC-1] Every C680 First Officer write goes through the definition's own panel write (`C680FoActionExecutor.Apply`), which builds it in `C680Commands` for the running simulator; a key the definition does not have or claim is REFUSED, never written another way. A test key (`C680FoTests`) is no control: the executor runs the test. Full: docs/invariants/first-officer-c680.md#foc-1
- [FOC-3] A C680 phase is built ONCE into its flow and its action group (`C680FoPhase`), its id the short card's title (`C680FoProcedures`); the Captain's own steps are `Captain` lines in their place in the order, never left out. Full: docs/invariants/first-officer-c680.md#foc-3
- [FOC-4] Captain items, never written, at a flow's top or bottom: throttles, flaps (but [FOC-11]), parking brake, FMS, V speeds, external power, "as required". Fixed levers and the touchscreen items (`FirstOfficerWriteKeys`) are the FO's, never pressed on a touchscreen, save the System Tests on the other seat's MFD touchscreen (`C680SystemTests`). Full: docs/invariants/first-officer-c680.md#foc-4
- [FOC-5] The yaw damper is switched off only under the "Manage yaw damper" setting and never in the air while the autopilot reads engaged or unread (`C680YawDamperLanding`, the flows' `YawDamperOff`): touchdown is the one backstop that ignores the autopilot. Full: docs/invariants/first-officer-c680.md#foc-5
- [FOC-6] An engine start is its own rows (starter, N2 wait, RUN, idle wait), each stopping the flow on failure; a starter a flow pressed (`Starters`) is put back by `AbortStart` (STARTER DISENG, RUN/STOP to Stop) only when that same run stops, unless that engine runs; never a finished run's or a tick's. No step hides a sequence. Full: docs/invariants/first-officer-c680.md#foc-6
- [FOC-8] The read-backs (`C680FoReadbacks`) are BA's own short state lists, read after their flows: a line BA reads auto-ticks and mirrors live state, any other is the pilot's, never auto-ticked; no step links a read-back line and no flow latches one (`C680FoFlowDefinitions` sets LatchesReadbacks off). Full: docs/invariants/first-officer-c680.md#foc-8
- [FOC-9] A First Officer test (`C680FoTests`) is ONE flow row and one action line: it runs its own writes and reads, says "passed" or "failed: <what>" from what the aircraft shows, and a failure speaks and the flow goes on; only a test that cannot read at all is a skip. Its waits are measured, never guessed. Full: docs/invariants/first-officer-c680.md#foc-9
- [FOC-10] Line Up presses NAV only while the crew seat's PFD nav source is the FMS and the FMS has an active leg (`C680FoStateEvaluator.FmsNavReadyField`); otherwise the flight director stays the Captain's line. On LOC the same press arms the localizer. Full: docs/invariants/first-officer-c680.md#foc-10
- [FOC-11] "Auto-manage flaps" (`C680FlapSchedule`) uses only speeds the aircraft gives (`C680FlapNumbers`: the Flap Speeds page, the Configuration limits, V2 as set), never a number of BA's; unread holds the flaps, full waits for the gear down and locked, and a go-around or an unset V2 leaves them to the Captain. Full: docs/invariants/first-officer-c680.md#foc-11
