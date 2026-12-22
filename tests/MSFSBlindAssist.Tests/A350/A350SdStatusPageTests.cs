using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The STATUS system page on 2.0.0 (plan v2-05 Task 8): plain text, read as drawn in the page's own order under its titles (STATUS,
// LIMITATIONS, INFO, INOP SYS), INOP SYS's items each with its column's title (ALL PHASES, APPR & LDG); a column title with nothing drawn
// under it says nothing, as 1.2.8 said nothing. Its shapes are the titles' underlines, the columns' divider and the box behind PRESS STS
// FOR NEXT STATUS PAGE: no symbol, no table of places. Fixtures: v2_sd_status_switched (the switched state's INFO, a second page),
// _gen1a (GEN 1A failed), _eng2_only (pack 1 inoperative). Checked against each capture's drawn texts (task 8 report).
[Collection("A350SdSymbolsState")]
public class A350SdStatusPageTests
{
    private static IReadOnlyList<string> Status(string fixture) => A350SdEngPageTests.Body(fixture, 14);

    [Theory]
    [InlineData("status_switched")]
    [InlineData("status_gen1a")]
    [InlineData("status_eng2_only")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 14, "Status page");

    private static readonly string[] Switched =
    {
        "STATUS, white", "LIMITATIONS, cyan", "INFO, white",
        "CABIN TEMP REGUL DEGRADED, green", "FWD CARGO TEMP REGUL DEGRADED, green", "BRK PRESS LIMITED ON ALL WHEELS, green",
        "TAXI WITH CARE, green", "NO BRAKED PIVOT TURN, green", "AT LDG IF ACCU PRESS BELOW 1400 PSI :, green", "AFT BRK LOST, green",
        "FWD BRK LOST, green", "INOP SYS, white", "DISPLAYED ON NEXT STATUS PAGE..., amber",
        // Drawn black inside a white box (the box a shape): read with no colour word (the owner, 2026-12-20, check 33); every
        // other line keeps its colour.
        "PRESS STS FOR NEXT STATUS PAGE",
    };

    // The switched state: INFO's lines, then INOP SYS with its items on the next page, as drawn top to bottom.
    [Fact]
    public void The_switched_state_reads_whole() => Assert.Equal(Switched, Status("status_switched"));

    // One item inoperative: INOP SYS and its item under ALL PHASES; APPR & LDG has nothing under it and says nothing.
    [Fact]
    public void An_inoperative_system_reads_with_its_column()
    {
        Assert.Equal(new[] { "STATUS, white", "INOP SYS, white", "ALL PHASES: GEN 1A, amber" }, Status("status_gen1a"));
        Assert.Equal(new[] { "STATUS, white", "INOP SYS, white", "ALL PHASES: PACK 1, amber" }, Status("status_eng2_only"));
        Assert.DoesNotContain(Status("status_gen1a"), l => l.Contains("APPR & LDG", StringComparison.Ordinal));
    }

    // No STATUS text is drawn with a decimal: the lines, its largest number (the 1400 PSI of an INFO line) among them, are the same
    // whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(Switched, Status("status_switched"));
            Assert.Contains("AT LDG IF ACCU PRESS BELOW 1400 PSI :, green", Status("status_switched"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
