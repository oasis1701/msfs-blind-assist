---
paths:
  - "MSFSBlindAssist/Aircraft/A350/A350PanelLayout*.cs"
  - "MSFSBlindAssist/Aircraft/A350/A350PanelLamps.cs"
  - "MSFSBlindAssist/Aircraft/A350/A350RmpAudioLights.cs"
  - "MSFSBlindAssist/Aircraft/A350/A350LightSummary.cs"
  - "MSFSBlindAssist/Aircraft/IniBuildsA350Definition.cs"
  - "tests/MSFSBlindAssist.Tests/A350/A350*Panel*Tests.cs"
---
# iniBuilds A350 rules: the panel layout

Loaded when Claude reads the code that lays out the A350's panels, beside inibuilds-a350.md and inibuilds-a350-presentation.md (which have no room left). Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350-panels.md.

- [A350-44] One app panel per cockpit panel, ordered as the First Officer's flows touch them (`A350PanelLayout.PanelOrder`): one both pilots work holds both, shared rows first, then the captain's, then the first officer's (`SideRank`), each named for its pilot; only the oxygen masks split by seat (`SidePanels`). Never split by side. Full: docs/invariants/inibuilds-a350-panels.md#a350-44
- [A350-45] A control has no row only when it has no function in the sim (`A350PanelLayout.NoFunctionControls`): what its event writes, nothing in the aircraft reads but its own click sound, lamp or animation. One that moves a cockpit object (seats, tables, shades) keeps its row. Full: docs/invariants/inibuilds-a350-panels.md#a350-45
- [A350-46] A slider row says its unit only in its panel label (`IniBuildsA350Definition.SetPanelLabels`: "(percent)", `A350PanelLayout.SliderUnit`), never in `DisplayName`; a temperature selector is a list of its tooltip's eleven band words (`TemperatureSelectors`), a value between bands reading the band under it (`TemperatureBand`). Full: docs/invariants/inibuilds-a350-panels.md#a350-46
- [A350-47] On a panel named for one unit (`A350PanelLayout.PanelWords`: ECAM Control Panel, ISIS, five more) a row's, light's and status line's panel label drops the unit's word and keeps its pilot (`PanelLabelFor`: "Captain ECAM clear" is "Captain clear"), never down to a bare "Light" or "Option"; outside the panel the name stays whole. Full: docs/invariants/inibuilds-a350-panels.md#a350-47
- [A350-48] An RMP audio panel's status display is two lines, never one per light (`A350RmpAudioLights`): "Microphone" and "Reception" name the channels whose light is lit, in the panel's order, "none" with none lit, "--" while one is unread. Its 22 lights stay variables: a key's label and a turning light's sentence read them. Full: docs/invariants/inibuilds-a350-panels.md#a350-48
- [A350-49] The ECAM Control Panel's status display names its 14 page keys' lights on one line (`A350LightSummary.For`: "Page key lights: BLEED, HYD", "none" with none lit), last before the SD page; each key's row reads its own light. Sum lights up only where a row of their panel reads each one and the owner agreed: any other keeps its line. Full: docs/invariants/inibuilds-a350-panels.md#a350-49
- [A350-50] A light both pilots' keys share (one rule lights both lamps: ECAM CLR, ATC MSG, AUTOLAND) is ONE status line on their panel, the captain's lamp's, labeled by its spoken name without a pilot (`IniBuildsA350Definition.SetPanelLabels`); the first officer's lamp stays a variable. The master lights, a variable each, keep a line each. Full: docs/invariants/inibuilds-a350-panels.md#a350-50
