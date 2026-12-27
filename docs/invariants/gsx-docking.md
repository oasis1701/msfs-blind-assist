# Docking guidance: approach geometry, tones, completion and disengage — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/gsx-docking.md`, which Claude Code loads when it reads matching code. Background: [gsx.md](../gsx.md).
The text is verbatim from CLAUDE.md as of `1f37801a`; a trailing "→ doc" pointer is the original's. Cross-references such as "the bullet below", "above" or "under Core" point at CLAUDE.md's old single list, whose rules now live in several files: search `docs/invariants/` for the rule's key name to find it.

## DCK-17

- The docking lateral cue must use the heading-error angle, never `CalculateCrossTrackError` — that assumes the aircraft is ahead of the reference and yields ±180° garbage when docking from behind. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-18

- `DockingGeometry.ClampStopToOccupancy` must never be removed or simplified to clamp on `gatedistancethreshold` unconditionally, and must clamp only the `.py`-shifted stop, never the navdata base point — it must remain a no-op for deice pads, navdata-only gates, already-inside-circle datums, and VDGS-reliant gates whose stop sits beyond the threshold. Behind the parking position the circle holds for every stop, shifted or not. → [gsx.md](../gsx.md)

Corrected 2026-12-24: the circle is about the DATUM, so the clamp is given datum points, the stop position less the nosewheel distance (DCK-16). The old target lay one nosewheel distance too deep and the clamp hid it at hundreds of gates; ahead of the parking position it now moves almost nothing: over the installed profiles, 3 stands for a 777-300ER that fits them, hundreds before. The "VDGS-reliant" gates were mostly that same error: EDDF A66 (stop 25.1 m, threshold 15 m) puts a 777-300ER's datum 3.7 m past the parking position. The exception stays for a small aircraft at a deep stop (an A320 there: 16.7 m).

The side behind, added 2026-12-24: a long aircraft at a stand whose profile gives it no offset can have its datum further behind the parking position than the circle reaches, and GSX would offer to reposition after "GSX docking complete". 69 of 3,096 stands that fit a 777-300ER, 54 for an A350-900 (up to 3.3 m outside the circle: EDDL V10A, 18.3 m behind with a threshold of 15 m); those stop 2 m inside the circle now, never past the parking position. The nosewheel is then past GSX's stop, so the closing words are "Stop.", not "GSX docking complete." (`DockingStop.AtGsxStop`; the same at a stop position that is only the parking position). A datum held back ahead keeps the claim: GSX took one at KBOS E13, and at EDDM 317 (stop 42.4 m, threshold 25 m; an A350-1000, 2026-12-28) it counts the aircraft as parked where this clamp stops it, 9.3 m before its display is at 0, and at 0 as still taxiing. Proven: the circle reaches behind (KBOS E13, 10 m behind, accepted).

