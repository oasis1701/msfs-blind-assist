namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// The XLS mixture for starting and full power by the altitude. The aeroplane's fuel servo does not correct for thin air,
/// so full rich at KSAF (density altitude 6,700 ft) is about 9 parts air to 1: the engine loses power, a throttle pushed
/// forward briskly from idle drowns it, and a flooded start fires and dies (all measured 2026-12-30).
///
/// The percentage is COWS's own: its auto-start runs the mixture in to 100 less 4 for every 1,000 ft of density altitude
/// (COWS_DA40_Logic.xml, AUTOSTART_MIX). At KSAF that is 73, which took full throttle in 1.5 seconds and made more power
/// than full rich. Below 5,000 ft it stays full rich, as the checklist and the flight manual have it (4A, before take-off:
/// "RICH (below 5000 ft)").
/// </summary>
public static class DA40XlsMixture
{
    public const double FullRichBelowFt = 5000;
    public const int FullRich = 100;

    /// <summary>The lever this far under the altitude's setting still suits full power: best power, 12.5 to 1, was 60 where
    /// the altitude's setting was 73.</summary>
    private const double BestPowerMargin = 15;
    private const double LeverTolerance = 3;

    /// <summary>Density altitude as COWS works it out: 120 ft for every degree off standard.</summary>
    public static double DensityAltitudeFt(double pressureAltitudeFt, double oatC)
        => pressureAltitudeFt + (oatC - (15 - pressureAltitudeFt / 1000 * 2)) * 120;

    /// <summary>The mixture in percent; full rich when the altitude is not known, as the checklist says.</summary>
    public static int Percent(double densityAltitudeFt)
        => IsLeaned(densityAltitudeFt)
            ? (int)Math.Round(Math.Clamp(100 - densityAltitudeFt / 1000 * 4, 40, 100), MidpointRounding.AwayFromZero)
            : FullRich;

    /// <summary>Whether this altitude is one to lean for. False for NaN.</summary>
    public static bool IsLeaned(double densityAltitudeFt) => densityAltitudeFt >= FullRichBelowFt;

    /// <summary>Whether the lever suits full power here: full rich below 5,000 ft; above it, from the altitude's setting
    /// down to best power, which the pilot may have set.</summary>
    public static bool Suits(double leverPercent, double densityAltitudeFt)
    {
        int target = Percent(densityAltitudeFt);
        return IsLeaned(densityAltitudeFt)
            ? leverPercent <= target + LeverTolerance && leverPercent >= target - BestPowerMargin
            : leverPercent >= FullRich - 2;
    }
}
