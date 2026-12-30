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

    /// <summary>How far beside the line's axis, and how far off its direction, the aircraft still points at the line. One still to turn
    /// onto a short connector is measured round the corner, where its nose is not: it keeps the datum's own capture.</summary>
    public const double MaxCrossMetres = 15.0, MaxHeadingOffDegrees = 30.0;

    // The nose reaches further than its wheel: 3.9 m (737) to 5.9 m (777) on airliners, about 1 m on a light aircraft.
    private const double OverhangShare = 0.35, MinOverhangMetres = 1.0, MaxOverhangMetres = 5.0;

    /// <summary>How far the nose is ahead of the datum, from the nosewheel's distance; 0 when that is not known.</summary>
    public static double AheadMetres(double? nosewheelMetres)
        => nosewheelMetres is > 0.0 and double wheel
            ? wheel + Math.Clamp(wheel * OverhangShare, MinOverhangMetres, MaxOverhangMetres)
            : 0.0;

    /// <summary>
    /// What the nose takes off the distance to the stop labelled <paramref name="stopLabel"/>. Nothing before a taxiway: that stop is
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

    /// <summary>As <see cref="CaptureMetres"/>, for an aircraft standing still.</summary>
    public static double StandstillCaptureMetres(double noseAheadMetres, double datumMetres)
        => noseAheadMetres > 0.0 ? Math.Max(datumMetres, noseAheadMetres + StandstillMetres) : datumMetres;

    /// <summary>Whether the aircraft points at the line, along and across the axis <see cref="HoldShortAbeam.TryMeasure"/> gives.</summary>
    public static bool PointsAtTheLine(double alongRemainingMetres, double crossMetres, double headingOffDegrees)
        => alongRemainingMetres >= 0.0 && Math.Abs(crossMetres) <= MaxCrossMetres && Math.Abs(headingOffDegrees) <= MaxHeadingOffDegrees;
}
