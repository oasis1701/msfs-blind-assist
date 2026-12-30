---
paths:
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Xls*.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Magnetos.cs"
  - "MSFSBlindAssist/Aircraft/DA40/CowsDA40Definition.Priming.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40Priming.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40RedBox.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40CylinderState.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40MagnetoCheck.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40MagnetoSettle.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40InstrumentBands.cs"
  - "MSFSBlindAssist/Aircraft/DA40/DA40LeverSettle.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40Xls*Tests.cs"
  - "tests/MSFSBlindAssist.Tests/**/DA40CylinderBaselineTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/DA40CylinderStateTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/DA40MagnetoCheckTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/DA40MagnetoSettleTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/CowsDA40MagnetoCrankBounceTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/DA40PrimingTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/DA40RedBoxTests.cs"
  - "tests/MSFSBlindAssist.Tests/**/DA40InstrumentBandsTests.cs"
---
# COWS DA40-XLS engine rules

Loaded with the XLS Lycoming code. Background: docs/da40-xls-variables.md. Full text of each rule: docs/invariants/da40-xls-engine.md.

- [DA40X-1] The XLS engine has its own measured panels: `STARTER_SPAD:1` cranks (STARTER_SWITCH 4 does not), `THROTTLE_LEVER` is a read-only mirror, red box and fouling are per-cylinder INDEXED variables recomputed from their inputs, and there is no detonation call-out. Full: docs/invariants/da40-xls-engine.md#da40x-1
- [DA40X-2] Cycling the propeller is an XLS run-up item only; the NG's place for it is the ECU test. Full: docs/invariants/da40-xls-engine.md#da40x-2
- [DA40X-3] `L:AUTOMIXTURE` is detected, never set, ramped in fifths: announce only its settled edge. With it set the engine cannot flood and Set Best Mixture snaps to 72%. Full: docs/invariants/da40-xls-engine.md#da40x-3
- [DA40X-4] The XLS spells block and oil damage WITHOUT an index (`DAMAGE_BLOCK`, `DAMAGE_OIL`, `HEALTH_OIL`); the NG's indexed names are phantoms there. `DAMAGE_REDBOX_*:n` stay unshown. Full: docs/invariants/da40-xls-engine.md#da40x-4
- [DA40X-5] The XLS performance-variation set (Simulation > Engine Variation) is the only channel for an engine that will not start with everything set correctly; an all-zero spread is zero fuel, and `ENG_MAG_FOUL_PWR` 0 is a clean plug. Full: docs/invariants/da40-xls-engine.md#da40x-5
- [DA40X-6] Where the XLS gauge's arc and the AFM disagree, the GAUGE wins (oil temperature); the one exception is oil pressure, where `DA40InstrumentBands` takes the AFM's 97 over a `panel.xml` typo. Full: docs/invariants/da40-xls-engine.md#da40x-6
- [DA40X-7] Indication failures are per airframe: the XLS has twelve of its own (tach, MAP, flow, fuel pressure, CHT and EGT per cylinder) and none of the NG's gearbox, coolant or fuel-temperature ones. Full: docs/invariants/da40-xls-engine.md#da40x-7
- [DA40X-8] On the XLS `FAILURES_OIL` and `FAILURES_CYL:n` act only inside the Damage template, gated on `DAMAGE_ENABLED`: the Engine Failures panel reports that (`XlsDamageGatedFailures`, pinned against the package) and never enforces it. Full: docs/invariants/da40-xls-engine.md#da40x-8
- [DA40X-9] The model's shock-cooling line has no hysteresis: `ShockCoolingCallout` names an episode once (the cylinders crossing within `GatherMs`), then only a cylinder that newly joins, never one leaving, until `EpisodeEndMs` clear. Full: docs/invariants/da40-xls-engine.md#da40x-9
- [DA40X-10] Set Best Mixture is read back once (`BestMixtureSettle`), when the aircraft's flag goes off or the lever stands still; the walk stays silent. The engine stopping, or MSFSBA setting the mixture, ends it silently and must clear `MIXTURE_SET_BEST`, which the model leaves set. Full: docs/invariants/da40-xls-engine.md#da40x-10
- [DA40X-11] While `STARTER_SPAD:1` cranks, the XLS key bounces START → BOTH every second: `NoteMagnetoChange` claims a move into START and START back to BOTH (silent, the crank speaks for itself); every other key position stays the generic announcer's. Full: docs/invariants/da40-xls-engine.md#da40x-11
- [DA40X-12] The mag-check drop is read when the needle settles (`DA40MagnetoSettle`: no move over 10 RPM for 1.5 s, at least 2 s, at most 8 s), never at a fixed time, against the BOTH sample from before the key's own batch (`BaselineRpm`): live, 90 was spoken for 120. Full: docs/invariants/da40-xls-engine.md#da40x-12
- [DA40X-13] The mixture and propeller levers speak once where they come to rest (`DA40LeverSettle`), never as they move; the throttle stays silent. Our writes go through `NoteLeverSetByUs`; a routine that speaks for a lever goes in `LeverSpokenElsewhere`. The levers and the flags that silence them are read per frame (`FastLever`), never batched. Full: docs/invariants/da40-xls-engine.md#da40x-13
- [DA40X-14] Turning the XLS key to OFF, R, L or BOTH must let go of the starter in the same write (`MagnetoKeyWrite`): while `STARTER_SPAD:1` is set the model puts the key back in START and cranks on, engine running or not. Full: docs/invariants/da40-xls-engine.md#da40x-14
- [DA40X-15] With the Lean Assist on, Shift+P starts with `LeanReadout`: the cylinder that peaked FIRST, as COWS's checklist leans by, never the hottest or last. Before a peak it says "No peak yet", as a climbing cylinder is always at its highest. No air/fuel ratio, no advice; assist off, no change. Full: docs/invariants/da40-xls-engine.md#da40x-15

Mirrored from da40-avionics.md (it governs `FahrenheitDifferenceText` in CowsDA40Definition.Units.cs, called from the Xls mixture rows; change it there and here together):
- [DA40A-23] A temperature DIFFERENCE renders through `FahrenheitDifferenceText`, scaled by 5/9 and never offset by 32; `TryUnitText` converts absolute readings only. Full: docs/invariants/da40-avionics.md#da40a-23