The rectangle, added 2026-12-27: a stand with a `rectlength` and a `rectwidth` (from its section or set by the airport's handler; the Remote API gives both) has that rectangle, centred on the parking position, INSTEAD of the circle; GSX's manual says so, and with only one of the two the circle stays. `DockingStopResolver.OccupancyReachMetres` is half its length then. Measured at LOWW (thresholds 5 to 15 m, rectangles 41 by 6 m and 60 by 6 m) with an A350-1000, engines off and brakes set: GSX says "parked" from 20.5 m behind the parking position to just as far ahead at F 45 (threshold 12 m) and to the same 20.5 m behind at F 47 (threshold 5 m). At F 45, F 47 and B 58 GSX takes the aircraft at its own stop; by the threshold it was brought forward 6 to 17 m past that stop. At F 55 GSX's own stop for the type is 25.4 m behind, outside even the rectangle: GSX does not take it there and does where this clamp puts it. 14 of the 135 installed profiles write rectangles, 1 sets them by its handler. The width is not used: the target keeps the profile's own lateral place.

A stand whose profile sets no threshold has 25 m (`DockingGeometry.UnsetOccupancyMetres`): what GSX's Remote API gives for stands without one, on all 154 of RJAA's and on KSAN's. A 777-300ER at RJAA stops up to 18.4 m behind the parking position and stays there, inside that circle.

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-47

- `GsxPyProfileReader` must read a GSX `.py` profile as Python would run it: comments are dropped, several stands may share a line, the last definition of a function counts, the last entry of a key counts, and a stand takes the function of its OWN group (`GATE_E : { ... }`, `E_PARKING : { ... }`, `PARKING : { ... }`), else that group's `None` entry, else no offset. The group is `ParkingSpot.GsxParkingGroup`, from the header of the `.ini` section the stop position came from, on both the file and the Remote API path. Never go by the letter alone: `[gate e 4]` and `[e parking 4]` are both concourse E, `[gate p 12]` and `[parking 12]` both P. Only a stand whose group is unknown goes by its letter: the one group there is, else the one that lists the number, else the groups without a letter, then the number alone.

Added 2026-12-24. The lookup was by number alone, first entry wins: 2,094 of 9,983 stands in 84 installed profiles took another group's function (KATL A1, B1 and E1 took T1's, KSFO's E parkings the international gates'). A function commented out below a live one was read as part of it: 18 m for a 777 at Munich stands, where the `.py` function gives 0 and the profile's handler 14 m (DCK-48). Some profiles write the simulator's number for a group (LIMC's `14` is GATE_C, 0 to 37) or quote a stand with apostrophes (VRMM's `'3A'`). That a stand LISTED without a function inherits its group's `None` function is read from GSX's manual ("valid for all parking positions in that group, unless the parking position would further override"), not measured.

Until the evening of 2026-12-24 a stand had to have its line to itself: 126 KMIA stands (a whole pier on one line) lost their function, which returns 0 today, and RJFF parking 59, with a comment behind it, its 19.6 m for a 777-300ER. A second part that is more than a name (`make(3)`), or names a function the file does not have, is an offset that cannot be read (DCK-48).

Several functions in one entry: `2 : (name, gatecGeneral, terminal_heavyc02)`, 17 stands of EDDL's profile and no other of the 135 installed ones. GSX's manual does not mention it. Each function answers 0 for a type it does not list, so the last one that gives the aircraft an offset counts. Evidence, not proof: at every such stand with a real difference that puts the datum nearer the parking position (C2, threshold 3 m: a 777-300ER 2.7 m behind it, with the first function alone 18.3 m; an A350-900 0.2 m, else 15.8 m). To be checked in the simulator.

## DCK-48

- A GSX stop offset is never guessed. `GsxPython` reads the few words of Python the installed profiles write their offsets in; what it cannot know is unknown, a condition on it is followed both ways, and an offset counts only when all ways agree. Otherwise it is null, "there is an offset and it cannot be read", which must never become `GsxOffset.Zero`: docking then guides to the parking position, says "GSX stop for this aircraft unknown, guiding to the parking position." and ends without "GSX docking complete". An aircraft the simulator names no type for has an unknown offset at a stand with a function, none at one without. A stop function that fails in Python too (a key its table does not have, counting with None) gives no offset; anything else that would be an error, and every word of Python `GsxPython` does not know, is unreadable, never an error and never a zero. A handler script (`<profile>_handler.py`) that calls `gate.setStopPositionOffset` replaces the `.py` function: GSX's manual says so. → [gsx.md](../gsx.md)

Added 2026-12-24. Before, four shapes of function were matched with regular expressions and anything else was silently 0 or a wrong number. Checked against a second evaluator written separately, in Python, over all 120 installed profiles with stands, 10,700 stands and nine aircraft types.

