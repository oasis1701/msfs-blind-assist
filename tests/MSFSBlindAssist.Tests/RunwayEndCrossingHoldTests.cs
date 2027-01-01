// The hold for a runway passed round its END between its two hold lines ([HLD-27]; owner ruling 2026-12-05):
// the automatic pass stops at the near line, a pilot's Hold short of that runway is honored, and a Cross step
// clears it as the crossing it is. Shape: KBOS, taxiway N round the end of runway 15L/33R to 22R and 22L.
// The landing guard keeps the pavement-only reading.

using System.IO;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using static MSFSBlindAssist.Tests.RunwayFixture;
using UserRunwayHoldResult = MSFSBlindAssist.Navigation.RouteRunwayCrossings.UserRunwayHoldResult;

namespace MSFSBlindAssist.Tests;

public class RunwayEndCrossingHoldTests
{
    private const string Line = "runway 15L at N";

    // 15L's pavement end at east 0, the runway running east from it; 98 ft wide as at KBOS.
    private static TaxiGraph.RunwayCenterline Runway() => EastWest("15L", "33R", lengthM: 785.0, halfWidthM: 15.0);

    // Taxiway N in metres from 15L's pavement end: the near hold line is node index 2, the far one index 6.
    private static TaxiRoute RoundTheEnd()
    {
        var route = RouteOf(
            Node(1, 62, 237), Node(2, 10, 90), Node(3, 8, 83, TaxiNodeType.HoldShort, Line), Node(4, -5, 46),
            Node(5, -27, -0.1), Node(6, -34, -16), Node(7, -64, -76, TaxiNodeType.HoldShort, Line),
            Node(8, -68, -84), Node(9, -164, -285));
        foreach (var segment in route.Segments) segment.TaxiwayName = "N";
        return route;
    }

    [Fact]
    public void The_pass_stops_at_the_near_hold_line()
    {
        var route = RoundTheEnd();

        var ev = Assert.Single(Pass(route, new[] { Runway() }));

        Assert.True(route.Segments[1].IsHoldShortPoint);
        Assert.Equal(Line, route.Segments[1].HoldShortRunway);
        Assert.All(route.Segments.Where((_, i) => i != 1), s => Assert.False(s.IsHoldShortPoint));
        Assert.Null(route.StartHoldRunway);
        Assert.Equal(RunwayEventKind.Crossing, ev.Kind);
        Assert.Equal("15L", ev.Designator);
        Assert.True(ev.Held);
        Assert.Equal(2, ev.StopNodeIndex);
        Assert.Equal(4, ev.ReachNodeIndex);
        Assert.Equal("N", ev.Location);
    }

    [Fact]
    public void The_summary_names_it_among_the_crossings()
    {
        var route = RoundTheEnd();

        Pass(route, new[] { Runway() });

        Assert.Equal("crossing runway 15L at N", RouteRunwayCrossings.DescribeRunwayEvents(route.RunwayEvents));
    }

    [Fact]
    public void Two_copies_of_the_runway_place_one_stop()
    {
        var route = RoundTheEnd();

        Assert.Single(Pass(route, new[] { Runway(), Runway() }));
        Assert.Equal(1, route.Segments.Count(s => s.IsHoldShortPoint));
    }

    [Fact]
    public void A_pilots_hold_short_of_that_runway_is_honored()
    {
        var route = RoundTheEnd();
        var runway = Runway();

        var result = RouteRunwayCrossings.ApplyUserRunwayHold(
            route, runway, new[] { runway }, "15L", runStartSegmentIndex: 0, out var placed);

        Assert.Equal(UserRunwayHoldResult.Held, result);
        Assert.True(route.Segments[1].IsHoldShortPoint);
        Assert.Equal("runway 15L", route.Segments[1].HoldShortRunway);
        Assert.NotNull(placed);
        Assert.Equal(RunwayEventKind.Crossing, placed!.Kind);
        Assert.Equal(2, placed.StopNodeIndex);
    }

    [Fact]
    public void A_pilots_hold_short_at_the_taxiway_binds_to_it()
    {
        var route = RoundTheEnd();
        var runway = Runway();

        var result = RouteRunwayCrossings.ApplyUserRunwayHold(
            route, runway, new[] { runway }, "33R", runStartSegmentIndex: 0, out _, aircraft: null, at: "N");

        Assert.Equal(UserRunwayHoldResult.Held, result);
        Assert.True(route.Segments[1].IsHoldShortPoint);
    }

    [Fact]
    public void A_cross_step_clears_it_as_a_crossing_and_not_as_a_line_passed()
    {
        var route = RoundTheEnd();
        Pass(route, new[] { Runway() });

        var outcome = ClearedCrossingHolds.Apply(route, new[] { new ClearedCrossing("15L") }, recalculation: false);

        var applied = Assert.Single(outcome.Applied);
        Assert.Equal(3, applied.StopNodeId);   // the near hold line's node
        Assert.Empty(outcome.PastHoldLine);
        Assert.Empty(outcome.NotOnRoute);
        Assert.Equal("cleared across runway 15L at N", RouteRunwayCrossings.DescribeRunwayEvents(route.RunwayEvents));
    }

