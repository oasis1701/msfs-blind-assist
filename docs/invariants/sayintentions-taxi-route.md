# SayIntentions taxi_route — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/sayintentions-taxi-route.md`, which Claude Code loads when it reads matching code. Background: [sayintentions.md](../sayintentions.md).

## SITR-1

- `taxi_route` in flight.json is a comma-separated string. A runway token ("RWY24", "rwy 7l", "RWY-09") can sit at either end or in the middle, and each position means something different:
  - FIRST token: the runway the route STARTS on, as in "RWY24, E7, T, G1" (written by LEIB on 2026-12-02 after a touchdown, the aircraft rolling out on 24). It is where the aircraft already is, never a destination and never a taxi step. A lone "RWY24" is therefore a leading runway, not a destination.
  - LAST token, when it is not also the first: the destination runway ("Y, Y1, W, D, D3, RWY17L", the changelog's example). "RWY24, E7, T, A, RWY24" is a taxi back to the runway landed on: leading and destination are both 24.
  - Any other position: a runway the route passes over ("A, RWY27, A"). It is dropped from the taxiways, and recorded in `MiddleRunways`.
- Taxiway tokens are kept as written and in order, nothing removed and nothing collapsed: "A, RWY27, A" gives two entries, and "T, T, G1" gives three. The clearance's raw list does not collapse a repeat either ([SI-14]). A token that is not a runway designator ("RWY", "GATE 24") is a taxiway token with its text unchanged; a string without commas is one token.
- Regexes carry `RegexOptions.CultureInvariant` ([SIC-11]); a taxiway such as "i" must survive tr-TR unchanged.
