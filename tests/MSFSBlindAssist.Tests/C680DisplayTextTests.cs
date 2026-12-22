using System.Globalization;
using System.Text.Json;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The touchscreen windows' Display and Top strip stops: the wording of the MFD agent's navBar(), the PFD agent's
/// extras() and the GTC agent's displayPane(), in the shapes tools/c680-efb-test (mfd-display, pfd-extras,
/// gtc-display) pins against the page.
/// </summary>
public class C680DisplayTextTests
{
    private const string Bar = """
        {"ok":true,"fields":[{"title":"GS","value":"0 KT"},{"title":"DTK","value":"___°"},{"title":"TRK","value":"303°"},
         {"title":"ETE","value":"__:__"},{"title":"DIS","value":"__._ NM"},{"title":"ETA","value":"14 : 05 UTC"},
         {"title":"LDG","value":"__ : __ UTC"},{"title":"","value":"x"}]}
        """;

    [Fact]
    public void TopStripIsEachFieldTitleAndValueWithBlanksAsNone()
    {
        Assert.Equal(new[] { "GS: 0 KT", "DTK: none", "TRK: 303°", "ETE: none", "DIS: none", "ETA: 14:05 UTC", "LDG: none" },
            C680DisplayText.TopStrip(Bar));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TopStripAndPfdLinesKeepTheScreensOwnDecimalsUnderAnyCulture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(new[] { "DIS: 12.5 NM" }, C680DisplayText.TopStrip("""{"ok":true,"fields":[{"title":"DIS","value":"12.5 NM"}]}"""));
            Assert.Equal(new[] { "COM 1 121.230, FLT ID HBSOV" },
                C680DisplayText.PfdExtras("""{"ok":true,"rows":["COM 1 121.230, FLT ID HBSOV"]}"""));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void NoAnswerOrABadAnswerReadsNothing()
    {
        Assert.Empty(C680DisplayText.TopStrip(""));
        Assert.Empty(C680DisplayText.TopStrip("""{"ok":false}"""));
        Assert.Empty(C680DisplayText.TopStrip("not json"));
        Assert.Empty(C680DisplayText.PfdExtras(null));
    }

    [Fact]
    public void PfdLinesSayBlankFieldsAsNoneAndJoinTheClock()
    {
        Assert.Equal(new[] { "Active leg: KSAF to SAF, DIS 4.9 NM, ETE none", "TMR 0:00:00, UTC 15:51" },
            C680DisplayText.PfdExtras("""{"ok":true,"rows":["Active leg: KSAF to SAF, DIS 4.9 NM, ETE __:__","TMR 0:00:00, UTC 15 :51",""]}"""));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void APreselectThePfdShowsAsDashesReadsNotSet(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var readout = new[] { "Altitude: 1326 feet", "Altitude preselect: 0 feet", "Vertical speed: level" };
            Assert.Equal(new[] { "Altitude: 1326 feet", C680PfdReadout.PreselectNotSet, "Vertical speed: level", "AOA 0.35", "RA 5" },
                C680DisplayText.PfdDisplay(readout, """{"ok":true,"rows":["AOA 0.35","RA 5"],"preselectSet":false}"""));
            // Shown (or not known): the readout's own figure stands.
            Assert.Equal(readout.Append("RA 5"), C680DisplayText.PfdDisplay(readout, """{"ok":true,"rows":["RA 5"],"preselectSet":true}"""));
            Assert.Equal(readout.Append("RA 5"), C680DisplayText.PfdDisplay(readout, """{"ok":true,"rows":["RA 5"],"preselectSet":null}"""));
            Assert.Equal(readout, C680DisplayText.PfdDisplay(readout, null));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    // Seen 2026-12-14 in flight with the Meters Overlay on: 13108 M beside the tape, 13106 M under the preselect.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheMetersOverlayFollowsTheAltitudeAndPreselectRowsAsTheScreenShowsThem(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var readout = new[] { "Speed: 250 knots", "Altitude: 43005 feet", "Altitude preselect: 43000 feet", "Vertical speed: level" };
            Assert.Equal(new[] { "Speed: 250 knots", "Altitude: 43005 feet", "Metric altitude: 13108 M", "Altitude preselect: 43000 feet",
                    "Metric preselect: 13106 M", "Vertical speed: level", "RA 5" },
                C680DisplayText.PfdDisplay(readout, """{"ok":true,"rows":["RA 5"],"preselectSet":true,"metricAlt":"13108 M","metricPreselect":"13106 M"}"""));
            // Overlay off (both empty) or an older agent (no fields): nothing added.
            Assert.Equal(readout.Append("RA 5"),
                C680DisplayText.PfdDisplay(readout, """{"ok":true,"rows":["RA 5"],"preselectSet":true,"metricAlt":"","metricPreselect":""}"""));
            Assert.Equal(readout.Append("RA 5"), C680DisplayText.PfdDisplay(readout, """{"ok":true,"rows":["RA 5"],"preselectSet":true}"""));
            // A failed reply adds nothing.
            Assert.Equal(readout, C680DisplayText.PfdDisplay(readout, """{"ok":false,"metricAlt":"13108 M","rows":[]}"""));
            // The preselect unset (dashes, so no metric preselect): only the altitude's metres.
            Assert.Equal(new[] { "Speed: 250 knots", "Altitude: 43005 feet", "Metric altitude: 13108 M", C680PfdReadout.PreselectNotSet, "Vertical speed: level" },
                C680DisplayText.PfdDisplay(readout, """{"ok":true,"rows":[],"preselectSet":false,"metricAlt":"13108 M","metricPreselect":""}"""));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void TheHeadingBugAtNorthReads360AsThePfdDraws()
    {
        var f = new C680PfdFlight(Heading: 0.2, HeadingBug: 0);
        Assert.Equal("Heading: 360, bug 360", C680PfdReadout.HeadingRow(f));
        Assert.Equal("Heading: 005, bug 270", C680PfdReadout.HeadingRow(new C680PfdFlight(Heading: 5, HeadingBug: 270)));
    }

    [Fact]
    public void TheSlashedZeroReadsAsAPlainZero()
        => Assert.Equal("RW01L", C680DisplayText.Clean("RW0̸1L"));

    [Theory]
    [InlineData("""{"ok":true,"index":2,"pane":"LeftMfd","mode":"MFD"}""", "left")]
    [InlineData("""{"ok":true,"index":3,"pane":"RightMfd","mode":"MFD"}""", "right")]
    [InlineData("""{"ok":true,"index":1,"pane":"LeftPfd","mode":"PFD"}""", null)]
    [InlineData("""{"ok":false}""", null)]
    [InlineData("", null)]
    public void TheMfdHalfIsTheOneTheTouchscreenNames(string reply, string? side)
        => Assert.Equal(side, C680DisplayText.MfdSide(reply));

    [Fact]
    public void OnlyTheInsetsSegmentLinesMayExpand()
    {
        var fpl = JsonSerializer.Deserialize<C680FlightPlanText.Inset>("""
            {"inset":true,"cum":false,"offroute":false,"rows":[
              {"kind":"leg","name":"SAF","active":true,"heading":false,"dtk":"158°","dis":"4.9 NM","fuel":"","ete":"","eta":"","alt":null},
              {"kind":"segment","name":"Airway – V611.CIM (collapsed)","active":false,"heading":false,"dtk":"","dis":"","fuel":"","ete":"","eta":"","alt":null},
              {"kind":"segment","name":"Enroute","active":false,"heading":false,"dtk":"","dis":"","fuel":"","ete":"","eta":"","alt":null}]}
            """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        var lines = C680FlightPlanText.Compose(fpl);
        var expandable = C680FlightPlanText.ExpandableLines(fpl);
        Assert.Equal(new[] { "Airway – V611.CIM (collapsed)", "Enroute" }, expandable);
        Assert.All(expandable, l => Assert.Contains(l, lines));   // Enter finds the line the window shows
        Assert.Empty(C680FlightPlanText.ExpandableLines(new C680FlightPlanText.Inset { inset = false }));
    }
}
