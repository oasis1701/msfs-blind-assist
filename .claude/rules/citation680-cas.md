---
paths:
  - "MSFSBlindAssist/Aircraft/Citation680/C680CasDiff.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/C680CasMonitor.cs"
  - "MSFSBlindAssist/Aircraft/Citation680/SkywardC680Definition.Cas.cs"
  - "MSFSBlindAssist/Forms/Citation680/C680CasForm.cs"
  - "MSFSBlindAssist/Resources/coherent-c680-cas-agent.js"
  - "tests/MSFSBlindAssist.Tests/**/*C680Cas*.cs"
  - "tools/c680-efb-test/cas-agent.test.js"
---
# Skyward Citation Sovereign+ (C680) CAS rules

How the C680's CAS monitor reads and speaks the PFD's crew alerting list. The aircraft's other rules: citation680.md. Full text of each rule: docs/invariants/citation680-cas.md.

- [C680-14] The CAS monitor is queued; a baseline says only warnings and cautions (`C680CasDiff.BaselineAlerts`); reconnects re-read nothing. Full: docs/invariants/citation680-cas.md#c680-14
- [C680-51] The CAS is read from the PFD's own `CasSystem` (every message, its uuid, acknowledged, inhibited), never only the screen's 12 lines; `C680CasTracker` keys a message by severity and alert: a side change is one line, and one an inhibit hides is frozen, its real changes said once the inhibit ends. Full: docs/invariants/citation680-cas.md#c680-51
