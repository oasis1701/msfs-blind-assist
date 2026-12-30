using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// The aircraft's nose at a hold line [HLD-30]. Every position is the aircraft's datum, and an airliner's nose stands 15 to 33 m ahead
/// of it, while a hold line stops the whole aircraft: said 25 m before the line for the datum, "Stop. Hold short of ..." left an A320 8 m
/// and put the nose of an A350-1000 8 m past it (LROP H, 2026-12-29).
/// </summary>
public static class HoldLineNose
{
    /// <summary>How far before the line the nose is stopped: what the 25 m of a mid-route hold leave an A320.</summary>
    public const double StopShortMetres = 8.0;

    /// <summary>How far before the line the nose may stand, stopped, and hold there: just over the 15 m the countdown says "Stop." at.
    /// For the departure runway's line, and for one on the way once "Stop." was said for it.</summary>
    public const double StandstillMetres = 20.0;

    /// <summary>How far beside the route the nose may be and still be stopped at the line. Farther aside, the aircraft is rolling on
    /// past the connector the line is on.</summary>
    public const double MaxAsideMetres = 15.0;

    /// <summary>Beside the route by more than this, the nose is not on its way along it: at least the straight way to the line is left.</summary>
    public const double OnRouteMetres = 25.0;

    // Beside the route by more than this, the way straight ahead counts too. Nearer, the route's is the better one: a line lies across
    // its taxiway, not along the runway, where that meets the runway on a slant (LEPA S1 to 24L, 7 m off).
    private const double OffRouteMetres = 10.0;

    // How far beside its node a line counts: a wide connector, its fillet, and an aircraft swinging wide of both (KATL N to D, 57 m).
    private const double BesideTheNodeMetres = 60.0;

    // The straight way counts only with this much of the route left beyond the nose: the last bend before the line. In a U-turn with
    // 180 m to go (LLBG R3 to K) the nose crosses the line's height as well.
    private const double LastBendMetres = 60.0;

    // How far up the route a crossing of the line's own runway still says the aircraft comes off it.
    private const double JustCrossedMetres = 200.0;

    // Under 6 degrees toward the runway the nose goes along it.
    private const double MinClosing = 0.1;

    // The nose can be farther along the route than its own length ahead of the position: across a bend.
    private const double BendCutMetres = 25.0;

    // The nose reaches further than its wheel: 3.9 m (737) to 5.9 m (777) on airliners, about 1 m on a light aircraft.
    private const double OverhangShare = 0.35, MinOverhangMetres = 1.0, MaxOverhangMetres = 5.0;

    /// <summary>How far the nose is ahead of the datum, from the nosewheel's distance; 0 when that is not known.</summary>
    public static double AheadMetres(double? nosewheelMetres)
        => nosewheelMetres is > 0.0 and double wheel
            ? wheel + Math.Clamp(wheel * OverhangShare, MinOverhangMetres, MaxOverhangMetres)
            : 0.0;

    /// <summary>
    /// How far ahead the nose counts at the stop labelled <paramref name="stopLabel"/>. Nothing before a taxiway: that stop is
    /// already set back by the nose (<see cref="TaxiwayHoldPlacement.SetbackMetres"/>). Nothing either for an aircraft coming off the
    /// line's own runway to the line beyond it (<see cref="ComesOffItsRunway"/>): stopped a nose before it, its tail would stand on the
    /// runway (KMSY B beyond 11/29, an A350-1000).
    /// </summary>
    public static double AtStop(double noseAheadMetres, string? stopLabel, bool comesOffItsRunway = false)
        => comesOffItsRunway || stopLabel?.TrimStart().StartsWith("taxiway ", StringComparison.OrdinalIgnoreCase) == true
            ? 0.0 : noseAheadMetres;

