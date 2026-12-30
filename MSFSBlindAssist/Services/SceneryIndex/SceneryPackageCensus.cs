using System.Diagnostics;
using System.Text.Json;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation.Surroundings;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Services.SceneryIndex;

/// <summary>
/// Which installed add-on package models this airport — in <c>Community</c> or, on MSFS 2024,
/// <c>Community2024</c> — found from where each package's objects stand: an MSFS 2024 navdata build
/// records no package paths, so <see cref="SceneryPackageLocator"/> has nothing there. Header-only: per BGL the section table and placement subsections (40 packages,
/// 2,443 BGLs, 21 MB measured), plus each package's layout.json content list.
/// <para>Cached per package on layout.json's stamp, as a placement COUNT per 0.005° cell (a few
/// hundred cells against tens of thousands of placements). A cell partly overlapping the box counts
/// whole; against the exact point test on 13 airports that changed no verdict.</para>
/// <para>Call off the UI thread; one lock for the whole census.</para>
/// </summary>
public sealed class SceneryPackageCensus
{
    /// <summary>Below this is a livery's hangar, a city pack's edge, or one static aircraft.</summary>
    public const int MinPlacementsInBox = 20, MaxPackages = 3;

    /// <summary>Box margin: smaller than the indexer's, because this only identifies the package.</summary>
    public const double BoxMarginMetres = 300.0, CellDegrees = 0.005;

    // Bump when a document means something different from an older build's. 2: schema-1 rows could
    // hold a short count scanned mid-install and frozen under the final layout.json stamp. 3: PR #404's
    // (a world-wide pack's row holds no cells). 4: rows also say which files hold an airport record.
    internal const int CurrentSchemaVersion = 4;
    private const string CacheFileName = "census.json";

    private readonly string _cacheDir;
    private readonly object _lock = new();
    private CacheFile? _cache;

    /// <summary>Each package's manifest verdict, memoised on its layout.json stamp. Under <c>_lock</c>.</summary>
    private readonly Dictionary<string, (SceneryPackageDisk.LayoutStamp Stamp, bool Scenery)> _sceneryVerdicts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The immediate children of an add-on folder: a package is a top-level folder.
    /// <c>IgnoreInaccessible</c> is OFF on purpose: the listing is not recursive, so it only decides
    /// what an add-on folder that refuses to be LISTED does, and ON it reads as an empty folder with
    /// no exception, so <see cref="ScenerylikePackages"/> never learns the answer is short.</summary>
    private static readonly EnumerationOptions PackageFolders = new()
    {
        RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0,
    };

    private sealed class CacheFile
    {
        public int SchemaVersion { get; set; }
        /// <summary>No initializer: a missing key reads as null and is rebuilt, not as "Community is empty".</summary>
        public List<PackageCells>? Packages { get; set; }
    }

    private sealed class PackageCells
    {
        public string Path { get; set; } = "";
        public long LayoutLength { get; set; }
        public long LayoutTicks { get; set; }
        /// <summary>[latCell, lonCell, count] per occupied cell. Empty is a real answer; missing is not.</summary>
        public List<int[]>? Cells { get; set; }
        /// <summary>Each airport record in the package. Empty is a real answer; missing is not.</summary>
        public List<AirportFile>? Airports { get; set; }
    }

    /// <summary>One airport record: the file it is in (package-relative, '/'), and its reference point.</summary>
    private sealed class AirportFile
    {
        public string File { get; set; } = "";
        public double Lat { get; set; }
        public double Lon { get; set; }
    }

    public SceneryPackageCensus(string cacheDir) { _cacheDir = cacheDir; }

    /// <summary>
    /// The packages whose objects stand on <paramref name="box"/>'s airport, most first, at most
    /// <see cref="MaxPackages"/>; empty below <see cref="MinPlacementsInBox"/> or with no Community folder.
    /// </summary>
    public IReadOnlyList<string> Locate(string communityDir, AirportFacilities box) => Locate(new[] { communityDir }, box, out _);

    /// <summary>As above over one folder, with the short-scan flag.</summary>
    public IReadOnlyList<string> Locate(string communityDir, AirportFacilities box, out bool incomplete)
        => Locate(new[] { communityDir }, box, out incomplete);

    /// <summary>
    /// As above over EVERY add-on folder the simulator loads — <c>Community</c> and, on MSFS 2024,
    /// <c>Community2024</c> (<see cref="Database.MsfsPackagesLocator.TryGetCommunityPaths"/>) — scored
    /// together, so the cap and the ordering are over all of them at once. <paramref name="incomplete"/>
    /// is whether any scan came back short: a short scan is not cached, but the catalog built on it
    /// is, so the caller ORs this into the build's degraded bit.
    /// </summary>
    public IReadOnlyList<string> Locate(IReadOnlyList<string> communityDirs, AirportFacilities box, out bool incomplete)
        => Score(Packages(communityDirs, out incomplete), box.Grown(BoxMarginMetres));

