using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.MD11;
using MSFSBlindAssist.FirstOfficer;
using MSFSBlindAssist.FirstOfficer.A350;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer;

/// <summary>
/// R24 (the review of plan 28's owner fixes, 2026-11-25): the First Officer's knob step says its own line ("FCU speed: managed"), and
/// the mode call-out takes that change silently, so the new mode is heard once; a later change from the panel is said as ever.
/// Run through the Before Start flow's own step, as the First Officer runs it.
/// </summary>
public class A350FoKnobPressSpeechTests
{
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly GatedSpeechCapture _speech = new();
    private readonly IniBuildsA350Definition _def;
    private readonly SimConnectManager _sim = SeededSimConnectCache.ConnectedWith();
    private long _now = 100_000;

    public A350FoKnobPressSpeechTests()
    {
        _def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = _ => false,
            ActiveBatches = _ => new[] { 0 },
        };
        _def.Attach(_sim);
    }

    private void Batch(long ms)
    {
        _now += ms;
        _def.OnContinuousBatchDelivered(0);
    }

    private void SetSpeed(bool managed) => _cache[_def.KeyForInput("INI_MANAGED_SPEED")] = managed ? 1 : 0;

    private void Seed()
    {
        _def.OnSimContextReset();
        _def.ProcessSimVarUpdate("SIM_ON_GROUND", 1, _speech);
        Batch(1000);
        Batch(Md11SeedGate.CeilingMs);
        Batch(1000);
        Batch(1000);
    }

    private async Task RunStepAsync(string flowId, string stepId)
    {
        var source = A350FlowDefinitions.Build().Single(f => f.Id == flowId);
        var flow = new FlowDefinition<A350StateEvaluator>
        {
            Id = source.Id, Name = source.Name, RelatedChecklistGroupIds = source.RelatedChecklistGroupIds,
            Steps = source.Steps.Where(s => s.Id == stepId).ToList(),
        };
        Assert.Single(flow.Steps);
        var executor = new A350ActionExecutor();
        executor.SetSimConnect(_sim);
        executor.SetDefinition(_def);
        executor.SetAnnouncer(_speech);
        var state = new A350StateEvaluator();
        var checklist = new ChecklistManager<A350ActionExecutor, A350StateEvaluator>(state, executor, A350ChecklistDefinitions.Build());
        var flows = new FlowManager<A350ActionExecutor, A350StateEvaluator>(state, executor, checklist, _speech);
        flows.StartFlow(flow);
        var sw = Stopwatch.StartNew();
        while (flows.IsRunning)
        {
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), "flow did not finish");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task The_first_officers_speed_push_is_heard_once_by_its_own_line()
    {
        SetSpeed(false);
        Seed();
        Assert.Empty(_speech.All);
        SetSpeed(true);   // the aircraft's mode after the push
        await RunStepAsync("BEFORE_START", "BS_FCUSPD");
        for (int i = 0; i < 4; i++)
            Batch(1000);
        Assert.Single(_speech.All, l => l == "FCU speed: managed");
        Assert.DoesNotContain(_speech.All, l => l.StartsWith("Speed Mode", StringComparison.Ordinal));

        // A later change from the panel is the mode call-out's again.
        _speech.All.Clear();
        SetSpeed(false);
        Assert.True(_def.PressRow("A350_FCU_SPD_KNOB_PULL", _sim, _speech, origin: A350PressOrigin.Panel));
        for (int i = 0; i < 4; i++)
            Batch(1000);
        Assert.Equal(new[] { "Speed Mode: Selected" }, _speech.All);
    }
}
