using MSFSBlindAssist.Database;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Services.SceneryIndex;

/// <summary>
/// The painted lines and ground shapes the INSTALLED scenery has at an airport, from every add-on package
/// with an airport record there (a base package, a layer over it). Null when there is none: the simulator's
/// own and streamed airports keep theirs where no file can be read. Call off the UI thread.
/// </summary>
public sealed class AirportGroundSource
{
    /// <summary>How far a scenery's reference point may be from navdata's. Mostly they are equal, but KJFK's are
    /// 2,891 m apart, LEMD's 2,824 m, CYKL's 2,581 m and WSSS's 2,296 m (243 installed records, 2026-12-29). A
    /// neighbouring field's ground does no harm: it only proves what is drawn on that very ground.</summary>
    internal const double SameAirportMetres = 3000;

    private readonly SceneryPackageCensus _census;
    private readonly Func<bool> _enabled;
    private readonly Func<IReadOnlyList<string>> _communityDirs;

    public AirportGroundSource(SceneryPackageCensus census, Func<bool> enabled, Func<string> simulatorVersion)
        : this(census, enabled, () => MsfsPackagesLocator.TryGetCommunityPaths(simulatorVersion(), out _)) { }

    internal AirportGroundSource(SceneryPackageCensus census, Func<bool> enabled, Func<IReadOnlyList<string>> communityDirs)
    {
        _census = census;
        _enabled = enabled;
        _communityDirs = communityDirs;
    }

    public AirportGround? Read(string icao, double lat, double lon)
    {
        if (!_enabled()) return null;
        var dirs = _communityDirs();
        if (dirs.Count == 0) return null;
        var all = new AirportGround(new List<PaintedLine>(), new List<GroundShape>());
        var files = _census.AirportFiles(dirs, lat, lon, SameAirportMetres, out bool partial);
        foreach (string file in files)
        {
            try
            {
                using var bgl = SceneryPackageDisk.OpenShared(file);
                var ground = BglAirportPaintReader.ReadGround(bgl, (la, lo) => TaxiAugment.TaxiGeo.HaversineMeters(lat, lon, la, lo) <= SameAirportMetres, out bool complete);
                all.Lines.AddRange(ground.Lines);
                all.Shapes.AddRange(ground.Shapes);
                partial |= !complete;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                partial = true;
                Log.Warn("SceneryIndex", $"{icao}: {Path.GetFileName(file)}: {ex.Message}");
            }
        }
        return partial ? all with { Partial = true } : all.Lines.Count + all.Shapes.Count > 0 ? all : null;
    }
}
