using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using MSFSBlindAssist.FirstOfficer;
using MSFSBlindAssist.FirstOfficer.A350;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer;

/// <summary>
/// The A350's First Officer switches off what it switched on (plan 28, task 18): the weather radar its Taxi flow turned on goes off
/// first after landing, and the LS buttons its Approach flow pressed go off at Parking, as the A380's and the A320's flows do.
/// Neither is a checklist line: the aircraft's own checklists are unchanged.
/// </summary>
public class A350FoSwitchOffTests
{
    private const string WxrKey1 = "A350_EFIS_BSK_2_LEFT", WxrKey2 = "A350_EFIS_BSK_2_RIGHT", Wxr1 = "INI_WXR_ON", Wxr2 = "INI_WXR2_ON";
    private const string LsLeft = "A350_EFIS_LS_LEFT", LsRight = "A350_EFIS_LS_RIGHT";

    private static FlowStep<A350StateEvaluator> Step(string flowId, string stepId) =>
        A350FlowDefinitions.Build().Single(f => f.Id == flowId).Steps.Single(s => s.Id == stepId);

    // "Captain action required: Set the landing autobrake" was said 18 seconds after the pilot had armed it (2026-12-25).
    [Fact]
    public void An_armed_landing_autobrake_is_not_asked_for()
    {
        var step = Step("APPROACH", "AP_AUTOBRAKE");
        Assert.True(Skips(step, ("INI_AUTOBRAKE_ARMED", 1)));
        Assert.False(Skips(step, ("INI_AUTOBRAKE_ARMED", 0)));
        Assert.False(Skips(step));
        Assert.Equal("Landing autobrake", step.AnnounceText);
        Assert.StartsWith("Set the landing autobrake", step.ReminderText);
    }

    private static bool Skips(FlowStep<A350StateEvaluator> step, params (string Name, double Value)[] seed) =>
        step.SkipCondition!(A350StateEvaluatorTests.Evaluator(seed));

    [Fact]
    public async Task After_landing_switches_the_weather_radar_off_first()
    {
        // Deferred 31: the step found by its id, and first by its place, so a step added ahead of it fails on the order alone.
        var flow = A350FlowDefinitions.Build().Single(f => f.Id == "AFTER_LANDING");
        var step = flow.Steps.Single(s => s.Id == "AL_WXR_OFF");
        Assert.Equal("AL_WXR_OFF", flow.Steps.First().Id);
        Assert.Equal("Weather radar: OFF", step.Label);
        Assert.Equal(FlowStepActionType.SetSwitchMultiple, step.ActionType);
        Assert.Equal(new (string, int?)[] { (WxrKey1, 0), (WxrKey2, 0) }, step.MultiActions.ToArray());
        Assert.Empty(step.LinkedChecklistItemIds);
        Assert.DoesNotContain(A350ChecklistDefinitions.Build().SelectMany(g => g.Items), i => i.Id == "AL_WXR_OFF");

        // Both keys on: each flips, so each is pressed.
        var def = new RecordingA350Definition();
        Assert.True(await def.Executor((Wxr1, 1), (Wxr2, 1)).ExecuteStepAsync(step));
        Assert.Equal(new[] { WxrKey1, WxrKey2 }, def.Writes.Select(w => w.Key).ToArray());

        // One already off: only the other is pressed.
        def = new RecordingA350Definition();
        Assert.True(await def.Executor((Wxr1, 0), (Wxr2, 1)).ExecuteStepAsync(step));
        Assert.Equal(new[] { WxrKey2 }, def.Writes.Select(w => w.Key).ToArray());
    }

    [Fact]
    public void It_is_skipped_with_the_radar_off()
    {
        var step = Step("AFTER_LANDING", "AL_WXR_OFF");
        Assert.True(Skips(step, (Wxr1, 0), (Wxr2, 0)));
        Assert.False(Skips(step, (Wxr1, 1), (Wxr2, 1)));
        Assert.False(Skips(step, (Wxr1, 1), (Wxr2, 0)));
        Assert.False(Skips(step, (Wxr1, 0), (Wxr2, 1)));
    }