    /// <summary>
    /// Every installed file holding an airport record whose reference point lies within
    /// <paramref name="withinMetres"/> of this one, as full paths in a fixed order: the files whose painted
    /// lines <see cref="BglAirportPaintReader"/> can read. One airport can have several (a base package and
    /// a layer over it), one package several airports. <paramref name="incomplete"/> as for
    /// <see cref="Locate(IReadOnlyList{string}, AirportFacilities, out bool)"/>.
    /// </summary>
    public IReadOnlyList<string> AirportFiles(IReadOnlyList<string> communityDirs, double lat, double lon, double withinMetres, out bool incomplete)
        => Packages(communityDirs, out incomplete)
            .SelectMany(p => p.Airports!
                .Where(a => a is { File.Length: > 0 } && TaxiAugment.TaxiGeo.HaversineMeters(lat, lon, a.Lat, a.Lon) <= withinMetres)
                .Select(a => Path.Combine(p.Path, a.File.Replace('/', Path.DirectorySeparatorChar))))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Every scenery package in the folders, scanned or from the cache.</summary>
    private List<PackageCells> Packages(IReadOnlyList<string> communityDirs, out bool incomplete)
    {
        incomplete = false;
        var seen = new List<PackageCells>();
        lock (_lock)
        {
            var dirs = communityDirs.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)).ToList();
            if (dirs.Count == 0) return seen;

