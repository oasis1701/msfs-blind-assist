using System.Text.Json;
using MSFSBlindAssist.Services.Gsx;
using MSFSBlindAssist.Services.Gsx.Remote;

namespace MSFSBlindAssist.Tests;

/// <summary>[DCK-50]: the doors GSX itself stops by, out of its handlerData.aircraft.</summary>
public class GsxRemoteAircraftReaderTests
{
    private static GsxLiveDoors? Read(string json) => GsxRemoteAircraftReader.ReadDoors(JsonDocument.Parse(json).RootElement);

    private static string Door(int index, double x) => FormattableString.Invariant(
        $"{{\"index\":{index},\"name\":\"L{index + 1}\",\"side\":0,\"type\":0,\"x\":{x},\"y\":-2.73}}");

    private static string Aircraft(string preferred, string passenger) =>
        "{\"icaoType\":\"B77W\"," + preferred + "\"exits\":{\"0\":[" + passenger + "],\"1\":[{\"index\":0,\"x\":30.0,\"y\":2.5}]}}";

    // GSX counts from 0. PMDG's 777-300ER at RJAA 18 and YPPH 12 on 2026-12-28: door 2 on the stop, 10.3 m past where door 1 would be.
    [Fact]
    public void The_preferred_door_is_counted_from_zero()
    {
        GsxLiveDoors doors = Read(Aircraft("\"preferredExit\":1,", $"{Door(0, 25.93)},{Door(1, 15.62)},null,{Door(3, -26.89)}"))!.Value;
        Assert.Equal("B77W", doors.Icao);
        Assert.Equal((15.62, 25.93), (doors.Doors.DoorLongitudinalMetres, doors.Doors.ForemostDoorMetres));
        Assert.Equal(DoorSide.Left, doors.Doors.Side);
    }

    [Theory]
    [InlineData("\"preferredExit\":0,")]
    [InlineData("\"preferredExit\":2,")]      // the null: no such door
    [InlineData("\"preferredExit\":null,")]
    [InlineData("")]
    public void Else_it_is_the_first_door(string preferred)
        => Assert.Equal(25.93, Read(Aircraft(preferred, $"{Door(0, 25.93)},{Door(1, 15.62)},null"))!.Value.Doors.DoorLongitudinalMetres);

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"icaoType\":null,\"exits\":{\"0\":[{\"index\":0,\"x\":1,\"y\":1}]}}")]
    [InlineData("{\"icaoType\":\"C172\",\"exits\":{}}")]
    [InlineData("{\"icaoType\":\"C172\",\"exits\":{\"0\":[null,null]}}")]
    [InlineData("{\"icaoType\":\"C172\",\"exits\":{\"0\":[{\"index\":0,\"x\":\"1\"}]}}")]
    public void Anything_else_is_no_answer(string json) => Assert.Null(Read(json));

    [Fact]
    public void No_aircraft_published_is_no_answer() => Assert.Null(GsxRemoteAircraftReader.ReadDoors(null));
}
