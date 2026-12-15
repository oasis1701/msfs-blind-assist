// AirportUpdateProbe — runs the "Update these airports" merge (AirportDatabaseMerger) against
// COPIES of a real navdatareader database and checks the result, without navdatareader or a sim.
//
//   dotnet run --project tools/AirportUpdateProbe -- <database.sqlite> <FS2020|FS2024> <workDir> EGLL LMML ...
//
// The source database is only ever READ. Every scenario works on copies in <workDir>:
//   1  extract  — merge the airports from the real database into an EMPTY one with the same
//                 schema. That is the "added airport" path, and its output stands in for the
//                 small database a filtered navdatareader run writes. A made-up ident (ZZZZ) is
//                 asked for too and must come back as "not in the new data".
//   2  replace  — merge that extract back into a copy of the real database. Every updated
//                 airport must read back exactly as before (ids aside), every other row of every
//                 table must be byte-for-byte unchanged, and the taxi network must build the same.
//   3  changed  — the extract with half of one airport's parking and one procedure removed:
//                 the merged airport must have exactly the reduced set, everything else unchanged.
//   4  no ILS   — the extract with one airport's ILS removed: the old ILS must be kept and linked
//                 to the NEW runway ends by name.
//   5  empty    — the extract with one airport's taxiways removed: the merge must refuse and leave
//                 the database untouched.
// Exit code 0 = every check passed.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Navigation;

if (args.Length < 4)
{
    Console.WriteLine("usage: AirportUpdateProbe <database.sqlite> <FS2020|FS2024> <workDir> <ICAO> [ICAO...]");
    return 2;
}

string realDb = Path.GetFullPath(args[0]);
string sim = args[1];
string work = Path.GetFullPath(args[2]);
var idents = args.Skip(3).Select(a => a.ToUpperInvariant()).ToList();
Directory.CreateDirectory(work);

int failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
    if (!ok) failures++;
}

var sw = Stopwatch.StartNew();
string T() => $"{sw.Elapsed.TotalSeconds,6:0.0}s";

// ---- 0. an empty database with the real schema --------------------------------------------
string empty = Path.Combine(work, "empty.sqlite");
File.Delete(empty);
using (var c = Open(empty, write: true))
{
    Exec(c, "ATTACH DATABASE $p AS real", ("$p", realDb));
    foreach (var sql in Strings(c, "SELECT sql FROM real.sqlite_master WHERE type = 'table' AND sql IS NOT NULL AND name NOT LIKE 'sqlite_%'"))
        Exec(c, sql);
    foreach (var sql in Strings(c, "SELECT sql FROM real.sqlite_master WHERE type = 'index' AND sql IS NOT NULL"))
        Exec(c, sql);
    Exec(c, "INSERT INTO main.metadata SELECT * FROM real.metadata");
    Exec(c, "DETACH DATABASE real");
}

// ---- 1. extract (the "added" path) ---------------------------------------------------------
Console.WriteLine($"{T()} 1. extract {string.Join(",", idents)} (+ZZZZ) into an empty database");
string extract = Path.Combine(work, "extract.sqlite");
File.Copy(empty, extract, true);
var r1 = MergeAndVerify(extract, realDb, idents.Append("ZZZZ").ToList(), out var p1, out double mergeSec1);
Check(r1.Added.OrderBy(x => x).SequenceEqual(idents.OrderBy(x => x)), $"all added: {string.Join(",", r1.Added)}");
Check(r1.NotInNewData.SequenceEqual(new[] { "ZZZZ" }), $"ZZZZ reported not found ({string.Join(",", r1.NotInNewData)})");
Check(p1.Count == 0, "verify clean" + Problems(p1));
Check(SameAirportContent(realDb, extract, idents), "every airport reads back exactly as in the real database");
Check(SameTaxiNetworks(realDb, extract, idents, sim, compareIls: false), "taxi networks build identically (ILS not compared: the extract has no airport-less ILS)");

