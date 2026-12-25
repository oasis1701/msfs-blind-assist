using System.Globalization;
using System.Text.Json;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Alt+S reading of the MFD map's Flight Plan Text inset, from the MFD agent's pane() "fpl" part in
/// the shape tools/c680-efb-test/mfd-fpl-text.test.js pins against the WT G3000 v2 DOM.
/// </summary>
public class C680FlightPlanTextTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static C680FlightPlanText.Inset? Parse(string json) => JsonSerializer.Deserialize<C680FlightPlanText.Inset>(json, Json);

    private const string FullPane = """
        {"inset":true,"cum":false,"offroute":false,"rows":[
          {"kind":"segment","name":"Departure – ESSA","active":false,"heading":false,"dtk":"","dis":"","fuel":"","ete":"","eta":"","alt":null},
          {"kind":"leg","name":"RW19R","active":false,"heading":false,"dtk":"","dis":"","fuel":"","ete":"","eta":"","alt":null},
          {"kind":"leg","name":"ARS","active":true,"heading":false,"dtk":"192°","dis":"12.3 NM","fuel":"4210 LB","ete":"03:41","eta":"14:05 LCL",
           "alt":{"kind":"atorabove","l1":"5000FT","l2":"","cyan":true,"edited":false,"invalid":false}},
          {"kind":"leg","name":"(4000)","active":false,"heading":true,"dtk":"215°","dis":"____ NM","fuel":"","ete":"__:__","eta":"",
           "alt":{"kind":"unused","l1":"FL120","l2":"","cyan":false,"edited":false,"invalid":false}},
          {"kind":"approach","name":"Approach – EDDF ILS 25R","active":false,"heading":false,"dtk":"","dis":"","fuel":"","ete":"","eta":"","alt":null}
        ]}
        """;

    [Fact]
    public void EveryRowIsOneLineInTheScreensColumnOrder()
    {
        var lines = C680FlightPlanText.Compose(Parse(FullPane));
        Assert.Equal(new[]
        {
            "Flight Plan Text, leg distance and time",
            "Departure – ESSA",
            "RW19R",
            "ARS, active leg: course 192°, distance 12.3 NM, altitude at or above 5000 feet, fuel 4210 LB, time 03:41, arrival 14:05 LCL",
            "(4000): heading 215°, altitude predicted flight level 120",
            "Approach – EDDF ILS 25R",
        }, lines);
    }

    /// <summary>The agent's reply read live 2026-12-11 at ESSA, ESSA-EDDF plan loaded, half pane, on the ground.</summary>
    [Fact]
    public void TheLiveEssaReadingSpeaksPlainZerosAndSkipsBlankFields()
    {
        const string live = "{\"inset\":true,\"cum\":false,\"offroute\":false,\"rows\":[" +
            "{\"kind\":\"segment\",\"name\":\"Departure – ESSA–RW0̸1L.NOSL6C\",\"active\":false,\"heading\":false,\"dtk\":\"\",\"dis\":\"\",\"fuel\":\"\",\"ete\":\"\",\"eta\":\"\",\"alt\":null}," +
            "{\"kind\":\"leg\",\"name\":\"RW0̸1L\",\"active\":false,\"heading\":false,\"dtk\":\"\",\"dis\":\"\",\"fuel\":\"\",\"ete\":\"\",\"eta\":\"\",\"alt\":null}," +
            "{\"kind\":\"leg\",\"name\":\"SA421\",\"active\":true,\"heading\":false,\"dtk\":\"003°\",\"dis\":\"1.8 NM\",\"fuel\":\"\",\"ete\":\"__:__\",\"eta\":\"\",\"alt\":null}," +
            "{\"kind\":\"leg\",\"name\":\"60̸0̸ FT\",\"active\":false,\"heading\":false,\"dtk\":\"004°\",\"dis\":\"0.0 NM\",\"fuel\":\"\",\"ete\":\"__:__\",\"eta\":\"\",\"alt\":null}," +
            "{\"kind\":\"leg\",\"name\":\"SA850̸\",\"active\":false,\"heading\":false,\"dtk\":\"004°\",\"dis\":\"4.7 NM\",\"fuel\":\"\",\"ete\":\"__:__\",\"eta\":\"\",\"alt\":null}]}";
        Assert.Equal(new[]
        {
            "Flight Plan Text, leg distance and time",
            "Departure – ESSA–RW01L.NOSL6C",
            "RW01L",
            "SA421, active leg: course 003°, distance 1.8 NM",
            "600 FT: course 004°, distance 0.0 NM",
            "SA850: course 004°, distance 4.7 NM",
        }, C680FlightPlanText.Compose(Parse(live)));
    }

    [Fact]
    public void ACumulativeInsetSaysTotalDistanceAndTime()
    {
        var fpl = Parse(FullPane)!; fpl.cum = true;
        var lines = C680FlightPlanText.Compose(fpl);
        Assert.Equal("Flight Plan Text, cumulative distance and time", lines[0]);
        Assert.Contains("total distance 12.3 NM", lines[3]);
        Assert.Contains("total time 03:41", lines[3]);
    }

    [Fact]
    public void AHalfPaneHasNoFuelOrArrival()
    {
        var row = new C680FlightPlanText.Row { kind = "leg", name = "KEKAD", dtk = "214°", dis = "45.0 NM" };
        Assert.Equal("KEKAD: course 214°, distance 45.0 NM", C680FlightPlanText.RowLine(row, false));
    }

    [Fact]
    public void TheInsetOffSaysHowToTurnItOn()
    {
        var lines = C680FlightPlanText.Compose(Parse("""{"inset":false,"cum":false,"offroute":false,"rows":[]}"""));
        Assert.Equal(new[] { C680FlightPlanText.OffLine }, lines);
        Assert.Contains("Flight Plan Text is off", lines[0]);
        Assert.Contains("Inset Window", lines[0]);
    }

    [Fact]
    public void OffrouteAndAnEmptyPlanAreSaid()
    {
        Assert.Equal(new[] { "Flight Plan Text, leg distance and time", "Offroute direct to", "No flight plan legs" },
            C680FlightPlanText.Compose(Parse("""{"inset":true,"cum":false,"offroute":true,"rows":[]}""")));
    }

    [Theory]
    [InlineData("at", "3000FT", "", true, "at 3000 feet")]
    [InlineData("atorbelow", "FL250", "", true, "at or below flight level 250")]
    [InlineData("between", "12000FT", "5000FT", true, "between 5000 feet and 12000 feet")]
    [InlineData("at", "3000 FT", "", false, "at 3000 feet, not designated")]
    [InlineData("unused", "9821FT", "", false, "predicted 9821 feet")]
    [InlineData("unused", "_____FT", "", false, "")]
    [InlineData("at", "FL___", "", true, "")]
    public void AltitudeReadsAsTheG3000SourceMeansIt(string kind, string l1, string l2, bool cyan, string expected)
        => Assert.Equal(expected, C680FlightPlanText.AltitudeWords(new C680FlightPlanText.Altitude { kind = kind, l1 = l1, l2 = l2, cyan = cyan }));

    [Fact]
    public void EditedAndInvalidAreSaid()
        => Assert.Equal("at 3000 feet, edited, invalid",
            C680FlightPlanText.AltitudeWords(new C680FlightPlanText.Altitude { kind = "at", l1 = "3000FT", cyan = true, edited = true, invalid = true }));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void ACommaDecimalWindowsReadsTheScreensOwnFigures(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var lines = C680FlightPlanText.Compose(Parse(FullPane));
            Assert.Equal("ARS, active leg: course 192°, distance 12.3 NM, altitude at or above 5000 feet, fuel 4210 LB, time 03:41, arrival 14:05 LCL", lines[3]);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
