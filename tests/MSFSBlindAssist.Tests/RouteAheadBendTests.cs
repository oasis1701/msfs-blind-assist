// One bend is one turn notice (RouteAhead.BendAt). OTHH, 2026-12-26: taxiway WL turns 160 degrees
// left in eight corners of about 21 degrees, 20 m apart, and each corner had its own notice: "In 40
// metres, left." six times in 33 seconds, and never that the bend is a long one.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class RouteAheadBendTests
{
    private const double SharpDeg = 60.0;   // TaxiGuidanceManager.SHARP_TURN_ANGLE_DEG

    // A route from its pieces' names, lengths and bearings, with real node positions.
    private static List<TaxiRouteSegment> Route(params (string Taxiway, double Metres, double Bearing)[] pieces)
    {
        var route = new List<TaxiRouteSegment>();
        double lat = 25.27, lon = 51.60;
        int id = 1;
        var from = new TaxiNode { NodeId = id++, Latitude = lat, Longitude = lon };
        double? before = null;
        foreach (var (taxiway, metres, bearing) in pieces)
        {
            double rad = bearing * Math.PI / 180.0;
            lat += metres * Math.Cos(rad) / 111132.0;
            lon += metres * Math.Sin(rad) / (111132.0 * Math.Cos(lat * Math.PI / 180.0));
            var to = new TaxiNode { NodeId = id++, Latitude = lat, Longitude = lon };
            double turn = before is double b ? ((bearing - b + 540.0) % 360.0) - 180.0 : 0.0;
            route.Add(new TaxiRouteSegment
            {
                FromNode = from, ToNode = to, TaxiwayName = taxiway, DistanceMeters = metres, BearingDegrees = bearing,
                TurnAngleDegrees = turn, TurnDirection = Math.Abs(turn) < 20.0 ? "straight" : turn > 0 ? "right" : "left",
            });
            from = to;
            before = bearing;
        }
        return route;
    }

    private static List<TaxiRouteSegment> OthhWl() => Route(
        ("W1", 60, 338), ("WL", 23, 328), ("WL", 19, 302), ("WL", 19, 280), ("WL", 18, 259), ("WL", 21, 236),
        ("WL", 18, 215), ("WL", 19, 190), ("WL", 23, 169), ("W2", 47, 157), ("W2", 10, 166), ("W2", 25, 183));

    [Fact]
    public void The_corners_of_one_bend_are_one_bend_to_its_last_corner()
    {
        var bend = RouteAhead.BendAt(OthhWl(), 0, SharpDeg);

        Assert.Equal((7, "WL"), (bend.LastIndex, bend.Onto));   // the corner onto the last piece of WL; W2 is a second change
        Assert.Equal(-169.0, bend.TotalDegrees, 1.0);           // 338 round to 169
    }

    [Fact]
    public void A_bend_begins_and_ends_with_its_slighter_corners()
    {
        // OTHH W2 after WL: 17, 26, 24 and 16 degrees to the right.
        var route = Route(("W2", 47, 166), ("W2", 25, 183), ("W2", 19, 209), ("W2", 20, 233), ("W2", 38, 249));

        var bend = RouteAhead.BendAt(route, 1, SharpDeg);

        Assert.Equal((0, 3), (bend.FirstIndex, bend.LastIndex));
        Assert.Equal(83.0, bend.TotalDegrees, 1.0);
        Assert.Equal("", bend.Onto);                      // it stays on W2
    }

    [Fact]
    public void A_corner_the_other_way_is_a_turn_of_its_own()
    {
        var route = Route(("A", 60, 0), ("A", 20, 330), ("A", 20, 300), ("A", 20, 330), ("A", 60, 0));

        Assert.Equal(1, RouteAhead.BendAt(route, 0, SharpDeg).LastIndex);
    }

    [Fact]
    public void A_corner_farther_on_than_the_bend_gap_is_a_turn_of_its_own()
    {
        var route = Route(("A", 60, 0), ("A", RouteAhead.BendGapMetres + 5.0, 330), ("A", 60, 300));

        var bend = RouteAhead.BendAt(route, 0, SharpDeg);

        Assert.Equal(0, bend.LastIndex);
        Assert.Equal(-30.0, bend.TotalDegrees, 1.0);
    }

    [Fact]
    public void A_sharp_corner_keeps_its_own_notice()
    {
        var sharpSecond = Route(("A", 60, 0), ("A", 20, 330), ("A", 60, 250));
        var sharpFirst = Route(("A", 60, 0), ("A", 20, 280), ("A", 60, 250));

        Assert.Equal(0, RouteAhead.BendAt(sharpSecond, 0, SharpDeg).LastIndex);
        Assert.Equal(0, RouteAhead.BendAt(sharpFirst, 0, SharpDeg).LastIndex);
    }

    [Fact]
    public void A_kink_that_begins_a_turn_the_other_way_is_no_part_of_the_bend()
    {
        // KSEA, spot 5 to A 4: a small left kink 4 m before a sharp right. There the route turns right.
        var route = Route(("A", 60, 0), ("A", 30, 330), ("A", 4, 310), ("A", 60, 40));

        Assert.Equal(0, RouteAhead.BendAt(route, 0, SharpDeg).LastIndex);
    }

    [Fact]
    public void A_bend_ends_at_a_hold_short()
    {
        var held = Route(("A", 60, 0), ("A", 20, 330), ("A", 20, 300), ("A", 60, 270));
        held[1].IsHoldShortPoint = true;

        Assert.Equal(0, RouteAhead.BendAt(held, 0, SharpDeg).LastIndex);
    }

    // OTHH, W4 onto J, 90 degrees to the right in five corners, the last one onto J (harness trace, 2026-12-26). It was "Curving
    // right.", "In 80 metres, slight right." and, for the last corner, "In 60 metres, continue onto taxiway J."
    private static List<TaxiRouteSegment> OthhW4OntoJ() => Route(
        ("W4", 80, 248), ("W4", 8, 248), ("W4", 48, 249), ("W4", 49, 249), ("W4", 19, 261), ("W4", 18, 280), ("W4", 19, 301),
        ("W4", 18, 320), ("J", 39, 338), ("J", 20, 338));

    [Fact]
    public void A_bend_onto_another_taxiway_is_one_bend_that_names_it()
    {
        var bend = RouteAhead.BendAt(OthhW4OntoJ(), 5, SharpDeg);   // the first corner of 20 degrees or more

        Assert.Equal((3, 7), (bend.FirstIndex, bend.LastIndex));    // the slighter corners before it included
        Assert.Equal(89.0, bend.TotalDegrees, 1.0);
        Assert.Equal("J", bend.Onto);
        Assert.Equal(37.0, bend.LeadMetres, 0.5);                   // the bend begins that far before the junction
    }

    [Fact]
    public void Only_the_corners_still_ahead_begin_a_bend()
    {
        var bend = RouteAhead.BendAt(OthhW4OntoJ(), 5, SharpDeg, from: 5);

        Assert.Equal(5, bend.FirstIndex);
        Assert.Equal(58.0, bend.TotalDegrees, 1.0);
        Assert.Equal(0.0, bend.LeadMetres);
    }

    [Fact]
    public void A_bend_goes_onto_one_other_taxiway_only()
    {
        // B's own corner, then the next change, which keeps its own notice.
        var route = Route(("A", 60, 0), ("A", 20, 330), ("B", 20, 300), ("C", 60, 270));

        var bend = RouteAhead.BendAt(route, 0, SharpDeg);

        Assert.Equal((1, "B"), (bend.LastIndex, bend.Onto));
    }

    [Fact]
    public void A_change_of_taxiway_after_the_last_corner_keeps_its_own_notice()
    {
        var straightOn = Route(("A", 60, 0), ("A", 20, 330), ("A", 20, 300), ("B", 60, 300));

        var bend = RouteAhead.BendAt(straightOn, 0, SharpDeg);

        Assert.Equal((1, ""), (bend.LastIndex, bend.Onto));
    }

    // The change of taxiway 6 m after the third corner is part of that corner's junction (JunctionMergeMetres): the bend names
    // taxiway B and goes on to that point, so it has no notice of its own, after a slight corner either.
    [Theory]
    [InlineData(285)]
    [InlineData(295)]
    public void A_bend_goes_on_to_a_change_of_taxiway_at_its_last_corner(double last)
    {
        var route = Route(("A", 60, 0), ("A", 20, 335), ("A", 20, 310), ("A", 6, last), ("B", 60, last - 2));

        var bend = RouteAhead.BendAt(route, 0, SharpDeg);

        Assert.Equal((3, "B"), (bend.LastIndex, bend.Onto));
    }

    [Fact]
    public void The_corners_of_a_bend_already_said_stay_silent()
    {
        // The helper is tested above; that the manager uses it is pinned from its source.
        string source = File.ReadAllText(Path.Combine(RepoRoot(),
            "MSFSBlindAssist", "Services", "TaxiGuidanceManager.Announcements.cs"));

        Assert.Contains("RouteAhead.BendAt(_route.Segments, junction.Index, SHARP_TURN_ANGLE_DEG, from: _currentSegmentIndex)", source);
        Assert.Contains("if (bend.Onto.Length > 0) taxiStr = $\" onto taxiway {bend.Onto}\";", source);
        Assert.Contains("_saidBend = new RouteAhead.SaidBend(_route, junction.Index, bend.LastIndex);", source);
        Assert.Contains("if (_saidBend?.HasLaterCorner(_route, junction.Index) == true) return;", source);
        Assert.Matches(@"if \(_saidBend\?\.IsAheadOrUnderWay\(_route, _currentSegmentIndex\) != true\)\s*TryAnnounceCurve", source);
    }

    // Said on segment 3, for the corners at the ends of segments 5 to 8.
    [Fact]
    public void A_bend_already_said_silences_its_later_corners_and_any_curve_up_to_its_end_on_that_route_only()
    {
        var route = new TaxiRoute();
        var said = new RouteAhead.SaidBend(route, First: 5, Last: 8);

        Assert.Equal([6, 7, 8], Enumerable.Range(0, 12).Where(i => said.HasLaterCorner(route, i)));   // the first keeps its "now"
        Assert.Equal([3, 4, 5, 6, 7, 8], Enumerable.Range(3, 9).Where(i => said.IsAheadOrUnderWay(route, i)));
        Assert.False(said.HasLaterCorner(new TaxiRoute(), 6));
        Assert.False(said.IsAheadOrUnderWay(new TaxiRoute(), 6));
        Assert.False(said.IsAheadOrUnderWay(null, 6));
    }

    // Straight on, then onto M through four corners of 15 degrees to the right.
    private static List<TaxiRouteSegment> OntoM(double before = 0) => Route(
        ("K", 60, 0), ("K", 60, before), ("M", 20, before + 15), ("M", 20, before + 30), ("M", 20, before + 45), ("M", 60, before + 60));

    [Fact]
    public void A_curve_the_next_notice_will_tell_is_not_told_before_it()
    {
        Assert.True(RouteAhead.NoticeTellsTheCurve(OntoM(), 0, 1, side: 1, SharpDeg));
        Assert.True(RouteAhead.NoticeTellsTheCurve(OntoM(), 1, 1, side: 1, SharpDeg));
        Assert.True(RouteAhead.NoticeTellsTheCurve(OthhW4OntoJ(), 2, 5, side: 1, SharpDeg));      // its first corners are the bend's own
    }

    [Fact]
    public void A_curve_the_next_notice_will_not_tell_keeps_its_own_word()
    {
        Assert.False(RouteAhead.NoticeTellsTheCurve(OntoM(), 0, 1, side: -1, SharpDeg));          // the other side
        Assert.False(RouteAhead.NoticeTellsTheCurve(OntoM(before: 15), 0, 1, side: 1, SharpDeg)); // it curves before the junction
        var slight = Route(("K", 60, 0), ("K", 60, 0), ("M", 20, 15), ("M", 60, 30));
        Assert.False(RouteAhead.NoticeTellsTheCurve(slight, 0, 1, side: 1, SharpDeg));            // too little for "right bend"
        var one = Route(("K", 60, 0), ("K", 60, 0), ("M", 60, 70));
        Assert.False(RouteAhead.NoticeTellsTheCurve(one, 0, 1, side: 1, SharpDeg));               // one corner: no curve
    }

    [Fact]
    public void The_curve_cue_waits_for_that_notice_without_being_latched()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot(),
            "MSFSBlindAssist", "Services", "TaxiGuidanceManager.Announcements.cs"));

        Assert.Matches(@"if \(NoticeToComeTellsTheCurve\(sign, distToTargetM\)\) return;\s*_curveAnnouncedSign = sign;", source);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }
}
