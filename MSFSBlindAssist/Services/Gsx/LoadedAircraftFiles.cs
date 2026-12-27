namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// The configuration files of the aircraft the simulator has loaded, found from the aircraft.cfg it names
/// (<c>SimConnectManager.LoadedAircraftFile</c>): a full path, or one below a package
/// ("SimObjects\Airplanes\X\aircraft.cfg"). The simulator puts one aircraft together from several folders: an
/// MSFS 2024 preset from its own and the aircraft's <c>common\config</c>, an MSFS 2020 livery from the aircraft its
/// <c>base_container</c> names, and each of these folders from every package that has it. Reads files only, so the standalone probes can link it. Never throws.
/// </summary>
public sealed class LoadedAircraftFiles
{
    /// <summary>
    /// One folder below SimObjects\Airplanes and the folders its files are merged from, the most general first. Each
    /// is in one or more packages: of a file several of them have, the simulator sees only the first one's here.
    /// </summary>
    private sealed record Aircraft(string Name, IReadOnlyList<string[]> Folders);

    /// <summary>A livery names its base; a base naming another one is already rare.</summary>
    private const int MaxAircraft = 4;

    private readonly List<Aircraft> _aircraft = [];

    /// <summary>The type the aircraft's own files name, canonical; empty when they name none.</summary>
    public string Icao { get; }

    public LoadedAircraftFiles(string? aircraftFile, Func<IEnumerable<string>> packages)
    {
        try
        {
            string? folder = Path.GetDirectoryName(Find(aircraftFile, File.Exists, packages));
            while (folder != null && RootOf(folder) is { } root && _aircraft.Count < MaxAircraft
                && !_aircraft.Any(a => string.Equals(a.Name, root.Name, StringComparison.OrdinalIgnoreCase)))
            {
                _aircraft.Add(new Aircraft(root.Name, Folders(root, folder, packages)));
                string target = GsxNosewheel.Value(Read(_aircraft[^1], "aircraft.cfg"), "variation", "base_container");
                string name = Path.GetFileName(target.Replace('/', '\\').TrimEnd('\\'));
                if (name.Length == 0) break;
                string beside = Path.Combine(root.Parent!.FullName, name);
                folder = Directory.Exists(beside) ? beside : Find(Path.Combine("SimObjects", "Airplanes", name), Directory.Exists, packages);
            }
        }
        catch { /* a path that is none: the reported type decides */ }

        Icao = Copies("aircraft.cfg")
            .Select(lines => GsxNosewheel.CanonicalIcao(GsxNosewheel.Value(lines, "general", "icao_type_designator")))
            .FirstOrDefault(icao => icao.Length > 0) ?? string.Empty;
    }

    /// <summary>The folder names below SimObjects\Airplanes, the loaded aircraft's first.</summary>
    public IEnumerable<string> Names => _aircraft.Select(a => a.Name);

    /// <summary>Every copy of a file, the loaded aircraft's most specific one first.</summary>
    public IEnumerable<string[]> Copies(string name)
        => _aircraft.SelectMany(a => a.Folders.Reverse()).Select(folder => Lines(folder, name)).Where(lines => lines.Length > 0);

    /// <summary>A file of each aircraft with its copies put together, the most specific one last.</summary>
    public IEnumerable<string[]> Merged(string name) => _aircraft.Select(a => Read(a, name));

    private static string[] Read(Aircraft aircraft, string name)
        => aircraft.Folders.SelectMany(folder => Lines(folder, name)).ToArray();

    /// <summary>The path itself when it is a full one, else the first package that has it.</summary>
    private static string? Find(string? path, Func<string, bool> exists, Func<IEnumerable<string>> packages)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Path.IsPathRooted(path)) return exists(path) ? path : null;
        return packages().Select(package => Path.Combine(package, path)).FirstOrDefault(exists);
    }

    private static DirectoryInfo? RootOf(string folder)
    {
        var root = new DirectoryInfo(folder);
        while (root != null && !string.Equals(root.Parent?.Name, "Airplanes", StringComparison.OrdinalIgnoreCase)) root = root.Parent;
        return root;
    }

    // Several packages may bring files for one aircraft: a preset, a livery, a mod with an aircraft.cfg of its own.
    private static List<string[]> Folders(DirectoryInfo root, string folder, Func<IEnumerable<string>> packages)
    {
        // The simulator lays the packages over one another by name, the last on top, the pilot's own over the official ones.
        string[] airplanes = packages()
            .OrderByDescending(package => Path.GetFileName(Path.GetDirectoryName(package))?.StartsWith("Community", StringComparison.OrdinalIgnoreCase) == true)
            .ThenByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Select(package => Path.Combine(package, "SimObjects", "Airplanes"))
            .Append(root.Parent!.FullName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var down = new Stack<string>();
        for (DirectoryInfo? at = new(folder); at != null; at = at.Parent)
        {
            string relative = Path.GetRelativePath(root.Parent!.FullName, at.FullName);
            down.Push(relative);
            down.Push(Path.Combine(relative, "common", "config"));
            if (string.Equals(at.FullName, root.FullName, StringComparison.OrdinalIgnoreCase)) break;
        }
        return down.Select(relative => airplanes.Select(parent => Path.Combine(parent, relative)).Where(Directory.Exists).ToArray())
            .Where(copies => copies.Length > 0).ToList();
    }

    private static string[] Lines(string[] copies, string name)
    {
        try { return copies.Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists) is { } path ? File.ReadAllLines(path) : []; }
        catch { return []; }
    }
}
