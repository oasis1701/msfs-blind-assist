using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The touchscreen items the C680 First Officer sets without the touchscreen ([FOC-4]): the sim writes in
/// <see cref="C680Commands"/> and the avionics settings sent over the MFD view (<see cref="C680AvionicsSettings"/>).
/// </summary>
public class C680AvionicsSettingsTests
{
    [Theory]
    [InlineData(0, "Auto")]
    [InlineData(1, "TAOnly")]
    [InlineData(2, "Standby")]
    public void The_traffic_mode_is_the_touchscreens_own_setting(double value, string mode)
        => Assert.Equal(new (string, object)[] { ("trafficOperatingMode", mode) }, C680AvionicsSettings.For(C680AvionicsSettings.TrafficModeKey, value));

    [Fact]
    public void Radar_off_switches_the_radar_off_and_leaves_the_panes_alone()
        => Assert.Equal(new (string, object)[] { ("wxrActive", false) }, C680AvionicsSettings.For(C680AvionicsSettings.RadarKey, 0));

    [Theory]
    [InlineData(1, "Standby")]
    [InlineData(2, "Weather")]
    public void Radar_standby_and_weather_switch_it_on_and_set_every_pane(double value, string mode)
    {
        var settings = C680AvionicsSettings.For(C680AvionicsSettings.RadarKey, value);
        Assert.Equal(("wxrActive", (object)true), settings[0]);
        Assert.Equal(Enumerable.Range(1, C680AvionicsSettings.RadarPanes).Select(p => ($"wxrOperatingMode_{p}", (object)mode)), settings.Skip(1));
    }

    [Fact]
    public void A_value_out_of_range_or_another_key_sends_nothing()
    {
        Assert.Empty(C680AvionicsSettings.For(C680AvionicsSettings.RadarKey, 3));
        Assert.Empty(C680AvionicsSettings.For(C680AvionicsSettings.TrafficModeKey, -1));
        Assert.Empty(C680AvionicsSettings.For("C680_GEAR", 1));
    }

    [Fact]
    public void The_script_sends_each_setting_as_a_sync_on_the_avionics_bus_whatever_the_culture()
    {
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            string js = C680AvionicsSettings.Script(C680AvionicsSettings.For(C680AvionicsSettings.RadarKey, 2), 1_796_812_390_680);
            Assert.Contains("RegisterGenericDataListener", js);
            Assert.Contains("'wt.eb.evt'", js);
            Assert.Contains("\"topic\":\"usersetting_sync_wxrActive\",\"data\":{\"value\":true,\"syncTime\":1796812390680}", js);
            Assert.Contains("\"topic\":\"usersetting_sync_wxrOperatingMode_4\",\"data\":{\"value\":\"Weather\"", js);
        }
        finally { CultureInfo.CurrentCulture = prior; }
    }

    [Fact]
    public void The_script_sets_the_avionics_own_settings_before_it_falls_back_to_the_bus()
    {
        // MSFS 2024 ignores the bus message: "Radar: WX" was said with the radar in standby (2026-12-29).
        string js = C680AvionicsSettings.Script(C680AvionicsSettings.For(C680AvionicsSettings.RadarKey, 2), 1);
        Assert.Contains("\"wxrActive\":true", js);
        Assert.Contains("\"wxrOperatingMode_4\":\"Weather\"", js);
        Assert.InRange(js.IndexOf("WeatherRadarUserSettings.getMasterManager", StringComparison.Ordinal), 0, js.IndexOf("RegisterGenericDataListener", StringComparison.Ordinal));
        Assert.Contains("TrafficUserSettings.getManager", js);
        Assert.Contains("'refused'", js);
    }

    [Fact]
    public async Task A_setting_the_avionics_refuse_is_not_reported_as_sent()
        => Assert.False(await C680AvionicsSettings.SendAndConfirmAsync(_ => Task.FromResult("refused"), "x", _ => Task.CompletedTask));

    [Theory]
    [InlineData("C680_FO_XPDR_MODE", 1, "1 (>A:TRANSPONDER STATE:1, number)")]
    [InlineData("C680_FO_XPDR_MODE", 4, "4 (>A:TRANSPONDER STATE:1, number)")]
    [InlineData("C680_FO_NAV_LIGHTS", 1, "1 (>K:NAV_LIGHTS_SET)")]
    [InlineData("C680_FO_NAV_LIGHTS", 0, "0 (>K:NAV_LIGHTS_SET)")]
    public void The_transponder_mode_and_nav_lights_are_the_same_write_on_both_simulators(string key, double value, string code)
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
            Assert.Equal(new[] { new C680Command(code) }, C680Commands.For(key, value, sim));
    }

    [Fact]
    public void The_first_officers_write_rows_are_on_no_panel_and_never_read()
    {
        var def = new SkywardC680Definition();
        var vars = def.GetVariables();
        var onPanels = def.GetPanelDisplayVariables().Values.SelectMany(k => k).ToHashSet();
        foreach (string key in SkywardC680Definition.FirstOfficerWriteKeys)
        {
            Assert.Equal(UpdateFrequency.Never, vars[key].UpdateFrequency);
            Assert.DoesNotContain(key, onPanels);
        }
    }
}
