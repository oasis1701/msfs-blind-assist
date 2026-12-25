using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Output Alt+P's PFD readout: the FMA rows, the autopilot line and the needles in dots, on the WT G3000's own scaling
/// (NAV CDI / 127 and -GS error / 0.7 full scale, two dots to full scale, the pointer held at 1.25). Under de-DE and
/// sv-SE too: a comma-decimal PC must still hear "0.4 dots" (CORE-21).
/// </summary>
public sealed class C680PfdReadoutTests
{
    private static T Under<T>(string culture, Func<T> f)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try { return f(); }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData(0.2, false, "0.4 dots right")]
    [InlineData(-0.6, false, "1.2 dots left")]
    [InlineData(0.6, true, "1.2 dots above")]
    [InlineData(-0.25, true, "0.5 dots below")]
    [InlineData(0.01, false, "centred")]
    [InlineData(-0.02, true, "centred")]
    [InlineData(1.0, false, "2.0 dots right")]
    [InlineData(1.25, false, "at the right edge")]
    [InlineData(-3, false, "at the left edge")]
    [InlineData(1.3, true, "at the top edge")]
    [InlineData(-1.25, true, "at the bottom edge")]
    public void APointerIsSaidInTenthsOfADotOrAtItsEdge(double fullScale, bool vertical, string words)
    {
        foreach (var culture in new[] { "en-US", "de-DE", "sv-SE" })
            Assert.Equal(words, Under(culture, () => C680PfdReadout.Pointer(fullScale, vertical)));
    }

    [Fact]
    public void ALocalizerAndGlideslopeReadInTheG3000sOwnScale()
    {
        // NAV CDI 25.4 is 0.2 of full scale (0.4 dots right); a GS error of -0.21 degrees (below the path) puts the
        // glideslope pointer 0.3 full scale up: 0.6 dots above.
        var n = new C680NavNeedles(0, HasNav: true, HasLocalizer: true, HasGlideslope: true, Cdi: 25.4, GlideslopeErrorDeg: -0.21);
        foreach (var culture in new[] { "de-DE", "sv-SE" })
            Assert.Equal(new[] { "Localizer, LOC1: pointer 0.4 dots right", "Glideslope: pointer 0.6 dots above" },
                Under(culture, () => C680PfdReadout.NeedleRows(n)));
    }

    [Fact]
    public void TheSecondReceiverAndAStationAreNamedAsThePfdNamesThem()
    {
        var vor = new C680NavNeedles(1, HasNav: true, HasLocalizer: false, HasGlideslope: false, Cdi: -63.5, GlideslopeErrorDeg: 0);
        Assert.Equal(new[] { "Course, VOR2: pointer 1.0 dots left", "No glideslope" }, C680PfdReadout.NeedleRows(vor));
        var dead = new C680NavNeedles(0, HasNav: false, HasLocalizer: false, HasGlideslope: false, Cdi: 0, GlideslopeErrorDeg: 0);
        Assert.Equal(new[] { "Course, NAV1: no signal", "No glideslope" }, C680PfdReadout.NeedleRows(dead));
    }

    [Fact]
    public void AnUnreadOrGarbageValueSaysNotAvailableNeverANumber()
    {
        var unread = new C680NavNeedles(0, HasNav: true, HasLocalizer: true, HasGlideslope: true);
        Assert.Equal(new[] { "Localizer, LOC1: not available", "Glideslope: not available" }, C680PfdReadout.NeedleRows(unread));
        var nan = new C680NavNeedles(0, HasNav: true, HasLocalizer: true, HasGlideslope: true, Cdi: double.NaN, GlideslopeErrorDeg: 3.99988e252);
        Assert.Equal(new[] { "Localizer, LOC1: not available", "Glideslope: not available" }, C680PfdReadout.NeedleRows(nan));
        Assert.Equal(new[] { "Navigation source: not available" }, C680PfdReadout.NeedleRows(new C680NavNeedles(null)));
        Assert.Equal(new[] { "Navigation source: not available" }, C680PfdReadout.NeedleRows(new C680NavNeedles(7)));
    }

    [Fact]
    public void AnFmsSourceReadsTheGpsSimVarsTheG3000Writes()
    {
        // GpsSynchronizer writes GPS WP CROSS TRK = -xtk and GPS VERTICAL ERROR = -deviation (metres); the PFD shows
        // -xtk / scale and deviation / scale. 185.2 m on a 1852 m (1 nm) scale is 0.1 full scale: 0.2 dots right.
        var fms = new C680NavNeedles(2, FmsActive: true, CrossTrackM: 185.2, CdiScaleM: 1852,
            HasGlidepath: true, VerticalErrorM: -15, GsiScaleM: 50);
        foreach (var culture in new[] { "de-DE", "sv-SE" })
            Assert.Equal(new[] { "Course, FMS: pointer 0.2 dots right", "Glidepath: pointer 0.6 dots above" },
                Under(culture, () => C680PfdReadout.NeedleRows(fms)));
    }

    [Fact]
    public void AnFmsSourceWithoutAValidScaleOrPlanSaysSo()
    {
        var noScale = new C680NavNeedles(3, FmsActive: true, CrossTrackM: 100, CdiScaleM: 0, HasGlidepath: true, VerticalErrorM: 5, GsiScaleM: 0);
        Assert.Equal(new[] { "Course, FMS: not available", "Glidepath: not available" }, C680PfdReadout.NeedleRows(noScale));
        var noPlan = new C680NavNeedles(2, FmsActive: false, CrossTrackM: 0, CdiScaleM: 1852, HasGlidepath: false);
        Assert.Equal(new[] { "Course, FMS: no active flight plan", "No glidepath" }, C680PfdReadout.NeedleRows(noPlan));
        var garbage = new C680NavNeedles(2, FmsActive: true, CrossTrackM: 3.99988e252, CdiScaleM: 1852, HasGlidepath: null);
        Assert.Equal(new[] { "Course, FMS: not available", "Glidepath: not available" }, C680PfdReadout.NeedleRows(garbage));
    }

    [Theory]
    [InlineData(1, 1, 1, 1, "Autopilot: AP, YD, FD")]
    [InlineData(0, 1, 1, 0, "Autopilot: YD, FD left")]
    [InlineData(0, 0, 0, 1, "Autopilot: FD right")]
    [InlineData(0, 0, 0, 0, "Autopilot: none")]
    public void TheAutopilotLineNamesWhatIsEngaged(double ap, double yd, double fdL, double fdR, string line)
        => Assert.Equal(line, C680PfdReadout.AutopilotRow(ap, yd, fdL, fdR));

    [Fact]
    public void TheAutopilotLineSaysWhenNothingIsRead()
        => Assert.Equal("Autopilot: not yet read", C680PfdReadout.AutopilotRow(null, null, null, null));

    [Fact]
    public void TheRowsAreTheFmaThenTheAutopilotThenTheNeedles()
    {
        var fma = C680FmaSpeech.Rows(new C680FmaReading("SPD", "", "HDG", "LOC", "ALT", "", "GS", false));
        var rows = C680PfdReadout.Rows(fma, "Autopilot: AP, YD, FD",
            C680PfdReadout.NeedleRows(new C680NavNeedles(0, HasNav: true, HasLocalizer: true, HasGlideslope: true, Cdi: 0, GlideslopeErrorDeg: 0)));
        Assert.Equal(new[]
        {
            "Autothrottle: SPD", "Lateral: HDG, LOC armed", "Vertical: ALT, GS armed", "Autopilot: AP, YD, FD",
            "Localizer, LOC1: pointer centred", "Glideslope: pointer centred"
        }, rows);
    }

    [Fact]
    public void TheWholePfdReadsTopToBottom()
    {
        var fma = C680FmaSpeech.Rows(new C680FmaReading("SPD", "", "HDG", "LOC", "ALT", "", "GS", false));
        var f = new C680PfdFlight(Ias: 244.6, Mach: 0.62, SpeedTarget: 250, MachTarget: 0.7, TargetIsMach: false, SpeedManual: true,
            Altitude: 12340.4, Preselect: 15000, VerticalSpeed: 1512, VsTarget: 1500, VsMode: true, Heading: 95.2, HeadingBug: 359.8,
            BaroHpa: 1013.25, BaroStd: false, MinimumsMode: 1, DecisionAltitude: 1200, DecisionHeight: 0,
            VnavPath: true, VnavTargetAltM: 3048, RequiredVs: -1800, TodM: 222.3 * 1852, GroundSpeed: 430);
        var rows = C680PfdReadout.Rows(fma, "Autopilot: AP, YD, FD", f, 0.4,
            C680PfdReadout.NeedleRows(new C680NavNeedles(0, HasNav: true, HasLocalizer: true, HasGlideslope: true, Cdi: 0, GlideslopeErrorDeg: 0)));
        Assert.Equal(new[]
        {
            "Autothrottle: SPD", "Lateral: HDG, LOC armed", "Vertical: ALT, GS armed", "Autopilot: AP, YD, FD",
            "Airspeed: 245 knots, Mach 0.62", "Speed target: 250 knots, Manual",
            "Altitude: 12340 feet", "Altitude preselect: 15000 feet", "Vertical speed: 1512 feet per minute up, target 1500",
            "Heading: 095, bug 360",
            "Localizer, LOC1: pointer centred", "Glideslope: pointer centred",
            "Baro: 1013, 29.92", "Minimums: baro 1200 feet",
            "VNAV: target altitude 10000 feet, required vertical speed -1800 feet per minute",
            "Top of descent: 31 minutes, 222 miles",
        }, rows);
    }

    [Theory]
    [InlineData(0.39, 0.4, "Airspeed: 200 knots")]
    [InlineData(0.40, 0.4, "Airspeed: 200 knots, Mach 0.40")]
    [InlineData(0.20, null, "Airspeed: 200 knots, Mach 0.20")]
    public void MachShowsFromThePanelsThreshold(double mach, double? threshold, string line)
        => Assert.Equal(line, C680PfdReadout.SpeedRows(new C680PfdFlight(Ias: 200, Mach: mach), threshold)[0]);

    [Theory]
    [InlineData(false, 400000.0, 400.0, "Top of descent: not shown yet")]
    [InlineData(true, 0.0, 400.0, "Top of descent: none ahead")]
    [InlineData(true, 185200.0, 0.0, "Top of descent: 100 miles")]
    [InlineData(true, 185200.0, 400.0, "Top of descent: 15 minutes, 100 miles")]
    [InlineData(true, 1852000.0, 400.0, "Top of descent: 2 hours 30 minutes, 1000 miles")]
    public void TopOfDescentSaysWhatTheVnavPageShows(bool path, double metres, double gs, string line)
        => Assert.Equal(line, C680PfdReadout.TopOfDescent(path, metres, gs));

    [Theory]
    [InlineData(0, "Minimums: off")]
    [InlineData(2, "Minimums: radio 200 feet")]
    public void MinimumsFollowTheG3000sMode(double mode, string line)
        => Assert.Equal(line, C680PfdReadout.MinimumsRow(mode, 1200, 200));

    [Fact]
    public void BaroStandardAndLevelRead()
    {
        var f = new C680PfdFlight(BaroHpa: 1013.25, BaroStd: true, VerticalSpeed: -40);
        Assert.Equal("Baro: standard", C680PfdReadout.LowerRows(f)[0]);
        Assert.Equal("Vertical speed: level", C680PfdReadout.AltitudeRows(f)[2]);
        Assert.Equal("Vertical speed: 800 feet per minute down",
            C680PfdReadout.AltitudeRows(new C680PfdFlight(VerticalSpeed: -800))[2]);
    }

    [Fact]
    public void TheRowsReadTheSameUnderACommaDecimalCulture()
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("Airspeed: 245 knots, Mach 0.62", C680PfdReadout.SpeedRows(new C680PfdFlight(Ias: 245, Mach: 0.62), 0.4)[0]);
            Assert.Equal("Baro: 1013, 29.92", C680PfdReadout.LowerRows(new C680PfdFlight(BaroHpa: 1013.25, BaroStd: false))[0]);
            Assert.Equal("Speed target: Mach 0.70, FMS", C680PfdReadout.SpeedRows(
                new C680PfdFlight(MachTarget: 0.7, TargetIsMach: true, SpeedManual: false), 0.4)[1]);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void ThePanelFilesMachThresholdIsTheAirspeedBoxs()
        => Assert.Equal(0.4, C680PanelFile.ReadMachThreshold(
            "<PlaneHTMLConfig><AirspeedIndicator><BottomDisplay mode=\"Mach\" mach-threshold=\"0.4\" /></AirspeedIndicator></PlaneHTMLConfig>"));

    // The needles are read on request, never batched (VAR-7, [C680-38]); each PFD's nav source comes through the mirror.
    [Fact]
    public void TheNeedleVariablesAreOnRequestReadsOfTheG3000sSimVars()
    {
        var vars = new SkywardC680Definition().GetVariables();
        foreach (var n in new[] { 1, 2 })
        {
            Assert.Equal($"NAV CDI:{n}", vars[$"C680_NAV_CDI_{n}"].Name);
            Assert.Equal($"NAV GLIDE SLOPE ERROR:{n}", vars[$"C680_NAV_GS_ERROR_{n}"].Name);
            Assert.Equal($"NAV HAS NAV:{n}", vars[$"C680_NAV_HAS_NAV_{n}"].Name);
            Assert.Equal($"NAV HAS LOCALIZER:{n}", vars[$"C680_NAV_HAS_LOC_{n}"].Name);
            Assert.Equal($"NAV HAS GLIDE SLOPE:{n}", vars[$"C680_NAV_HAS_GS_{n}"].Name);
        }
        Assert.Equal(C680SwitchMirror.NavSource1, vars["C680_NAV_SOURCE_1"].Name);
        Assert.Equal(C680SwitchMirror.NavSource2, vars["C680_NAV_SOURCE_2"].Name);
        foreach (var key in vars.Keys.Where(k => k.StartsWith("C680_NAV_", StringComparison.Ordinal) || k.StartsWith("C680_GPS_", StringComparison.Ordinal)))
        {
            Assert.Equal(UpdateFrequency.OnRequest, vars[key].UpdateFrequency);
            Assert.False(vars[key].IsAnnounced, key);
        }
    }

    [Theory]
    [InlineData(C680Sim.Fs2020, 1, 1)]
    [InlineData(C680Sim.Fs2024, 1, 1)]   // one source for both PFDs there too (live 2026-12-23)
    public void EachPfdsNavSourceIsCopiedFromTheSimulatorsIndex(C680Sim sim, int left, int right)
        => Assert.Contains(
            $"(L:WTGarmin_Nav_ActiveNavSource:{left}) (>L:MSFSBA_C680_NAV_SOURCE_1) (L:WTGarmin_Nav_ActiveNavSource:{right}) (>L:MSFSBA_C680_NAV_SOURCE_2) ",
            C680SwitchMirror.CodeFor(sim));
}
