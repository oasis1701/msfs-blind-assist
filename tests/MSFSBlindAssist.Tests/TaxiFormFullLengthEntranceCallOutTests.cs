// The full-length call-out of the real TaxiAssistForm ("Full length entry via M15A.", [ENT-5]) against a cleared route.
//
// Live, 2026-12-24 at OMDB: a SayIntentions import cleared to runway 30R via U, Y, Z, L4, M, M15A said "Full length entry via N1C."
// N1C enters runway 12L: the import loads the airport into the form, the runway list selects its first runway, and the load named
// that runway's entrance, without the runway's name, before the import had seated its own.

using System.Windows.Forms;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.TaxiAugment;

namespace MSFSBlindAssist.Tests;

public class TaxiFormFullLengthEntranceCallOutTests
{
    private const double MPerDeg = 111132.0;
    private const double RunwayM = 3600;

    private static double Deg(double metres) => metres / MPerDeg;

    /// <summary>One east-west runway on the equator, as FullLengthEntranceTests': 12 departs from its west end, entered by N1C, 30 from
    /// its east end, entered by M15A with N9 further down, and M the parallel they leave.</summary>
    private sealed class Airport12And30 : IAirportDataProvider
    {
        public bool DatabaseExists => true;
        public string DatabaseType => "Fake";
        public string DatabasePath => "";
        public Airport? GetAirport(string icao) => new() { ICAO = icao };
        public List<Runway> GetRunways(string icao) => new()
        {
            new Runway { AirportICAO = icao, RunwayID = "12", Heading = 90, HeadingMag = 90, StartLat = 0, StartLon = 0, EndLat = 0, EndLon = Deg(RunwayM), Length = RunwayM / 0.3048, Width = 197 },
            new Runway { AirportICAO = icao, RunwayID = "30", Heading = 270, HeadingMag = 270, StartLat = 0, StartLon = Deg(RunwayM), EndLat = 0, EndLon = 0, Length = RunwayM / 0.3048, Width = 197 },
        };
        public ILSData? GetILSForRunway(string icao, string runwayName) => null;
        public List<ParkingSpot> GetParkingSpots(string icao) => new();
        public bool AirportExists(string icao) => true;
        public int GetAirportCount() => 1;
        public int GetRunwayCount() => 2;
        public int GetParkingSpotCount() => 0;
        public HashSet<string> GetAllAirportICAOs() => new() { "TEST" };
        public List<string> GetNearbyAirportICAOs(double latitude, double longitude, double radiusNm) => new();
        public List<StartPosition> GetRunwayStarts(string icao) => new()
        {
            new StartPosition { Type = "R", RunwayName = "12", Latitude = 0, Longitude = Deg(40), Heading = 90 },
            new StartPosition { Type = "R", RunwayName = "30", Latitude = 0, Longitude = Deg(RunwayM - 40), Heading = 270 },
        };

        public List<TaxiPath> GetTaxiPaths(string icao)
        {
            var paths = new List<TaxiPath>();
            void Add(string name, double x1, double y1, double x2, double y2) => paths.Add(new TaxiPath
            {
                Type = "T", Name = name, StartLat = Deg(y1), StartLon = Deg(x1), EndLat = Deg(y2), EndLon = Deg(x2),
            });
            for (double m = 0; m < RunwayM; m += 300) Add("", m, 0, m + 300, 0);
            double[] parallel = { 30, 1200, 2400, 3300, RunwayM - 30 };
            for (int i = 1; i < parallel.Length; i++) Add("M", parallel[i - 1], 150, parallel[i], 150);
            Add("N1C", 30, 150, 30, 0);
            Add("N9", 3300, 150, 3300, 0);
            Add("M15A", RunwayM - 30, 150, RunwayM - 30, 0);
            paths[^1].Aliases = new List<string> { "Q" };   // the taxiway list offers "Q (M15A)" as well
            return paths;
        }
    }

    private sealed class Rig
    {
        public readonly SpeechCapture Speech = new();
        public readonly TaxiAssistForm Form;

        public Rig(params (string Name, double Lat, double Lon, string Kind)[] painted)
        {
            IAirportDataProvider provider = new Airport12And30();
            if (painted.Length > 0)
            {
                var online = new AirportTaxiData { Source = "osm" };
                online.HoldingPoints.AddRange(painted);
                var cache = new TaxiDataCache(ttlDays: 1);
                cache.Save("TEST", new[] { online });
                provider = new AugmentingAirportDataProvider(provider, cache, Array.Empty<ITaxiDataSource>(), new MergeOptions());
            }
            Form = new TaxiAssistForm(provider, Speech, new TaxiGuidanceManager(Speech));
        }

