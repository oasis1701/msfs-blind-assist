// Tests for the pure steps of the SayIntentions taxi import that sit in MainForm: which
// source the taxiway sequence comes from (ChooseImportTaxiways), the log fields that
// record it (FormatImportRouteLogFields), and where the hold-shorts land on a taxi_route
// sequence (MapHoldShortsToRoute). Inline values only, never a real flight.json ([SIR-5]).

using MSFSBlindAssist;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Services.SayIntentions;
using Xunit;

namespace MSFSBlindAssist.Tests;

public class SayIntentionsTaxiRouteImportTests
{
    private static readonly string[] Real =
        { "T", "A", "A5", "B", "B2", "C", "D", "E", "HAWKER", "K", "Q", "R" };

    private static string Alias(string n) => n == "B9" ? "HAWKER" : n;

    private static readonly string[] ClearanceAC = { "A", "C" };

    private static SnapResult Snap(string taxiways)
    {
        var legs = taxiways.Split(',').ToList();
        return new SnapResult(legs, 10, 0, 0, 0, legs.Count, new List<string>());
    }

    private static (MainForm.ImportTaxiwayChoice Choice, int Snaps) Choose(
        string? taxiRoute, TrackPosition position, string snap, IReadOnlyList<string>? clearance = null)
    {
        int snaps = 0;
        var choice = MainForm.ChooseImportTaxiways(
            SayIntentionsTaxiRouteParser.Parse(taxiRoute), Real, Alias, position,
            () => { snaps++; return Snap(snap); },
            clearance ?? ClearanceAC);
        return (choice, snaps);
    }

    private static string Log(
        string? taxiRoute, TrackPosition position, string snap, IReadOnlyList<string> clearance)
    {
        var (choice, _) = Choose(taxiRoute, position, snap, clearance);
        return MainForm.FormatImportRouteLogFields(
            choice, taxiRoute, SayIntentionsTaxiRouteParser.Parse(taxiRoute), position, clearance);
    }

    // --- The path choice ---------------------------------------------------------------

    [Theory]
    [InlineData(null, TrackPosition.AtStart)]
    [InlineData("", TrackPosition.Along)]
    [InlineData("   ", TrackPosition.OffTrack)]
    [InlineData("RWY24", TrackPosition.AtStart)]
    [InlineData("RWY24", TrackPosition.NoTrack)]
    [InlineData(null, TrackPosition.NoTrack)]
    public void No_taxiway_in_taxi_route_gives_the_fallback_result(string? taxiRoute, TrackPosition position)
    {
        var (choice, snaps) = Choose(taxiRoute, position, "A,B,C");

        SnapResult? snap = position == TrackPosition.NoTrack ? null : Snap("A,B,C");
        var expected = MainForm.ChooseTaxiwaySource(
            ClearanceAC, snap?.Taxiways ?? Array.Empty<string>(), snap?.PreExcursionTaxiwayCount ?? 0);

        Assert.Equal(expected.Source, choice.Source);
        Assert.Equal(expected.Taxiways, choice.Taxiways);
        Assert.Equal(expected.Disagreed, choice.Disagreed);
        Assert.Null(choice.Plan);
        Assert.Null(choice.TaxiRouteAttempt);
        Assert.Equal(position == TrackPosition.NoTrack ? 0 : 1, snaps);
    }

    [Fact]
    public void A_taxi_route_whose_names_resolve_is_the_route()
    {
        var (choice, snaps) = Choose("T, A, C, RWY27", TrackPosition.AtStart, "Z");

        Assert.Equal(MainForm.TaxiwaySource.TaxiRoute, choice.Source);
        Assert.Equal(new[] { "T", "A", "C" }, choice.Taxiways);
        Assert.False(choice.Disagreed);
        Assert.NotNull(choice.Plan);
        Assert.Equal(choice.Plan!.Taxiways, choice.Taxiways);
        Assert.Equal(0, snaps);
    }

