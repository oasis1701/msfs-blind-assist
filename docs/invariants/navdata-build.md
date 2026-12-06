# Navdata database build — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/navdata-build.md`, which Claude Code loads when it reads matching code. Background: [architecture.md](../architecture.md).
The text is verbatim from CLAUDE.md as of `1f37801a`; a trailing "→ doc" pointer is the original's. Cross-references such as "the bullet below", "above" or "under Core" point at CLAUDE.md's old single list, whose rules now live in several files: search `docs/invariants/` for the rule's key name to find it.

## NAV-1

- `MSFSBlindAssist/Resources/navdatareader.cfg` REPLACES navdatareader's built-in config (it does not merge), so it must be re-derived from the PINNED release's own `config/navdatareader.cfg` on every version bump — re-copy stock, re-apply the single MSFSBA `*_jetways.bgl` line, change nothing else. It was once copied from navdatareader MASTER instead, which silently added an `ExcludeBglObjectFilter` token the shipped binary does not understand and dropped the `[Database]` section while the header claimed one change. `.github/workflows/navdatareader-config.yml` enforces this and also checks that all five version references agree. → CLAUDE.md

## NAV-2

- The `*_jetways.bgl` exclusion only works for MSFS 2020. An MSFS 2024 database is built from SimConnect facility data and enumerates NO BGL files (measured: one scenery area "SimConnect Airports", zero BGLs, against 2,380 present in Community), so `ExcludeFilenames` cannot match anything there — never describe it as protecting FS2024 parking. → CLAUDE.md

## NAV-3

- The exclusion matches on FILENAME ONLY, library-wide: a third-party package shipping its own `<ICAO>_jetways.bgl` is dropped too. This is an accepted, deliberate trade (a package-scoped `ExcludePathFilter` was tested and rejected for simplicity and rename-resistance) — do not "fix" it without raising it first. → CLAUDE.md

## NAV-4

- `BuildDatabaseAsync` must refuse a missing/damaged config BEFORE touching the existing database, and must build to `<output>.building` and rename only on success — the old code deleted the database up front, so every later failure left the pilot with no navdata at all. → CLAUDE.md

## NAV-5

- Never reinstate the "SimConnect appears in stdout" failure heuristic: navdatareader's routine options dump contains that word on every run, so it latched always and reported every failure — including FS2020 disk builds that use no SimConnect — as a connection problem while hiding the real error. → CLAUDE.md

## NAV-6

- The airport update (`Database/PartialAirportUpdater`, Nav Database window, Update These Airports) never touches the live database until the end. navdatareader reads only the requested airports into a temporary database; the live database is copied to `<db>.updating`; `AirportDatabaseMerger.Merge` swaps the airports in that copy in one transaction; `AirportDatabaseMerger.Verify` (table totals, per-airport row counts against the new data, no dangling link, `PRAGMA quick_check`) and `PartialAirportUpdater.CheckTaxiNetworks` (each updated airport's `TaxiGraph` builds) must both pass; only then does `File.Replace` put the copy in place, keeping the previous file as `<db>.before-airport-update` for the Restore Previous Database button. Any earlier failure or a cancel deletes the copy and leaves the database exactly as it was. Never merge into the live file and never drop a check: the pilot's only navdata is that file, and a half-merged airport is worse than an outdated one.

## NAV-7

- The filtered read must never quietly become a full one. `NavdataReaderConfig.WithAirportFilter` writes a copy of the shipped config with `IncludeAirportIcaoFilter` filled in and THROWS unless the config has exactly one such line; `AirportUpdateRequest.Parse` accepts only idents of 2 to 7 letters and digits (MSFS 2024 has 6 and 7 character idents such as AR0198), so the filter's glob characters (`*`, `?`) can never reach it ("EG*" would turn a quick update into a whole-region one); and `BuildDatabaseAsync` runs a config override through the same `NavdataReaderConfig.IsUsableFile` check as the shipped file, so a copy that vanished stops the build instead of falling back to the unfiltered config. Every other line of the copy is the shipped file's (the World of Jetways exclusion included), so a filtered build makes the same choices for an airport as a full one.

## NAV-8

- `AirportDatabaseMerger.Merge` replaces only what an airport owns: airport, airport_file, runways and their ends, starts, helipads, parking, taxi paths, aprons, COM, approaches with their legs and transitions, and ILS. Waypoints, VORs, NDBs, airways, nav_search, MSA and holdings are not touched. A replaced airport KEEPS its `airport_id`, because terminal waypoints and nav_search point at it by id; every other copied row gets a fresh id above the table maximum and every link between copied rows is renumbered; a link to another airport's row (FS2024 helipad starts carry one) becomes NULL. ILS are replaced where the new data has some; otherwise the old ones are kept and re-linked by runway name. Airport-less ILS (193 in an FS2024 build, matched by position elsewhere) are never touched. A replaced airport whose new data has no runways, taxiways or parking while the database has some is REFUSED as a failed read, not treated as a scenery change. The merge turns foreign-key enforcement OFF for its connection: Microsoft.Data.Sqlite enables it per connection, navdatareader databases are written without it, and deleting an airport row that waypoints point at is otherwise refused mid-merge. Characterised by `AirportDatabaseMergerTests`; `tools/AirportUpdateProbe` runs the merge against COPIES of a real database and checks that every updated airport reads back identically and every other row of every table is unchanged. Re-run it before changing the merge.
