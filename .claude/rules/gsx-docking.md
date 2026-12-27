---
paths:
  - "MSFSBlindAssist/Services/Docking*.cs"
  - "MSFSBlindAssist/Services/Gsx/GsxOffset.cs"
  - "MSFSBlindAssist/Services/Gsx/GsxPy*.cs"
  - "MSFSBlindAssist/Services/Gsx/GsxStopOffsetResolver.cs"
  - "MSFSBlindAssist/Services/Gsx/GsxStopTable.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GsxPy*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GsxStopOffset*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GsxStopTable*.cs"
  - "MSFSBlindAssist/Services/DistanceFormatter.cs"
  - "MSFSBlindAssist/Settings/DistanceUnit.cs"
  - "tests/MSFSBlindAssist.Tests/**/*Docking*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*DistanceFormatter*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*DistanceUnit*.cs"
---
# Docking guidance: approach geometry, tones, completion and disengage rules

Loaded when Claude reads matching code. Background: docs/gsx.md. Full text of each rule: docs/invariants/gsx-docking.md.

- [DCK-17] The docking lateral cue must use the heading-error angle, never `CalculateCrossTrackError`, which yields +/-180 deg garbage when docking from behind. Full: docs/invariants/gsx-docking.md#dck-17
- [DCK-18] Never remove `DockingGeometry.ClampStopToOccupancy`; it takes DATUM points; the reach is half the stand's rectangle, else `gatedistancethreshold` (`OccupancyReachMetres`). It pulls back from beyond only a `.py`-shifted stop whose base lies inside, brings forward any stop further behind, and is a no-op for deice pads and navdata-only gates. Full: docs/invariants/gsx-docking.md#dck-18
- [DCK-19] Docking's lateral tone must use the runway-lineup PRECISION profile (`UpdateHeadingErrorWithThresholds`), never the width-scaled overload, whose MIN_SCALE clamp is too loose for parking. Full: docs/invariants/gsx-docking.md#dck-19
- [DCK-20] `DockingCompleted` must fire `taxiGuidanceManager.StopGuidance()` exactly once, with the event raised outside the docking lock, or taxi guidance stays stuck in LiningUp. Full: docs/invariants/gsx-docking.md#dck-20
- [DCK-21] Arrival ownership stays ENGAGE-LATCHED (docking `IsActive` = Docking or Stopped), never widened back to gate-set semantics, which left pilots silent when docking never engaged. Full: docs/invariants/gsx-docking.md#dck-21
- [DCK-22] `StopToleranceMetres` stays 0.3 m and `BeepNearMetres` must equal it (no beep plateau), or 2 m to stop sounds like the stop and pilots park short. Full: docs/invariants/gsx-docking.md#dck-22
- [DCK-23] Docking completion requires squareness (`DockingGeometry.IsSquare`, `StopMaxHeadingErrorDeg` 7 deg) as well as the 2 m cross gate; an askew arrival terminates like `IsLateralMiss`, never advising an in-place turn. Full: docs/invariants/gsx-docking.md#dck-23
- [DCK-24] A verified-good park CONCLUDES guidance: hold the "docked" tone `CompletedHoldToneSeconds` (3 s), then fall silent with a verbal closure; never restore hold-until-Stop, never hold any tone after an overshoot/askew stop. Full: docs/invariants/gsx-docking.md#dck-24
- [DCK-25] The concluded-park hold tone fades on a one-shot `Timer` armed at completion, NEVER a per-frame countdown (the completing frame can be the last); cancel it at both reset sites and dispose, non-blocking `Timer.Dispose()` only. Full: docs/invariants/gsx-docking.md#dck-25
- [DCK-27] Disabling docking or losing the gate mid-approach must fully `ResetLocked`, not just go silent, or `IsActive` stays latched and mutes taxi's steering tone. Full: docs/invariants/gsx-docking.md#dck-27
- [DCK-28] Takeoff-assist activation and `LandingRollout` entry must both call `SetDestinationGate(null)`, or a stale gate keeps docking `IsActive` and mutes the rollout tone. Full: docs/invariants/gsx-docking.md#dck-28
- [DCK-29] Docking's "Slow down." knob is `SlowDownSpeedKts` 3.0, not distance: never widen `SlowDownMetres` (6 m), or the one-shot is spent during normal deceleration. Full: docs/invariants/gsx-docking.md#dck-29
- [DCK-30] Docking's 1-knot speed callout stays QUEUED (`Announce`), placed LAST and skipped on a frame a one-shot fired; `EngageLocked` must `Arm(currentSpeed)`, never `Reset()`. Full: docs/invariants/gsx-docking.md#dck-30
- [DCK-32] MainForm must call `taxiGuidanceManager.SetSteeringToneSuppressed(dockingGuidanceManager.IsActive)` every frame so taxi and docking tones never pan at once. Full: docs/invariants/gsx-docking.md#dck-32
- [DCK-33] Hot paths must not regress: docking far-field math gated to <150 m or engaged, fired callout latches early-out, `TaxiAssistForm`'s gate list cached per ICAO, `SettingsManager.Save` writing outside its static lock. Full: docs/invariants/gsx-docking.md#dck-33
- [DCK-35] `DistanceFormatter` is display-only; guidance thresholds stay unit-native (metric). `GroundTrafficUseMetres` and `GroundDistanceUnit` are independent toggles: never fold them together. Full: docs/invariants/gsx-docking.md#dck-35
- [DCK-47] `GsxPyProfileReader` reads what Python would run (no comment lines, a function's last definition), and a stand takes its OWN group's entry (`GATE_E`, `E_PARKING`), then that group's `None` entry; never another group's same number. Full: docs/invariants/gsx-docking.md#dck-47
- [DCK-48] Never guess a GSX offset: `GsxPython` runs the profile's own code, a handler's `gate.setStopPositionOffset` replaces the `.py` offset, and one that cannot be read is null, never `GsxOffset.Zero`: docking then guides to the parking position, says so and never speaks "GSX docking complete". Full: docs/invariants/gsx-docking.md#dck-48
- [DCK-49] A stand's `stoptable` (GSX 4.1.3) replaces the `.py` offset, never a handler's: `GsxStopTable.For` goes ICAO type, major/minor, major, then `others` (type known) or `unrecognised`; a table that cannot be read or is missing is null, never `GsxOffset.Zero`. Full: docs/invariants/gsx-docking.md#dck-49
- [DCK-50] Where the profile gives a stand no stop function, table or handler offset (`GsxOffset.ByDoor`), GSX puts a DOOR on the stop, not the nosewheel: with a jetway the preferred one, unless it is over 15 m behind the nosewheel or the profile ignores it, else the one furthest ahead. Never the door where an offset was given, 0 included. Full: docs/invariants/gsx-docking.md#dck-50
- [DCK-46] A BAD ending (overshoot, lateral miss, askew) keeps docking fed: `NeedsPositionFeed` holds until a good park stands still, 300 m away, 10 min still (a pause is not), a new destination, a lost connection or docking off; MainForm stops the shared stream only when `DockingPositionFeed` says so. While it holds, docking engages only on the way IN. Full: docs/invariants/gsx-docking.md#dck-46

Mirrored from simconnect-data.md (it governs the heading `DockingGuidanceManager.UpdatePosition` takes from the taxi-guidance position and adds the variation to; change it there and here together):
- [DCK-34] A SimConnect heading (`PLANE HEADING DEGREES TRUE`/`MAGNETIC`) arrives in the unit its `AddToDataDefinition` asks for: degrees in the position, AI-traffic, visual-guidance and flare definitions, radians in the hotkey, take-off and hand-fly ones, converted once on receipt. Never convert `AircraftPosition.HeadingMagnetic` again. Full: docs/invariants/simconnect-data.md#dck-34

Mirrored from taxi-steering.md (it names the docking tone, which `DockingGuidanceManager` drives; change it there and here together):
- [STR-26] Gate lineup, docking, the backtracks' centerline phases and the rollout tone take NO yaw-rate lead; never add one unmeasured. Full: docs/invariants/taxi-steering.md#str-26
