# Start-of-runway entries — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/runway-start-entries.md`, which Claude Code loads when it reads matching code. Background: [taxi-guidance.md](../taxi-guidance.md).

## ENT-8

CYVR 08R, 2026-12-25: cleared via L6, the start of the runway, but the scenery's start row is 286 m further on, so full length goes in at L4 and L6 was offered nowhere. `GetRunwayIntersections` leaves out everything behind the lineup point, as it should for the normal full-length entrance.

`GetEntriesBehindLineup` lists the named taxiways that meet the pavement more than 100 m (`BEHIND_LINEUP_MIN_M`) nearer the start than the lineup point, only where that point is between 100 m and midfield down the pavement. They come first after Full length: "L6 (L in this scenery), 12,200 feet remaining, start of runway". The online name is used only when that piece of taxiway has exactly one; two sources that disagree name nothing. Full length itself is unchanged.

A SayIntentions route list whose last name is one of these entries selects it. Any other last taxiway leaves the list on Full length, as before: an intersection departure is less runway, and never assumed.

Measured over 85 busy airports: 79 entries, every one held short off the pavement.