// ---- 2. replace round trip -----------------------------------------------------------------
Console.WriteLine($"{T()} 2. replace: merge the extract back into a copy of the real database");
string replaced = Path.Combine(work, "replaced.sqlite");
File.Copy(realDb, replaced, true);
var r2 = MergeAndVerify(replaced, extract, idents, out var p2, out double mergeSec2);
Console.WriteLine($"         merge+verify {mergeSec2:0.0}s");
Check(r2.Replaced.OrderBy(x => x).SequenceEqual(idents.OrderBy(x => x)) && r2.Added.Count == 0, $"all replaced: {string.Join(",", r2.Replaced)}");
Check(p2.Count == 0, "verify clean" + Problems(p2));
Check(SameAirportContent(realDb, replaced, idents), "updated airports read back exactly as before");
Check(OthersUnchanged(realDb, replaced, idents), "every other row in every table unchanged");
Check(SameTaxiNetworks(realDb, replaced, idents, sim, compareIls: true), "taxi networks build identically");
Check(PartialAirportUpdater.CheckTaxiNetworks(replaced, sim, r2).Count == 0, "the updater's own taxi-network check passes");
File.Delete(replaced);

// ---- 3. changed data -----------------------------------------------------------------------
string victim = idents[0];
Console.WriteLine($"{T()} 3. changed: {victim} loses half its parking and one procedure");
string changedSrc = Path.Combine(work, "changed-src.sqlite");
File.Copy(extract, changedSrc, true);
long wantParking, wantApproaches;
using (var c = Open(changedSrc, write: true))
{
    long ap = Long(c, "SELECT airport_id FROM airport WHERE ident = $i", ("$i", victim));
    Exec(c, "DELETE FROM parking WHERE airport_id = $a AND parking_id % 2 = 0", ("$a", ap));
    long app = Long(c, "SELECT coalesce(min(approach_id), -1) FROM approach WHERE airport_id = $a", ("$a", ap));
    Exec(c, "DELETE FROM transition_leg WHERE transition_id IN (SELECT transition_id FROM transition WHERE approach_id = $p)", ("$p", app));
    Exec(c, "DELETE FROM transition WHERE approach_id = $p", ("$p", app));
    Exec(c, "DELETE FROM approach_leg WHERE approach_id = $p", ("$p", app));
    Exec(c, "DELETE FROM approach WHERE approach_id = $p", ("$p", app));
    wantParking = Long(c, "SELECT count(*) FROM parking WHERE airport_id = $a", ("$a", ap));
    wantApproaches = Long(c, "SELECT count(*) FROM approach WHERE airport_id = $a", ("$a", ap));
}
string changed = Path.Combine(work, "changed.sqlite");
File.Copy(realDb, changed, true);
var r3 = MergeAndVerify(changed, changedSrc, new List<string> { victim }, out var p3, out _);
Check(p3.Count == 0, "verify clean" + Problems(p3));
using (var c = Open(changed, write: false))
{
    long ap = Long(c, "SELECT airport_id FROM airport WHERE ident = $i", ("$i", victim));
    long gotParking = Long(c, "SELECT count(*) FROM parking WHERE airport_id = $a", ("$a", ap));
    long gotApproaches = Long(c, "SELECT count(*) FROM approach WHERE airport_id = $a", ("$a", ap));
    Check(gotParking == wantParking, $"parking {gotParking} = new data {wantParking}");
    Check(gotApproaches == wantApproaches, $"procedures {gotApproaches} = new data {wantApproaches}");
}
Check(OthersUnchanged(realDb, changed, new List<string> { victim }), "every other airport unchanged");
File.Delete(changed);
File.Delete(changedSrc);

// ---- 4. new data without ILS ---------------------------------------------------------------
string ilsAirport;
using (var c = Open(extract, write: false))
    ilsAirport = Strings(c, "SELECT upper(loc_airport_ident) FROM ils WHERE loc_runway_end_id IS NOT NULL GROUP BY 1 ORDER BY count(*) DESC LIMIT 1").FirstOrDefault() ?? "";
