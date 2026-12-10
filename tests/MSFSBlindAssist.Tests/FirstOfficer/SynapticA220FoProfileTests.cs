using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A220;
using MSFSBlindAssist.FirstOfficer;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.FirstOfficer.SynapticA220;
using MSFSBlindAssist.SimConnect;
using Xunit;
using C = MSFSBlindAssist.FirstOfficer.SynapticA220.A220FoControls;
using S = MSFSBlindAssist.FirstOfficer.SynapticA220.A220StateEvaluator;

namespace MSFSBlindAssist.Tests.FirstOfficer;

/// <summary>
/// The Synaptic A220 First Officer: every key it reads or writes is one the definition registers,
/// its read-back lists are the aircraft's own ECL normal checklists word for word, every line a
/// finished flow latches has a step behind it, and the safety rules (no blind toggle, no cut in
/// flight, no gear or flight flaps, no landing autobrake, no aural flags or NAV swaps) hold.
/// </summary>
public class SynapticA220FoProfileTests
{
    private static readonly IReadOnlyDictionary<string, SimVarDefinition> Vars = new SynapticA220Definition().GetVariables();
    private static readonly List<FlowDefinition<A220StateEvaluator>> Flows = A220FlowDefinitions.Build();
    private static readonly List<ChecklistGroup<A220ActionExecutor, A220StateEvaluator>> Groups = A220ChecklistDefinitions.Build();

    private static bool IsSynthetic(string f) => f.StartsWith("FO_", StringComparison.Ordinal);

    private static IEnumerable<(string Flow, string Step, string Key, int? Value)> FlowWrites() =>
        Flows.SelectMany(f => f.Steps.SelectMany(s => s.ActionType switch
        {
            FlowStepActionType.SetSwitch => new[] { (f.Id, s.Id, s.EventName!, s.TargetValue) },
            FlowStepActionType.SetSwitchMultiple => s.MultiActions.Select(a => (f.Id, s.Id, a.EventName, a.TargetValue)).ToArray(),
            _ => Array.Empty<(string, string, string, int?)>(),
        }));

    // ---- registration ----------------------------------------------------------------

