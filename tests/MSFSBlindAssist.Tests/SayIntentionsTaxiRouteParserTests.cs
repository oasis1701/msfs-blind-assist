using System.Globalization;
using MSFSBlindAssist.Services.SayIntentions;
using Xunit;

namespace MSFSBlindAssist.Tests;

public class SayIntentionsTaxiRouteParserTests
{
    private static string Csv(IEnumerable<string> x) => string.Join(",", x);

    [Theory]
    // input,                              taxiways,       leading, destination, middle
    [InlineData("Y, Y1, W, D, D3, RWY17L", "Y,Y1,W,D,D3", null, "17L", "")]   // the changelog's example
    [InlineData("RWY24, E7, T, G1", "E7,T,G1", "24", null, "")]   // LEIB 2026-12-02, touchdown
    [InlineData("T, G1", "T,G1", null, null, "")]   // LEIB 2026-12-02, cleared
    // KMCO 2026-12-03, the first departure read: the departure runway is second to last, before the
    // taxiway the track ends on. A middle runway, so the route gives no destination.
    [InlineData("J3, J, G, H1, G, H10, H, RWY35L, H10", "J3,J,G,H1,G,H10,H,H10", null, null, "35L")]
    [InlineData("RWY24", "", "24", null, "")]   // a lone runway is never a destination
    [InlineData("rwy 7l", "", "07L", null, "")]
    [InlineData("RWY-09", "", "09", null, "")]
    [InlineData("RWY24, E7, T, A, RWY24", "E7,T,A", "24", "24", "")]   // taxi back to the runway landed on
    [InlineData("A, RWY27, A", "A,A", null, null, "27")] // a repeat stays two entries
    [InlineData("T, T, G1", "T,T,G1", null, null, "")]   // nothing collapses, as the raw clearance list does not ([SI-14])
    [InlineData(" Y ,Y1,, ", "Y,Y1", null, null, "")]
    [InlineData("Y - Y1 - W", "Y - Y1 - W", null, null, "")]   // no comma: one token
    [InlineData("T, G1, GATE 24", "T,G1,GATE 24", null, null, "")]
    [InlineData("RWY", "RWY", null, null, "")]   // not a designator: a taxiway token
    public void Parse_reads_the_tokens(string input, string taxiways, string? leading, string? destination, string middle)
    {
        var r = SayIntentionsTaxiRouteParser.Parse(input);
        Assert.Equal(taxiways, Csv(r.Taxiways));
        Assert.Equal(taxiways.Length > 0, r.HasTaxiways);
        Assert.Equal(leading, r.LeadingRunway);
        Assert.Equal(destination, r.DestinationRunway);
        Assert.Equal(middle, Csv(r.MiddleRunways));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(", ,")]
    public void Parse_of_nothing_is_empty(string? input)
    {
        var r = SayIntentionsTaxiRouteParser.Parse(input);
        Assert.Empty(r.Tokens);
        Assert.False(r.HasTaxiways);
        Assert.Null(r.LeadingRunway);
        Assert.Null(r.DestinationRunway);
    }

    [Fact]
    public void Parse_keeps_the_token_order_of_both_kinds()
    {
        var r = SayIntentionsTaxiRouteParser.Parse("RWY24, E7, RWY27, A");
        Assert.Equal(
            new[]
            {
                new TaxiRouteToken(TaxiRouteTokenKind.Runway, "24"),
                new TaxiRouteToken(TaxiRouteTokenKind.Taxiway, "E7"),
                new TaxiRouteToken(TaxiRouteTokenKind.Runway, "27"),
                new TaxiRouteToken(TaxiRouteTokenKind.Taxiway, "A"),
            },
            r.Tokens);
    }

    [Fact]
    public void Parse_keeps_a_taxiway_as_written_and_reads_runways_under_a_Turkish_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            var r = SayIntentionsTaxiRouteParser.Parse("rwy24, i, RWY17L");
            Assert.Equal("24", r.LeadingRunway);
            Assert.Equal(new[] { "i" }, r.Taxiways);
            Assert.Equal("17L", r.DestinationRunway);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
