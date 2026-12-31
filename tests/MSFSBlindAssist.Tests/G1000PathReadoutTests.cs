using System.Globalization;
using System.Runtime.InteropServices;
using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Ctrl+N on a stock G1000 (G1P-1 to 3). The inputs are what the sim gives, signs and units included, and the words are about the
/// aeroplane. The flight of 2026-12-31 (KPDK to KCHA, RNAV 02) is where the measured ones come from.
/// </summary>
public class G1000PathReadoutTests
{
    private const double Metre = 0.3048;   // of a foot

    /// <summary>On GPS, on course, with no vertical path: 2^53 feet is what the G1000 writes for none.</summary>
    private static G1000PathData Gps() => new()
    {
        GpsDrivesNav1 = 1, SelectedNav = 1, GpsPlanActive = 1, CrossTrackMetres = 0.4,
        VnavDeviationMetres = 9007199254740991 * Metre, GlidepathDeviationMetres = -1001 * Metre, GlidepathDistanceMetres = -1
    };

    private static G1000PathData WithGlidepath(double pathMinusAircraftFt, double approachMode = 4)
    {
        var d = Gps();
        d.GlidepathServiceLevel = 8;           // LPV
        d.GlidepathDistanceMetres = 9000;
        d.GlidepathDeviationMetres = pathMinusAircraftFt * Metre;
        d.ApproachMode = approachMode;
        return d;
    }

    private static G1000PathData WithVnv(double pathMinusAircraftFt, double pathMode)
    {
        var d = Gps();
        d.VnavPathMode = pathMode;
        d.VnavDeviationMetres = pathMinusAircraftFt * Metre;
        d.BottomOfDescentMetres = 20_000;
        return d;
    }

    private static G1000PathData Ils(double cdi, double errorDeg, double heading = 22, double approachMode = 2, int nav = 1)
    {
        var d = Gps();
        d.GpsDrivesNav1 = 0;
        d.SelectedNav = nav;
        d.HeadingMagneticDeg = heading;
        d.ApproachMode = approachMode;
        var radio = new G1000PathRadio { HasSignal = 1, HasLocalizer = 1, LocalizerDeg = 22, Cdi = cdi, HasGlideslope = 1, GlideslopeErrorDeg = errorDeg };
        if (nav == 2) d.Nav2 = radio; else d.Nav1 = radio;
        return d;
    }

    private static string Say(in G1000PathData d) => G1000PathReadout.Compose(d, G1000Waypoints.NauticalMilesText);

    // ---- sideways

    [Theory]
    [InlineData(0, "No course.")]                        // what the G1000 writes on a leg flown on a heading
    [InlineData(0.4, "On course.")]
    [InlineData(15,"On course.")]                       // 49 feet
    [InlineData(-54.692, "180 feet right of course.")]   // parked right of runway 02 after the landing
    [InlineData(54.692, "180 feet left of course.")]
    [InlineData(-185.3, "0.1 miles right of course.")]
    [InlineData(3704, "2.0 miles left of course.")]
    public void CrossTrackIsNegativeToTheRight(double metres, string said)
    {
        var d = Gps();
        d.CrossTrackMetres = metres;
        Assert.Equal(said + " No vertical path.", Say(d));
    }

    [Fact]
    public void WithNoPlanThereIsNoCourse()
    {
        var d = Gps();
        d.GpsPlanActive = 0;
        Assert.Equal("No course. No vertical path.", Say(d));
    }

    [Theory]
    [InlineData(10.16, "0.2 dots left of localizer.")]     // positive: the aeroplane is left of the front course
    [InlineData(-10.16, "0.2 dots right of localizer.")]
    [InlineData(1, "On localizer.")]
    [InlineData(127, "Full scale left of localizer.")]
    public void TheCdiIsPositiveToTheLeft(double cdi, string said) => Assert.StartsWith(said, Say(Ils(cdi, 0)));

    [Fact]
    public void OnTheBackCourseTheSidesAreThePilots()
    {
        // No glideslope either, whatever the radio says: there is none on a back course.
        Assert.Equal("0.2 dots right of back course. No vertical path.", Say(Ils(10.16, -0.9, heading: 202, approachMode: 0)));
        Assert.Equal("0.2 dots left of back course. No vertical path.", Say(Ils(-10.16, -0.9, heading: 202, approachMode: 0)));
        Assert.StartsWith("0.2 dots left of localizer.",Say(Ils(10.16, 0, heading: 350)));   // an intercept, across north
    }

    [Fact]
    public void ADownwindIsNoBackCourseAndNamesNoSide() =>
        Assert.Equal("Full scale off localizer. No vertical path.", Say(Ils(127, -0.9, heading: 202, approachMode: 0)));

