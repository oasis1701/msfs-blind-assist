using System.Globalization;
using Microsoft.Data.Sqlite;

namespace MSFSBlindAssist.Database;

/// <summary>A refusal the pilot should hear in full: nothing was changed.</summary>
public sealed class AirportUpdateException : Exception
{
    public AirportUpdateException(string message) : base(message) { }
}

/// <summary>What <see cref="AirportDatabaseMerger.Merge"/> did, airport by airport and table by table.</summary>
public sealed class AirportMergeResult
{
    /// <summary>Airports that were in the database and now carry the new data.</summary>
    public List<string> Replaced { get; } = new();
    /// <summary>Airports the database did not have before.</summary>
    public List<string> Added { get; } = new();
    /// <summary>Requested airports the new data does not contain — left exactly as they were.</summary>
    public List<string> NotInNewData { get; } = new();
    /// <summary>
    /// Replaced airports whose new data carried no ILS while the database had some: the old ILS
    /// rows were kept and re-linked to the new runways by name (see the ILS note on the class).
    /// </summary>
    public List<string> KeptOldIls { get; } = new();

    /// <summary>(ident, airport id in the new data, airport id in the database after the merge).</summary>
    public List<(string Ident, long SourceId, long TargetId)> Airports { get; } = new();

    public Dictionary<string, long> TotalsBefore { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, long> Deleted { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, long> Inserted { get; } = new(StringComparer.Ordinal);

    public bool ChangedAnything => Replaced.Count + Added.Count > 0;
}

/// <summary>
/// Replaces some airports in a navdatareader (Little Navmap) database with the same airports
/// from a second, smaller navdatareader database — the one a filtered navdatareader run
/// (IncludeAirportIcaoFilter) writes. Used by <see cref="PartialAirportUpdater"/> on a STAGING
/// COPY of the pilot's database, never on the live file.
///
/// <para><b>What moves:</b> everything navdatareader stores under an airport — the airport row,
/// airport_file, runways and their ends, start positions, helipads, parking, taxi paths, aprons,
/// COM frequencies, approaches/SIDs/STARs with their legs, transitions and transition legs, and
/// the airport's ILS. <b>What does not:</b> waypoints, VORs, NDBs, airways, nav_search,
/// boundaries, MSA and holdings — they are not per-airport data, the filtered run may not even
/// contain them, and BA's airport features do not depend on them changing.</para>
///
/// <para><b>Ids.</b> A replaced airport KEEPS its airport_id, so the waypoints, VORs, NDBs and
/// nav_search rows that point at it stay correct. An added airport takes max(airport_id) + 1 and
/// those rows are linked to it by ident, exactly as navdatareader's own "Updating Navaids" script
/// does. Every other copied row gets a fresh id above the table's current maximum, and every link
/// between copied rows is renumbered with it. A link from a copied row to something that does NOT
/// belong to the same airport in the new data (navdatareader writes such links on FS2024 helipad
/// start positions) is set to NULL rather than copied as a number that would point at some other
/// airport's row.</para>
///
/// <para><b>ILS.</b> navdatareader may read ILS with the navaids rather than the airport. If the
/// new data has ILS for an airport, they replace the old ones. If it has NONE while the database
/// has some, the old ILS are kept and re-linked to the new runway ends by runway name (the same
/// query navdatareader uses) — losing an ILS is the worse failure for a pilot, and a scenery that
/// really removed one is rare. <see cref="AirportMergeResult.KeptOldIls"/> says where.</para>
///
/// <para>The whole merge is ONE transaction: any error rolls back and leaves the file as it was.
/// <see cref="Verify"/> then checks the result before the caller may swap it in. Characterised by
/// <c>AirportDatabaseMergerTests</c>; run against real databases with <c>tools/AirportUpdateProbe</c>.</para>
/// </summary>
public static class AirportDatabaseMerger
{
    /// <summary>Every table whose rows the merge copies, with its primary key.</summary>
    internal static readonly (string Table, string Key)[] CopiedTables =
    {
        ("airport", "airport_id"),
        ("airport_file", "airport_file_id"),
        ("runway_end", "runway_end_id"),
        ("runway", "runway_id"),
        ("start", "start_id"),
        ("helipad", "helipad_id"),
        ("parking", "parking_id"),
        ("taxi_path", "taxi_path_id"),
        ("apron", "apron_id"),
        ("com", "com_id"),
        ("approach", "approach_id"),
        ("approach_leg", "approach_leg_id"),
        ("transition", "transition_id"),
        ("transition_leg", "transition_leg_id"),
        ("ils", "ils_id"),
        ("bgl_file", "bgl_file_id"),
        ("scenery_area", "scenery_area_id"),
    };

    /// <summary>Tables the merge only UPDATES (an added airport's links), never copies.</summary>
    private static readonly string[] LinkedTables = { "waypoint", "vor", "ndb", "nav_search" };

    /// <summary>Plain per-airport tables: rows owned through airport_id and nothing else to renumber.</summary>
    private static readonly string[] SimpleAirportTables = { "parking", "taxi_path", "apron", "com" };

    public static AirportMergeResult Merge(SqliteConnection target, string sourcePath, IReadOnlyCollection<string> idents)
    {
        if (idents.Count == 0) throw new ArgumentException("No airports to merge.", nameof(idents));
        if (!File.Exists(sourcePath)) throw new AirportUpdateException($"The new airport data was not found at {sourcePath}.");

        var result = new AirportMergeResult();
        // Microsoft.Data.Sqlite switches foreign-key ENFORCEMENT on for every connection, while
        // navdatareader writes its databases without it: waypoints, VORs and nav_search point at
        // airports by id, so deleting an airport row that is about to be re-inserted under the
        // SAME id is refused mid-merge. Enforcement is off for this connection only; Verify checks
        // every link the merge creates. (It cannot be changed inside a transaction, hence here.)
        Exec(target, "PRAGMA foreign_keys = OFF");
        Exec(target, "ATTACH DATABASE $path AS src", ("$path", sourcePath));
        try
        {
            CheckSchemasMatch(target);
            foreach (var (table, _) in CopiedTables)
                result.TotalsBefore[table] = Long(target, $"SELECT count(*) FROM main.{table}");

            Exec(target, "BEGIN IMMEDIATE");
            try
            {
                MergeInTransaction(target, idents, result);
                Exec(target, "COMMIT");
            }
            catch
            {
                try { Exec(target, "ROLLBACK"); } catch { /* the original error is the one to report */ }
                throw;
            }
        }
        finally
        {
            DropTempTables(target);
            Exec(target, "DETACH DATABASE src");
        }
        return result;
    }

    private static void MergeInTransaction(SqliteConnection c, IReadOnlyCollection<string> idents, AirportMergeResult result)
    {
        DropTempTables(c);

        // ---- Which airports, and their ids on both sides -------------------------------------
        Exec(c, "CREATE TEMP TABLE req(ident TEXT PRIMARY KEY)");
        foreach (var ident in idents)
            Exec(c, "INSERT OR IGNORE INTO temp.req(ident) VALUES ($i)", ("$i", ident.ToUpperInvariant()));

        string dupSrc = Text(c, @"SELECT group_concat(i, ', ') FROM (SELECT upper(ident) i FROM src.airport
                                  WHERE upper(ident) IN (SELECT ident FROM temp.req) GROUP BY 1 HAVING count(*) > 1)");
        if (!string.IsNullOrEmpty(dupSrc))
            throw new AirportUpdateException($"The new data lists these airports more than once: {dupSrc}. Nothing was changed.");
        string dupDst = Text(c, @"SELECT group_concat(i, ', ') FROM (SELECT upper(ident) i FROM main.airport
                                  WHERE upper(ident) IN (SELECT ident FROM temp.req) GROUP BY 1 HAVING count(*) > 1)");
        if (!string.IsNullOrEmpty(dupDst))
            throw new AirportUpdateException($"Your database lists these airports more than once: {dupDst}. Rebuild the whole database instead.");

        Exec(c, @"CREATE TEMP TABLE sel_ap(src_id INTEGER PRIMARY KEY, ident TEXT NOT NULL UNIQUE,
                                           dst_id INTEGER UNIQUE, is_new INTEGER NOT NULL DEFAULT 0, old_region TEXT)");
        Exec(c, @"INSERT INTO temp.sel_ap(src_id, ident)
                  SELECT airport_id, upper(ident) FROM src.airport WHERE upper(ident) IN (SELECT ident FROM temp.req)");
        Exec(c, @"UPDATE temp.sel_ap SET
                    dst_id     = (SELECT a.airport_id FROM main.airport a WHERE upper(a.ident) = sel_ap.ident),
                    old_region = (SELECT a.region     FROM main.airport a WHERE upper(a.ident) = sel_ap.ident)");
        Exec(c, "UPDATE temp.sel_ap SET is_new = 1 WHERE dst_id IS NULL");

        long nextAirportId = Long(c, "SELECT coalesce(max(airport_id), 0) FROM main.airport") + 1;
        foreach (var srcId in Longs(c, "SELECT src_id FROM temp.sel_ap WHERE is_new = 1 ORDER BY src_id"))
            Exec(c, "UPDATE temp.sel_ap SET dst_id = $d WHERE src_id = $s", ("$d", nextAirportId++), ("$s", srcId));

        foreach (var (ident, src, dst, isNew) in Rows4(c, "SELECT ident, src_id, dst_id, is_new FROM temp.sel_ap ORDER BY ident"))
        {
            result.Airports.Add((ident, src, dst));
            (isNew ? result.Added : result.Replaced).Add(ident);
        }
        result.NotInNewData.AddRange(Strings(c,
            "SELECT ident FROM temp.req WHERE ident NOT IN (SELECT ident FROM temp.sel_ap) ORDER BY ident"));
        if (!result.ChangedAnything) return;

        // ---- A read that came back empty is not a scenery change ------------------------------
        // A replaced airport whose new data has NO runways, taxiways or parking while the database
        // has some is far likelier a failed or partial read (a sim that dropped the SimConnect
        // request, a scenery that did not load) than a real airport with its pavement removed.
        // Refuse rather than swap a working airport for an empty one.
        var emptied = new List<string>();
        foreach (var (ident, srcId, dstId) in result.Airports)
        {
            if (result.Added.Contains(ident)) continue;
            foreach (var (what, table) in new[] { ("runways", "runway"), ("taxiways", "taxi_path"), ("parking", "parking") })
            {
                long had = Long(c, $"SELECT count(*) FROM main.{table} WHERE airport_id = $a", ("$a", dstId));
                long has = Long(c, $"SELECT count(*) FROM src.{table} WHERE airport_id = $a", ("$a", srcId));
                if (had > 0 && has == 0) emptied.Add($"{ident} has no {what} in the new data (your database has {had})");
            }
        }
        if (emptied.Count > 0)
            throw new AirportUpdateException(
                string.Join(". ", emptied) + ". That looks like a failed read rather than a scenery change, so nothing was changed. " +
                "Try again, or rebuild the whole database.");

        // ---- Fresh-id offsets, taken BEFORE any delete so no new id can reuse an old one ------
        var off = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (table, key) in CopiedTables)
            off[table] = Long(c, $"SELECT coalesce(max({key}), 0) FROM main.{table}");

        // ---- The new data's rows that belong to the chosen airports ---------------------------
        Exec(c, "CREATE TEMP TABLE s_end(id INTEGER PRIMARY KEY)");
        Exec(c, @"INSERT OR IGNORE INTO temp.s_end(id)
                  SELECT primary_end_id FROM src.runway WHERE airport_id IN (SELECT src_id FROM temp.sel_ap)
                  UNION SELECT secondary_end_id FROM src.runway WHERE airport_id IN (SELECT src_id FROM temp.sel_ap)");
        Exec(c, "CREATE TEMP TABLE s_start(id INTEGER PRIMARY KEY)");
        Exec(c, "INSERT INTO temp.s_start(id) SELECT start_id FROM src.start WHERE airport_id IN (SELECT src_id FROM temp.sel_ap)");
        Exec(c, "CREATE TEMP TABLE s_app(id INTEGER PRIMARY KEY)");
        Exec(c, "INSERT INTO temp.s_app(id) SELECT approach_id FROM src.approach WHERE airport_id IN (SELECT src_id FROM temp.sel_ap)");
        Exec(c, "CREATE TEMP TABLE s_tr(id INTEGER PRIMARY KEY)");
        Exec(c, "INSERT INTO temp.s_tr(id) SELECT transition_id FROM src.transition WHERE approach_id IN (SELECT id FROM temp.s_app)");

        // ILS: replace where the new data has some, keep (and re-link) where it has none.
        Exec(c, "CREATE TEMP TABLE ils_replace(ident TEXT PRIMARY KEY)");
        Exec(c, @"INSERT OR IGNORE INTO temp.ils_replace(ident)
                  SELECT DISTINCT upper(loc_airport_ident) FROM src.ils
                  WHERE upper(loc_airport_ident) IN (SELECT ident FROM temp.sel_ap)");
        result.KeptOldIls.AddRange(Strings(c, @"
            SELECT s.ident FROM temp.sel_ap s
            WHERE s.is_new = 0 AND s.ident NOT IN (SELECT ident FROM temp.ils_replace)
              AND EXISTS (SELECT 1 FROM main.ils i WHERE upper(i.loc_airport_ident) = s.ident)
            ORDER BY s.ident"));

        // ---- The database's rows for the airports being replaced -------------------------------
        Exec(c, "CREATE TEMP TABLE old_ap(id INTEGER PRIMARY KEY)");
        Exec(c, "INSERT INTO temp.old_ap(id) SELECT dst_id FROM temp.sel_ap WHERE is_new = 0");
        Exec(c, "CREATE TEMP TABLE old_end(id INTEGER PRIMARY KEY)");
        Exec(c, @"INSERT OR IGNORE INTO temp.old_end(id)
                  SELECT primary_end_id FROM main.runway WHERE airport_id IN (SELECT id FROM temp.old_ap)
                  UNION SELECT secondary_end_id FROM main.runway WHERE airport_id IN (SELECT id FROM temp.old_ap)");
        Exec(c, "CREATE TEMP TABLE old_app(id INTEGER PRIMARY KEY)");
        Exec(c, "INSERT INTO temp.old_app(id) SELECT approach_id FROM main.approach WHERE airport_id IN (SELECT id FROM temp.old_ap)");
        Exec(c, "CREATE TEMP TABLE old_tr(id INTEGER PRIMARY KEY)");
        Exec(c, "INSERT INTO temp.old_tr(id) SELECT transition_id FROM main.transition WHERE approach_id IN (SELECT id FROM temp.old_app)");

        // ---- Delete, children first -----------------------------------------------------------
        Delete(c, result, "transition_leg", "transition_id IN (SELECT id FROM temp.old_tr)");
        Delete(c, result, "transition", "transition_id IN (SELECT id FROM temp.old_tr)");
        Delete(c, result, "approach_leg", "approach_id IN (SELECT id FROM temp.old_app)");
        Delete(c, result, "approach", "approach_id IN (SELECT id FROM temp.old_app)");
        Delete(c, result, "helipad", "airport_id IN (SELECT id FROM temp.old_ap)");
        Delete(c, result, "start", "airport_id IN (SELECT id FROM temp.old_ap)");
        foreach (var table in SimpleAirportTables)
            Delete(c, result, table, "airport_id IN (SELECT id FROM temp.old_ap)");
        Delete(c, result, "runway", "airport_id IN (SELECT id FROM temp.old_ap)");
        Delete(c, result, "ils", "upper(loc_airport_ident) IN (SELECT ident FROM temp.ils_replace)");
        // A kept ILS that pointed at a deleted runway end is re-linked by name further down.
        Exec(c, "UPDATE main.ils SET loc_runway_end_id = NULL WHERE loc_runway_end_id IN (SELECT id FROM temp.old_end)");
        Delete(c, result, "runway_end", "runway_end_id IN (SELECT id FROM temp.old_end)");
        Delete(c, result, "airport_file", "upper(ident) IN (SELECT ident FROM temp.sel_ap)");
        Delete(c, result, "airport", "airport_id IN (SELECT id FROM temp.old_ap)");

        // ---- Scenery files the copied rows name ------------------------------------------------
        MapFiles(c, off, result);

        // ---- Copy ------------------------------------------------------------------------------
        string O(string t) => off[t].ToString(CultureInfo.InvariantCulture);
        // A link into a table the merge copies: renumbered when the target row was copied for the
        // same airports, NULL otherwise (see the class comment). NULL + n stays NULL in SQL.
        string Link(string column, string selection, string table) =>
            $"CASE WHEN s.{column} IN (SELECT id FROM temp.{selection}) THEN s.{column} + {O(table)} ELSE NULL END";
        const string ApJoin = "JOIN temp.sel_ap m ON m.src_id = s.airport_id";

        Copy(c, result, "airport", $"FROM src.airport s {ApJoin} JOIN temp.file_map f ON f.src_id = s.file_id",
            new() { ["airport_id"] = "m.dst_id", ["file_id"] = "f.dst_id" });
        Copy(c, result, "airport_file",
            "FROM src.airport_file s JOIN temp.file_map f ON f.src_id = s.file_id WHERE upper(s.ident) IN (SELECT ident FROM temp.sel_ap)",
            new() { ["airport_file_id"] = $"s.airport_file_id + {O("airport_file")}", ["file_id"] = "f.dst_id" });
        Copy(c, result, "runway_end", "FROM src.runway_end s WHERE s.runway_end_id IN (SELECT id FROM temp.s_end)",
            new() { ["runway_end_id"] = $"s.runway_end_id + {O("runway_end")}" });
        Copy(c, result, "runway", $"FROM src.runway s {ApJoin}",
            new()
            {
                ["runway_id"] = $"s.runway_id + {O("runway")}",
                ["airport_id"] = "m.dst_id",
                ["primary_end_id"] = $"s.primary_end_id + {O("runway_end")}",
                ["secondary_end_id"] = $"s.secondary_end_id + {O("runway_end")}",
            });
        Copy(c, result, "start", $"FROM src.start s {ApJoin}",
            new()
            {
                ["start_id"] = $"s.start_id + {O("start")}",
                ["airport_id"] = "m.dst_id",
                ["runway_end_id"] = Link("runway_end_id", "s_end", "runway_end"),
            });
        Copy(c, result, "helipad", $"FROM src.helipad s {ApJoin}",
            new()
            {
                ["helipad_id"] = $"s.helipad_id + {O("helipad")}",
                ["airport_id"] = "m.dst_id",
                ["start_id"] = Link("start_id", "s_start", "start"),
            });
        foreach (var table in SimpleAirportTables)
            Copy(c, result, table, $"FROM src.{table} s {ApJoin}",
                new() { [table + "_id"] = $"s.{table}_id + {O(table)}", ["airport_id"] = "m.dst_id" });
        Copy(c, result, "approach", $"FROM src.approach s {ApJoin}",
            new()
            {
                ["approach_id"] = $"s.approach_id + {O("approach")}",
                ["airport_id"] = "m.dst_id",
                ["runway_end_id"] = Link("runway_end_id", "s_end", "runway_end"),
            });
        Copy(c, result, "approach_leg", "FROM src.approach_leg s WHERE s.approach_id IN (SELECT id FROM temp.s_app)",
            new()
            {
                ["approach_leg_id"] = $"s.approach_leg_id + {O("approach_leg")}",
                ["approach_id"] = $"s.approach_id + {O("approach")}",
            });
        Copy(c, result, "transition", "FROM src.transition s WHERE s.transition_id IN (SELECT id FROM temp.s_tr)",
            new()
            {
                ["transition_id"] = $"s.transition_id + {O("transition")}",
                ["approach_id"] = $"s.approach_id + {O("approach")}",
            });
        Copy(c, result, "transition_leg", "FROM src.transition_leg s WHERE s.transition_id IN (SELECT id FROM temp.s_tr)",
            new()
            {
                ["transition_leg_id"] = $"s.transition_leg_id + {O("transition_leg")}",
                ["transition_id"] = $"s.transition_id + {O("transition")}",
            });
        Copy(c, result, "ils", "FROM src.ils s WHERE upper(s.loc_airport_ident) IN (SELECT ident FROM temp.ils_replace)",
            new()
            {
                ["ils_id"] = $"s.ils_id + {O("ils")}",
                ["loc_runway_end_id"] = Link("loc_runway_end_id", "s_end", "runway_end"),
            });

        // ---- Links back into the copied rows, with navdatareader's own queries ------------------
        // Kept ILS → the new runway ends, by runway name (navdatareader "Updating ILS").
        foreach (string endColumn in new[] { "primary_end_id", "secondary_end_id" })
            Exec(c, $@"UPDATE main.ils SET loc_runway_end_id = (
                          SELECT e.runway_end_id FROM main.runway_end e
                          JOIN main.runway r ON e.runway_end_id = r.{endColumn}
                          JOIN main.airport a ON r.airport_id = a.airport_id
                          WHERE e.name = ils.loc_runway_name AND a.ident = ils.loc_airport_ident)
                       WHERE loc_runway_end_id IS NULL
                         AND upper(loc_airport_ident) IN (SELECT ident FROM temp.sel_ap)");

        // Terminal waypoints/navaids → the airport by ident (navdatareader "Updating Navaids").
        // A replaced airport kept its id, so this only changes anything for an added one.
        foreach (string table in LinkedTables)
            Exec(c, $@"UPDATE main.{table} SET airport_id = (
                          SELECT a.airport_id FROM main.airport a WHERE a.ident = {table}.airport_ident)
                       WHERE upper(airport_ident) IN (SELECT ident FROM temp.sel_ap WHERE is_new = 1)");

        // Region: the new data fills it from ITS waypoints, which a filtered run may not have read.
        Exec(c, @"UPDATE main.airport SET region = (SELECT s.old_region FROM temp.sel_ap s WHERE s.dst_id = airport.airport_id)
                  WHERE region IS NULL AND airport_id IN (SELECT dst_id FROM temp.sel_ap)");
        foreach (string table in new[] { "waypoint", "vor", "ndb" })
            Exec(c, $@"UPDATE main.airport SET region = (SELECT w.region FROM main.{table} w WHERE w.airport_id = airport.airport_id)
                       WHERE region IS NULL AND airport_id IN (SELECT dst_id FROM temp.sel_ap)");

        // ILS count where the ILS were kept (navdatareader "Updating ILS Count"; where the ILS were
        // replaced the new data's own count already matches them).
        Exec(c, @"UPDATE main.airport SET num_runway_end_ils = coalesce((
                    SELECT count(1) FROM (
                      SELECT r.primary_end_id FROM main.runway r JOIN main.ils i ON r.primary_end_id = i.loc_runway_end_id
                      WHERE r.airport_id = airport.airport_id AND i.gs_range IS NOT NULL AND i.type NOT IN ('G', 'T')
                      UNION
                      SELECT r2.secondary_end_id FROM main.runway r2 JOIN main.ils i2 ON r2.secondary_end_id = i2.loc_runway_end_id
                      WHERE r2.airport_id = airport.airport_id AND i2.gs_range IS NOT NULL AND i2.type NOT IN ('G', 'T'))), 0)
                  WHERE airport_id IN (SELECT dst_id FROM temp.sel_ap WHERE ident NOT IN (SELECT ident FROM temp.ils_replace))");
    }

    /// <summary>
    /// Maps every scenery file a copied row names onto the database's own bgl_file row for the
    /// same file path (and scenery area), adding the file — and its area — when the database
    /// has never seen it (a brand-new add-on).
    /// </summary>
    private static void MapFiles(SqliteConnection c, Dictionary<string, long> off, AirportMergeResult result)
    {
        Exec(c, "CREATE TEMP TABLE file_map(src_id INTEGER PRIMARY KEY, dst_id INTEGER)");
        Exec(c, @"INSERT OR IGNORE INTO temp.file_map(src_id)
                  SELECT file_id FROM src.airport WHERE airport_id IN (SELECT src_id FROM temp.sel_ap)
                  UNION SELECT file_id FROM src.airport_file WHERE upper(ident) IN (SELECT ident FROM temp.sel_ap)");
        Exec(c, @"UPDATE temp.file_map SET dst_id = (
                    SELECT d.bgl_file_id FROM main.bgl_file d JOIN src.bgl_file s ON s.bgl_file_id = file_map.src_id
                    WHERE lower(d.filepath) = lower(s.filepath) ORDER BY d.bgl_file_id LIMIT 1)");

        string O(string t) => off[t].ToString(CultureInfo.InvariantCulture);

        // Areas of the files the database lacks: same title and local path, else a new area.
        Exec(c, "CREATE TEMP TABLE area_map(src_id INTEGER PRIMARY KEY, dst_id INTEGER)");
        Exec(c, @"INSERT OR IGNORE INTO temp.area_map(src_id)
                  SELECT s.scenery_area_id FROM src.bgl_file s
                  WHERE s.bgl_file_id IN (SELECT src_id FROM temp.file_map WHERE dst_id IS NULL)");
        Exec(c, @"UPDATE temp.area_map SET dst_id = (
                    SELECT d.scenery_area_id FROM main.scenery_area d JOIN src.scenery_area s ON s.scenery_area_id = area_map.src_id
                    WHERE d.title IS s.title AND d.local_path IS s.local_path ORDER BY d.scenery_area_id LIMIT 1)");
        Copy(c, result, "scenery_area",
            "FROM src.scenery_area s WHERE s.scenery_area_id IN (SELECT src_id FROM temp.area_map WHERE dst_id IS NULL)",
            new() { ["scenery_area_id"] = $"s.scenery_area_id + {O("scenery_area")}" });
        Exec(c, $"UPDATE temp.area_map SET dst_id = src_id + {O("scenery_area")} WHERE dst_id IS NULL");

        Copy(c, result, "bgl_file",
            "FROM src.bgl_file s JOIN temp.area_map a ON a.src_id = s.scenery_area_id " +
            "WHERE s.bgl_file_id IN (SELECT src_id FROM temp.file_map WHERE dst_id IS NULL)",
            new() { ["bgl_file_id"] = $"s.bgl_file_id + {O("bgl_file")}", ["scenery_area_id"] = "a.dst_id" });
        Exec(c, $"UPDATE temp.file_map SET dst_id = src_id + {O("bgl_file")} WHERE dst_id IS NULL");
    }

    /// <summary>
    /// Checks the merged file before it may replace the pilot's database. Returns every problem
    /// found (empty = good). Opens the new data again itself, so it judges the file as written.
    /// </summary>
    public static List<string> Verify(SqliteConnection target, string sourcePath, AirportMergeResult result)
    {
        var problems = new List<string>();
        Exec(target, "ATTACH DATABASE $path AS src", ("$path", sourcePath));
        try
        {
            // 1. Every table: before − deleted + inserted. Anything else touched another airport.
            foreach (var (table, _) in CopiedTables)
            {
                long expected = result.TotalsBefore[table]
                    - result.Deleted.GetValueOrDefault(table) + result.Inserted.GetValueOrDefault(table);
                long actual = Long(target, $"SELECT count(*) FROM main.{table}");
                if (actual != expected)
                    problems.Add($"{table} has {actual} rows, expected {expected}.");
            }

            // 2. Each airport: the same rows as the new data, table by table.
            foreach (var (ident, srcId, dstId) in result.Airports)
            {
                if (Long(target, "SELECT count(*) FROM main.airport WHERE airport_id = $d AND upper(ident) = $i",
                        ("$d", dstId), ("$i", ident)) != 1)
                {
                    problems.Add($"{ident}: airport row missing after the update.");
                    continue;
                }
                foreach (var (table, query) in PerAirportCounts)
                {
                    long want = Long(target, query.Replace("{db}", "src"), ("$a", srcId));
                    long got = Long(target, query.Replace("{db}", "main"), ("$a", dstId));
                    if (want != got)
                        problems.Add($"{ident}: {table} has {got} rows, the new data has {want}.");
                }

                long srcFiles = Long(target, "SELECT count(*) FROM src.airport_file WHERE upper(ident) = $i", ("$i", ident));
                long dstFiles = Long(target, "SELECT count(*) FROM main.airport_file WHERE upper(ident) = $i", ("$i", ident));
                if (srcFiles != dstFiles)
                    problems.Add($"{ident}: airport_file has {dstFiles} rows, the new data has {srcFiles}.");

                // ILS are compared only where the new data HAS some: where it has none the old
                // ones were kept on purpose (KeptOldIls).
                long srcIls = Long(target, "SELECT count(*) FROM src.ils WHERE upper(loc_airport_ident) = $i", ("$i", ident));
                long dstIls = Long(target, "SELECT count(*) FROM main.ils WHERE upper(loc_airport_ident) = $i", ("$i", ident));
                if (srcIls > 0 && srcIls != dstIls)
                    problems.Add($"{ident}: {dstIls} ILS, the new data has {srcIls}.");
            }

            // 3. No link from an updated airport's rows points at nothing.
            string ids = string.Join(",", result.Airports.Select(a => a.TargetId.ToString(CultureInfo.InvariantCulture)));
            if (ids.Length > 0)
            {
                foreach (var (what, query) in DanglingLinkChecks)
                {
                    long bad = Long(target, query.Replace("{ids}", ids));
                    if (bad > 0) problems.Add($"{bad} {what}.");
                }
            }

            // 4. SQLite's own consistency check of the whole file.
            string check = Text(target, "PRAGMA quick_check");
            if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
                problems.Add($"Database check failed: {check}");
        }
        finally
        {
            Exec(target, "DETACH DATABASE src");
        }
        return problems;
    }

    private static readonly (string Table, string Query)[] PerAirportCounts =
    {
        ("runways", "SELECT count(*) FROM {db}.runway WHERE airport_id = $a"),
        ("runway ends", @"SELECT count(*) FROM {db}.runway_end WHERE runway_end_id IN (
                            SELECT primary_end_id FROM {db}.runway WHERE airport_id = $a
                            UNION SELECT secondary_end_id FROM {db}.runway WHERE airport_id = $a)"),
        ("start positions", "SELECT count(*) FROM {db}.start WHERE airport_id = $a"),
        ("helipads", "SELECT count(*) FROM {db}.helipad WHERE airport_id = $a"),
        ("parking spots", "SELECT count(*) FROM {db}.parking WHERE airport_id = $a"),
        ("taxi paths", "SELECT count(*) FROM {db}.taxi_path WHERE airport_id = $a"),
        ("aprons", "SELECT count(*) FROM {db}.apron WHERE airport_id = $a"),
        ("frequencies", "SELECT count(*) FROM {db}.com WHERE airport_id = $a"),
        ("procedures", "SELECT count(*) FROM {db}.approach WHERE airport_id = $a"),
        ("procedure legs", @"SELECT count(*) FROM {db}.approach_leg WHERE approach_id IN (
                               SELECT approach_id FROM {db}.approach WHERE airport_id = $a)"),
        ("transitions", @"SELECT count(*) FROM {db}.transition WHERE approach_id IN (
                            SELECT approach_id FROM {db}.approach WHERE airport_id = $a)"),
        ("transition legs", @"SELECT count(*) FROM {db}.transition_leg WHERE transition_id IN (
                                SELECT transition_id FROM {db}.transition WHERE approach_id IN (
                                  SELECT approach_id FROM {db}.approach WHERE airport_id = $a))"),
    };

    private static readonly (string What, string Query)[] DanglingLinkChecks =
    {
        ("runways point at a missing runway end", @"SELECT count(*) FROM main.runway r WHERE r.airport_id IN ({ids})
            AND (NOT EXISTS (SELECT 1 FROM main.runway_end e WHERE e.runway_end_id = r.primary_end_id)
              OR NOT EXISTS (SELECT 1 FROM main.runway_end e WHERE e.runway_end_id = r.secondary_end_id))"),
        ("procedures point at a missing runway end", @"SELECT count(*) FROM main.approach p WHERE p.airport_id IN ({ids})
            AND p.runway_end_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM main.runway_end e WHERE e.runway_end_id = p.runway_end_id)"),
        ("start positions point at a missing runway end", @"SELECT count(*) FROM main.start s WHERE s.airport_id IN ({ids})
            AND s.runway_end_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM main.runway_end e WHERE e.runway_end_id = s.runway_end_id)"),
        ("helipads point at a missing start position", @"SELECT count(*) FROM main.helipad h WHERE h.airport_id IN ({ids})
            AND h.start_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM main.start s WHERE s.start_id = h.start_id)"),
        ("ILS point at a runway end of another airport", @"SELECT count(*) FROM main.ils i
            JOIN main.runway r ON (r.primary_end_id = i.loc_runway_end_id OR r.secondary_end_id = i.loc_runway_end_id)
            JOIN main.airport a ON a.airport_id = r.airport_id
            WHERE r.airport_id IN ({ids}) AND upper(a.ident) <> upper(i.loc_airport_ident)"),
        ("ILS point at a missing runway end", @"SELECT count(*) FROM main.ils i
            WHERE upper(i.loc_airport_ident) IN (SELECT upper(ident) FROM main.airport WHERE airport_id IN ({ids}))
            AND i.loc_runway_end_id IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM main.runway_end e WHERE e.runway_end_id = i.loc_runway_end_id)"),
        ("airports point at a missing scenery file", @"SELECT count(*) FROM main.airport a WHERE a.airport_id IN ({ids})
            AND NOT EXISTS (SELECT 1 FROM main.bgl_file b WHERE b.bgl_file_id = a.file_id)"),
    };

    // ------------------------------------------------------------------------------------------

    /// <summary>
    /// The two databases must come from the same navdatareader schema: same version in
    /// metadata, same columns in the same order in every table the merge reads or writes.
    /// </summary>
    private static void CheckSchemasMatch(SqliteConnection c)
    {
        string mainVer = Text(c, "SELECT db_version_major || '.' || db_version_minor FROM main.metadata");
        string srcVer = Text(c, "SELECT db_version_major || '.' || db_version_minor FROM src.metadata");
        if (mainVer != srcVer)
            throw new AirportUpdateException(
                $"Your database was built by a different navdatareader version (schema {mainVer}, new data {srcVer}). " +
                "Rebuild the whole database once, then airport updates will work.");

        string mainSource = Text(c, "SELECT data_source FROM main.metadata");
        string srcSource = Text(c, "SELECT data_source FROM src.metadata");
        if (!string.Equals(mainSource, srcSource, StringComparison.OrdinalIgnoreCase))
            throw new AirportUpdateException(
                $"The new data was read from a different simulator ({srcSource}) than your database ({mainSource}). Nothing was changed.");

        foreach (var table in CopiedTables.Select(t => t.Table).Concat(LinkedTables))
        {
            var mainCols = Columns(c, "main", table);
            var srcCols = Columns(c, "src", table);
            if (mainCols.Count == 0 || !mainCols.SequenceEqual(srcCols, StringComparer.OrdinalIgnoreCase))
                throw new AirportUpdateException(
                    $"The {table} table differs between your database and the new data. Rebuild the whole database instead.");
        }
    }

    private static void Copy(SqliteConnection c, AirportMergeResult result, string table, string fromClause,
        Dictionary<string, string> overrides)
    {
        var columns = Columns(c, "main", table);
        foreach (var key in overrides.Keys)
            if (!columns.Contains(key, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{table} has no column {key}.");

        string list = string.Join(", ", columns.Select(Quote));
        string values = string.Join(", ", columns.Select(col =>
            overrides.TryGetValue(col, out var expr) ? expr : "s." + Quote(col)));
        long n = Exec(c, $"INSERT INTO main.{table} ({list}) SELECT {values} {fromClause}");
        result.Inserted[table] = result.Inserted.GetValueOrDefault(table) + n;
    }

    private static void Delete(SqliteConnection c, AirportMergeResult result, string table, string where)
    {
        long n = Exec(c, $"DELETE FROM main.{table} WHERE {where}");
        result.Deleted[table] = result.Deleted.GetValueOrDefault(table) + n;
    }

    private static void DropTempTables(SqliteConnection c)
    {
        foreach (var t in new[] { "req", "sel_ap", "s_end", "s_start", "s_app", "s_tr", "ils_replace",
                                  "old_ap", "old_end", "old_app", "old_tr", "file_map", "area_map" })
            Exec(c, $"DROP TABLE IF EXISTS temp.{t}");
    }

    private static List<string> Columns(SqliteConnection c, string schema, string table)
    {
        var cols = new List<string>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"PRAGMA {schema}.table_info({Quote(table)})";
        using var r = cmd.ExecuteReader();
        while (r.Read()) cols.Add(r.GetString(1));
        return cols;
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static long Exec(SqliteConnection c, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 0;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection c, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 0;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        var v = cmd.ExecuteScalar();
        return v is DBNull ? null : v;
    }

    private static long Long(SqliteConnection c, string sql, params (string Name, object Value)[] args) =>
        Convert.ToInt64(Scalar(c, sql, args) ?? 0L, CultureInfo.InvariantCulture);

    private static string Text(SqliteConnection c, string sql) =>
        Convert.ToString(Scalar(c, sql), CultureInfo.InvariantCulture) ?? "";

    private static List<long> Longs(SqliteConnection c, string sql)
    {
        var list = new List<long>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(r.GetInt64(0));
        return list;
    }

    private static List<string> Strings(SqliteConnection c, string sql)
    {
        var list = new List<string>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    private static List<(string, long, long, bool)> Rows4(SqliteConnection c, string sql)
    {
        var list = new List<(string, long, long, bool)>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add((r.GetString(0), r.GetInt64(1), r.GetInt64(2), r.GetInt64(3) != 0));
        return list;
    }
}
