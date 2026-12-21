using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.FirstOfficer;
using MSFSBlindAssist.FirstOfficer.MD11;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.MD11;

/// <summary>
/// The APU with the engines running, measured in the sim on 16 December 2026 (at a gate, all three
/// engines at idle, the APU started from APU PWR by After Landing):
/// - it runs with AVAIL lit and APU PWR ON dark for as long as an engine generator carries the busses;
/// - one APU PWR press there shuts it down (stopping at once, off within 25 s);
/// - at the fuel cut it takes the busses by itself, and ON lights within 10 s.
/// Started from the aft-overhead APU START button it shows the same lamps with its power NOT requested: at the
/// fuel cut the aircraft went dark and the APU stopped. Only that button's latch (MD11_AOVHD_APU_START_BT, 1
/// after its start, 0 after an APU PWR start) tells the two apart.
/// So the First Officer never presses APU PWR over a running APU while an engine runs, and Parking's
/// fuel-cut guard accepts the APU standing by only after an APU PWR start. Until then Parking's "APU power: ON once the APU runs"
/// pressed, and shut down the APU After Landing had started.
/// </summary>
public class Md11FoApuEnginesRunningTests : IDisposable
{
    private readonly FakeMd11Aircraft _ac = new();
    private readonly Md11FoActionExecutor _exec = new();

    public Md11FoApuEnginesRunningTests()
    {
        Md11FoActionExecutor.ForgetLearnedDirections();
        _exec.SetTransport(_ac);
        _exec.SetFlightState(_ac);
    }

    public void Dispose() => Md11FoActionExecutor.ForgetLearnedDirections();

    private sealed class Step : IFlowStepDispatch
    {
        public FlowStepActionType ActionType => FlowStepActionType.SetSwitch;
        public string? EventName { get; init; }
        public int? TargetValue => 1;
        public IReadOnlyList<(string EventName, int? TargetValue)> MultiActions => Array.Empty<(string, int?)>();
        public bool UsesMouseFlag => false;
        public bool IsMomentary => false;
    }

    /// <summary>After Landing's start: one APU PWR press with the engines running, then the 40 s start.</summary>
    private async Task StartApuFromApuPwrWithTheEnginesRunning()
    {
        _ac.RunEngines();
        Assert.True(_ac.Press(90144, 90145));
        await _ac.DelayAsync(41_000);
        Assert.Equal(2, _ac.Get("MD11_APU_STATE"));
        _ac.Events.Clear();
    }

    // ---------------- The fake: the measured lamps ----------------

    [Fact]
    public async Task TheFake_WithTheEnginesRunning_ShowsAvailNotOn_AndAPressShutsTheApuDown()
    {
        await StartApuFromApuPwrWithTheEnginesRunning();
        Assert.Equal(0, _ac.Get("MD11_OVHD_ELEC_APU_PWR_ON_LT"));
        Assert.Equal(1, _ac.Get("MD11_OVHD_ELEC_APU_PWR_AVAIL_LT"));

        _ac.Press(90144, 90145);
        Assert.Equal(3, _ac.Get("MD11_APU_STATE"));
        Assert.Equal(0, _ac.Get("MD11_OVHD_ELEC_APU_PWR_AVAIL_LT"));
    }

    [Fact]
    public async Task TheFake_AtTheFuelCut_TheApuTakesTheBusses()
    {
        await StartApuFromApuPwrWithTheEnginesRunning();
        _ac.StopEngines();
        Assert.Equal(1, _ac.Get("MD11_OVHD_ELEC_APU_PWR_ON_LT"));
        Assert.Equal(2, _ac.Get("MD11_APU_STATE"));
    }

    // ---------------- The executor: never a press over a running APU while an engine runs ----------------

    [Theory]
    [InlineData(Md11FoActionExecutor.ApuPower)]     // Parking's step, and Before Start's
    [InlineData(Md11FoActionExecutor.ApuStart)]     // After Landing's, over an APU the pilot started
    public async Task WithTheEnginesRunning_ARunningApuIsNeverPressed_AndIsDone(string key)
    {
        await StartApuFromApuPwrWithTheEnginesRunning();
        Assert.True(await _exec.Set(key, 1));
        Assert.Empty(_ac.Events);
        Assert.Equal(2, _ac.Get("MD11_APU_STATE"));
    }

