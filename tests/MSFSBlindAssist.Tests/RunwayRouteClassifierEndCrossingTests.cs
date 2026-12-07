// A taxiway that passes a runway's END between two of that runway's own hold lines is a crossing of it
// for the hold pass ([HLD-27]; owner ruling 2026-12-05). Measured at KBOS: taxiway N meets the axis of
// runway 15L/33R 27 m beyond the pavement end, between two hold nodes both named "runway 15L at N".
// The classifier counts it only when asked (holdLineEndCrossings): the router, the landing guard, the
// route start and the briefing keep the pavement-only reading.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using static MSFSBlindAssist.Tests.RunwayFixture;

namespace MSFSBlindAssist.Tests;

public class RunwayRouteClassifierEndCrossingTests
{
    private const string Line = "runway 15L at N";

    // 15L's pavement end at east 0, the runway running east from it; 98 ft wide as at KBOS.
    private static TaxiGraph.RunwayCenterline Runway() => EastWest("15L", "33R", lengthM: 785.0, halfWidthM: 15.0);

    private static TaxiNode Hold(int id, double eastM, double northM, string name = Line)
        => Node(id, eastM, northM, TaxiNodeType.HoldShort, name);

    private static TaxiNode NearLine => Hold(3, 8, 83);
    private static TaxiNode FarLine => Hold(7, -64, -76);

    // Taxiway N as fs2024 has it, in metres from 15L's pavement end, north side to south side round the end.
    private static TaxiNode[] RoundTheEnd(TaxiNode near, TaxiNode far) => new[]
    {
        Node(1, 62, 237), Node(2, 10, 90), near, Node(4, -5, 46), Node(5, -27, -0.1), Node(6, -34, -16), far,
        Node(8, -68, -84), Node(9, -164, -285),
    };

    private static List<RunwayPassage> EndCrossings(params TaxiNode[] nodes)
        => RunwayRouteClassifier.Classify(nodes, RunwayShape.For(Runway()), holdLineEndCrossings: true);

    [Fact]
    public void A_taxiway_round_the_runway_end_between_its_two_hold_lines_is_a_crossing()
    {
        var passage = Assert.Single(EndCrossings(RoundTheEnd(NearLine, FarLine)));

        Assert.Equal(RunwayEventKind.Crossing, passage.Kind);
        Assert.Equal(3, passage.EntryIndex);      // the last node before the route changes side
        Assert.Equal(-1, passage.FirstOnIndex);   // never on the pavement
        Assert.Equal(4, passage.ExitIndex);       // the first node on the far side
        Assert.Equal(4, passage.ReachIndex);
        Assert.Equal("15L", passage.Designator);
        // Where the route meets the extended centerline: 27 m beyond the pavement end.
        Assert.Equal(Lat(0), passage.MeetLat, 6);
        Assert.Equal(Lon(-27), passage.MeetLon, 5);
    }

    [Fact]
    public void Flown_the_other_way_it_is_a_crossing_too()
    {
        var nodes = RoundTheEnd(NearLine, FarLine);
        Array.Reverse(nodes);

        var passage = Assert.Single(EndCrossings(nodes));

        Assert.Equal(RunwayEventKind.Crossing, passage.Kind);
        Assert.Equal(4, passage.EntryIndex);
        Assert.Equal(5, passage.ExitIndex);
        Assert.Equal("15L", passage.Designator);
    }

    [Fact]
    public void It_is_nothing_unless_asked_for()
    {
        var nodes = RoundTheEnd(NearLine, FarLine);

        Assert.Empty(RunwayRouteClassifier.Classify(nodes, RunwayShape.For(Runway())));
        Assert.Empty(RunwayRouteClassifier.ClassifyAll(nodes, new[] { Runway() }));
    }

