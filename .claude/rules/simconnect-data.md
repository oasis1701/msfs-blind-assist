---
paths:
  - "MSFSBlindAssist/SimConnect/SimConnectManager*.cs"
  - "MSFSBlindAssist/SimConnect/FreshReadPolicy.cs"
  - "MSFSBlindAssist/SimConnect/FreshReadWaiters.cs"
  - "MSFSBlindAssist/SimConnect/UiThreadGate.cs"
  - "MSFSBlindAssist/SimConnect/ContinuousBatchLayout.cs"
  - "MSFSBlindAssist/SimConnect/GenericBatch.cs"
  - "MSFSBlindAssist/SimConnect/SimVarDefinitions.cs"
  - "MSFSBlindAssist/SimConnect/DeliveryLogPolicy.cs"
  - "MSFSBlindAssist/SimConnect/CameraReadWaiters.cs"
  - "MSFSBlindAssist/SimConnect/MobiFlightWasmModule.cs"
  - "tests/MSFSBlindAssist.Tests/**/*FreshRead*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*UiThreadGate*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*RequestId*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*SimConnectId*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*ValueChangeTolerance*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*DeliveryLogPolicy*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*CameraReadWaiters*.cs"
---
# SimConnect data definitions and requests rules

Loaded when Claude reads matching code. Background: docs/architecture.md. Full text of each rule: docs/invariants/simconnect-data.md.

- [SIM-2] `SetupDataDefinitions` must register bulk/batch vars LAST, after the fixed/critical defs (AIRCRAFT_INFO/ATC/position), so a def-count overflow degrades gracefully instead of stranding aircraft detection. Full: docs/invariants/simconnect-data.md#sim-2
- [SIM-3] Watch `registration.log`'s `approxTotalDefs`; never let a new var push a connection's total definitions near/over 1000 without splitting to a second SimConnect connection. Full: docs/invariants/simconnect-data.md#sim-3
- [SIM-4] `RequestVariable(key, forceUpdate:true)` must also work for batch-covered vars: `ProcessContinuousBatch` must consult `forceUpdateVariables`, or a forced re-read of an unchanged batch value silently no-ops. Full: docs/invariants/simconnect-data.md#sim-4
- [SIM-5] `SimConnectManager.RequestVariable` must stay safe from ANY thread: off the UI thread it POSTS itself there (`UiThreadGate`; a post refused at shutdown is dropped, never run inline). Never read `continuousVariableIndexMap` or issue `RequestDataOnSimObject` from a pool thread directly. Full: docs/invariants/simconnect-data.md#sim-5
- [SIM-6] Request ids 341–348 (camera reads), 505–508 (guidance frames) and 600–607 (ground-traffic sweeps) are reserved: never assign one elsewhere, and grep for raw `(DATA_REQUESTS)` casts before choosing a new id, because a reused id REPLACES the existing request. Pinned by `GroundTrafficRequestIdTests` and `CameraReadWaitersTests`. Full: docs/invariants/simconnect-data.md#sim-6
- [SIM-7] A delivered value is a CHANGE only past its `SimVarDefinition.ChangeTolerance` (else the shared 0.001), through the one `SimConnectManager.IsValueChange`; never widen it for a var whose reader acts on a small cumulative change, or one `Md11SeedGate` counts. Full: docs/invariants/simconnect-data.md#sim-7
- [SIM-19] A SIM_FRAME + CHANGED own subscription is seeded by a ONCE on `FreshReadPolicy.SeedRequestId` (def id + 900000, no map) only once `OnRecvSimobjectData` is attached (`SeedSimFrameSubscriptions` after `SetupEvents`, after re-registration): `SetupDataDefinitions`' `DoEvents` drains earlier answers. A seed answers no fresh-read waiter. Full: docs/invariants/simconnect-data.md#sim-19
- [SIM-30] Visual guidance's vertical speed (`VisualGuidanceData.VerticalSpeedFPM`) is `VELOCITY WORLD Y`, the true one, never `VERTICAL SPEED`: that is the gauge, about 1 s late on airliners and several on the COWS DA40, so the flare's cue worked on an old descent rate. Full: docs/invariants/simconnect-data.md#sim-30
- [DCK-34] A SimConnect heading (`PLANE HEADING DEGREES TRUE`/`MAGNETIC`) arrives in the unit its `AddToDataDefinition` asks for: degrees in the position, AI-traffic, visual-guidance and flare definitions, radians in the hotkey, take-off and hand-fly ones, converted once on receipt. Never convert `AircraftPosition.HeadingMagnetic` again. Full: docs/invariants/simconnect-data.md#dck-34

