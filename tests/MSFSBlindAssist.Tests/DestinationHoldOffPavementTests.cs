// A runway destination's stop is never left standing on runway pavement when a clear node lies behind it
// (TaxiGuidanceManager.LatestClearStop), up to 400 m of route. EIDW 16 is reached over runway 10L/28R: its only clear node is 242 m back,
// past the 200 m the search looked, so the pilot was told "Stop. Hold short of Runway 16 and runway 28R." on 28R.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

public class DestinationHoldOffPavementTests
{
    private static readonly RunwayShape[] Runway = { RunwayShape.For(new TaxiGraph.RunwayCenterline
    {
        Name1 = "09", Name2 = "27", Lat1 = 50.0, Lon1 = 0.0, Lat2 = 50.0, Lon2 = 0.042, HalfWidthMeters = 30,
        PavementLat1 = 50.0, PavementLon1 = 0.0, PavementLat2 = 50.0, PavementLon2 = 0.042, PavementHalfWidthMeters = 30,
    }) };

    // One leg per item: how far its end is from the centreline, and its length.
    private static List<TaxiRouteSegment> Route(params (double OffM, double LengthM)[] legs)
        => legs.Select((l, i) => new TaxiRouteSegment
        {
            FromNode = new TaxiNode { NodeId = i + 1 },
            ToNode = new TaxiNode { NodeId = i + 2, Latitude = 50.0 - l.OffM / 111_320.0, Longitude = 0.02 },
            TaxiwayName = "N4", DistanceMeters = l.LengthM, TurnDirection = "straight",
        }).ToList();

    [Fact]
    public void A_stop_reached_along_another_runway_moves_back_to_the_line_before_it()
    {
        var route = Route((100, 23), (0, 156), (0, 9), (0, 11), (0, 14), (0, 8), (0, 44));   // EIDW N4
        Assert.Equal(0, TaxiGuidanceManager.LatestClearStop(route, 6, Runway, out double back));
        Assert.Equal(242, back, 3);
    }

    [Fact]
    public void A_shallow_entry_that_runs_beside_the_pavement_moves_back_to_its_clear_node()
    {
        // KPDX 28R at A5: off the pavement, but inside the clear margin, for most of the way.
        var route = Route((58, 52), (45, 45), (36, 49), (35, 41), (8, 52), (3, 54), (1, 48), (0, 17), (0, 94));
        Assert.Equal(1, TaxiGuidanceManager.LatestClearStop(route, 8, Runway, out double back));
        Assert.Equal(355, back, 3);
    }

    [Fact]
    public void The_walk_back_is_bounded()
        => Assert.Equal(-1, TaxiGuidanceManager.LatestClearStop(Route((100, 23), (0, 380), (0, 44)), 2, Runway, out _));

    [Fact]
    public void A_near_clear_node_is_taken_as_before()
        => Assert.Equal(1, TaxiGuidanceManager.LatestClearStop(Route((200, 50), (90, 60), (0, 70), (0, 20)), 3, Runway, out _));

    // EIDW 16 from N4: north-west up N4, left along 28R, left again onto 16. By the two headings alone it is a right turn.
    [Fact]
    public void The_turn_onto_the_runway_is_the_way_the_stub_goes()
    {
        var stub = new[] { (53.434720, -6.257270), (53.436010, -6.258190), (53.436100, -6.258480), (53.436480, -6.260900) };
        Assert.InRange(TaxiGuidanceManager.TurnAlongStub(stub, 336.0, 157.0), -200, -160);
        // Mirrored: right all the way.
        var mirrored = stub.Select(p => (p.Item1, -12.516 - p.Item2)).ToArray();
        Assert.InRange(TaxiGuidanceManager.TurnAlongStub(mirrored, 24.0, 203.0), 160, 200);
        // An ordinary entry straight ahead keeps the plain heading difference.
        Assert.Equal(-90, TaxiGuidanceManager.TurnAlongStub(new[] { (50.0, 0.0), (50.001, 0.0) }, 0.0, 270.0), 1);
    }
}
