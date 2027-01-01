using System.Text.RegularExpressions;
using MSFSBlindAssist.SimConnect;
using static MSFSBlindAssist.SimConnect.SimConnectManager;

namespace MSFSBlindAssist.Tests;

/// <summary>The weather around the aircraft is measured from a position asked for now, never from
/// LastKnownPosition, which nothing refreshes in a quiet cruise.</summary>
public class FreshAircraftPositionTests
{
    [Fact]
    public async Task The_answer_is_the_simulators_own()
    {
        var position = await FreshAircraftPosition.AskAsync(answer => answer(new AircraftPosition { Latitude = 51.5, Longitude = -0.4 }));
        Assert.Equal(51.5, position!.Value.Latitude);
    }

    [Fact]
    public async Task No_answer_in_time_is_no_position_and_a_late_one_changes_nothing()
    {
        Action<AircraftPosition>? late = null;
        Assert.Null(await FreshAircraftPosition.AskAsync(answer => late = answer, timeoutMs: 20));
        late!(new AircraftPosition { Latitude = 51.5, Longitude = -0.4 });
    }

    [Fact]
    public async Task Nought_nought_is_no_position() =>
        Assert.Null(await FreshAircraftPosition.AskAsync(answer => answer(default)));

    [Fact]
    public async Task Without_a_connection_there_is_none() =>
        Assert.Null(await new SimConnectManager(IntPtr.Zero).GetFreshPositionAsync());

    // MainForm and the radar have no harness: that they ask is pinned from the source.
    [Theory]
    [InlineData("private async Task CheckWeatherProximityAsync(", "MainForm.Announcers.cs")]
    [InlineData("private async Task CheckRouteAdvisoriesAsync(", "MainForm.Announcers.cs")]
    [InlineData("private async Task<(double lat, double lon, int altFt)> GetPositionAsync(", "Forms", "WeatherRadarForm.cs")]
    public void The_weather_around_the_aircraft_asks_first(string member, params string[] file)
    {
        string body = Member(File.ReadAllText(Path.Combine(file.Prepend("MSFSBlindAssist").Prepend(ClaudeContextBudgetTests.RepoRoot()).ToArray())), member);
        int ask = body.IndexOf("GetFreshPositionAsync(", StringComparison.Ordinal);
        Assert.True(ask >= 0, "no fresh position asked for");
        int cached = Regex.Replace(body, "//[^\n]*", m => new string(' ', m.Length)).IndexOf(".LastKnownPosition", StringComparison.Ordinal);
        Assert.True(cached < 0 || cached > ask, "the last known position is read first");
    }

    private static string Member(string text, string declaration)
    {
        int start = text.IndexOf(declaration, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{declaration} not found");
        var next = Regex.Match(text[(start + 1)..], @"\n    (private|public|internal|protected) ");
        return next.Success ? text.Substring(start, next.Index + 1) : text[start..];
    }
}
