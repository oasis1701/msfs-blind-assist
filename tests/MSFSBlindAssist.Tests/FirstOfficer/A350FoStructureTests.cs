using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.FirstOfficer.A350;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer;

/// <summary>
/// The A350 First Officer's data against the aircraft (FO-3, FO-6, FO-7): every field it reads and every key it writes is
/// one the definition registers, every value it writes is a position that row has, every flow latches its own group and
/// the aircraft's own checklist behind it, and every line it can read or act on has a delivering step.
/// </summary>
public class A350FoStructureTests
{
    private static readonly IniBuildsA350Definition Definition = new();

    /// <summary>The executor's own names, each with where it goes.</summary>
    private static readonly Dictionary<string, string> ExecutorKeys = new()
    {
        [A350ActionExecutor.FireTestKey] = "the held fire test",
        [A350ActionExecutor.ToConfigTestKey] = "the held T.O CONFIG press",
        [A350ActionExecutor.BaroStdKey] = "both baro knobs pushed",
        [A350ActionExecutor.BaroQnhKey] = "both baro knobs pulled",
        [A350ActionExecutor.ExternalPowerKey] = "the EXT 1 and 2 buttons, pressed where they differ",
    };

    private static bool IsSynthetic(string field) => field.StartsWith("FO_", StringComparison.Ordinal);

    private static IEnumerable<string> ReadFields()
    {
        foreach (var item in A350ChecklistDefinitions.Build().SelectMany(g => g.Items))
        {
            if (item.StateFieldName != null) yield return item.StateFieldName;
            foreach (var field in item.AdditionalStateFields) yield return field;
        }
        foreach (var step in A350FlowDefinitions.Build().SelectMany(f => f.Steps))
        {
            if (step.ConditionFieldName != null) yield return step.ConditionFieldName;
            if (step.VerifyFieldName != null) yield return step.VerifyFieldName;
        }
    }