    [Fact]
    public async Task InAFlow_WithTheEnginesRunning_TheStartIsWaitedOut_AndNothingIsPressed()
    {
        using var stop = new CancellationTokenSource();
        _ac.RunEngines();
        Assert.True(_ac.Press(90144, 90145));
        _ac.Events.Clear();
        Assert.True(await _exec.ExecuteStepAsync(new Step { EventName = Md11FoActionExecutor.ApuPower }, stop.Token));
        Assert.Empty(_ac.Events);
        Assert.Equal(2, _ac.Get("MD11_APU_STATE"));
        Assert.True(_ac.Clock >= 40_000, $"returned at {_ac.Clock} ms, before the APU ran");
    }

    [Theory]
    [InlineData(double.NaN)]    // an engine unread: it may be running
    [InlineData(30.0)]          // spooling down: neither running nor stopped
    public async Task WithAnEngineNotReadStopped_ARunningApuIsNeverPressed_AndIsNotDone(double n2)
    {
        _ac.StartApuRunningWithoutPower();
        _ac.N2[2] = n2;
        Assert.False(await _exec.Set(Md11FoActionExecutor.ApuPower, 1));
        Assert.Empty(_ac.Events);
    }

    [Fact]
    public async Task WithEveryEngineStopped_TheRequestIsStillMade()
    {
        _ac.StartApuRunningWithoutPower();                                     // N2 0 on all three
        Assert.True(await _exec.Set(Md11FoActionExecutor.ApuPower, 1));
        Assert.Equal(new[] { 90144, 90145 }, _ac.Events);
    }

    // ---------------- The state: the APU standing by ----------------

    private static Func<string, double> Read(Dictionary<string, double> d)
        => k => d.TryGetValue(k, out var v) ? v : double.NaN;

    private static Dictionary<string, double> Cockpit(double apuState, double onLamp, double availLamp,
        double n1, double n2, double n3, double extOnLamp = 0, double startLatch = 0, double aftOnLamp = 1)
        => new()
        {
            [TFDiMD11Definition.FoApuStartLatchKey] = startLatch,
            ["MD11_AOVHD_APU_ON_LT"] = aftOnLamp,
            [TFDiMD11Definition.DcPowerKey] = 28,
            [TFDiMD11Definition.Dc1BusOffKey] = 0,
            ["MD11_APU_STATE"] = apuState,
            ["MD11_OVHD_ELEC_APU_PWR_ON_LT"] = onLamp,
            ["MD11_OVHD_ELEC_APU_PWR_AVAIL_LT"] = availLamp,
            ["MD11_OVHD_ELEC_EXT_PWR_ON_LT"] = extOnLamp,
            ["FO_ENG1_N2"] = n1,
            ["FO_ENG2_N2"] = n2,
            ["FO_ENG3_N2"] = n3,
        };

    [Theory]
    [InlineData(2.0, 0.0, 1.0, 63.0, 63.0, 63.0, 1.0)]                 // measured: running, AVAIL lit, the engines at idle
    [InlineData(2.0, 0.0, 1.0, 63.0, double.NaN, double.NaN, 1.0)]     // one engine read running is enough
    [InlineData(2.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0)]                    // the engines stopped: its power is simply off
    [InlineData(2.0, 0.0, 1.0, 0.0, double.NaN, 0.0, double.NaN)]      // an engine unread, none read running
    [InlineData(2.0, 0.0, 1.0, 30.0, 30.0, 30.0, 0.0)]                 // spooling down: no generator
    [InlineData(2.0, 0.0, 0.0, 63.0, 63.0, 63.0, 0.0)]                 // AVAIL dark
    [InlineData(1.0, 0.0, 0.0, 63.0, 63.0, 63.0, 0.0)]                 // still starting
    [InlineData(3.0, 0.0, 0.0, 63.0, 63.0, 63.0, 0.0)]                 // stopping
    [InlineData(double.NaN, 0.0, 1.0, 63.0, 63.0, 63.0, double.NaN)]   // the APU unread
    [InlineData(2.0, 0.0, double.NaN, 63.0, 63.0, 63.0, double.NaN)]   // AVAIL unread
    public void ApuStandingBy(double apuState, double onLamp, double availLamp, double n1, double n2, double n3, double want)
        => Assert.Equal(want, Md11FoStateEvaluator.Compute("FO_APU_STANDING_BY",
            Read(Cockpit(apuState, onLamp, availLamp, n1, n2, n3))));

