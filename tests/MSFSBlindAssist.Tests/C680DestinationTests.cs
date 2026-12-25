using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Output D against the MFD agent's dest() replies measured in flight, 2026-09-15 (EGNX-EBBR, off route over Cork).</summary>
public class C680DestinationTests
{
    [Fact]
    public void ALivePlanSpeaksTheFmsDistanceAndBothTimes()
    {
        const string json = "{\"ok\":true,\"plan\":true,\"dest\":\"EBBR\",\"remainingNm\":539.47,\"nextNm\":404.9,\"next\":\"ITVIP\"}";
        Assert.Equal("Destination EBBR, 539 miles, 1 hour 13 minutes", C680Destination.Compose(json, 4386));
        Assert.Equal("ITVIP", C680Destination.ActiveLegName(json));
    }

    [Fact]
    public void APlanWithNoAvionicsDistanceNeverInventsOne()
        => Assert.Equal("Destination distance not available from the MFD",
            C680Destination.Compose("{\"ok\":true,\"plan\":true,\"dest\":\"KJFK\",\"remainingNm\":null,\"next\":\"DAAVE\"}", 4386));

    [Fact]
    public void NoPlanSaysSo()
        => Assert.Equal("No active flight plan", C680Destination.Compose("{\"ok\":true,\"plan\":false}", null));

    [Fact]
    public void AnUnreadableMfdNeverInventsADistance()
    {
        Assert.Equal("Destination distance not available from the MFD", C680Destination.Compose("", 4386));
        Assert.Equal("Destination distance not available from the MFD", C680Destination.Compose("{not json", null));
        Assert.Equal("", C680Destination.ActiveLegName(""));
        Assert.Equal("", C680Destination.ActiveLegName("{\"ok\":true,\"plan\":false}"));
    }

    [Fact]
    public void ThePlanFlagIsTheFmsOwnAnswerAndUnknownWhenTheMfdIsUnreadable()
    {
        Assert.True(C680Destination.HasPlan("{\"ok\":true,\"plan\":true,\"dest\":\"ESSA\",\"remainingNm\":null,\"nextNm\":21}"));
        Assert.False(C680Destination.HasPlan("{\"ok\":true,\"plan\":false}"));
        Assert.Null(C680Destination.HasPlan(""));
        Assert.Null(C680Destination.HasPlan("{not json"));
        Assert.Null(C680Destination.HasPlan("{\"ok\":false,\"error\":\"TypeError\"}"));
    }

    private static MSFSBlindAssist.Services.GpsWaypointSequencer.Reading Stock(string next, double nm, double bearing, bool plan)
        => new() { NextId = next, DistanceNm = nm, BearingDeg = bearing, EteSeconds = nm > 0 ? 540 : 0, HasPlan = plan, HasGeometry = nm > 0, PassedId = "" };

    [Fact]
    public void ParkedWithThePlanLoadedCtrlWSaysTheAvionicsOwnLegDistance()
    {
        // The stock GPS frame on the ground: the name, no plan flag, distance and bearing 0 (2026-12-17 11:17:30, "T J S J, distance not computed.").
        const string json = "{\"ok\":true,\"plan\":true,\"dest\":\"TJSJ\",\"remainingNm\":616.2,\"next\":\"TJSJ\",\"legNm\":616.2,\"legBearing\":94.4}";
        var reading = C680Destination.WithFms(Stock("TJSJ", 0, 0, plan: false), json);
        Assert.Equal("T J S J, 616 miles, bearing 094.", MSFSBlindAssist.Services.GpsWaypointSequencer.ComposeReadout(reading));
    }

    [Fact]
    public void AStockFrameWithItsNumbersKeepsThemAndItsTime()
    {
        const string json = "{\"ok\":true,\"plan\":true,\"dest\":\"TJSJ\",\"remainingNm\":97,\"next\":\"BEANO\",\"legNm\":5.6,\"legBearing\":106.7}";
        var reading = C680Destination.WithFms(Stock("BEANO", 5.5, 107, plan: true), json);
        Assert.Equal(5.5, reading.DistanceNm);
        Assert.Equal(107, reading.BearingDeg);
        Assert.Equal(540, reading.EteSeconds);
    }

    [Fact]
    public void WithNoFigureFromTheAvionicsNothingIsInvented()
    {
        var stock = Stock("TJSJ", 0, 0, plan: true);
        foreach (string json in new[] { "", "{not json", "{\"ok\":false,\"error\":\"TypeError\"}",
                     "{\"ok\":true,\"plan\":true,\"dest\":\"TJSJ\",\"remainingNm\":null,\"next\":\"TJSJ\",\"legNm\":null,\"legBearing\":null}",
                     "{\"ok\":true,\"plan\":true,\"dest\":\"TJSJ\",\"remainingNm\":null,\"next\":\"TJSJ\"}" })
            Assert.Equal("T J S J, distance not computed.", MSFSBlindAssist.Services.GpsWaypointSequencer.ComposeReadout(C680Destination.WithFms(stock, json)));
    }

    [Fact]
    public void ThePlanIsTheFmsOwnAnswerForCtrlWToo()
    {
        // The stock flag read 0 with a plan loaded over ACARS: Ctrl+W said "No active flight plan." (2026-12-17 11:16:42).
        const string json = "{\"ok\":true,\"plan\":true,\"dest\":\"TJSJ\",\"remainingNm\":616,\"next\":\"TJSJ\",\"legNm\":616,\"legBearing\":360}";
        var reading = C680Destination.WithFms(Stock("TJSJ", 0, 0, plan: false), json);
        Assert.True(reading.HasPlan);
        Assert.Equal(0, reading.BearingDeg);
        Assert.False(C680Destination.WithFms(Stock("", 0, 0, plan: false), "{\"ok\":true,\"plan\":false}").HasPlan);
    }

    [Fact]
    public void TimesReadAsWords()
    {
        Assert.Equal("time not available", C680Destination.Hm(0));
        Assert.Equal("time not available", C680Destination.Hm(null));
        Assert.Equal("2 hours 5 minutes", C680Destination.Hm(7500));
        Assert.Equal("59 minutes", C680Destination.Hm(3540));
    }

    // A ground speed of 0 leaves the ETE unbounded: no time span holds it, and the readout says so instead of throwing.
    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    [InlineData(1e300)]
    [InlineData(-60.0)]
    public void ATimeNoSpanHoldsIsNotAvailable(double seconds)
        => Assert.Equal("time not available", C680Destination.Hm(seconds));
}
