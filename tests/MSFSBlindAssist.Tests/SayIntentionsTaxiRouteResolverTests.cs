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

    // "~" marks a leg left out because the track only crosses it, "=" the repeat of the
    // taxiway before it, which is the same leg going on.
    private static string Render(IEnumerable<TaxiRouteLeg> legs) => string.Join(",", legs.Select(l =>
        (l.Omission == TaxiRouteLegOmission.CrossedOnly ? "~"
            : l.Omission == TaxiRouteLegOmission.SameTaxiwayAgain ? "=" : "")
        + (l.Source == TaxiRouteLegSource.TrackFill ? "*" + l.Name
            : l.Source == TaxiRouteLegSource.Unresolved ? "?" + l.Name : l.Name)));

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
    // A taxiway named again directly after itself is the one track leg it already has
    // ([SITR-11]), so a hole beside the second mention still has both anchors.
    [InlineData("A,A,?X,C", "A,B,C", "A,A,*B,C")]
    [InlineData("A,?X,C,C,?Y,E", "A,B,C,D,E", "A,*B,C,C,*D,E")]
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

    [Theory]
    // KMCO 2026-12-03, as measured: the string's taxiways against the snapped track of the same
    // press. H1 is named where G crosses it, H where H10 crosses it.
    [InlineData("J3,J,G,H1,G,H10,H,H10", "2,J3,J,G,H10", "J3,J,G,~H1,=G,H10,~H,=H10")]
    [InlineData("A,C,A", "A,C,A", "A,C,A")] // a bypass the track drives stays
    [InlineData("A,B,A", "A,B", "A,B,A")] // the track turns onto B: not a crossing
    [InlineData("A,B,A", "A,C,A", "A,B,A")] // the track leaves A and returns, by another name: left as named
    [InlineData("A,B,A", "C,D", "A,B,A")] // the track does not drive A at all: nothing to go by
    [InlineData("A,B,A", "", "A,B,A")]
    [InlineData("A,B,A,C,A,D", "A,D", "A,~B,=A,~C,=A,D")] // two crossings along one taxiway
    [InlineData("A,B,A,C,A", "A,C,A", "A,~B,=A,C,A")] // a crossing, then a bypass the track drives
    [InlineData("A,C,A,B,A", "A,C,A", "A,C,A,~B,=A")] // the bypass first, then the crossing
    [InlineData("A,B,A,D,B", "A,D,B", "A,~B,=A,D,B")] // crossed here, driven later
    [InlineData("N 5,B,N5", "N5", "N 5,~B,=N5")] // compared normalized
    [InlineData("A,?X,A", "A", "A,?X,A")] // a name the scenery lacks is never a crossing
    [InlineData("A,B,C", "A,C", "A,B,C")] // not between two mentions of one taxiway: left as named
    // A track leg the route does not name in front (KMCO's apron leg "2") changes nothing.
    [InlineData("A,B,A,C,A,D", "Z,A,D", "A,~B,=A,~C,=A,D")]
    [InlineData("A,A,B,A,C", "A,C", "A,A,~B,=A,C")] // the taxiway around it named twice in a row first
    [InlineData("A,B,A,C", "A,C,A", "A,~B,=A,C")] // the track returns to A later, past the route's end
    [InlineData("A,B,A,B,A", "A", "A,~B,=A,~B,=A")] // one taxiway crossed twice
    [InlineData("A,B,A,D,A", "A,D,A", "A,~B,=A,D,A")] // a crossing, then a bypass, on one taxiway
    [InlineData("A,B,A,E,D,A", "E,D,A", "A,B,A,E,D,A")] // the track does not drive this stretch of A
    // A taxiway the track DRIVES between two mentions ends the stretch: the track's A beyond D
    // is another stretch of A, and says nothing about B.
    [InlineData("A,B,A,D,A", "D,A", "A,B,A,D,A")]
    [InlineData("A,D,A,B,A", "A,D", "A,D,A,B,A")]
    public void MarkCrossedTaxiways_leaves_out_a_taxiway_the_track_only_crosses(
        string legs, string track, string expected)
    {
        var trackLegs = track.Length == 0 ? new List<string>() : track.Split(',').ToList();
        var result = SayIntentionsTaxiRouteResolver.MarkCrossedTaxiways(ParseLegs(legs), trackLegs);
        Assert.Equal(expected, Render(result));
    }

    // --- Through the real snapper: what "the track drives it" means in track points --------
    //
    // X runs north. Y is a short piece beside it, 14 m east: inside the snap tolerance of
    // both, as a bypass or a crossing taxiway is at a real junction.
    private static readonly NamedEdge[] BypassEdges =
    {
        new("X", 50.0000, 8.0000, 50.0100, 8.0000),
        new("Y", 50.0050, 8.0002, 50.0060, 8.0002),
    };

    /// <summary>The snapped legs of a track that runs along X, holds Y for
    /// <paramref name="pointsOnY"/> points, and returns to X.</summary>
    private static IReadOnlyList<string> SnapAlongXOverY(int pointsOnY)
    {
        var path = new List<GeoPoint> { new(50.0010, 8.0000), new(50.0020, 8.0000), new(50.0030, 8.0000) };
        for (int i = 1; i <= pointsOnY; i++) path.Add(new GeoPoint(50.0050 + (0.0001 * i), 8.0002));
        path.Add(new GeoPoint(50.0080, 8.0000));
        path.Add(new GeoPoint(50.0090, 8.0000));
        path.Add(new GeoPoint(50.0095, 8.0000));
        return SayIntentionsTaxiPathSnapper.Snap(path, BypassEdges).Taxiways;
    }

    [Fact]
    public void A_bypass_the_track_holds_for_five_points_stays()
    {
        var track = SnapAlongXOverY(SayIntentionsTaxiPathSnapper.MaxExcursionRunPoints + 1);

        var result = SayIntentionsTaxiRouteResolver.MarkCrossedTaxiways(ParseLegs("X,Y,X"), track);

        Assert.Equal(new[] { "X", "Y", "X" }, track);
        Assert.Equal("X,Y,X", Render(result));
    }

    [Theory]
    [InlineData(1)] // under MinRunPoints: dropped as a short run
    [InlineData(4)] // MaxExcursionRunPoints: removed as a junction artifact
    public void A_jog_the_snapper_drops_reads_as_a_crossing(int pointsOnY)
    {
        // A limit of [SITR-9], pinned: the track gives no leg for a run this short, so a real
        // jog over Y of four track points or fewer cannot be told from a crossing of Y.
        var track = SnapAlongXOverY(pointsOnY);

        var result = SayIntentionsTaxiRouteResolver.MarkCrossedTaxiways(ParseLegs("X,Y,X"), track);

        Assert.Equal(new[] { "X" }, track);
        Assert.Equal("X,~Y,=X", Render(result));
    }

    [Fact]
    public void A_leg_the_track_supplied_is_never_one_it_only_crosses()
    {
        var legs = new List<TaxiRouteLeg>
        {
            new("A", TaxiRouteLegSource.Exact, "A"),
            new("B", TaxiRouteLegSource.TrackFill, "X"),
            new("A", TaxiRouteLegSource.Exact, "A"),
        };

        var result = SayIntentionsTaxiRouteResolver.MarkCrossedTaxiways(legs, new[] { "A" });

        Assert.Equal("A,*B,A", Render(result));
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
    public void A_late_press_fills_a_hole_after_a_taxiway_the_route_returns_to()
    {
        // Pressed on B: the first A is behind. It must not take the track leg of the second A,
        // or B and the second A find no track leg and the hole after them has no left anchor.
        var (plan, _) = Plan("A, B, A, X, C", TrackPosition.Along, "B,A,D,C");
        Assert.Equal(new[] { "B", "A", "D", "C" }, plan.Taxiways);
        Assert.Empty(plan.Unresolved);
        Assert.Equal(new[] { "A" }, plan.Behind.Select(l => l.Name));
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

    [Theory]
    [InlineData(TrackPosition.AtStart)]
    [InlineData(TrackPosition.OffTrack)] // KMCO 2026-12-03: 27 m behind the track's first point
    public void A_taxiway_the_track_only_crosses_is_left_out_wherever_the_aircraft_stands(
        TrackPosition position)
    {
        var (plan, snaps) = Plan("A, B, A, C", position, "A,C");
        Assert.Equal(new[] { "A", "C" }, plan.Taxiways);
        Assert.Equal(new[] { "B" }, plan.Crossed);
        Assert.Empty(plan.Behind);
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void A_crossing_ahead_of_a_late_press_is_left_out_after_the_cut()
    {
        var (plan, snaps) = Plan("E, D, A, B, A, C", TrackPosition.Along, "D,A,C");
        Assert.Equal(new[] { "D", "A", "C" }, plan.Taxiways);
        Assert.Equal(new[] { "B" }, plan.Crossed);
        Assert.Equal(new[] { "E" }, plan.Behind.Select(l => l.Name));
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void A_late_press_on_the_taxiway_around_a_crossing_takes_the_crossing_as_behind()
    {
        // A limit of [SITR-9], pinned: pressed on A before B is crossed, the track ahead
        // reads "A, C". The cut resumes at the LATER A ([SITR-5]), so "A, B" is behind:
        // the route is right, and nothing is said about B.
        var (plan, _) = Plan("A, B, A, C", TrackPosition.Along, "A,C");
        Assert.Equal(new[] { "A", "C" }, plan.Taxiways);
        Assert.Empty(plan.Crossed);
        Assert.Equal(new[] { "A", "B" }, plan.Behind.Select(l => l.Name));
    }

    [Fact]
    public void A_name_the_scenery_lacks_right_after_a_left_out_pair_is_not_filled()
    {
        // A limit of [SITR-9], pinned: the fill runs first, finds no track leg for the second
        // A, and a fill needs both anchors ([SITR-4]). D is on the track and not in the route.
        var (plan, _) = Plan("A, B, A, X, C", TrackPosition.AtStart, "A,D,C");
        Assert.Equal(new[] { "A", "C" }, plan.Taxiways);
        Assert.Equal(new[] { "B" }, plan.Crossed);
        Assert.Equal(new[] { "X" }, plan.Unresolved);
    }

    [Fact]
    public void Without_a_track_a_taxiway_named_around_another_stays_as_named()
    {
        var (plan, snaps) = Plan("A, B, A, C", TrackPosition.NoTrack, null);
        Assert.Equal(new[] { "A", "B", "A", "C" }, plan.Taxiways);
        Assert.Empty(plan.Crossed);
        Assert.Equal(0, snaps);
    }

    [Fact]
    public void The_plan_keeps_the_names_as_listed_and_where_each_is_seated()
    {
        // A hold-short is anchored on a name as SayIntentions listed it; a name that was left
        // out stands for the leg it was crossed from.
        var (plan, _) = Plan("A, B, A, C", TrackPosition.AtStart, "A,C");
        Assert.Equal(new[] { "A", "B", "A", "C" }, plan.NamedTaxiways);
        Assert.Equal(new[] { 0, 0, 0, 1 }, plan.SeatedIndexOfNamed);
    }

    [Fact]
    public void A_crossed_taxiway_is_named_as_SayIntentions_named_it()
    {
        var (plan, _) = Plan("A, B9, A, C", TrackPosition.AtStart, "A,C");
        Assert.Equal(new[] { "A", "C" }, plan.Taxiways);
        Assert.Equal(new[] { "B9" }, plan.Crossed);
    }

    [Fact]
    public void A_snap_that_names_none_of_the_route_leaves_it_whole()
    {
        var (plan, _) = Plan("A, B", TrackPosition.Along, "Y,Z");
        Assert.Equal(new[] { "A", "B" }, plan.Taxiways);
        Assert.Empty(plan.Behind);
    }

    // --- A taxiway named again directly after itself ([SITR-11]) --------------------------

    [Theory]
    [InlineData(TrackPosition.AtStart)]
    [InlineData(TrackPosition.OffTrack)] // KBOS 2026-12-05
    [InlineData(TrackPosition.NoTrack)]
    public void A_taxiway_named_again_after_each_runway_it_crosses_is_one_leg(TrackPosition position)
    {
        // The KBOS shape: SayIntentions names the taxiway again after each runway it
        // crosses. The runway tokens in the middle are dropped ([SITR-1]), which leaves the
        // name four times in a row.
        var (plan, snaps) = Plan("E, B2, C, B, T, RWY15R, T, RWY15L, T, RWY22R, T, RWY22L", position, null);
        Assert.Equal(new[] { "E", "B2", "C", "B", "T" }, plan.Taxiways);
        Assert.Empty(plan.Crossed);
        Assert.Empty(plan.Unresolved);
        Assert.Equal(0, snaps);
    }

    [Fact]
    public void A_taxiway_named_again_keeps_its_place_among_the_names_as_listed()
    {
        // The controller's hold-shorts are matched against every mention; each one stands
        // for the one leg that is seated.
        var (plan, _) = Plan("B, T, RWY15R, T, RWY22R, T", TrackPosition.AtStart, null);
        Assert.Equal(new[] { "B", "T", "T", "T" }, plan.NamedTaxiways);
        Assert.Equal(new[] { 0, 1, 1, 1 }, plan.SeatedIndexOfNamed);
    }

    [Fact]
    public void A_taxiway_named_twice_in_a_row_is_one_leg()
    {
        var (plan, _) = Plan("T, T, G1", TrackPosition.NoTrack, null);
        Assert.Equal(new[] { "T", "G1" }, plan.Taxiways);
    }

    [Fact]
    public void A_taxiway_named_again_under_another_spelling_is_one_leg()
    {
        var (plan, _) = Plan("N5, RWY09, n 5, C", TrackPosition.NoTrack, null);
        Assert.Equal(new[] { "N5", "C" }, plan.Taxiways);
    }

    [Fact]
    public void A_taxiway_named_again_after_a_name_the_scenery_lacks_is_one_leg()
    {
        // X is not seated, so the two mentions of T would reach the planner side by side.
        var (plan, _) = Plan("T, X, T, G1", TrackPosition.NoTrack, null);
        Assert.Equal(new[] { "T", "G1" }, plan.Taxiways);
        Assert.Equal(new[] { "X" }, plan.Unresolved);
    }

    [Fact]
    public void A_taxiway_named_again_after_a_left_out_pair_is_one_leg()
    {
        // "A, B, A" loses B and the second A ([SITR-9]); the A after the runway is that
        // same leg once more.
        var (plan, _) = Plan("A, B, A, RWY09, A, C", TrackPosition.AtStart, "A,C");
        Assert.Equal(new[] { "A", "C" }, plan.Taxiways);
        Assert.Equal(new[] { "B" }, plan.Crossed);
    }

    [Fact]
    public void A_name_the_scenery_lacks_after_a_taxiway_named_again_is_still_filled()
    {
        var (plan, _) = Plan("T, RWY15R, T, X, C", TrackPosition.AtStart, "T,B,C");
        Assert.Equal(new[] { "T", "B", "C" }, plan.Taxiways);
        Assert.Empty(plan.Unresolved);
    }

    [Fact]
    public void A_late_press_on_a_taxiway_named_again_takes_the_earlier_mentions_as_behind()
    {
        // A limit of [SITR-11], pinned: on a tie the cut resumes at the LATEST mention
        // ([SITR-5]), so only one mention is among the names ahead. The route is right; a
        // second hold-short given after a second mention has no name left to land on.
        var (plan, _) = Plan("B, T, RWY15R, T, RWY22R, T", TrackPosition.Along, "T");
        Assert.Equal(new[] { "T" }, plan.Taxiways);
        Assert.Equal(new[] { "T" }, plan.NamedTaxiways);
        Assert.Equal(new[] { "B", "T", "T" }, plan.Behind.Select(l => l.Name));
    }
}
