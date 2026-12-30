// The end of a runway the incursion guard names. The scenery names each painted hold line after the runway end
// nearer to it, so one runway has lines called 12R and lines called 30L. OMDB, 2026-12-26: "Stop. Hold short of
// runway 30L", then, across the very same line, "Crossing runway 12R at K7." and "Passing the runway 12R at M10B
// hold line.". The guard now says the end the route was announced with.

using System.IO;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

public class IncursionGuardRunwayNameTests
{
    private static TaxiRoute RouteAcross(params string[] designators) => new()
    {
        RunwayEvents = designators
            .Select(d => new TaxiRouteRunwayEvent { Kind = RunwayEventKind.Crossing, Designator = d }).ToList(),
    };

    [Theory]
    [InlineData("runway 12R at K7", "runway 30L at K7")]
    [InlineData("runway 12R at M10B", "runway 30L at M10B")]
    [InlineData("runway 12R", "runway 30L")]
    [InlineData("M10B, Runway 12R", "M10B, Runway 30L")]
    public void A_line_of_a_runway_the_route_crosses_is_called_by_the_end_the_route_was_told_with(
        string scenery, string said)
        => Assert.Equal(said, RouteRunwayCrossings.AsTheRouteNames(RouteAcross("30L"), "Runway 30R", scenery));

    [Fact]
    public void So_is_a_line_of_the_runway_taxied_to()
        => Assert.Equal("runway 30R at M13",
            RouteRunwayCrossings.AsTheRouteNames(RouteAcross("30L"), "Runway 30R", "runway 12L at M13"));

    [Fact]
    public void An_unpadded_scenery_name_is_the_same_runway()
        => Assert.Equal("runway 22R at D5",
            RouteRunwayCrossings.AsTheRouteNames(RouteAcross("22R"), null, "runway 4L at D5"));

    [Fact]
    public void Each_runway_of_a_shared_line_is_named_on_its_own()
        => Assert.Equal("runway 27 and runway 01",
            RouteRunwayCrossings.AsTheRouteNames(RouteAcross("27"), null, "runway 09 and runway 01"));

    [Theory]
    // A name the route itself used stays, whatever else it used.
    [InlineData("runway 12R at K7", "12R", "30L")]
    // The parallel runway is another runway.
    [InlineData("runway 12L at M13", "30L")]
    // No event, and a line that names no runway.
    [InlineData("runway 12R at K7")]
    [InlineData("runway", "30L")]
    [InlineData("A5", "30L")]
    public void Any_other_line_keeps_the_scenerys_name(string scenery, params string[] crossed)
        => Assert.Equal(scenery, RouteRunwayCrossings.AsTheRouteNames(RouteAcross(crossed), "Gate F 23", scenery));

    [Fact]
    public void Without_a_route_the_scenerys_name_is_said()
        => Assert.Equal("runway 12R at K7", RouteRunwayCrossings.AsTheRouteNames(null, null, "runway 12R at K7"));

    // LROP 08R/26L at H (2026-12-27): the line is painted farther from the runway than the scenery's naming reaches, so
    // the scenery calls it plain "H". The route stops there for "runway 08R at H"; "Crossing H." named no runway.
    private static TaxiRoute RouteStoppingAt(int nodeId, string? label, string? placedLabel = null) => new()
    {
        Segments =
        {
            new() { ToNode = new TaxiNode { NodeId = 2 }, HoldShortRunway = "runway 17 at A" },
            new() { ToNode = new TaxiNode { NodeId = nodeId }, HoldShortRunway = label, PlacedHoldLabel = placedLabel },
        },
        RunwayEvents = { new TaxiRouteRunwayEvent { Kind = RunwayEventKind.Crossing, Designator = "08R" } },
    };

    [Theory]
    [InlineData("H", "runway 08R at H", null, "runway 08R at H")]
    // Cleared by Continue: the label as it was placed.
    [InlineData("H", null, "runway 08R at H", "runway 08R at H")]
    // The end the route was told with, whichever name is used.
    [InlineData("H", "runway 26L at H", null, "runway 08R at H")]
    // A scenery name that names a runway stays the scenery's.
    [InlineData("runway 26L at H2", "runway 17 at H", null, "runway 08R at H2")]
    // The route names no runway there either.
    [InlineData("H", "H", null, "H")]
    [InlineData("H", null, null, "H")]
    public void A_line_the_scenery_names_without_its_runway_is_called_as_the_routes_own_stop(
        string scenery, string? label, string? placedLabel, string said)
        => Assert.Equal(said,
            RouteRunwayCrossings.LineAsTheRouteNames(RouteStoppingAt(3, label, placedLabel), "Runway 35", 3, scenery));

    [Fact]
    public void Another_lines_stop_never_lends_its_runway()
    {
        Assert.Equal("H", RouteRunwayCrossings.LineAsTheRouteNames(RouteStoppingAt(3, "runway 08R at H"), null, 4, "H"));
        Assert.Equal("H", RouteRunwayCrossings.LineAsTheRouteNames(null, null, 3, "H"));
    }

    // EDDF 25L at M17: the scenery paints a line 49 m before the one the route stops at, under the same name. "Hold
    // short runway 25L at M17 in 60 metres. Slow down. Passing the runway 25L at M17 hold line." sounds as if the stop
    // were already behind.
    [Theory]
    [InlineData("runway 25L at M17", 3, true)]
    // Another line, and the stop looked for is another node or none.
    [InlineData("runway 25L at M16", 3, false)]
    [InlineData("runway 25L at M17", 2, false)]
    [InlineData("runway 25L at M17", -1, false)]
    public void A_line_named_like_the_next_stop_is_not_said_to_be_passed(string said, int stopNodeId, bool expected)
    {
        var segments = new List<TaxiRouteSegment>
        {
            new() { ToNode = new TaxiNode { NodeId = 2 } },
            new() { ToNode = new TaxiNode { NodeId = 3 }, IsHoldShortPoint = true, HoldShortRunway = "runway 25L at M17" },
        };

        Assert.Equal(expected, TaxiGuidanceManager.IsNamedLikeTheNextStop(said, segments, 0, stopNodeId));
        // The stop behind the aircraft is no longer the next one.
        Assert.False(TaxiGuidanceManager.IsNamedLikeTheNextStop(said, segments, 2, stopNodeId));
    }

    // The guard's sentences are pinned from its source.
    [Fact]
    public void Only_the_passing_sentence_gives_way_to_the_next_stop()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.cs"));

        Assert.Contains("bool crossing = PlannedLineIsACrossing(pick.Value.NodeId);", source);
        Assert.Contains("bool theNextStopsName = !crossing && _route != null && IsNamedLikeTheNextStop(said, _route.Segments, "
            + "_currentSegmentIndex,", source);
    }

    [Fact]
    public void The_guard_says_that_name_in_every_sentence()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.cs"));

        Assert.Contains("RouteRunwayCrossings.LineAsTheRouteNames(_route, _route?.DestinationName, pick.Value.NodeId, rwy)", source);
        Assert.Contains("$\"Crossing {said}.\"", source);
        Assert.Contains("$\"Passing the {said} hold line.\"", source);
        Assert.Equal(2, source.Split("$\"Warning: approaching {said}, off route.\"").Length - 1);
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }
}
