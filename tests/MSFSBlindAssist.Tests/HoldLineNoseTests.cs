using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

/// <summary>What the aircraft's nose takes off the distance to a hold line [HLD-30].</summary>
public class HoldLineNoseTests
{
    // The nose in front of its wheel: 0.35 of the distance, never under 1 m or over 5 m. An unknown distance changes nothing.
    [Theory]
    [InlineData(null, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(-3.0, 0.0)]
    [InlineData(1.5, 2.5)]
    [InlineData(10.0, 13.5)]
    [InlineData(27.7, 32.7)]
    public void The_nose_is_a_little_ahead_of_its_wheel(double? wheel, double ahead)
        => Assert.Equal(ahead, HoldLineNose.AheadMetres(wheel), 6);

    [Theory]
    [InlineData("runway 09 at L", 30.0)]
    [InlineData("holding point L2", 30.0)]
    [InlineData(null, 30.0)]
    [InlineData("taxiway B", 0.0)]
    [InlineData(" Taxiway B", 0.0)]
    public void A_taxiway_stop_is_set_back_already(string? label, double nose)
        => Assert.Equal(nose, HoldLineNose.AtStop(30.0, label));

    // Coming off the runway to a line beyond it, the aircraft goes on to the line itself: a nose before it its tail is on the runway.
    [Theory]
    [InlineData(false, 30.0)]
    [InlineData(true, 0.0)]
    public void A_line_come_to_from_its_runway_is_the_positions(bool offItsRunway, double nose)
        => Assert.Equal(nose, HoldLineNose.AtStop(30.0, "runway 11 at B", offItsRunway));

    // The runway runs east-west through 0, the line is 100 m north of it. Which side the aircraft comes from is the route's to say: an
    // A350-1000 swinging wide in the turn before the line stood nearer the runway than it, counted as coming off that runway, and
    // was not held at "Stop." (KATL N to D). The first point up the route clearly nearer or farther than the line decides.
    [Theory]
    [InlineData(-40.0, false, 0.0, 300.0, 0.0, 200.0)]                // down to the line, the aircraft past it
    [InlineData(-3.0, false, 300.0, 102.0, 100.0, 101.0, 0.0, 130.0)] // along a parallel taxiway, then down to it
    [InlineData(-60.0, true, 0.0, -200.0, 0.0, 0.0)]                  // across the runway to the line beyond it
    [InlineData(-60.0, true, 0.0, 0.0, 0.0, 99.0)]                    // the same, the last piece 1 m long
    [InlineData(5.0, false, 0.0, -200.0, 0.0, 0.0)]                   // there, no longer nearer the runway than the line
    [InlineData(-3.0, true, 300.0, 100.0)]                            // the route does not say: where the aircraft is
    [InlineData(-60.0, true, 0.0, -200.0, 0.0, 130.0, 10.0, 130.0)]   // across, a little beyond the line and back to it (KMIA K2)
    [InlineData(-3.0, false, 900.0, -200.0, 900.0, 300.0, 0.0, 300.0)] // across it elsewhere, a kilometre before
    [InlineData(-1.0, false, 700.0, -100.0, 700.0, 104.0, 600.0, 102.0)] // the same, then 600 m level with the line (KPVD A to 34)
    public void Coming_off_the_lines_runway_is_the_routes_to_say(double aircraftBehindLine, bool comesOffIt, params double[] eastNorth)
    {
        var points = Enumerable.Range(0, eastNorth.Length / 2).Select(i => (eastNorth[2 * i], eastNorth[2 * i + 1])).Append((0.0, 100.0)).ToArray();
        var route = Route(points);
        Assert.Equal(comesOffIt, HoldLineNose.ComesOffItsRunway(route, route.Count - 1, RunwayShape.For(RunwayFixture.EastWest()),
            RunwayFixture.Lat(100 + aircraftBehindLine), RunwayFixture.Lon(20)));
    }

    // Navdata's line for 09 at VABB B lies on the runway: the way there leads over its pavement, and still comes down to the line.
    [Fact]
    public void A_line_on_the_runway_is_not_come_to_from_it()
    {
        var route = Route((0, 60), (100, 20), (200, 5));
        Assert.False(HoldLineNose.ComesOffItsRunway(route, 1, RunwayShape.For(RunwayFixture.EastWest()), RunwayFixture.Lat(3), RunwayFixture.Lon(185)));
    }

    // Straight ahead the nose crosses the line, whatever is left of the route round the corner (EDDM A8 to 08L: "in 20 metres" with the
    // nose 6 m over it). Only within 60 m of the line's node, only going toward the runway (along a parallel taxiway a few metres behind
    // the line the way is the route's), and only on the last stretch: in a U-turn with 180 m of route left the nose swings across the
    // line's height too, and the hold there was lifted by a Continue that led off the pavement (LLBG R3 to K).
    [Theory]
    [InlineData(22, 152.7, 180, 20.0, true)]
    [InlineData(22, 125, 180, 0.0, true)]      // the nose over it
    [InlineData(20, 128.3, 150, 0.0, true)]    // over it on a slant, 36 m beside the node: 28.3 m of the 32.7 point at the runway
    [InlineData(5, 152.7, 180, 19.0, false)]   // 5 m beside the route: the route's own way, at a line across a slanted taxiway too
    [InlineData(57, 152.7, 180, 20.0, true)]   // 57 m beside the node, swinging wide of a hairpin (KATL N to D)
    [InlineData(70, 152.7, 180, 20.0, false)]  // 70 m: not at this line
    [InlineData(80, 106, 270, 40.0, false)]    // along the runway, 6 m farther from it than the line
    [InlineData(22, 152.7, 180, 20.0, false, 180)]
    public void The_line_straight_ahead_counts(double east, double north, double heading, double metres, bool straight, double position = 55)
    {
        var way = HoldLineNose.ToLine(Route((300, 140), (0, 140), (0, 100)), 1, RunwayFixture.Lat(north), RunwayFixture.Lon(east), heading,
            32.7, position, RunwayShape.For(RunwayFixture.EastWest()));
        Assert.Equal(straight, way.HeadsForTheLine);
        if (straight) Assert.Equal(metres, way.Metres, 0.3);
        else Assert.True(way.Metres > metres, $"{way}");
    }

    // Stopped at "Stop." with the nose along the runway, the straight way is gone and the route's is long (KPHL E to E4, 28 m, the nose
    // 16.5 m from the line): how near the line the nose is counts, whichever way it points.
    [Theory]
    [InlineData(40, 116.5, 270, 16.5)]
    [InlineData(20, 90, 270, 0.0)]              // over it
    [InlineData(120, 116.5, 270, null)]         // 87 m beside the node: at another line
    public void How_near_the_line_the_nose_is(double east, double north, double heading, double? metres)
    {
        double? near = HoldLineNose.MetresShortOf(RunwayShape.For(RunwayFixture.EastWest()), N(1, 0, 100), RunwayFixture.Lat(north), RunwayFixture.Lon(east), heading, 32.7);
        Assert.Equal(metres == null, near == null);
        if (metres is { } expected) Assert.Equal(expected, near!.Value, 0.3);
    }

    // The Hold short key at the line a route starts at: the nose counts as far as it points there.
    [Theory]
    [InlineData(180, 17.3)]
    [InlineData(90, 50.0)]
    [InlineData(0, 50.0)]
    [InlineData(120, 33.65)]
    public void To_a_point_the_nose_counts_as_far_as_it_points_there(double heading, double metres)
        => Assert.Equal(metres, HoldLineNose.MetresTo(N(1, 0, 100), RunwayFixture.Lat(150), RunwayFixture.Lon(0), heading, 32.7), 0.3);

    [Theory]
    [InlineData(0.0, 25.0, 25.0)]
    [InlineData(2.5, 25.0, 25.0)]
    [InlineData(32.7, 25.0, 40.7)]
    [InlineData(32.7, 12.0, 40.7)]
    [InlineData(2.5, 12.0, 12.0)]
    public void The_hold_only_ever_comes_earlier(double nose, double datum, double rolling)
        => Assert.Equal(rolling, HoldLineNose.CaptureMetres(nose, datum), 6);

    private static TaxiNode N(int id, double east, double north) => new() { NodeId = id, Latitude = RunwayFixture.Lat(north), Longitude = RunwayFixture.Lon(east) };

    private static List<TaxiRouteSegment> Route(params (double East, double North)[] points)
    {
        var nodes = points.Select((p, i) => N(i + 1, p.East, p.North)).ToList();
        return nodes.Zip(nodes.Skip(1), (a, b) => new TaxiRouteSegment
        {
            FromNode = a, ToNode = b, DistanceMeters = TaxiGraph.FastDistanceMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude),
        }).ToList();
    }

