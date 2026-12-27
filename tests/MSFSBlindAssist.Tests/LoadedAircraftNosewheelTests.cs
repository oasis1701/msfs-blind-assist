using MSFSBlindAssist.Services.Gsx;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The nosewheel distance is the loaded aircraft's own, read from the files beside the aircraft.cfg the simulator names. The type
/// the simulator reports is only the last resort: PMDG's 737-700 reports B738.
/// </summary>
public sealed class LoadedAircraftNosewheelTests : IDisposable
{
    private static string Source(params string[] path) => File.ReadAllText(Path.Combine([ClaudeContextBudgetTests.RepoRoot(), .. path]));

    private readonly string _root = Directory.CreateTempSubdirectory("nosewheel").FullName;
    private string Packages => Path.Combine(_root, "Packages");
    private string GsxAirplanes => Path.Combine(_root, "Airplanes");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Write(string path, string text)
    {
        string full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    private string Aircraft(string package, string relative, string text)
        => Write(Path.Combine("Packages", "Community", package, "SimObjects", "Airplanes", relative), text);

    private GsxAirplaneProfile Profile() => new(GsxAirplanes, () => Packages);

    private static string Type(string icao) => $"[GENERAL]\nicao_type_designator = {icao}";
    private static string Model(double feet) => FormattableString.Invariant($"[CONTACT_POINTS]\npoint.0 = 1, {feet}, 0, -5\npoint.1 = 1, -15, 9, -5");
    private static string Gsx(string icao, double metres) => FormattableString.Invariant(
        $"[aircraft]\nicaotype = {icao}\nnosegear = {metres}\npreferredexit = 1\n[exit1]\npos = -2.7 22.0 0.6 7.0");

    private void Nosewheel(double expected, string source, string? file, string? icao)
    {
        var (metres, from) = Profile().GetNosewheel(file, icao);
        Assert.Equal(expected, metres!.Value, 0.01);
        Assert.Equal(source, from);
    }

    [Fact]
    public void The_loaded_aircraft_s_own_files_go_before_another_of_the_reported_type()
    {
        Aircraft("a-800", @"B738\gsx.cfg", Gsx("B738", 14.0));
        string cfg = Aircraft("b-700", @"PMDG 737-700\aircraft.cfg", Type("B737"));
        Aircraft("b-700", @"PMDG 737-700\flight_model.cfg", Model(37.0));
        Nosewheel(11.28, "flight_model.cfg", cfg, "B738");
        Aircraft("b-700", @"PMDG 737-700\gsx.cfg", Gsx("B737", 11.3));
        Nosewheel(11.3, "gsx.cfg", cfg, "B738");
    }

    [Fact]
    public void An_msfs_2024_preset_takes_what_it_lacks_from_the_common_folder()
    {
        string cfg = Aircraft("pmdg", @"PMDG 777F\presets\pmdg\PMDG 777F\config\aircraft.cfg", "[GENERAL]\nisUserSelectable = 1");
        Aircraft("pmdg", @"PMDG 777F\presets\pmdg\PMDG 777F\config\flight_model.cfg", Model(60.3));
        Aircraft("pmdg", @"PMDG 777F\common\config\flight_model.cfg", "[WEIGHT_AND_BALANCE]\nreference_datum_position = 10.0, 0, 0");
        Aircraft("pmdg", @"PMDG 777F\common\config\aircraft.cfg", Type("B77L"));
        Nosewheel(21.43, "flight_model.cfg", cfg, "B77L");
        Aircraft("pmdg", @"PMDG 777F\common\config\gsx.cfg", Gsx("B77L", 21.40));
        Nosewheel(21.40, "gsx.cfg", cfg, "B77L");
        // The copy GSX keeps for the pilot is the one GSX uses.
        Write(@"Airplanes\PMDG 777F\200\gsx.cfg", Gsx("B77L", 21.46));
        Nosewheel(21.46, "gsx.cfg", cfg, "B77L");
    }

    [Fact]
    public void An_msfs_2020_livery_reads_the_aircraft_it_is_based_on()
    {
        Aircraft("base", @"FNX320\aircraft.cfg", Type("\"A320\""));
        Aircraft("base", @"FNX320\flight_model.cfg", Model(27.7));
        Aircraft("livery", @"FNX320_DLH\aircraft.cfg", "[VARIATION]\nbase_container = \"..\\FNX320\"");
        Nosewheel(8.44, "flight_model.cfg", @"SimObjects\Airplanes\FNX320_DLH\aircraft.CFG", "A320");
    }

    // The simulator lays the packages over one another: a small add-on that brings only an aircraft.cfg stands beside
    // the aircraft's own files, and of two packages with the same file the later name counts, whole.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mod_with_the_same_folder_does_not_hide_the_aircraft_s_own_files(bool fullPath)
    {
        string mod = Aircraft("a-mod", @"PMDG 737-800\config\aircraft.cfg", "[FLTSIM.0]\ntitle = x");
        Aircraft("pmdg-800", @"PMDG 737-800\config\aircraft.cfg", Type("B738"));
        Aircraft("pmdg-800", @"PMDG 737-800\config\flight_model.cfg", Model(40.0));
        string file = fullPath ? mod : @"SimObjects\Airplanes\PMDG 737-800\config\aircraft.cfg";
        Nosewheel(12.19, "flight_model.cfg", file, "B738");

        Aircraft("z-mod", @"PMDG 737-800\config\flight_model.cfg", "[CONTACT_POINTS]\npoint.1 = 1, 30, 0, -5");
        Nosewheel(9.14, "flight_model.cfg", file, "B738");
        // An official package is always below the pilot's own.
        Write(@"Packages\Official\OneStore\zz-asobo\SimObjects\Airplanes\PMDG 737-800\config\flight_model.cfg", Model(50));
        Nosewheel(9.14, "flight_model.cfg", file, "B738");
    }

    // With both simulators installed the packages of the one that runs count, and it may not have run yet when the scan was warmed.
    [Fact]
    public void The_packages_are_those_of_the_simulator_that_runs()
    {
        Write(@"2020\Community\p\SimObjects\Airplanes\X\gsx.cfg", Gsx("A359", 20.0));
        Write(@"2024\Community\p\SimObjects\Airplanes\X\gsx.cfg", Gsx("A359", 24.0));
        string running = "2024";
        var profile = new GsxAirplaneProfile(GsxAirplanes, () => Path.Combine(_root, running));
        Assert.Equal((24.0, "gsx.cfg of the type"), profile.GetNosewheel(null, "A359"));
        running = "2020";
        Assert.Equal((20.0, "gsx.cfg of the type"), profile.GetNosewheel(null, "A359"));
        Assert.Contains("new(packages: () => AircraftCfgCatalog.FindInstalledPackagesPath(simConnectManager.DetectedSimulatorVersion))",
            Source("MSFSBlindAssist", "MainForm.cs"));
    }

    [Fact]
    public void An_aircraft_without_figures_of_its_own_is_estimated_by_its_own_type()
    {
        string cfg = Aircraft("ulr", @"A350\presets\x\ulr\config\aircraft.cfg", Type("A359 ULR"));
        Nosewheel(GsxNosewheel.TypeFallback("A359")!.Value, "type table", cfg, "");
    }

    [Fact]
    public void Without_the_loaded_aircraft_the_reported_type_decides()
    {
        Aircraft("a", @"X\gsx.cfg", Gsx("A359", 24.22));
        Nosewheel(24.22, "gsx.cfg of the type", null, "A359");
        Nosewheel(24.22, "gsx.cfg of the type", @"C:\nowhere\SimObjects\Airplanes\Y\aircraft.cfg", "A359");
        Nosewheel(GsxNosewheel.TypeFallback("B77W")!.Value, "type table", null, "B77W");
        // The quick answer docking gets while the scan of every package runs.
        Assert.Equal((GsxNosewheel.TypeFallback("A359"), "type table"), Profile().GetNosewheel(null, "A359", scan: false));
        Assert.Equal((null, "none"), Profile().GetNosewheel(null, "ZZZZ"));
    }

    // The doors place the aircraft where the profile has no stop function ([DCK-50]): the loaded aircraft's, like the nosewheel.
    [Fact]
    public void The_doors_come_from_the_loaded_aircraft_before_another_of_its_type()
    {
        static string Doors(string icao, int preferred, double second) => FormattableString.Invariant(
            $"[aircraft]\nicaotype = {icao}\npreferredexit = {preferred}\n[exit1]\npos = -2.9 25.8 0\n[exit2]\npos = -2.9 {second} 0\n[exit3]\nname = none\n[exit4]\npos = -2.9 -26.9 0");
        Aircraft("a", @"X\gsx.cfg", Doors("A35K", 0, 9.0));   // counted from 0, the sections from 1
        string cfg = Aircraft("own", @"A350\presets\x\1000\config\aircraft.cfg", Type("A35K"));
        GsxAircraftGeometry ofTheType = Profile().GetDoors(cfg, "A35K")!.Value;
        Assert.Equal((25.8, 25.8), (ofTheType.DoorLongitudinalMetres, ofTheType.ForemostDoorMetres));
        Assert.Null(Profile().GetDoors(cfg, "A35K", scan: false));

        Aircraft("own", @"A350\presets\x\1000\config\gsx.cfg", Doors("A35K", 1, 9.37));
        GsxAircraftGeometry own = Profile().GetDoors(cfg, "A35K", scan: false)!.Value;
        Assert.Equal((9.37, 25.8), (own.DoorLongitudinalMetres, own.ForemostDoorMetres));

        // GSX's copy for the pilot is the one GSX itself uses.
        Write(@"Airplanes\A350\1000\gsx.cfg", Doors("A35K", 1, 9.5));
        Assert.Equal(9.5, Profile().GetDoors(cfg, "A35K", scan: false)!.Value.DoorLongitudinalMetres);
        Assert.Null(Profile().GetDoors(null, "ZZZZ"));

        // What GSX says it holds goes before every file, once it is the loaded aircraft's.
        var held = new GsxAircraftGeometry(25.93, -2.7, null);
        Assert.Equal(held, Profile().GetDoors(cfg, "A35K", scan: false, new GsxLiveDoors("A35K", held)));
        Assert.Equal(9.5, Profile().GetDoors(cfg, "A35K", scan: false, new GsxLiveDoors("B77W", held))!.Value.DoorLongitudinalMetres);
        Assert.Null(Profile().GetDoors(null, "", scan: false, new GsxLiveDoors("", held)));
    }

    // GSX's own spelling and the simulator's meet in the canonical designator.
    [Theory]
    [InlineData("A380")]
    [InlineData("MD11F")]
    public void The_door_side_is_found_for_a_type_reported_under_another_name(string icao)
    {
        Aircraft("a", @"X\gsx.cfg", Gsx(icao, 24.22));
        Assert.Equal(DoorSide.Left, Profile().GetGeometry(icao)!.Value.Side);
        Assert.NotNull(Profile().GetDoorOffsetMetres(icao));
    }

    [Theory]
    [InlineData("A359 ULR", "A359")]
    [InlineData("A35K", "A35K")]
    [InlineData("", "")]
    [InlineData("Airbus A350", "")]
    public void A_catalog_designator_counts_by_its_first_word(string catalog, string expected)
        => Assert.Equal(expected, SimConnectManager.DesignatorOf(catalog));

    // The file is asked for as the connection opens (the simulator says it by itself only when an aircraft loads),
    // and both that answer and a later load reach docking.
    [Fact]
    public void The_simulator_is_asked_for_the_loaded_aircraft_and_docking_hears_of_it()
    {
        Assert.Contains("RequestLoadedAircraftFile();", Source("MSFSBlindAssist", "SimConnect", "SimConnectManager.Setup.cs"));
        Assert.Contains("SetLoadedAircraftFile(data.szFileName);", Source("MSFSBlindAssist", "SimConnect", "SimConnectManager.Dispatch.cs"));
        Assert.Contains("simConnectManager.LoadedAircraftFileChanged += OnLoadedAircraftFileChanged;", Source("MSFSBlindAssist", "MainForm.cs"));
        string main = Source("MSFSBlindAssist", "MainForm.AircraftSwitch.cs");
        Assert.Contains("GetNosewheel(file, icaoType)", main);
        Assert.Contains("SetNosewheelDistance(nosewheel.Metres, doors)", main);
        Assert.Contains("dockingGuidanceManager.RefreshStopOffset();", main);
        Assert.Contains("_dockingManager.SetStopOffset(() => ReadGsxStopOffset(spot, icao));", Source("MSFSBlindAssist", "Forms", "TaxiAssistForm.cs"));
    }
}
