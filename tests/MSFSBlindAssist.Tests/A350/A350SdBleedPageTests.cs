using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The BLEED system page on 2.0.0 (plan v2-05 Task 6): the packs' temperatures and numbers, the engines' bleed pressures and
// temperatures, then the symbols: the packs' outlet flow, the pack valves, the crossbleed, the APU bleed valve, the wing anti-ice and
// each engine's IP and HP valves. Fixtures: v2_sd_bleed_apu (APU bleed feeding both packs), _switched (APU bleed off, crossbleed OPEN,
// pack 1 off, wing anti-ice on), _engines (both at idle), _eng1_only (engine 2 shut down). Checked against each capture (task 6 report).
[Collection("A350SdSymbolsState")]
public class A350SdBleedPageTests
{
    private static IReadOnlyList<string> Bleed(string fixture) => A350SdEngPageTests.Body(fixture, 5);

    [Theory]
    [InlineData("bleed_apu")]
    [InlineData("bleed_switched")]
    [InlineData("bleed_engines")]
    [InlineData("bleed_eng1_only")]
    [InlineData("bleed_eng2_only")]
    public void No_value_reads_bare(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 5, "Bleed page");

    [Fact]
    public void The_apu_feeding_both_packs_reads_whole()
    {
        Assert.Equal(new[]
        {
            "MIX AIR, white",
            "Pack 1 outlet temperature: 12 °C, green", "Pack 2 outlet temperature: 6 °C, green", "Pack 1, green", "Pack 2, green",
            "Pack 1 compressor outlet temperature: 199 °C, green", "Pack 2 compressor outlet temperature: 199 °C, green",
            "Engine 1 bleed pressure: 44 PSI, green", "Engine 2 bleed pressure: 44 PSI, green",
            "Engine 1 bleed temperature: 0 °C, green", "Engine 2 bleed temperature: 0 °C, green",
            "APU, white", "IP, white", "IP, white", "Engine 1, amber", "Engine 2, amber", "HP, white", "HP, white",
            "Pack 1 outlet: flow, green", "Pack 2 outlet: flow, green", "Pack 1 valve: open, green", "Pack 2 valve: open, green",
            "Crossbleed valve: open, green", "APU bleed valve: open, green",
            "Ram air valve: closed, green",
            "Engine 1 IP valve: closed, amber", "Engine 1 HP valve: closed, amber",
            "Engine 2 IP valve: closed, amber", "Engine 2 HP valve: closed, amber",
        }, Bleed("bleed_apu"));
    }

    [Fact]
    public void The_switched_state_reads_whole()
    {
        Assert.Equal(new[]
        {
            "MIX AIR, white",
            "Pack 1 outlet temperature: 5 °C, green", "Pack 2 outlet temperature: 4 °C, green", "Pack 1, amber", "Pack 2, amber",
            "Pack 2 controllers: 1, green; 2, amber",
            "Pack 1 compressor outlet temperature: 60 °C, green", "Pack 2 compressor outlet temperature: 56 °C, green",
            "WING, amber", "WING, amber", "A-ICE, amber", "A-ICE, amber",
            "Engine 1 bleed pressure: 0 PSI, green", "Engine 2 bleed pressure: 0 PSI, green",
            "Engine 1 bleed temperature: 0 °C, green", "Engine 2 bleed temperature: 0 °C, green",
            "APU, white", "IP, white", "IP, white", "Engine 1, amber", "Engine 2, amber", "HP, white", "HP, white",
            "Pack 1 outlet: no flow", "Pack 2 outlet: no flow", "Pack 1 valve: closed, amber", "Pack 2 valve: closed, amber",
            "Crossbleed valve: open, green", "APU bleed valve: closed, green",
            "Left wing anti-ice: on, amber", "Right wing anti-ice: on, amber",
            "Ram air valve: closed, green",
            "Engine 1 IP valve: closed, amber", "Engine 1 HP valve: closed, amber",
            "Engine 2 IP valve: closed, amber", "Engine 2 HP valve: closed, amber",
        }, Bleed("bleed_switched"));
    }

    // Both engines at idle: their IP and HP valves open (bars upright along their ducts, green; amber across them in bleed_apu), the
    // crossbleed shut (its bar upright, across the horizontal duct: pair bleed_apu / bleed_engines), the APU's valve not drawn.
    [Fact]
    public void Both_engines_bleeding_read_their_valves_open()
    {
        var p = Bleed("bleed_engines");
        foreach (var line in new[]
        {
            "Engine 1 bleed pressure: 52 PSI, green", "Engine 2 bleed temperature: 200 °C, green", "Engine 1, white", "Engine 2, white",
            "Pack 1 outlet: flow, green", "Pack 2 outlet: flow, green", "Pack 1 valve: open, green", "Pack 2 valve: open, green",
            "Crossbleed valve: closed, green",
            "Engine 1 IP valve: open, green", "Engine 1 HP valve: open, green", "Engine 2 IP valve: open, green", "Engine 2 HP valve: open, green",
        })
            Assert.Contains(line, p);
        Assert.DoesNotContain(p, l => l.StartsWith("APU", StringComparison.Ordinal) || l.Contains("anti-ice", StringComparison.Ordinal));
    }

    // Engine 1 only: the two sides apart on one page (pack 2 off for want of bleed: AIR PACK 2 FAULT).
    [Fact]
    public void Engine_1_only_reads_each_side_apart()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var p = Bleed("bleed_eng1_only");
        foreach (var line in new[]
        {
            "Pack 1, green", "Pack 2, amber", "Engine 1 bleed pressure: 52 PSI, green", "Engine 2 bleed pressure: 0 PSI, green",
            "Engine 1, white", "Engine 2, amber",
            "Pack 1 outlet: flow, green", "Pack 2 outlet: no flow", "Pack 1 valve: open, green", "Pack 2 valve: closed, amber",
            "Crossbleed valve: closed, green",
            "Engine 1 IP valve: open, green", "Engine 1 HP valve: open, green",
            "Engine 2 IP valve: closed, amber", "Engine 2 HP valve: closed, amber",
        })
            Assert.Contains(line, p);
        Assert.Empty(unread.Seen);
    }

    // The mirror, v2_sd_bleed_eng2_only (plan v2-05 Task 7, requirement 8): engine 1's side read off at the places Task 6 measured,
    // engine 2's running; no place of engine 1's side was wrong.
    [Fact]
    public void Engine_2_only_reads_each_side_apart()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var p = Bleed("bleed_eng2_only");
        foreach (var line in new[]
        {
            "Pack 1, amber", "Pack 2, green", "Engine 1 bleed pressure: 0 PSI, green", "Engine 2 bleed pressure: 52 PSI, green",
            "Engine 1 bleed temperature: 185 °C, green", "Engine 1, amber", "Engine 2, white",
            "Pack 1 outlet: no flow", "Pack 2 outlet: flow, green", "Pack 1 valve: closed, amber", "Pack 2 valve: open, green",
            "Crossbleed valve: closed, green",
            "Engine 1 IP valve: closed, amber", "Engine 1 HP valve: closed, amber",
            "Engine 2 IP valve: open, green", "Engine 2 HP valve: open, green",
        })
            Assert.Contains(line, p);
        Assert.Empty(unread.Seen);
    }

    // No BLEED fixture draws a decimal: the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Bleed("bleed_switched");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Bleed("bleed_switched"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