    private static HoldLineNose.Way Way(List<TaxiRouteSegment> route, double east, double north, double heading, double nose, double position)
        => HoldLineNose.ToLine(route, route.Count - 1, RunwayFixture.Lat(north), RunwayFixture.Lon(east), heading, nose, position);

    [Fact]
    public void On_a_straight_taxiway_the_nose_has_its_own_length_less_to_go()
    {
        var way = Way(Route((0, 0), (0, 100), (0, 200)), 0, 120, 0, 32.7, 80);
        Assert.Equal(47.3, way.Metres, 0.3);
        Assert.Equal(0.0, way.AsideMetres, 0.3);
        Assert.Equal(80, Way(Route((0, 0), (0, 100), (0, 200)), 0, 120, 0, 0, 80).Metres);
    }

    // North up a parallel taxiway, then 90 degrees right onto a connector 40 m long. Before the corner the nose is beyond it, straight
    // ahead, and no nearer the line; turned onto the connector it is a nose nearer.
    [Fact]
    public void Before_a_corner_the_nose_is_not_a_nose_nearer_the_line()
    {
        var route = Route((0, 0), (0, 200), (40, 200));
        Assert.InRange(Way(route, 0, 190, 0, 32.7, 50).Metres, 39.5, 50);
        Assert.InRange(Way(route, 0, 200, 90, 32.7, 40).Metres, 7.0, 7.6);
    }

    // Cutting the corner of a bend the aircraft points at the line 45 degrees off the last piece (KPDX A2 to 10L): how far the nose
    // still has to go is measured from the nose, whichever way it points.
    [Fact]
    public void Cutting_a_bend_the_nose_is_measured_where_it_is()
    {
        var route = Route((0, 0), (0, 100), (30, 130), (80, 130));
        var way = Way(route, 15, 100, 45, 32.7, 81);
        Assert.InRange(way.Metres, 38, 46);
        Assert.InRange(way.AsideMetres, 0, 10);
    }

    // Rolling on past the connector: 60 m beyond the corner nothing says the line is near.
    [Fact]
    public void Past_the_connector_the_nose_is_as_far_as_it_really_is()
    {
        var way = Way(Route((0, 0), (0, 200), (40, 200)), 0, 230, 0, 32.7, 75);
        Assert.InRange(way.Metres, 70, 75);
        Assert.True(way.AsideMetres > HoldLineNose.MaxAsideMetres);
    }

    // Over the line the nose has nothing left, never a distance growing again.
    [Fact]
    public void Over_the_line_nothing_is_left()
        => Assert.Equal(0.0, Way(Route((0, 0), (0, 200)), 0, 180, 0, 32.7, 20).Metres, 0.01);
}
