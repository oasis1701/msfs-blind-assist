using System.Globalization;
using MSFSBlindAssist.Services.SayIntentions;
using Xunit;

namespace MSFSBlindAssist.Tests;

public class SayIntentionsTaxiRouteResolverTests
{
    private static readonly string[] Real =
        { "A", "B", "B2", "C", "D", "E", "N5", "HAWKER", "T", "G1" };

    private static string Alias(string n) => n == "B9" ? "HAWKER" : n == "Q" ? "ZZ" : n;

    [Theory]
    [InlineData("T", "T", TaxiRouteLegSource.Exact)]
    [InlineData("n 5", "N5", TaxiRouteLegSource.Exact)]
    [InlineData("B9", "HAWKER", TaxiRouteLegSource.Alias)]
    [InlineData("Q", "Q", TaxiRouteLegSource.Unresolved)]
    [InlineData("X", "X", TaxiRouteLegSource.Unresolved)]
    [InlineData("GATE 24", "GATE 24", TaxiRouteLegSource.Unresolved)]
    public void ResolveNames_resolves_one_token(string token, string name, TaxiRouteLegSource source)
    {
        var legs = SayIntentionsTaxiRouteResolver.ResolveNames(new[] { token }, Real, Alias);
        var leg = Assert.Single(legs);
        Assert.Equal(name, leg.Name);
        Assert.Equal(source, leg.Source);
        Assert.Equal(token, leg.SayIntentionsName);
    }

    [Fact]
    public void ResolveNames_never_asks_the_alias_lookup_about_a_real_name()
    {
        static string Thrower(string n) => throw new InvalidOperationException("alias called");
        var legs = SayIntentionsTaxiRouteResolver.ResolveNames(new[] { "A", "C" }, Real, Thrower);
        Assert.Equal(2, legs.Count);
        Assert.All(legs, l => Assert.Equal(TaxiRouteLegSource.Exact, l.Source));
    }

    [Fact]
    public void ResolveNames_matches_a_lower_case_i_under_a_Turkish_culture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            var legs = SayIntentionsTaxiRouteResolver.ResolveNames(new[] { "i" }, new[] { "I" }, n => n);
            var leg = Assert.Single(legs);
            Assert.Equal(TaxiRouteLegSource.Exact, leg.Source);
            Assert.Equal("I", leg.Name);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    private static List<TaxiRouteLeg> ParseLegs(string s) =>
        s.Length == 0 ? new() : s.Split(',').Select(p => p.StartsWith('?')
            ? new TaxiRouteLeg(p[1..], TaxiRouteLegSource.Unresolved, p[1..])
            : new TaxiRouteLeg(p, TaxiRouteLegSource.Exact, p)).ToList();

    private static string Render(IEnumerable<TaxiRouteLeg> legs) => string.Join(",", legs.Select(l =>
        l.Source == TaxiRouteLegSource.TrackFill ? "*" + l.Name
        : l.Source == TaxiRouteLegSource.Unresolved ? "?" + l.Name : l.Name));

    [Theory]
    [InlineData("A,?X,C", "A,B2,B,C", "A,*B2,*B,C")]
    [InlineData("?X,C", "B,C", "*B,C")]
    [InlineData("A,?X", "A,B", "A,*B")]
    [InlineData("?X", "B", "*B")]
    [InlineData("A,?X,C", "A,B", "A,?X,C")]
    [InlineData("A,?X,C", "A,C", "A,?X,C")]
    [InlineData("A,?X,C", "A,B,B2,D,E,C", "A,?X,C")]
    [InlineData("A,?X,?Y,D", "A,B,C,D", "A,*B,*C,D")]
    [InlineData("A,?X,C,?Y,E", "A,B,C,D,E", "A,*B,C,*D,E")]
    [InlineData("A,?X,A", "A,B,A", "A,*B,A")]
    [InlineData("B,A,B,?X,D", "B,A,B,C,D", "B,A,B,*C,D")]
    [InlineData("N5,?X,C", "N 5,B,C", "N5,*B,C")]
    [InlineData("A,C", "A,B,C", "A,C")]
    [InlineData("A,?X,C", "", "A,?X,C")]
    public void FillFromTrack_fills_only_the_holes(string legs, string track, string expected)
    {
        var trackLegs = track.Length == 0 ? new List<string>() : track.Split(',').ToList();
        var result = SayIntentionsTaxiRouteResolver.FillFromTrack(ParseLegs(legs), trackLegs);
        Assert.Equal(expected, Render(result));
    }

    [Fact]
    public void A_fill_leg_carries_the_tokens_it_stands_in_for()
    {
        var result = SayIntentionsTaxiRouteResolver.FillFromTrack(
            ParseLegs("A,?X,?Y,D"), new[] { "A", "B", "C", "D" });
        Assert.Equal(TaxiRouteLegSource.TrackFill, result[1].Source);
        Assert.Equal("X, Y", result[1].SayIntentionsName);
        Assert.Equal("X, Y", result[2].SayIntentionsName);
    }
}
