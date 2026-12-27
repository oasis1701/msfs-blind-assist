using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The ELEC AC system page on 2.0.0 (plan v2-05 Task 7): each bus's two bars named by the bus as drawn and the bar's figure, the
// sources' names as drawn (a generator's number coloured as its state, in the generator's line), each generator's load and voltage and
// the APU generator's, then the AC 2 buses' indicators, TR 2's feed and the sources' line contactors. Fixtures: v2_sd_elac_apu,
// _switched (the bus tie and the galley off), _engines, _gen1a_fault (GEN 1A failed and switched off, engines running), _eng1_only,
// _eng2_only. Checked against each capture's drawn texts and shapes (task 7 report).
[Collection("A350SdSymbolsState")]
public class A350SdElecAcPageTests
{
    private static IReadOnlyList<string> Ac(string fixture) => A350SdEngPageTests.Body(fixture, 4);

    [Theory]
    [InlineData("elac_apu")]
    [InlineData("elac_switched")]
    [InlineData("elac_engines")]
    [InlineData("elac_gen1a_fault")]
    [InlineData("elac_eng1_only")]
    [InlineData("elac_eng2_only")]
    [InlineData("elac_ext_avail")]
    [InlineData("elac_ext_on")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 4, "Elec AC page");

    /// <summary>What every ELEC AC capture draws the same down to the GEN names: the buses' bars, the TRs', RAT's and EXT's names.</summary>
    private static readonly string[] Buses =
    {
        "AC EMER 1 115, green", "AC EMER 2 115, green", "AC EMER 1 230, green", "AC EMER 2 230, green",
        "TR, white", "TR, white", "RAT, white", "EXT 1, white", "EMER 1, white", "EMER 2, white", "EXT 2, white",
        "AC 1 A 115, green", "AC 1 B 115, green", "AC 2 B 115, green", "AC 2 A 115, green",
        "AC 1 A 230, green", "AC 1 B 230, green", "AC 2 B 230, green", "AC 2 A 230, green",
        "TR 1, white", "TR 2, white", "APU GEN, white",
    };

    // On APU power: the APU generator supplying (its ring green), the four engine generators' numbers amber with 0 V, their rings white.
    [Fact]
    public void On_apu_power_reads_whole()
    {
        Assert.Equal(Buses.Concat(new[]
        {
            "GEN, white; 1A, amber", "GEN, white; 1B, amber", "GEN, white; 2B, amber", "GEN, white; 2A, amber",
            "APU generator load: 84 %, green",
            "Generator 1A load: 0 %, green", "Generator 1B load: 0 %, green", "Generator 2B load: 0 %, green", "Generator 2A load: 0 %, green",
            "APU generator voltage: 232 V, green",
            "Generator 1A voltage: 0 V, amber", "Generator 1B voltage: 0 V, amber", "Generator 2B voltage: 0 V, amber",
            "Generator 2A voltage: 0 V, amber",
            "APU generator frequency: 401 HZ, green",
            "EXT 1: not supplying, white",
            "EXT 2: not supplying, white",
            
            "AC EMER 1 transformer: powered, green", "AC EMER 2 transformer: powered, green", "ATU 1A: powered, green", "ATU 1B: powered, green",
            "ATU 2B: powered, green", "ATU 2A: powered, green", "TR EMER 1 feed: normal, white", "TR EMER 2 feed: normal, white",
            "TR 1 feed: normal, white", "TR 2 feed: normal, white",
            "APU GEN: supplying, green",
            "GEN 1A: not supplying, white", "GEN 1B: not supplying, white", "GEN 2B: not supplying, white", "GEN 2A: not supplying, white",
        }), Ac("elac_apu"));
    }

    // Ground power connected and available but neither EXT key pressed (v2_sd_elac_ext_avail): the page draws what it draws on APU power
    // alone, no text or shape added, the APU's load aside (87 %): ground power only available is not on this page.
    [Fact]
    public void Ground_power_available_reads_as_apu_power()
    {
        var apu = Ac("elac_apu");
        var avail = Ac("elac_ext_avail");
        Assert.Equal(apu.Select(l => l.StartsWith("APU generator load:", StringComparison.Ordinal) ? "" : l),
            avail.Select(l => l.StartsWith("APU generator load:", StringComparison.Ordinal) ? "" : l));
        Assert.Contains("APU generator load: 87 %, green", avail);
        Assert.Contains("EXT 2: not supplying, white", avail);
    }

