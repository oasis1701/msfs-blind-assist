# Stands and docking: domain boundary and stop position — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/gsx-stands-docking.md`, which Claude Code loads when it reads matching code. Background: [gsx.md](../gsx.md).
The text is verbatim from CLAUDE.md as of `1f37801a`; a trailing "→ doc" pointer is the original's. Cross-references such as "the bullet below", "above" or "under Core" point at CLAUDE.md's old single list, whose rules now live in several files: search `docs/invariants/` for the rule's key name to find it.

## DCK-1

- Domain boundary with PR #84: the docking and positioning code owns POSITIONING only (gate/stand selection, docking geometry, deice positioning) — never add live service-state logic to it, and docking must never read service vars. Live GSX service state and its announcements belong to Access GSX (`GsxService`, `GsxServiceAnnouncer` and their kin), which GSX-16, GSX-18 and GSX-19 govern. → [gsx.md](../gsx.md)

Corrected 2026-10-08: "this codebase" became "the docking and positioning code", as docs/gsx.md scopes the boundary; the app does announce GSX service state, through Access GSX. Evidence: the "Domain boundary with PR #84" paragraph in docs/gsx.md, and `Services/Gsx/Remote/GsxServiceAnnouncer`.

## DCK-3

- GSX gate spot-position priority is `this_parking_pos` → navdata → stop position as LAST resort — the GSX stop position is a VDGS nose-stop reference, not an aircraft-datum location; using it as the spot position teleports the datum into the stand. → [gsx.md](../gsx.md)

Confirmed 2026-12-24 by measurement: the stop position is where the nosewheel stops. DCK-16 has the numbers.

Used as the last resort, the stop is not the spot's position itself: `GsxNavdataMerger` puts the spot 11.4 m behind it, the median of the 11,066 installed sections that have both points. On it, `DockingStopResolver` took the stop for a datum position (within 1 m, no offset) and the datum ran one nosewheel distance too far, at 831 of the 13,374 stands of the installed profiles. Most of those only missed their navdata stand by its name ("Parking" and "North" in navdata, [parking 12] and [n parking 12] in the profile); 167 have none and get the estimated position (`ParkingSpot.PositionEstimated`), about which the occupancy circle (DCK-18) is not drawn. A navdata stand the section's stop does not lie in front of (`GsxStopPlausibility`) gives no position: ZBAD [gate 101] took one 2.9 km away.

## DCK-4

- The `.py` per-aircraft stop offset must apply to ALL non-deice gates including `.ini` gates — skipping it for `.ini` gates left every `.ini`-airport 777 parking ~5m short. → [gsx.md](../gsx.md)

Corrected 2026-12-24: "with a GSX stop position" was added. The offset is counted from the stop position, so a stand that has none keeps its parking position, a datum position already. The stand's function is found by group and number (DCK-47).

## DCK-5

- `GsxOffset.Zero` and `GsxOffset.ByDoor` must be strict no-ops as offsets (skip the shift entirely). A stand for which the profile has no stop function and no stop table is ByDoor: GSX then puts a door on the stop (DCK-50). A function that is there and returns 0 is Zero: the nosewheel stops on it. No profile, no such stand or no aircraft is never an exception or half an offset. An offset that is there but cannot be read is neither: it is null (DCK-48). → [gsx.md](../gsx.md)

Changed 2026-12-27: a stand without a function used to be Zero as well.

## DCK-16

- GSX's stop position (`parkingsystem_stopposition`, moved by the `.py` offset) is where the NOSEWHEEL stops. The simulator reports the aircraft datum, so `DockingStopResolver` puts the datum stop the nosewheel distance short of it. Never the door there: only a stand the profile gives no offset at all goes by a door (DCK-50). A stand without a GSX stop position gets no shift (the parking position is a datum position already). Neither does a stop position within 1 m of the parking position that the profile gives no offset. With no nosewheel distance known, the datum never goes past the parking position, and the engage phrase says so. → [gsx.md](../gsx.md)