    /// <summary>Measured 2026-12-16: an APU started from the aft-overhead START button shows the same APU PWR
    /// lamps with its power not requested, and the aircraft went dark at the fuel cut. One only its bleed keeps
    /// running shows the aft-overhead ON lamp dark.</summary>
    [Theory]
    [InlineData(1.0, 1.0, 0.0)]                  // the START button's latch: its power request is unknown
    [InlineData(0.0, 0.0, 0.0)]                  // kept running by its bleed only
    [InlineData(double.NaN, 1.0, double.NaN)]    // the latch unread
    [InlineData(0.0, double.NaN, double.NaN)]    // the aft-overhead lamp unread
    [InlineData(1.0, double.NaN, 0.0)]           // latched is a definite no whatever the lamp
    public void ApuStandingBy_NeedsAnApuPwrStart(double startLatch, double aftOnLamp, double want)
    {
        var d = Cockpit(2, 0, 1, 63, 63, 63, startLatch: startLatch, aftOnLamp: aftOnLamp);
        Assert.Equal(want, Md11FoStateEvaluator.Compute("FO_APU_STANDING_BY", Read(d)));
        Assert.Equal(want, Md11FoStateEvaluator.Compute("FO_POWER_SOURCE_READY", Read(d)));
    }

    [Fact]
    public async Task WithTheEnginesRunning_AnApuFromTheStartButton_IsNeverPressed_AndIsNotDone()
    {
        _ac.RunEngines();
        _ac.StartApuRunningWithoutPower();
        Assert.Equal(1, _ac.Get(TFDiMD11Definition.FoApuStartLatchKey));
        Assert.False(await _exec.Set(Md11FoActionExecutor.ApuPower, 1));
        Assert.Empty(_ac.Events);
    }

    [Fact]
    public async Task WithTheEnginesRunning_AnApuOnItsBleedOnly_IsNeverPressed_AndIsNotDone()
    {
        _ac.RunEngines();
        _ac.KeepApuRunningOnItsBleedOnly();
        Assert.False(await _exec.Set(Md11FoActionExecutor.ApuPower, 1));
        Assert.Empty(_ac.Events);
    }

    [Fact]
    public void TheFake_AnApuTheStartButtonHolds_SurvivesGivingItsPowerUp()
    {
        _ac.StartApuRunningWithoutPower();
        _ac.Press(90144, 90145);                                               // requests its power
        Assert.Equal(1, _ac.Get("MD11_OVHD_ELEC_APU_PWR_ON_LT"));
        _ac.Press(90144, 90145);                                               // gives it up
        Assert.Equal(2, _ac.Get("MD11_APU_STATE"));
    }

    [Fact]
    public void Parking_OverAnApuFromTheStartButton_DoesNotPassItsGuard()
    {
        var s = Evaluator(n2: 63, apuState: 2, onLamp: 0, availLamp: 1, startLatch: 1);
        Assert.False(FlowStep("PARKING", "PK_POWER_SOURCE").SkipCondition!(s));
        Assert.False(FlowStep("AFTER_LANDING", "AL_APU").SkipCondition!(s));
        var item = Md11FoChecklistDefinitions.Build().SelectMany(g => g.Items).Single(i => i.Id == "PK_FUEL");
        Assert.True(item.LeaveAloneWhen!(s));
    }

    [Fact]
    public void ApuStandingBy_IsUnknownUnpowered()
    {
        var d = Cockpit(2, 0, 1, 63, 63, 63);
        d[TFDiMD11Definition.Dc1BusOffKey] = 1;
        Assert.True(double.IsNaN(Md11FoStateEvaluator.Compute("FO_APU_STANDING_BY", Read(d))));
    }