Two installed handlers set offsets. EDDM's holds the tables for the whole airport while every function of the `.py` returns 0: gate 155 gives a 777-300ER 14 m, which puts its datum 6.5 m behind the parking position (threshold 7 m); with 0 it stood 20.5 m behind. It looks a stand up by `gate.number` and `gate.suffix`, and has tables of its own for the suffixes A, B, X and Y, but GSX gives it no suffix for a stand of a lettered group: on 2026-12-28 a 777-300ER stopped with the 0 m the number alone gets at A 202 and with 18 m at A 301 and A 317, where the tables for A say 14 m at all three, and an A350-900 with 0 m at A 202 and 16 m at B 301 and A 317, where the letters' tables say 12 m. GSX's interface calls these stands "Gate 202 A", so the letter comes as the stand's suffix as well: `GsxStopOffsetResolver` leaves out a suffix that is the group's own letter. LTFM's sets one only for the active half of a MARS stand (`gate.activeMarsId`), which Blind Assist cannot know: null at 32 stands, the `.py` function everywhere else.

It is a reader for downloaded files, so it stays closed and small: no import, no file, no network, no way to change a table; limits on file size (1 MB), nesting of source and calls, text length, steps, paths, and two seconds for reading a file or answering a question. Add a word of Python only when an installed profile needs it, and prefer unknown to more Python. Never replace it with a Python that runs the profile.

Made stricter the same day after a review: a value nested 30,000 deep ended the app, a doubled text took gigabytes, and right Python that was not supported (`[7]*3`, `Distance(meters=6)`) was taken for an error of the profile and so for 0. A name that a function gives another value (`global`), a table that anything may change (`T.update(...)`, `T[1] = 2`, a statement that cannot be read) is not trusted anywhere in the file. In a handler, `setStopPositionOffset` on a gate that is not `getGate()`'s own answer (a hook's `gate` argument, `self.getGate()`), or in a hook that cannot be read, is unknown; it was silently dropped before, and the `.py` function's offset used. A stop that cannot be told is said in the same words (`ParkingSpot.GsxStopUnknown`). The Remote API's stands are joined to the profile's stops by the coordinate of `this_parking_pos`, and 2,308 of 13,374 installed stands with a stop have none (all 185 at WSSS, 242 at KMIA, 173 at WMKK): docking went to the parking position there and said nothing. `GsxStopPositionJoiner` joins those by number and suffix when exactly one stop lies in front of exactly one stand (`GsxStopPlausibility`), whatever the concourse letter: KJFK's "Concourse B" is [gate a] in the profile. Checked by withholding the parking position from every section that has one: 21,850 of 22,132 joined to their own stop, 282 unknown, none wrong. Anything less certain, and two sections with the same coordinate, is unknown and said.

The offset is asked for again when the loaded aircraft changes (`DockingGuidanceManager.RefreshStopOffset`): it was read only on Calculate, while the nosewheel distance already followed the aircraft.

Unknown at the installed profiles: 32 stands at LTFM, EGNT parking 16 (it calls a function it does not have), KORD C10 and K19X and LIRF 508 for some types.

## DCK-49

- GSX 4.1.3 keeps the per-aircraft stops in the `.ini` as well, as its editor draws them: a stand names a table (`stoptable = 12`), and `[stop_table_12]` holds `marks = [(metres along, metres to the side, 'label', ('320', '757/300', 'B38M')), …]`, `others` and `unrecognised` (metres, or the word `default`). `GsxStopTable` reads it; `GsxStopOffsetResolver` takes it instead of the `.py` function, and only a handler's `gate.setStopPositionOffset` goes before it. The most exact name counts: ICAO type, then major/minor, then major alone, then `others`, or `unrecognised` for an aircraft without a GSX type number. `default` is GSX's own stop, as at a stand without a function: a door on the stop position (`GsxOffset.ByDoor`, DCK-50). A table the stand names and the file does not have, marks that cannot be read to the end, or a kind of name not known here is null, "cannot be told" ([DCK-48]), never zero. A profile without tables works as before.

Added 2026-12-27 with the first installed profile that has them (Vienna: 150 tables, 149 stands). GSX documents neither the file format nor the order; both are read from that file. In it no type stands twice in a table with different values, no family and one of its models disagree, sideways values are zero (at most 7 mm) and `others` and `unrecognised` are the same to 5 cm, so no order among them changes a stop there. The signs are those of the `.py`: an A320 has 5.1 m at stands A 42 and A 91 in the table and in the same author's earlier `.py`. VOBL's profile holds one empty table that no stand uses.