    [Fact]
    public void ALocalizerWithNoSignalIsNotCentred()
    {
        var d = Ils(0, 0, approachMode: 0);
        d.Nav1.HasSignal = 0;
        d.Nav1.HasGlideslope = 0;
        Assert.Equal("No NAV 1 signal. No vertical path.", Say(d));
    }

    [Fact]
    public void AVorIsACourseAndTheSecondRadioIsRead()
    {
        var d = Ils(50.8, 0, nav: 2);
        d.Nav2.HasLocalizer = 0;
        d.Nav2.HasGlideslope = 0;
        d.ApproachMode = 0;
        Assert.Equal("1.0 dots left of course. No vertical path.", Say(d));
        d.Nav2.HasSignal = 0;
        Assert.Equal("No NAV 2 signal. No vertical path.", Say(d));
    }

    // ---- vertically

    [Theory]
    [InlineData(2, "2 feet below glidepath.")]
    [InlineData(-2, "2 feet above glidepath.")]
    [InlineData(1, "1 foot below glidepath.")]
    [InlineData(1.4, "1 foot below glidepath.")]
    [InlineData(0.3, "On glidepath.")]
    [InlineData(-347, "350 feet above glidepath.")]
    [InlineData(-1000, "More than 1000 feet above glidepath.")]     // where the G1000 stops counting
    public void TheGlidepathIsThePathMinusTheAircraft(double ft, string said) => Assert.Equal("On course. " + said, Say(WithGlidepath(ft)));

    /// <summary>Read from the sim, parked at KCHA after the landing: both vertical figures are still there and mean nothing.</summary>
    [Fact]
    public void ParkedAfterTheLandingThereIsNoVerticalPath()
    {
        var d = new G1000PathData
        {
            GpsDrivesNav1 = 1, SelectedNav = 1, GpsPlanActive = 1, CrossTrackMetres = -54.692, HeadingMagneticDeg = 80.885,
            VnavDeviationMetres = 5.404, GlidepathServiceLevel = 8, GlidepathDeviationMetres = -2.503, GlidepathDistanceMetres = -395.001
        };
        Assert.Equal("180 feet right of course. No vertical path.", Say(d));
    }

    [Fact]
    public void InTheDescentTheVnvPathComesFirst()
    {
        var d = WithGlidepath(1000, approachMode: 3);
        d.VnavPathMode = 2;
        d.VnavDeviationMetres = -17 * Metre;
        d.CrossTrackMetres = -185.3;
        Assert.Equal("0.1 miles right of course. 17 feet above VNV path. More than 1000 feet below glidepath, armed.", Say(d));
    }

    [Theory]
    [InlineData(9359, 0, "9400 feet below VNV path.")]            // in the cruise, measured 41 miles from FIDGO
    [InlineData(9359, 1, "9400 feet below VNV path, armed.")]
    [InlineData(604, 0, "600 feet below VNV path.")]
    [InlineData(604, 1, "600 feet below VNV path, armed.")]
    [InlineData(-400, 0, "400 feet above VNV path.")]             // level past the top of descent
    [InlineData(-17, 2, "17 feet above VNV path.")]
    [InlineData(17, 2, "17 feet below VNV path.")]
    [InlineData(0, 2, "On VNV path.")]
    public void TheVnvPathIsSaidTheSameWayFlownArmedOrNeither(double ft, double mode, string said) =>
        Assert.Equal("On course. " + said, Say(WithVnv(ft, mode)));

    [Fact]
    public void AnArmedPathWithNoFigureIsStillNamed()
    {
        var d = Gps();
        d.VnavPathMode = 1;
        Assert.Equal("On course. VNV path armed.", Say(d));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(2)]
    public void WithTheApproachCapturedTheVnvPathIsOver(double approachMode)
    {
        var d = approachMode == 4 ? WithGlidepath(2) : Ils(0, 0);
        d.VnavDeviationMetres = 60 * Metre;
        d.BottomOfDescentMetres = 20_000;
        Assert.DoesNotContain("VNV", Say(d));
    }

    [Theory]
    [InlineData(0.084, 2, "0.3 dots above glideslope.")]    // positive: above the glideslope
    [InlineData(-0.084, 2, "0.3 dots below glideslope.")]
    [InlineData(-0.9, 1, "Full scale below glideslope, armed.")]
    [InlineData(0, 1, "On glideslope, armed.")]
    [InlineData(0.005, 2, "On glideslope.")]
    public void TheGlideslopeErrorIsPositiveAbove(double deg, double mode, string said) =>
        Assert.Equal("On localizer. " + said, Say(Ils(0, deg, approachMode: mode)));

