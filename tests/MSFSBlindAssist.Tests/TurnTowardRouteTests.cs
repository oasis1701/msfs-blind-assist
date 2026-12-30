using System;
using System.IO;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// An aircraft that is turning the way the tone tells it to is following the guidance, however far the
/// turn carries it off the line. Measured with VirtualPilot (2026-12-27): turning round at the start of a
/// route behind the aircraft drew "Off route. Could not follow clearance." about 12 s into the turn that had
/// just been asked for, and the 160 degree corner from L5 onto L4 at LEMD was recalculated back to the same
/// corner seven times running, one full circle each.
/// </summary>
public class TurnTowardRouteTests
{
    [Theory]
    [InlineData(150, 8)]    // coming round to the right, tone on the right
    [InlineData(-150, -8)]  // the same to the left
    [InlineData(90, 3)]     // a heavy aircraft turning slowly
    [InlineData(-45, -5)]   // the last part of the turn
    public void Turning_the_way_the_tone_points_is_following_it(double toneError, double yawRate)
        => Assert.True(new TurnTowardRoute().IsUnderWay(toneError, yawRate, headingDeg: 90));

    [Theory]
    [InlineData(150, -8)]   // turning the other way
    [InlineData(150, 0)]    // rolling straight on, away from the route
    [InlineData(150, 1)]    // a drift, not a turn
    [InlineData(5, 8)]      // the tone is centred: the turn is done, and going on turning leaves the route
    [InlineData(-5, 8)]
    [InlineData(0, 0)]
    public void Anything_else_is_judged_as_before(double toneError, double yawRate)
        => Assert.False(new TurnTowardRoute().IsUnderWay(toneError, yawRate, headingDeg: 90));

    // The way round from a route that starts right behind the aircraft, at any frame rate and through north.
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void The_whole_way_round_is_one_turn(int side)
    {
        var turn = new TurnTowardRoute();
        for (double turned = 0; turned <= 149; turned += 0.5)
            Assert.True(turn.IsUnderWay(side * (179 - turned), side * 8, headingDeg: 300 + side * turned));
    }

    // A point inside the aircraft's own turning circle holds the tone on one side for ever.
    // Only a recalculation ends that, so the exemption must run out.
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Circling_a_point_inside_the_turning_circle_is_not_following(int side)
    {
        var turn = new TurnTowardRoute();
        int firstJudged = -1;
        for (int turned = 0; turned < 720; turned++)
        {
            bool underWay = turn.IsUnderWay(side * 95, side * 15, headingDeg: 100 + side * turned);
            if (!underWay && firstJudged < 0) firstJudged = turned;
            if (firstJudged >= 0) Assert.False(underWay);
        }
        Assert.InRange(firstJudged, 200, 300);
    }

    // The circle need not run evenly round the point: at YPAD the tone came close to the middle once a lap
    // while the nose went on turning. That is still the same turn.
    [Fact]
    public void The_tone_passing_the_middle_does_not_start_a_new_turn()
    {
        var turn = new TurnTowardRoute();
        for (int turned = 0; turned < 1080; turned++)
        {
            double error = turned % 360 is > 180 and < 230 ? -10 : -95;
            bool underWay = turn.IsUnderWay(error, -15, headingDeg: 100 - turned);
            if (turned > 270) Assert.False(underWay, $"after {turned} degrees");
        }
    }

    // A finished turn does not use up the next one.
    [Fact]
    public void The_next_turn_starts_from_nothing()
    {
        var turn = new TurnTowardRoute();
        for (int turned = 0; turned <= 260; turned++) turn.IsUnderWay(95, 15, turned);
        Assert.False(turn.IsUnderWay(5, 0, 260));
        for (int turned = 0; turned <= 180; turned++)
            Assert.True(turn.IsUnderWay(95, 15, 260 + turned));
    }

    [Fact]
    public void A_new_route_starts_from_nothing()
    {
        var turn = new TurnTowardRoute();
        for (int turned = 0; turned <= 300; turned++) turn.IsUnderWay(95, 15, turned);
        Assert.False(turn.IsUnderWay(95, 15, 301));
        turn.Reset();
        Assert.True(turn.IsUnderWay(95, 15, 302));
    }

    // Where TaxiGuidanceManager asks it is pinned from the source; what it does over whole taxis was measured with VirtualPilot [RTE-50].
    [Fact]
    public void The_off_route_verdict_waits_for_the_turn()
    {
        string text = File.ReadAllText(Path.Combine(RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.cs"));
        Assert.Contains("bool turningToRoute = _turnTowardRoute.IsUnderWay(_smoothedHeadingError, _yawRateDegSec, headingTrue);", text);
        Assert.Contains("bool offRouteNow = (_hasJoinedRoute || neverJoinedEscape) && !nearTurn && !turningToRoute && !unchartedAhead", text);
    }

    [Fact]
    public void A_loaded_route_and_the_end_of_guidance_forget_the_turn()
    {
        string dir = Path.Combine(RepoRoot(), "MSFSBlindAssist", "Services");
        Assert.Contains("_turnTowardRoute.Reset();", File.ReadAllText(Path.Combine(dir, "TaxiGuidanceManager.cs")));
        Assert.Contains("_turnTowardRoute.Reset();", File.ReadAllText(Path.Combine(dir, "TaxiGuidanceManager.Routing.cs")));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("MSFSBlindAssist.sln not found above the test output.");
    }
}