    /// <summary>
    /// Whether the aircraft comes off <paramref name="runway"/> to the line ending segment <paramref name="stopIndex"/>, which guards
    /// it: nearer the runway than the line, on a route that comes from there too. Never by the position alone: swinging wide in the
    /// turn before the line, an A350-1000 came nearer the runway than it and was not held at "Stop." (KATL N to D). The route's
    /// nearest point up from the line that is clearly on one side of it tells; where none is, the position does. A route that has just
    /// crossed the runway comes off it too, though its last pieces come back to the line from beyond it (KMIA K2 to 08L).
    /// </summary>
    public static bool ComesOffItsRunway(IReadOnlyList<TaxiRouteSegment> segments, int stopIndex, RunwayShape runway, double lat, double lon)
    {
        const double LevelMetres = 3.0;
        if (segments[stopIndex].ToNode is not { } line || BehindLine(runway, line, lat, lon) >= 0.0) return false;
        for (int i = stopIndex; i >= 0 && segments[i].FromNode is { } before; i--)
        {
            double behind = BehindLine(runway, line, before.Latitude, before.Longitude);
            // A line drawn on the runway itself (VABB B to 09) is come to over its pavement every time.
            if (Math.Abs(behind) > LevelMetres)
                return behind < 0.0 || (!runway.Contains(line.Latitude, line.Longitude, 0.0) && HasJustCrossed(segments, stopIndex, runway));
        }
        return true;
    }

    // Counted from the line itself: 600 m of taxiway level with it may lie between it and the point that told the side (KPVD A to 34).
    private static bool HasJustCrossed(IReadOnlyList<TaxiRouteSegment> segments, int stopIndex, RunwayShape runway)
    {
        double back = 0.0;
        for (int i = stopIndex; i >= 0 && back < JustCrossedMetres; back += segments[i].DistanceMeters, i--)
            if (segments[i] is { FromNode: { } a, ToNode: { } b } && runway.IsRunOntoBy(a.Latitude, a.Longitude, b.Latitude, b.Longitude)) return true;
        return false;
    }

    private static double BehindLine(RunwayShape runway, TaxiNode line, double lat, double lon)
        => HoldShortAbeam.MetresBehindLine(runway.Project(line.Latitude, line.Longitude).Lateral, runway.Project(lat, lon).Lateral);

    /// <summary>How far from the line the datum is when the aircraft is stopped: <paramref name="datumMetres"/>, or farther for a long nose.</summary>
    public static double CaptureMetres(double noseAheadMetres, double datumMetres)
        => noseAheadMetres > 0.0 ? Math.Max(datumMetres, noseAheadMetres + StopShortMetres) : datumMetres;

    /// <summary>Where the nose is, that far ahead of a position on a true heading.</summary>
    public static (double Lat, double Lon) At(double lat, double lon, double headingTrue, double noseAheadMetres)
    {
        const double MetresPerDegree = 111132.0;
        double heading = headingTrue * Math.PI / 180.0;
        return (lat + noseAheadMetres * Math.Cos(heading) / MetresPerDegree,
                lon + noseAheadMetres * Math.Sin(heading) / (MetresPerDegree * Math.Cos(lat * Math.PI / 180.0)));
    }

    /// <summary>How far the nose is from <paramref name="point"/>: the position's way there, less as much of the nose as points there.</summary>
    public static double MetresTo(TaxiNode point, double lat, double lon, double headingTrue, double noseAheadMetres)
    {
        double metres = TaxiGraph.FastDistanceMeters(lat, lon, point.Latitude, point.Longitude);
        double off = headingTrue - NavigationCalculator.CalculateBearing(lat, lon, point.Latitude, point.Longitude);
        return Math.Max(metres - noseAheadMetres * Math.Max(Math.Cos(off * Math.PI / 180.0), 0.0), 0.0);
    }

    /// <summary>The nose on the way to a line: the segment it is at, how far it still has to go to the line, how far beside the
    /// route it is, and whether that way is the one straight ahead, whatever is left of the route.</summary>
    public readonly record struct Way(int Segment, double Metres, double AsideMetres, bool HeadsForTheLine = false);