    [Fact]
    public void Without_a_hold_line_on_each_side_it_is_nothing()
    {
        Assert.Empty(EndCrossings(RoundTheEnd(NearLine, Node(7, -64, -76))));
        Assert.Empty(EndCrossings(RoundTheEnd(Node(3, 8, 83), FarLine)));
        Assert.Empty(EndCrossings(RoundTheEnd(Node(3, 8, 83), Node(7, -64, -76))));
    }

    [Fact]
    public void A_hold_line_of_another_runway_is_no_line_of_this_one()
    {
        Assert.Empty(EndCrossings(RoundTheEnd(NearLine, Hold(7, -64, -76, "runway 04L at N"))));
        Assert.Empty(EndCrossings(RoundTheEnd(Hold(3, 8, 83, "runway 04L at N"), FarLine)));
        // A bare holding-point name names no runway at all.
        Assert.Empty(EndCrossings(RoundTheEnd(NearLine, Hold(7, -64, -76, "N2"))));
    }

    [Fact]
    public void The_reciprocal_designator_names_the_same_runway()
    {
        var passage = Assert.Single(EndCrossings(RoundTheEnd(NearLine, Hold(7, -64, -76, "runway 33R at N"))));

        Assert.Equal("15L", passage.Designator);   // the end the route passes, whatever the far line is called
    }

    [Fact]
    public void An_ils_hold_line_counts_as_a_hold_line()
    {
        var far = Node(7, -64, -76, TaxiNodeType.ILSHoldShort, Line);

        Assert.Single(EndCrossings(RoundTheEnd(NearLine, far)));
    }

    [Fact]
    public void A_hold_line_on_the_extended_centerline_stands_on_neither_side()
    {
        // 10 m off the axis on a runway 15 m to its edge: in line with the pavement, so on no side of it.
        Assert.Empty(EndCrossings(RoundTheEnd(NearLine, Hold(7, -64, -10))));
    }

    [Fact]
    public void A_hold_line_far_back_along_the_route_does_not_count()
    {
        // 100 m from the runway, but 330 m of taxiway before the route changes side.
        var nodes = new[]
        {
            Hold(1, 300, 100), Node(2, 150, 95), Node(3, 8, 83), Node(4, -5, 46), Node(5, -27, -0.1), Node(6, -34, -16),
            FarLine, Node(8, -68, -84),
        };

        Assert.Empty(EndCrossings(nodes));
    }

    [Fact]
    public void A_hold_line_far_from_the_runway_does_not_count()
    {
        // 60 m of taxiway either side of the axis, but 200 m beyond the end: a line named for the runway only
        // because it is the nearest one (KLAX B17).
        var nodes = new[]
        {
            Node(1, -200, 200), Hold(2, -200, 100, "runway 15L"), Node(3, -200, 40), Node(4, -200, -40),
            Hold(5, -200, -100, "runway 15L"), Node(6, -200, -200),
        };

        Assert.Empty(EndCrossings(nodes));
    }

    [Fact]
    public void A_route_wavering_over_the_extended_centerline_is_one_crossing()
    {
        var nodes = new[]
        {
            Node(1, 10, 90), NearLine, Node(4, -5, 46), Node(5, -27, 0.2), Node(6, -40, -0.2), Node(7, -50, 0.3),
            Node(8, -55, -5), Node(9, -60, -40), Hold(10, -64, -76), Node(11, -68, -84),
        };

        var passage = Assert.Single(EndCrossings(nodes));

        Assert.Equal(3, passage.EntryIndex);
        Assert.Equal(4, passage.ExitIndex);
    }

    [Fact]
    public void From_the_near_line_onto_the_runway_is_only_the_entry()
    {
        // KBOS's own lead-in: off N just short of the axis and onto the pavement.
        var nodes = new[] { Node(1, 10, 90), NearLine, Node(4, -5, 46), Node(5, 7, 17), Node(6, 30, 0.2) };

        var passage = Assert.Single(EndCrossings(nodes));

        Assert.Equal(RunwayEventKind.Entry, passage.Kind);
        Assert.Equal(4, passage.FirstOnIndex);
    }

