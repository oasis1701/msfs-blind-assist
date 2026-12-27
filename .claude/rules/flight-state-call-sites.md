---
paths:
  - "MSFSBlindAssist/Aircraft/A350/A350ModuleWatchdog.cs"
  - "MSFSBlindAssist/Aircraft/A350/Display/A350DisplayService.cs"
  - "MSFSBlindAssist/Aircraft/IniBuildsA350Definition.Announcements.cs"
  - "MSFSBlindAssist/Forms/FirstOfficer/FirstOfficerForm.cs"
  - "MSFSBlindAssist/Services/AirportSurroundingsMonitor.cs"
  - "MSFSBlindAssist/Services/GroundTrafficMonitor.cs"
  - "MSFSBlindAssist/Services/GroundTrafficSimSource.cs"
  - "MSFSBlindAssist/Services/BBS757/Bbs757DisplayEnvironment.cs"
  - "MSFSBlindAssist/Services/PMDG/Pmdg737*Environment.cs"
---
# Flight state and aircraft identity rules for the code that asks for them

MIRRORS: copied word for word from core-simconnect.md, whose globs leave these files out; change both together (ClaudeContextBudgetTests checks).

- [SIM-22] Whether a flight runs (`FlightRunning`) is the "Sim" event AND `CAMERA STATE` (`SimStateTracker.IsMenuCamera`), never "Sim" alone: MSFS 2024 keeps "Sim" at 1 and the last aircraft's title at its main menu and world map. Speech on a timer or from the position asks it first, a key answers; `SIM_ON_GROUND` goes through `GroundStateGate`. Full: docs/invariants/core-simconnect.md#sim-22
- [SIM-23] The aircraft's title, ATC model and wing span are taken again when another aircraft loads (`SimConnectManager.TryAnnounceConnection`, `TakeIdentity`: silent, never the connect pipeline), and asked for once more as its flight begins; never drop the answers because the connection is complete: stands and docking then went by the old aircraft. Full: docs/invariants/core-simconnect.md#sim-23