        public string[] CallOuts => Speech.All.Where(s => s.Contains("ull length", StringComparison.Ordinal) || s.Contains("CAT three", StringComparison.Ordinal)).ToArray();

        public void Pump(Task task)
        {
            var limit = DateTime.UtcNow.AddSeconds(30);
            while (!task.IsCompleted)
            {
                Assert.True(DateTime.UtcNow < limit, "the airport never loaded");
                Application.DoEvents();
                Thread.Sleep(5);
            }
            task.GetAwaiter().GetResult();
        }

        /// <summary>The import's load of the airport.</summary>
        public void LoadForImport() => Pump(Form.LoadAirportForExternalRouteAsync(Deg(-300), Deg(1200), 0, "TEST"));

        /// <summary>The pilot's own opening of the window at the airport.</summary>
        public void Open()
        {
            Form.SetAircraftPosition(Deg(-300), Deg(1200), 0, "TEST");
            var load = (Task?)typeof(TaxiAssistForm).GetField("_airportLoadInFlight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(Form);
            if (load != null) Pump(load);
            Application.DoEvents();
        }

        public T Control<T>(string field) where T : Control =>
            (T)typeof(TaxiAssistForm).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(Form)!;

        public void Pick(string runway)
        {
            var list = Control<ComboBox>("cmbDestination");
            int index = list.Items.IndexOf(runway);
            Assert.True(index >= 0, $"{runway} is not listed");
            list.SelectedIndex = index;
        }
    }

    /// <summary>On a thread of its own, as a form's awaits resume through the message loop of the thread it was made on.</summary>
    private static void OnUiThread(Action<Rig> test, params (string Name, double Lat, double Lon, string Kind)[] painted)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            Rig? rig = null;
            try { test(rig = new Rig(painted)); }
            catch (Exception ex) { failure = ex; }
            finally { rig?.Form.Dispose(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }

    [Fact]
    public void An_import_loading_the_airport_names_no_entrance_of_the_runway_the_list_happens_to_select() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        Assert.Equal("Runway 12", rig.Control<ComboBox>("cmbDestination").Text);   // the list's first, not the cleared one
        rig.Form.ApplyExternalRoute(true, "Runway 30", new[] { "M", "M15A" }, Array.Empty<TaxiAssistForm.ExternalHoldShort>());
        Assert.Empty(rig.CallOuts);
    });

    // A load the pilot started (the window just opened) that finishes while the import waits for it is the import's too.
    [Fact]
    public void A_load_still_running_as_the_import_starts_names_none_either() => OnUiThread(rig =>
    {
        rig.Form.SetAircraftPosition(Deg(-300), Deg(1200), 0, "TEST");
        rig.LoadForImport();
        Assert.Empty(rig.CallOuts);
    });

    [Fact]
    public void Opened_by_the_pilot_the_window_names_the_selected_runways_entrance() => OnUiThread(rig =>
    {
        rig.Open();
        Assert.Equal(new[] { "Full length entry via N1C." }, rig.CallOuts);
        rig.Pick("Runway 30");
        Assert.Equal("Full length entry via M15A.", rig.CallOuts[^1]);
    });

