// Tests for the two pure steps of the SayIntentions taxi import that sit in MainForm:
// which source the taxiway sequence comes from (ChooseImportTaxiways) and the log fields
// that record it (FormatImportRouteLogFields). Inline values only, never a real
// flight.json ([SIR-5]).

using MSFSBlindAssist;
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

    // --- The log fields ----------------------------------------------------------------

    private const string FullRoute = "RWY24, T, B9, X, Y, C, RWY09, D, RWY27, E, W7, RWY17L";
    private const string FullSnap = "HAWKER,B2,B,C,D,E";

    private const string FullRouteFieldsBeforeAgreement =
        "source=taxiRoute disagreed=False " +
        "taxiRouteRaw='RWY24, T, B9, X, Y, C, RWY09, D, RWY27, E, W7, RWY17L' " +
        "routeRunways=[lead:24;dest:17L;mid:09,27] trackPosition=Along " +
        "aliasResolved=[B9>HAWKER] trackFilled=[X+Y>B2+B] cutBehind=[T] unresolved=[W7] ";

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
            "aliasResolved=[] trackFilled=[] cutBehind=[] unresolved=[] clearanceAgrees=-", log);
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
