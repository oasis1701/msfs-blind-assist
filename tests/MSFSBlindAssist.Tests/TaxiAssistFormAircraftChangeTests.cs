using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using static MSFSBlindAssist.Tests.TaxiBriefingFixture;

namespace MSFSBlindAssist.Tests;

/// <summary>[SIM-23]: the taxi window, hidden and opened again at the same airport, lists the stands of the aircraft now
/// loaded. The stands G 1, G 2 and C 1 take 300, 80 and 200 feet.</summary>
public class TaxiAssistFormAircraftChangeTests
{
    private const double A380 = 261.8, B737 = 117.5, XCub = 34.3;

    [Fact]
    public void Opened_again_after_another_aircraft_loaded_it_lists_that_ones_stands() => Run(B737, (form, sim, speech) =>
    {
        Assert.Equal(new[] { "C 1", "G 1" }, Stands(form));
        Choose(form, "C 1");

        Reopen(form, sim, XCub);

        Assert.Equal(new[] { "C 1", "G 1", "G 2" }, Stands(form));
        Assert.StartsWith("C 1", Chosen(form));
        Assert.DoesNotContain(speech.All, said => said.Contains("choose the destination again"));
    });

    [Fact]
    public void A_chosen_stand_the_new_aircraft_does_not_fit_is_dropped_and_said() => Run(B737, (form, sim, speech) =>
    {
        Choose(form, "C 1");

        Reopen(form, sim, A380);

        Assert.Equal(new[] { "G 1" }, Stands(form));
        Assert.Null(Chosen(form));
        Assert.Contains(TaxiAssistForm.StandsForAircraftMessage, speech.All);
        Assert.DoesNotContain(TaxiAssistForm.GateListUpdatedMessage, speech.All);
    });

    [Fact]
    public void Opened_again_while_it_still_shows_it_follows_the_aircraft_too() => Run(B737, (form, sim, _) =>
    {
        SetSpan(sim, XCub);
        form.PrepareForOpening();
        Assert.Equal(new[] { "C 1", "G 1", "G 2" }, Stands(form));
    });

    [Fact]
    public void With_the_same_aircraft_or_without_the_fitting_filter_the_list_stays() => Run(B737, (form, sim, _) =>
    {
        object first = Destinations(form).Items[0]!;
        Reopen(form, sim, B737);
        Assert.Same(first, Destinations(form).Items[0]);

        Field<CheckBox>(form, "chkFitFilter").Checked = false;
        first = Destinations(form).Items[0]!;
        Reopen(form, sim, A380);
        Assert.Same(first, Destinations(form).Items[0]);
        Field<CheckBox>(form, "chkFitFilter").Checked = true;   // the filter goes by the new aircraft at once
        Assert.Equal(new[] { "G 1" }, Stands(form));
    });

    // GSX lists its stands anew with the next flight, so the airport is loaded again as a whole, not only its stand list:
    // at LOWW a 777 followed an A320 parked at A 44, and the stand was gone without a word (2026-12-28).
    [Theory]
    [InlineData(XCub, "C 1", null)]
    [InlineData(A380, null, TaxiAssistForm.StandsForAircraftMessage)]
    [InlineData(B737, "C 1", null)]
    public void The_airport_loaded_again_keeps_the_chosen_stand_or_says_it_is_gone(double span, string? kept, string? said) =>
        Run(B737, (form, sim, speech) =>
        {
            Choose(form, "C 1");

            Reopen(form, sim, span, airportAgain: true);

            Assert.Equal(kept, Chosen(form)?.Split(" - ")[0]);
            Assert.Equal(said, speech.All.SingleOrDefault(s => s.Contains("choose the destination again")));
        });

    [Fact]
    public void The_airport_loaded_again_keeps_the_chosen_runway() => Run(B737, (form, sim, _) =>
    {
        Field<ComboBox>(form, "cmbDestType").SelectedIndex = 0;
        Destinations(form).SelectedIndex = 1;
        string? runway = Chosen(form);

        Reopen(form, sim, B737, airportAgain: true);

        Assert.Equal(runway, Chosen(form));
    });

