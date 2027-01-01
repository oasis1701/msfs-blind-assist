---
paths:
  - "MSFSBlindAssist/Services/NavRadioFormat.cs"
  - "MSFSBlindAssist/SimConnect/*.cs"
  - "MSFSBlindAssist/MainForm*.cs"
  - "MSFSBlindAssist/Utils/ReadoutFormat.cs"
  - "MSFSBlindAssist/Utils/PanelRowRules.cs"
  - "tests/MSFSBlindAssist.Tests/**/*CalcPath*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*FreshRead*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*RequestId*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*BridgeProbe*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SimConnectId*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SimConnectPureLogic*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*OwnAircraftFilter*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*DeliveryLogPolicy*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*ValueChangeTolerance*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*WakeableDelay*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*ReadoutFormat*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*PanelRowRules*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*EwdMessageLookup*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*ControlStateHook*.cs"
  - "MSFSBlindAssist/Forms/SimPerformanceForm.cs"
  - "MSFSBlindAssist/Services/SimPerformance/**"
  - "tests/MSFSBlindAssist.Tests/**/*SimPerformance*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*CpuLoad*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*FrameRateMeter*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GpuCounterInstance*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SimStateTracker*.cs"
---
# Core SimConnect and MainForm rules

Loaded when Claude reads matching code. Background: docs/architecture.md. Full text of each rule: docs/invariants/core-simconnect.md.

- [SIM-1] The SimConnect data-definition budget is 1000 per connection; never register a var as BOTH an individual def AND a batch-covered def — a Continuous+IsAnnounced var skips its individual registration and reads the shared batch cache. Full: docs/invariants/core-simconnect.md#sim-1
- [SIM-14] The status-display auto-refresh repaint must be a LEADING-edge one-shot coalesce, never a restart-per-push trailing debounce, which starves under high-frequency PFD/ISIS streams. Full: docs/invariants/core-simconnect.md#sim-14
- [SIM-15] `UpdateDisplayText` must always refresh `displayValues` from `GetCachedVariableValue` first; cached `displayValues` alone go stale for any def whose `ProcessSimVarUpdate` returns `true`. Full: docs/invariants/core-simconnect.md#sim-15
- [SIM-16] The per-event "is this var in any panel display" gate must use the cached `GetDisplayVarNamesCached()` HashSet — never call a def's `GetPanelDisplayVariables()` per SimVar event; it rebuilds its whole dictionary every call. Full: docs/invariants/core-simconnect.md#sim-16
- [SIM-20] Never add a `SimConnectManager.SendEvent` caller off the UI thread (`Task.Run`, a pool timer, after `ConfigureAwait(false)`): it maps each new event name into the unlocked `eventIds` Dictionary, bumping a non-atomic `nextEventId`. Marshal first, or `await` the delay on the UI thread. The FBW A320's `DeferReadback` sends are a known race. Full: docs/invariants/core-simconnect.md#sim-20
- [SIM-21] Pause announcements read Pause_EX1 bit by bit (`SimStateTracker`): 8 is the Esc menu pause, 4 active pause. Never speak the full-pause bit 1, which MSFS 2024 raises on its own while loading and after entering the cockpit; speak nothing while the "Sim" event says no flight runs; seed silently on every connection. Full: docs/invariants/core-simconnect.md#sim-21

Mirrored from waypoint-flight-director.md (they govern SimConnectManager, SimVarDefinition and MainForm.Announcers code; change them there and here together):
- [WFD-5] New `VisualGuidanceData` fields are APPENDED after `AUTOPILOT MASTER` (so far `AIRSPEED INDICATED`, `VELOCITY WORLD Y`), never inserted or reordered; AP-mute detection ORs it with the cached `A32NX_AUTOPILOT_1/2_ACTIVE` vars, which the FBW Airbuses drive instead of the stock simvar. Full: docs/invariants/waypoint-flight-director.md#wfd-5
- [WFD-12] `TURN_COORDINATOR_BALL` stays `DeferredSubscription` (it streams only while Ctrl+K is on), unlike always-on `G_FORCE`; both branches sit at the TOP of `HandleSpecialAnnouncements`. Full: docs/invariants/waypoint-flight-director.md#wfd-12
- [WFD-16] The FD's projected crossing altitude steers on `VisualGuidanceData.VerticalVelocityFPM` (`VELOCITY WORLD Y`, true, + up), never on `VerticalSpeedFPM` (`VERTICAL SPEED`), the indicated VSI-filtered figure that lagged the DA40 by ~2 s; visual guidance keeps that one, which it was measured on ([VG-18]). Full: docs/invariants/waypoint-flight-director.md#wfd-16