## DCK-50

- Where a profile gives a stand a stop position but no stop function, no stop table entry and no handler offset (`GsxOffset.ByDoor`), GSX puts one of the aircraft's DOORS on the stop position, not its nosewheel. With a jetway that is the aircraft's preferred door, if that lies no more than 15 m behind its nosewheel. Without one, with a preferred door further back, or where the stand says `ignorepreferredexit = 1` (`ParkingSpot.GsxIgnorePreferredExit`), it is the passenger door furthest ahead. `DockingStopResolver.DoorMetres` picks it. The doors are the LOADED aircraft's: what GSX itself publishes of it (`handlerData.aircraft`, `GsxRemoteAircraftReader`) comes first, then its files (`GsxAirplaneProfile.GetDoors`), found as `GetNosewheel` finds its nosewheel. `preferredexit` counts from 0, the `[exit1]` sections from 1. Never use the door where the profile gives an offset, a 0 from its function included (DCK-16). A door behind the datum, or no door known, leaves the nosewheel, which stops short rather than far, up to 14 m: `DockingStop.DoorUnknown`, said when docking starts and never closed with "GSX docking complete" (unless the nosewheel is within 3 m of the datum, a light aircraft's, where nothing is lost). The circle of DCK-18 is still measured from the nosewheel's place, so the door counts there as an offset does. → [gsx.md](../gsx.md)

Added 2026-12-27. Read on the distance GSX itself shows, iniBuilds A350-1000 (nosewheel 28.09 m, door 1 at 25.80 m, door 2 at 9.37 m, preferred 1). RJAA 18, a jetway, no `.py`: with the aircraft 3.1 m past the nosewheel's place GSX read 0.9, so its stop lies 2.2 m further on (28.09 - 25.80 = 2.29). LEBL A 121, no jetway, a `.py` without a function for it: 3.26 m past it GSX read 1.0. VCBI 1, no jetway, no `.py`: 3.0 m past the parking position, which is the stop position there, GSX read 28.8, the door's 25.80 and not the nosewheel's 28.09. A stand whose function returns 0, KMIA J17, reads by the nosewheel.

All three wide-bodies measured on 2026-12-28 publish `preferredExit` 1, their second door, and GSX does not treat them alike. At RJAA 18 it brings the second door of the PMDG 777-300ER (nosewheel 26.70 m, doors 25.92 and 15.62) and of the A350-900 (24.22, 22.01 and 9.97) to the stop, and the 777's at YPPH 12 too, but the first door of the A350-1000 at both. At LEBL A 121, no jetway, the 777's first door counts. The limit was found at YPPH 12 by moving doors and nosewheel in a copy of the A350-1000's `gsx.cfg` and having GSX place the aircraft itself ("Reposition here", which puts it on GSX's own stop to 0.1 m): a second door at 16.5, 14.0 and 13.15 m is taken, one at 13.05, 13.0 and 9.97 m is not, and one at 13.0 m is taken again with the nosewheel at 27.0 m. So the distance from the nosewheel decides, 14.94 m yes and 15.04 m no; the place of the first door does not matter. Without this limit docking led the A350-1000 16.4 m too far.

It matters most with a preferred door that is not the first: a 777-300ER's second door is 11.1 m behind its nosewheel, an A350-900's 14.3 m, and the nosewheel rule stopped that much short. 37 of the 133 installed `.ini` profiles have no `.py` at all: 1,947 of 13,534 stops, 899 of them at jetway stands. Not measured: `ignorepreferredexit`, which is GSX's manual, and `default` in a stop table (DCK-49), which no installed profile uses.

## DCK-19

- Docking's lateral tone must use the runway-lineup PRECISION profile (`UpdateHeadingErrorWithThresholds`), never the width-scaled overload — its MIN_SCALE clamp is far too loose for parking. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-20

