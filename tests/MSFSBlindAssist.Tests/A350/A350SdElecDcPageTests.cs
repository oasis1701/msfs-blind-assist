using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The ELEC DC system page on 2.0.0 (plan v2-05 Task 7): each battery's and transformer rectifier's name as drawn with its voltage and
// current, the DC buses' and AC feeds' names coloured as their state, then TR 2's feed (the rings over the batteries read nothing: fix round 1). Fixtures:
// v2_sd_eldc_apu, _switched (battery 1 off, the bus tie off), _engines, _gen1a_fault, _eng1_only, _eng2_only. Checked against each
// capture's drawn texts and shapes (task 7 report).
[Collection("A350SdSymbolsState")]
public class A350SdElecDcPageTests
{
    private static IReadOnlyList<string> Dc(string fixture) => A350SdEngPageTests.Body(fixture, 3);

    [Theory]
    [InlineData("eldc_apu")]
    [InlineData("eldc_switched")]
    [InlineData("eldc_engines")]
    [InlineData("eldc_gen1a_fault")]
    [InlineData("eldc_eng1_only")]
    [InlineData("eldc_eng2_only")]
    [InlineData("eldc_ext_avail")]
    [InlineData("eldc_ext_on")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 3, "Elec DC page");

    // On APU power: every battery charging (its current above 0 A), every TR supplying. BAT EMER 2 and BAT 2 are drawn 33 px apart: each is its own line, never "BAT EMER 2
    // BAT 2".
    [Fact]
    public void On_apu_power_reads_whole()
    {
        Assert.Equal(new[]
        {
            "BAT 1, white", "BAT EMER 1, white", "BAT EMER 2, white", "BAT 2, white",
            "BAT 1 voltage: 27 V, green", "BAT EMER 1 voltage: 27 V, green", "BAT EMER 2 voltage: 28 V, green", "BAT 2 voltage: 28 V, green",
            "BAT 1 current: 22 A, green", "BAT EMER 1 current: 16 A, green", "BAT EMER 2 current: 10 A, green", "BAT 2 current: 8 A, green",
            "DC EMER 1, green", "DC EMER 2, green", "DC 1, green", "DC 2, green",
            "TR 1, white", "TR EMER 1, white", "TR EMER 2, white", "TR 2, white",
            "TR 1 voltage: 27 V, green", "TR EMER 1 voltage: 28 V, green", "TR EMER 2 voltage: 29 V, green", "TR 2 voltage: 29 V, green",
            "TR 1 current: 50 A, green", "TR EMER 1 current: 49 A, green", "TR EMER 2 current: 75 A, green", "TR 2 current: 32 A, green",
            "AC 1A, white", "AC EMER 1, white", "AC EMER 2, white", "AC 2A, white",
            "BAT 1: charging, green", "BAT EMER 1: charging, green", "BAT EMER 2: charging, green", "BAT 2: charging, green",
            "TR 1 feed: normal, white", "TR EMER 1 feed: normal, white", "TR EMER 2 feed: normal, white",
            "TR 2 feed: normal, white",
        }, Dc("eldc_apu"));
    }

    // Battery 1 off and the bus tie off: BAT 1 amber with OFF under it and no voltage drawn, the rings over
    // BAT 1 and BAT 2 not drawn (said nothing, as when drawn), DC 2 and AC 2A amber, TR 2 at 0 V amber, its feed amber.
    [Fact]
    public void The_switched_state_reads_whole()
    {
        Assert.Equal(new[]
        {
            "BAT 1, amber", "BAT EMER 1, white", "BAT EMER 2, white", "BAT 2, white",
            "BAT EMER 1 voltage: 28 V, green", "BAT EMER 2 voltage: 28 V, green", "BAT 2 voltage: 28 V, green",
            "BAT 1: OFF, white",
            "BAT EMER 1 current: 10 A, green", "BAT EMER 2 current: 4 A, green", "BAT 2 current: 0 A, green",
            "DC EMER 1, green", "DC EMER 2, green", "DC 1, green", "DC 2, amber",
            "TR 1, white", "TR EMER 1, white", "TR EMER 2, white", "TR 2, white",
            "TR 1 voltage: 27 V, green", "TR EMER 1 voltage: 28 V, green", "TR EMER 2 voltage: 29 V, green", "TR 2 voltage: 0 V, amber",
            "TR 1 current: 36 A, green", "TR EMER 1 current: 35 A, green", "TR EMER 2 current: 62 A, green", "TR 2 current: 0 A, green",
            "AC 1A, white", "AC EMER 1, white", "AC EMER 2, white", "AC 2A, amber",
            "BAT EMER 1: charging, green", "BAT EMER 2: charging, green", "TR 1 feed: normal, white", "TR EMER 1 feed: normal, white",
            "TR EMER 2 feed: normal, white",
            "TR 2 feed: fault, amber",
        }, Dc("eldc_switched"));
    }