    // A press flips: an unread state is never read as off, so the step runs and the executor refuses to guess.
    [Fact]
    public async Task An_unread_radar_presses_nothing()
    {
        var step = Step("AFTER_LANDING", "AL_WXR_OFF");
        Assert.False(Skips(step));
        Assert.False(Skips(step, (Wxr1, 0)));
        Assert.False(Skips(step, (Wxr2, 0)));

        var def = new RecordingA350Definition();
        Assert.False(await def.Executor().ExecuteStepAsync(step));
        Assert.Empty(def.Writes);
    }

    [Fact]
    public async Task Parking_switches_the_ls_buttons_off()
    {
        var flow = A350FlowDefinitions.Build().Single(f => f.Id == "PARKING");
        var ids = flow.Steps.Select(s => s.Id).ToList();
        var step = flow.Steps.Single(s => s.Id == "PK_LS_OFF");
        Assert.Equal("LS buttons: OFF", step.Label);
        Assert.Equal(FlowStepActionType.SetSwitchMultiple, step.ActionType);
        Assert.Equal(new (string, int?)[] { (LsLeft, 0), (LsRight, 0) }, step.MultiActions.ToArray());
        Assert.Empty(step.LinkedChecklistItemIds);
        Assert.DoesNotContain(A350ChecklistDefinitions.Build().SelectMany(g => g.Items), i => i.Id == "PK_LS_OFF");
        Assert.True(ids.IndexOf("PK_LS_OFF") > ids.IndexOf("PK_ON_GROUND"), "after the on-ground guard: " + string.Join(", ", ids));

        Assert.True(Skips(step, (LsLeft, 0), (LsRight, 0)));
        Assert.False(Skips(step, (LsLeft, 1), (LsRight, 0)));
        Assert.False(Skips(step, (LsLeft, 0), (LsRight, 1)));
        Assert.False(Skips(step, (LsLeft, 0)));
        Assert.False(Skips(step));

        var def = new RecordingA350Definition();
        Assert.True(await def.Executor().ExecuteStepAsync(step));
        Assert.Equal(new[] { (LsLeft, 0.0), (LsRight, 0.0) }, def.Writes);
    }

    // The flow completes a line only on a sent write (FlowManager's Done outcome); a failed write is a skip aloud that keeps the line
    // out of the latch. The executor here has no sim, so every write fails, as in the A320 family's own read-back tests.
    [Theory]
    [InlineData("LINEUP", "LU_CABIN")]
    [InlineData("APPROACH", "AP_CABIN")]
    public async Task A_failed_cabin_call_leaves_its_line_open(string flowId, string stepId)
    {
        var source = A350FlowDefinitions.Build().Single(f => f.Id == flowId);
        var flow = new FlowDefinition<A350StateEvaluator>
        {
            Id = source.Id, Name = source.Name, RelatedChecklistGroupIds = source.RelatedChecklistGroupIds,
            Steps = source.Steps.Where(s => s.Id == stepId).ToList(),
        };
        Assert.Single(flow.Steps);

        var state = new A350StateEvaluator();
        var executor = new A350ActionExecutor();
        var groups = A350ChecklistDefinitions.Build();
        var checklist = new ChecklistManager<A350ActionExecutor, A350StateEvaluator>(state, executor, groups);
        var flowManager = new FlowManager<A350ActionExecutor, A350StateEvaluator>(state, executor, checklist, new GatedSpeechCapture());
        var skipped = new System.Collections.Generic.List<string>();
        flowManager.StepSkipped += (_, step, _) => { lock (skipped) skipped.Add(step.Id); };

        flowManager.StartFlow(flow);
        var sw = Stopwatch.StartNew();
        while (flowManager.IsRunning)
        {
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), "flow did not finish");
            await Task.Delay(20);
        }

        Assert.Equal(new[] { stepId }, skipped.ToArray());
        Assert.Equal(new[] { stepId }, flowManager.UnfinishedChecklistItemIds.ToArray());
        foreach (var groupId in flow.CompletionGroupIds(id => groups.Any(g => g.Id == id)))
            checklist.MarkGroupComplete(groupId, flowManager.UnfinishedChecklistItemIds);
        var line = groups.SelectMany(g => g.Items).Single(i => i.Id == stepId);
        Assert.False(line.IsChecked);
        Assert.True(line.ExemptFromCompletionLatch);
    }
}