Mirrored from md11-controls.md, md11.md, surroundings.md, gsx-remote.md and a300-displays.md (they govern SimConnectManager code; change them there and here together):
- [MD11-8] A walked control's state var is consumed by `ProcessSimVarUpdate` during the walk, so no forced read reaches MainForm's combo refresh mid-walk; the walker reads via `ReadFreshAsync` on the read's OWN request id, never the subscription's, and SIM_FRAME subscriptions are seeded. (more: see full) Full: docs/invariants/md11-controls.md#md11-8
- [MD11-9] Every spoken MD-11 read-back verdict reads through `SimConnectManager.ReadFreshAsync`, never a fixed sleep and the cache, and speaks only on a DELIVERED value; `FeedbackDelayMs` is a deadline inside `Md11AnnouncementGate.EchoWindowMs`, never clamp the guard's settle. (more: see full) Full: docs/invariants/md11-controls.md#md11-9
- [MD11-17] The `MD11MCDU` subscription never delivers the current page, so `RequestAll` keeps a start-up ONCE snapshot on a DIFFERENT request id. The window restores the cursor by ROW IDENTITY and polls only while visible; ONE `Md11McduDataManager` per connection. (more: see full) Full: docs/invariants/md11.md#md11-17
- [SUR-10] The surface-change callout (`SurfaceChangeGate`) has its own switch, is not behind `SuppressCheck`, speaks only a surface FAMILY change confirmed by `ConfirmMetres` from its first reading; other `lastKnownPosition` writers must carry the surface fields forward (more: see full). Full: docs/invariants/surroundings.md#sur-10
- [GSX-20] "GSX available" for the `.ini` gate overlay, deice pads and profile stop positions is `GsxService.CouatlStarted` OR `SimConnectManager.GsxCouatlStartedLVar`, never the Remote flag alone; `GsxService` itself still touches SimConnect nowhere. Full: docs/invariants/gsx-remote.md#gsx-20
- [A300-4] The MCDU screens are client data `iniAirbusMCDU_1`/`_2`, published only while `L:INI_MCDU_OPTION` is 1: `EnsureMcduExport` sends it on EVERY open and after a load. One `A300McduDataManager` per connection, snapshot on a DIFFERENT request id; read glyphs via `A300McduText.Glyph`; ONE key queue; never CLR an empty scratchpad. (more: see full) Full: docs/invariants/a300-displays.md#a300-4

Mirrored from variable-definitions.md (they govern the `SimVarDefinition` fields SimVarDefinitions.cs declares and the name sort in ContinuousBatchLayout.cs; change them there and here together):
- [VAR-6] Never add a Continuous+IsAnnounced monitoring var to `BuildPanelControls()` merely to register it; the one exception is a var that IS a panel control's own read-back (the speed-brake levers), and a `RefreshControlWhenDefHandled` predicate must never accept values a lever sweeps through. Full: docs/invariants/variable-definitions.md#var-6
- [VAR-7] Two var keys may share a `Name`, but NEVER when both are `Continuous` and batched: the batch sorts by name, so duplicates shift every later struct slot. Use ONE var and derive extra announcements, or exclude a copy from the batch (`VarNameCollisionTests`). Full: docs/invariants/variable-definitions.md#var-7
- [VAR-9] A var `ProcessSimVarUpdate` consumes silently (a hotkey-readout or dialog cache, never spoken) must also set `ExcludeFromMonitorManager = true` (HS787: list it in `CacheOnlyVariables`), or it earns a Ctrl+M checkbox that mutes nothing. Full: docs/invariants/variable-definitions.md#var-9

Mirrored from inibuilds-a350-presentation.md (it governs the optional `PanelLabel` SimVarDefinitions.cs declares; change it there and here together):
- [A350-25] A side's panel labels its rows by `SimVarDefinition.PanelLabel` (`A350PanelLayout.PanelLabelFor`: side dropped), only in that panel (label, relabel, status line, a Panel press's "pressed"); announcements, Ctrl+M, hotkeys, windows, logs, the First Officer keep `DisplayName` with its side; no two rows of a panel share a label. Full: docs/invariants/inibuilds-a350-presentation.md#a350-25

Mirrored from flight-planning-efb.md (they govern the ILS guidance report `ProcessILSGuidance` speaks through `IlsGuidanceText`; change them there and here together):
- [EFB-13] A runway end's localizer is named only by `LandingAidText.Name` (alone, or via `Describe`): "ILS" only when its row has glideslope data (gs_range or gs_pitch above 0, never its name or ILSData's 3.0 default), "Localizer" when not, and type "A", "L" or "I" (`LandingAidText.OffsetFacility`) as LDA or IGS, never ILS or Localizer. Full: docs/invariants/flight-planning-efb.md#efb-13
- [EFB-14] A localizer's spoken course is the approach chart's, `PublishedLocalizerCourse.Select` over the airport's procedure legs, and `LandingAidText.MagneticCourse` only when no procedure flies it: in an MSFS 2024 build ils.mag_var is today's variation, and true less it was off the chart for 57% of localizers. Full: docs/invariants/flight-planning-efb.md#efb-14
