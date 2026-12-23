using Microsoft.Data.Sqlite;
using MSFSBlindAssist.Database;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Characterises <see cref="AirportDatabaseMerger"/> — the "Update these airports" merge — on small
/// databases built from navdatareader's real schema (Fixtures/NavdataSchema/schema.sql). The same
/// merge is run against full real databases by tools/AirportUpdateProbe.
/// </summary>
public sealed class AirportDatabaseMergerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ba-merge-tests-" + Guid.NewGuid().ToString("N"));

    public AirportDatabaseMergerTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch { /* temp folder */ }
    }

    // ---- the merge ---------------------------------------------------------------------------

    [Fact]
    public void A_replaced_airport_keeps_its_id_and_takes_the_new_rows()
    {
        using var target = NavDb.Create(_dir, "target");
        long egllOld = target.SeedAirport("EGLL", parking: 2, taxiPaths: 3);
        long lmml = target.SeedAirport("LMML", parking: 4, taxiPaths: 5);
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("EGLL", parking: 7, taxiPaths: 9, lonx: 1.5);

        var result = Merge(target, source, "EGLL");

        Assert.Equal(new[] { "EGLL" }, result.Replaced);
        Assert.Empty(result.Added);
        Assert.Equal(egllOld, target.Long("SELECT airport_id FROM airport WHERE ident = 'EGLL'"));
        Assert.Equal(7, target.Long($"SELECT count(*) FROM parking WHERE airport_id = {egllOld}"));
        Assert.Equal(9, target.Long($"SELECT count(*) FROM taxi_path WHERE airport_id = {egllOld}"));
        Assert.Equal(1.5, target.Double($"SELECT min(lonx) FROM parking WHERE airport_id = {egllOld}"));
        // The other airport is untouched.
        Assert.Equal(4, target.Long($"SELECT count(*) FROM parking WHERE airport_id = {lmml}"));
        Assert.Equal(5, target.Long($"SELECT count(*) FROM taxi_path WHERE airport_id = {lmml}"));
        Assert.Empty(Verify(target, source, result));
    }

    [Fact]
    public void Every_link_between_copied_rows_is_renumbered_to_the_copied_row()
    {
        // Same ids on both sides, so a link copied without renumbering would point at LMML's rows.
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("LMML");
        target.SeedAirport("EGLL");
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("EGLL", runwayNames: ("09L", "27R"));

        var result = Merge(target, source, "EGLL");
        long ap = target.Long("SELECT airport_id FROM airport WHERE ident = 'EGLL'");

        Assert.Equal("09L,27R", target.Text($@"SELECT group_concat(name) FROM (SELECT e.name FROM runway r
            JOIN runway_end e ON e.runway_end_id IN (r.primary_end_id, r.secondary_end_id) WHERE r.airport_id = {ap} ORDER BY e.name)"));
        Assert.Equal("09L", target.Text($@"SELECT e.name FROM approach p JOIN runway_end e ON e.runway_end_id = p.runway_end_id
            WHERE p.airport_id = {ap}"));
        Assert.Equal("09L", target.Text($@"SELECT e.name FROM start s JOIN runway_end e ON e.runway_end_id = s.runway_end_id
            WHERE s.airport_id = {ap} AND s.type = 'R'"));
        Assert.Equal(1, target.Long($@"SELECT count(*) FROM helipad h JOIN start s ON s.start_id = h.start_id
            WHERE h.airport_id = {ap} AND s.airport_id = {ap}"));
        Assert.Equal(2, target.Long($@"SELECT count(*) FROM approach_leg l JOIN approach p ON p.approach_id = l.approach_id
            WHERE p.airport_id = {ap}"));
        Assert.Equal(1, target.Long($@"SELECT count(*) FROM transition_leg l JOIN transition t ON t.transition_id = l.transition_id
            JOIN approach p ON p.approach_id = t.approach_id WHERE p.airport_id = {ap}"));
        Assert.Equal("27R", target.Text($@"SELECT e.name FROM ils i JOIN runway_end e ON e.runway_end_id = i.loc_runway_end_id
            WHERE i.loc_airport_ident = 'EGLL'"));
        Assert.Empty(Verify(target, source, result));
    }

    [Fact]
    public void A_new_airport_is_added_and_its_terminal_waypoints_are_linked_by_ident()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("LMML");
        target.Insert("waypoint", new() { ["ident"] = "JAC01", ["airport_ident"] = "KJAC", ["airport_id"] = null });
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("KJAC");

        var result = Merge(target, source, "KJAC");

        Assert.Equal(new[] { "KJAC" }, result.Added);
        long ap = target.Long("SELECT airport_id FROM airport WHERE ident = 'KJAC'");
        Assert.True(ap > target.Long("SELECT airport_id FROM airport WHERE ident = 'LMML'"));
        Assert.Equal(ap, target.Long("SELECT airport_id FROM waypoint WHERE ident = 'JAC01'"));
        Assert.Empty(Verify(target, source, result));
    }

    [Fact]
    public void An_airport_missing_from_the_new_data_is_reported_and_left_alone()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL", parking: 3);
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("LMML");

        var result = Merge(target, source, "EGLL", "ZZZZ");

        Assert.False(result.ChangedAnything);
        Assert.Equal(new[] { "EGLL", "ZZZZ" }, result.NotInNewData);
        Assert.Equal(3, target.Long("SELECT count(*) FROM parking"));
        Assert.Equal(0, target.Long("SELECT count(*) FROM airport WHERE ident = 'LMML'"));
    }

    [Fact]
    public void Old_ILS_are_kept_and_relinked_by_runway_name_when_the_new_data_has_none()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL", runwayNames: ("09L", "27R"));
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("EGLL", runwayNames: ("09L", "27R"), withIls: false);

        var result = Merge(target, source, "EGLL");

        Assert.Equal(new[] { "EGLL" }, result.KeptOldIls);
        long ap = target.Long("SELECT airport_id FROM airport WHERE ident = 'EGLL'");
        Assert.Equal("27R", target.Text($@"SELECT e.name FROM ils i JOIN runway_end e ON e.runway_end_id = i.loc_runway_end_id
            JOIN runway r ON r.secondary_end_id = e.runway_end_id WHERE i.loc_airport_ident = 'EGLL' AND r.airport_id = {ap}"));
        Assert.Equal(1, target.Long($"SELECT num_runway_end_ils FROM airport WHERE airport_id = {ap}"));
        Assert.Empty(Verify(target, source, result));
    }

    [Fact]
    public void New_ILS_replace_the_old_ones()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL", ilsFrequency: 110300);
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("EGLL", ilsFrequency: 109500);

        var result = Merge(target, source, "EGLL");

        Assert.Empty(result.KeptOldIls);
        Assert.Equal("109500", target.Text("SELECT group_concat(frequency) FROM ils WHERE loc_airport_ident = 'EGLL'"));
    }

    [Fact]
    public void Airport_less_ILS_are_never_touched()
    {
        // FS2024 navdatareader leaves some ILS with no airport (BA finds them by position).
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("KJAC");
        target.Insert("ils", new() { ["ident"] = "IJAC", ["frequency"] = 109100, ["loc_airport_ident"] = null });
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("KJAC");

        Merge(target, source, "KJAC");

        Assert.Equal(1, target.Long("SELECT count(*) FROM ils WHERE ident = 'IJAC' AND loc_airport_ident IS NULL"));
    }

    [Fact]
    public void A_read_that_came_back_empty_is_refused_and_nothing_changes()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL", taxiPaths: 6);
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("EGLL", taxiPaths: 0);

        var ex = Assert.Throws<AirportUpdateException>(() => Merge(target, source, "EGLL"));

        Assert.Contains("EGLL has no taxiways in the new data", ex.Message);
        Assert.Equal(6, target.Long("SELECT count(*) FROM taxi_path"));
        Assert.Equal(1, target.Long("SELECT count(*) FROM airport WHERE ident = 'EGLL'"));
    }

    [Fact]
    public void A_link_to_another_airports_row_is_cleared_not_copied()
    {
        // navdatareader writes FS2024 helipad start positions with a runway_end_id belonging to
        // some other airport. Copied as a number it would point at a random runway in the target.
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL");
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("LMML");
        long egll = source.SeedAirport("EGLL");
        long lmmlEnd = source.Long("SELECT primary_end_id FROM runway WHERE airport_id = (SELECT airport_id FROM airport WHERE ident = 'LMML')");
        source.Insert("start", new() { ["airport_id"] = egll, ["type"] = "H", ["runway_end_id"] = lmmlEnd });

        var result = Merge(target, source, "EGLL");

        // Both helipad starts arrived (the seeded one and this one), neither pointing anywhere.
        Assert.Equal(2, target.Long("SELECT count(*) FROM start WHERE type = 'H'"));
        Assert.Equal(0, target.Long("SELECT count(*) FROM start WHERE type = 'H' AND runway_end_id IS NOT NULL"));
        Assert.Empty(Verify(target, source, result));
    }

    [Fact]
    public void A_scenery_file_the_database_has_never_seen_is_added()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL");
        using var source = NavDb.Create(_dir, "source");
        long area = source.Insert("scenery_area", new() { ["title"] = "Add-on EGLL", ["local_path"] = @"Community\egll" });
        long file = source.Insert("bgl_file", new() { ["scenery_area_id"] = area, ["filepath"] = @"C:\Community\egll\egll.bgl" });
        source.SeedAirport("EGLL", fileId: file);

        var result = Merge(target, source, "EGLL");

        Assert.Equal(@"C:\Community\egll\egll.bgl", target.Text(@"SELECT b.filepath FROM airport a
            JOIN bgl_file b ON b.bgl_file_id = a.file_id WHERE a.ident = 'EGLL'"));
        Assert.Equal("Add-on EGLL", target.Text(@"SELECT s.title FROM airport a JOIN bgl_file b ON b.bgl_file_id = a.file_id
            JOIN scenery_area s ON s.scenery_area_id = b.scenery_area_id WHERE a.ident = 'EGLL'"));
        Assert.Empty(Verify(target, source, result));
    }

    [Fact]
    public void The_region_is_kept_when_the_new_data_has_none()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL", region: "EG");
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("EGLL", region: null);

        Merge(target, source, "EGLL");

        Assert.Equal("EG", target.Text("SELECT region FROM airport WHERE ident = 'EGLL'"));
    }

    [Fact]
    public void Data_from_another_schema_version_is_refused()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL");
        using var source = NavDb.Create(_dir, "source", schemaMinor: 30);
        source.SeedAirport("EGLL");

        var ex = Assert.Throws<AirportUpdateException>(() => Merge(target, source, "EGLL"));
        Assert.Contains("different navdatareader version", ex.Message);
    }

    [Fact]
    public void Data_from_the_other_simulator_is_refused()
    {
        using var target = NavDb.Create(_dir, "target", dataSource: "MSFS24");
        target.SeedAirport("EGLL");
        using var source = NavDb.Create(_dir, "source", dataSource: "MSFS");
        source.SeedAirport("EGLL");

        var ex = Assert.Throws<AirportUpdateException>(() => Merge(target, source, "EGLL"));
        Assert.Contains("different simulator", ex.Message);
    }

    [Fact]
    public void Verify_catches_a_row_the_merge_did_not_account_for()
    {
        using var target = NavDb.Create(_dir, "target");
        target.SeedAirport("EGLL");
        target.SeedAirport("LMML");
        using var source = NavDb.Create(_dir, "source");
        source.SeedAirport("EGLL");
        var result = Merge(target, source, "EGLL");

        // Something else touching another airport between merge and check.
        target.Exec("DELETE FROM parking WHERE airport_id = (SELECT airport_id FROM airport WHERE ident = 'LMML')");

        Assert.Contains(Verify(target, source, result), p => p.StartsWith("parking has"));
    }

    // ---- helpers -----------------------------------------------------------------------------

    private static AirportMergeResult Merge(NavDb target, NavDb source, params string[] idents)
    {
        return AirportDatabaseMerger.Merge(target.Connection, source.Path, idents);
    }

    private static List<string> Verify(NavDb target, NavDb source, AirportMergeResult result) =>
        AirportDatabaseMerger.Verify(target.Connection, source.Path, result);

    /// <summary>A navdatareader-schema database with helpers to seed airports.</summary>
    private sealed class NavDb : IDisposable
    {
        public string Path { get; }
        public SqliteConnection Connection { get; }

        private NavDb(string path)
        {
            Path = path;
            Connection = new SqliteConnection($"Data Source={path};Mode=ReadWriteCreate;Pooling=false;Foreign Keys=False;");
            Connection.Open();
        }

        public static NavDb Create(string dir, string name, string dataSource = "MSFS24", int schemaMinor = 29)
        {
            var db = new NavDb(System.IO.Path.Combine(dir, name + ".sqlite"));
            string schema = File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "NavdataSchema", "schema.sql"));
            db.Exec(schema);
            db.Insert("metadata", new()
            {
                ["db_version_major"] = 14, ["db_version_minor"] = schemaMinor, ["data_source"] = dataSource,
            });
            long area = db.Insert("scenery_area", new() { ["title"] = "SimConnect", ["local_path"] = null });
            db.Insert("bgl_file", new() { ["scenery_area_id"] = area, ["filepath"] = "", ["filename"] = "" });
            return db;
        }

        /// <summary>
        /// One airport with two runway ends, a runway start, a helipad on its own start, an approach
        /// with two legs and a transition with one leg, an ILS on the second runway end, and the
        /// given numbers of parking spots and taxi paths.
        /// </summary>
        public long SeedAirport(string ident, int parking = 2, int taxiPaths = 2, double lonx = 0.5,
            (string, string)? runwayNames = null, bool withIls = true, int ilsFrequency = 110300,
            long fileId = 1, string? region = "XX")
        {
            var (n1, n2) = runwayNames ?? ("09", "27");
            long ap = Insert("airport", new()
            {
                ["file_id"] = fileId, ["ident"] = ident, ["icao"] = ident, ["region"] = region, ["lonx"] = lonx,
            });
            Insert("airport_file", new() { ["file_id"] = fileId, ["ident"] = ident });
            long e1 = Insert("runway_end", new() { ["name"] = n1, ["end_type"] = "P" });
            long e2 = Insert("runway_end", new() { ["name"] = n2, ["end_type"] = "S" });
            Insert("runway", new() { ["airport_id"] = ap, ["primary_end_id"] = e1, ["secondary_end_id"] = e2 });
            Insert("start", new() { ["airport_id"] = ap, ["runway_end_id"] = e1, ["runway_name"] = n1, ["type"] = "R" });
            long heliStart = Insert("start", new() { ["airport_id"] = ap, ["type"] = "H" });
            Insert("helipad", new() { ["airport_id"] = ap, ["start_id"] = heliStart });
            for (int i = 0; i < parking; i++)
                Insert("parking", new() { ["airport_id"] = ap, ["name"] = "GATE", ["number"] = i + 1, ["lonx"] = lonx + i });
            for (int i = 0; i < taxiPaths; i++)
                Insert("taxi_path", new() { ["airport_id"] = ap, ["name"] = "A", ["start_lonx"] = lonx + i });
            Insert("com", new() { ["airport_id"] = ap, ["type"] = "T", ["frequency"] = 118000 });
            long app = Insert("approach", new()
            {
                ["airport_id"] = ap, ["runway_end_id"] = e1, ["airport_ident"] = ident, ["runway_name"] = n1, ["type"] = "ILS",
            });
            Insert("approach_leg", new() { ["approach_id"] = app, ["is_missed"] = 0 });
            Insert("approach_leg", new() { ["approach_id"] = app, ["is_missed"] = 1 });
            long tr = Insert("transition", new() { ["approach_id"] = app, ["type"] = "F" });
            Insert("transition_leg", new() { ["transition_id"] = tr, ["type"] = "IF" });
            if (withIls)
            {
                Insert("ils", new()
                {
                    ["ident"] = "I" + ident[..3], ["frequency"] = ilsFrequency, ["gs_range"] = 10, ["type"] = "C",
                    ["loc_runway_end_id"] = e2, ["loc_airport_ident"] = ident, ["loc_runway_name"] = n2,
                });
            }
            Exec($@"UPDATE airport SET num_runway_end_ils = {(withIls ? 1 : 0)} WHERE airport_id = {ap}");
            return ap;
        }

        /// <summary>Inserts a row, filling every NOT NULL column not given with 0 or ''.</summary>
        public long Insert(string table, Dictionary<string, object?> values)
        {
            var columns = new List<string>();
            var cmd = Connection.CreateCommand();
            using (var info = Connection.CreateCommand())
            {
                info.CommandText = $"PRAGMA table_info({table})";
                using var r = info.ExecuteReader();
                while (r.Read())
                {
                    string name = r.GetString(1);
                    string type = r.GetString(2).ToLowerInvariant();
                    bool notNull = r.GetInt64(3) != 0;
                    bool pk = r.GetInt64(5) != 0;
                    if (values.TryGetValue(name, out var v))
                    {
                        columns.Add(name);
                        cmd.Parameters.AddWithValue("$" + name, v ?? DBNull.Value);
                    }
                    else if (notNull && !pk)
                    {
                        columns.Add(name);
                        cmd.Parameters.AddWithValue("$" + name, type.StartsWith("varchar") || type.StartsWith("text") ? "" : 0);
                    }
                }
            }
            cmd.CommandText = $"INSERT INTO {table} ({string.Join(",", columns.Select(c => "\"" + c + "\""))}) " +
                              $"VALUES ({string.Join(",", columns.Select(c => "$" + c))}); SELECT last_insert_rowid();";
            using (cmd) return Convert.ToInt64(cmd.ExecuteScalar());
        }

        public void Exec(string sql)
        {
            using var cmd = Connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        public long Long(string sql)
        {
            using var cmd = Connection.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L);
        }

        public double Double(string sql)
        {
            using var cmd = Connection.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToDouble(cmd.ExecuteScalar());
        }

        public string Text(string sql)
        {
            using var cmd = Connection.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToString(cmd.ExecuteScalar()) ?? "";
        }

        public void Dispose() => Connection.Dispose();
    }
}