    /// <summary>The figure goes on beside an ILS flown by hand, and would contradict the glideslope.</summary>
    [Theory]
    [InlineData(0, "On localizer. On glideslope.")]
    [InlineData(1, "On localizer. On glideslope.")]
    [InlineData(2, "On localizer. 300 feet below VNV path. On glideslope.")]     // the autopilot is still on it
    public void OnARadioTheVnvPathIsSaidOnlyWhileItIsFlown(double pathMode, string said)
    {
        var d = Ils(0, 0, approachMode: 0);
        d.VnavPathMode = pathMode;
        d.VnavDeviationMetres = 300 * Metre;
        d.BottomOfDescentMetres = 20_000;
        Assert.Equal(said, Say(d));
    }

    [Fact]
    public void ALoadedRnavApproachIsNotReadWhileFlyingTheRadio()
    {
        var d = Ils(0, 0, approachMode: 0);
        d.GlidepathServiceLevel = 8;
        d.GlidepathDistanceMetres = 9000;
        Assert.DoesNotContain("glidepath", Say(d));
    }

    // ---- the key

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void ADecimalIsAPointWhateverWindowsSays(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("0.2 dots left of localizer. 0.3 dots above glideslope.", Say(Ils(10.16, 0.084)));
            var d = Gps();
            d.CrossTrackMetres = -185.3;
            Assert.StartsWith("0.1 miles right", Say(d));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public async Task ThePressSaysWhatWasReadOrThatNothingAnswered()
    {
        var speech = new SpeechCapture();
        await G1000PathReadout.SayAsync(_ => Task.FromResult<G1000PathData?>(WithGlidepath(2)), speech, G1000Waypoints.NauticalMilesText);
        await G1000PathReadout.SayAsync(_ => Task.FromResult<G1000PathData?>(null), speech, G1000Waypoints.NauticalMilesText);
        await G1000PathReadout.SayAsync(_ => throw new InvalidOperationException("closed"), speech, G1000Waypoints.NauticalMilesText);
        Assert.Equal(new[] { "On course. 2 feet below glidepath.", G1000PathReadout.NoAnswer }, speech.All);
    }

    /// <summary>SimConnect fills the struct by position, so a field with no name in the list, or one out of place, shifts all
    /// the later ones into each other.</summary>
    [Fact]
    public void TheRequestAndTheStructAreTheSameFieldsInTheSameOrder()
    {
        Assert.Equal(Marshal.SizeOf<G1000PathData>() / sizeof(double), G1000PathData.Fields.Count);
        Assert.Equal(G1000PathData.Fields.Count, G1000PathData.Fields.Select(f => f.Name).Distinct().Count());

        int At(string field) => (int)Marshal.OffsetOf<G1000PathData>(field) / sizeof(double);
        Assert.Equal("GPS WP CROSS TRK", G1000PathData.Fields[At(nameof(G1000PathData.CrossTrackMetres))].Name);
        Assert.Equal("PLANE HEADING DEGREES MAGNETIC", G1000PathData.Fields[At(nameof(G1000PathData.HeadingMagneticDeg))].Name);
        Assert.Equal("L:WTAP_VNav_Vertical_Deviation", G1000PathData.Fields[At(nameof(G1000PathData.VnavDeviationMetres))].Name);
        Assert.Equal("L:WTAP_VNav_Distance_To_BOD", G1000PathData.Fields[At(nameof(G1000PathData.BottomOfDescentMetres))].Name);
        Assert.Equal("L:WTAP_GP_Vertical_Deviation",G1000PathData.Fields[At(nameof(G1000PathData.GlidepathDeviationMetres))].Name);
        Assert.Equal("L:WTAP_GP_Distance", G1000PathData.Fields[At(nameof(G1000PathData.GlidepathDistanceMetres))].Name);
        foreach (int nav in new[] { 1, 2 })
        {
            int radio = At(nav == 1 ? nameof(G1000PathData.Nav1) : nameof(G1000PathData.Nav2));
            int In(string field) => radio + (int)Marshal.OffsetOf<G1000PathRadio>(field) / sizeof(double);
            Assert.Equal($"NAV CDI:{nav}", G1000PathData.Fields[In(nameof(G1000PathRadio.Cdi))].Name);
            Assert.Equal($"NAV GLIDE SLOPE ERROR:{nav}", G1000PathData.Fields[In(nameof(G1000PathRadio.GlideslopeErrorDeg))].Name);
        }
        // An L:var has no unit of its own to convert from (DA40S-3).
        Assert.All(G1000PathData.Fields.Where(f => f.Name.StartsWith("L:", StringComparison.Ordinal)), f => Assert.Equal("number", f.Units));
    }
}
