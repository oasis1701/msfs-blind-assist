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
    /// already set back by the nose (<see cref="TaxiwayHoldPlacement.SetbackMetres"/>). Nothing either for an aircraft nearer the
    /// line's runway than the line is (<paramref name="metresBehindLine"/> below 0, <see cref="HoldShortAbeam.MetresBehindLine"/>):
    /// it comes off that runway to the line beyond it, and stopped a nose before it would stand with its tail on the runway (KMSY B
    /// beyond 11/29, an A350-1000).
    /// </summary>
    public static double AtStop(double noseAheadMetres, string? stopLabel, double? metresBehindLine = null)
        => metresBehindLine < 0.0 || stopLabel?.TrimStart().StartsWith("taxiway ", StringComparison.OrdinalIgnoreCase) == true
            ? 0.0 : noseAheadMetres;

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

    /// <summary>The nose on the way to a line: the segment it is at, how far it still has to go to the line, and how far beside the
    /// route it is.</summary>
    public readonly record struct Way(int Segment, double Metres, double AsideMetres);

    /// <summary>
    /// The nose's own way to the line ending segment <paramref name="stopIndex"/>, along the route from the point of it nearest the nose:
    /// the ONE measure the countdown, the hold, the read-outs and the lineup go by. Never the position's way less a nose: in a bend, and
    /// before a corner, the nose is not a whole nose nearer the line (KPDX A2 to 10L: "Stop." came 48 m out, and the aircraft that
    /// stopped there was too far off the line's direction to be held). Never farther than the position's own way,
    /// <paramref name="positionMetres"/>.
    /// </summary>
    public static Way ToLine(IReadOnlyList<TaxiRouteSegment> segments, int stopIndex, double lat, double lon, double headingTrue,
                             double noseAheadMetres, double positionMetres)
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
        if (best.AsideMetres > OnRouteMetres && segments[stopIndex].ToNode is { } line)
            metres = Math.Max(metres, TaxiGraph.FastDistanceMeters(nose.Lat, nose.Lon, line.Latitude, line.Longitude));
        return best with { Metres = Math.Clamp(metres, 0.0, positionMetres) };
    }
}
