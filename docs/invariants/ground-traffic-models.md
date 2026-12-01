# Ground traffic: measuring aircraft models — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/ground-traffic-models.md`, which Claude Code loads when it reads matching code. Background: [taxi-guidance.md](../taxi-guidance.md).
The rules of the monitor itself, and what the measurement rests on, are in [ground-traffic.md](ground-traffic.md) ([TRF-1] to [TRF-21]); they share the TRF prefix. The one-line form of a rule here is mirrored into `.claude/rules/variable-definitions.md` where it must load with aircraft code.

## TRF-22

- An aircraft added to BA (a new `IAircraftDefinition`, Workflow 5 of [adding-features.md](../adding-features.md)) is audited before it ships. On a PC that has it installed, run `dotnet run --project tools/TrafficModelAudit -c Release -p:Platform=x64 -- --package <a word of its package folder> --all` and check four things:
  1. Every model of it is listed `OK`, or `VARIANT` for a reason of the model's own making (winglets: the BlueBird 757 measures 41.2 m wide with them, against a published 38.05). Never `UNREADABLE`, `NO-FILE` or `NOT USED`.
  2. Every `NOTES` line for it is understood. A part left out or placed by a fallback usually sits INSIDE the outline, where length and span cannot show it ([TRF-12]).
  3. Its ICAO type has a row in `GroundTrafficAircraftSizes`: what its hull falls back on when the model cannot be read (an encrypted Marketplace copy), and what `Agrees` holds the measurement against ([TRF-21]).
  4. That type has a name in `SpokenTypes` (`GroundTrafficLogic.TypeNames.cs`, [TRF-16]).
- Nothing is BUILT per aircraft: the outline is measured at run time from whatever is installed ([TRF-12]). The check is needed because add-ons are exported in ways the reader had not met. Most of the aircraft supported on 2026-11-30 measured wrong, or not at all, until `GroundTrafficModelReader` or `GroundTrafficModelCatalog` was changed for them: the PMDG 737 (attach nodes kept in a merged model, skinned parts), the PMDG 777 (packed slices, invisible helper geometry), the Fenix (scenes hung on another part's node, a type declared by a part it inherits), the TFDi MD-11 (a named common model, light beams drawn as geometry), the HorizonSim 787-9 (indices written as null, a skeleton not above its joints) and the iniBuilds A300-600 Passenger (an attachment named for the version). Each was found only by running the audit on that aircraft. A change to the reader or to `Parts` bumps `GroundTrafficModelCatalog.CacheVersion` ([TRF-12]).
- The same audit, without `--package`, after a traffic library is added or updated ([TRF-16], [TRF-21]).
- In the simulator, the confirmation for a new aircraft is one line of `ground_traffic.log`: `ev=own-size src=Model`, with a nose, tail and half span that are its own.

Where the supported aircraft stood on 2026-11-30, audited with this code. On a maintainer's PC (166 model files, none unreadable, no outline refused): BlueBird 757-200, FlyByWire A320neo and A380, Fenix A319, A320 and A321, iFly 737 MAX 8, PMDG 737-600 to -900, PMDG 777-200ER, -200LR, F and -300ER, TFDi MD-11. Not installed there, and measured on the contributors' PCs only ([TRF-12]): Headwind A330-900 and HorizonSim 787-9.

Why a rule. Until 2026-11-30 nothing said this had to be done: `docs/development.md` named the audit for changes to the reader, the size table and the traffic libraries, and Workflow 5 did not mention it. A new aircraft whose model the reader cannot place is not an error anyone sees: it is sized from the table, or measures short, and every gap the pilot hears from its cockpit is wrong by the difference.

Added 2026-11-30.
