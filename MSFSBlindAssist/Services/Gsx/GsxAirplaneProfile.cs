using System.Linq;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// Reads GSX per-aircraft gsx.cfg files (package folders + %APPDATA%\Virtuali\Airplanes)
/// and exposes the passenger doors' geometry (lateral side + longitudinal position) and
/// wingspan, keyed by ICAO type — nothing hardcoded. Docking consumes the door SIDE (the
/// spoken "jetway on your left/right" cue) and the nosewheel distance
/// (<see cref="GetNosewheel"/>), which places the aircraft datum short of GSX's stop
/// position ([DCK-16]); at a stand without a stop function the door does that
/// (<see cref="GetDoors"/>, [DCK-50]).
/// </summary>

public enum DoorSide { Unknown, Left, Right }

/// <summary>
/// Per-aircraft geometry derived from a GSX gsx.cfg profile.
/// DoorLongitudinalMetres: preferred exit's longitudinal (2nd) column value, forward-positive.
/// DoorLateralMetres: preferred exit's lateral (1st) column value, negative = left.
/// WingspanMetres: abs(wingtippos 1st column) * 2, or null when not present.
/// </summary>
public readonly record struct GsxAircraftGeometry(double DoorLongitudinalMetres, double DoorLateralMetres, double? WingspanMetres)
{
    public DoorSide Side => DoorLateralMetres < 0 ? DoorSide.Left : (DoorLateralMetres > 0 ? DoorSide.Right : DoorSide.Unknown);

    /// <summary>The longitudinal value of the passenger door furthest ahead, whichever one is preferred.</summary>
    public double ForemostDoorMetres { get; init; } = DoorLongitudinalMetres;
}

/// <summary>The doors GSX itself holds for the aircraft it has loaded, of type <paramref name="Icao"/> ([DCK-50]).</summary>
public readonly record struct GsxLiveDoors(string Icao, GsxAircraftGeometry Doors);

public sealed class GsxAirplaneProfile
{
    // Bound the recursive gsx.cfg search below each package's SimObjects tree so a deep
    // texture/sound tree can never stall the scan. Real gsx.cfg files live a few levels down;
    // 6 is comfortable headroom (mirrors AircraftCfgCatalog.MaxScanDepth).
    private const int MaxScanDepth = 6;

    private readonly object _lock = new();

    // SINGLE-FLIGHT build: the map lives behind a Lazy with ExecutionAndPublication, so the
    // multi-second gsx.cfg scan runs EXACTLY ONCE even when two callers race (e.g. MainForm's
    // startup warm task and the first AircraftIcaoTypeDetected handler) — the loser BLOCKS on
    // and reuses the winner's result rather than launching a second concurrent scan. Refresh()
    // swaps in a fresh Lazy under the lock so a later rescan picks up new profiles, and Current one for
    // the other simulator's packages once that is the one that runs.
    private Lazy<ScanResult>? _lazyMap;
    private string? _scannedRoot;

    private readonly string? _gsxAirplanes;
    private readonly Func<string?> _packages;

    /// <param name="packages">The packages root of the simulator that runs, asked for on every use: with both
    /// simulators installed it is known only once one is connected.</param>
    public GsxAirplaneProfile(string? gsxAirplanes = null, Func<string?>? packages = null)
    {
        _gsxAirplanes = gsxAirplanes;
        _packages = packages ?? AircraftCfgCatalog.FindInstalledPackagesPath;
    }

    /// <summary>What one scan of the gsx.cfg files found, by ICAO type.</summary>
    private sealed record ScanResult(
        Dictionary<string, GsxAircraftGeometry> Geometry, Dictionary<string, double> Nosewheel);

    private Lazy<ScanResult> NewLazyMap()
        => new Lazy<ScanResult>(
            Scan, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);

    private ScanResult Current
    {
        get
        {
            string? root = _packages();
            Lazy<ScanResult> lazy;
            lock (_lock)
            {
                if (_lazyMap == null || root != _scannedRoot) (_lazyMap, _scannedRoot) = (NewLazyMap(), root);
                lazy = _lazyMap;
            }
            return lazy.Value;
        }
    }

