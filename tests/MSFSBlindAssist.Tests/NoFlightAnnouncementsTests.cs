using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using static MSFSBlindAssist.Tests.GroundTrafficHarness;

namespace MSFSBlindAssist.Tests;

/// <summary>[SIM-22]: what BA says by itself about the flight, on a timer or from the position, is not said at the main
/// menu or on the world map, where the position is no flight's ("Over INDIAN OCEAN, nearest land 705 kilometers northeast",
/// twice, 2026-12-24), and starts afresh in the next flight.</summary>
public class NoFlightAnnouncementsTests
{
    private const double MainMenu = 32, Cockpit = 2;
    private const double Asphalt = 4, Grass = 1;

    [Fact]
    public void Ground_traffic_is_not_called_without_a_flight()
    {
        var h = new GroundTrafficHarness { Context = RouteContext(East(1000), null, departure: false) };
        h.Sim.Position = Own(0, 6);
        h.Sim.Traffic.Add(Ac(1, 60, 0, 0, "British Airways", "BAW1"));
        h.Sim.FlightRunning = false;

        h.Tick(6);
        Assert.Empty(h.Said.All);
        Assert.Equal(0, h.Sim.SweepsRequested);

        h.Sim.FlightRunning = true;
        h.Tick(3);
        Assert.Contains(h.Said.All, m => m.StartsWith("Stop,"));
    }

    [Fact]
    public void The_surface_is_not_called_without_a_flight_and_begins_silently_in_the_next()
    {
        var sim = new SimConnectManager(IntPtr.Zero);
        var speech = new SpeechCapture();
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);   // spoken at once, not through the test runner's queue
        using var monitor = new AirportSurroundingsMonitor(speech, sim, () => null, new SurroundingsCatalogCache()) { SurfaceCalloutsEnabled = true };
        double north = 0;
        void Taxi(double surface, int polls = 4)
        {
            for (int i = 0; i < polls; i++)
            {
                north += 15;
                Raise(sim, new SimConnectManager.AircraftPosition
                    { Latitude = 47.26 + north / 111_195, Longitude = 11.34, GroundSpeedKnots = 15, SimOnGround = 1, SurfaceType = surface, SurfaceInfoValid = 1 });
            }
        }

