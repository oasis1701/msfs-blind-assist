using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The part of the G1000's flight plan in the passing call and Ctrl+W (DA40A-31): said once by the passing call as the
/// flight comes into it, always by Ctrl+W, and never BA's own idea of it. The names are the plan's of KSAF to KABQ.
/// </summary>
public class G1000SegmentNameTests
{
    private readonly SpeechCapture _said = new();
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private readonly G1000Waypoints _way;
    private DateTime _now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private string _display = "";
    private bool _muted;

    public G1000SegmentNameTests()
    {
        _way = new G1000Waypoints("test", _ => Task.FromResult(_display), () => _muted, G1000Waypoints.NauticalMilesText, "tod", "leg")
        {
            Now = () => _now,
            Wait = _ => new TaskCompletionSource().Task,      // the read and the frame decide, never the clock
        };
        _way.Attach(_sim, _said);
    }

    /// <summary>One GPS frame a second and a half on, the display read before it: the sim's own idents are blank, as on a procedure.</summary>
    private async Task Fly(string prev, string next, string segment, double nm = 5)
    {
        _display = $"{prev}|{next}|{segment}";
        Frame(nm);                 // asks
        await _way.LegRead;
        Frame(nm);                 // has the answer, and asks again
        await _way.LegRead;
    }

    private void Frame(double nm, string simNext = "")
    {
        _now = _now.AddSeconds(1.5);
        var data = new SimConnectManager.GpsWaypointData { NextId = simNext, PrevId = "", DistanceMeters = nm * 1852, BearingDegrees = 308,
            EteSeconds = 180, IsActiveFlightPlan = 1, GroundSpeedKnots = 120 };
        _sim.SetLastGpsWaypoint(data);
        _way.OnGpsWaypoint(null, data);
    }

    private async Task<string> CtrlW()
    {
        await _way.SayWaypointAsync(_said);
        return _said.All.Last();
    }

    [Fact]
    public async Task APassingIntoAnotherSegmentSaysItOnce()
    {
        await Fly("SAF", "HEGMI", "");
        await Fly("HEGMI", "ZIASE", "V263", 12);
        await Fly("ZIASE", "ABQ", "V263", 20);
        await Fly("ABQ", "CMSTR", "ILS 08");
        await Fly("CMSTR", "RW08", "ILS 08");
        await Fly("RW08", "MISSD", "ILS 08");
        Assert.Equal(new[]
        {
            "Passing H E G M I. Next Z I A S E, 12 miles, V263.",
            "Passing Z I A S E. Next A B Q, 20 miles.",
            "Passing A B Q. Next C M S T R, 5.0 miles, ILS 08.",
            "Passing C M S T R. Next R W 0 8, 5.0 miles.",
            "Passing R W 0 8. Next M I S S D, 5.0 miles.",
        }, _said.All);
    }

    [Fact]
    public async Task PlainEnrouteIsNeverSaidAndTheSameAirwayAfterItIs()
    {
        await Fly("SAF", "HEGMI", "V263");
        await Fly("HEGMI", "ZIASE", "V263");
        await Fly("ZIASE", "FRIHO", "");
        await Fly("FRIHO", "ABQ", "V263");
        Assert.Equal(new[] { "Passing H E G M I. Next Z I A S E, 5.0 miles, V263.", "Passing Z I A S E. Next F R I H O, 5.0 miles.",
            "Passing F R I H O. Next A B Q, 5.0 miles, V263." }, _said.All);
    }

    /// <summary>Nothing was passed, so nothing is called. The next passing call says where the flight is, once.</summary>
    [Theory]
    [InlineData("PPOS")]     // a Direct-To, or an activated approach, which is one
    [InlineData("")]
    public async Task ASegmentEnteredWithNoPassingIsSaidByTheNextCall(string prev)
    {
        await Fly("HEGMI", "ZIASE", "V263");
        await Fly(prev, "CMSTR", "ILS 08");
        Assert.Empty(_said.All);
        await Fly("CMSTR", "RW08", "ILS 08");
        await Fly("RW08", "MISSD", "ILS 08");
        Assert.Equal(new[] { "Passing C M S T R. Next R W 0 8, 5.0 miles, ILS 08.", "Passing R W 0 8. Next M I S S D, 5.0 miles." }, _said.All);
    }