    [Theory]
    [InlineData(2.0, 0.0, 1.0, 63.0, 0.0, 1.0)]            // the APU standing by under the engine generators
    [InlineData(2.0, 1.0, 1.0, 0.0, 0.0, 1.0)]             // APU power on
    [InlineData(0.0, 0.0, 0.0, 63.0, 1.0, 1.0)]            // external power on
    [InlineData(0.0, 0.0, 0.0, 63.0, 0.0, 0.0)]            // the engine generators alone
    [InlineData(1.0, 0.0, 0.0, 63.0, 0.0, 0.0)]            // the APU still starting
    [InlineData(2.0, 0.0, 1.0, double.NaN, 0.0, double.NaN)]   // running with AVAIL lit, the engines unread
    public void PowerSourceReady(double apuState, double apuOnLamp, double availLamp, double n2, double extOnLamp, double want)
        => Assert.Equal(want, Md11FoStateEvaluator.Compute("FO_POWER_SOURCE_READY",
            Read(Cockpit(apuState, apuOnLamp, availLamp, n2, n2, n2, extOnLamp))));

    // ---------------- The flows ----------------

    private static FlowStep<Md11FoStateEvaluator> FlowStep(string flowId, string stepId)
        => Md11FoFlowDefinitions.Build().Single(f => f.Id == flowId).Steps.Single(s => s.Id == stepId);

    /// <summary>The evaluator over a seeded cache: on the ground, the busses powered, every engine at <paramref name="n2"/>.</summary>
    private static Md11FoStateEvaluator Evaluator(double n2, double apuState, double onLamp, double availLamp,
        double startLatch = 0)
    {
        var s = new Md11FoStateEvaluator();
        s.SetSimConnect(SeededSimConnectCache.With(
            (TFDiMD11Definition.DcPowerKey, 28.0), (TFDiMD11Definition.Dc1BusOffKey, 0.0),
            ("MD11_APU_STATE", apuState), ("MD11_OVHD_ELEC_APU_PWR_ON_LT", onLamp),
            ("MD11_OVHD_ELEC_APU_PWR_AVAIL_LT", availLamp), ("MD11_OVHD_ELEC_EXT_PWR_ON_LT", 0.0),
            ("SIM_ON_GROUND", 1.0),
            (TFDiMD11Definition.FoApuStartLatchKey, startLatch), ("MD11_AOVHD_APU_ON_LT", apuState is 1 or 2 ? 1.0 : 0.0)));
        s.SetEngineN2(n2, n2);
        s.SetEngine3N2(n2);
        return s;
    }

    [Fact]
    public void Parking_WithTheApuStandingBy_PressesNothing_AndItsGuardPasses()
    {
        var standingBy = Evaluator(n2: 63, apuState: 2, onLamp: 0, availLamp: 1);
        Assert.Null(FlowStep("PARKING", "PK_APU_PWR").TargetValueProvider!(standingBy));   // silent (FO-20)
        var guard = FlowStep("PARKING", "PK_POWER_SOURCE");
        Assert.Equal("FO_POWER_SOURCE_READY", guard.ConditionFieldName);
        Assert.True(guard.SkipCondition!(standingBy));
    }

    [Fact]
    public void Parking_WithTheApuStillStarting_WaitsForIt()
    {
        var starting = Evaluator(n2: 63, apuState: 1, onLamp: 0, availLamp: 0);
        Assert.Equal(1, FlowStep("PARKING", "PK_APU_PWR").TargetValueProvider!(starting));
        Assert.False(FlowStep("PARKING", "PK_POWER_SOURCE").SkipCondition!(starting));
    }

    [Fact]
    public void AfterLanding_OverAnApuStandingBy_IsAlreadySet()
        => Assert.True(FlowStep("AFTER_LANDING", "AL_APU").SkipCondition!(
            Evaluator(n2: 63, apuState: 2, onLamp: 0, availLamp: 1)));

    [Fact]
    public void BeforeStart_OverAnApuRunningWithItsPowerOff_StillRequestsIt()
        => Assert.False(FlowStep("BEFORE_START", "BS_APU").SkipCondition!(
            Evaluator(n2: 0, apuState: 2, onLamp: 0, availLamp: 1)));

    [Fact]
    public void ParkingsFuelTick_IsNotLeftAlone_WithTheApuStandingBy()
    {
        var item = Md11FoChecklistDefinitions.Build().SelectMany(g => g.Items).Single(i => i.Id == "PK_FUEL");
        Assert.False(item.LeaveAloneWhen!(Evaluator(n2: 63, apuState: 2, onLamp: 0, availLamp: 1)));
        Assert.True(item.LeaveAloneWhen!(Evaluator(n2: 63, apuState: 1, onLamp: 0, availLamp: 0)));   // still starting
    }
}
