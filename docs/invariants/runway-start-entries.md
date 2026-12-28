# Start-of-runway entries — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/runway-start-entries.md`, which Claude Code loads when it reads matching code. Background: [taxi-guidance.md](../taxi-guidance.md).

## ENT-8

CYVR 08R, 2026-12-25: cleared via L6, the start of the runway, but the scenery's start row is 286 m further on, so full length goes in at L4 and L6 was offered nowhere. `GetRunwayIntersections` leaves out everything behind the lineup point, as it should for the normal full-length entrance.

`GetEntriesBehindLineup` lists the named taxiways that meet the pavement more than 100 m (`BEHIND_LINEUP_MIN_M`) nearer the start than the lineup point, only where that point is between 100 m and midfield down the pavement. They come first after Full length: "L6 (L in this scenery), 12,200 feet remaining, start of runway". The online name is used only when that piece of taxiway has exactly one; two sources that disagree name nothing. Full length itself is unchanged.

A SayIntentions route list whose last name is one of these entries selects it. Any other last taxiway leaves the list on Full length, as before: an intersection departure is less runway, and never assumed.

Measured over 85 busy airports: 79 entries, every one held short off the pavement.

**From 50 m, under stricter conditions (2026-12-28).** LPPT 02: a SayIntentions clearance ended "M4, M5". M5 is the real full-length entry (3,707 m, against 3,631 m from N2), but the scenery's start row is 121 m along the runway and M5 joins at 64 m, so it missed the 100 m above and full length went in at N2. The route ran down M5 to M5's own hold line and turned back 164 degrees for N2.

`GetEntriesBehindLineup` now also takes a taxiway from 50 m before the lineup point (`BEHIND_LINEUP_OTHER_TAXIWAY_MIN_M`), under three conditions, each measured:

- **Not the full-length entrance's own name** (`FindFullLengthEntrance`): that entrance is Full length already.
- **Its line runs at least 5 m onto the pavement** (`BEHIND_LINEUP_ONTO_PAVEMENT_M`), read from the taxiway's own node, never from `RunwayIntersection.Latitude`, which may be projected onto the centreline. EGKK 08L "J" stops at the runway's edge: the lineup had no entry stub to follow and went 36 m off the mapped pavement.
- **A hold line of its own within 160 m along its own edges** (`BEHIND_LINEUP_OWN_HOLD_MAX_M`). LERT 10 "B" and KBIF 04 "D" double back along the runway: "Lined up" came 157 m and 314 m from the entry.

Flown with VirtualPilot (`VP_STARTENTRIES=1`, mode `departures`): "SE" picks the entry, "SF" is the same clearance left at Full length, as before. `VP_LEGACY_NEARSTART=1` restores the old list. Over the 400 busiest fs2024 airports 30 runway ends gain an entry, 84 flights: 14 findings gone, 2 new, both at KSEE 35 (an extra hold short, and one turn notice).

Pinned by `StartOfRunwayEntryTests`, one test per condition.