    private Dictionary<string, GsxAircraftGeometry> Map => Current.Geometry;

    /// <summary>
    /// How far the nosewheel stands ahead of the datum, with the source it came from for the log. The loaded
    /// aircraft's own files go first (<paramref name="loadedAircraftFile"/>, the aircraft.cfg the simulator
    /// names): its gsx.cfg, GSX's copy for the pilot before the package's, since GSX itself uses that, then the
    /// nosewheel contact point of its flight_model.cfg. Another aircraft of the same type answers only after
    /// them: its gsx.cfg, then the type table. The type is the one the aircraft's files name, else
    /// <paramref name="icaoType"/>: PMDG's 737-700 reports B738. Null when none knows it. Reads the disk, and
    /// with <paramref name="scan"/> may wait for the scan of every package: call it off the UI thread.
    /// </summary>
    public (double? Metres, string Source) GetNosewheel(string? loadedAircraftFile, string? icaoType, bool scan = true)
    {
        var (aircraft, icao) = Loaded(loadedAircraftFile, icaoType);
        foreach (string[] lines in OwnGsxCfgs(aircraft, icao))
            if (GsxNosewheel.ParseGsxCfg(lines) is { } own) return (own, "gsx.cfg");
        foreach (string[] lines in aircraft.Merged("flight_model.cfg"))
            if (GsxNosewheel.ParseFlightModel(lines) is { } wheel) return (wheel, "flight_model.cfg");

        if (icao.Length == 0) return (null, "none");
        if (scan && Current.Nosewheel.TryGetValue(icao, out double cfg)) return (cfg, "gsx.cfg of the type");
        return GsxNosewheel.TypeFallback(icao) is { } estimate ? (estimate, "type table") : (null, "none");
    }

    /// <summary>
    /// Where the loaded aircraft's passenger doors are, which place it at a stand without a stop function ([DCK-50]): those
    /// GSX says it holds (<paramref name="live"/>), unless they are still another aircraft's; else its own gsx.cfg files in the
    /// order <see cref="GetNosewheel"/> takes them, then, with <paramref name="scan"/>, one of the same type.
    /// Null when none has a door: no other file gives one, and there is no estimate.
    /// </summary>
    public GsxAircraftGeometry? GetDoors(string? loadedAircraftFile, string? icaoType, bool scan = true, GsxLiveDoors? live = null)
    {
        var (aircraft, icao) = Loaded(loadedAircraftFile, icaoType);
        if (live is { } gsx && GsxNosewheel.CanonicalIcao(gsx.Icao) is { Length: > 0 } held
            && (held == icao || held == GsxNosewheel.CanonicalIcao(icaoType))) return gsx.Doors;
        foreach (string[] lines in OwnGsxCfgs(aircraft, icao))
            if (ParseGeometry(lines).geom is { } own) return own;
        return scan ? GetGeometry(icao) : null;
    }

    private (LoadedAircraftFiles Files, string Icao) Loaded(string? loadedAircraftFile, string? icaoType)
    {
        var aircraft = new LoadedAircraftFiles(loadedAircraftFile, PackageDirs);
        return (aircraft, aircraft.Icao.Length > 0 ? aircraft.Icao : GsxNosewheel.CanonicalIcao(icaoType));
    }

    // GSX keeps every variant below one aircraft folder (a350\900, a350\1000), so there the type must match.
    private IEnumerable<string[]> OwnGsxCfgs(LoadedAircraftFiles aircraft, string icao)
        => aircraft.Names.SelectMany(name => EnumerateCfgBounded(Path.Combine(GsxAirplanes, name), "gsx.cfg", MaxScanDepth - 1))
            .Select(ReadLines).Where(lines => GsxNosewheel.GsxCfgIcao(lines) == icao)
            .Concat(aircraft.Copies("gsx.cfg"));

    private string GsxAirplanes => _gsxAirplanes ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Virtuali", "Airplanes");