    [Fact]
    public void An_aircraft_already_past_the_near_line_is_not_stopped_behind_itself()
    {
        var route = RoundTheEnd();
        // On the stretch between the near line and the axis, 20 m past the line.
        var aircraft = new RouteRunwayCrossings.AircraftPosition(Lat(64), Lon(1.5), MayStartHeld: false);

        var ev = Assert.Single(Pass(route, new[] { Runway() }, aircraft: aircraft));

        Assert.False(ev.Held);
        Assert.True(ev.Passed);
        Assert.All(route.Segments, s => Assert.False(s.IsHoldShortPoint));
    }

    // A recalculation starts the route at the nearest node, on the approach the near line itself, and never starts
    // held. The only node left before the axis lies between the runway's two hold lines: clear of the pavement, but
    // inside what the near line guards, so it is never the stop. The crossing is reported as not held instead.
    [Fact]
    public void A_recalculated_route_starting_at_the_near_line_gets_no_stop_between_the_lines()
    {
        var route = RouteOf(
            Node(3, 8, 83, TaxiNodeType.HoldShort, Line), Node(4, -5, 46), Node(5, -27, -0.1), Node(6, -34, -16),
            Node(7, -64, -76, TaxiNodeType.HoldShort, Line), Node(8, -68, -84), Node(9, -164, -285));
        // 4 m short of the near line, taxiing toward it.
        var aircraft = new RouteRunwayCrossings.AircraftPosition(Lat(87), Lon(9), MayStartHeld: false);

        var ev = Assert.Single(Pass(route, new[] { Runway() }, aircraft: aircraft));

        Assert.True(ev.RoundTheEnd);
        Assert.False(ev.Held);
        Assert.False(ev.Passed);
        Assert.All(route.Segments, s => Assert.False(s.IsHoldShortPoint));
        Assert.Null(route.StartHoldRunway);
    }

    // The same route once the aircraft is 20 m past that line: passed, never reported as a missing hold.
    [Fact]
    public void A_recalculated_route_starting_at_a_near_line_already_passed_reports_it_passed()
    {
        var route = RouteOf(
            Node(3, 8, 83, TaxiNodeType.HoldShort, Line), Node(4, -5, 46), Node(5, -27, -0.1), Node(6, -34, -16),
            Node(7, -64, -76, TaxiNodeType.HoldShort, Line), Node(8, -68, -84), Node(9, -164, -285));
        var aircraft = new RouteRunwayCrossings.AircraftPosition(Lat(64), Lon(1.5), MayStartHeld: false);

        var ev = Assert.Single(Pass(route, new[] { Runway() }, aircraft: aircraft));

        Assert.False(ev.Held);
        Assert.True(ev.Passed);
        Assert.All(route.Segments, s => Assert.False(s.IsHoldShortPoint));
    }

    // Another stop between the two lines ends the search for the near line. The end crossing does not share it: a
    // stop there would be "hold short of runway 15L" past that runway's own line.
    [Fact]
    public void A_stop_between_the_lines_is_not_shared_by_the_end_crossing()
    {
        var route = RoundTheEnd();
        route.Segments[2].IsHoldShortPoint = true;   // ends at node 4, between the near line and the axis
        route.Segments[2].HoldShortRunway = "N2";

        var ev = Assert.Single(Pass(route, new[] { Runway() }));

        Assert.False(ev.Held);
        Assert.Equal("N2", route.Segments[2].HoldShortRunway);
        Assert.False(route.Segments[1].IsHoldShortPoint);
    }

    // The destination runway passed round its end on the way to its entrance: that is held and named as the crossing
    // it is. Only the route's own arrival onto the runway is left to the destination hold.
    [Fact]
    public void An_end_crossing_of_the_destination_runway_is_held_before_its_entrance()
    {
        var route = RouteOf(
            Node(1, 62, 237), Node(2, 10, 90), Node(3, 8, 83, TaxiNodeType.HoldShort, Line), Node(4, -5, 46),
            Node(5, -27, -0.1), Node(6, -34, -16), Node(7, -64, -76, TaxiNodeType.HoldShort, Line),
            Node(8, -20, -30), Node(9, 20, 0), Node(10, 300, 0));
        foreach (var segment in route.Segments) segment.TaxiwayName = "N";

        var ev = Assert.Single(Pass(route, new[] { Runway() }, destination: "Runway 15L"));

        Assert.Equal(RunwayEventKind.Crossing, ev.Kind);
        Assert.True(ev.RoundTheEnd);
        Assert.True(ev.Held);
        Assert.Equal("15L", ev.Designator);
        Assert.Equal(2, ev.StopNodeIndex);
        Assert.Equal(1, route.Segments.Count(s => s.IsHoldShortPoint));
        Assert.Equal("crossing runway 15L at N", RouteRunwayCrossings.DescribeRunwayEvents(route.RunwayEvents));
    }