Rewritten 2026-12-24. The rule used to say that the DATUM belongs on GSX's stop position. Measured that day on the Safedock display GSX draws, iniBuilds A350-900 at OTHH A7 (stop 17.40 m past `this_parking_pos`, offset 9.62 m, nosewheel 24.22 m): with the datum 17.40 + 9.62 - 24.22 = 2.80 m past the parking position the display read "OK 0.1"; with the datum on the old target, 22.98 m past it, "TOO FAR 20.2 mt". Three more readings agreed to 0.1 m. Two placements made by GSX agree as well: OMDB B1, A350-900, to 0.01 m, and PHNL parking 151, 777-300ER, to 0.2 m. PHNL 151 has a stop function that returns 0 there, and so has KMIA J17 for the A350-1000 (measured 2026-12-27): 3.1 m past the target GSX's own distance read 3.1. A 0 from a function means the nosewheel on the stop.

Why the old reading looked right: a door offset had been subtracted, and a 777 then stopped about 26 m short of the old target. That was close to the correct place (a 777-300ER's nosewheel is 26.7 m ahead of its datum), but it was judged against a target one nosewheel distance too deep. The occupancy clamp (DCK-18) then hid most of the error.

The distance is the LOADED aircraft's own (`GsxAirplaneProfile.GetNosewheel`), read from the files beside the aircraft.cfg the simulator names (`SimConnectManager.LoadedAircraftFile`, `LoadedAircraftFiles`): `nosegear` in its `gsx.cfg`, then the nosewheel contact point of its `flight_model.cfg`. Only an aircraft with neither goes by type: another aircraft's `gsx.cfg`, then 92 % of the published wheelbase, which errs short. Without a published figure found, so only by their own files: Dash 8-100, -200 and -300, 737 MAX 10, E190-E2 and E195-E2. The Beluga (A3ST) takes the A300-600's wheelbase, whose landing gear it keeps. Never by the reported type first: PMDG's 737-700 reports B738 and would stop about 3 m short.

The loaded aircraft's folders are collected from every package that has them, laid over one another as the simulator does (the later name on top, the pilot's own packages over the official ones): a mod that brings only an aircraft.cfg does not hide the flight_model.cfg beside the original. The packages are those of the simulator that runs, asked for on every use, because with both installed MSFS 2024's were read in a 2020 flight.

A stop position on the parking position (within 1 m, no offset): the author set no stop of their own, and a nosewheel there would put a 777-300ER 26.7 m behind the stand. 101 of the 10,700 stands of the installed profiles (52 at VCBI, 21 at WSSL, 11 at KATL). GSX itself does not make this exception: at VCBI 1 (measured 2026-12-27, A350-1000) with the datum on the parking position it reads 25.8 m past its stop and says "You parked a bit too far", but it counts the aircraft as parked and serves it. The parking position stays, because 25.8 m further back the aircraft would stand outside its stand. It covers stands with a stop function that returns 0 as well as stands without one (34 of the 104 such stands of all the profiles): that an author who writes a 0 there means the same is unproven.

A deice pad's stop is a nosewheel position too, whatever offset or door a gate would have. Measured 2026-12-28 at EFHK pads 604 and 603 with the A350-1000 (nosewheel 28.09 m, first door 25.80 m). GSX's deicing wall shows a marker for every 3 m to go: "TAXI FORWARD" became "SLOW DOWN" between 37.3 and 37.0 m from the datum to the stop (28.09 + 9), and "HOLD" came between 31.4 and 31.0 m (28.09 + 3). Until then docking put the datum on the mark, 28 m too far with that aircraft. No circle is applied there, and all 156 pads with a stop in the installed profiles have it away from their parking position, 11 m ahead of it in the median.

## DCK-26

- Docking's taxi-away disengage must use ABSOLUTE distance, never along-track — along-track goes negative once the stop is behind the aircraft and can never trip for a forward taxi-out. → [gsx.md](../gsx.md)

## DCK-31

- The runway-style stopped-misaligned pulse must NEVER be re-added to gate lineup — precision parking is docking's job; pulsing 3Hz at a correctly-parked pilot demanding precision to a possibly-offset navdata point is a misfeature. → [gsx.md](../gsx.md)

## DCK-39

- The Remote API does NOT publish the docking stop position (`stopPosition`/`objectPosition` are null on every parking) and exposes no method-invocation verb to compute one, so docking's stop geometry still comes from GSX's `.ini`/`.py` profile files (`GsxProfileLocator`/`GsxStopOffsetResolver`/`GsxPyOffsetEvaluator`/etc., all unchanged) — do NOT "finish the migration" by sourcing the stop from the API's `lat`/`lon`, which sit ~11.6 m from the real VDGS stop point, far outside docking's 0.3 m `StopToleranceMetres`. → [gsx.md](../gsx.md)