    [Fact]
    public void Every_field_it_reads_is_registered()
    {
        var variables = Definition.GetVariables();
        var missing = ReadFields().Where(f => !IsSynthetic(f) && !variables.ContainsKey(f)).Distinct().ToList();
        Assert.True(missing.Count == 0, "Not registered: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_input_of_its_evaluator_is_registered()
    {
        var variables = Definition.GetVariables();
        var missing = A350StateEvaluator.Inputs.Where(i => !variables.ContainsKey(Definition.KeyForInput(i.Name))).Select(i => i.Name).ToList();
        Assert.True(missing.Count == 0, "Not streamed: " + string.Join(", ", missing));
    }

    private static IEnumerable<string> WrittenKeys() =>
        FoFbwUnclaimedEventKeyTests.FlowWrittenKeys(A350FlowDefinitions.Build())
            .Concat(FoFbwUnclaimedEventKeyTests.KeyLiteralsPassedToWrites(
                FoFbwUnclaimedEventKeyTests.ChecklistSourcePath("A350", "A350ChecklistDefinitions.cs")))
            .Concat(FoFbwUnclaimedEventKeyTests.KeyLiteralsPassedToWrites(
                FoFbwUnclaimedEventKeyTests.ExecutorSourcePath("A350", "A350ActionExecutor.cs")));

    [Fact]
    public void Every_key_it_writes_is_a_row_or_the_executors_own()
    {
        var variables = Definition.GetVariables();
        var missing = WrittenKeys().Where(k => !variables.ContainsKey(k) && !ExecutorKeys.ContainsKey(k)).Distinct().ToList();
        Assert.True(missing.Count == 0, "Neither a row nor the executor's own: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_flow_writes_a_position_the_row_has()
    {
        var variables = Definition.GetVariables();
        var problems = new List<string>();
        foreach (var flow in A350FlowDefinitions.Build())
            foreach (var step in flow.Steps.Where(FlowChecklistLinkAudit.IsWrite))
                foreach (var (key, target) in FlowChecklistLinkAudit.Writes(step))
                    if (variables.TryGetValue(key, out var def) && def.ValueDescriptions is { Count: > 0 } positions && !positions.ContainsKey(target))
                        problems.Add($"{flow.Id}/{step.Id} writes {key} = {target}, which has {string.Join(",", positions.Keys)}");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static List<(FlowDefinition<A350StateEvaluator> Flow, List<ChecklistItem<A350ActionExecutor, A350StateEvaluator>> Items)> FlowsWithItems()
    {
        var groups = A350ChecklistDefinitions.Build();
        var ids = groups.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        return FlowChecklistLinkAudit.FlowsWithItems(A350FlowDefinitions.Build(), groups, f => f.CompletionGroupIds(ids.Contains));
    }

    [Fact]
    public void No_line_in_a_latched_group_is_left_without_a_delivering_step()
    {
        var undelivered = FlowChecklistLinkAudit.UndeliveredLines(FlowsWithItems());
        Assert.True(undelivered.Count == 0, "Latched with no step behind them: " + string.Join(", ", undelivered));
    }

    [Fact]
    public void Each_flow_latches_its_action_group_and_the_aircrafts_own_checklist()
    {
        var ids = A350ChecklistDefinitions.Build().Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        var expected = new Dictionary<string, string[]>
        {
            ["COCKPIT_PREP"] = new[] { "COCKPIT_PREP" },
            ["BEFORE_START"] = new[] { "BEFORE_START_CL", "BEFORE_START" },
            ["ENGINE_START"] = new[] { "ENGINE_START" },
            ["AFTER_START"] = new[] { "AFTER_START_CL", "AFTER_START" },
            ["TAXI"] = new[] { "TAXI" },
            ["LINEUP"] = new[] { "BEFORE_TAKEOFF_CL", "LINEUP" },
            ["AFTER_TAKEOFF"] = new[] { "AFTER_TAKEOFF_CL", "AFTER_TAKEOFF" },
            ["APPROACH"] = new[] { "APPROACH_CL", "APPROACH" },
            ["LANDING"] = new[] { "LANDING_CL", "LANDING" },
            ["AFTER_LANDING"] = new[] { "AFTER_LANDING_CL", "AFTER_LANDING" },
            ["PARKING"] = new[] { "PARKING_CL", "PARKING" },
            ["SECURE"] = new[] { "SECURING_CL", "SECURE" },
        };
        var flows = A350FlowDefinitions.Build();
        Assert.Equal(expected.Keys.OrderBy(k => k, StringComparer.Ordinal), flows.Select(f => f.Id).OrderBy(k => k, StringComparer.Ordinal));
        foreach (var flow in flows)
            Assert.Equal(expected[flow.Id], flow.CompletionGroupIds(ids.Contains).ToArray());
    }

    // The APU START presses have no line of their own: "APU: ON" is the master's, and the AVAIL waits carry the start. The weather radar
    // and LS buttons switched off (AL_WXR_OFF, PK_LS_OFF) undo what the flows turned on; no checklist of the aircraft lists them.
    private static readonly HashSet<string> WritesWithNoLine = new(StringComparer.Ordinal) { "BS_APU_START", "AL_APU_START", "AL_WXR_OFF", "PK_LS_OFF" };

    [Fact]
    public void Every_write_step_completes_its_own_action_line()
    {
        var groups = A350ChecklistDefinitions.Build().ToDictionary(g => g.Id);
        var problems = new List<string>();
        foreach (var flow in A350FlowDefinitions.Build())
            foreach (var step in flow.Steps.Where(FlowChecklistLinkAudit.IsWrite))
            {
                bool hasLine = groups.TryGetValue(flow.Id, out var own) && own.Items.Any(i => i.Id == step.Id);
                if (WritesWithNoLine.Contains(step.Id))
                {
                    if (hasLine) problems.Add($"{flow.Id}/{step.Id} has an action line now");
                    if (step.LinkedChecklistItemIds.Any()) problems.Add($"{flow.Id}/{step.Id} links a line it does not set");
                }
                else if (!hasLine)
                    problems.Add($"{flow.Id}/{step.Id} has no action line of its own");
                else if (step.CompletesChecklistItemId != step.Id)
                    problems.Add($"{flow.Id}/{step.Id} completes {step.CompletesChecklistItemId ?? "nothing"}, not its own line");
            }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Every_linked_line_is_in_a_group_its_flow_latches()
    {
        var problems = new List<string>();
        foreach (var (flow, items) in FlowsWithItems())
        {
            var latched = items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var step in flow.Steps)
                foreach (var id in step.LinkedChecklistItemIds.Where(id => !latched.Contains(id)))
                    problems.Add($"{flow.Id}/{step.Id} links {id}, which {flow.Id} does not latch");
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    // FO-3: a read-back group never acts.
    [Fact]
    public void A_read_back_group_is_action_free()
    {
        foreach (var group in A350ChecklistDefinitions.Build().Where(g => g.Id.EndsWith("_CL", StringComparison.Ordinal)))
            Assert.All(group.Items, item => Assert.Null(item.CheckAction));
    }

    // FO-14: the landing autobrake is the Captain's; RTO before takeoff and off after takeoff and landing stay automated.
    [Fact]
    public void The_landing_autobrake_is_the_captains()
    {
        var approach = A350FlowDefinitions.Build().Single(f => f.Id == "APPROACH");
        Assert.DoesNotContain(approach.Steps, s => FlowChecklistLinkAudit.IsWrite(s) && FlowChecklistLinkAudit.Writes(s).Any(w => w.Event == "A350_LDG_AUTO_BRK"));
        Assert.Contains(approach.Steps, s => s.ActionType == FlowStepActionType.CaptainReminder && s.Id == "AP_AUTOBRAKE");
    }

    // FO-13: the gear lines are read-only, the last step of the flow that latches them; After Takeoff's alone comes before its five
    // minutes for the flaps, in the aircraft's own checklist's order: behind them the gear went unchecked that long.
    [Theory]
    [InlineData("LANDING", "LD_GEAR_DOWN_CHECK", "LDC_GEAR", 1)]
    [InlineData("AFTER_TAKEOFF", "AT_GEAR_UP_CHECK", "ATC_GEAR", 2)]
    public void A_gear_line_is_a_read_only_check_and_comes_last_but_for_the_flaps_wait(string flowId, string stepId, string line, int fromEnd)
    {
        var steps = A350FlowDefinitions.Build().Single(f => f.Id == flowId).Steps;
        var last = steps[^fromEnd];
        Assert.Equal(stepId, last.Id);
        Assert.Equal(FlowStepActionType.WaitForCondition, last.ActionType);
        Assert.Equal(FlowStepFailurePolicy.Skip, last.FailurePolicy);
        Assert.Equal(20, last.TimeoutSeconds);
        Assert.Equal(new[] { line }, last.LinkedChecklistItemIds.ToArray());
    }

    // The aircraft's own checklist lines, in its own order (A35K.CHECKLISTS, 1.2.7). One line is not the aircraft's: "Start ACARS"
    // ends Before Start, as on every other aircraft (the owner, 2026-12-21; ACARS is the Captain's).
    [Theory]
    [InlineData("BEFORE_START_CL", "Cockpit preparation: COMPLETED", "Gear pins and covers: REMOVED", "Fuel quantity: SET", "Seat belts: ON", "ADIRS: NAV",
        "Baro reference: SET", "T.O data: SET", "Doors: CLOSED and ARMED", "Thrust levers: IDLE", "Parking brake: AS REQUIRED", "Beacon: ON", "Start ACARS")]
    [InlineData("AFTER_START_CL", "Anti-ice: AS REQUIRED", "ECAM status: NORMAL", "Pitch trim: T.O", "Rudder trim: NEUTRAL")]
    [InlineData("AFTER_TAKEOFF_CL", "Landing gear: UP", "Flaps: 0", "Packs: ON", "Baro reference: SET")]
    [InlineData("APPROACH_CL", "Briefing: CONFIRMED", "ECAM status: NORMAL", "Seat belts: ON", "Baro reference: SET", "Minimum: SET")]
    [InlineData("LANDING_CL", "Cabin crew: ADVISED", "Autothrust: SPEED or OFF", "Autobrake: AS REQUIRED", "Cabin: READY", "Runway condition: SET", "Seat belts: ON",
        "Ground spoilers: ARM", "Landing gear: DOWN", "Flaps: LANDING")]
    [InlineData("AFTER_LANDING_CL", "Ground spoilers: DISARM", "Flaps: 0", "APU: START")]
    [InlineData("PARKING_CL", "Parking brake or chocks: AS REQUIRED", "All engines: OFF", "Seat belts: OFF", "Exterior lights: AS REQUIRED", "Fuel pumps: OFF", "APU bleed: ON", "Transponder: STANDBY")]
    [InlineData("SECURING_CL", "Crew oxygen supply: OFF", "ADIRS: OFF", "Emergency exit light: OFF", "Signs: OFF", "APU bleed: OFF", "APU: AS REQUIRED", "All laptops: OFF",
        "Logbooks: COMPLETED", "All 4 batteries: AS REQUIRED")]
    public void A_read_back_says_the_aircrafts_own_lines(string groupId, params string[] lines)
    {
        var group = A350ChecklistDefinitions.Build().Single(g => g.Id == groupId);
        Assert.Equal(lines, group.Items.Select(i => i.Label).ToArray());
    }

    [Fact]
    public void The_before_takeoff_read_back_says_the_aircrafts_own_lines() =>
        Assert.Equal(new[]
        {
            "Flight controls: CHECKED", "Flight instruments: CHECKED", "Briefing: CONFIRMED", "Flaps setting: SET", "V1, VR, V2 and thrust rating: SET", "Squawk: SET",
            "T.O runway: CONFIRMED", "Cabin crew: ADVISED", "Autobrake: RTO", "Seat belts: ON", "Ground spoilers: ARM", "Flaps: T.O", "T.O config: NORMAL", "Cabin: READY", "Packs: OFF if required",
        }, A350ChecklistDefinitions.Build().Single(g => g.Id == "BEFORE_TAKEOFF_CL").Items.Select(i => i.Label).ToArray());

    // Review 2026-11-04 (FO F2), seen every landing live: the flaps check came 5 s after the Captain's "Flaps: up" and timed out, and the
    // APU's three-minute wait held the taxi lights behind it. The lights and anti-ice come first, the APU next, the flaps check last.
    [Fact]
    public void After_landing_sets_the_lights_before_the_apu_and_checks_the_flaps_last()
    {
        var ids = A350FlowDefinitions.Build().Single(f => f.Id == "AFTER_LANDING").Steps.Select(s => s.Id).ToList();
        Assert.Equal("AL_FLAPS_CHECK", ids[^1]);
        Assert.True(ids.IndexOf("AL_NOSE_TAXI") < ids.IndexOf("AL_APU"), string.Join(", ", ids));
        Assert.True(ids.IndexOf("AL_ENGAI_OFF") < ids.IndexOf("AL_APU"), string.Join(", ", ids));
        Assert.True(ids.IndexOf("AL_FLAPS_UP") < ids.IndexOf("AL_LANDING_OFF"), "the Captain hears the flaps first");
    }

    // The flaps come in one step at a time as the speed builds, on the Captain's lever: five seconds timed out on every departure
    // flown by the speeds. Five minutes, as on the 757, and nothing waits behind them, as at the end of After Landing.
    [Fact]
    public void After_takeoff_waits_through_the_flap_retraction()
    {
        var steps = A350FlowDefinitions.Build().Single(f => f.Id == "AFTER_TAKEOFF").Steps;
        var check = steps.Single(s => s.Id == "AT_FLAPS_CHECK");
        Assert.True(check.TimeoutSeconds >= 300, $"waits {check.TimeoutSeconds} s");
        Assert.Same(check, steps[^1]);
    }

    // OTHH 2026-12-24: "Captain action required: Flaps: up", and at the end five seconds' wait, "Timed out waiting for: Flaps: 0".
    // The Captain's own action gets two minutes, as on the 757.
    [Fact]
    public void After_landing_gives_the_captain_two_minutes_for_the_flaps()
    {
        var check = A350FlowDefinitions.Build().Single(f => f.Id == "AFTER_LANDING").Steps.Single(s => s.Id == "AL_FLAPS_CHECK");
        Assert.True(check.TimeoutSeconds >= 120, $"waits {check.TimeoutSeconds} s");
    }

    // ---- The 2.0.0 controls (plan v2-06, Task 7) ----

    private static readonly A350ControlMap Map = A350ControlMap.Load();
    private static readonly A350Placement Placement = A350PanelLayout.Place(Map);
    private static readonly Dictionary<string, A350PlacedRow> Placed = Placement.RowsByPanel.Values.SelectMany(rows => rows)
        .GroupBy(row => row.Key).ToDictionary(g => g.Key, g => g.First());

    /// <summary>The rows a flow, a checklist or the evaluator names that are no map control: the app's own rows over variables 2.0.0
    /// still has (the levers, the status lines, the FCU's baro window), each with where it comes from. A key neither in the map nor
    /// here is a control 2.0.0 lost or renamed.</summary>
    private static readonly Dictionary<string, string> OwnRows = new(StringComparer.Ordinal)
    {
        ["A350_SD_PAGE"] = "the ECAM system page the app's SD pick presses (A350Levers.StepsFor)",
        ["A350_SPOILERS_ARM"] = "the ground spoilers' arming, the app's own lever row (A350Levers)",
        ["A350_STAT_RUDDER_TRIM"] = "the status line over L:INI_RUDDER_TRIM_POSITION",
        ["A350_STAT_SPEED_BRAKE"] = "the status line over L:INI_SPOILERS_HANDLE_POSITION",
        ["A350_STAT_REFUEL_TOTAL"] = "the status line over FUEL TOTAL QUANTITY WEIGHT, in kilograms as the First Officer asks it",
        ["A350_FCU_CAPTAIN_BARO"] = "the FCU's baro window value (A350Readouts)",
    };

    /// <summary>A row the definition builds from the 2.0.0 map's lamps (<c>A350_LT_&lt;node&gt;</c>) or its walkaround lines
    /// (<c>A350_EXT_&lt;name&gt;</c>): it is a variable of the definition, so a renamed lamp node fails here as a missing one.</summary>
    private static bool Generated(string key) =>
        (key.StartsWith("A350_LT_", StringComparison.Ordinal) || key.StartsWith("A350_EXT_", StringComparison.Ordinal))
        && Definition.GetVariables().ContainsKey(key);

    /// <summary>One thing a flow or a checklist asks of a key: where (flow and step, or checklist and line), the key, and the value
    /// when it writes one.</summary>
    private sealed record Use(string Where, string Key, int? Value);

    private static IEnumerable<Use> FlowWrites() =>
        A350FlowDefinitions.Build().SelectMany(flow => flow.Steps.Where(FlowChecklistLinkAudit.IsWrite)
            .SelectMany(step => FlowChecklistLinkAudit.Writes(step)
                .Select(w => new Use($"flow {flow.Id}, step {step.Id}", w.Event, w.Target))));

    /// <summary>The <c>Set(key, value)</c> calls of each checklist line's action, read from the source as the other sweeps read it
    /// ([FOA-4]'s <c>KeyLiteralsPassedToWrites</c>): the action is a delegate that needs a connected executor.</summary>
    private static IEnumerable<Use> ChecklistWrites()
    {
        string src = FoFbwUnclaimedEventKeyTests.StripCommentsKeepingLiterals(File.ReadAllText(
            FoFbwUnclaimedEventKeyTests.ChecklistSourcePath("A350", "A350ChecklistDefinitions.cs")));
        var owners = Regex.Matches(src, @"\b(?:Auto|Multi|ActionManual)\(\s*""([A-Z0-9_]+)""")
            .Select(m => (m.Index, Name: "checklist line " + m.Groups[1].Value))
            .Append((src.IndexOf("StartApuAsync(A350ActionExecutor", StringComparison.Ordinal), "checklist helper StartApuAsync (lines BS_APU and AL_APU)"))
            .OrderBy(o => o.Item1).ToList();
        foreach (Match m in Regex.Matches(src, @"\bSet\(\s*(?:""([A-Z0-9_]+)""|A350ActionExecutor\.(\w+))\s*,\s*(-?\d+)\s*\)"))
        {
            string key = m.Groups[1].Success
                ? m.Groups[1].Value
                : (string)typeof(A350ActionExecutor).GetField(m.Groups[2].Value)!.GetRawConstantValue()!;
            yield return new Use(owners.Last(o => o.Item1 < m.Index).Item2, key, int.Parse(m.Groups[3].Value));
        }
    }

    /// <summary>Every row key a flow or a checklist reads, each with where: the conditions of every step, the fields and the live
    /// values of every line, run against a cache that records what it is asked (nothing read, and every variable at 0, 1 and 3, so
    /// each branch of a condition is walked).</summary>
    private static IEnumerable<Use> Reads()
    {
        var cacheKeys = Definition.GetVariables().Keys
            .Concat(A350StateEvaluator.Inputs.Select(i => Definition.KeyForInput(i.Name))).Distinct().ToList();
        foreach (double? seed in new double?[] { null, 0, 1, 3 })
        {
            var cache = RecordingSimConnectCache.With(seed is double value ? cacheKeys.Select(k => (k, value)).ToArray() : Array.Empty<(string, double)>());
            var state = new A350StateEvaluator(Definition);
            state.SetSimConnect(cache.Manager);

            IEnumerable<Use> Walk(string where, Action read)
            {
                cache.Clear();
                read();
                return cache.Reads.Select(key => new Use(where, key, null)).ToList();
            }

            foreach (var flow in A350FlowDefinitions.Build())
                foreach (var step in flow.Steps)
                    foreach (var use in Walk($"flow {flow.Id}, step {step.Id}", () =>
                    {
                        step.SkipCondition?.Invoke(state);
                        step.LeaveAloneWhen?.Invoke(state);
                        step.TargetValueProvider?.Invoke(state);
                        if (step.ConditionFieldName != null) state.GetValue(step.ConditionFieldName);
                        if (step.VerifyFieldName != null) state.GetValue(step.VerifyFieldName);
                    }))
                        yield return use;

            foreach (var group in A350ChecklistDefinitions.Build())
                foreach (var item in group.Items)
                    foreach (var use in Walk($"checklist {group.Id}, line {item.Id}", () =>
                    {
                        if (item.StateFieldName != null) state.GetValue(item.StateFieldName);
                        foreach (var field in item.AdditionalStateFields) state.GetValue(field);
                        item.LeaveAloneWhen?.Invoke(state);
                        item.LiveValue?.Invoke(state);
                    }))
                        yield return use;
        }
    }

    // The 1.2.8 flows never set an ADR or IR key, and Cockpit Preparation is what it was at 812dbc78b, less the baro unit step
    // (CP_BARO, below): its steps in order, so an accidental step shows here.
    [Fact]
    public void Cockpit_preparation_is_the_1_2_8_list_of_steps()
    {
        string[] expected =
        {
            "CP_ENGINES_STOPPED", "CP_ON_GROUND", "CP_WIPERS", "CP_GEAR", "CP_FLAPS", "CP_SPOILERS", "CP_PARKBRK", "CP_THROTTLES",
            "CP_ENGMODE", "CP_MASTERS_OFF", "CP_BAT", "CP_STBY1", "CP_COCKPITLT", "CP_GPU_OIS", "CP_GPU", "CP_INSTRBRT", "CP_ADIRS",
            "CP_OXY", "CP_FIRETEST", "CP_GNDCTL", "CP_NAVLOGO", "CP_EXTLT", "CP_SEATBELT", "CP_NOSMOKE", "CP_EMEREXIT", "CP_LTSTEST",
            "CP_WINGAI", "CP_WINGLT", "CP_PACKS", "CP_XBLEED", "CP_PACKFLOW", "CP_HOTAIR", "CP_AIRTEMP", "CP_ALTIMETERS",
            "CP_ANTISKID", "CP_ALTRPT", "CP_TCASMODE", "CP_XPDR", "CP_EFISMODE", "CP_EFISRANGE", "CP_FD", "CP_CLOCK", "CP_ECAMPAGE",
            "CP_IFR", "CP_PAYLOAD", "CP_MFD",
        };
        Assert.Equal(expected, A350FlowDefinitions.Build().Single(f => f.Id == "COCKPIT_PREP").Steps.Select(s => s.Id).ToArray());
    }

    // The owner, 2026-12-21: "The FO should not be making assumptions about the correct baro unit": Cockpit Preparation set both
    // sides to hectopascals, wrong wherever inches are used. No step or line chooses the unit ([FOA-15]); the Captain's
    // "Altimeters and standby instrument: set QNH" covers it, as the Fenix's one line does.
    [Fact]
    public void No_flow_or_checklist_chooses_the_baro_unit()
    {
        Assert.DoesNotContain(A350FlowDefinitions.Build().SelectMany(f => f.Steps), s => s.Id == "CP_BARO");
        Assert.DoesNotContain(A350ChecklistDefinitions.Build().SelectMany(g => g.Items), i => i.Id == "CP_BARO");
        Assert.Empty(FlowWrites().Concat(ChecklistWrites()).Select(w => w.Key)
            .Where(k => k.Contains("QNH_UNIT_SELECTOR", StringComparison.Ordinal) || k == "BARO_UNIT_HPA"));
        var cockpitPrep = A350FlowDefinitions.Build().Single(f => f.Id == "COCKPIT_PREP").Steps;
        Assert.Contains(cockpitPrep, s => s.Id == "CP_ALTIMETERS" && s.ActionType == FlowStepActionType.CaptainReminder
            && s.Label == "Altimeters and standby instrument: set QNH");
    }

    // On 2.0.0 the OIS has no GROUND page: ground power, chocks, doors, fuel and payload are on the tablet's Ground Ops page.
    [Fact]
    public void No_reminder_sends_the_pilot_to_the_OIS_for_ground_services()
    {
        var texts = A350FlowDefinitions.Build().SelectMany(f => f.Steps.SelectMany(s => new[] { (Where: $"flow {f.Id}, step {s.Id}", Text: s.Label), (Where: $"flow {f.Id}, step {s.Id} reminder", Text: s.ReminderText) }))
            .Concat(A350ChecklistDefinitions.Build().SelectMany(g => g.Items.SelectMany(i => new[] { (Where: $"checklist {g.Id}, line {i.Id}", Text: i.Label), (Where: $"checklist {g.Id}, line {i.Id} reminder", Text: i.ReminderText) })))
            .Where(t => t.Text != null)
            .Where(t => t.Text!.Contains("OIS GROUND", StringComparison.Ordinal) || Regex.IsMatch(t.Text, @"\bon the OIS\b"))
            .Select(t => $"{t.Where}: {t.Text}").ToList();
        Assert.True(texts.Count == 0, string.Join(Environment.NewLine, texts));
    }

    [Fact]
    public void No_flow_sets_an_adr_or_ir_key()
    {
        var keys = FlowWrites().Concat(ChecklistWrites()).Select(w => w.Key)
            .Where(k => k.StartsWith("A350_IRS_ADR_", StringComparison.Ordinal) || k.StartsWith("A350_IRS_IR_", StringComparison.Ordinal));
        Assert.Empty(keys);
    }

    // A flow, a checklist and the evaluator name controls the way the rows are keyed. Each key must be a control of the 2.0.0 map,
    // one of the app's own rows listed above, or an input variable (A350_IN_ or a stock name): a control 2.0.0 renamed or dropped
    // fails here with the flow, the step and the key, not on the aircraft.
    [Fact]
    public void Every_key_a_flow_or_checklist_names_is_a_2_0_0_control()
    {
        var problems = FlowWrites().Concat(ChecklistWrites()).Concat(Reads())
            .Where(use => !ExecutorKeys.ContainsKey(use.Key))
            .Where(use => use.Key.StartsWith("A350_", StringComparison.Ordinal) && !use.Key.StartsWith("A350_IN_", StringComparison.Ordinal))
            .Where(use => Map.FindByKey(use.Key) == null && !OwnRows.ContainsKey(use.Key) && !Generated(use.Key))
            .Select(use => $"{use.Where}: {use.Key} is no control of the 2.0.0 map, no lamp or walkaround row built from it and none of the app's own rows")
            .Distinct().ToList();
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    // A flow writes through the panel's row code, which sets a position, steps a knob or presses a key: a value outside the row's
    // positions, a set on a pure press key (a press ignores the value, so 0 presses too) and a press of a row that only sets
    // each fail, naming the flow, the step and the key. A key the executor reads before it presses may be set to 0 or 1.
    [Fact]
    public void Every_step_sets_a_value_its_controls_kind_takes()
    {
        var variables = Definition.GetVariables();
        var guarded = A350ActionExecutor.StateGuardedKeys.ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();
        Assert.True(FlowWrites().Count() > 50 && ChecklistWrites().Count() > 50, "the sweep found too few writes: its reader has lost the source");
        foreach (var write in FlowWrites().Concat(ChecklistWrites()).Where(w => !ExecutorKeys.ContainsKey(w.Key)))
        {
            int value = write.Value!.Value;
            string? why;
            if (Placed.TryGetValue(write.Key, out var row))
                why = row.Action switch
                {
                    A350RowAction.Set when A350SteppedSelector.ForRow(row.Key) is { } knob =>
                        value >= 0 && value < knob.Positions ? null : $"{value} is outside the {knob.Positions} positions of the knob",
                    A350RowAction.Set => row.Positions.Count == 0 || row.Positions.ContainsKey(value) ? null
                        : $"{value} is not a position of the row (positions {string.Join(", ", row.Positions.Keys)})",
                    A350RowAction.Press => value == 1 || (value == 0 && guarded.Contains(row.Key)) ? null
                        : $"{value} sets a key that only presses (a press ignores the value, so it would press)",
                    _ => $"the row is a {row.Action} row, which a flow neither sets nor presses",
                };
            else if (variables.TryGetValue(write.Key, out var own))
                why = own.ValueDescriptions is { Count: > 0 } positions && !positions.ContainsKey(value)
                    ? $"{value} is not a position of the row (positions {string.Join(", ", positions.Keys)})" : null;
            else
                why = "no such row";
            if (why != null)
                problems.Add($"{write.Where}: {write.Key} = {value}: {why}");
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Distinct()));
    }
}