    /// <summary>
    /// The nose's own way to the line ending segment <paramref name="stopIndex"/>, along the route from the point of it nearest the nose:
    /// the ONE measure the countdown, the hold, the read-outs and the lineup go by. Never the position's way less a nose: in a bend, and
    /// before a corner, the nose is not a whole nose nearer the line (KPDX A2 to 10L: "Stop." came 48 m out, and the aircraft that
    /// stopped there was too far off the line's direction to be held). Never farther than the position's own way,
    /// <paramref name="positionMetres"/>, nor, off the route, than the line is straight ahead where the <paramref name="runway"/> it guards is known:
    /// in a tight turn before the line the nose swings out beside the route and over the line with metres of route left (EDDM A8 to
    /// 08L, "in 20 metres. Stop." with the nose 6 m over it).
    /// </summary>
    public static Way ToLine(IReadOnlyList<TaxiRouteSegment> segments, int stopIndex, double lat, double lon, double headingTrue,
                             double noseAheadMetres, double positionMetres, RunwayShape? runway = null)
    {
        if (noseAheadMetres <= 0.0) return new Way(stopIndex, positionMetres, 0.0);
        var nose = At(lat, lon, headingTrue, noseAheadMetres);
        var best = new Way(stopIndex, positionMetres, double.MaxValue);
        double beyond = 0.0;
        for (int i = stopIndex; i >= 0 && beyond <= positionMetres; i--)
        {
            var segment = segments[i];
            if (segment.FromNode == null || segment.ToNode == null) break;
            var (along, aside) = RouteRunwayCrossings.ProjectOntoSegment(segment.FromNode, segment.ToNode, nose.Lat, nose.Lon);
            double left = beyond + Math.Max(segment.DistanceMeters - along, 0.0);
            // At a shared node both segments are as near: the earlier one, whose end the corner still is.
            if (aside <= best.AsideMetres + 0.01 && left >= positionMetres - noseAheadMetres - BendCutMetres)
                best = new Way(i, left, aside);
            beyond += segment.DistanceMeters;
        }
        double metres = best.Metres;
        var line = segments[stopIndex].ToNode;
        if (best.AsideMetres > OnRouteMetres && line != null)
            metres = Math.Max(metres, TaxiGraph.FastDistanceMeters(nose.Lat, nose.Lon, line.Latitude, line.Longitude));
        metres = Math.Clamp(metres, 0.0, positionMetres);
        return best.AsideMetres > OffRouteMetres && positionMetres - noseAheadMetres <= LastBendMetres
               && runway != null && line != null && StraightAhead(runway, line, nose.Lat, nose.Lon, headingTrue) is { } straight && straight <= metres
            ? best with { Metres = straight, HeadsForTheLine = true }
            : best with { Metres = metres };
    }

    /// <summary>
    /// How near the line through <paramref name="line"/> along <paramref name="runway"/> the nose is, whichever way it points: 0 over it,
    /// null more than <see cref="BesideTheNodeMetres"/> beside the node. For an aircraft that stopped at the countdown's "Stop." with
    /// its nose along the runway, where the straight way is gone and the route's still long (KPHL E to E4 to 08).
    /// </summary>
    public static double? MetresShortOf(RunwayShape runway, TaxiNode line, double lat, double lon, double headingTrue, double noseAheadMetres)
    {
        var nose = At(lat, lon, headingTrue, noseAheadMetres);
        double beside = runway.Project(nose.Lat, nose.Lon).Along - runway.Project(line.Latitude, line.Longitude).Along;
        return Math.Abs(beside) <= BesideTheNodeMetres ? Math.Max(BehindLine(runway, line, nose.Lat, nose.Lon), 0.0) : null;
    }

    /// <summary>
    /// How far straight ahead the nose crosses the line, taken as running along its runway through <paramref name="line"/>: 0 once it
    /// is over it. Null where it goes along the runway or away from it, and where it would cross more than
    /// <see cref="BesideTheNodeMetres"/> from the node: at another taxiway, or beside this one.
    /// </summary>
    private static double? StraightAhead(RunwayShape runway, TaxiNode line, double noseLat, double noseLon, double headingTrue)
    {
        double behind = BehindLine(runway, line, noseLat, noseLon);
        double noseAlong = runway.Project(noseLat, noseLon).Along;
        double beside = noseAlong - runway.Project(line.Latitude, line.Longitude).Along;
        if (behind <= 0.0) return Math.Abs(beside) <= BesideTheNodeMetres ? 0.0 : null;
        const double Step = 10.0;
        var (lat, lon) = At(noseLat, noseLon, headingTrue, Step);
        double closing = (behind - BehindLine(runway, line, lat, lon)) / Step;
        if (closing < MinClosing) return null;
        double ahead = behind / closing;
        beside += ahead / Step * (runway.Project(lat, lon).Along - noseAlong);
        return Math.Abs(beside) <= BesideTheNodeMetres ? ahead : null;
    }
}