    private IEnumerable<string> PackageDirs()
        => _packages() is { } root
            ? Database.MsfsPackageLayout.PackageFolders(root).SelectMany(SafeDirs)
            : Array.Empty<string>();

    private static string[] ReadLines(string path)
    { try { return File.ReadAllLines(path); } catch { return Array.Empty<string>(); } }

    /// <summary>Door longitudinal offset (metres, forward-positive) for the given ICAO type, or null if unknown.</summary>
    public double? GetDoorOffsetMetres(string? icaoType)
    {
        if (string.IsNullOrWhiteSpace(icaoType)) return null;
        return Map.TryGetValue(GsxNosewheel.CanonicalIcao(icaoType), out var v) ? v.DoorLongitudinalMetres : (double?)null;
    }

    /// <summary>Full geometry struct for the given ICAO type, or null if unknown.</summary>
    public GsxAircraftGeometry? GetGeometry(string? icaoType)
    {
        if (string.IsNullOrWhiteSpace(icaoType)) return null;
        return Map.TryGetValue(GsxNosewheel.CanonicalIcao(icaoType), out var v) ? v : (GsxAircraftGeometry?)null;
    }

    /// <summary>Force a rescan (e.g. after a new aircraft profile is created).</summary>
    public void Refresh()
    {
        Lazy<ScanResult> fresh = NewLazyMap();
        lock (_lock) { _lazyMap = fresh; }
        _ = fresh.Value; // trigger the single rebuild now (still single-flight via the Lazy)
    }

    /// <summary>Build the ICAO->geometry map by scanning all known gsx.cfg locations. Public for the probe.</summary>
    public Dictionary<string, GsxAircraftGeometry> BuildMap() => Scan().Geometry;