    /// <summary>The segment not known yet is left out and not counted as another one.</summary>
    [Fact]
    public async Task ASegmentNotKnownIsLeftOutAndSaidOnceItIs()
    {
        await Fly("HEGMI", "ZIASE", "V263");
        await Fly("ZIASE", "ABQ", "?");
        await Fly("ABQ", "CMSTR", "?");
        await Fly("CMSTR", "RW08", "ILS 08");
        Assert.Equal(new[] { "Passing Z I A S E. Next A B Q, 5.0 miles.", "Passing A B Q. Next C M S T R, 5.0 miles.",
            "Passing C M S T R. Next R W 0 8, 5.0 miles, ILS 08." }, _said.All);
    }

    [Fact]
    public async Task MutedCallsDoNotUseUpTheName()
    {
        await Fly("HEGMI", "ZIASE", "V263");
        _muted = true;
        await Fly("ZIASE", "ABQ", "V263");
        _muted = false;
        await Fly("ABQ", "ALIBY", "V263");
        Assert.Equal(new[] { "Passing A B Q. Next A L I B Y, 5.0 miles, V263." }, _said.All);
    }

    [Fact]
    public async Task CtrlWAlwaysSaysIt()
    {
        await Fly("ABQ", "CMSTR", "ILS 08");
        Assert.Equal("C M S T R, 5.0 miles, bearing 308, 3 minutes, ILS 08.", await CtrlW());
        Assert.Equal("C M S T R, 5.0 miles, bearing 308, 3 minutes, ILS 08.", await CtrlW());
        await Fly("SAF", "HEGMI", "");
        Assert.Equal("H E G M I, 5.0 miles, bearing 308, 3 minutes.", await CtrlW());
        await Fly("SAF", "", "POAKE3");
        Assert.Equal("Unnamed leg, 5.0 miles, bearing 308, POAKE3.", await CtrlW());
    }

    /// <summary>Pressed right after the approach is activated: the leg is read at the press, and its distance waited for.</summary>
    [Fact]
    public async Task CtrlWIsRightAtOnceAfterAnActivation()
    {
        await Fly("HEGMI", "ZIASE", "V263", 12);
        _display = "PPOS|CMSTR|ILS 08";
        var press = _way.SayWaypointAsync(_said);
        await _way.LegRead;
        await Task.Delay(50);
        Assert.False(press.IsCompleted);            // the last frame's 12 miles are ZIASE's
        Frame(7);
        await press.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { "C M S T R, 7.0 miles, bearing 308, 3 minutes, ILS 08." }, _said.All);
    }

    /// <summary>The display no longer answers: the sim's ident takes over, and the segment of a waypoint left long ago is not given to it.</summary>
    [Fact]
    public async Task AStaleNameTakesItsSegmentWithIt()
    {
        await Fly("ABQ", "CMSTR", "ILS 08");
        _display = "";
        for (int i = 0; i < 4; i++) { Frame(5, "PNM"); await _way.LegRead; }
        Assert.Equal("P N M, 5.0 miles, bearing 308, 3 minutes.", await CtrlW());
    }

    [Fact]
    public async Task AReadStillRunningAtAnAircraftSwitchBringsNothing()
    {
        var late = new TaskCompletionSource<string>();
        var way = new G1000Waypoints("test", _ => late.Task, () => false, G1000Waypoints.NauticalMilesText, "tod", "leg") { Now = () => _now };
        way.Attach(_sim, _said);
        way.OnGpsWaypoint(null, new SimConnectManager.GpsWaypointData());
        var read = way.LegRead;
        way.Attach(_sim, _said);
        late.SetResult("ABQ|CMSTR|ILS 08");
        await read;
        _sim.SetLastGpsWaypoint(new SimConnectManager.GpsWaypointData { NextId = "PNM", DistanceMeters = 9260, IsActiveFlightPlan = 1 });
        late = new TaskCompletionSource<string>();
        late.SetResult("");
        await way.SayWaypointAsync(_said);
        Assert.Equal("P N M, 5.0 miles, bearing 000.", _said.All.Last());
    }
}
