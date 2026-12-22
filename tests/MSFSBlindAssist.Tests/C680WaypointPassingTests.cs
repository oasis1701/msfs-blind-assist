using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Citation's waypoint passing call, from the FMS's own active leg and the leg before it (the MFD agent's
/// dest() reply). The legs are the BEANO3 arrival into TJSJ flown 2026-12-17.
/// </summary>
public class C680WaypointPassingTests
{
    private const double MetresPerNm = 1852;

    private static SimConnectManager.GpsWaypointData Frame(double nm, double groundSpeed = 300)
        => new() { NextId = "", PrevId = "", DistanceMeters = nm * MetresPerNm, BearingDegrees = 107, EteSeconds = 240, GroundSpeedKnots = groundSpeed };

    private static string Fms(string next, string prev, string leg = "")
        => "{\"ok\":true,\"plan\":true,\"dest\":\"TJSJ\",\"remainingNm\":140,\"next\":\"" + next + "\",\"prev\":\"" + prev + "\"" + leg + "}";

    [Fact]
    public void ThePlanMovingOnToItsNextLegIsCalledOnce()
    {
        var passing = new C680WaypointPassing();
        Assert.Null(passing.Feed(Frame(6.3), Fms("KATOK", "TJSJ")));            // the first frame is a baseline
        Assert.Null(passing.Feed(Frame(0.4), Fms("KATOK", "TJSJ")));
        Assert.Equal("Passing K A T O K. Next B E A N O, 21 miles.", passing.Feed(Frame(21), Fms("BEANO", "KATOK")));
        Assert.Null(passing.Feed(Frame(20.8), Fms("BEANO", "KATOK")));          // said once
    }

    [Fact]
    public void ADirectToOrAPlanEditIsNoPassing()
    {
        var passing = new C680WaypointPassing();
        Assert.Null(passing.Feed(Frame(160), Fms("TJSJ", "MKJP")));
        // Direct To KATOK: the active leg changed, but the leg before it is not the one that was active.
        Assert.Null(passing.Feed(Frame(160), Fms("KATOK", "PPOS")));
        Assert.Null(passing.Feed(Frame(159), Fms("KATOK", "")));
    }

    [Fact]
    public void AParkedPlanChangeIsNoPassing()
    {
        var passing = new C680WaypointPassing();
        Assert.Null(passing.Feed(Frame(0, groundSpeed: 0), Fms("RW30", "MKJP")));
        Assert.Null(passing.Feed(Frame(0, groundSpeed: 0), Fms("TJSJ", "RW30")));   // sequenced on the ground: not moving
    }

    [Fact]
    public void AnUnreadableMfdOrAnUnnamedLegChangesNothing()
    {
        var passing = new C680WaypointPassing();
        Assert.Null(passing.Feed(Frame(6), Fms("KATOK", "TJSJ")));
        Assert.Null(passing.Feed(Frame(5), ""));
        Assert.Null(passing.Feed(Frame(4), "{\"ok\":false,\"error\":\"TypeError\"}"));
        Assert.Null(passing.Feed(Frame(3), Fms("", "KATOK")));                  // a leg with no fix
        // The named leg after it follows the unnamed one, not KATOK: no passing of KATOK is invented.
        Assert.Null(passing.Feed(Frame(9), Fms("MYLET", "")));
        // Read again after the gap, the plan having sequenced meanwhile: the passing is still called.
        var late = new C680WaypointPassing();
        Assert.Null(late.Feed(Frame(6), Fms("KATOK", "TJSJ")));
        Assert.Null(late.Feed(Frame(5), ""));
        Assert.Equal("Passing K A T O K. Next B E A N O, 21 miles.", late.Feed(Frame(21), Fms("BEANO", "KATOK")));
    }

    [Fact]
    public void WithNoStockDistanceTheAvionicsOwnIsSaidAndWithNoneOnlyTheName()
    {
        var withFms = new C680WaypointPassing();
        Assert.Null(withFms.Feed(Frame(0), Fms("KATOK", "TJSJ")));
        Assert.Equal("Passing K A T O K. Next B E A N O, 21 miles.",
            withFms.Feed(Frame(0), Fms("BEANO", "KATOK", ",\"legNm\":21.2,\"legBearing\":107")));

        var without = new C680WaypointPassing();
        Assert.Null(without.Feed(Frame(0), Fms("KATOK", "TJSJ")));
        Assert.Equal("Passing K A T O K. Next B E A N O.", without.Feed(Frame(0), Fms("BEANO", "KATOK")));
    }

    [Fact]
    public void TheDistanceIsTheNewLegsFromTheReplyNeverTheStockFramesOldOne()
    {
        // ILURI to RIDIN, 2026-12-17: at the leg change the stock frame still read the 23.65 miles left to ILURI.
        var passing = new C680WaypointPassing();
        Assert.Null(passing.Feed(Frame(23.62), Fms("ILURI", "PPR", ",\"legNm\":23.62,\"legBearing\":265.9")));
        Assert.Equal("Passing I L U R I. Next R I D I N, 40 miles.",
            passing.Feed(Frame(23.65), Fms("RIDIN", "ILURI", ",\"legNm\":39.61,\"legBearing\":112.46")));
    }

    [Fact]
    public void AResetMakesTheNextFrameABaseline()
    {
        var passing = new C680WaypointPassing();
        Assert.Null(passing.Feed(Frame(6), Fms("KATOK", "TJSJ")));
        passing.Reset();
        Assert.Null(passing.Feed(Frame(21), Fms("BEANO", "KATOK")));
    }

    [Fact]
    public void TheLegBeforeTheActiveOneIsReadFromTheSameReply()
    {
        Assert.Equal("KATOK", C680Destination.PreviousLegName(Fms("BEANO", "KATOK")));
        Assert.Equal("", C680Destination.PreviousLegName(Fms("BEANO", "")));
        Assert.Equal("", C680Destination.PreviousLegName(""));
        Assert.Equal("", C680Destination.PreviousLegName("{\"ok\":true,\"plan\":false}"));
    }

    [Fact]
    public void TheCallHasItsOwnMonitorRow()
    {
        var v = new SkywardC680Definition().GetVariables();
        Assert.Equal("Waypoint Passing Call", v[SkywardC680Definition.WaypointPassingKey].DisplayName);
        Assert.True(v[SkywardC680Definition.WaypointPassingKey].IsAnnounced);
        Assert.False(v[SkywardC680Definition.WaypointPassingKey].ExcludeFromMonitorManager);
    }
}
