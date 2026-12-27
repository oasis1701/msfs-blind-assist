---
paths:
  - "MSFSBlindAssist/Resources/coherent-a350-ois-agent.js"
  - "MSFSBlindAssist/Forms/FBWA380/FbwEfbForm.cs"
  - "tools/a350-ois-test/**"
---

# iniBuilds A350 rules, continued: the OIS's dialogs and panels

Loaded when Claude reads matching code, beside inibuilds-a350-presentation.md (which has no room left). Background: docs/inibuilds-a350.md. Full text of each rule: docs/invariants/inibuilds-a350-ois.md.

- [A350-65] A dialog or panel the OIS opens over a page is titled by an item whose key starts `ois-panel:`, one of its own even where two share a title: the window (`FbwEfbForm`) takes the focus into it, and back, by that key alone. One that covers its page is in `A.isModal` and read alone; `.paused-overlay` (RESUME FLIGHT) is always read, first. Full: docs/invariants/inibuilds-a350-ois.md#a350-65
