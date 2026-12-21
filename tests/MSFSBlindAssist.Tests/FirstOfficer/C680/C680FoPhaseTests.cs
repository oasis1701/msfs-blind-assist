using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// How a phase builds its action lines: a line whose state comes slowly holds its tick open for as long as the flow's
/// own wait on that state (FO-11), and a test's line is a plain action judged by what it says (FO-9, FOC-9).
/// </summary>
public class C680FoPhaseTests
{
    private static readonly List<C680FoPhase> Phases = C680FoTestData.Phases();

    private static (C680FoPhase Phase, ChecklistItem<C680FoActionExecutor, C680FoStateEvaluator> Item) Line(string id)
    {
        var phase = Phases.Single(p => p.Items.Any(i => i.Id == id));
        return (phase, phase.Items.Single(i => i.Id == id));
    }

    [Theory]
    [InlineData("AP_APU_START", C680FoProcedures.ApuStartSeconds)]
    [InlineData("BS_L_STARTER", C680FoProcedures.IdleSeconds)]
    [InlineData("BS_R_STARTER", C680FoProcedures.IdleSeconds)]
    [InlineData("AP_GEN", 20)]
    [InlineData("AS_GEN", C680FoProcedures.GeneratorsOnLineSeconds)]
    public void A_slow_line_holds_its_tick_for_the_flows_own_wait(string id, int seconds)
    {
        var (phase, item) = Line(id);
        Assert.Equal(seconds, phase.TickHolds[id]);
        // The hold is that of a wait on the line's own state, later in the same flow.
        Assert.Contains(phase.Steps, s => s.ActionType == FlowStepActionType.WaitForCondition
            && s.ConditionFieldName == item.StateFieldName && s.TimeoutSeconds == seconds);
    }

    [Fact]
    public void A_line_no_wait_follows_holds_nothing()
    {
        foreach (var phase in Phases)
            foreach (var (id, _) in phase.TickHolds)
            {
                var item = phase.Items.Single(i => i.Id == id);
                Assert.Equal(ChecklistItemType.AutoDetectable, item.Type);
                Assert.Contains(phase.Steps, s => s.ActionType == FlowStepActionType.WaitForCondition && s.ConditionFieldName == item.StateFieldName);
            }
        Assert.False(Line("BS_RECOG").Phase.TickHolds.ContainsKey("BS_RECOG"));
    }

    [Fact]
    public void The_generators_wait_runs_only_when_the_flow_switched_them()
    {
        var step = Phases.SelectMany(p => p.Steps).Single(s => s.Id == "AS_GENS_LINE");
        Assert.Equal("AS_GEN", step.RunOnlyIfStepSent);
        Assert.Null(step.CompletesChecklistItemId);
    }

    [Fact]
    public void Every_test_line_is_a_plain_action_and_its_flow_row_still_says_already_set()
    {
        foreach (var item in Phases.SelectMany(p => p.Items))
        {
            var step = Phases.SelectMany(p => p.Steps).Single(s => s.Id == item.Id);
            if (step.EventName == null || !C680FoTests.Handles(step.EventName)) continue;
            Assert.Equal(ChecklistItemType.Actionable, item.Type);
            Assert.Null(item.StateFieldName);
        }
        // The standby power test's switch springs to Off after Test: the flow skips the test only when it reads On.
        Assert.NotNull(Phases.SelectMany(p => p.Steps).Single(s => s.Id == "PR_STBY_TEST").SkipCondition);
    }

    [Fact]
    public async Task A_hold_ends_as_soon_as_the_state_reads_done()
    {
        var reads = new Queue<double>(new[] { double.NaN, 0, 0, 1 });
        int waits = 0;
        bool held = await C680FoPhase.HoldUntilAsync(() => reads.Count > 1 ? reads.Dequeue() : reads.Peek(), v => v > 0.5, 90,
            _ => { waits++; return Task.CompletedTask; });
        Assert.True(held);
        Assert.Equal(3, waits);
    }

    [Fact]
    public async Task A_hold_gives_up_at_its_time_and_says_so()
    {
        int waits = 0;
        bool held = await C680FoPhase.HoldUntilAsync(() => 0, v => v > 0.5, 20, _ => { waits++; return Task.CompletedTask; });
        Assert.False(held);
        Assert.Equal(20 * 1000 / C680FoPhase.TickHoldPollMs, waits);
    }

    [Fact]
    public void The_selector_positions_are_the_definitions_own()
    {
        Assert.Equal(0, C680FoProcedures.StandbyOn);
        Assert.Equal(2, C680FoProcedures.StandbyTest);
        Assert.Equal(2, C680FoProcedures.KnobStart);
        Assert.Equal(2, C680FoProcedures.BleedNorm);
        Assert.Equal(2, C680FoProcedures.PressSourceNorm);
        Assert.Equal(3, C680FoProcedures.FlapsFull);
        Assert.Equal(1, C680FoProcedures.XpdrStandby);
        Assert.Equal(4, C680FoProcedures.XpdrAltitude);
        Assert.Throws<ArgumentException>(() => C680FoProcedures.Position("C680_STBY_PWR", "Sideways"));
    }

    [Fact]
    public void Traffic_auto_is_found_in_one_place()
    {
        Assert.Equal("Auto", C680FoStateEvaluator.TrafficAuto);
        Assert.Equal(1, C680FoStateEvaluator.TrafficTaRa("Auto"));
        Assert.Equal(0, C680FoStateEvaluator.TrafficTaRa("Standby"));
    }
}