    // The far hold line is also the last node before the route goes onto the runway's pavement: two meetings of the
    // one runway that share a node, not two centerline copies' readings of one meeting. Both are held.
    [Fact]
    public void An_entry_of_the_runway_from_the_far_line_is_kept_beside_the_end_crossing()
    {
        var route = RouteOf(
            Node(1, 62, 237), Node(2, 8, 83, TaxiNodeType.HoldShort, Line), Node(3, -20, 20),
            Node(4, -30, -40, TaxiNodeType.HoldShort, Line), Node(5, 40, -5), Node(6, 300, 0), Node(7, 300, -140));

        var events = Pass(route, new[] { Runway() });

        Assert.Equal(2, events.Count);
        Assert.True(events[0].RoundTheEnd);
        Assert.Equal(RunwayEventKind.Crossing, events[0].Kind);
        Assert.Equal(1, events[0].StopNodeIndex);   // the near line
        Assert.False(events[1].RoundTheEnd);
        Assert.Equal(RunwayEventKind.Entry, events[1].Kind);
        Assert.Equal(3, events[1].StopNodeIndex);   // the far line
        Assert.True(route.Segments[0].IsHoldShortPoint);
        Assert.True(route.Segments[2].IsHoldShortPoint);
    }

    // After "Stop. Hold short of runway 15L at N." and Continue, the guard names the line just ahead. It is the
    // stop of a crossing, so "Crossing runway 15L at N.", never "Passing the runway 15L at N hold line." ([HLD-29];
    // measured at OIII, D round the end of 29R). The far line stays a line passed, as after any crossing.
    [Fact]
    public void The_guard_calls_the_near_line_a_crossing_and_the_far_line_a_line_passed()
    {
        var route = RoundTheEnd();
        var runways = new[] { Runway() };
        Pass(route, runways);

        // By the pavement alone neither line is followed by a runway ([HLD-14]).
        Assert.False(TaxiGuidanceManager.RouteReachesRunwayAfter(route.Segments, 2, 3, runways));
        Assert.False(TaxiGuidanceManager.RouteReachesRunwayAfter(route.Segments, 6, 7, runways));
        Assert.True(TaxiGuidanceManager.PlannedLineIsACrossing(route, 2, 3, runways));
        Assert.False(TaxiGuidanceManager.PlannedLineIsACrossing(route, 6, 7, runways));
    }

    [Fact]
    public void The_event_and_its_stop_are_marked_as_an_end_crossing()
    {
        var route = RoundTheEnd();
        Pass(route, new[] { Runway() });

        Assert.True(Assert.Single(route.RunwayEvents).RoundTheEnd);
        Assert.True(RouteRunwayCrossings.IsEndCrossingStop(route, holdNodeId: 3));
        Assert.False(RouteRunwayCrossings.IsEndCrossingStop(route, holdNodeId: 7));    // the far line
        Assert.False(RouteRunwayCrossings.IsEndCrossingStop(route, holdNodeId: 99));   // not on the route
        Assert.False(RouteRunwayCrossings.IsEndCrossingStop(null, holdNodeId: 3));
    }

    [Fact]
    public void A_pilots_hold_short_of_it_is_marked_as_an_end_crossing_too()
    {
        var route = RoundTheEnd();
        var runway = Runway();

        RouteRunwayCrossings.ApplyUserRunwayHold(route, runway, new[] { runway }, "15L", runStartSegmentIndex: 0, out var placed);

        Assert.True(placed!.RoundTheEnd);
    }

    [Fact]
    public void The_stop_of_a_crossing_over_the_pavement_is_not_an_end_crossing_stop()
    {
        var route = RouteOf(
            Node(1, 300, 140), Node(2, 300, 83, TaxiNodeType.HoldShort, Line), Node(3, 300, 0),
            Node(4, 300, -83, TaxiNodeType.HoldShort, Line), Node(5, 300, -140));
        var runways = new[] { Runway() };

        var ev = Assert.Single(Pass(route, runways));

        Assert.True(ev.Held);
        Assert.False(ev.RoundTheEnd);
        Assert.False(RouteRunwayCrossings.IsEndCrossingStop(route, holdNodeId: 2));
        // The guard calls it a crossing by the pavement, as it always did.
        Assert.True(TaxiGuidanceManager.PlannedLineIsACrossing(route, 1, 2, runways));
    }

    [Fact]
    public void The_guard_asks_that_question_for_its_wording()
    {
        string manager = File.ReadAllText(Path.Combine(RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.cs"));

        Assert.Contains("bool crossing = PlannedLineIsACrossing(pick.Value.NodeId);", manager);
        Assert.Contains("SpeakNow(crossing ? $\"Crossing {", manager);
        Assert.Contains("hold line.\")", manager);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("MSFSBlindAssist.sln not found above the test output.");
    }

    [Fact]
    public void The_landing_guard_does_not_count_it()
    {
        var route = RoundTheEnd();

        Assert.False(RolloutRunwayReCrossing.RouteReCrossesRunway(route.Segments, 0, Runway(), aircraft: null));
    }
}
