using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The CAB PRESS system page on 2.0.0 (plan v2-05 Task 6): the landing elevation, the modes, the three gauges' values (their scale
// numerals marks, never values), the pressurization system, the packs' numbers, then the packs' inlet flow. Fixtures:
// v2_sd_press_apu, _switched (pack 1 off, APU bleed off), _engines, _eng1_only (engine 2 shut down). Checked against each capture
// (task 6 report).
[Collection("A350SdSymbolsState")]
public class A350SdPressPageTests
{
    private static IReadOnlyList<string> Press(string fixture) => A350SdEngPageTests.Body(fixture, 7);

    [Theory]
    [InlineData("press_apu")]
    [InlineData("press_switched")]
    [InlineData("press_engines")]
    [InlineData("press_eng1_only")]
    [InlineData("press_eng2_only")]
    public void No_value_reads_bare(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 7, "Press page");

    private static string[] Values(string cabinAltitude, string packs) => new[]
    {
        "Landing elevation: 0 FT, green", "Cabin altitude mode: AUTO, green", "Cabin vertical speed mode: AUTO, green",
        "Cabin vertical speed: 0 FT/MIN, green", "Delta P: 0.0 PSI, green", $"Cabin altitude: {cabinAltitude} FT, green",
        "Pressurization system: SYS 1, green", $"Pack 1, {packs}", $"Pack 2, {packs}",
    };

    // The two outflow valves and the avionics' extract valve, on the stand: the outflow valves fully open, the extract valve open to the
    // outside with both engines off and shut with one running.
    private static string[] Valves(string extract) => new[]
    {
        "Forward outflow valve: fully open, green", "Aft outflow valve: fully open, green", $"Avionics extract overboard valve: {extract}, green",
    };

    // Pair: v2_sd_press_apu / _switched. Each pack's inlet arrow (18.6 by 47 px about 103, 863 and 688, 863) is drawn green while the pack
    // runs and not drawn, its box empty, while it is off: 1.2.8's "Pack 1 inlet: flow, green", and its "no flow".
    [Fact]
    public void Both_packs_running_and_both_off_read_whole()
    {
        Assert.Equal(Values("-10", "green").Concat(new[] { "Pack 1 inlet: flow, green", "Pack 2 inlet: flow, green" }).Concat(Valves("open")), Press("press_apu"));
        Assert.Equal(Values("30", "amber").Concat(new[] { "Pack 1 inlet: no flow", "Pack 2 inlet: no flow" }).Concat(Valves("open")), Press("press_switched"));
    }

    [Fact]
    public void Engine_1_only_reads_pack_2_without_flow()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var p = Press("press_eng1_only");
        Assert.Contains("Pack 2, amber", p);
        Assert.Contains("Cabin altitude: 0 FT, green", p);
        Assert.Equal(new[] { "Pack 1 inlet: flow, green", "Pack 2 inlet: no flow" }, p.Where(l => l.Contains(" inlet: ", StringComparison.Ordinal)));
        Assert.Equal(Values("-40", "green").Concat(new[] { "Pack 1 inlet: flow, green", "Pack 2 inlet: flow, green" }).Concat(Valves("closed")), Press("press_engines"));
        Assert.Empty(unread.Seen);
    }

    // The mirror, v2_sd_press_eng2_only (plan v2-05 Task 7, requirement 8): pack 1 off on engine 1's side, its inlet's box empty.
    [Fact]
    public void Engine_2_only_reads_pack_1_without_flow()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var p = Press("press_eng2_only");
        Assert.Equal(new[]
        {
            "Landing elevation: 0 FT, green", "Cabin altitude mode: AUTO, green", "Cabin vertical speed mode: AUTO, green",
            "Cabin vertical speed: 0 FT/MIN, green", "Delta P: 0.0 PSI, green", "Cabin altitude: 0 FT, green",
            "Pressurization system: SYS 1, green", "Pack 1, amber", "Pack 2, green",
            "Pack 1 inlet: no flow", "Pack 2 inlet: flow, green",
        }.Concat(Valves("closed")), p);
        Assert.Empty(unread.Seen);
    }

    // DITCHING pressed at the gate (OTHH, 2026-12-25): both outflow valves shut, both packs off.
    [Fact]
    public void Ditching_shuts_the_outflow_valves()
    {
        var p = Press("press_ditching");
        Assert.Contains("Forward outflow valve: closed, green", p);
        Assert.Contains("Aft outflow valve: closed, green", p);
        Assert.Contains("Pack 1 inlet: no flow, amber", p);
    }

    // In flight the valves stand between, holding the cabin.
    [Fact]
    public void In_the_air_the_valves_are_nearly_shut() => Assert.Contains("Forward outflow valve: open 10 percent, green", Press("press_air"));

    // Both selectors at MAN: each target in cyan, the altitude's a figure under the cabin's, the vertical speed's a mark on the scale alone.
    [Theory]
    [InlineData("press_manual", "-1000 FT/MIN", "20")]
    [InlineData("press_manual_scale_end", "2000 FT/MIN or more", "30")]
    public void The_manual_modes_say_their_targets(string fixture, string speed, string open)
    {
        using var unread = A350SdSymbols.WatchUnread();
        var p = Press(fixture);
        Assert.Contains("Cabin altitude mode: MAN, green", p);
        Assert.Contains("Cabin vertical speed mode: MAN, green", p);
        Assert.Contains("Cabin altitude target: 1200 FT, cyan", p);
        Assert.Contains("Pressurization system: MAN, green", p);
        Assert.Contains($"Cabin vertical speed target: {speed}, cyan", p);
        Assert.Contains($"Forward outflow valve: open {open} percent, green", p);
        Assert.Contains($"Aft outflow valve: open {open} percent, green", p);
        Assert.Empty(unread.Seen);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void A_page_with_decimals_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Press("press_apu");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Press("press_apu"));
            Assert.Contains("Delta P: 0.0 PSI, green", Press("press_apu"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