    [Fact]
    public void Across_the_pavement_between_two_hold_lines_stays_the_one_crossing_it_was()
    {
        var overNodes = new[] { Hold(1, 100, 83), Node(2, 100, 10), Node(3, 100, -10), Hold(4, 100, -83) };
        var onePassage = Assert.Single(EndCrossings(overNodes));
        Assert.Equal(RunwayEventKind.Crossing, onePassage.Kind);
        Assert.Equal(1, onePassage.FirstOnIndex);
        Assert.False(onePassage.RoundTheEnd);

        // One edge from line to line over the pavement: the crossing the classifier always found.
        var jumped = Assert.Single(EndCrossings(Hold(1, 100, 83), Hold(2, 100, -83)));
        Assert.Equal(RunwayEventKind.Crossing, jumped.Kind);
        Assert.Equal(0, jumped.EntryIndex);
        Assert.Equal(1, jumped.ExitIndex);
        Assert.False(jumped.RoundTheEnd);
    }

    [Fact]
    public void The_passage_says_it_goes_round_the_end()
        => Assert.True(Assert.Single(EndCrossings(RoundTheEnd(NearLine, FarLine))).RoundTheEnd);

    [Fact]
    public void Two_copies_of_the_runway_give_one_crossing()
    {
        // KBOS carries two centerlines per runway (two scenery layers).
        var passages = RunwayRouteClassifier.ClassifyAll(
            RoundTheEnd(NearLine, FarLine), new[] { Runway(), Runway() }, holdLineEndCrossings: true);

        Assert.Single(passages);
    }

    [Fact]
    public void Two_copies_that_disagree_about_the_pavement_end_still_give_one_crossing()
    {
        // The second layer's pavement begins 40 m further out, so the taxiway runs over ITS pavement where it
        // passes beyond the end of the first: one meeting read two ways, over the same stretch of route.
        var longer = Runway();
        longer.Lon1 = longer.PavementLon1 = Lon(-40);

        var passages = RunwayRouteClassifier.ClassifyAll(
            RoundTheEnd(NearLine, FarLine), new[] { Runway(), longer }, holdLineEndCrossings: true);

        Assert.Single(passages);
    }

    [Fact]
    public void An_entry_from_the_far_line_is_a_second_passage_and_not_a_copy_of_the_end_crossing()
    {
        // The far line is where the end crossing ends and where the route then goes onto the pavement from.
        var nodes = new[]
        {
            Node(1, 62, 237), Hold(2, 8, 83), Node(3, -20, 20), Hold(4, -30, -40), Node(5, 40, -5), Node(6, 300, 0),
            Node(7, 300, -140),
        };

        var passages = RunwayRouteClassifier.ClassifyAll(nodes, new[] { Runway(), Runway() }, holdLineEndCrossings: true);

        Assert.Equal(2, passages.Count);
        Assert.True(passages[0].RoundTheEnd);
        Assert.Equal(3, passages[0].ExitIndex);
        Assert.Equal(RunwayEventKind.Entry, passages[1].Kind);
        Assert.Equal(3, passages[1].EntryIndex);
    }

    [Fact]
    public void A_regular_crossing_and_an_end_crossing_come_back_in_route_order()
    {
        // Round the end of 15L first, then across 04L further on.
        var other = NorthSouth("04L", "22R", eastM: -400, fromNorthM: -1500, toNorthM: 1500);
        var nodes = RoundTheEnd(NearLine, FarLine).Concat(new[] { Node(10, -340, -300), Node(11, -460, -320) }).ToArray();

        var passages = RunwayRouteClassifier.ClassifyAll(nodes, new[] { other, Runway() }, holdLineEndCrossings: true);

        Assert.Equal(new[] { "15L", "04L" }, passages.Select(p => p.Designator));
    }
}
