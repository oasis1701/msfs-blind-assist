// A Cross step whose runway the route never crosses, but whose hold line it passes (KBOS 2026-11-28: "cross runway
// 15L, continue via N", N passing beyond the end of 15L): ClearedCrossingHolds.Apply matches it to that line as
// Outcome.PastHoldLine, never a crossing ([HLD-14]). Pure: no stop is added or removed, nothing is cleared.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using static MSFSBlindAssist.Tests.RunwayFixture;

namespace MSFSBlindAssist.Tests;

public class ClearedCrossingPastHoldLineTests
{
    private const string Line = "runway 15L at N";

    // Node 2 is the hold line; the route runs on past it.
    private static TaxiRoute LineAt(string? label, int lineId = 2, int startId = 1)
        => RouteOf(Node(startId, 0, 0), Node(lineId, 0, 100, TaxiNodeType.HoldShort, label), Node(lineId + 1, 0, 200));

    private static ClearedCrossingHolds.Outcome Cross(TaxiRoute route, ClearedCrossing request, bool recalculation = false)
        => ClearedCrossingHolds.Apply(route, new[] { request }, recalculation);

    [Fact]
    public void A_passed_hold_line_matches_the_request_and_is_not_applied_or_missing()
    {
        var outcome = Cross(LineAt(Line), new ClearedCrossing("15L"));

        var match = Assert.Single(outcome.PastHoldLine);
        Assert.Empty(outcome.NotOnRoute);
        Assert.Empty(outcome.Applied);
        Assert.Equal(Line, match.Label);
        Assert.Equal(2, match.Crossing.ReachNodeId);
        Assert.Equal(0, match.Crossing.StopNodeId);
        Assert.Equal(1, match.Crossing.NearNodeId);
        Assert.Equal("15L", match.Crossing.Runway);
    }

    [Fact]
    public void A_line_two_nodes_in_has_the_node_before_it_as_its_near_node()
    {
        var route = RouteOf(Node(1, 0, 0), Node(2, 0, 50), Node(3, 0, 100, TaxiNodeType.HoldShort, Line), Node(4, 0, 200));
        var match = Assert.Single(Cross(route, new ClearedCrossing("15L")).PastHoldLine);
        Assert.Equal(3, match.Crossing.ReachNodeId);
        Assert.Equal(2, match.Crossing.NearNodeId);
    }

    [Fact]
    public void Either_end_of_the_runway_matches()
    {
        var outcome = Cross(LineAt(Line), new ClearedCrossing("33R"));
        Assert.Single(outcome.PastHoldLine);
        Assert.Empty(outcome.NotOnRoute);
    }

    [Fact]
    public void An_ils_hold_short_node_counts_too()
    {
        var route = RouteOf(Node(1, 0, 0), Node(2, 0, 100, TaxiNodeType.ILSHoldShort, Line), Node(3, 0, 200));
        Assert.Single(Cross(route, new ClearedCrossing("15L")).PastHoldLine);
    }

    [Fact]
    public void The_first_of_two_lines_is_the_match()
    {
        var route = RouteOf(Node(1, 0, 0), Node(2, 0, 100, TaxiNodeType.HoldShort, "runway 15L at N"), Node(3, 0, 200),
            Node(4, 0, 300, TaxiNodeType.HoldShort, "runway 15L at P"), Node(5, 0, 400));
        var match = Assert.Single(Cross(route, new ClearedCrossing("15L")).PastHoldLine);
        Assert.Equal(2, match.Crossing.ReachNodeId);
        Assert.Equal("runway 15L at N", match.Label);
    }

    [Fact]
    public void A_place_names_the_line()
    {
        Assert.Single(Cross(LineAt(Line), new ClearedCrossing("15L", At: "N")).PastHoldLine);
        Assert.Single(Cross(LineAt(Line), new ClearedCrossing("15L", At: " n ")).PastHoldLine);
    }

    [Fact]
    public void A_place_that_is_a_different_line_is_not_a_match()
    {
        var outcome = Cross(LineAt("runway 15L at K"), new ClearedCrossing("15L", At: "N"));
        Assert.Empty(outcome.PastHoldLine);
        Assert.Single(outcome.NotOnRoute);
    }