    // [SIM-26]: guidance that ends without the window's own Stop button (the flight left, Input Ctrl+Y) left the
    // status line at "Guidance active." at the main menu (2026-12-28).
    [Fact]
    public void The_status_line_follows_guidance_that_ends_outside_the_window() => Run(B737, (form, _, speech) =>
    {
        Choose(form, "C 1");
        Field<Button>(form, "btnCalculate").PerformClick();
        Assert.Equal(TaxiAssistForm.GuidanceActiveStatus, Field<Label>(form, "lblStatus").Text);
        int said = speech.All.Count;

        Field<TaxiGuidanceManager>(form, "_guidanceManager").StopGuidance();
        Pump(() => true);

        Assert.Equal(TaxiAssistForm.GuidanceStoppedStatus, Field<Label>(form, "lblStatus").Text);
        Assert.Equal(said, speech.All.Count);

        Field<Button>(form, "btnCalculate").PerformClick();
        Pump(() => true);
        Assert.Equal(TaxiAssistForm.GuidanceActiveStatus, Field<Label>(form, "lblStatus").Text);
    });

    private static void Reopen(TaxiAssistForm form, SimConnectManager sim, double span, bool airportAgain = false)
    {
        form.Hide();
        SetSpan(sim, span);
        if (airportAgain) typeof(TaxiAssistForm).GetField("_graph", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, null);
        form.SetAircraftPosition(Lat(250), Lon(300), 90, "TEST");
        form.PrepareForOpening();
        form.Show();
        // Not only for the list to fill: under DoEvents a load may go on beside this thread.
        Pump(() => Field<Task?>(form, "_airportLoadInFlight") == null && Destinations(form).Items.Count > 0);
        Pump(() => true);
    }

    private static void SetSpan(SimConnectManager sim, double span) =>
        typeof(SimConnectManager).GetProperty(nameof(SimConnectManager.AircraftWingSpan))!.SetValue(sim, span);

    private static T Field<T>(TaxiAssistForm form, string name) =>
        (T)typeof(TaxiAssistForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;


    private static ComboBox Destinations(TaxiAssistForm form) => Field<ComboBox>(form, "cmbDestination");

    private static string? Chosen(TaxiAssistForm form) => Destinations(form).SelectedItem?.ToString();

    private static string[] Stands(TaxiAssistForm form) =>
        Destinations(form).Items.Cast<object>().Select(i => i.ToString()!.Split(" - ")[0]).Order(StringComparer.Ordinal).ToArray();

    private static void Choose(TaxiAssistForm form, string stand) =>
        Destinations(form).SelectedIndex = Destinations(form).Items.Cast<object>().ToList().FindIndex(i => i.ToString()!.StartsWith(stand));

    private static void Pump(Func<bool> done)
    {
        long until = Environment.TickCount64 + 20000;
        do { Application.DoEvents(); Thread.Sleep(5); } while (!done() && Environment.TickCount64 < until);
        Assert.True(done());
    }

    /// <summary>The window, open off the screen at TEST with its stand list, on a thread of its own.</summary>
    private static void Run(double span, Action<TaxiAssistForm, SimConnectManager, SpeechCapture> body)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                var speech = new SpeechCapture();
                var sim = new SimConnectManager(IntPtr.Zero);
                SetSpan(sim, span);
                using var form = new TaxiAssistForm(new TestField(), speech, new TaxiGuidanceManager(speech), sim, aircraftWingspan: span)
                    { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-32000, -32000), ShowInTaskbar = false };
                form.SetAircraftPosition(Lat(250), Lon(300), 90, "TEST");
                form.Show();
                Pump(() => Destinations(form).Items.Count > 0);
                Field<ComboBox>(form, "cmbDestType").SelectedIndex = 1;
                body(form, sim, speech);
            }
            catch (Exception ex) { failed = ex; }
            finally { SynchronizationContext.SetSynchronizationContext(null); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(60000));
        if (failed != null) throw new Xunit.Sdk.XunitException(failed.ToString());
    }

    private sealed class TestField : IAirportDataProvider
    {
        public bool DatabaseExists => true;
        public string DatabaseType => "Fake";
        public string DatabasePath => "";
        public Airport? GetAirport(string icao) => AirportRef();
        public List<Runway> GetRunways(string icao) => Runways();
        public ILSData? GetILSForRunway(string icao, string runwayName) => null;
        public List<ParkingSpot> GetParkingSpots(string icao) => Spots();
        public bool AirportExists(string icao) => true;
        public int GetAirportCount() => 1;
        public int GetRunwayCount() => 4;
        public int GetParkingSpotCount() => 3;
        public HashSet<string> GetAllAirportICAOs() => new() { "TEST" };
        public List<string> GetNearbyAirportICAOs(double lat, double lon, double nm) => new();
        public List<TaxiPath> GetTaxiPaths(string icao) => Paths();
        public List<StartPosition> GetRunwayStarts(string icao) => Starts();
    }
}