    // EXT 1 and EXT 2 on (v2_sd_elac_ext_on): each external power's box with its voltage and frequency under its name (the names drawn
    // higher), EXT 2's contactor green (the pair: white in _apu and _ext_avail); EXT 1's stays white, as in every capture, so no state is
    // said for it. The APU generator still supplies.
    [Fact]
    public void Ground_power_on_reads_whole()
    {
        Assert.Equal(new[]
        {
            "AC EMER 1 115, green", "AC EMER 2 115, green", "AC EMER 1 230, green", "AC EMER 2 230, green",
            "EXT 1, white", "EXT 2, white",
            "EXT 1 voltage: 114 V, green", "TR, white", "TR, white", "EXT 2 voltage: 116 V, green",
            "RAT, white",
            "EXT 1 frequency: 400 HZ, green", "EMER 1, white", "EMER 2, white", "EXT 2 frequency: 401 HZ, green",
            "AC 1 A 115, green", "AC 1 B 115, green", "AC 2 B 115, green", "AC 2 A 115, green",
            "AC 1 A 230, green", "AC 1 B 230, green", "AC 2 B 230, green", "AC 2 A 230, green",
            "TR 1, white", "TR 2, white", "APU GEN, white",
            "GEN, white; 1A, amber", "GEN, white; 1B, amber", "GEN, white; 2B, amber", "GEN, white; 2A, amber",
            "APU generator load: 54 %, green",
            "Generator 1A load: 0 %, green", "Generator 1B load: 0 %, green", "Generator 2B load: 0 %, green", "Generator 2A load: 0 %, green",
            "APU generator voltage: 232 V, green",
            "Generator 1A voltage: 0 V, amber", "Generator 1B voltage: 0 V, amber", "Generator 2B voltage: 0 V, amber",
            "Generator 2A voltage: 0 V, amber",
            "APU generator frequency: 401 HZ, green",
            "EXT 1: not supplying, white",
            "EXT 2: supplying, green",
            "AC EMER 1 transformer: powered, green", "AC EMER 2 transformer: powered, green", "ATU 1A: powered, green", "ATU 1B: powered, green",
            "ATU 2B: powered, green", "ATU 2A: powered, green", "TR EMER 1 feed: normal, white", "TR EMER 2 feed: normal, white",
            "TR 1 feed: normal, white", "TR 2 feed: normal, white",
            "APU GEN: supplying, green",
            "GEN 1A: not supplying, white", "GEN 1B: not supplying, white", "GEN 2B: not supplying, white", "GEN 2A: not supplying, white",
        }, Ac("elac_ext_on"));
    }

    // Both engines running, the APU off: each engine generator supplying, its number white.
    [Fact]
    public void Both_engines_running_read_whole()
    {
        Assert.Equal(Buses.Concat(new[]
        {
            "GEN 1A, white", "GEN 1B, white", "GEN 2B, white", "GEN 2A, white",
            "Generator 1A load: 40 %, green", "Generator 1B load: 41 %, green", "Generator 2B load: 21 %, green", "Generator 2A load: 26 %, green",
            "Generator 1A voltage: 234 V, green", "Generator 1B voltage: 234 V, green", "Generator 2B voltage: 232 V, green",
            "Generator 2A voltage: 235 V, green",
            "EXT 1: not supplying, white",
            "EXT 2: not supplying, white",
            
            "AC EMER 1 transformer: powered, green", "AC EMER 2 transformer: powered, green", "ATU 1A: powered, green", "ATU 1B: powered, green",
            "ATU 2B: powered, green", "ATU 2A: powered, green", "TR EMER 1 feed: normal, white", "TR EMER 2 feed: normal, white",
            "TR 1 feed: normal, white", "TR 2 feed: normal, white",
            "APU GEN: not supplying, white",
            "GEN 1A: supplying, green", "GEN 1B: supplying, green", "GEN 2B: supplying, green", "GEN 2A: supplying, green",
        }), Ac("elac_engines"));
    }