    [Fact]
    public void A_place_skips_to_the_later_line_that_has_it()
    {
        var route = RouteOf(Node(1, 0, 0), Node(2, 0, 100, TaxiNodeType.HoldShort, "runway 15L at K"), Node(3, 0, 200),
            Node(4, 0, 300, TaxiNodeType.HoldShort, "runway 15L at N"), Node(5, 0, 400));
        var match = Assert.Single(Cross(route, new ClearedCrossing("15L", At: "N")).PastHoldLine);
        Assert.Equal(4, match.Crossing.ReachNodeId);
    }

    [Fact]
    public void A_node_place_matches_only_that_node()
    {
        Assert.Single(Cross(LineAt(Line), new ClearedCrossing("15L", AtNodeId: 2)).PastHoldLine);

        var other = Cross(LineAt(Line), new ClearedCrossing("15L", AtNodeId: 9));
        Assert.Empty(other.PastHoldLine);
        Assert.Single(other.NotOnRoute);
    }

    [Fact]
    public void A_route_with_no_line_of_the_runway_stays_not_on_route()
    {
        var outcome = Cross(LineAt("runway 09 at N"), new ClearedCrossing("15L"));
        Assert.Empty(outcome.PastHoldLine);
        Assert.Single(outcome.NotOnRoute);
        Assert.Equal("The route does not cross runway 15L.", ClearedCrossingHolds.WarningFor(outcome));
    }

    [Fact]
    public void A_non_hold_node_with_the_label_is_not_a_line()
    {
        var route = RouteOf(Node(1, 0, 0), Node(2, 0, 100, TaxiNodeType.Normal, Line), Node(3, 0, 200));
        Assert.Single(Cross(route, new ClearedCrossing("15L")).NotOnRoute);
    }

    [Fact]
    public void The_start_node_never_counts()
    {
        var route = RouteOf(Node(1, 0, 0, TaxiNodeType.HoldShort, Line), Node(2, 0, 100), Node(3, 0, 200));
        var outcome = Cross(route, new ClearedCrossing("15L"));
        Assert.Empty(outcome.PastHoldLine);
        Assert.Single(outcome.NotOnRoute);
    }

    [Fact]
    public void A_route_that_crosses_the_runway_never_gets_a_past_hold_line()
    {
        var route = LineAt(Line);
        route.RunwayEvents.Add(new TaxiRouteRunwayEvent { Kind = RunwayEventKind.Crossing, Designator = "15L", StopNodeIndex = -1, ReachNodeIndex = 2 });

        var outcome = Cross(route, new ClearedCrossing("15L"));

        Assert.Empty(outcome.PastHoldLine);
        Assert.Empty(outcome.NotOnRoute);
    }

    [Fact]
    public void A_route_that_enters_the_runway_never_gets_a_past_hold_line()
    {
        // An Entry (onto the pavement and off on the same side) has a held stop at its hold line: it is not "past" it.
        var route = LineAt(Line);
        route.RunwayEvents.Add(new TaxiRouteRunwayEvent { Kind = RunwayEventKind.Entry, Designator = "15L", Held = true, StopNodeIndex = 1, ReachNodeIndex = 2 });

        var outcome = Cross(route, new ClearedCrossing("15L"));

        Assert.Empty(outcome.PastHoldLine);
        Assert.Single(outcome.NotOnRoute);
    }

    [Fact]
    public void An_event_of_another_runway_does_not_stop_the_match()
    {
        var route = LineAt(Line);
        route.RunwayEvents.Add(new TaxiRouteRunwayEvent { Kind = RunwayEventKind.Crossing, Designator = "09", StopNodeIndex = -1, ReachNodeIndex = 2 });
        Assert.Single(Cross(route, new ClearedCrossing("15L")).PastHoldLine);
    }

    [Fact]
    public void The_routes_last_node_never_matches()
    {
        // The destination hold, or a leg's end: the line is the route's last node.
        var route = RouteOf(Node(1, 0, 0), Node(2, 0, 100), Node(3, 0, 200, TaxiNodeType.HoldShort, Line));
        Assert.Null(ClearedCrossingHolds.HoldLinePassed(route, new ClearedCrossing("15L")));
        var outcome = Cross(route, new ClearedCrossing("15L"));
        Assert.Empty(outcome.PastHoldLine);
        Assert.Single(outcome.NotOnRoute);
    }

