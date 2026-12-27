using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services.Gsx;
using MSFSBlindAssist.Services.Gsx.Remote;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// A stand's stop function is found through the .ini section its stop position came from: the letter alone names two groups
/// ("[e parking 200]" and "[gate e 200]" are both concourse E).
/// </summary>
public class GsxParkingGroupTests
{
    private static string Source(params string[] path) => File.ReadAllText(Path.Combine([ClaudeContextBudgetTests.RepoRoot(), .. path]));

    private const string Pos = "this_parking_pos = 1.0 2.0 90.0\nparkingsystem_stopposition = 1.0001 2.0 90.0";

    private static GsxGate Gate(string header) => Assert.Single(GsxProfileParser.ParseLines(($"[{header}]\n" + Pos).Split('\n')));

    [Theory]
    [InlineData("gate e 4a", "GATE_E")]
    [InlineData("e parking 200", "E_PARKING")]
    [InlineData("ne parking 7", "NE_PARKING")]
    [InlineData("parking 12", "PARKING")]
    [InlineData("gate p 12", "GATE_P")]
    [InlineData("gate 209", "GATE")]
    [InlineData("dock 3", "DOCK")]
    [InlineData("none 5", "0")]              // GSX's manual: stands without a name are group 0
    public void The_section_header_names_the_profile_s_group(string header, string group)
        => Assert.Equal(group, Gate(header).ParkingGroup);

    [Fact]
    public void The_group_reaches_the_stand_on_the_file_path_and_on_the_remote_api_path()
    {
        GsxGate gate = Gate("e parking 200");
        Assert.Equal("E_PARKING", GsxGateMapper.ToParkingSpot(gate, "WSSS").GsxParkingGroup);

        var api = new ParkingSpot { Name = "E", Number = 200, Latitude = gate.Latitude, Longitude = gate.Longitude, Heading = 90 };
        Assert.Equal("E_PARKING", Assert.Single(GsxStopPositionJoiner.Join([api], [gate])).GsxParkingGroup);
    }

    [Fact]
    public void The_taxi_planner_asks_with_the_group_the_letter_and_the_stop_table()
        => Assert.Contains("_stopOffsetResolver.Resolve(icao, spot.GsxParkingGroup, spot.Name, spot.Number, spot.Suffix, acId, spot.GsxStopTable)",
            Source("MSFSBlindAssist", "Forms", "TaxiAssistForm.cs"));
}