    private ScanResult Scan()
    {
        var map = new Dictionary<string, GsxAircraftGeometry>(StringComparer.OrdinalIgnoreCase);
        var nosewheel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var cfg in EnumerateGsxCfgFiles())
        {
            try
            {
                string[] lines = System.IO.File.ReadAllLines(cfg);
                var (icao, geom) = ParseGeometry(lines);
                if (!string.IsNullOrWhiteSpace(icao) && GsxNosewheel.ParseGsxCfg(lines) is { } metres)
                    nosewheel.TryAdd(GsxNosewheel.CanonicalIcao(icao), metres); // first found wins, as below
                if (!string.IsNullOrWhiteSpace(icao) && geom.HasValue)
                {
                    var key = GsxNosewheel.CanonicalIcao(icao); // as GetGeometry asks
                    if (!map.ContainsKey(key)) map[key] = geom.Value; // first found wins
                }
            }
            catch { /* skip unreadable/garbage cfg */ }
        }
        return new ScanResult(map, nosewheel);
    }

    // Parse icaotype + the preferred exit's lateral (1st) and longitudinal (2nd) values,
    // plus the [aircraft] wingtippos 1st column for wingspan. Returns full geometry.
    // PUBLIC static so the probe can unit-check parsing on literal text.
    public static (string? icao, GsxAircraftGeometry? geom) ParseGeometry(IReadOnlyList<string> lines)
    {
        string? icao = null; int preferred = 0; bool haveAircraft = false;
        double? wingspan = null;
        string curSection = "";
        // collect exit sections: name -> (lateral, longitudinal)
        var exitByName = new Dictionary<string, (double lat, double lon)>(StringComparer.OrdinalIgnoreCase);
        var firstExitName = (string?)null;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith("[") && line.EndsWith("]")) { curSection = line.Substring(1, line.Length - 2).Trim().ToLowerInvariant(); if (curSection == "aircraft") haveAircraft = true; continue; }
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string val = line.Substring(eq + 1).Trim();
            if (curSection == "aircraft")
            {
                if (key == "icaotype") icao = val;
                else if (key == "preferredexit") int.TryParse(val.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(), out preferred);
                else if (key == "wingtippos")
                {
                    var parts = val.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 1 && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wt))
                        wingspan = Math.Abs(wt) * 2.0;
                }
            }
            else if (curSection.StartsWith("exit") && key == "pos")
            {
                var parts = val.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2
                    && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lat)
                    && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lon))
                {
                    if (!exitByName.ContainsKey(curSection)) exitByName[curSection] = (lat, lon);
                    firstExitName ??= curSection;
                }
            }
        }
        if (!haveAircraft) return (null, null);
        // choose preferred exit section: preferredexit counts from 0, the sections from 1 ([DCK-50])
        if (exitByName.TryGetValue($"exit{preferred + 1}", out var pos)
            || (firstExitName != null && exitByName.TryGetValue(firstExitName, out pos)))
            return (icao, new GsxAircraftGeometry(pos.lon, pos.lat, wingspan) { ForemostDoorMetres = exitByName.Values.Max(exit => exit.lon) });
        return (icao, null);
    }

    /// <summary>
    /// Parse icaotype + preferred exit's longitudinal offset only.
    /// Kept for backward compatibility with the probe's unit-check.
    /// Delegates to ParseGeometry.
    /// </summary>
    public static (string? icao, double? offsetMetres) ParseDoorOffset(IReadOnlyList<string> lines)
    {
        var (icao, geom) = ParseGeometry(lines);
        return (icao, geom?.DoorLongitudinalMetres);
    }

    private IEnumerable<string> EnumerateGsxCfgFiles()
    {
        // 1) %APPDATA%\Virtuali\Airplanes\*\gsx.cfg, or one folder deeper (GSX writes a350\900\ too)
        string virt = GsxAirplanes;
        if (System.IO.Directory.Exists(virt))
            foreach (var d in SafeDirs(virt))
                foreach (var f in EnumerateCfgBounded(d, "gsx.cfg", MaxScanDepth - 1))
                    yield return f;
        // 2) MSFS package folders
        {
            // Community, Community2024 and each child of Official / Official2020 / Official2024 —
            // the same package folders AircraftCfgCatalog walks, from the one dependency-free
            // MsfsPackageLayout (tools/GsxAirplaneProbe links this file and that one, nothing else).
            foreach (var pkg in PackageDirs())
                {
                    string simobj = System.IO.Path.Combine(pkg, "SimObjects");
                    if (!System.IO.Directory.Exists(simobj)) continue; // only aircraft packages have SimObjects
                    // Depth-bounded walk (NOT narrowed to Airplanes — gsx.cfg locations vary).
                    // Mirrors AircraftCfgCatalog's MaxScanDepth approach so texture/sound trees are
                    // never crawled: real gsx.cfg files sit a few levels under SimObjects, so the
                    // bound caps a deep texture tree from stalling the scan.
                    foreach (var f in EnumerateCfgBounded(simobj, "gsx.cfg", 0))
                        yield return f;
                }
        }
    }

    /// <summary>
    /// Depth-bounded recursive search for files named <paramref name="pattern"/> under
    /// <paramref name="dir"/>. Caps recursion at <see cref="MaxScanDepth"/> so a deeply
    /// nested texture tree can't stall the scan. Never throws (per-directory access is
    /// wrapped in the Safe* helpers).
    /// </summary>
    private static IEnumerable<string> EnumerateCfgBounded(string dir, string pattern, int depth)
    {
        foreach (var f in SafeFiles(dir, pattern))
            yield return f;

        if (depth >= MaxScanDepth) yield break;

        foreach (var sub in SafeDirs(dir))
            foreach (var f in EnumerateCfgBounded(sub, pattern, depth + 1))
                yield return f;
    }

    private static IEnumerable<string> SafeDirs(string path)
    { string[] r; try { r = System.IO.Directory.GetDirectories(path); } catch { return Array.Empty<string>(); } return r; }
    private static IEnumerable<string> SafeFiles(string path, string pattern)
    { string[] r; try { r = System.IO.Directory.GetFiles(path, pattern); } catch { return Array.Empty<string>(); } return r; }
}
