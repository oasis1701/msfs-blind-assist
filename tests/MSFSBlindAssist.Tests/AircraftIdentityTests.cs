using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>[SIM-23]: another aircraft loaded in the running sim is taken (its wing span judges the stands, its type
/// docking's door), a repeated answer is not.</summary>
public class AircraftIdentityTests
{
    private const string A350 = "A350-900 (Default Cabin)";

    [Theory]
    [InlineData(A350, "A350-900", 212.4, false)]              // the same answer again
    [InlineData(" " + A350 + " ", "A350-900", 212.43, false)] // as read, before trimming; a rounding
    [InlineData("XCub Asobo", "ATCCOM.AC_MODEL_CC19.0.text", 34.3, true)]
    [InlineData("A350-900 (ULR)", "A350-900", 212.4, true)]
    [InlineData(A350, "A350-900", 209, true)]
    [InlineData(A350, "A35K", 212.4, true)]
    [InlineData("", "A35K", 0, false)]                        // mid-load: no title, no aircraft
    [InlineData(null, "", 0, false)]
    public void Another_aircraft_is_told_by_title_model_or_span(string? title, string model, double span, bool another) =>
        Assert.Equal(another, SimConnectManager.IsAnotherAircraft(A350, "A350-900", 212.4, title, model, span));

    [Theory]
    [InlineData(true, A350, "A359", true)]
    [InlineData(true, A350, "", true)]                        // the type is read a moment after the title
    [InlineData(true, "Qatar Airways A7-ALA", "A359", true)]  // a livery's title need not name the type
    [InlineData(true, "Qatar Airways A7-ANA", "A35K", true)]
    [InlineData(true, "XCub Asobo", "CC19", false)]
    [InlineData(true, "Airbus A330-300", "A333", false)]
    [InlineData(false, A350, "A359", false)]
    [InlineData(true, "", "", false)]
    public void The_a350s_own_alarms_belong_to_a_flight_in_it(bool flight, string title, string icao, bool watched) =>
        Assert.Equal(watched, IniBuildsA350Definition.InA350Flight(true, flight, title, icao));

    [Theory]
    [InlineData("Austrian", "OS1", "OE-LPA", "Connected to A350-900 (Default Cabin) - Austrian OS1")]
    [InlineData("", "", "ASXGS", "Connected to A350-900 (Default Cabin) - ASXGS")]
    [InlineData("Austrian", "", "", "Connected to A350-900 (Default Cabin)")]
    [InlineData("", "", "A320", "Connected to A350-900 (Default Cabin)")]     // a type is no registration
    public void The_status_line_names_the_aircraft_and_its_flight(string airline, string flight, string registration, string line) =>
        Assert.Equal(line, SimConnectManager.ConnectedLine(A350, airline, flight, registration));

    [Fact]
    public void The_last_sessions_a350_is_no_flight_while_the_next_simulator_starts() =>
        Assert.False(IniBuildsA350Definition.InA350Flight(aircraftNamed: false, flightRunning: true, A350, "A359"));
}