if (ilsAirport.Length == 0)
{
    Console.WriteLine($"{T()} 4. no ILS: skipped (none of these airports has an ILS)");
}
else
{
    Console.WriteLine($"{T()} 4. no ILS: {ilsAirport}'s new data has no ILS");
    string noIlsSrc = Path.Combine(work, "noils-src.sqlite");
    File.Copy(extract, noIlsSrc, true);
    using (var c = Open(noIlsSrc, write: true))
        Exec(c, "DELETE FROM ils WHERE upper(loc_airport_ident) = $i", ("$i", ilsAirport));
    string noIls = Path.Combine(work, "noils.sqlite");
    File.Copy(realDb, noIls, true);
    var r4 = MergeAndVerify(noIls, noIlsSrc, new List<string> { ilsAirport }, out var p4, out _);
    Check(p4.Count == 0, "verify clean" + Problems(p4));
    Check(r4.KeptOldIls.SequenceEqual(new[] { ilsAirport }), $"old ILS kept for {string.Join(",", r4.KeptOldIls)}");
    Check(SameAirportContent(realDb, noIls, new List<string> { ilsAirport }), "ILS still linked to the right runway ends (by name)");
    using (var c = Open(noIls, write: false))
    {
        long linked = Long(c, @"SELECT count(*) FROM ils i JOIN runway_end e ON e.runway_end_id = i.loc_runway_end_id
                               JOIN runway r ON r.primary_end_id = e.runway_end_id OR r.secondary_end_id = e.runway_end_id
                               JOIN airport a ON a.airport_id = r.airport_id
                               WHERE upper(i.loc_airport_ident) = $i AND a.ident = i.loc_airport_ident AND e.name = i.loc_runway_name",
            ("$i", ilsAirport));
        long all = Long(c, "SELECT count(*) FROM ils WHERE upper(loc_airport_ident) = $i AND loc_runway_end_id IS NOT NULL", ("$i", ilsAirport));
        Check(linked == all && all > 0, $"{linked} of {all} kept ILS point at this airport's runway end of the same name");
    }
    File.Delete(noIls);
    File.Delete(noIlsSrc);
}

// ---- 5. an empty read must be refused ------------------------------------------------------
Console.WriteLine($"{T()} 5. empty read: {victim}'s new data has no taxiways");
string emptySrc = Path.Combine(work, "emptyread-src.sqlite");
File.Copy(extract, emptySrc, true);
using (var c = Open(emptySrc, write: true))
    Exec(c, "DELETE FROM taxi_path WHERE airport_id = (SELECT airport_id FROM airport WHERE ident = $i)", ("$i", victim));
string refused = Path.Combine(work, "refused.sqlite");
File.Copy(realDb, refused, true);
string? refusal = null;
try
{
    using var c = Open(refused, write: true);
    AirportDatabaseMerger.Merge(c, emptySrc, new List<string> { victim });
}
catch (AirportUpdateException ex) { refusal = ex.Message; }
Check(refusal != null, "refused: " + (refusal ?? "(no refusal)"));
Check(OthersUnchanged(realDb, refused, new List<string>()), "database left completely unchanged");
File.Delete(refused);
File.Delete(emptySrc);

File.Delete(extract);
File.Delete(empty);
Console.WriteLine($"{T()} done — {(failures == 0 ? "ALL PASSED" : $"{failures} FAILED")}");
return failures == 0 ? 0 : 1;

// =============================================================================================

static AirportMergeResult MergeAndVerify(string target, string source, List<string> ids, out List<string> problems, out double seconds)
{
    var sw = Stopwatch.StartNew();
    using var c = Open(target, write: true);
    var result = AirportDatabaseMerger.Merge(c, source, ids);
    problems = result.ChangedAnything ? AirportDatabaseMerger.Verify(c, source, result) : new List<string>();
    seconds = sw.Elapsed.TotalSeconds;
    return result;
}

static string Problems(List<string> p) => p.Count == 0 ? "" : ": " + string.Join(" | ", p.Take(5));

// ---- content of an airport, with ids replaced by what they point at --------------------------

static bool SameAirportContent(string a, string b, List<string> ids)
{
    bool same = true;
    foreach (var ident in ids)
    {
        var da = AirportDump(a, ident);
        var db = AirportDump(b, ident);
        foreach (var table in da.Keys)
        {
            var la = da[table];
            var lb = db.GetValueOrDefault(table) ?? new List<string>();
            if (!la.SequenceEqual(lb))
            {
                same = false;
                int i = 0;
                while (i < la.Count && i < lb.Count && la[i] == lb[i]) i++;
                Console.WriteLine($"         {ident} {table}: {la.Count} vs {lb.Count} rows, first difference at row {i}");
                if (i < la.Count) Console.WriteLine($"           before: {Trim(la[i])}");
                if (i < lb.Count) Console.WriteLine($"           after:  {Trim(lb[i])}");
            }
        }
    }
    return same;
}

