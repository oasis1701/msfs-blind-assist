using System.Globalization;
using System.Text.Json;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The MFD Traffic Map's Display stop lines, from the MFD agent's pane() "traffic" part in the shape
/// tools/c680-efb-test/mfd-display.test.js pins against the WT G3000 v2 map.
/// </summary>
public class C680TrafficTextTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static C680TrafficText.Traffic? Parse(string json) => JsonSerializer.Deserialize<C680TrafficText.Traffic>(json, Json);

    private const string Mixed = """
        {"shown":true,"labels":true,"relative":true,"intruders":[
          {"level":"None","nm":5.04,"deg":180,"alt":-20,"trend":0,"offScale":false},
          {"level":"ProximityAdvisory","nm":4,"deg":-90.4,"alt":10,"trend":0,"offScale":false},
          {"level":"TrafficAdvisory","nm":8.2,"deg":-120,"alt":2,"trend":0,"offScale":true},
          {"level":"TrafficAdvisory","nm":3,"deg":37.6,"alt":5,"trend":-1,"offScale":false},
          {"level":"ResolutionAdvisory","nm":1.5,"deg":0.3,"alt":0,"trend":1,"offScale":false}
        ]}
        """;

    [Fact]
    public void HighestAlertFirstThenNearest()
    {
        Assert.Equal(new[]
        {
            "resolution advisory, 12 o'clock, 1.5 NM, +0, climbing",
            "traffic advisory, 1 o'clock, 3.0 NM, +5, descending",
            "traffic advisory, off scale, 8 o'clock, 8.2 NM, +2",
            "proximate traffic, 9 o'clock, 4.0 NM, +10",
            "other traffic, 6 o'clock, 5.0 NM, -20",
        }, C680TrafficText.Compose(Parse(Mixed)));
    }

    [Fact]
    public void NoIntruderOrAHiddenLayerReadsNoTrafficShown()
    {
        Assert.Equal(new[] { C680TrafficText.NoTraffic }, C680TrafficText.Compose(Parse("""{"shown":true,"intruders":[]}""")));
        Assert.Equal(new[] { C680TrafficText.NoTraffic },
            C680TrafficText.Compose(Parse("""{"shown":false,"intruders":[{"level":"TrafficAdvisory","nm":2,"deg":0,"alt":0,"trend":0}]}""")));
    }

    [Fact]
    public void AnUnreadMapAddsNothing() => Assert.Empty(C680TrafficText.Compose(null));

    [Fact]
    public void WithoutLabelsTheAltitudeAndArrowAreLeftOut()
    {
        var lines = C680TrafficText.Compose(Parse("""
            {"shown":true,"labels":false,"intruders":[{"level":"TrafficAdvisory","nm":2,"deg":90,"alt":5,"trend":1}]}
            """));
        Assert.Equal(new[] { "traffic advisory, 3 o'clock, 2.0 NM" }, lines);
    }

    [Fact]
    public void AbsoluteAltitudeReadsTheLabelsHundreds()
    {
        Assert.Equal("altitude 120", C680TrafficText.AltitudeLabel(120, relative: false));
        Assert.Equal("-3", C680TrafficText.AltitudeLabel(-3, relative: true));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void NumbersAreInvariantUnderACommaDecimalCulture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var lines = C680TrafficText.Compose(Parse(Mixed));
            Assert.Equal("traffic advisory, 1 o'clock, 3.0 NM, +5, descending", lines[1]);
            Assert.Equal("altitude -15", C680TrafficText.AltitudeLabel(-15, relative: false));
        }
        finally { CultureInfo.CurrentCulture = before; CultureInfo.CurrentUICulture = before; }
    }
}
