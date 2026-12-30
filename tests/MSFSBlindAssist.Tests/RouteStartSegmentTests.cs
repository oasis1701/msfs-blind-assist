using System.Text.RegularExpressions;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The segment the route-start turn cue is composed for ([STR-18]): the one guidance's own first frames move to from
/// where the aircraft stands, not the route's first. OMDB 2026-12-26, stopped on M11's curve into M: the route began at a
/// node beside the aircraft and came past it, so the cue read off segment 0 said "Taxiway M11 is behind you. Turn right to
/// come around." while the tone, on segment 5 and then 6, asked for 21 degrees left.
/// </summary>
public class RouteStartSegmentTests
{
    private const double Lat0 = 25.0, Lon0 = 55.0, MetresPerDegree = 111132.0;

    private static TaxiNode Node(int id, double eastM, double northM) => new()
    {
        NodeId = id,
        Latitude = Lat0 + northM / MetresPerDegree,
        Longitude = Lon0 + eastM / (MetresPerDegree * Math.Cos(Lat0 * Math.PI / 180.0)),
    };

    /// <summary>A route through points in metres east and north of the origin.</summary>
    private static List<TaxiRouteSegment> Route(params (double East, double North)[] points)
    {
        var nodes = points.Select((p, i) => Node(i + 1, p.East, p.North)).ToList();
        var segments = new List<TaxiRouteSegment>();
        for (int i = 0; i + 1 < points.Length; i++)
        {
            double bearing = (Math.Atan2(points[i + 1].East - points[i].East, points[i + 1].North - points[i].North)
                * 180.0 / Math.PI + 360.0) % 360.0;
            segments.Add(new TaxiRouteSegment
            {
                FromNode = nodes[i], ToNode = nodes[i + 1], TaxiwayName = "A", BearingDegrees = bearing,
                TurnAngleDegrees = i == 0 ? 0 : TaxiGuidanceManager.NormalizeAngle(bearing - segments[i - 1].BearingDegrees),
            });
        }
        return segments;
    }

    private static int At(List<TaxiRouteSegment> route, double eastM, double northM, double heading, int from = 0)
    {
        var here = Node(0, eastM, northM);
        return TaxiGuidanceManager.SegmentAtStandstill(route, from, here.Latitude, here.Longitude, heading);
    }

    [Fact]
    public void A_route_that_begins_beside_the_aircraft_and_comes_past_it_starts_where_the_aircraft_stands()
    {
        // Begins 34 m to the right, runs back past the aircraft at (0, 0) and on ahead to the left.
        var route = Route((34, 6), (25, 0), (15, -3), (5, -2), (-3, 5), (-12, 22), (-30, 60), (-60, 120), (-100, 200));

        int at = At(route, 0, 0, 350);

        Assert.Equal(4, at);   // the piece from (-3, 5) to (-12, 22), its end just outside the capture radius
        Assert.True(Math.Abs(TaxiGuidanceManager.NormalizeAngle(route[at].BearingDegrees - 350)) < 45);
    }

    [Fact]
    public void A_route_that_begins_ahead_starts_at_its_first_segment()
        => Assert.Equal(0, At(Route((0, 60), (0, 160), (100, 160)), 0, 0, 0));

    [Fact]
    public void A_route_further_away_than_an_advance_reaches_starts_at_its_first_segment()
        => Assert.Equal(0, At(Route((0, 400), (0, 300), (0, 200), (0, 150)), 0, 0, 0));

    // A real turnaround stays one: the route begins at the aircraft and leads away behind it.
    [Fact]
    public void A_route_that_leads_away_behind_the_aircraft_still_points_behind_it()
    {
        var route = Route((0, -5), (0, -60), (0, -160), (100, -160));

        int at = At(route, 0, 0, 0);

        Assert.Equal(180.0, route[at].BearingDegrees, 1);
    }

    // The cursor never passes a hold short on its own, so neither does the cue's.
    [Fact]
    public void It_never_steps_past_a_hold_short()
    {
        var route = Route((34, 6), (25, 0), (15, -3), (5, -2), (-3, 5), (-12, 22), (-30, 60), (-60, 120));
        route[2].IsHoldShortPoint = true;

        Assert.Equal(2, At(route, 0, 0, 350));
    }

    // A landing-exit handoff anchors the cursor far along the touchdown route, past stretches (and a line) long behind:
    // the walk goes on from there, as the frames do.
    [Fact]
    public void It_goes_on_from_the_cursor_not_from_the_routes_start()
    {
        var route = Route((0, -900), (0, -600), (0, -300), (34, 6), (25, 0), (15, -3), (5, -2), (-3, 5), (-12, 22), (-30, 60), (-60, 120));
        route[1].IsHoldShortPoint = true;

        Assert.Equal(1, At(route, 0, 0, 350));   // the hold short long behind
        Assert.Equal(7, At(route, 0, 0, 350, from: 3));
    }

    [Fact]
    public void An_empty_route_has_no_segment_to_stand_on() => Assert.Equal(0, At([], 0, 0, 0));

    // The advance and the cue read ONE scan, so they cannot drift apart; the cue puts the cursor back.
    [Fact]
    public void The_advance_and_the_cue_share_the_scan()
    {
        string routing = Source("TaxiGuidanceManager.Routing.cs");
        Assert.Equal(3, Regex.Matches(routing, @"\bNearestSegmentAhead\(").Count);   // declared, the advance, the standstill walk

        string main = Source("TaxiGuidanceManager.cs");
        int start = main.IndexOf("private void ComposeInitialTurnCue(", StringComparison.Ordinal);
        string compose = main[start..main.IndexOf("\n    }", start, StringComparison.Ordinal)];
        int settle = compose.IndexOf("_currentSegmentIndex = SegmentAtStandstill(_route.Segments, cursor, ", StringComparison.Ordinal);
        int error = compose.IndexOf("ComputeSteeringHeadingError(", StringComparison.Ordinal);
        int restore = compose.IndexOf("_currentSegmentIndex = cursor;", StringComparison.Ordinal);
        Assert.True(settle >= 0 && error > settle && restore > error, "settle, measure, put back");
    }

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "MSFSBlindAssist", "Services", file)).Replace("\r\n", "\n");
    }
}
