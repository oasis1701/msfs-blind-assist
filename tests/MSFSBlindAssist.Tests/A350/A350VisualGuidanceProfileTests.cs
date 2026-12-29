using MSFSBlindAssist.Aircraft;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// What visual guidance and the landing flare assist hold for the A350 alone: its measured glidepath bias, its wheel offset over both
/// variants, and the flare at about 40 ft radio altitude, Airbus's own figure for the A330/A340/A350/A380 family (Safety First). The
/// values it shares with every airliner are in <c>VisualGuidanceToneRateTests</c> and <c>VisualGuidanceToneSoundTests</c>.
/// </summary>
public class A350VisualGuidanceProfileTests
{
    [Fact]
    public void The_a350_starts_its_flare_by_40_feet()
        => Assert.Equal(40.0, new IniBuildsA350Definition().GetVisualGuidanceProfile().FlareTriggerWheelHeightFt);

    // One definition serves both variants. Version 2.0.0's flight_model.cfg has the main wheels 17.63 ft aft of the datum on both, and
    // 17.11 ft below it on the A350-900 and the ULR, 16.89 ft on the A350-1000: at 3 degrees of pitch 18.0 and 17.8 ft
    // (docs/visual-guidance.md, "Reading the wheel offset").
    [Theory]
    [InlineData(17.11)]
    [InlineData(16.89)]
    public void The_a350_wheel_offset_fits_both_variants(double wheelsBelowDatumFt)
    {
        const double wheelsAftOfDatumFt = 17.63;
        double pitch = 3.0 * Math.PI / 180.0;
        double offsetFt = wheelsBelowDatumFt * Math.Cos(pitch) + wheelsAftOfDatumFt * Math.Sin(pitch);
        Assert.Equal(Math.Round(offsetFt), new IniBuildsA350Definition().GetVisualGuidanceProfile().FlareAltitudeBiasFt);
    }

    // Measured as the guidance measures, from the landing threshold (NavigationCalculator.LandingThreshold). Three coupled ILS
    // approaches, each the datum over d x tan 3 with d from the threshold: OMDB 12L twice (2026-10-30, threshold displaced 1493 ft,
    // medians 52 and 53 ft) and VCBI 04 (2026-11-03, no displacement, 53 to 56 ft from 5 NM to 0.5 NM, median 54): 53.
    [Fact]
    public void The_a350_glidepath_bias_is_measured_from_the_threshold()
        => Assert.Equal(53.0, new IniBuildsA350Definition().GetVisualGuidanceProfile().GlideslopeAltitudeBiasFt);
}