    // After an import (or an aborted one) the pilot's own pick still speaks: the silent load has not used the answer up.
    [Fact]
    public void After_an_imports_load_the_pilots_own_pick_speaks() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        rig.Pick("Runway 30");
        Assert.Equal(new[] { "Full length entry via M15A." }, rig.CallOuts);
        rig.Pick("Runway 12");
        Assert.Equal("Full length entry via N1C.", rig.CallOuts[^1]);
    });

    // The last taxiway cleared is where the route enters the runway ([RTE-17]): another entrance is never named, by whatever asks.
    [Fact]
    public void A_clearance_ending_on_another_entrance_is_never_contradicted() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        rig.Form.ApplyExternalRoute(true, "Runway 30", new[] { "M", "N9" }, Array.Empty<TaxiAssistForm.ExternalHoldShort>());
        var lowVisibility = rig.Control<CheckBox>("chkCatIiiHold");
        lowVisibility.Checked = true;
        Assert.Equal(new[] { "CAT three hold not named in online data." }, rig.CallOuts);
        lowVisibility.Checked = false;
        Assert.Single(rig.CallOuts);
        rig.Pick("Runway 12");   // entered by N1C
        Assert.Single(rig.CallOuts);
        lowVisibility.Checked = true;   // asked again, answered again
        Assert.Equal(2, rig.CallOuts.Length);
    });

    [Fact]
    public void A_clearance_ending_on_the_full_length_entrance_has_it_named() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        rig.Form.ApplyExternalRoute(true, "Runway 30", new[] { "M", "M15A" }, Array.Empty<TaxiAssistForm.ExternalHoldShort>());
        rig.Control<CheckBox>("chkCatIiiHold").Checked = true;
        Assert.Equal(new[] { "CAT three hold not named in online data. Full length entry via M15A." }, rig.CallOuts);
    });

    /// <summary>Two lines painted on M15A, 60 m and 120 m from the runway, as EGKK's M1 and M3.</summary>
    private static readonly (string, double, double, string)[] PaintedOnM15A =
    {
        ("P1", Deg(60), Deg(RunwayM - 30), "runway"), ("P3", Deg(120), Deg(RunwayM - 30), "ILS"),
    };

    [Fact]
    public void Painted_lines_of_the_cleared_entrance_are_named_the_low_visibility_one_too() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        rig.Pick("Runway 30");
        Assert.Equal(new[] { "Full length holding point P1." }, rig.CallOuts);
        rig.Form.ApplyExternalRoute(true, "Runway 30", new[] { "M", "M15A" }, Array.Empty<TaxiAssistForm.ExternalHoldShort>());
        rig.Control<CheckBox>("chkCatIiiHold").Checked = true;
        Assert.Equal("CAT three hold P3.", rig.CallOuts[^1]);
    }, PaintedOnM15A);

    [Fact]
    public void Painted_lines_of_another_entrance_than_the_cleared_one_are_left_unsaid() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        rig.Form.ApplyExternalRoute(true, "Runway 30", new[] { "M", "N9" }, Array.Empty<TaxiAssistForm.ExternalHoldShort>());
        var lowVisibility = rig.Control<CheckBox>("chkCatIiiHold");
        lowVisibility.Checked = true;   // names no line on N9: the tick is answered all the same, without M15A's
        Assert.Equal(new[] { "CAT three hold on N9 not named in online data." }, rig.CallOuts);
        lowVisibility.Checked = false;
        rig.Pick("Runway 12");
        rig.Pick("Runway 30");
        Assert.Single(rig.CallOuts);
        lowVisibility.Checked = true;   // asked again, answered again
        Assert.Equal(2, rig.CallOuts.Length);
    }, PaintedOnM15A);

    // A taxiway picked by the name an online source gives it ("Q (M15A)") is the taxiway the airport's data names.
    [Fact]
    public void An_entrance_cleared_by_its_other_name_is_the_same_entrance() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        rig.Form.ApplyExternalRoute(true, "Runway 30", new[] { "M", "Q (M15A)" }, Array.Empty<TaxiAssistForm.ExternalHoldShort>());
        rig.Control<CheckBox>("chkCatIiiHold").Checked = true;
        Assert.Equal(new[] { "CAT three hold not named in online data. Full length entry via M15A." }, rig.CallOuts);
    });

    [Fact]
    public void A_painted_line_is_found_by_the_entrances_other_name_too() => OnUiThread(rig =>
    {
        rig.LoadForImport();
        rig.Form.ApplyExternalRoute(true, "Runway 30", new[] { "M", "Q (M15A)" }, Array.Empty<TaxiAssistForm.ExternalHoldShort>());
        rig.Control<CheckBox>("chkCatIiiHold").Checked = true;
        Assert.Equal("CAT three hold P3.", rig.CallOuts[^1]);
    }, PaintedOnM15A);

    // A painted holding point is the cleared entrance's by its own name (N9) or by a taxiway meeting the runway there (M for M1).
    [Theory]
    [InlineData("M1", new[] { "M" }, null, true)]
    [InlineData("M1", new[] { "M" }, "M", true)]
    [InlineData("M1", new[] { "M" }, "m1", true)]
    [InlineData("M1", new[] { "M" }, "A", false)]
    [InlineData("M1", new string[0], "M", false)]
    public void A_painted_point_is_named_only_on_the_cleared_last_taxiway(string point, string[] taxiways, string? cleared, bool named) =>
        Assert.Equal(named, TaxiAssistForm.IsClearedEntrance(point, taxiways, cleared));
}