    [Theory]
    [InlineData(TrackPosition.AtStart)]
    [InlineData(TrackPosition.OffTrack)]
    [InlineData(TrackPosition.NoTrack)]
    public void Every_name_resolves_off_the_along_position_so_nothing_is_snapped(TrackPosition position)
    {
        var (choice, snaps) = Choose("T, A, C", position, "T,A,C");

        Assert.Equal(MainForm.TaxiwaySource.TaxiRoute, choice.Source);
        Assert.Equal(0, snaps);
        Assert.Null(choice.Snap);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("RWY24")]
    [InlineData("T, A, C")]
    [InlineData("T, X, C")]
    [InlineData("X, Y")]
    [InlineData("W7")]
    public void The_snap_runs_at_most_once_on_every_path(string? taxiRoute)
    {
        foreach (TrackPosition position in Enum.GetValues<TrackPosition>())
        {
            var (_, snaps) = Choose(taxiRoute, position, "A,B,C,D,E,T");
            Assert.True(snaps <= 1, $"{taxiRoute ?? "null"} at {position}: {snaps} snaps");
        }
    }

    [Fact]
    public void No_usable_name_and_a_track_too_long_to_fill_takes_the_fallback_with_the_same_snap()
    {
        var (choice, snaps) = Choose("X, Y", TrackPosition.AtStart, "A,B,C,D,E,T",
            clearance: Array.Empty<string>());

        var expected = MainForm.ChooseTaxiwaySource(
            Array.Empty<string>(), Snap("A,B,C,D,E,T").Taxiways, 6);
        Assert.Equal(expected.Source, choice.Source);
        Assert.Equal(expected.Taxiways, choice.Taxiways);
        Assert.Equal(expected.Disagreed, choice.Disagreed);
        Assert.Null(choice.Plan);
        Assert.NotNull(choice.TaxiRouteAttempt);
        Assert.Same(choice.TaxiRouteAttempt!.Snap, choice.Snap);
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void No_usable_name_and_no_track_takes_the_fallback_without_a_snap()
    {
        var (choice, snaps) = Choose("X, Y", TrackPosition.NoTrack, "A");

        Assert.Equal(MainForm.TaxiwaySource.Clearance, choice.Source);
        Assert.Equal(ClearanceAC, choice.Taxiways);
        Assert.Null(choice.Plan);
        Assert.Equal(0, snaps);
    }

    [Fact]
    public void Unresolved_names_a_short_track_can_fill_stay_on_the_taxi_route_path()
    {
        var (choice, snaps) = Choose("X, Y", TrackPosition.AtStart, "A,B");

        Assert.Equal(MainForm.TaxiwaySource.TaxiRoute, choice.Source);
        Assert.Equal(new[] { "A", "B" }, choice.Taxiways);
        Assert.NotNull(choice.Plan);
        Assert.Equal(1, snaps);
    }

    // --- A taxiway the track only crosses -------------------------------------------------

    [Theory]
    [InlineData(TrackPosition.AtStart)]
    [InlineData(TrackPosition.OffTrack)]
    [InlineData(TrackPosition.Along)]
    public void A_taxiway_the_track_only_crosses_is_not_in_the_sequence(TrackPosition position)
    {
        var (choice, snaps) = Choose("T, A, B, A, C", position, "T,A,C");

        Assert.Equal(MainForm.TaxiwaySource.TaxiRoute, choice.Source);
        Assert.Equal(new[] { "T", "A", "C" }, choice.Taxiways);
        Assert.Equal(new[] { "B" }, choice.Plan!.Crossed);
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void The_KMCO_departure_route_loses_the_two_taxiways_its_track_only_crosses()
    {
        // KMCO 2026-12-03, as measured: the string, the snapped legs of the same press, and
        // a press 27 m off the track's first point.
        string[] kmco = { "2", "G", "H", "H1", "H10", "J", "J3" };
        var choice = MainForm.ChooseImportTaxiways(
            SayIntentionsTaxiRouteParser.Parse("J3, J, G, H1, G, H10, H, RWY35L, H10"),
            kmco, n => n, TrackPosition.OffTrack, () => Snap("2,J3,J,G,H10"),
            new[] { "J3", "J", "G", "H1", "G", "H10", "H" });

        Assert.Equal(new[] { "J3", "J", "G", "H10" }, choice.Taxiways);
        Assert.Equal(new[] { "H1", "H" }, choice.Plan!.Crossed);
    }

    [Fact]
    public void The_KBOS_departure_route_names_the_taxiway_that_crosses_three_runways_once()
    {
        // KBOS 2026-12-05, as measured: SayIntentions names N again after each runway N
        // crosses, and the press was off the track. The window got four "Via N" steps and
        // the route summary read "via E, E2, K, B, N, N, N, N" ([SITR-11]).
        string[] kbos = { "B", "E", "E2", "K", "N" };
        var choice = MainForm.ChooseImportTaxiways(
            SayIntentionsTaxiRouteParser.Parse("E, E2, K, B, N, RWY15R, N, RWY15L, N, RWY22R, N, RWY22L"),
            kbos, n => n, TrackPosition.OffTrack,
            () => throw new InvalidOperationException("every name resolves: nothing to snap"),
            new[] { "E", "E2", "K", "B", "N" });

        Assert.Equal(new[] { "E", "E2", "K", "B", "N" }, choice.Taxiways);
    }

    private static List<TaxiAssistForm.ExternalHoldShort> HoldShortsOn(
        string taxiRoute, string snap, params (string After, string Runway)[] holdShorts)
    {
        var (choice, _) = Choose(taxiRoute, TrackPosition.AtStart, snap);
        return MainForm.MapHoldShortsToRoute(
            holdShorts.Select(h => new MainForm.ClearanceHoldShort(h.After, h.Runway)).ToList(),
            choice.Taxiways, choice.Plan);
    }

    [Fact]
    public void A_hold_short_after_a_left_out_taxiway_lands_on_the_taxiway_it_was_crossed_from()
    {
        // Seated: T, A, C. The controller's "B" is the crossing on A.
        var mapped = HoldShortsOn("T, A, B, A, C", "T,A,C", ("B", "27"));

        Assert.Equal(new TaxiAssistForm.ExternalHoldShort(1, "27"), Assert.Single(mapped));
    }

    [Fact]
    public void Hold_shorts_after_both_mentions_of_the_taxiway_around_a_crossing_both_land_on_it()
    {
        var mapped = HoldShortsOn("T, A, B, A, C", "T,A,C", ("A", "09"), ("A", "27"), ("C", "17L"));

        Assert.Equal(
            new[]
            {
                new TaxiAssistForm.ExternalHoldShort(1, "09"),
                new TaxiAssistForm.ExternalHoldShort(1, "27"),
                new TaxiAssistForm.ExternalHoldShort(2, "17L")
            },
            mapped);
    }

    [Fact]
    public void Hold_shorts_after_mentions_of_a_taxiway_named_again_all_land_on_its_one_step()
    {
        // Seated: B, T. SayIntentions names T again after each runway it crosses
        // ([SITR-11]); a hold-short after any of those mentions belongs to the one T step.
        var mapped = HoldShortsOn(
            "B, T, RWY15R, T, RWY22R, T, RWY22L", "B,T", ("T", "15R"), ("T", "22R"));

        Assert.Equal(
            new[]
            {
                new TaxiAssistForm.ExternalHoldShort(1, "15R"),
                new TaxiAssistForm.ExternalHoldShort(1, "22R")
            },
            mapped);
    }

    [Fact]
    public void A_hold_short_naming_a_taxiway_the_route_lacks_stays_unset()
    {
        var mapped = HoldShortsOn("T, A, B, A, C", "T,A,C", ("K", "27"));

        Assert.Equal(new TaxiAssistForm.ExternalHoldShort(-1, "27"), Assert.Single(mapped));
    }

    [Fact]
    public void Two_hold_shorts_given_after_one_mention_of_a_left_out_taxiway_land_together()
    {
        // "… B, hold short of runways 09 and 27": the second takes the first one's place.
        var (choice, _) = Choose("T, A, B, A, C", TrackPosition.AtStart, "T,A,C");

        var mapped = MainForm.MapHoldShortsToRoute(
            new[]
            {
                new MainForm.ClearanceHoldShort("B", "09"),
                new MainForm.ClearanceHoldShort("B", "27") { SameMentionAsPrevious = true },
            },
            choice.Taxiways, choice.Plan);

        Assert.Equal(
            new[]
            {
                new TaxiAssistForm.ExternalHoldShort(1, "09"),
                new TaxiAssistForm.ExternalHoldShort(1, "27")
            },
            mapped);
    }

    [Fact]
    public void A_name_the_scenery_lacks_does_not_shift_where_the_hold_shorts_land()
    {
        // W7 is not at this airport and the track has no stretch to fill it from. Seated: T, A, C.
        var mapped = HoldShortsOn("T, W7, A, B, A, C", "T,A,C", ("W7", "04"), ("B", "27"), ("C", "17L"));

        Assert.Equal(
            new[]
            {
                new TaxiAssistForm.ExternalHoldShort(-1, "04"),
                new TaxiAssistForm.ExternalHoldShort(1, "27"),
                new TaxiAssistForm.ExternalHoldShort(2, "17L")
            },
            mapped);
    }

    [Fact]
    public void Hold_shorts_after_two_crossings_along_one_taxiway_both_land_on_it()
    {
        // Seated: T, A, D.
        var mapped = HoldShortsOn("T, A, B, A, C, A, D", "T,A,D", ("B", "09"), ("C", "27"), ("D", "17L"));

        Assert.Equal(
            new[]
            {
                new TaxiAssistForm.ExternalHoldShort(1, "09"),
                new TaxiAssistForm.ExternalHoldShort(1, "27"),
                new TaxiAssistForm.ExternalHoldShort(2, "17L")
            },
            mapped);
    }

    [Fact]
    public void A_hold_short_after_a_crossing_that_a_late_press_takes_as_behind_stays_unset()
    {
        // A limit of [SITR-9], pinned: pressed on A before B is crossed, the cut takes
        // "A, B" as behind ([SITR-5]). B is then not among the names ahead, and the
        // hold-short is reported instead of being placed.
        var (choice, _) = Choose("A, B, A, C", TrackPosition.Along, "A,C");

        var mapped = MainForm.MapHoldShortsToRoute(
            new[] { new MainForm.ClearanceHoldShort("B", "27") }, choice.Taxiways, choice.Plan);

        Assert.Equal(new[] { "A", "C" }, choice.Taxiways);
        Assert.Equal(new TaxiAssistForm.ExternalHoldShort(-1, "27"), Assert.Single(mapped));
    }

    [Fact]
    public void Without_a_taxi_route_plan_the_hold_shorts_map_as_before()
    {
        var holdShorts = new[] { new MainForm.ClearanceHoldShort("C", "27"), new MainForm.ClearanceHoldShort("K", "09") };
        string[] taxiways = { "A", "C" };

        Assert.Equal(
            MainForm.MapHoldShortsToTaxiways(holdShorts, taxiways),
            MainForm.MapHoldShortsToRoute(holdShorts, taxiways, null));
    }

    // --- The log fields ----------------------------------------------------------------

    private const string FullRoute = "RWY24, T, B9, X, Y, C, RWY09, D, RWY27, E, W7, RWY17L";
    private const string FullSnap = "HAWKER,B2,B,C,D,E";

    private const string FullRouteFieldsBeforeAgreement =
        "source=taxiRoute disagreed=False " +
        "taxiRouteRaw='RWY24, T, B9, X, Y, C, RWY09, D, RWY27, E, W7, RWY17L' " +
        "routeRunways=[lead:24;dest:17L;mid:09,27] trackPosition=Along " +
        "aliasResolved=[B9>HAWKER] trackFilled=[X+Y>B2+B] cutBehind=[T] crossed=[] unresolved=[W7] ";

    [Fact]
    public void A_left_out_taxiway_is_logged_and_the_agreement_still_walks_every_name()
    {
        // The transcript names B too: it agrees with what SayIntentions listed, not with
        // what was seated.
        string log = Log("T, A, B, A, C", TrackPosition.AtStart, "T,A,C", new[] { "T", "A", "B", "A", "C" });

        Assert.Contains("cutBehind=[] crossed=[B] unresolved=[] ", log);
        Assert.EndsWith("clearanceAgrees=true", log);
    }

    [Fact]
    public void A_left_out_name_is_logged_as_SayIntentions_wrote_it()
    {
        // This scenery lists B9 as HAWKER.
        string log = Log("A, B9, A", TrackPosition.AtStart, "A", Array.Empty<string>());

        Assert.Contains("aliasResolved=[B9>HAWKER] ", log);
        Assert.Contains("crossed=[B9] ", log);
    }

    [Fact]
    public void A_taxi_route_import_logs_alias_fill_cut_unresolved_and_agreement()
    {
        // T is behind the aircraft: the agreement walk still sees it.
        string log = Log(FullRoute, TrackPosition.Along, FullSnap, new[] { "T", "C", "E" });

        Assert.Equal(FullRouteFieldsBeforeAgreement + "clearanceAgrees=true", log);
    }

    [Fact]
    public void A_real_disagreement_logs_false()
    {
        string log = Log(FullRoute, TrackPosition.Along, FullSnap, new[] { "E", "C" });

        Assert.Equal(FullRouteFieldsBeforeAgreement + "clearanceAgrees=false", log);
    }

    [Fact]
    public void A_transcript_with_no_taxiway_logs_a_dash()
    {
        string log = Log(FullRoute, TrackPosition.Along, FullSnap, Array.Empty<string>());

        Assert.Equal(FullRouteFieldsBeforeAgreement + "clearanceAgrees=-", log);
    }

    [Fact]
    public void A_late_press_agrees_with_the_clearance_it_followed()
    {
        string log = Log("A5, A, R, K, Q", TrackPosition.Along, "R,K,Q",
            new[] { "A5", "A", "R", "K", "Q" });

        Assert.Contains("cutBehind=[A5,A] ", log);
        Assert.EndsWith("clearanceAgrees=true", log);
    }

    [Fact]
    public void A_fallback_import_logs_empty_plan_fields()
    {
        string log = Log(null, TrackPosition.AtStart, "A,C", ClearanceAC);

        Assert.Equal(
            "source=geometry disagreed=False taxiRouteRaw='' " +
            "routeRunways=[lead:-;dest:-;mid:-] trackPosition=AtStart " +
            "aliasResolved=[] trackFilled=[] cutBehind=[] crossed=[] unresolved=[] clearanceAgrees=-", log);
    }

    [Fact]
    public void An_unusable_taxi_route_logs_its_tokens_on_the_fallback_source()
    {
        string log = Log("X, Y", TrackPosition.AtStart, "A,B,C,D,E,T", ClearanceAC);

        Assert.StartsWith("source=clearance disagreed=True taxiRouteRaw='X, Y' ", log);
        Assert.Contains("unresolved=[X,Y] ", log);
        Assert.EndsWith("clearanceAgrees=-", log);
    }

    [Fact]
    public void Logged_values_stay_on_one_line_and_inside_their_quotes()
    {
        string log = Log("T,\r\nW'7\tZ", TrackPosition.NoTrack, "A", Array.Empty<string>());

        Assert.Contains("taxiRouteRaw='T,  W\"7 Z' ", log);
        Assert.Contains("unresolved=[W\"7 Z] ", log);
        Assert.DoesNotContain('\n', log);
        Assert.DoesNotContain('\r', log);
        Assert.DoesNotContain('\t', log);
    }

    [Fact]
    public void A_long_raw_route_is_cut_at_300_characters()
    {
        string raw = new string('A', 400);

        string log = Log(raw, TrackPosition.NoTrack, "A", Array.Empty<string>());

        Assert.Contains($"taxiRouteRaw='{new string('A', 299)}…' ", log);
    }
}
