using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Live check 2026-12-14 (C680-FINDINGS/live-checks-3, check 6): Temperature's "Cockpit: Plus" moved the cockpit zone's
/// slider (20 to 30 %) and Selected temperature (21 to 22 °C), and the touchscreen window said only "Cockpit: Plus". A
/// press whose button keeps its label now reads back the text rows it moved in its zone. The rows are the GTC agent's
/// read of the captured Temperature page (tools/c680-efb-test, fixtures/gtc/temperature.html, "a temperature step
/// changes its own zone's Selected row in place").
/// </summary>
public class C680GtcReadBackTests
{
    private static string[] Page(string cockpitSlider, string cockpitSelected, string cabinCurrent = "Current: 28 ° C") => new[]
    {
        "Page: Temperature", "Layer: 0",
        "Cockpit", cockpitSlider, cockpitSelected, "Current: 28 ° C", "Supply: 20 ° C",
        "Cabin", "Cabin slider: 20%", "Selected: 21 ° C", cabinCurrent, "Supply: 20 ° C",
        "[Cockpit Fan, on]", "[Cockpit: Minus]", "[Cockpit: Plus]", "[Cabin Control, off]", "[Units °C]", "[Cabin: Minus]", "[Cabin: Plus]",
        "Radio bar:", "[COM1 121.700]", "Bottom bar:", "[Back]", "[Home]", "[MSG]",
    };

    private static readonly IReadOnlyList<C680GtcRows.GtcRow> Before = C680GtcRows.Parse(Page("Cockpit slider: 20%", "Selected: 21 ° C"));

    private static int IndexOf(IReadOnlyList<C680GtcRows.GtcRow> rows, string label) => rows.ToList().FindIndex(r => r.Label == label);

    [Fact]
    public void APlusStepReadsBackItsZonesNewValues()
    {
        var after = C680GtcRows.Parse(Page("Cockpit slider: 30%", "Selected: 22 ° C"));
        Assert.Equal("Cockpit slider: 30%. Selected: 22 ° C",
            C680GtcRows.SpokenAfterPress(after, IndexOf(after, "Cockpit: Plus"), "Cockpit: Plus", Before.Count, Before));
    }

    [Fact]
    public void AnotherZoneThatMovedMeanwhileIsNotReadBack()
    {
        // The cabin's current temperature drifted in the same moment: not this press's value.
        var after = C680GtcRows.Parse(Page("Cockpit slider: 10%", "Selected: 20 ° C", cabinCurrent: "Current: 27 ° C"));
        Assert.Equal("Cockpit slider: 10%. Selected: 20 ° C",
            C680GtcRows.SpokenAfterPress(after, IndexOf(after, "Cockpit: Minus"), "Cockpit: Minus", Before.Count, Before));
    }

    [Fact]
    public void AStepAtItsStopSaysWhatWasPressed()
    {
        var after = C680GtcRows.Parse(Page("Cockpit slider: 20%", "Selected: 21 ° C"));
        Assert.Equal("Cockpit: Plus", C680GtcRows.SpokenAfterPress(after, IndexOf(after, "Cockpit: Plus"), "Cockpit: Plus", Before.Count, Before));
    }

    [Fact]
    public void ARelabelledButtonStillSpeaksItsNewLabel()
    {
        var after = C680GtcRows.Parse(Page("Cockpit slider: 20%", "Selected: 21 ° C").Select(r => r == "[Cockpit Fan, on]" ? "[Cockpit Fan, off]" : r).ToArray());
        Assert.Equal("Cockpit Fan, off", C680GtcRows.SpokenAfterPress(after, IndexOf(after, "Cockpit Fan, off"), "Cockpit Fan, on", Before.Count, Before));
    }

    [Fact]
    public void APageThatChangedAsAWholeOrMovedItsRowsSaysWhatWasPressed()
    {
        var before = C680GtcRows.Parse(new[] { "Page: Nearest", "A: 1", "B: 2", "C: 3", "D: 4", "[Refresh]" });
        var after = C680GtcRows.Parse(new[] { "Page: Nearest", "A: 5", "B: 6", "C: 7", "D: 8", "[Refresh]" });
        Assert.Equal("Refresh", C680GtcRows.SpokenAfterPress(after, 5, "Refresh", before.Count, before));   // four moved: the page, not a value
        var grown = C680GtcRows.Parse(new[] { "Page: Nearest", "A: 5", "B: 2", "C: 3", "D: 4", "E: 9", "[Refresh]" });
        Assert.Equal("Refresh", C680GtcRows.SpokenAfterPress(grown, 6, "Refresh", before.Count, before));
    }

    [Fact]
    public void WithoutThePageBeforeThePressNothingChanges()
    {
        var after = C680GtcRows.Parse(Page("Cockpit slider: 30%", "Selected: 22 ° C"));
        Assert.Equal("Cockpit: Plus", C680GtcRows.SpokenAfterPress(after, IndexOf(after, "Cockpit: Plus"), "Cockpit: Plus", Before.Count));
    }
}
