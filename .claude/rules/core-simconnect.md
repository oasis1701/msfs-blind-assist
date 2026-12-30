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
  - "MSFSBlindAssist/Services/GroundStateGate.cs"
  - "MSFSBlindAssist/Services/GroundStateChange.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GroundStateGate*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GroundStateChange*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GuidanceAfterReconnect*.cs"
---
# Core SimConnect and MainForm rules

Loaded when Claude reads matching code. Background: docs/architecture.md. Full text of each rule: docs/invariants/core-simconnect.md.

- [SIM-1] The SimConnect data-definition budget is 1000 per connection; never register a var as BOTH an individual def AND a batch-covered def — a Continuous+IsAnnounced var skips its individual registration and reads the shared batch cache. Full: docs/invariants/core-simconnect.md#sim-1
- [SIM-14] The status-display auto-refresh repaint must be a LEADING-edge one-shot coalesce, never a restart-per-push trailing debounce, which starves under high-frequency PFD/ISIS streams. Full: docs/invariants/core-simconnect.md#sim-14
- [SIM-15] `UpdateDisplayText` must always refresh `displayValues` from `GetCachedVariableValue` first; cached `displayValues` alone go stale for any def whose `ProcessSimVarUpdate` returns `true`. Full: docs/invariants/core-simconnect.md#sim-15
- [SIM-16] The per-event "is this var in any panel display" gate must use the cached `GetDisplayVarNamesCached()` HashSet — never call a def's `GetPanelDisplayVariables()` per SimVar event; it rebuilds its whole dictionary every call. Full: docs/invariants/core-simconnect.md#sim-16
- [SIM-20] Never add a `SimConnectManager.SendEvent` caller off the UI thread (`Task.Run`, a pool timer, after `ConfigureAwait(false)`): it maps each new event name into the unlocked `eventIds` Dictionary, bumping a non-atomic `nextEventId`. Marshal first, or `await` the delay on the UI thread. The FBW A320's `DeferReadback` sends are a known race. Full: docs/invariants/core-simconnect.md#sim-20
- [SIM-21] Pause announcements read Pause_EX1 bit by bit (`SimStateTracker`): 8 is the Esc menu pause, 4 active pause. Never speak the full-pause bit 1, which MSFS 2024 raises on its own (loads, entering the cockpit); speak nothing while "Sim" says no flight runs or the camera shows MSFS 2024's menus or a load; seed silently on every connection. Full: docs/invariants/core-simconnect.md#sim-21
- [SIM-25] A `COMException` out of `ReceiveMessage` is never only logged: a crashed or killed simulator sends no quit message, and that one failed read is all that tells of it. `DropIfConnectionDead` asks the same connection again and disconnects if that fails too; one failure alone proves nothing. Full: docs/invariants/core-simconnect.md#sim-25
- [SIM-22] Whether a flight runs (`FlightRunning`) is the "Sim" event AND `CAMERA STATE` (`SimStateTracker.IsMenuCamera`), never "Sim" alone: MSFS 2024 keeps "Sim" at 1 and the last aircraft's title at its main menu and world map. Speech on a timer or from the position asks it first, a key answers; `SIM_ON_GROUND` goes through `GroundStateGate`. Full: docs/invariants/core-simconnect.md#sim-22
- [SIM-23] The aircraft's title, ATC model and wing span are taken again when another aircraft loads (`SimConnectManager.TryAnnounceConnection`, `TakeIdentity`: silent, never the connect pipeline), and asked for once more as its flight begins; never drop the answers because the connection is complete: stands and docking then went by the old aircraft. Full: docs/invariants/core-simconnect.md#sim-23
- [SIM-26] Guidance belongs to its flight: `SimConnectManager.FlightLeft` (main menu or world map, once per flight) ends taxi, docking and visual guidance, takeoff assist and hand fly without a word. Never on a load (camera 30, Restart's too), "Sim" 0 or a pause: closing the pause menu flashes the main menu's camera, which must stand `MenuStandsMs`. Full: docs/invariants/core-simconnect.md#sim-26
- [SIM-27] Guidance goes on after a reconnect: `GuidanceStreams` keeps what is wanted (told before any `IsConnected` guard), `ResumeGuidanceStreams` asks again once `FlightRunning`, `MainForm.OnConnectionLost` ends the tones; a new mode joins all. Full: docs/invariants/core-simconnect.md#sim-27