static string Trim(string s) => s.Length > 300 ? s[..300] + "…" : s;

static Dictionary<string, List<string>> AirportDump(string dbPath, string ident)
{
    using var c = Open(dbPath, write: false);
    long ap = Long(c, "SELECT coalesce((SELECT airport_id FROM airport WHERE ident = $i), -1)", ("$i", ident));
    var d = new Dictionary<string, List<string>>();
    string A = ap.ToString();
    const string ends = "SELECT primary_end_id FROM runway WHERE airport_id = {A} UNION SELECT secondary_end_id FROM runway WHERE airport_id = {A}";
    string E = ends.Replace("{A}", A);
    string EndName(string col) => $"(SELECT e.name FROM runway_end e WHERE e.runway_end_id = t.{col} AND e.runway_end_id IN ({E}))";

    d["airport"] = Rows(c, "airport", "airport_id,file_id", $"WHERE t.airport_id = {A}",
        "(SELECT filepath FROM bgl_file b WHERE b.bgl_file_id = t.file_id)", "t.airport_id");
    d["airport_file"] = Rows(c, "airport_file", "airport_file_id,file_id", $"WHERE t.ident = '{ident}'",
        "(SELECT filepath FROM bgl_file b WHERE b.bgl_file_id = t.file_id)", "t.airport_file_id");
    d["runway"] = Rows(c, "runway", "runway_id,airport_id,primary_end_id,secondary_end_id", $"WHERE t.airport_id = {A}",
        EndName("primary_end_id") + "," + EndName("secondary_end_id"), "t.runway_id");
    d["runway_end"] = Rows(c, "runway_end", "runway_end_id", $"WHERE t.runway_end_id IN ({E})", null, "t.runway_end_id");
    d["start"] = Rows(c, "start", "start_id,airport_id,runway_end_id", $"WHERE t.airport_id = {A}", EndName("runway_end_id"), "t.start_id");
    d["helipad"] = Rows(c, "helipad", "helipad_id,airport_id,start_id", $"WHERE t.airport_id = {A}",
        $"(SELECT s.lonx || ',' || s.laty FROM start s WHERE s.start_id = t.start_id AND s.airport_id = {A})", "t.helipad_id");
    foreach (var t in new[] { "parking", "taxi_path", "apron", "com" })
        d[t] = Rows(c, t, $"{t}_id,airport_id", $"WHERE t.airport_id = {A}", null, $"t.{t}_id");
    d["approach"] = Rows(c, "approach", "approach_id,airport_id,runway_end_id", $"WHERE t.airport_id = {A}", EndName("runway_end_id"), "t.approach_id");
    string apps = $"SELECT approach_id FROM approach WHERE airport_id = {A}";
    string appOrd = $"(SELECT count(*) FROM approach x WHERE x.airport_id = {A} AND x.approach_id <= t.approach_id)";
    d["approach_leg"] = Rows(c, "approach_leg", "approach_leg_id,approach_id", $"WHERE t.approach_id IN ({apps})", appOrd, "t.approach_id, t.approach_leg_id");
    d["transition"] = Rows(c, "transition", "transition_id,approach_id", $"WHERE t.approach_id IN ({apps})", appOrd, "t.approach_id, t.transition_id");
    string trs = $"SELECT transition_id FROM transition WHERE approach_id IN ({apps})";
    string trOrd = $"(SELECT count(*) FROM transition x WHERE x.approach_id IN ({apps}) AND x.transition_id <= t.transition_id)";
    d["transition_leg"] = Rows(c, "transition_leg", "transition_leg_id,transition_id", $"WHERE t.transition_id IN ({trs})", trOrd, "t.transition_id, t.transition_leg_id");
    d["ils"] = Rows(c, "ils", "ils_id,loc_runway_end_id", $"WHERE upper(t.loc_airport_ident) = '{ident}'", EndName("loc_runway_end_id"), "t.ils_id");
    return d;
}

