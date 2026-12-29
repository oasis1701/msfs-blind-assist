---
paths:
  - "MSFSBlindAssist/Aircraft/A350/A350BtvArming.cs"
  - "MSFSBlindAssist/Forms/A350/A350NdWindow.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350BtvArming*.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350NdWindow*.cs"
---
# iniBuilds A350 rules: arming BTV

Loaded when Claude reads the ND window's BTV arming code, beside inibuilds-a350.md (which holds its other rules, [A350-23] among them, and has no room left). Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350-btv.md.

- [A350-51] With BTV armed, Arm exit presses A/BRK off before it types the new exit and on after it (`A350BtvArming.ArmSteps`): the aircraft wipes the exit when A/BRK goes off on BTV, so off and on after the entry arms BRK MED. On a level the entry comes first, then off and on. Full: docs/invariants/inibuilds-a350-btv.md#a350-51
- [A350-52] Arm exit presses A/BRK only after reading BTV EXIT AT for the typed distance (`A350BtvArming.EntryOf`): a field left as it stood did not take it: typed once more, then said, A/BRK not pressed. Any other reading goes on: never a refusal on an unseen form. A tab just clicked is read until drawn (`LandingTabHoldsWithinAsync`). Full: docs/invariants/inibuilds-a350-btv.md#a350-52
- [A350-53] The Landing runway box lists the ARRIVAL airport's runways as the aircraft has them (`A350NdWindow.FillRunwaysAsync`). Arm runway clicks such a runway on the map only when `A350BtvArming.MapShows` finds that airport on the ND: on the ground Plan shows the departure's map, where the name is another runway. Else it says so, no click. Full: docs/invariants/inibuilds-a350-btv.md#a350-53
