using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.Gsx;
using MSFSBlindAssist.Services.Gsx.Remote;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Profile sections with a stop position and no <c>this_parking_pos</c> (2,308 of 13,374 installed: all of WSSS, most
/// of KMIA and WMKK). The Remote API's stand then has no coordinate to be joined by, so its number and suffix name it and
/// the stop must lie in front of it ([DCK-48]).
/// </summary>
public class GsxStopWithoutParkingPositionTests
{
    private const double Metre = 1 / 111194.93;

    /// <summary>A stand facing north on the equator, <paramref name="east"/> metres along the row.</summary>
    private static ParkingSpot Spot(string letter, int number, string suffix = "", double east = 0, double heading = 0) => new()
    {
        AirportICAO = "WSSS", Name = letter, Number = number, Suffix = suffix, Source = GateSource.Gsx,
        Longitude = 103 + east * Metre, Latitude = 0, Heading = heading,
    };

    /// <summary>A profile section without a parking position, its stop <paramref name="ahead"/> metres in front of the row.</summary>
    private static GsxGate Section(string header, double east = 0, double ahead = 15, double heading = 0)
        => GsxProfileParser.ParseLines(
        [
            $"[{header}]",
            FormattableString.Invariant($"parkingsystem_stopposition = {ahead * Metre:F12} {103 + east * Metre:F12} {heading:F4}"),
        ]).Single();

    private static ParkingSpot Join(ParkingSpot spot, params GsxGate[] sections)
        => GsxStopPositionJoiner.Join([spot], sections)[0];

    [Theory]
    [InlineData("gate c 18", "C", 18, "", "GATE_C")]
    [InlineData("gate c 18 l", "C", 18, "L", "GATE_C")]
    [InlineData("gate c 18", "", 18, "", "GATE_C")]          // GSX often publishes no letter
    [InlineData("gate a 25", "B", 25, "", "GATE_A")]         // KJFK: "Terminal 4 - Concourse B" is [gate a] in the profile
    [InlineData("n parking 310", "", 310, "", "N_PARKING")]
    [InlineData("parking 101c", "", 101, "C", "PARKING")]
    public void The_stop_is_joined_by_what_the_section_is_called(string header, string letter, int number, string suffix, string group)
    {
        ParkingSpot spot = Join(Spot(letter, number, suffix), Section(header), Section("gate c 19", 45));
        Assert.Equal(15.0, spot.StopLatitude!.Value / Metre, 0.01);
        Assert.Equal((group, false), (spot.GsxParkingGroup, spot.GsxStopUnknown));
        Assert.Equal((0.0, 103.0), (spot.Latitude, spot.Longitude));
    }

    [Theory]
    [InlineData("gate c 18", "C", 19, "")]
    [InlineData("gate c 18 r", "C", 18, "L")]
    public void Another_stand_s_stop_is_never_taken(string header, string letter, int number, string suffix)
    {
        ParkingSpot spot = Join(Spot(letter, number, suffix), Section(header));
        Assert.Equal((null, false), (spot.StopLatitude, spot.GsxStopUnknown));
    }

    // The profile has a stop for this stand, or may have: it is not used, and docking says that it is unknown.
    [Theory]
    [InlineData("gate c 18", 0, 80, 0)]       // too far ahead
    [InlineData("gate c 18", 20, 15, 0)]      // too far to the side
    [InlineData("gate c 18", 0, -30, 0)]      // behind the stand
    [InlineData("gate c 18", 0, 15, 90)]      // across the stand
    public void A_stop_that_does_not_fit_the_stand_is_unknown(string header, double east, double ahead, double heading)
    {
        ParkingSpot spot = Join(Spot("C", 18), Section(header, east, ahead, heading));
        Assert.Equal((null, true), (spot.StopLatitude, spot.GsxStopUnknown));
    }

    [Fact]
    public void A_stop_of_another_concourse_says_nothing_about_this_stand()
        => Assert.False(Join(Spot("C", 18), Section("gate d 18", 900)).GsxStopUnknown);

    [Fact]
    public void Two_sections_for_one_stand_are_unknown()
        => Assert.Equal((null, true), Join(Spot("", 18), Section("gate 18"), Section("parking 18", 3)) is var s ? (s.StopLatitude, s.GsxStopUnknown) : default);

    [Fact]
    public void One_section_for_two_stands_is_unknown_at_both()
    {
        var joined = GsxStopPositionJoiner.Join([Spot("", 18), Spot("", 18, east: 8)], [Section("gate 18", 4)]);
        Assert.All(joined, s => Assert.Equal((null, true), (s.StopLatitude, s.GsxStopUnknown)));
    }

    // Unnumbered stands have nothing to be told apart by.
    [Fact]
    public void An_unnumbered_stand_is_never_joined_by_name()
        => Assert.Equal((null, true), Join(Spot("", 0), Section("ramp 0")) is var s ? (s.StopLatitude, s.GsxStopUnknown) : default);

    [Fact]
    public void Two_sections_at_the_same_parking_position_are_unknown()
    {
        GsxGate Copy(double stop) => new() { HasParkingPos = true, Longitude = 103, Number = 18, StopLatitude = stop * Metre, StopLongitude = 103, StopHeading = 0 };
        Assert.Equal((null, true), Join(Spot("", 18), Copy(10), Copy(20)) is var s ? (s.StopLatitude, s.GsxStopUnknown) : default);
    }

    [Fact]
    public void A_stand_whose_stop_is_unknown_is_docked_on_its_parking_position_and_said()
    {
        ParkingSpot spot = Spot("C", 18);
        spot.GsxStopUnknown = true;
        DockingStop stop = DockingStopResolver.Resolve(spot, GsxOffset.Zero, 24.2);
        Assert.Equal((spot.Latitude, spot.Longitude, true), (stop.Latitude, stop.Longitude, stop.OffsetUnknown));
    }
}