static List<string> Rows(SqliteConnection c, string table, string exclude, string where, string? extra, string orderBy)
{
    var skip = exclude.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase);
    var cols = Columns(c, table).Where(x => !skip.Contains(x)).Select(x => "t.\"" + x + "\"").ToList();
    if (extra != null) cols.Add(extra);
    using var cmd = c.CreateCommand();
    cmd.CommandText = $"SELECT {string.Join(",", cols)} FROM {table} t {where} ORDER BY {orderBy}";
    var list = new List<string>();
    using var r = cmd.ExecuteReader();
    while (r.Read()) list.Add(RowText(r));
    return list;
}

static string RowText(SqliteDataReader r)
{
    var sb = new StringBuilder();
    for (int i = 0; i < r.FieldCount; i++)
    {
        if (i > 0) sb.Append('|');
        object v = r.GetValue(i);
        sb.Append(v switch
        {
            DBNull => "∅",
            byte[] bytes => Convert.ToHexString(SHA256.HashData(bytes)),
            double dbl => dbl.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture),
        });
    }
    return sb.ToString();
}

// ---- everything outside the updated airports, byte for byte ---------------------------------

static bool OthersUnchanged(string a, string b, List<string> ids)
{
    bool same = true;
    using var ca = Open(a, write: false);
    using var cb = Open(b, write: false);
    string inList = ids.Count == 0 ? "''" : string.Join(",", ids.Select(i => $"'{i}'"));
    string Aps(SqliteConnection c) => string.Join(",", Strings(c, $"SELECT airport_id FROM airport WHERE upper(ident) IN ({inList})").DefaultIfEmpty("-1"));
    string apsA = Aps(ca), apsB = Aps(cb);

    var checks = new (string Table, string Key, Func<string, string> Where)[]
    {
        ("airport", "airport_id", aps => $"airport_id NOT IN ({aps})"),
        ("airport_file", "airport_file_id", _ => $"upper(ident) NOT IN ({inList})"),
        ("runway", "runway_id", aps => $"airport_id NOT IN ({aps})"),
        ("runway_end", "runway_end_id", aps => $"runway_end_id NOT IN (SELECT primary_end_id FROM runway WHERE airport_id IN ({aps}) UNION SELECT secondary_end_id FROM runway WHERE airport_id IN ({aps}))"),
        ("start", "start_id", aps => $"airport_id NOT IN ({aps})"),
        ("helipad", "helipad_id", aps => $"airport_id NOT IN ({aps})"),
        ("parking", "parking_id", aps => $"airport_id NOT IN ({aps})"),
        ("taxi_path", "taxi_path_id", aps => $"airport_id NOT IN ({aps})"),
        ("apron", "apron_id", aps => $"airport_id NOT IN ({aps})"),
        ("com", "com_id", aps => $"airport_id NOT IN ({aps})"),
        ("approach", "approach_id", aps => $"airport_id NOT IN ({aps})"),
        ("approach_leg", "approach_leg_id", aps => $"approach_id NOT IN (SELECT approach_id FROM approach WHERE airport_id IN ({aps}))"),
        ("transition", "transition_id", aps => $"approach_id NOT IN (SELECT approach_id FROM approach WHERE airport_id IN ({aps}))"),
        ("transition_leg", "transition_leg_id", aps => $"transition_id NOT IN (SELECT transition_id FROM transition WHERE approach_id IN (SELECT approach_id FROM approach WHERE airport_id IN ({aps})))"),
        ("ils", "ils_id", _ => $"coalesce(upper(loc_airport_ident), '') NOT IN ({inList})"),
        ("waypoint", "waypoint_id", _ => "1"),
        ("vor", "vor_id", _ => "1"),
        ("ndb", "ndb_id", _ => "1"),
        ("nav_search", "nav_search_id", _ => "1"),
        ("airway", "airway_id", _ => "1"),
        ("metadata", "rowid", _ => "1"),
    };
    foreach (var (table, key, where) in checks)
    {
        var (na, ha) = TableHash(ca, table, key, where(apsA));
        var (nb, hb) = TableHash(cb, table, key, where(apsB));
        if (na != nb || ha != hb)
        {
            same = false;
            Console.WriteLine($"         {table}: {na} rows / {nb} rows, hashes {(ha == hb ? "equal" : "DIFFER")}");
        }
    }
    // bgl_file / scenery_area: the original rows unchanged (new files may be appended).
    foreach (var (table, key) in new[] { ("bgl_file", "bgl_file_id"), ("scenery_area", "scenery_area_id") })
    {
        long max = Long(ca, $"SELECT coalesce(max({key}), 0) FROM {table}");
        var (na, ha) = TableHash(ca, table, key, $"{key} <= {max}");
        var (nb, hb) = TableHash(cb, table, key, $"{key} <= {max}");
        if (na != nb || ha != hb) { same = false; Console.WriteLine($"         {table}: original rows changed"); }
    }
    return same;
}

