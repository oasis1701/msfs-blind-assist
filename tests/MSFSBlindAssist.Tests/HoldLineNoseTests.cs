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
    [InlineData(null, 30.0)]
    [InlineData(40.0, 30.0)]
    [InlineData(0.0, 30.0)]
    [InlineData(-0.1, 0.0)]
    [InlineData(-90.0, 0.0)]
    public void A_line_come_to_from_its_runway_is_the_positions(double? behindLine, double nose)
        => Assert.Equal(nose, HoldLineNose.AtStop(30.0, "runway 11 at B", behindLine));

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
