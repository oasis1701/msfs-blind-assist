using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The APU system page on 2.0.0 (plan v2-05 Task 6): the generator's box while the APU runs, the bleed pressure, the fuel used, the N and
// EGT dials, then the generator's supply mark and the bleed valve. Fixtures: v2_sd_apu_apu (APU running, its bleed on), _switched (APU
// bleed off), _engines and _eng1_only (APU off). The expected lines were checked against each capture (task 6 report).
[Collection("A350SdSymbolsState")]
public class A350SdApuPageTests
{
    private static IReadOnlyList<string> Apu(string fixture) => A350SdEngPageTests.Body(fixture, 9);

    [Theory]
    [InlineData("apu_apu")]
    [InlineData("apu_switched")]
    [InlineData("apu_engines")]
    [InlineData("apu_eng1_only")]
    [InlineData("apu_eng2_only")]
    public void No_value_reads_bare(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 9, "APU page");

    [Fact]
    public void The_apu_running_reads_whole()
    {
        Assert.Equal(new[]
        {
            "AVAIL, green", "APU generator load: 84 %, green", "APU generator voltage: 232 V, green",
            "APU generator frequency: 401 HZ, green", "APU bleed pressure: 44 PSI, green", "APU fuel used: 20 KG, green",
            "APU N: 102 %, green", "APU EGT: 505 °C, green",
            "APU generator supply: supplying, green", "APU bleed valve: open, green",
        }, Apu("apu_apu"));
    }

    [Fact]
    public void The_apu_off_reads_whole()
    {
        var off = new[]
        {
            "APU bleed pressure: 0 PSI, green", "APU fuel used: 0 KG, green", "APU N: 0 %, green", "APU EGT: 0 °C, green",
            "APU generator supply: not supplying, white", "APU bleed valve: closed, green",
        };
        Assert.Equal(off, Apu("apu_engines"));
        Assert.Equal(off, Apu("apu_eng1_only"));
        Assert.Equal(off, Apu("apu_eng2_only"));
    }

    // Pairs: the bleed valve (643, 364, on its upright duct) v2_sd_apu_apu / _switched (APU bleed off: its bar upright, then flat; the
    // words 1.2.8's "APU bleed valve: open, green" and "closed, green"); the generator's supply mark (a 21 px mark at 201, 327 over the
    // generator's box) v2_sd_apu_apu / _engines (green with the APU generator on line, white with the APU off; 1.2.8's "APU generator
    // supply: supplying, green", and its "not supplying" for a source drawn white).
    [Fact]
    public void The_bleed_valve_and_the_generators_supply_read_both_states()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var switched = Apu("apu_switched");
        Assert.Contains("APU bleed valve: closed, green", switched);
        Assert.Contains("APU generator supply: supplying, green", switched);
        Assert.Contains("APU bleed pressure: 0 PSI, green", switched);
        Assert.Contains("APU generator load: 53 %, green", switched);
        Assert.Contains("APU EGT: 390 °C, green", switched);
        Assert.Empty(unread.Seen);
    }

    // No APU fixture draws a decimal: the lines are the same whatever the culture, as every other page's.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Apu("apu_apu");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Apu("apu_apu"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