static (long rows, string hash) TableHash(SqliteConnection c, string table, string key, string where)
{
    using var cmd = c.CreateCommand();
    cmd.CommandText = $"SELECT * FROM {table} WHERE {where} ORDER BY {key}";
    using var r = cmd.ExecuteReader();
    using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    long n = 0;
    while (r.Read())
    {
        h.AppendData(Encoding.UTF8.GetBytes(RowText(r) + "\n"));
        n++;
    }
    return (n, Convert.ToHexString(h.GetHashAndReset()));
}

// ---- the taxi network taxi guidance would build ---------------------------------------------

static bool SameTaxiNetworks(string a, string b, List<string> ids, string sim, bool compareIls)
{
    bool same = true;
    var pa = new LittleNavMapProvider(a, sim);
    var pb = new LittleNavMapProvider(b, sim);
    foreach (var ident in ids)
    {
        string sa = Describe(pa, ident, compareIls), sb = Describe(pb, ident, compareIls);
        Console.WriteLine($"         {ident}: {sb}");
        if (sa != sb) { same = false; Console.WriteLine($"         {ident} before: {sa}"); }
    }
    return same;

    static string Describe(LittleNavMapProvider p, string ident, bool withIls)
    {
        var runways = p.GetRunways(ident);
        var paths = p.GetTaxiPaths(ident);
        var parking = p.GetParkingSpots(ident);
        var starts = p.GetRunwayStarts(ident);
        var g = TaxiGraph.Build(paths, parking, starts, runways);
        var ils = runways.Select(r => p.GetILSForRunway(ident, r.RunwayID)?.Frequency.ToString() ?? "-");
        return $"{runways.Count} runways, {paths.Count} taxi paths, {parking.Count} parking, {starts.Count} starts, " +
               $"graph {g.Nodes.Count} nodes / {g.GetNamedEdges().Count()} named edges" + (withIls ? $", ILS {string.Join(" ", ils)}" : "");
    }
}

// ---- helpers --------------------------------------------------------------------------------

static SqliteConnection Open(string path, bool write)
{
    var c = new SqliteConnection($"Data Source={path};Mode={(write ? "ReadWriteCreate" : "ReadOnly")};Pooling=false;");
    c.Open();
    return c;
}

static void Exec(SqliteConnection c, string sql, params (string, object)[] args)
{
    using var cmd = c.CreateCommand();
    cmd.CommandText = sql;
    foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v);
    cmd.ExecuteNonQuery();
}

static long Long(SqliteConnection c, string sql, params (string, object)[] args)
{
    using var cmd = c.CreateCommand();
    cmd.CommandText = sql;
    foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v);
    return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L);
}

static List<string> Strings(SqliteConnection c, string sql)
{
    using var cmd = c.CreateCommand();
    cmd.CommandText = sql;
    var list = new List<string>();
    using var r = cmd.ExecuteReader();
    while (r.Read()) list.Add(r.IsDBNull(0) ? "" : Convert.ToString(r.GetValue(0)) ?? "");
    return list;
}

static List<string> Columns(SqliteConnection c, string table)
{
    using var cmd = c.CreateCommand();
    cmd.CommandText = $"PRAGMA table_info(\"{table}\")";
    var list = new List<string>();
    using var r = cmd.ExecuteReader();
    while (r.Read()) list.Add(r.GetString(1));
    return list;
}