- `DockingCompleted` must fire `taxiGuidanceManager.StopGuidance()` exactly once (event raised outside the docking lock), or taxi guidance can be left stuck in LiningUp after parking. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-21

- Arrival ownership must stay ENGAGE-LATCHED (docking `IsActive` = Docking or Stopped state), never widened back to gate-set semantics — the old semantics left a pilot in total verbal silence when docking never engages (approach outside cone, navdata heading error). → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-22

- Docking's stop tolerance and beep plateau must not regress: `StopToleranceMetres` stays 0.3m and `BeepNearMetres` must equal it (no plateau) — a plateau makes 2m-to-stop sound identical to the stop itself and pilots park short. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-23

- Docking completion requires SQUARENESS with the gate axis (`DockingGeometry.IsSquare`, `StopMaxHeadingErrorDeg` 7°) as well as the ≤2 m cross gate — never reduce it back to cross+along only (KJFK gate 20: a 17.4°-askew park announced "GSX docking complete." while GSX offered reposition, and the callout landed mid-alignment-turn). An askew arrival must TERMINATE like `IsLateralMiss` (stop-and-retry, silence, overshoot-flavoured Stopped), never advise an in-place turn: the stop band leaves 1.3 m of travel, ~2° of heading change on a heavy. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-24

- A VERIFIED-good park CONCLUDES guidance: the solid "docked" tone holds `CompletedHoldToneSeconds` (3 s) as a positional reference across the moment of stopping, then docking falls silent for good with a verbal closure ("… Aligned with gate. Parking brake."; a deice pad gets no gate-alignment claim). Never restore the old hold-until-the-pilot-presses-Stop behaviour, and never hold ANY tone after an OVERSHOOT/askew stop — a "docked" marker over a bad park misleads. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-25

- The concluded-park hold tone must fade on a one-shot `Timer` armed at completion, NEVER a per-frame countdown — completion raises `DockingCompleted` → `StopGuidance()` → `StopTaxiGuidanceMonitoring()`, and docking is fed from that same `TAXI_GUIDANCE_POSITION` stream, which stops as soon as the aircraft stands (DCK-46), so the completing frame can be the LAST frame the manager sees and a countdown never runs (the tone held forever). The same applies to any future "N seconds after the park" behaviour. Cancel the timer at both reset sites + dispose, re-check the state under the lock in the callback, and only ever use the non-blocking `Timer.Dispose()` under `_lock`. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-27

- Disabling docking (or losing the gate) mid-approach must fully `ResetLocked`, not just go silent — leaving `_state` latched at Docking/Stopped keeps `IsActive` true forever and mutes taxi's steering tone with no lateral cue. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-28

- Takeoff-assist activation and `LandingRollout` entry must both call `SetDestinationGate(null)` — a stale departure gate could otherwise keep docking `IsActive` latched on landing and mute the rollout steering tone. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-29

- Docking's "Slow down." threshold is `SlowDownSpeedKts` 3.0 (lowered from 5.0, which was silent through every live approach that ended askew or through the stop) — and `SlowDownMetres` (6 m) must NOT be widened to make the warning earlier: the callout is a one-shot re-armed only at engage/reset, so a wider gate lets it fire during the normal deceleration from taxi speed and be spent before the band where it matters. The speed threshold is the knob, not the distance. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-30

- Docking's 1-knot speed callout is the only PERIODIC cue on that path and must stay QUEUED (`Announce`), placed LAST after the slow-down/milestone one-shots and skipped on a frame one of them fired — every other docking callout is `AnnounceImmediate`, which interrupts, so speaking it first didn't make speed win (the last speaker wins), it just consumed the knot and cut the phrase off. `EngageLocked` must `Arm(currentSpeed)`, never `Reset()`: a "next sample always speaks" re-arm put a number over the multi-second engage callout 16-33 ms later on every dock. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-32

- MainForm must call `taxiGuidanceManager.SetSteeringToneSuppressed(dockingGuidanceManager.IsActive)` every frame so only one steering tone ever plays — taxi and docking must never pan simultaneously. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-33

