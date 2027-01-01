using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Engine 2 started on the stand at VCBI (IGN START, master 2, APU bleed), 2026-10-27: the E/WD engine block and
// the SD ENG page with real numbers. A number with a decimal is drawn as two texts ("58." and a smaller "1",
// anchored 2 px apart), which must read as one. In the non-parallel collection of the reads that feed the symbols' shared unread count.
[Collection("A350SdSymbolsState")]
public class A350EngineDisplayTests
{
    private static A350DrawCapture Fixture(string name) =>
        A350Fixtures.Capture(name + ".json");

    [Fact]
    public void A_split_decimal_reads_as_one_number()
    {
        var texts = new[]
        {
            new DrawnText("58.", 645, 395, 645, 395, 1, new A350Rgba(0.15f, 0.85f, 0.1f, 1)),
            new DrawnText("1", 643, 395, 643, 395, 1, new A350Rgba(0.15f, 0.85f, 0.1f, 1)),
        };
        var row = Assert.Single(A350DrawLayout.Rows(texts));
        Assert.Equal("58.1", Assert.Single(row).Text);
    }

    // The E/WD engine block on 2.0.0 (plan v2-05 Task 3): both engines at idle on the stand at EDHI.
    [Fact]
    public void The_engine_block_names_thrust_n1_and_egt()
    {
        var block = A350SdPage.ReadEngineBlock(A350Ewd.Read(Fixture("v2_sd_eng_engines")).Engine);
        Assert.Contains("Thrust limit mode: TOGA, cyan", block);
        Assert.Contains("Thrust limit: 98.7 %, green", block);
        Assert.Contains("Engine 2 THR: 3.4 %, green", block);
        Assert.Contains("Engine 2 N1: 21.1 %, green", block);
        Assert.Contains(block, l => l.StartsWith("Engine 2 EGT: 47", StringComparison.Ordinal) && l.EndsWith(" °C, green", StringComparison.Ordinal));
        Assert.Contains("Engine 1 N1: 21.1 %, green", block);
        Assert.Contains(block, l => l.StartsWith("Engine 1 EGT: 47", StringComparison.Ordinal) && l.EndsWith(" °C, green", StringComparison.Ordinal));
    }

    // Engines off on the stand (APU running): each gauge's value is an amber XX, the THR gauges' a "THR XX" at their top
    // (y 87); they read bare, and the white THR, N1 and EGT labels, the scale numerals and the "dC" units 2.0.0 draws as text
    // never read as lines of their own (the fields already say them). An XX reads with the unit the background prints beside
    // it, as the SD's do ("Engine 2 N2: XX %"). They read in the running block's order (review 2026-10-29: N1's XX, 2 px above
    // EGT's, shares EGT's row).
    [Fact]
    public void Engines_off_the_xx_values_read_by_name()
    {
        var block = A350SdPage.ReadEngineBlock(A350Ewd.Read(Fixture("v2_sd_eng_apu")).Engine);
        Assert.Equal(new[]
        {
            "Thrust limit mode: XX, amber",
            "Engine 1 THR: XX, amber", "Engine 2 THR: XX, amber",
            "Engine 1 N1: XX %, amber", "Engine 2 N1: XX %, amber",
            "Engine 1 EGT: XX °C, amber", "Engine 2 EGT: XX °C, amber",
        }, block);
        var running = A350SdPage.ReadEngineBlock(A350Ewd.Read(Fixture("v2_sd_eng_engines")).Engine);
        Assert.DoesNotContain(running, l => l.StartsWith("THR", StringComparison.Ordinal) || l.StartsWith("N1", StringComparison.Ordinal)
            || l.StartsWith("EGT", StringComparison.Ordinal) || l.StartsWith("°C", StringComparison.Ordinal) || l.StartsWith("dC", StringComparison.Ordinal));
        Assert.Equal(new[] { "Engine 1 N1", "Engine 2 N1", "Engine 1 EGT", "Engine 2 EGT" },
            running.Where(l => l.Contains("N1:") || l.Contains("EGT:")).Select(l => l[..l.IndexOf(':')]));
    }

    // Live 1.2.8, engine 2 starting during the pushback with FLEX 67 sent from the OIS (2026-10-28): the flex temperature was drawn
    // right of the thrust limit as "67!C", the E/WD font's "!" being its degree sign (A350SdPage still reads it so).
    // Before the take-off to OTHH (2026-12-24): FLEX 79.1 %, the temperature drawn in one text ("67" and the degree sign's glyph with C).
    [Fact]
    public void The_flex_temperature_is_named_with_its_degree_sign()
    {
        var lines = A350SdPage.ReadEngineBlock(A350Ewd.Read(Fixture("v2_unit_center_upper_flight1_002")).Engine);
        Assert.Equal(new[] { "Thrust limit mode: FLEX, cyan", "Thrust limit: 79.1 %, green", "Flex temperature: 67 °C, cyan" }, lines.Take(3));
    }

    [Fact]
    public void Alt_e_reads_the_engine_block_by_name()
    {
        var lines = A350EwdText.Build(Fixture("v2_sd_eng_engines")).Split('\n');
        int engine = Array.IndexOf(lines, "Engine display:");
        Assert.Equal("Thrust limit mode: TOGA, cyan", lines[engine + 1]);
        Assert.Contains("Engine 2 N1: 21.1 %, green", lines);
    }

    // The ENG page's one engine running (1.2.8's ctr_eng2_running) and its start valve and start sequence (1.2.8's ctr_eng2_starting):
    // on 2.0.0's captures of engine 1 only and engine 2's start, in A350SdEngPageTests (plan v2-05 Task 6).
}
