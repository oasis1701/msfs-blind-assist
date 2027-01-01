---
paths:
  - "MSFSBlindAssist/Aircraft/Citation680/SkywardC680Definition.Announce.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/C680Settle.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/C680CasLamps.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/C680YawDamperGround.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/SkywardC680Definition.Glareshield.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/SkywardC680Definition.LeftTilt.cs"
  - "tests/MSFSBlindAssist.Tests/**/*C680Announce*.cs"
---
# Skyward Citation Sovereign+ (C680) announcement rules

How the C680's own announcers speak: the settled values, the gear line, the fire said once, the reversers, the yaw damper on the ground. The aircraft's other rules: citation680.md. Full text of each rule: docs/invariants/citation680-announce.md.

- [C680-45] A value that moves while set (radio, squawk, baro, course, target, trim, reverser) is marked `Settle` and speaks through `C680Settle` once held `SettleMs` (over the 1 Hz batch): baseline first, one line, its Ctrl+M mute checked in the flush; not the generic path, nor what a dialog (`MarkSpokenByUs`) or touchscreen window just said. Full: docs/invariants/citation680-announce.md#c680-45
- [C680-46] The gear speaks what the EIS GEAR gauge shows, from GEAR CENTER/LEFT/RIGHT POSITION (`C680GearIndication`), never the lever or `L:SW_SOV_HANDLING_GEAR_LOCKED`: "in transit" once as the legs leave an end, the end state once all three hold still; one Ctrl+M row "Gear" (`C680_GEAR_IND`). Full: docs/invariants/citation680-announce.md#c680-46
- [C680-47] A light the CAS has a message for (`SaidByCas`, message and side) is spoken by the definition, never the generic path (`C680CasLampVoice`): quiet while the CAS shows that line unmuted, said when the CAS cannot or posts nothing within `WaitMs`; the voice that said Lit says Out. Never mark a light the CAS has no message for. Full: docs/invariants/citation680-announce.md#c680-47
- [C680-48] A thrust reverser is read from the vendor's door position `L:SW_SOV_LH/RH_THRUST_REV_ASSY` (-1 overstowed, 0 stowed, 100 deployed, the EIS's T/R DEPLOY source), never the stock nozzle percent: "Deployed" / "Stowed", settled. Full: docs/invariants/citation680-announce.md#c680-48
- [C680-50] The yaw-damper ground line (`C680YawDamperGround`) is judged per batch from the cache (`CheckYawDamperOnGround`): the base ground speed never reaches the definition's update hook, MainForm's ground-speed announcer ends it. Speech only, its own Ctrl+M row; the line never switches the YD (a First Officer flow may). Full: docs/invariants/citation680-announce.md#c680-50
