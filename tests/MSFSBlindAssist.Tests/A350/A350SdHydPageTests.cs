using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The HYD system page on 2.0.0 (plan v2-05 Task 7): each system's name and pressure, the engines' numbers coloured as the engine, the
// reservoirs' names, then each system's pressure arrow and each engine's green and yellow pump. Fixtures: v2_sd_hyd_apu (engines off:
// every pump LO), _switched (engine 1's green pump switched off, the bus tie off), _engines (both at idle), _eng1_only, _eng2_only (one
// engine at idle). The expected lines were checked against each capture's drawn texts and shapes (task 7 report).
[Collection("A350SdSymbolsState")]
public class A350SdHydPageTests
{
    private static IReadOnlyList<string> Hyd(string fixture) => A350SdEngPageTests.Body(fixture, 2);

    [Theory]
    [InlineData("hyd_apu")]
    [InlineData("hyd_engines")]
    [InlineData("hyd_eng1_only")]
    [InlineData("hyd_eng2_only")]
    [InlineData("hyd_hyd_elec")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 2, "Hyd page");

    // Plan v2-05 Task 8, requirement 8: the green and yellow electric pumps switched on 12 s before (v2_sd_hyd_hyd_elec) drew as in
    // v2_sd_hyd_apu: their small rings white, no pressure (0 PSI), the lines amber. The capture is no "on" draw, so the electric pumps'
    // three draws (white in _apu and _hyd_elec, the left one amber in _switched, neither drawn in _engines) are still not told apart:
    // they read nothing, and the page reads as on APU power (but for the reservoirs, a pixel lower: 66 percent beside 68).
    [Fact]
    public void The_electric_pumps_switched_on_drew_as_on_apu_power() =>
        Assert.Equal(Hyd("hyd_apu").Where(l => !l.Contains("reservoir", StringComparison.Ordinal)), Hyd("hyd_hyd_elec").Where(l => !l.Contains("reservoir", StringComparison.Ordinal)));

    // The switched state draws an amber XX in engine 2's yellow pump's ring and none of its bar (no pair shows that draw: it reads
    // nothing, the XX said with the pump's name), and an XX in the ring under it (at 705, 520: its fire valve, unread the same way, the XX
    // said with the valve's name).
    [Fact]
    public void The_switched_page_has_no_bare_number_and_two_symbols_unread()
    {
        using var unnamed = A350SdPage.WatchUnnamed();
        using var unread = A350SdSymbols.WatchUnread();
        Assert.All(Hyd("hyd_switched"), l => Assert.Null(A350SdPageTests.BareNumber(l)));
        Assert.Empty(unnamed.Seen);
        Assert.Equal(new[] { "HYD Engine 2 yellow pump: a ring with no bar", "HYD Engine 2 yellow fire valve: no valve bar" }, unread.Seen);
    }

    // Engines off on APU power: no pressure, every engine pump LO. The LO drawn in each pump's ring is that pump's state, said in its line
    // (requirement 4), never a loose "LO, amber".
    [Fact]
    public void Engines_off_read_whole()
    {
        Assert.Equal(new[]
        {
            "ELEC, white", "GREEN, amber", "Green system pressure: 0 PSI, amber", "YELLOW, amber", "Yellow system pressure: 0 PSI, amber",
            "PUMPS, white", "Engine 1, amber", "Engine 2, amber",
            "Green system pressure: low, amber", "Yellow system pressure: low, amber",
            "Engine 1 green pump: LO, amber", "Engine 1 yellow pump: LO, amber",
            "Engine 2 green pump: LO, amber", "Engine 2 yellow pump: LO, amber",
            "Engine 1 green fire valve: open, green", "Engine 1 yellow fire valve: open, green", "Engine 2 green fire valve: open, green",
            "Engine 2 yellow fire valve: open, green", "Green reservoir: 70 percent, green, in the green range", "Yellow reservoir: 65 percent, green, in the green range",
        }, Hyd("hyd_apu"));
    }

    [Fact]
    public void The_switched_state_reads_whole()
    {
        Assert.Equal(new[]
        {
            "ELEC, white", "GREEN, amber", "Green system pressure: 0 PSI, amber", "YELLOW, amber", "Yellow system pressure: 0 PSI, amber",
            "PUMPS, white", "Engine 2 yellow pump: XX, amber", "Engine 1, amber", "Engine 2, amber", "Engine 2 yellow fire valve: XX, amber",
            "Green system pressure: low, amber", "Yellow system pressure: low, amber",
            "Engine 1 green pump: off, amber", "Engine 1 yellow pump: LO, amber", "Engine 2 green pump: LO, amber",
            "Engine 1 green fire valve: open, green", "Engine 1 yellow fire valve: open, green", "Engine 2 green fire valve: open, green",
            "Green reservoir: 70 percent, green, in the green range", "Yellow reservoir: 65 percent, green, in the green range",
        }, Hyd("hyd_switched"));
    }

    // Pairs: the pressure arrows (175, 304 and 635, 304) amber at 0 PSI, green at 5000 (v2_sd_hyd_apu / _engines: 1.2.8's "low" and
    // "normal"); each pump LO with the engines off and running with them on, engine 1's green pump switched off in _switched (an amber ring
    // and a short flat bar). One engine running: its two pumps run, the other's are LO.
    [Fact]
    public void The_pumps_and_pressures_read_both_states()
    {
        Assert.Equal(new[]
        {
            "GREEN, white", "Green system pressure: 5000 PSI, green", "YELLOW, white", "Yellow system pressure: 5000 PSI, green",
            "Engine 1, white", "Engine 2, white",
            "Green system pressure: normal, green", "Yellow system pressure: normal, green",
            "Engine 1 green pump: running, green", "Engine 1 yellow pump: running, green",
            "Engine 2 green pump: running, green", "Engine 2 yellow pump: running, green",
            "Engine 1 green fire valve: open, green", "Engine 1 yellow fire valve: open, green", "Engine 2 green fire valve: open, green",
            "Engine 2 yellow fire valve: open, green", "Green reservoir: 70 percent, green, in the green range", "Yellow reservoir: 65 percent, green, in the green range",
        }, Hyd("hyd_engines"));
        string Pumps(string f) => string.Join(" | ", Hyd(f).Where(l => l.Contains(" pump: ", StringComparison.Ordinal)));
        Assert.Equal("Engine 1 green pump: running, green | Engine 1 yellow pump: running, green | Engine 2 green pump: LO, amber | "
            + "Engine 2 yellow pump: LO, amber", Pumps("hyd_eng1_only"));
        Assert.Equal("Engine 1 green pump: LO, amber | Engine 1 yellow pump: LO, amber | Engine 2 green pump: running, green | "
            + "Engine 2 yellow pump: running, green", Pumps("hyd_eng2_only"));
        Assert.Contains("Engine 1, white", Hyd("hyd_eng1_only"));
        Assert.Contains("Engine 2, amber", Hyd("hyd_eng1_only"));
        Assert.Contains("Yellow system pressure: 4900 PSI, green", Hyd("hyd_eng1_only"));
    }

    // No HYD fixture draws a decimal: the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Hyd("hyd_engines");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Hyd("hyd_engines"));
            Assert.Contains("Green system pressure: 5000 PSI, green", Hyd("hyd_engines"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