    // Pairs: the transformers ATU 2B and 2A (611, 605 and 763, 605) a green fill in v2_sd_elac_apu, a white outline in _switched (the
    // bus tie off); TR 2's feed (749, 660) white, then amber; the APU generator's contactor (408, 726) green in _apu, white in _engines;
    // the engine generators' (105, 258, 559 and 712, 739) white in _apu, green in _engines. GEN 1A switched off (_gen1a_fault): its ring not
    // drawn, said nothing, OFF under its name; engine 2 alone (_eng2_only): GEN 1A and 1B white, 2B and 2A green.
    [Fact]
    public void The_sources_and_indicators_read_both_states()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var switched = Ac("elac_switched");
        foreach (var line in new[]
        {
            "TR 2, amber", "GALLEY SHED, white", "APU generator load: 53 %, green",
            "ATU 2B: not powered, white", "ATU 2A: not powered, white", "TR 2 feed: fault, amber", "APU GEN: supplying, green",
        })
            Assert.Contains(line, switched);
        var fault = Ac("elac_gen1a_fault");
        Assert.Contains("GEN, amber; 1A, white", fault);
        Assert.Contains("Generator 1A: OFF, white", fault);
        Assert.DoesNotContain(fault, l => l.StartsWith("GEN 1A:", StringComparison.Ordinal) || l.StartsWith("Generator 1A load", StringComparison.Ordinal));
        Assert.Contains("GEN 1B: supplying, green", fault);
        var two = Ac("elac_eng2_only");
        foreach (var line in new[]
        {
            "GEN, white; 1A, amber", "GEN 2B, white", "Generator 1A voltage: 0 V, amber", "Generator 2A load: 68 %, green",
            "GEN 1A: not supplying, white", "GEN 1B: not supplying, white", "GEN 2B: supplying, green", "GEN 2A: supplying, green",
            "APU GEN: not supplying, white",
        })
            Assert.Contains(line, two);
        Assert.Empty(unread.Seen);
    }

    // The RAT let out at the stand by the tablet's Maintenance page (2026-12-26): its load and voltage are drawn under its name, while
    // stowed its name stands alone.
    [Fact]
    public void The_RAT_let_out_reads_its_load_and_voltage()
    {
        var p = Ac("elac_rat_out");
        Assert.Contains("RAT load: 0 %, green", p);
        Assert.Contains("RAT voltage: 0 V, amber", p);
        Assert.DoesNotContain(Ac("elac_apu"), l => l.StartsWith("RAT load", StringComparison.Ordinal) || l.StartsWith("RAT voltage", StringComparison.Ordinal));
    }

    // Let out by hand in the air, at 250 knots over PURLI on 2026-12-26: it turns, and its voltage stays amber as drawn.
    [Fact]
    public void The_RAT_turning_in_flight_reads_its_load_and_voltage()
    {
        var p = Ac("elac_rat_flight");
        Assert.Contains("RAT load: 100 %, green", p);
        Assert.Contains("RAT voltage: 115 V, amber", p);
    }

    // v2_sd_elac_eng1_only's shapes were recorded 841 px right of their place: put back (A350ShapesPlace, [A350-58]), its symbols read as in
    // every other capture.
    [Fact]
    public void A_capture_whose_shapes_were_moved_reads_its_symbols()
    {
        var p = Ac("elac_eng1_only");
        foreach (var line in new[]
        {
            "GEN 1A: supplying, green", "GEN 1B: supplying, green", "GEN 2B: not supplying, white", "GEN 2A: not supplying, white",
            "EXT 2: not supplying, white", "ATU 2B: powered, green", "ATU 2A: powered, green",
        })
            Assert.Contains(line, p);
        Assert.Contains("GEN 1A, white", p);
        Assert.Contains("Generator 1A load: 61 %, green", p);
        Assert.Contains("GEN, white; 2B, amber", p);
    }

    // No ELEC AC fixture draws a decimal: the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Ac("elac_engines");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Ac("elac_engines"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