    // Ground power on (v2_sd_eldc_ext_on): the DC page draws no external power of its own; BAT EMER 2 at 0 A, the ring over it
    // not drawn, said nothing. _ext_avail draws the same.
    [Fact]
    public void Ground_power_on_reads_whole()
    {
        var expected = new[]
        {
            "BAT 1, white", "BAT EMER 1, white", "BAT EMER 2, white", "BAT 2, white",
            "BAT 1 voltage: 27 V, green", "BAT EMER 1 voltage: 28 V, green", "BAT EMER 2 voltage: 28 V, green", "BAT 2 voltage: 28 V, green",
            "BAT 1 current: 12 A, green", "BAT EMER 1 current: 10 A, green", "BAT EMER 2 current: 0 A, green", "BAT 2 current: 2 A, green",
            "DC EMER 1, green", "DC EMER 2, green", "DC 1, green", "DC 2, green",
            "TR 1, white", "TR EMER 1, white", "TR EMER 2, white", "TR 2, white",
            "TR 1 voltage: 27 V, green", "TR EMER 1 voltage: 28 V, green", "TR EMER 2 voltage: 29 V, green", "TR 2 voltage: 29 V, green",
            "TR 1 current: 39 A, green", "TR EMER 1 current: 44 A, green", "TR EMER 2 current: 70 A, green", "TR 2 current: 25 A, green",
            "AC 1A, white", "AC EMER 1, white", "AC EMER 2, white", "AC 2A, white",
            "BAT 1: charging, green", "BAT EMER 1: charging, green", "BAT 2: charging, green",
            "TR 1 feed: normal, white", "TR EMER 1 feed: normal, white", "TR EMER 2 feed: normal, white", "TR 2 feed: normal, white",
        };
        Assert.Equal(expected, Dc("eldc_ext_on"));
        Assert.Equal(expected, Dc("eldc_ext_avail"));
    }

    // TR 2's feed (708, 861): white in v2_sd_eldc_apu, amber in _switched; the other three alike in every capture but _batteries, amber
    // there. A battery's ring is green while its current is above 0 A, so it charges, and not drawn at 0 A; amber while it feeds
    // (v2_sd_eldc_batteries, 2026-12-25). Each capture's rings are the batteries' whose own current says so.
    [Theory]
    [InlineData("eldc_apu", "normal, white")]
    [InlineData("eldc_switched", "fault, amber")]
    [InlineData("eldc_engines", "normal, white")]
    [InlineData("eldc_gen1a_fault", "normal, white")]
    [InlineData("eldc_eng1_only", "normal, white")]
    [InlineData("eldc_eng2_only", "normal, white")]
    [InlineData("eldc_ext_avail", "normal, white")]
    [InlineData("eldc_ext_on", "normal, white")]
    [InlineData("eldc_batteries", "fault, amber")]
    public void The_feeds_read_and_a_batterys_ring_says_what_its_current_does(string fixture, string tr2)
    {
        using var unread = A350SdSymbols.WatchUnread();
        var lines = Dc(fixture);
        string others = fixture == "eldc_batteries" ? "fault, amber" : "normal, white";
        Assert.Equal(new[] { $"TR 1 feed: {others}", $"TR EMER 1 feed: {others}", $"TR EMER 2 feed: {others}", $"TR 2 feed: {tr2}" },
            lines.Where(l => l.Contains(" feed: ", StringComparison.Ordinal)));
        foreach (var battery in new[] { "BAT 1", "BAT EMER 1", "BAT EMER 2", "BAT 2" })
        {
            var current = lines.FirstOrDefault(l => l.StartsWith(battery + " current: ", StringComparison.Ordinal));
            int amps = current == null ? 0 : int.Parse(current.Split(' ')[^3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            string? ring = amps > 0 ? "charging, green" : amps < 0 ? "discharging, amber" : null;
            Assert.Equal(ring == null ? Array.Empty<string>() : new[] { $"{battery}: {ring}" },
                lines.Where(l => l.StartsWith(battery + ": ", StringComparison.Ordinal) && !l.Contains(": OFF", StringComparison.Ordinal)));
        }
        Assert.Empty(unread.Seen);
    }

    // No ELEC DC fixture draws a decimal: the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Dc("eldc_switched");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Dc("eldc_switched"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
