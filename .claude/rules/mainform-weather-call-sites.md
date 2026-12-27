---
paths:
  - "MSFSBlindAssist/MainForm.Announcers.cs"
---
# Weather rules whose code MainForm.Announcers.cs holds

MIRRORS: copied word for word from weather.md, whose globs leave this partial out; change both together (ClaudeContextBudgetTests checks).

- [WX-2] A METAR that says "no precipitation" must render as "None", never fall through to the next weather source; only a wholly missing METAR triggers fallback. Full: docs/invariants/weather.md#wx-2
- [WX-5] The Weather Radar, the ActiveSky decoded-weather monitor and the Alt+W auto-announce MUST share one precip source precedence (closest-station METAR, then position METAR, then SimConnect bitmask) so they never contradict. Full: docs/invariants/weather.md#wx-5
- [WX-6] The ActiveSky precip auto-announce must not repeat an unchanged phrase: compare the decoded phrase trimmed and case-insensitive, and speak only on start, stop or a genuinely different phrase. Full: docs/invariants/weather.md#wx-6
- [WX-7] ActiveSky is strictly opt-in (`UserSettings.ActiveSkyEnabled`, default off): no AS probe may run on an unopted path, gated centrally in `ActiveSkyClient.IsRunningAsync`; `ActiveSkyWeatherMonitor` runs only when `ShouldRun` (also needs `WeatherAutoAnnounceEnabled`), never on the AS switch alone. Full: docs/invariants/weather.md#wx-7
- [WX-8] Wind truth is per-engine, keyed on the ActiveSky switch: AS on, precip auto-announce and output+I wind come from ActiveSky; AS off, from SimConnect; never hard-pick one for both. The AS `SurfaceGustSpeed` suffix is on-ground-only; never append it to an airborne wind readout. Full: docs/invariants/weather.md#wx-8
- [WX-10] Turbulence is words-only (raw 1-100 never spoken, ≤25 "smooth" never named) with tuned hysteresis, don't simplify it; the generic STRUCTURAL ICE PCT announcer must skip `HasOwnIcingAnnouncer` aircraft; both trackers are baseline-first, reset on aircraft switch and sim reconnect. Full: docs/invariants/weather.md#wx-10
- [WX-11] Route-advisory location context is additive-only (no geometry renders as before, never dropped); announcements are proximity events: Approach once inside `RouteAdvisoryProximityNm` (never folded into `SigmetProximityRangeNm`), behind-suppression Approach-only, Leave confirmed over 2 ticks, expiry silent (more: see full). Full: docs/invariants/weather.md#wx-11
- [WX-15] The route-advisory tracker also resets on a turnaround liftoff: the `SIM_ON_GROUND` edge in `MainForm.Announcers.cs` calls `_routeAdvisoryProximity.Reset()` when `TurnaroundLiftoffDetector.ObserveEdge` fires (touchdown, ≥5 min dwell, liftoff), or flight 2 loses a surviving key's Approach; never on a touch-and-go or the first departure. Full: docs/invariants/weather.md#wx-15
- [WX-17] ActiveSky's own error sentence (`ActiveSkyFormatting.IsErrorAnswer`) is no route advisory: `CheckRouteAdvisoriesAsync` freezes that tick and says nothing, while the radar's route-advisory box still shows the sentence, never "No advisories on route". Full: docs/invariants/weather.md#wx-17