        try
        {
            Taxi(Asphalt);
            Camera(sim, MainMenu);
            Taxi(Grass);
            Assert.Empty(speech.All);

            Camera(sim, Cockpit);
            Taxi(Grass);
            Assert.Empty(speech.All);   // the next flight's own beginning, no excursion
            Taxi(Asphalt);
            Assert.Equal(new[] { "Back on pavement." }, speech.All);
        }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }

    // MainForm has no test harness: that its timers and position feeds ask first is pinned from the source.
    [Fact]
    public void The_place_on_the_timer_waits_for_a_flight_and_the_key_answers()
    {
        string place = Member(MainForm("Announcers"), "private void AnnounceNearestCity(");
        Assert.Contains("if (!userInitiated && !simConnectManager.FlightRunning) return;", place);
        Assert.Contains("AnnounceNearestCity(userInitiated: false)", Member(MainForm("Announcers"), "private void NearestCityAnnouncementTimer_Tick("));
    }

    [Fact]
    public void The_weather_on_the_timer_waits_for_a_flight_and_starts_it_afresh()
    {
        string source = MainForm("Announcers");
        string tick = Member(source, "private void WeatherAnnouncementTimer_Tick(");
        int gate = tick.IndexOf("if (!simConnectManager.FlightRunning)", StringComparison.Ordinal);
        Assert.InRange(gate, 0, tick.IndexOf("CheckAmbientWeatherChanges(", StringComparison.Ordinal));
        Assert.Contains("ResetWeatherBaselines();", tick);
        Assert.Contains("ResetWeatherBaselines();", MainForm("AircraftSwitch"));   // as a connection does

        // What was said near the aircraft is forgotten as the flight is left, not whenever "Sim" stops for a moment.
        Assert.DoesNotContain("ResetWeatherAlerts();", tick);
        Assert.Contains("ResetWeatherAlerts();", Member(source, "private void OnFlightLeft("));
        Assert.Contains("ResetWeatherAlerts();", MainForm("AircraftSwitch"));

        // An answer that arrives after the flight was left says nothing either.
        foreach (string member in new[] { "private void AnnounceAmbientChanges(", "private async Task CheckWeatherProximityAsync(", "private async Task CheckRouteAdvisoriesAsync(" })
            Assert.Contains("!simConnectManager.FlightRunning", Member(source, member));
    }

    [Fact]
    public void Altitude_and_ground_speed_callouts_wait_for_a_flight_and_start_it_silently()
    {
        string source = MainForm("Announcers");
        Assert.Matches(@"if \(!simConnectManager\.FlightRunning\) altitudeCalloutAnnouncer\.ResetBaseline\(\);[^\n]*\n\s*else altitudeCalloutAnnouncer\.ProcessAltitude\(", source);
        Assert.Matches(@"if \(!simConnectManager\.FlightRunning\) groundSpeedAnnouncer\.ResetBaseline\(\);[^\n]*\n\s*else groundSpeedAnnouncer\.ProcessGroundSpeed\(", source);
    }

    [Fact]
    public void The_automatic_gear_and_autopilot_calls_wait_for_a_flight()
    {
        string source = MainForm("UniversalAutomation");
        Assert.Contains("if (!universalAutomation.AnyEnabled || !simConnectManager.FlightRunning)", source);
        Assert.Contains("if (!simConnectManager.FlightRunning) return;", Member(source, "private void OnUniversalAircraftPosition("));
    }

    // "Airborne", heard as an aircraft was chosen on Free Flight's page (2026-12-24). Every consumer of the change sits behind
    // the gate: the definitions, hand fly's hand-over, the landing rate, the go-around check, the landing exit.
    [Fact]
    public void The_ground_state_is_taken_from_a_flight_only()
    {
        string source = MainForm("Announcers");
        string update = Member(source, "private void OnSimVarUpdated(");
        int gate = update.IndexOf("!_groundStateGate.Accept(", StringComparison.Ordinal);
        Assert.InRange(gate, 0, update.IndexOf("HandleSpecialAnnouncements(e)", StringComparison.Ordinal));
        Assert.InRange(gate, 0, update.IndexOf("currentAircraft.ProcessSimVarUpdate(", StringComparison.Ordinal));
        Assert.Matches(@"simConnectManager\.CheckFlightLeft\(\);\s+BeginFlightGroundState\(\);", Member(source, "private void ProcessEventBatch("));
        // The state a flight begins with is no landing, but guidance left over follows it (GroundStateChangeTests).
        Assert.Contains("var change = new GroundStateChange(onGround, _lastOnGround, _flightBegins);", source);
        Assert.Contains("if (change.NowOnGround && visualGuidanceManager.IsActive)", source);
        Assert.Contains("if (change.ChecksExitGuidance && taxiGuidanceManager.IsLandingExitGuidance)", source);
        Assert.Matches(@"if \(change\.NowAirborne\s+&& SettingsManager\.Current\.HandFlyAutoActivateOnTakeoff", source);
        Assert.Contains("_groundStateGate.Reset();", MainForm("AircraftSwitch"));
    }

    // Taxi, landing exit and docking guidance, with the hand-overs between them: a position of a load is nobody's.
    [Fact]
    public void Ground_guidance_takes_its_positions_from_a_flight_only()
    {
        string update = MainForm("Announcers");
        int gate = update.IndexOf("&& GuidanceHeld(framePos))", StringComparison.Ordinal);
        Assert.True(gate > 0);
        foreach (string fed in new[] { "taxiGuidanceManager.UpdatePosition(", "dockingGuidanceManager.UpdatePosition(",
                     "flareAssistManager.YieldIfTaxiGuidanceTookOver();" })
            Assert.InRange(update.IndexOf(fed, StringComparison.Ordinal), gate, int.MaxValue);
    }

    // The First Officer's flight phases and automatic flaps, gear and belts follow the polled position.
    [Fact]
    public void The_first_officer_does_not_follow_the_menus_aircraft() =>
        Assert.Matches(@"OnAircraftPositionReceived\(object\? sender, SimConnectManager\.AircraftPosition pos\)\s*\{[^}]*if \(!_simConnect\.FlightRunning\) return;",
            Source("Forms", "FirstOfficer", "FirstOfficerForm.cs"));

    // Their memory search gives up after two minutes and says "unavailable".
    [Theory]
    [InlineData("Pfd")]
    [InlineData("Fma")]
    [InlineData("NavDisplay")]
    [InlineData("EngineDisplay")]
    public void The_pmdg_737s_displays_wait_silently_without_a_flight(string display) =>
        Assert.Contains("_sim.IsConnected && _sim.FlightRunning", Source("Services", "PMDG", $"Pmdg737{display}Environment.cs"));

    // Not through reflection, which runs the static constructor and with it needs the simulator's own SimConnect.dll.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_simState")]
    private static extern ref SimStateTracker State(SimConnectManager sim);

    private static void Camera(SimConnectManager sim, double state) => State(sim).OnCameraState(state);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = nameof(SimConnectManager.AircraftPositionReceived))]
    private static extern ref EventHandler<SimConnectManager.AircraftPosition>? Received(SimConnectManager sim);

    private static void Raise(SimConnectManager sim, SimConnectManager.AircraftPosition position) => Received(sim)!(sim, position);

    private static string MainForm(string part) => Source($"MainForm.{part}.cs");

    private static string Source(params string[] path) =>
        File.ReadAllText(Path.Combine(path.Prepend("MSFSBlindAssist").Prepend(ClaudeContextBudgetTests.RepoRoot()).ToArray()));

    private static string Member(string text, string declaration)
    {
        int start = text.IndexOf(declaration, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{declaration} not found");
        var next = Regex.Match(text[(start + 1)..], @"\n    (private|public|internal|protected) ");
        return next.Success ? text.Substring(start, next.Index + 1) : text[start..];
    }
}
