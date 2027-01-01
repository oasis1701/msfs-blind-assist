using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The decoded-weather monitor is BOTH an ActiveSky feature (it reads only the AS HTTP
/// API — no SimConnect fallback) and an announcement feature (it speaks). It may run
/// only when the user has opted into both. Before this gate, enabling ActiveSky purely
/// for accurate output+I wind and radar data also, unavoidably, started the speech.
///
/// Pure static over a local UserSettings — no SettingsManager, no WinForms pump, so no
/// [Collection] needed.
/// </summary>
public class ActiveSkyWeatherMonitorGateTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true,  false, false)]  // AS on, announce off: wind/radar work, speech silent
    [InlineData(false, true,  false)]  // announce on, AS off: monitor has no data source
    [InlineData(true,  true,  true)]
    public void ShouldRun_RequiresBothFlags(bool activeSky, bool autoAnnounce, bool expected)
    {
        var settings = new UserSettings
        {
            ActiveSkyEnabled = activeSky,
            WeatherAutoAnnounceEnabled = autoAnnounce
        };

        Assert.Equal(expected, ActiveSkyWeatherMonitor.ShouldRun(settings));
    }

    [Fact]
    public void ShouldRun_DefaultSettings_IsFalse()
    {
        Assert.False(ActiveSkyWeatherMonitor.ShouldRun(new UserSettings()));
    }

    private static ActiveSkyWeatherMonitor Monitor(Func<bool> flightRuns) =>
        new(new ActiveSkyClient(), new SpeechCapture()) { FlightRuns = flightRuns };

    // Live 2026-12-23: the position's METAR moved with the aircraft, the station's report did not, and it was read every minute.
    // A nearest station that alternates (A, B, A) is remembered station by station.
    [Fact]
    public void A_stations_report_is_said_once_until_its_words_change()
    {
        using var monitor = Monitor(() => true);

        Assert.True(monitor.Take(1, "p1", "OMAB", "OMAB, wind 324"));
        Assert.False(monitor.Take(2, "p2", "OMAB", "OMAB, wind 324"));
        Assert.True(monitor.Take(3, "p3", "OMAH", "OMAH, wind 335"));
        Assert.False(monitor.Take(4, "p4", "OMAB", "OMAB, wind 324"));
        Assert.True(monitor.Take(5, "p5", "OMAB", "OMAB, wind 010"));
        Assert.True(monitor.Take(6, "p6", "OMAB", "OMAB, wind 324"));     // the wind came back: news
        Assert.False(monitor.Take(7, "p7", "OMAH", "OMAH, wind 335"));
    }

    [Fact]
    public void Only_the_last_few_stations_are_remembered()
    {
        using var monitor = Monitor(() => true);
        for (int i = 0; i <= ActiveSkyWeatherMonitor.StationsRemembered; i++)
            Assert.True(monitor.Take(i, "p", "S" + i, "report"));

        Assert.False(monitor.Take(100, "p", "S1", "report"));
        Assert.True(monitor.Take(101, "p", "S0", "report"));
    }

    // A poll in the load already sees the departure's weather: it must still be news in the flight.
    [Fact]
    public void A_report_that_comes_while_no_flight_runs_waits_for_the_flight()
    {
        bool flight = false;
        using var monitor = Monitor(() => flight);

        Assert.False(monitor.RefreshDue(1, "menu", DateTime.UtcNow));      // the first poll is the baseline
        Assert.False(monitor.RefreshDue(2, "departure", DateTime.UtcNow)); // the load
        flight = true;
        Assert.True(monitor.RefreshDue(2, "departure", DateTime.UtcNow));

        flight = false;                                                    // the flight ended while the station was asked for
        Assert.False(monitor.Take(2, "departure", "OMDB", "OMDB, wind 324"));
        flight = true;
        Assert.True(monitor.RefreshDue(2, "departure", DateTime.UtcNow));
        Assert.True(monitor.Take(2, "departure", "OMDB", "OMDB, wind 324"));
        Assert.False(monitor.RefreshDue(2, "departure", DateTime.UtcNow));
    }

    // The menu's own place is no flight's: nothing there, and the next flight begins with a silent baseline.
    [Fact]
    public void Turbulence_is_said_in_a_flight_only_and_the_next_flight_starts_silently()
    {
        bool flight = true;
        using var monitor = Monitor(() => flight);

        Assert.Null(monitor.TurbulenceToSay(10));
        Assert.NotNull(monitor.TurbulenceToSay(60));
        flight = false;
        Assert.Null(monitor.TurbulenceToSay(10));
        Assert.Null(monitor.TurbulenceToSay(80));
        flight = true;
        Assert.Null(monitor.TurbulenceToSay(10));
        Assert.NotNull(monitor.TurbulenceToSay(60));
    }
}
