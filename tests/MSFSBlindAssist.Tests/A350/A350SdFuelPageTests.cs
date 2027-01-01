using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The FUEL system page on 2.0.0 (plan v2-05 Task 7): FOB plus fuel used minus block, the fuel used, the engines' numbers coloured as the
// engine, the tanks and their temperatures, the fuel flow, then the engines' LP valves, crossfeed A, the left main pump and the centre left
// pump. Fixtures: v2_sd_fuel_apu, _switched (the left main pump off, crossfeed A open, the bus tie off), _engines, _eng1_only, _eng2_only.
// Checked against each capture's drawn texts and shapes (task 7 report).
[Collection("A350SdSymbolsState")]
public class A350SdFuelPageTests
{
    private static IReadOnlyList<string> Fuel(string fixture) => A350SdEngPageTests.Body(fixture, 8);

    [Theory]
    [InlineData("fuel_apu")]
    [InlineData("fuel_switched")]
    [InlineData("fuel_engines")]
    [InlineData("fuel_eng1_only")]
    [InlineData("fuel_eng2_only")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 8, "Fuel page");

    [Fact]
    public void Engines_off_read_whole()
    {
        Assert.Equal(new[]
        {
            "FOB plus fuel used minus block: XX KG, amber",
            "Engine 1 fuel used: 0 KG, green", "Total fuel used: 0 KG, green", "Engine 2 fuel used: 0 KG, green",
            "Engine 1, amber", "Engine 2, amber", "APU, white",
            "Left tank: 5940 KG, green", "Center tank: 100 KG, green", "Right tank: 5960 KG, green",
            "Left tank temperature: 3 °C, green", "Right tank temperature: 3 °C, green",
            "All engines fuel flow: XX KG/MIN, amber",
            "Engine 1 LP valve: closed, amber", "Engine 2 LP valve: closed, amber", "Crossfeed A valve: closed, green",
            "Crossfeed B valve: closed, green",
            "Left main pump: running, green",
            "Left standby pump: running, green", "Center left pump: standby, green",
            "Center right pump: standby, green", "Right main pump: running, green", "Right standby pump: running, green",
        }, Fuel("fuel_apu"));
    }

    [Fact]
    public void Both_engines_running_read_whole()
    {
        Assert.Equal(new[]
        {
            "FOB plus fuel used minus block: 0 KG, green",
            "Engine 1 fuel used: 150 KG, green", "Total fuel used: 300 KG, green", "Engine 2 fuel used: 150 KG, green",
            "Engine 1, white", "Engine 2, white",
            "Left tank: 5760 KG, green", "Center tank: 100 KG, green", "Right tank: 5800 KG, green",
            "Left tank temperature: 3 °C, green", "Right tank temperature: 3 °C, green",
            "All engines fuel flow: 30 KG/MIN, green",
            "Engine 1 LP valve: open, green", "Engine 2 LP valve: open, green", "Crossfeed A valve: closed, green",
            "Crossfeed B valve: closed, green",
            "Left main pump: running, green",
            "Left standby pump: running, green", "Center left pump: standby, green",
            "Center right pump: standby, green", "Right main pump: running, green", "Right standby pump: running, green",
        }, Fuel("fuel_engines"));
    }

    // Pairs: the LP valves (157, 466 and 664, 466, on their upright lines) amber and across in v2_sd_fuel_apu, green and along in _engines,
    // engine 2's still shut in _eng1_only; both crossfeeds (377, 512 and 445, 484) across its horizontal line in _apu, along it in _switched; the left main
    // pump (132, 609) running in _apu, off in _switched (its switch); the center left pump (309, 609) standby, then off (the bus tie off).
    [Fact]
    public void The_valves_and_pumps_read_both_states()
    {
        using var unread = A350SdSymbols.WatchUnread();
        string Symbols(string f) => string.Join(" | ", Fuel(f).Where(l => l.Contains(" valve: ", StringComparison.Ordinal)
            || l.Contains(" pump: ", StringComparison.Ordinal)));
        Assert.Equal("Engine 1 LP valve: closed, amber | Engine 2 LP valve: closed, amber | Crossfeed A valve: open, green | "
            + "Crossfeed B valve: closed, green | Left main pump: off, amber | Left standby pump: running, green | "
            + "Center left pump: off, amber | Center right pump: standby, green | Right main pump: running, green | Right standby pump: off, amber", Symbols("fuel_switched"));
        Assert.Equal("Engine 1 LP valve: open, green | Engine 2 LP valve: closed, amber | Crossfeed A valve: closed, green | "
            + "Crossfeed B valve: closed, green | Left main pump: running, green | Left standby pump: running, green | "
            + "Center left pump: standby, green | Center right pump: standby, green | Right main pump: running, green | Right standby pump: running, green", Symbols("fuel_eng1_only"));
        Assert.Contains("Engine 1, white", Fuel("fuel_eng1_only"));
        Assert.Contains("Engine 2, amber", Fuel("fuel_eng1_only"));
        Assert.Empty(unread.Seen);
    }

    // v2_sd_fuel_eng2_only's shapes were recorded 272 px below their place and 9 px left of it: put back (A350ShapesPlace, [A350-58]), its
    // valves and pumps read as in every other capture.
    [Fact]
    public void A_capture_whose_shapes_were_moved_reads_whole()
    {
        Assert.Equal(new[]
        {
            "FOB plus fuel used minus block: 10050 KG, green",
            "Engine 1 fuel used: 2700 KG, green", "Total fuel used: 3350 KG, green", "Engine 2 fuel used: 650 KG, green",
            "Engine 1, amber", "Engine 2, white",
            "Left tank: 3240 KG, green", "Center tank: 0 KG, green", "Right tank: 3420 KG, green",
            "Left tank temperature: 4 °C, green", "Right tank temperature: 4 °C, green",
            "All engines fuel flow: 10 KG/MIN, green",
            "Engine 1 LP valve: closed, amber", "Engine 2 LP valve: open, green", "Crossfeed A valve: closed, green",
        }, Fuel("fuel_eng2_only").Take(15));
    }

    // No FUEL fixture draws a decimal: the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Fuel("fuel_engines");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Fuel("fuel_engines"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