    [Fact]
    public void A_match_is_used_once_the_cursor_reaches_its_line_and_drops_its_step()
    {
        var route = RouteOf(Node(1, 0, 0), Node(2, 0, 50), Node(3, 0, 100, TaxiNodeType.HoldShort, Line), Node(4, 0, 200));
        var record = ClearedCrossingHolds.HoldLinePassed(route, new ClearedCrossing("15L", SeqIndex: 0))!.Crossing;
        var steps = new[]
        {
            new ClearanceStep(ClearanceStepKind.Via, ClearanceTargetKind.Taxiway, "N"),
            new ClearanceStep(ClearanceStepKind.Cross, ClearanceTargetKind.Runway, "15L"),
        };
        var none = Array.Empty<ClearedCrossing>();

        // The line is route node 2: before it (cursor 1) the record is kept, at it (cursor 2) it is used.
        Assert.Null(ClearedCrossingHolds.WithoutPassedNoStop(new[] { record }, route, 1));
        Assert.Empty(Assert.IsType<List<ClearedCrossing>>(ClearedCrossingHolds.WithoutPassedNoStop(new[] { record }, route, 2)));

        // Not yet used: the Cross step stays. Used: it goes.
        Assert.Equal(steps, ClearanceTrim.Remaining(steps, 0, true, none, none, none, Array.Empty<ClearanceHold>(), false));
        var remaining = ClearanceTrim.Remaining(steps, 0, true, none, new[] { record }, none, Array.Empty<ClearanceHold>(), false);
        Assert.Equal(new[] { steps[0] }, remaining);
    }

    [Fact]
    public void A_recalculation_never_fills_it()
    {
        var outcome = Cross(LineAt(Line), new ClearedCrossing("15L"), recalculation: true);
        Assert.Empty(outcome.PastHoldLine);
        Assert.Empty(outcome.NotOnRoute);
    }

    [Fact]
    public void The_warning_is_empty_when_only_a_hold_line_was_matched()
    {
        var outcome = Cross(LineAt(Line), new ClearedCrossing("15L"));
        Assert.Single(outcome.PastHoldLine);
        Assert.Equal("", ClearedCrossingHolds.WarningFor(outcome));
    }

    [Fact]
    public void A_shared_label_matches_by_the_part_that_names_the_runway()
    {
        var route = LineAt("runway 09 at K and runway 15L at N");
        Assert.Single(Cross(route, new ClearedCrossing("15L", At: "N")).PastHoldLine);
        Assert.Single(Cross(route, new ClearedCrossing("09", At: "K")).PastHoldLine);
        Assert.Single(Cross(route, new ClearedCrossing("15L", At: "K")).NotOnRoute);
    }

    [Fact]
    public void The_sentence_names_the_line()
    {
        var one = new ClearedCrossingHolds.PastHoldLineMatch(new ClearedCrossing("15L"), Line);
        var two = new ClearedCrossingHolds.PastHoldLineMatch(new ClearedCrossing("04R"), " runway 04R at P ");

        Assert.Equal("Past the runway 15L at N hold line.", ClearedCrossingCallouts.PastHoldLineAtCalculate(new[] { one }));
        Assert.Equal("Past the runway 15L at N hold line. Past the runway 04R at P hold line.",
            ClearedCrossingCallouts.PastHoldLineAtCalculate(new[] { one, two }));
        Assert.Equal("", ClearedCrossingCallouts.PastHoldLineAtCalculate(null));
        Assert.Equal("", ClearedCrossingCallouts.PastHoldLineAtCalculate(Array.Empty<ClearedCrossingHolds.PastHoldLineMatch>()));
    }

    [Fact]
    public void The_log_line_names_the_runway()
    {
        var withMatch = ClearedCrossingHolds.DescribeForLog(Cross(LineAt(Line), new ClearedCrossing("15L")));
        Assert.Contains("pastHoldLine=15L", withMatch);

        var without = ClearedCrossingHolds.DescribeForLog(Cross(LineAt("runway 09 at N"), new ClearedCrossing("15L")));
        Assert.Contains("pastHoldLine=(none)", without);
    }

    [Fact]
    public void The_positional_constructor_still_defaults_it_to_empty()
    {
        var outcome = new ClearedCrossingHolds.Outcome(new List<ClearedCrossing>(), new List<ClearedCrossing>(), new List<ClearedCrossing>());
        Assert.Empty(outcome.PastHoldLine);
    }
}