    [Fact]
    public void Every_field_the_fo_reads_is_registered()
    {
        var reads = new S().OnRequestPollFields
            .Concat(Groups.SelectMany(g => g.Items).SelectMany(i =>
                (i.StateFieldName == null ? Array.Empty<string>() : new[] { i.StateFieldName }).Concat(i.AdditionalStateFields)))
            .Concat(Flows.SelectMany(f => f.Steps).Select(s => s.ConditionFieldName).OfType<string>());
        var missing = reads.Where(k => !IsSynthetic(k) && !Vars.ContainsKey(k)).Distinct().ToList();
        Assert.True(missing.Count == 0, "unregistered reads: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_key_the_fo_writes_is_registered_and_settable()
    {
        foreach (var (flow, step, key, value) in FlowWrites())
        {
            Assert.True(Vars.ContainsKey(key), $"{flow}/{step} writes unregistered {key}");
            var def = Vars[key];
            Assert.False(def.RenderAsReadOnlyStatus, $"{flow}/{step} writes the read-only row {key}");
            if (value is int v && def.ValueDescriptions is { Count: > 0 } vd)
                Assert.True(vd.ContainsKey(v), $"{flow}/{step} writes {key}={v}, not one of its positions");
        }
    }

    [Fact]
    public void Every_poll_field_is_a_registered_key() =>
        Assert.All(new S().OnRequestPollFields, f => Assert.True(Vars.ContainsKey(f), f));

    [Fact]
    public void The_three_new_fo_reads_are_registered_as_the_documented_lvars()
    {
        Assert.Equal("A22X Engine 1 Starter", Vars[C.LStarter].Name);
        Assert.Equal("A22X Engine 2 Starter", Vars[C.RStarter].Name);
        Assert.Equal("A22X APU Door", Vars[C.ApuDoor].Name);
        Assert.All(new[] { C.LStarter, C.RStarter, C.ApuDoor },
            k => Assert.Equal(UpdateFrequency.OnRequest, Vars[k].UpdateFrequency));
    }

    // ---- value conventions (every state of the multi-position controls) ----------------

    [Theory]
    [InlineData(C.SeatBelts, 0, "Off")] [InlineData(C.SeatBelts, 1, "Auto")] [InlineData(C.SeatBelts, 2, "On")]
    [InlineData(C.NoPed, 1, "Auto")]
    [InlineData(C.TaxiLights, 0, "Off")] [InlineData(C.TaxiLights, 1, "Narrow")] [InlineData(C.TaxiLights, 2, "Wide")]
    [InlineData(C.EmerLights, 0, "Off")] [InlineData(C.EmerLights, 1, "Arm")] [InlineData(C.EmerLights, 2, "On")]
    [InlineData(C.Ptu, 0, "Off")] [InlineData(C.Ptu, 1, "Auto")] [InlineData(C.Ptu, 2, "On")]
    [InlineData(C.Acmp3A, 1, "Auto")] [InlineData(C.Acmp3B, 1, "Auto")] [InlineData(C.Acmp2B, 0, "Off")]
    [InlineData(C.LCowl, 1, "Auto")] [InlineData(C.RCowl, 1, "Auto")] [InlineData(C.Wing, 0, "Off")] [InlineData(C.Wing, 2, "On")]
    [InlineData(C.StartMode, 0, "L Eng Crank")] [InlineData(C.StartMode, 1, "Auto")] [InlineData(C.StartMode, 2, "R Eng Crank")]
    [InlineData(C.ApuSwitch, 0, "Off")] [InlineData(C.ApuSwitch, 1, "Run")] [InlineData(C.ApuSwitch, 2, "Start")]
    [InlineData(C.ApuGenOff, 0, "On")] [InlineData(C.ApuGenOff, 1, "Off")]
    [InlineData(C.ApuBleedOff, 0, "On")] [InlineData(C.ApuBleedOff, 1, "Off")]
    [InlineData(C.NoseSteerOff, 0, "On")] [InlineData(C.NoseSteerOff, 1, "Off")]
    [InlineData(C.Battery1, 1, "On")] [InlineData(C.ExtPower, 1, "On")] [InlineData(C.ParkBrake, 1, "Set")]
    public void Each_position_the_fo_uses_means_what_the_definition_says(string key, int value, string label) =>
        Assert.Equal(label, Vars[key].ValueDescriptions![value]);

    [Fact]
    public void Every_sensed_line_maps_to_the_live_ecl_control_at_the_same_value()
    {
        Assert.Equal((C.SeatBelts, 2), C.Sensed("SEAT_BELTS_ON"));
        Assert.Equal((C.SeatBelts, 0), C.Sensed("SEAT_BELTS_OFF"));
        Assert.Equal((C.NoseSteerOff, 1), C.Sensed("NOSE_STEER_OFF"));
        Assert.Equal((C.Battery1, 1), C.Sensed("BATT_1_AUTO"));
        Assert.Equal((C.FlapLever, 0), C.Sensed("SLAT_FLAP_LEVER_0"));
        Assert.Throws<ArgumentException>(() => C.Sensed("ALL_DOORS_CLOSED"));   // not mapped: a pilot-confirmed line
        Assert.Equal(("A22X_COOLING_INLET", 1), C.Sensed("INLET_OFF"));   // mapped since the panel rework
    }

    // ---- read-back lists = the aircraft's own ECL normal checklists ---------------------

    private static string Norm(string s) => string.Join(" ", s.Replace("—", ":").Replace("()", "")
        .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Replace(" :", ":").ToUpperInvariant();

    private static Dictionary<string, List<string>> PackSections()
    {
        var path = Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Checklists", "A220_Checklist.txt");
        var sections = new Dictionary<string, List<string>>();
        List<string>? cur = null;
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.StartsWith("[")) { cur = new List<string>(); sections[line.Trim('[', ']')] = cur; continue; }
            if (cur == null || string.IsNullOrWhiteSpace(line) || line.StartsWith(" ") || line.EndsWith(":")) continue;
            cur.Add(Norm(line));
        }
        return sections;
    }

    [Theory]
    [InlineData("POWER_UP_CL", "Power-on", 99)]
    [InlineData("BEFORE_START_CL", "Before start", 99)]
    [InlineData("BEFORE_TAXI_CL", "Before taxi", 99)]
    [InlineData("BEFORE_TAKEOFF_CL", "Before takeoff", 99)]
    [InlineData("AFTER_TAKEOFF_CL", "After takeoff", 99)]
    [InlineData("HIGH_ALTITUDE_CL", "High altitude climb check (when climbing above FL350)", 99)]
    [InlineData("DESCENT_CL", "Descent and approach", 99)]
    [InlineData("BEFORE_LANDING_CL", "Before landing", 99)]
    [InlineData("AFTER_LANDING_CL", "After landing", 99)]
    [InlineData("AFTER_GO_AROUND_CL", "After go-around", 99)]
    [InlineData("SHUTDOWN_CL", "Shutdown", 8)]   // the optional flight control test block is left out
    [InlineData("SECURE_CL", "Power-off", 99)]
    public void Each_readback_is_the_packs_list_in_its_order(string groupId, string section, int take)
    {
        var expected = PackSections()[section].Take(take).ToList();
        var actual = Groups.Single(g => g.Id == groupId).Items.Select(i => Norm(i.Label)).ToList();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Readback_groups_are_action_free() =>
        Assert.All(Groups.Where(g => g.Id.EndsWith("_CL")).SelectMany(g => g.Items),
            i => Assert.Null(i.CheckAction));

    // ---- flow <-> checklist links ---------------------------------------------------------

    [Fact]
    public void Every_step_link_names_a_line_in_a_group_its_flow_latches()
    {
        foreach (var flow in Flows)
        {
            var latched = flow.CompletionGroupIds(id => Groups.Any(g => g.Id == id)).ToList();
            var ids = Groups.Where(g => latched.Contains(g.Id)).SelectMany(g => g.Items).Select(i => i.Id).ToHashSet();
            foreach (var step in flow.Steps)
                foreach (var link in step.LinkedChecklistItemIds)
                    Assert.True(ids.Contains(link), $"{flow.Id}/{step.Id} links {link}, not in {string.Join(",", latched)}");
        }
    }

    [Fact]
    public void Every_readable_or_action_line_a_flow_latches_has_a_step_behind_it()   // FO-7
    {
        var fw = FlowChecklistLinkAudit.FlowsWithItems(Flows, Groups,
            f => f.CompletionGroupIds(id => Groups.Any(g => g.Id == id)));
        Assert.Empty(FlowChecklistLinkAudit.UndeliveredLines(fw));
    }

    [Fact]
    public void Every_flow_has_its_action_group_and_step_ids_are_unique()
    {
        foreach (var flow in Flows)
        {
            Assert.Contains(Groups, g => g.Id == flow.Id);
            Assert.Equal(flow.Steps.Count, flow.Steps.Select(s => s.Id).Distinct().Count());
            foreach (var (s, i) in flow.Steps.Select((s, i) => (s, i)))
                if (s.RequiresStepId != null)
                    Assert.Contains(flow.Steps.Take(i), e => e.Id == s.RequiresStepId);
        }
        Assert.Equal(Groups.Count, Groups.Select(g => g.Id).Distinct().Count());
        Assert.Equal(Groups.SelectMany(g => g.Items).Count(), Groups.SelectMany(g => g.Items).Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public void Every_group_is_departure_or_arrival_and_never_both()   // FO-22
    {
        foreach (var id in Groups.Select(g => g.Id))
            Assert.True(FoDepartureGroups.Departure.Contains(id) ^ FoDepartureGroups.Arrival.Contains(id), id);
        Assert.True(FoDepartureGroups.IsDeparture("AFTER_TAKEOFF_CL"));
        Assert.False(FoDepartureGroups.IsDeparture("DESCENT_CL"));
        Assert.False(FoDepartureGroups.IsDeparture("AFTER_GO_AROUND_CL"));
        Assert.False(FoDepartureGroups.IsDeparture("HIGH_ALTITUDE"));      // en route, after takeoff
        Assert.False(FoDepartureGroups.IsDeparture("HIGH_ALTITUDE_CL"));
    }

    // ---- safety ------------------------------------------------------------------------------

    private static FlowDefinition<A220StateEvaluator> Flow(string id) => Flows.Single(f => f.Id == id);

    private static int IndexOf(FlowDefinition<A220StateEvaluator> f, string stepId) => f.Steps.FindIndex(s => s.Id == stepId);

    [Theory]
    [InlineData("POWER_UP", "PU_ENGINES_STOPPED", S.EnginesOff)]
    [InlineData("SECURE", "SC_ON_GROUND", C.OnGround)]
    [InlineData("SECURE", "SC_ENGINES_STOPPED", S.EnginesOff)]
    [InlineData("SHUTDOWN", "SD_ON_GROUND", C.OnGround)]
    [InlineData("AFTER_LANDING", "AL_ON_GROUND", C.OnGround)]
    public void Guards_are_read_only_stops_ahead_of_every_write(string flowId, string guardId, string field)   // FO-25
    {
        var f = Flow(flowId);
        var g = f.Steps[IndexOf(f, guardId)];
        Assert.Equal(FlowStepActionType.WaitForCondition, g.ActionType);
        Assert.Equal(field, g.ConditionFieldName);
        Assert.Equal(FlowStepFailurePolicy.Stop, g.FailurePolicy);
        Assert.False(g.Condition!(double.NaN));   // unread fails the guard
        int firstWrite = f.Steps.FindIndex(s => s.ActionType is FlowStepActionType.SetSwitch or FlowStepActionType.SetSwitchMultiple);
        Assert.True(IndexOf(f, guardId) < firstWrite);
    }

    [Fact]
    public void Run_switches_go_off_only_behind_a_guard_and_a_power_source()
    {
        foreach (var (flow, step, key, value) in FlowWrites().Where(w => (w.Key == C.LEngRun || w.Key == C.REngRun) && w.Value == 0))
        {
            Assert.Contains(flow, new[] { "POWER_UP", "SHUTDOWN" });
            if (flow == "SHUTDOWN")
                Assert.True(IndexOf(Flow(flow), "SD_POWER_SOURCE") < IndexOf(Flow(flow), step));
        }
        var power = Flow("SHUTDOWN").Steps[IndexOf(Flow("SHUTDOWN"), "SD_POWER_SOURCE")];
        Assert.Equal(FlowStepFailurePolicy.Stop, power.FailurePolicy);
    }

    [Fact]
    public void Batteries_apu_and_hydraulics_go_off_only_in_guarded_ground_flows()
    {
        var cuts = FlowWrites().Where(w =>
            ((w.Key == C.Battery1 || w.Key == C.Battery2 || w.Key == C.ApuSwitch) && w.Value == 0)
            || ((w.Key == C.Acmp3A || w.Key == C.Acmp3B || w.Key == C.Acmp2B) && w.Value == C.Off)).ToList();
        Assert.NotEmpty(cuts);
        Assert.All(cuts, w => Assert.Equal("SECURE", w.Flow));
        // The batteries wait for the APU to read shut down (a skipped wait keeps them on).
        Assert.All(Flow("SECURE").Steps.Where(s => s.EventName == C.Battery1 || s.EventName == C.Battery2),
            s => Assert.Equal("SC_APU_WAIT", s.RequiresStepId));
    }

    [Fact]
    public void Gear_autobrake_and_flight_flaps_are_never_written()   // FO-13, FO-14
    {
        Assert.DoesNotContain(FlowWrites(), w => w.Key == C.GearLever || w.Key == "A22X_AUTOBRAKE");
        var flapWrites = FlowWrites().Where(w => w.Key == C.FlapLever).Select(w => w.Flow).ToList();
        Assert.Equal(new[] { "BEFORE_TAXI", "AFTER_LANDING" }, flapWrites);
        var after = Flow("AFTER_LANDING");
        Assert.True(IndexOf(after, "AL_ON_GROUND") < IndexOf(after, "AL_FLAPS"));
        Assert.NotNull(Flow("BEFORE_TAXI").Steps.Single(s => s.Id == "BT_FLAPS").LeaveAloneWhen);
    }

    [Fact]
    public void No_aural_flag_nav_swap_spoiler_arm_or_baro_std_is_ever_touched()
    {
        var keys = FlowWrites().Select(w => w.Key).Concat(new S().OnRequestPollFields).ToList();
        Assert.DoesNotContain(keys, k => Vars.TryGetValue(k, out var d) && d.Name.Contains("Aural", StringComparison.Ordinal));
        Assert.DoesNotContain(keys, k => k.Contains("NAV", StringComparison.Ordinal) && k.Contains("SWAP", StringComparison.Ordinal));
        Assert.DoesNotContain(keys, k => k.Contains("SPOILERS_ARM", StringComparison.Ordinal));
        Assert.DoesNotContain(keys, k => k.Contains("BARO_STD", StringComparison.Ordinal));
    }

    [Fact]
    public void Engine_start_is_right_then_left_each_waited_to_idle_and_stops_on_a_timeout()
    {
        var f = Flow("ENGINE_START");
        int r = IndexOf(f, "ES_RENG"), rRun = IndexOf(f, "ES_RENG_RUN"), l = IndexOf(f, "ES_LENG"), lRun = IndexOf(f, "ES_LENG_RUN");
        Assert.True(IndexOf(f, "ES_START_AIR") < r && r < rRun && rRun < l && l < lRun);
        Assert.Equal(S.Eng2Running, f.Steps[rRun].ConditionFieldName);
        Assert.Equal(S.Eng1Running, f.Steps[lRun].ConditionFieldName);
        Assert.All(new[] { rRun, lRun }, i => Assert.Equal(FlowStepFailurePolicy.Stop, f.Steps[i].FailurePolicy));
    }

    [Fact]
    public void External_power_goes_off_only_once_the_apu_generator_is_on_line()
    {
        var f = Flow("BEFORE_START");
        var step = f.Steps.Single(s => s.Id == "BS_EXTPWR_OFF");
        Assert.NotNull(step.LeaveAloneWhen);
        Assert.True(IndexOf(f, "BS_APU_RUN") < IndexOf(f, "BS_EXTPWR_OFF"));
        Assert.Equal(FlowStepFailurePolicy.Stop, f.Steps[IndexOf(f, "BS_APU_RUN")].FailurePolicy);
        // The beacon comes on after (the EFB's Auto GPU Disconnect pulls the GPU on beacon ON).
        Assert.True(IndexOf(f, "BS_EXTPWR_OFF") < IndexOf(f, "BS_BEACON"));
    }

    [Fact]
    public void Cutting_checklist_ticks_carry_the_same_guards()
    {
        string[] guarded = { "PU_LENG_OFF", "PU_RENG_OFF", "SD_LENG", "SD_RENG", "SC_HYD3A", "SC_HYD3B", "SC_HYD2B",
            "SC_APU", "SC_BATT1", "SC_BATT2", "AL_FLAPS", "BT_FLAPS", "BS_EXTPWR_OFF", "PU_EXTPWR" };
        var items = Groups.SelectMany(g => g.Items).ToDictionary(i => i.Id);
        Assert.All(guarded, id => Assert.NotNull(items[id].LeaveAloneWhen));
    }

    // ---- executor refusals (pure) --------------------------------------------------------------

    private static readonly HashSet<string> Registered = Vars.Keys.ToHashSet();

    [Fact]
    public void An_unregistered_key_is_refused_never_written_as_an_lvar() =>
        Assert.NotNull(A220ActionExecutor.RefusalReason("A22X_NOT_A_CONTROL", 1, Registered, _ => 0));

    [Theory]
    [InlineData(C.Battery1)] [InlineData(C.Battery2)] [InlineData(C.ExtPower)]
    public void A_toggle_is_refused_while_its_state_is_unread(string key)
    {
        Assert.NotNull(A220ActionExecutor.RefusalReason(key, 0, Registered, _ => double.NaN));
        Assert.Null(A220ActionExecutor.RefusalReason(key, 0, Registered, _ => 1));
    }

    [Fact]
    public void External_power_on_is_refused_without_a_gpu()
    {
        Assert.NotNull(A220ActionExecutor.RefusalReason(C.ExtPower, 1, Registered, k => k == C.GpuAttached ? 0 : 0));
        Assert.Null(A220ActionExecutor.RefusalReason(C.ExtPower, 1, Registered, k => k == C.GpuAttached ? 1 : 0));
    }

    [Fact]
    public void A_second_press_of_the_same_toggle_within_two_seconds_is_refused()
    {
        Assert.NotNull(A220ActionExecutor.RefusalReason(C.Battery1, 1, Registered, _ => 0, TimeSpan.FromMilliseconds(800)));
        Assert.Null(A220ActionExecutor.RefusalReason(C.Battery1, 1, Registered, _ => 0, TimeSpan.FromMilliseconds(2500)));
        // A set key is never rate-limited.
        Assert.Null(A220ActionExecutor.RefusalReason(C.SeatBelts, 2, Registered, _ => 0, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public void The_start_not_confirmed_line_tells_the_captain_and_moves_nothing()
    {
        string t = A220ActionExecutor.StartNotConfirmedText("right");
        Assert.StartsWith("Captain action required", t);
        Assert.Contains("right engine run switch OFF", t);
        Assert.Contains("left it as it is", t);
    }

    // ---- review fixes (2026-10-20) ----

    [Fact]
    public void Power_on_reads_the_batteries_first_and_stops_on_a_battery_that_does_not_come_on()
    {
        var f = Flow("POWER_UP");
        int read = IndexOf(f, "PU_BATT_READ");
        Assert.Equal(S.BatteriesRead, f.Steps[read].ConditionFieldName);
        Assert.Equal(FlowStepFailurePolicy.Stop, f.Steps[read].FailurePolicy);
        foreach (var id in new[] { "PU_BATT1", "PU_BATT2" })
        {
            var b = f.Steps[IndexOf(f, id)];
            Assert.True(read < IndexOf(f, id));
            Assert.Equal(FlowStepFailurePolicy.Stop, b.FailurePolicy);
            Assert.Equal(b.EventName, b.VerifyFieldName);
        }
        // Every power-dependent write comes after the batteries.
        Assert.True(IndexOf(f, "PU_BATT2") < IndexOf(f, "PU_PTU"));
    }

    [Fact]
    public void Every_single_write_is_verified_on_its_own_key_except_apu_start()
    {
        foreach (var flow in Flows)
            foreach (var step in flow.Steps.Where(s => s.ActionType == FlowStepActionType.SetSwitch))
            {
                if (step.EventName == C.ApuSwitch && step.TargetValue == C.ApuStart)
                    Assert.Null(step.VerifyFieldName);
                else if (step.TargetValueProvider != null)
                    Assert.Equal(S.TakeoffFlapsSet, step.VerifyFieldName);
                else
                {
                    Assert.Equal(step.EventName, step.VerifyFieldName);
                    Assert.True(step.VerifyCondition!(step.TargetValue!.Value), $"{flow.Id}/{step.Id}");
                    Assert.False(step.VerifyCondition!(double.NaN), $"{flow.Id}/{step.Id}");
                }
            }
    }

    [Fact]
    public void Apu_start_is_never_pressed_again_while_the_apu_spools_or_runs()
    {
        var s = Fake(new() { [C.ApuSwitch] = C.ApuRun, [C.ApuRpm] = 40 });
        Assert.True(A220ActionExecutor.ApuStartingOrRunning(s));
        Assert.True(A220ActionExecutor.ApuStartingOrRunning(Fake(new() { [C.ApuSwitch] = C.ApuRun, [C.ApuRpm] = 100 })));
        Assert.False(A220ActionExecutor.ApuStartingOrRunning(Fake(new() { [C.ApuSwitch] = C.ApuRun, [C.ApuRpm] = 0 })));
        Assert.False(A220ActionExecutor.ApuStartingOrRunning(Fake(new() { [C.ApuSwitch] = C.ApuOff, [C.ApuRpm] = 0 })));
    }

    [Fact]
    public void After_landing_leaves_the_apu_to_the_captain()
    {
        Assert.DoesNotContain(FlowWrites(), w => w.Flow == "AFTER_LANDING" && w.Key == C.ApuSwitch);
        Assert.Equal(FlowStepActionType.CaptainReminder, Flow("AFTER_LANDING").Steps.Single(s => s.Id == "AL_APU").ActionType);
    }

    [Fact]
    public void A_battery_tick_waits_for_the_apu_shut_down_as_the_flow_does()
    {
        var items = Groups.SelectMany(g => g.Items).ToDictionary(i => i.Id);
        var parked = Fake(new() { [C.OnGround] = 1, [C.ApuRpm] = 100, [C.ApuDoor] = 1 }, enginesOff: true);
        Assert.True(items["SC_BATT1"].LeaveAloneWhen!(parked));
        var shutDown = Fake(new() { [C.OnGround] = 1, [C.ApuRpm] = 0, [C.ApuDoor] = 0 }, enginesOff: true);
        Assert.False(items["SC_BATT1"].LeaveAloneWhen!(shutDown));
        Assert.True(items["SC_BATT2"].LeaveAloneWhen!(parked));
    }

    [Fact]
    public void After_takeoff_leaves_anti_ice_set_on_alone()
    {
        var f = Flow("AFTER_TAKEOFF");
        var on = Fake(new() { [C.LCowl] = C.On, [C.Wing] = C.On, [C.RCowl] = C.On });
        Assert.All(new[] { "AT_LCOWL", "AT_WING", "AT_RCOWL" }, id => Assert.True(f.Steps.Single(s => s.Id == id).SkipCondition!(on)));
    }

    [Fact]
    public void Before_taxi_carries_the_transponder_as_a_captain_item() =>
        Assert.Equal(FlowStepActionType.CaptainReminder, Flow("BEFORE_TAXI").Steps.Single(s => s.Id == "BT_XPDR").ActionType);

    [Fact]
    public void A_set_key_needs_no_read() =>
        Assert.Null(A220ActionExecutor.RefusalReason(C.SeatBelts, 2, Registered, _ => double.NaN));

    // ---- evaluator rules -------------------------------------------------------------------------

    [Theory]
    [InlineData(63, 0, 1.0)]    // the vendor's taxi.FLT idle: 63 % N2, starter out
    [InlineData(63, 1, 0.0)]    // still on the starter
    [InlineData(40, 0, 0.0)]    // starter out but not yet at idle (a failed start)
    public void An_engine_runs_at_idle_with_its_starter_out(double n2, double starter, double expected) =>
        Assert.Equal(expected, S.RunningFrom(n2, starter));

    [Fact]
    public void Unknown_inputs_are_unknown_not_false()
    {
        Assert.True(double.IsNaN(S.RunningFrom(double.NaN, 0)));
        Assert.True(double.IsNaN(S.StoppedFrom(0, double.NaN)));
        Assert.True(double.IsNaN(S.ApuRunningFrom(double.NaN)));
        Assert.True(double.IsNaN(S.GearUpFrom(0, double.NaN)));
        Assert.True(double.IsNaN(S.PowerSourceFrom(double.NaN, 0, double.NaN)));
    }

    [Fact]
    public void Engines_stopped_is_both_below_ten_percent()
    {
        Assert.Equal(1.0, S.StoppedFrom(0, 9.9));
        Assert.Equal(0.0, S.StoppedFrom(0, 25));
    }

    [Theory]
    [InlineData(100, 0, 0, 1.0)]       // APU running, generator on
    [InlineData(100, 1, 0, 0.0)]       // APU running, generator switched off, no GPU
    [InlineData(40, 0, 0, 0.0)]        // APU still starting
    [InlineData(0, 0, 1, 1.0)]         // external power in use
    [InlineData(double.NaN, double.NaN, 1, 1.0)]   // one source read on is enough
    public void A_power_source_is_the_apu_generator_or_external_power(double rpm, double genOff, double ext, double expected) =>
        Assert.Equal(expected, S.PowerSourceFrom(rpm, genOff, ext));

    [Fact]
    public void Gear_is_up_or_down_only_with_lever_and_gear_agreeing()
    {
        Assert.Equal(1.0, S.GearUpFrom(0, 0));
        Assert.Equal(0.0, S.GearUpFrom(0, 0.5));     // in transit
        Assert.Equal(1.0, S.GearDownFrom(1, 1));
        Assert.Equal(0.0, S.GearDownFrom(1, 0.4));
        Assert.Equal(0.0, S.GearDownFrom(0, 1));     // lever up
    }

    [Theory]
    [InlineData(0, false)] [InlineData(1, false)] [InlineData(2, true)] [InlineData(4, true)] [InlineData(5, false)] [InlineData(double.NaN, false)]
    public void Takeoff_flap_detents_are_two_to_four(double lever, bool expected) =>
        Assert.Equal(expected, S.IsTakeoffFlapDetent(lever));

    [Theory]
    [InlineData(0, -1)] [InlineData(1, -1)] [InlineData(2, 2)] [InlineData(4, 4)] [InlineData(5, -1)]
    public void SimBrief_takeoff_flaps_become_the_lever_detent(int plan, int detent)
    {
        var s = new S();
        s.SetTakeoffFlaps(plan);
        Assert.Equal(detent, s.TakeoffFlapsDetent());
    }

    /// <summary>An A220 evaluator over a fixed cache, for the pure guard and skip tests.</summary>
    private static S Fake(Dictionary<string, double> values, bool enginesOff = false)
    {
        var s = new S { TestValues = values };
        s.SetEngineN2(enginesOff ? 0 : 63, enginesOff ? 0 : 63);
        return s;
    }
}