            var cache = _cache ??= Load();
            var known = new Dictionary<string, PackageCells>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in cache.Packages!) known[p.Path] = p;

            int rescanned = 0;
            bool changed = false;
            var clock = Stopwatch.StartNew();

            var packages = new List<(string Dir, SceneryPackageDisk.LayoutStamp Stamp)>();
            foreach (string communityDir in dirs)
            {
                packages.AddRange(ScenerylikePackages(communityDir, out bool unlisted));
                // A folder that is there but could not be LISTED (an installer holding it, an access
                // error) is a short answer, not an empty one: with two folders it would otherwise cache
                // the airport with one whole folder's packages missing for the catalog's lifetime.
                incomplete |= unlisted;
            }

            foreach (var (dir, stamp) in packages)
            {
                long len = stamp.Length, ticks = stamp.Ticks;
                if (known.TryGetValue(dir, out var hit) && hit.Cells != null && hit.Airports != null && hit.LayoutLength == len && hit.LayoutTicks == ticks)
                {
                    seen.Add(hit);
                    continue;
                }
                var (cells, airports, complete) = Scan(dir);
                incomplete |= !complete;
                var fresh = new PackageCells { Path = dir, LayoutLength = len, LayoutTicks = ticks, Cells = cells, Airports = airports };
                seen.Add(fresh);                                // what WAS read still counts for this call
                rescanned++;
                // Keep only a complete scan (a lock is a moment, not a property of the package), and
                // never let an out-of-date row survive the attempt.
                if (complete) { known[dir] = fresh; changed = true; }
                else if (known.Remove(dir)) changed = true;
            }

            // Drop uninstalled packages — judged on their own layout.json, not "seen this pass", so
            // the other simulator's Community entries survive.
            foreach (string path in known.Keys.ToList())
            {
                if (File.Exists(Path.Combine(path, "layout.json"))) continue;
                known.Remove(path);
                changed = true;
            }

            if (changed)
            {
                cache.Packages = known.Values.ToList();
                Persist(cache);
            }
            if (rescanned > 0)
                Log.Info("SceneryIndex", $"census: {seen.Count} packages, {rescanned} rescanned, {clock.ElapsedMilliseconds} ms");
        }
        return seen;
    }

    /// <summary>
    /// Every package in one add-on folder that could be scenery, with its layout.json stamp. A manifest
    /// naming another content_type is taken at its word; a missing or unreadable one is not a reason to
    /// skip (skipping the airport's own package costs the whole feature). Memoised on the stamp.
    /// <paramref name="unlisted"/> is true when the folder itself could not be enumerated.
    /// </summary>
    private List<(string Dir, SceneryPackageDisk.LayoutStamp Stamp)> ScenerylikePackages(string communityDir, out bool unlisted)
    {
        unlisted = false;
        var result = new List<(string Dir, SceneryPackageDisk.LayoutStamp Stamp)>();
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(communityDir, "*", PackageFolders))
            {
                if (!SceneryPackageDisk.LayoutStamp.TryOf(dir, out var stamp)) continue;
                if (!_sceneryVerdicts.TryGetValue(dir, out var verdict) || verdict.Stamp != stamp)
                    _sceneryVerdicts[dir] = verdict = (stamp, CouldBeScenery(Path.Combine(dir, "manifest.json")));
                if (verdict.Scenery) result.Add((dir, stamp));
            }
        }
        catch (Exception ex)
        {
            unlisted = true;
            Log.Warn("SceneryIndex", $"census: {communityDir}: {ex.Message}");
        }
        return result;
    }

    private static bool CouldBeScenery(string manifestPath)
    {
        try
        {
            if (!File.Exists(manifestPath)) return true;
            // ReadAllText strips a UTF-8 BOM, which JsonDocument rejects as bytes.
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return true;
            if (!doc.RootElement.TryGetProperty("content_type", out var type) || type.ValueKind != JsonValueKind.String) return true;
            return string.Equals(type.GetString(), "SCENERY", StringComparison.OrdinalIgnoreCase);
        }
        catch { return true; }
    }

    /// <summary>
    /// Placements per 0.005° cell and the airport records, and whether the scan saw the package whole:
    /// every file read to the end (a lock or an I/O error cut short counts; a malformed file does not) and
    /// nothing layout.json lists missing. Only a complete scan is cached.
    /// </summary>
    private static (List<int[]> Cells, List<AirportFile> Airports, bool Complete) Scan(string dir)
    {
        var cells = new Dictionary<(int Lat, int Lon), int>();
        var airports = new List<AirportFile>();
        string leaf = Path.GetFileName(dir.TrimEnd('\\', '/'));
        bool complete;
        try
        {
            var walk = SceneryPackageDisk.WalkBgls(dir, $"census: {leaf}", stream =>
            {
                var placements = BglPlacementReader.Read(stream, out bool readToTheEnd);
                foreach (var p in placements)
                {
                    var key = ((int)Math.Floor(p.Lat / CellDegrees), (int)Math.Floor(p.Lon / CellDegrees));
                    cells[key] = cells.GetValueOrDefault(key) + 1;
                }
                var records = BglAirportPaintReader.ReadPositions(stream, out bool airportsRead);
                foreach (var (lat, lon) in records)
                    airports.Add(new AirportFile { File = SceneryPackageDisk.RelativeKey(dir, ((FileStream)stream).Name), Lat = lat, Lon = lon });
                return readToTheEnd && airportsRead;
            });
            // Every file found is not every file the package has.
            int unfinished = SceneryPackageDisk.UnfinishedLayoutFiles(dir, walk);
            if (unfinished > 0)
                Log.Warn("SceneryIndex", $"census: {leaf}: {unfinished} listed BGL file{(unfinished == 1 ? "" : "s")} missing or incomplete");
            complete = walk.Unreadable == 0 && unfinished == 0;
        }
        catch (Exception ex)
        {
            // The enumerator gave up: whole files were never looked at.
            complete = false;
            Log.Warn("SceneryIndex", $"census: {leaf}: {ex.Message}");
        }

        var result = new List<int[]>(cells.Count);
        foreach (var ((lat, lon), count) in cells) result.Add(new[] { lat, lon, count });
        return (result, airports, complete);
    }

    /// <summary>Packages with at least <see cref="MinPlacementsInBox"/> placements reaching the box,
    /// most first; ties break on the path so the answer never depends on enumeration order.</summary>
    private static List<string> Score(List<PackageCells> packages, GrownBox grown)
    {
        var scored = new List<(int Score, string Path)>();
        foreach (var p in packages)
        {
            int score = 0;
            foreach (var cell in p.Cells!)
            {
                if (cell is not { Length: >= 3 }) continue;      // only a hand-edited cache can be short: skip the cell, not the package
                if (CellReaches(cell, grown)) score += cell[2];
            }
            if (score >= MinPlacementsInBox) scored.Add((score, p.Path));
        }
        return scored.OrderByDescending(s => s.Score).ThenBy(s => s.Path, StringComparer.Ordinal)
                     .Take(MaxPackages).Select(s => s.Path).ToList();
    }

    /// <summary>Whether a cell's rectangle reaches the grown box on both axes.</summary>
    private static bool CellReaches(int[] cell, GrownBox grown)
    {
        double bottom = cell[0] * CellDegrees, left = cell[1] * CellDegrees;
        return grown.Reaches(bottom, bottom + CellDegrees, left, left + CellDegrees);
    }

    private CacheFile Load()
    {
        string path = Path.Combine(_cacheDir, CacheFileName);
        try
        {
            if (File.Exists(path))
            {
                var cached = JsonSerializer.Deserialize<CacheFile>(File.ReadAllText(path));
                // Another schema is rebuilt, never partly believed.
                if (cached is { Packages: not null } && cached.SchemaVersion == CurrentSchemaVersion)
                {
                    // Drop a row that names nothing here, at the trust boundary: one once threw out
                    // of Locate and cost the whole catalog.
                    cached.Packages.RemoveAll(p => p is null || string.IsNullOrEmpty(p.Path));
                    return cached;
                }
            }
        }
        catch (Exception ex) { Log.Warn("SceneryIndex", $"rebuilding {CacheFileName}: {ex.Message}"); }
        return new CacheFile { SchemaVersion = CurrentSchemaVersion, Packages = new List<PackageCells>() };
    }

    /// <summary>Whole file or nothing (<see cref="SceneryPackageDisk.PersistJson"/>).</summary>
    private void Persist(CacheFile cache)
        => SceneryPackageDisk.PersistJson(_cacheDir, Path.Combine(_cacheDir, CacheFileName), JsonSerializer.Serialize(cache));
}
