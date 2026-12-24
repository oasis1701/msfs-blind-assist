// A clearance to a stand must not send the pilot out along a taxiway and straight back.
//
// CYVR (FSDT), 2026-12-24, "M5, M, J, INNER, JB" to Gate 53: the scenery names every apron lane INNER, in
// pieces that do not meet, and JB meets the last of them beyond the gate. The route joined the first INNER
// piece it came to off J, ran to its end, turned 160 degrees and came back over J to the piece that leads on;
// then it drove 160 m past the gate to touch JB and turned 180 degrees there. 3,015 m; now 2,602.
//
// Equator fixture: metres = degrees x 111132, x east and y north.
//   J  s(0,600) - j1(0,400) - j2(0,300) - j3(0,200) south.
//   I  a dead-end piece j1 - (60,340) - (100,320), and the lane that leads on j3 - (60,190) - (300,190) - (500,190)
//      - (700,190). An unnamed link (100,320) - (40,310) - j2 lets a gap chain back onto J.
//   K  (700,190) - (700,400): met only at the lane's far end.
//   west of J the lane goes on to (-150,200), with a second stand at (-150,300).
//   the stand at (500,300), its unnamed lead-in from (500,190).
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class TaxiRouterOutAndBackTests
{
    private const double M = 111132.0;

    private static TaxiPath P(double x1, double y1, double x2, double y2, string name) => new()
    {
        StartLat = y1 / M, StartLon = x1 / M, EndLat = y2 / M, EndLon = x2 / M,
        Name = name, Type = "T", StartType = "N", EndType = "N", Width = 75.0,
    };

    private static readonly TaxiGraph Field = TaxiGraph.Build(new List<TaxiPath>
    {
        P(0, 600, 0, 400, "J"), P(0, 400, 0, 300, "J"), P(0, 300, 0, 200, "J"),
        P(0, 400, 60, 340, "I"), P(60, 340, 100, 320, "I"),
        P(100, 320, 40, 310, ""), P(40, 310, 0, 300, ""),
        P(0, 200, 60, 190, "I"), P(60, 190, 300, 190, "I"), P(300, 190, 500, 190, "I"), P(500, 190, 700, 190, "I"),
        P(700, 190, 700, 400, "K"),
        P(0, 200, -150, 200, "I"), P(-150, 200, -150, 300, ""),
        P(500, 190, 500, 300, ""),
    }, new List<ParkingSpot>(), new List<StartPosition>(), new List<Runway>());

    private static int NodeAt(double x, double y)
        => Field.Nodes.Values.OrderBy(n => TaxiGraph.FastDistanceMeters(y / M, x / M, n.Latitude, n.Longitude)).First().NodeId;

    private static List<int> Route(bool toRunway, double endX, double endY, params string[] clearance)
    {
        var r = new TaxiRouter(Field).FindConstrainedPath(NodeAt(0, 600), NodeAt(endX, endY), clearance.ToList(), toRunway)!;
        Assert.Null(r.ConstrainedFallbackReason);
        return r.Segments.Select(s => s.ToNode.NodeId).Prepend(r.Segments[0].FromNode.NodeId).ToList();
    }

    private static readonly int[] Direct =
    {
        NodeAt(0, 600), NodeAt(0, 400), NodeAt(0, 300), NodeAt(0, 200), NodeAt(60, 190), NodeAt(300, 190), NodeAt(500, 190), NodeAt(500, 300),
    };

    [Fact]
    public void The_next_taxiway_is_joined_where_it_leads_on_not_at_its_dead_end_piece()
        => Assert.Equal(Direct, Route(false, 500, 300, "J", "I"));

    [Fact]
    public void A_last_taxiway_beyond_the_stand_does_not_send_the_route_past_it_and_back()
        => Assert.Equal(Direct, Route(false, 500, 300, "J", "I", "K"));

    [Fact]
    public void A_last_taxiway_the_other_way_along_the_lane_is_not_driven_to_at_all()   // no first edge out and back either
        => Assert.Equal(new[] { NodeAt(0, 600), NodeAt(0, 400), NodeAt(0, 300), NodeAt(0, 200), NodeAt(-150, 200), NodeAt(-150, 300) },
            Route(false, -150, 300, "J", "I", "K"));

    [Fact]
    public void A_last_taxiway_the_stand_is_really_on_is_still_driven()
    {
        var ids = Route(false, 700, 400, "J", "I", "K");
        Assert.Equal(NodeAt(700, 400), ids[^1]);
        Assert.Contains(NodeAt(700, 190), ids);
    }

    [Fact]
    public void A_leg_up_to_a_hold_line_is_not_a_stand()   // KMSP, holding point A to 30L: 1.2 km became a 2.6 km loop
        => Assert.Contains(NodeAt(700, 190), new TaxiRouter(Field).FindConstrainedPath(NodeAt(0, 600), NodeAt(500, 300),
            new List<string> { "J", "I", "K" }, intermediateLeg: true)!.Segments.Select(s => s.ToNode.NodeId));

    [Fact]
    public void A_runway_clearance_still_ends_along_its_last_taxiway()
        => Assert.Equal(NodeAt(700, 400), Route(true, 500, 300, "J", "I", "K")[^1]);   // [RTE-17]: the last taxiway says where to hold
}
