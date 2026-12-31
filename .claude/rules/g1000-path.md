---
paths:
  - "MSFSBlindAssist/Aircraft/G1000/G1000PathReadout.cs"
  - "MSFSBlindAssist/SimConnect/G1000PathData.cs"
  - "MSFSBlindAssist/SimConnect/SimConnectManager.G1000Path.cs"
  - "tests/MSFSBlindAssist.Tests/**/G1000PathReadoutTests.cs"
---
# G1000 path readout rules (output Ctrl+N)

Every aircraft on the stock G1000. Full text of each rule: docs/invariants/g1000-path.md.

- [G1P-1] Ctrl+N says the AIRCRAFT's place ("2 feet below glidepath"), never the path's, never "high" or "low". Only `G1000PathReadout` turns the sim's signs into words: they disagree (cross track negative right, CDI positive left of the front course, both path deviations positive BELOW). Full: docs/invariants/g1000-path.md#g1p-1
- [G1P-2] A figure can outlive its path: a glidepath needs a service level and a distance over 0; a VNV path is active or, on GPS only, has a bottom of descent ahead (`G1000PathData.BottomOfDescentMetres`); a cross track of exactly 0 is no course. Full: docs/invariants/g1000-path.md#g1p-2
- [G1P-3] SimConnect fills `G1000PathData` by position: `G1000PathData.Fields` stays in the struct's order, and its L:vars are read as "number" (metres). Full: docs/invariants/g1000-path.md#g1p-3
