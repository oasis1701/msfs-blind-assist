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

    [Fact]
    public void ResolveNames_leaves_a_token_with_no_letter_or_digit_unresolved()
    {
        var legs = SayIntentionsTaxiRouteResolver.ResolveNames(new[] { "-" }, new[] { "-" }, n => n);
        var leg = Assert.Single(legs);
        Assert.Equal(TaxiRouteLegSource.Unresolved, leg.Source);
        Assert.Equal("-", leg.Name);
    }

    [Theory]
    [InlineData("n5", "N 5")] // no ordinally equal name: the ordinally smallest
    [InlineData("N5", "N5")]  // an ordinally equal name first
    public void ResolveNames_picks_among_names_with_one_normalized_form(string token, string expected)
    {
        var legs = SayIntentionsTaxiRouteResolver.ResolveNames(
            new[] { token }, new[] { "N 5", "N5" }, n => n);
        var leg = Assert.Single(legs);
        Assert.Equal(TaxiRouteLegSource.Exact, leg.Source);
        Assert.Equal(expected, leg.Name);
    }

    [Theory]
    [InlineData("A5,A,R,K,Q", "R,K,Q", "R,K,Q", "A5,A")] // the KDTW shape
    [InlineData("N7,N8,N", "N8,N", "N8,N", "N7")] // the snapper lost the leg under the aircraft (EDDF 2026-12-02)
    [InlineData("A,B,A,C", "A,C", "A,C", "A,B")] // a repeated name: a tie goes to the later one
    [InlineData("A,B,A,C", "A,B,A,C", "A,B,A,C", "")]
    [InlineData("A,B,C", "Z,B,C", "B,C", "A")] // the first track leg is not in the route
    [InlineData("A,B", "X,Y", "A,B", "")] // no leg in common: whole
    [InlineData("A,B", "", "A,B", "")] // the snap named nothing: whole
    [InlineData("N 5,E", "N5,E", "N 5,E", "")] // compared normalized
    [InlineData("?X,B,C", "B,C", "B,C", "?X")] // an unresolved leg behind goes with the cut
    [InlineData("A,B,C", "C,A,B,C", "A,B,C", "")] // a spur names a later leg first: cutting would lose A and B, so nothing is cut
    public void CutLegsBehind_drops_what_the_track_ahead_no_longer_names(
        string legs, string track, string ahead, string behind)
    {
        var trackLegs = track.Length == 0 ? new List<string>() : track.Split(',').ToList();
        var (a, b) = SayIntentionsTaxiRouteResolver.CutLegsBehind(ParseLegs(legs), trackLegs);
        Assert.Equal(ahead, Render(a));
        Assert.Equal(behind, Render(b));
    }

    private static SnapResult Snap(string taxiways) => new(
        taxiways.Split(',').ToList(), 0, 0, 0, 0, 0, new List<string>());

    private static (TaxiRoutePlan Plan, int Snaps) Plan(string route, TrackPosition position, string? snap)
    {
        int snaps = 0;
        var plan = SayIntentionsTaxiRouteResolver.ResolveTaxiRoute(
            SayIntentionsTaxiRouteParser.Parse(route), Real, Alias, position,
            () => { snaps++; return Snap(snap ?? "A"); });
        return (plan, snaps);
    }

    [Theory]
    [InlineData(TrackPosition.AtStart)]
    [InlineData(TrackPosition.OffTrack)]
    [InlineData(TrackPosition.NoTrack)]
    public void Every_name_resolves_and_the_aircraft_is_not_along_the_track_so_nothing_is_snapped_or_cut(
        TrackPosition position)
    {
        var (plan, snaps) = Plan("A, B, C", position, null);
        Assert.Equal(new[] { "A", "B", "C" }, plan.Taxiways);
        Assert.Empty(plan.Behind);
        Assert.Equal(0, snaps);
        Assert.Null(plan.Snap);
    }

    [Fact]
    public void A_late_press_snaps_once_and_cuts()
    {
        var (plan, snaps) = Plan("A, B, C", TrackPosition.Along, "B,C");
        Assert.Equal(new[] { "B", "C" }, plan.Taxiways);
        Assert.Equal(new[] { "A" }, plan.Behind.Select(l => l.Name));
        Assert.Equal(1, snaps);
        Assert.NotNull(plan.Snap);
    }

    [Fact]
    public void A_fill_at_the_front_is_kept_by_the_cut()
    {
        // Resolve, fill, then cut: cutting first would drop X and leave nothing to fill.
        var (plan, snaps) = Plan("X, C, D", TrackPosition.Along, "B,C,D");
        Assert.Equal(new[] { "B", "C", "D" }, plan.Taxiways);
        Assert.Empty(plan.Behind);
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void A_hole_at_a_standstill_snaps_once_fills_and_does_not_cut()
    {
        var (plan, snaps) = Plan("A, X, C", TrackPosition.AtStart, "A,B,C");
        Assert.Equal(new[] { "A", "B", "C" }, plan.Taxiways);
        Assert.Empty(plan.Behind);
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void A_hole_off_the_track_is_filled_from_the_whole_track_and_nothing_is_cut()
    {
        var (plan, snaps) = Plan("A, X, C", TrackPosition.OffTrack, "A,B,C");
        Assert.Equal(new[] { "A", "B", "C" }, plan.Taxiways);
        Assert.Empty(plan.Behind);
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void A_hole_with_no_track_stays_unresolved_without_a_snap()
    {
        var (plan, snaps) = Plan("A, X, C", TrackPosition.NoTrack, null);
        Assert.Equal(new[] { "A", "C" }, plan.Taxiways);
        Assert.Equal(new[] { "X" }, plan.Unresolved);
        Assert.Equal(0, snaps);
    }

    [Fact]
    public void An_alias_leg_behind_the_aircraft_is_not_among_the_legs_ahead()
    {
        var (plan, _) = Plan("B9, A, C", TrackPosition.Along, "A,C");
        Assert.DoesNotContain(plan.Legs, l => l.Source == TaxiRouteLegSource.Alias);
        Assert.Equal(TaxiRouteLegSource.Alias, plan.Behind[0].Source);
    }

    [Fact]
    public void An_unresolved_leg_behind_the_aircraft_is_not_reported()
    {
        var (plan, _) = Plan("X, B, C", TrackPosition.Along, "B,C");
        Assert.Empty(plan.Unresolved);
        Assert.Equal(new[] { "X" }, plan.Behind.Select(l => l.Name));
    }

    [Fact]
    public void A_snap_that_names_none_of_the_route_leaves_it_whole()
    {
        var (plan, _) = Plan("A, B", TrackPosition.Along, "Y,Z");
        Assert.Equal(new[] { "A", "B" }, plan.Taxiways);
        Assert.Empty(plan.Behind);
    }
}