- Hot-path perf invariants must not regress: docking far-field telemetry/lineup math stays gated to <150m or engaged; hold-short/parking/exit-approach/runway-end callout paths must early-out once their latches have fired; `TaxiAssistForm`'s gate list must stay cached in memory per ICAO (never re-query per keystroke); `SettingsManager.Save` must write the file OUTSIDE its static lock. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-35

- `DistanceFormatter` is a DISPLAY layer only — never use it for guidance thresholds; those must stay unit-native (metric) internally. `GroundTrafficUseMetres` is a separate, independent toggle from `GroundDistanceUnit` — never fold them together. → [gsx.md](../gsx.md)

Moved 2026-10-10 from gsx-stands-docking.md (split for the rule budget).

## DCK-46

- A BAD ending (overshoot, lateral miss, askew) must keep docking fed until the second approach ends well. `DockingGuidanceManager.NeedsPositionFeed` is true from the bad ending until a good park that has come to rest, more than 300 m from the stop, 10 minutes standing still, a new destination, a lost connection or docking switched off. The position stream taxi guidance and docking share is stopped only when `DockingPositionFeed` says so, never straight from a taxi state change; on a position frame it lets go only of a stream docking itself had kept, because taxi guidance keeps one running in Arrived (`PositionStreamRequired`). While the second approach is awaited the engage range is at least the standard 50 m, the back-up is counted from where the bad ending was called, and docking engages only once the aircraft has rolled 0.5 m forward from its furthest point: never while it backs up.

Added 2026-12-24 after a live failure at OTHH A7: "Stop. Too far right of the gate centerline. Back up and try again.", then the aircraft was backed up 88 m and rolled in again in total silence. `DockingCompleted` stops taxi guidance (DCK-20), its state change stopped the stream, and docking never got the frame that re-arms it. A GOOD park still ends the stream once the aircraft stands, so DCK-25 stands.

A good park is announced on the first frame at the stop, with the aircraft still rolling, and its overshoot test needs a single frame to jump the whole stop band, which no aircraft at walking pace does. At OTHH A7 (2026-12-28) one rolled on 6 m after "GSX docking complete." and Output Y went on saying "Parked at the stop. Guidance complete.". So after the closing words docking watches the roll-out (`_rollingOut`, below 0.5 kt it is over): more than 3 m past the stop (`RolledOnMetres`, room to stop from walking pace) it becomes the overshoot ending, with its retry. Whatever moves the aircraft after it has stood is a pushback or a tug, and docking says nothing.

The direction test is what makes the way in worth hearing: engaging 3 m into the back-up spoke the opening call in reverse and marked every distance as said, so the roll-in had neither. A short roll forward that engages and is followed by more backing up (3 m) starts it over. The 10 minutes are for the pilot who accepts the park: docking then forgets the stand, so the stream does not run through the turnaround and the next pushback, back and then forward beside the stand, starts nothing. They are counted from frame to frame, and frames during a pause are left out (`SimStateTracker.Paused`): active pause goes on sending them with the aircraft held still, and so did a pause reported as the Esc menu's (`Pause_EX1` 8, MSFS 2024, 2026-12-28), where docking gave up after ten minutes. A gap of more than 5 seconds is left out too, for a pause that sends none: by the clock, the first frame after it ended the retry. Giving up is spoken once, at 10 minutes as at 300 m ("Docking guidance ended. To try again, calculate the route to the stand again."); a lost connection ends it without a word, because nothing restarts the stream for docking and Output Y would keep the old distance. So do a loaded flight or aircraft (`ForgetRetry`) and a jump of more than 100 m between two frames: the sentence was spoken at the new place. Every bad ending says "Back up and try again.", the overshoot too, and Output Y repeats the call until the aircraft has backed up; it said "At the stop. Hold position." before, against the call and up to 6 m from the stop. Standing still is used, not the engines, because no engine reading covers every aircraft.
